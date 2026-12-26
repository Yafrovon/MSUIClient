using System.Globalization;
using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private readonly record struct WatchedReputation(string Name, int Value, int Maximum,
        float Fraction, uint Color);

    /// <summary>The faction the driven body shows as its experience bar, or nothing.</summary>
    private WatchedReputation? WatchedFaction(WorldEntity player)
    {
        int slot = player.Fields.WatchedFactionIndex;
        if (slot is < 0 or >= 64 || ReputationFor(player.Guid)?[slot] is not { } state ||
            _factionCatalog?.TryGetByReputationIndex(slot, out FactionInfo faction) != true) return null;
        var body = player.Fields.Bytes0;
        int standing = faction.BaseStanding(body.Race, body.Class) + state.Standing;
        var rank = ReputationRank(standing);
        var (value, maximum, fraction) = ExperienceRailLaw.Progress(standing, rank.Floor, rank.Ceiling);
        return new(faction.Name, value, maximum, fraction, rank.Color);
    }

    private ExperienceRail CurrentExperienceRail() =>
        _entities.TryGet(ControlledGuid, out WorldEntity player)
            ? ExperienceRailLaw.Choose(player.Level, WatchedFaction(player) is not null)
            : ExperienceRail.Experience;

    /// <summary>A reputation bar rides on the XP bar, so everything above the main bar sits higher.</summary>
    private bool ReputationRailStacked =>
        CurrentExperienceRail() == ExperienceRail.ExperienceUnderReputation;

    private float ActionBarStackRise => (ReputationRailStacked ? ExperienceRailLaw.StackedRise : 0f)
        + (StorybookHud ? StorybookBarLaw.Rise : 0);

    private void DrawExperienceRail(ImDrawListPtr dl, Vector2 barMin, float s)
    {
        ExperienceRail rail = CurrentExperienceRail();
        if (ExperienceRailLaw.ShowsExperience(rail)) DrawExpBar(dl, barMin, s);
        if (rail == ExperienceRail.MaxLevel) DrawMaxLevelTrim(dl, barMin, s);
        else if (rail != ExperienceRail.Experience &&
                 _entities.TryGet(ControlledGuid, out WorldEntity player) &&
                 WatchedFaction(player) is { } watched)
            DrawWatchedReputation(dl, barMin, s, watched, inSlot: rail == ExperienceRail.Reputation);
    }

    // MainMenuBarMaxLevelBar: four 256x7 strips standing on the frame's top edge, 11 below the bar's.
    private void DrawMaxLevelTrim(ImDrawListPtr dl, Vector2 barMin, float s)
    {
        uint art = _gameplayArt?.Handle(@"Interface\MainMenuBar\UI-MainMenuBar-MaxLevel") ?? 0;
        if (art == 0) return;
        for (int i = 0; i < 4; i++)
        {
            Vector2 min = barMin + new Vector2(i * 256, 4) * s;
            dl.AddImage((nint)art, min, min + new Vector2(256, 7) * s,
                new Vector2(0, i * .25f), new Vector2(1, i * .25f + .21875f));
        }
    }

    private void DrawWatchedReputation(ImDrawListPtr dl, Vector2 barMin, float s,
        WatchedReputation watched, bool inSlot)
    {
        Vector2 root = inSlot ? barMin : barMin - new Vector2(0, StackedRailOffset * s);
        Vector2 size = new Vector2(1024, inSlot ? ExperienceRailLaw.SlotHeight : ExperienceRailLaw.StackedHeight) * s;
        dl.AddRectFilled(root, root + size, 0x80000000u);
        DrawVanillaStatusBar(dl, root, size, watched.Fraction, ImGui.ColorConvertU32ToFloat4(watched.Color));
        uint art = _gameplayArt!.Handle(inSlot
            ? @"Interface\MainMenuBar\UI-MainMenuBar-Dwarf" : @"Interface\PaperDollInfoFrame\UI-ReputationWatchBar");
        for (int i = 0; i < 4 && art != 0; i++)
        {
            float top = inSlot ? .79296875f - i * .25f : i * .171875f;
            Vector2 min = root + new Vector2(i * 256, inSlot ? 0 : -2) * s;
            dl.AddImage((nint)art, min, min + new Vector2(256, inSlot ? 10 : 11) * s, new Vector2(0, top),
                new Vector2(1, top + (inSlot ? .0390625f : .171875f)));
        }
    }

    private float StackedRailOffset => ExperienceRailLaw.StackedHeight +
        (StorybookHud ? StorybookBarLaw.Height - 14 : 0);

    /// <summary>The numbers over the rail: on hover, or always with the Status Bar Text option.
    /// Drawn after the bar art so the gryphon trim never covers them.</summary>
    private void DrawExperienceRailText(ImDrawListPtr dl, Vector2 barMin, float s)
    {
        if (!_entities.TryGet(ControlledGuid, out WorldEntity player)) return;
        ExperienceRail rail = CurrentExperienceRail();
        bool always = Settings.Controls.StatusBarText || StorybookHud;
        if (WatchedFaction(player) is { } watched && rail is ExperienceRail.Reputation or
                ExperienceRail.ExperienceUnderReputation)
        {
            bool inSlot = rail == ExperienceRail.Reputation;
            float height = inSlot ? ExperienceRailLaw.SlotHeight : ExperienceRailLaw.StackedHeight;
            Vector2 min = inSlot ? barMin : barMin - new Vector2(0, StackedRailOffset * s);
            if (always || ImGui.IsMouseHoveringRect(min, min + new Vector2(1024, height) * s, false))
                DrawBarNumbers(dl, min + new Vector2(512, height * .5f - 3) * s,
                    ExperienceRailLaw.BarText(watched.Name, watched.Value, watched.Maximum), s);
        }
        if (!ExperienceRailLaw.ShowsExperience(rail) || player.Fields.NextLevelExperience == 0) return;
        if (always)
            DrawBarNumbers(dl, barMin + new Vector2(512, 5.5f) * s, ExperienceRailLaw.BarText(
                InventoryGlobalString("XP", "XP"), player.Fields.Experience,
                player.Fields.NextLevelExperience), s);
    }

    private static void DrawBarNumbers(ImDrawListPtr dl, Vector2 center, string text, float s) =>
        GameText.DrawCentered(dl, "NumberFontNormal", text, center, s);

    private void DrawReputationWatchBar(ImDrawListPtr dl, Vector2 mainBarMin, float s)
    {
        if (_gameplayArt is null) return;
        Vector2 root = mainBarMin + new Vector2(0, -8) * s;
        BeginUiParityFrame(root, s);
        CollectUiParity("ReputationWatchBar", "Frame", root, new Vector2(1024, 11) * s,
            parent: "", point: "BOTTOM", relativeTo: "MainMenuBar", relativePoint: "TOP",
            offsetX: "0", offsetY: "-3", strata: "");
        CollectUiParity("ReputationWatchStatusBar", "StatusBar", root, new Vector2(1024, 8) * s,
            parent: "ReputationWatchBar", point: "TOP",
            texture: @"Interface\TargetingFrame\UI-StatusBar", layer: "ARTWORK", strata: "");

        Vector2 size = new(1024, 8);
        dl.AddRectFilled(root, root + size * s, 0x80000000u);
        DrawVanillaStatusBar(dl, root, size * s, .65f, new Vector4(.05f, .6f, .1f, 1));

        uint reputation = _gameplayArt.Handle(@"Interface\PaperDollInfoFrame\UI-ReputationWatchBar");
        string[] repTex = ["0|0|1.0|0.171875", "0|0.171875|1.0|0.34375",
            "0|0.34375|1.0|0.515625", "0|0.515625|1.0|0.6875"];
        for (int i = 0; i < 4; i++)
        {
            Vector2 min = root + new Vector2(i * 256, -2) * s;
            float top = i * .171875f;
            if (reputation != 0) dl.AddImage((nint)reputation, min, min + new Vector2(256, 11) * s,
                new Vector2(0, top), new Vector2(1, top + .171875f));
            CollectUiParity($"ReputationWatchBarTexture{i}", "Texture", min, new Vector2(256, 11) * s,
                parent: "ReputationWatchStatusBar", point: i == 0 ? "TOPLEFT" : "LEFT",
                relativeTo: i == 0 ? "" : $"ReputationWatchBarTexture{i - 1}",
                relativePoint: i == 0 ? "" : "RIGHT", offsetX: i == 0 ? "0" : "",
                offsetY: i == 0 ? "2" : "", texture: @"Interface\PaperDollInfoFrame\UI-ReputationWatchBar",
                layer: "OVERLAY", strata: "", texCoords: repTex[i]);
        }

        uint dwarf = _gameplayArt.Handle(@"Interface\MainMenuBar\UI-MainMenuBar-Dwarf");
        float[] dwarfTop = [.79296875f, .54296875f, .29296875f, .04296875f];
        string[] dwarfTex = ["0|0.79296875|1.0|0.83203125", "0|0.54296875|1.0|0.58203125",
            "0|0.29296875|1.0|0.33203125", "0|0.04296875|1.0|0.08203125"];
        for (int i = 0; i < 4; i++)
        {
            Vector2 min = root + new Vector2(i * 256, 0) * s;
            if (dwarf != 0) dl.AddImage((nint)dwarf, min, min + new Vector2(256, 10) * s,
                new Vector2(0, dwarfTop[i]), new Vector2(1, dwarfTop[i] + .0390625f));
            CollectUiParity($"ReputationXPBarTexture{i}", "Texture", min, new Vector2(256, 10) * s,
                parent: "ReputationWatchStatusBar", point: i == 0 ? "TOPLEFT" : "LEFT",
                relativeTo: i == 0 ? "" : $"ReputationXPBarTexture{i - 1}",
                relativePoint: i == 0 ? "" : "RIGHT", offsetX: i == 0 ? "0" : "",
                offsetY: i == 0 ? "0" : "", texture: @"Interface\MainMenuBar\UI-MainMenuBar-Dwarf",
                layer: "OVERLAY", strata: "", texCoords: dwarfTex[i]);
        }

        CollectUiParity("ReputationWatchStatusBarBackground", "Texture", root, new Vector2(1024, 8) * s,
            parent: "ReputationWatchStatusBar", layer: "BACKGROUND", strata: "");
        CollectUiParity("ReputationWatchBarOverlayFrame", "Frame", root, new Vector2(1024, 11) * s,
            parent: "ReputationWatchBar", strata: "DIALOG");
        MarkUiParityFrameComplete();
    }
}
