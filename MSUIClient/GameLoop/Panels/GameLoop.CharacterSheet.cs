using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>Character sheet: weapon skill rows, the relic slot, item cooldowns and the honor rank box.</summary>
public sealed partial class GameLoop
{
    private readonly record struct HonorRankView(byte Current, byte Highest, byte Progress, byte Race)
    {
        public static HonorRankView Of(ObjectFields fields) => new(fields.PlayerHonorRank,
            fields.PlayerHighestHonorRank ?? 0, fields.PlayerHonorProgress, fields.Bytes0.Race);
    }

    private static (string Text, uint? Color) WeaponSkillText(ObjectFields fields, uint skillLine)
    {
        (int value, int permanent, int temporary) = fields.PlayerSkillParts(skillLine);
        (int total, int bonus) = CharacterSheetLaw.WeaponSkill(value, permanent, temporary);
        return (total.ToString(), PaperDollUiLaw.ModifierTextColor(Math.Max(bonus, 0), Math.Min(bonus, 0)));
    }

    private (string Art, string Label) EmptySlotFace(byte playerClass, int slot, string suffix) =>
        slot == CharacterSheetLaw.RangedSlot && CharacterSheetLaw.HasRelicSlot(playerClass)
            ? ("Relic", InventoryGlobalString("RELICSLOT", "Relic"))
            : (suffix, PaperDollUiLaw.EquipmentSlotLabel(slot));

    /// <summary>The cooldown sweep of a worn or carried item, from the driven body's own cooldowns.</summary>
    private void DrawItemCooldown(ImDrawListPtr dl, Vector2 min, float scale, ItemTemplate? item,
        WorldEntity? instance)
    {
        if (item is null || !CharacterSheetLaw.ShowsCooldown(item.UseSpellId, item.UseSpellCharges,
                instance?.Fields.ItemSpellCharges(item.UseSpellIndex)) ||
            !ActionsFor(ControlledGuid).TryCooldownDisplay(item.UseSpellId, item.Entry,
                item.UseSpellCategory, NowSeconds(), out CooldownDisplay cooldown)) return;
        Vector2 cdMin = min + new Vector2(.5f, .5f) * scale;
        Vector2 cdMax = cdMin + new Vector2(36f) * scale;
        if (cooldown.SweepFraction is float sweep) DrawCooldownSwipe(dl, cdMin, cdMax, sweep);
        if (cooldown.FlashProgress is float flash) DrawCooldownFlash(dl, cdMin, cdMax, flash);
    }

    private string HonorRankName(byte rank, byte race) => CharacterSheetLaw.RankNumber(rank) == 0
        ? InventoryGlobalString("NONE", "None")
        : InventoryGlobalString($"PVP_RANK_{rank}_{(race is 1 or 3 or 4 or 7 ? 1 : 0)}",
            InventoryGlobalString("NONE", "None"));

    /// <summary>The bar lies under the page art, whose top box is its window.</summary>
    private void DrawHonorRankBar(ImDrawListPtr dl, Vector2 p, float s, HonorRankView rank)
    {
        uint bar = _gameplayArt?.Handle(@"Interface\PaperDollInfoFrame\UI-Character-Skills-Bar") ?? 0;
        float filled = rank.Progress / 255f;
        if (bar == 0 || filled <= 0f) return;
        Vector2 min = p + new Vector2(22, 77) * s;
        dl.AddImage((nint)bar, min, min + new Vector2(315 * filled, 29) * s, Vector2.Zero,
            new(filled, 1f), rank.Race is 1 or 3 or 4 or 7 ? 0xff5c260du : 0xff1717a1u);
    }

    private void DrawHonorRankTitle(ImDrawListPtr dl, Vector2 p, float s, HonorRankView rank)
    {
        string name = HonorRankName(rank.Current, rank.Race);
        string number = $"({InventoryGlobalString("RANK", "Rank")} {CharacterSheetLaw.RankNumber(rank.Current)})";
        float nameWidth = GameText.MeasureWidth("GameFontNormal", name, s);
        float numberWidth = GameText.MeasureWidth("GameFontNormalSmall", number, s);
        Vector2 center = p + new Vector2(192, 89) * s - new Vector2(numberWidth * .5f, 0f);
        GameText.DrawCentered(dl, "GameFontNormal", name, center, s);
        GameText.DrawCentered(dl, "GameFontNormalSmall", number,
            center + new Vector2(nameWidth * .5f + 5f * s + numberWidth * .5f, s), s);
        if (CharacterSheetLaw.RankIcon(rank.Current) is not { } path ||
            _gameplayArt?.Handle(path) is not (> 0 and uint icon)) return;
        Vector2 iconMin = center + new Vector2(-nameWidth * .5f - 29f * s, -12f * s);
        dl.AddImage((nint)icon, iconMin, iconMin + new Vector2(24f) * s);
    }
}
