using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    /// <summary>The small frame of whoever the target is looking at; false when there is none.</summary>
    private bool TryTargetOfTarget(WorldEntity target, out WorldEntity unit)
    {
        unit = null!;
        ulong guid = TargetOfTargetUiLaw.Shown(Settings.Controls.ShowTargetOfTarget && !_freeView,
            ControlledGuid, target.Guid, target.Fields.Health, target.Fields.Target);
        return guid != 0 && (_entities.TryGet(guid, out unit) && unit.IsUnit || TryFarGroupUnit(guid, out unit));
    }

    private void DrawTargetOfTarget(WorldEntity unit, Vector2 targetFrameMin, float s)
    {
        if (_gameplayArt is null) return;
        Vector2 p = targetFrameMin + TargetOfTargetUiLaw.Origin * s, size = TargetOfTargetUiLaw.Size * s;
        ImGui.SetNextWindowPos(p, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.SetNextWindowBgAlpha(0);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.Zero);
        bool begun = ImGui.Begin("##target-of-target", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoNav |
            ImGuiWindowFlags.NoBringToFrontOnFocus);
        ImGui.PopStyleVar(3);
        if (!begun) { ImGui.End(); return; }
        PassWheelToWorld();
        ImDrawListPtr dl = ImGui.GetWindowDrawList();
        dl.PushClipRectFullScreen();
        ImGui.SetCursorScreenPos(p);
        bool released = ImGui.InvisibleButton("##target-of-target-click", size,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
        bool right = released && ImGui.IsMouseReleased(ImGuiMouseButton.Right);
        NoteHovercastFrameHover(unit.Guid, ImGui.IsItemHovered());

        Vector2 back = p + TargetOfTargetUiLaw.BackgroundMin * s;
        dl.AddRectFilled(back, back + TargetOfTargetUiLaw.BackgroundSize * s, 0x80000000u);
        DrawVanillaStatusBar(dl, p + TargetOfTargetUiLaw.HealthMin * s, TargetOfTargetUiLaw.BarSize * s,
            unit.HealthFraction, new Vector4(0, 1, 0, 1));
        if (unit.Fields.ActiveMaxPower > 0)
            DrawVanillaStatusBar(dl, p + TargetOfTargetUiLaw.PowerMin * s, TargetOfTargetUiLaw.BarSize * s,
                unit.PowerFraction, PowerColor(unit.Fields.PowerType));
        DrawUnitPortraitImage(dl, unit, p + TargetOfTargetUiLaw.PortraitMin * s,
            TargetOfTargetUiLaw.PortraitSize * s, 0, false);
        uint art = _gameplayArt.Handle(TargetOfTargetUiLaw.Art);
        if (art != 0)
            dl.AddImage((nint)art, p, p + size, TargetOfTargetUiLaw.ArtUv0, TargetOfTargetUiLaw.ArtUv1);
        string name = unit.IsPlayer ? ResolveUnitName(unit.Guid) : ResolveCreatureOrPetName(unit, "");
        GameText.Draw(dl, "GameFontNormalSmall", name, p + TargetOfTargetUiLaw.NameMin * s, s);
        if (unit.IsDead)
            GameText.DrawCentered(dl, "GameFontNormalSmall", InventoryGlobalString("DEAD", "Dead"),
                p + TargetOfTargetUiLaw.DeadCenter * s, s);
        dl.PopClipRect();
        ImGui.End();
        if (!released || TryUnitFrameSpellClick(unit.Guid, right)) return;
        if (!right) CommitSelection(unit.Guid, beginAttack: false);
    }

    /// <summary>Health and power as numbers, with the Status Bar Text option.</summary>
    private void DrawUnitBarNumbers(ImDrawListPtr dl, WorldEntity unit, Vector2 health, Vector2 power, float s)
    {
        if (!Settings.Controls.StatusBarText || unit.Fields.MaxHealth == 0) return;
        DrawBarNumbers(dl, health, unit.IsDead ? InventoryGlobalString("DEAD", "Dead")
            : ExperienceRailLaw.BarText("", unit.Fields.Health, unit.Fields.MaxHealth), s);
        if (unit.Fields.ActiveMaxPower > 0)
            DrawBarNumbers(dl, power, ExperienceRailLaw.BarText("", unit.Fields.ActivePower,
                unit.Fields.ActiveMaxPower), s);
    }
}
