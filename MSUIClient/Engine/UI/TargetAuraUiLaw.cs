using System.Numerics;
using MSUIClient.Formats;

namespace MSUIClient.Engine.UI;

public static class TargetAuraUiLaw
{
    public const int HelpfulLimit = 5, HarmfulLimit = 16;
    /// <summary>Beside a target-of-target frame a row holds five icons, and fewer of the big ones.</summary>
    public const int NarrowRow = 5;

    public static float IconSize(int debuffCount, int buffCount = 0, bool targetOfTarget = false) =>
        debuffCount >= (targetOfTarget ? NarrowRow : 6) || targetOfTarget && buffCount >= NarrowRow ? 17f : 21f;

    // Shipped TargetFrame.lua with no target-of-target child: the first wrap is at six,
    // and XML keeps debuffs 7..16 on the second row. Friendly targets put buffs first.
    public static Vector2 IconMin(bool harmful, int index, int debuffCount, bool friendly,
        int buffCount = 0, bool targetOfTarget = false)
    {
        if (targetOfTarget) return NarrowIconMin(harmful, index, debuffCount, friendly, buffCount);
        float size = IconSize(debuffCount);
        float y = friendly ? harmful ? 68 + size + 2 : 68 : harmful ? 68 : 68 + 2 * (size + 2);
        int row = harmful && index >= 6 ? 1 : 0;
        int col = harmful && index >= 6 ? index - 6 : index;
        return new(5 + col * (size + 3), y + row * (size + 2));
    }

    // With the target-of-target frame standing at x=104 every row wraps at five, so nothing hides
    // behind it; the second kind starts under the last row of the first.
    private static Vector2 NarrowIconMin(bool harmful, int index, int debuffCount, bool friendly, int buffCount)
    {
        float size = IconSize(debuffCount, buffCount, targetOfTarget: true);
        int above = harmful == friendly ? harmful ? buffCount : debuffCount : 0;
        int row = Math.Max(harmful == friendly ? 1 : 0, (above + NarrowRow - 1) / NarrowRow) + index / NarrowRow;
        return new(5 + index % NarrowRow * (size + 3), 68 + row * (size + 2));
    }

    /// <summary>
    /// The one aura tooltip, for your own buffs and for a target's: the applied effect's text at the
    /// level it was cast at, its amounts totalled over the applied stacks, its dispel type at the right.
    /// </summary>
    public static SpellTooltipView Tooltip(uint spellId, SpellInfo? spell, SpellCatalog catalog,
        uint auraLevel, int stacks = 1, bool female = false,
        Func<string, string, string>? strings = null)
    {
        string description = spell is { } info
            ? SpellTooltipLaw.Substitute(info.AuraDescription, info, catalog, auraLevel,
                facts: new SpellTooltipFacts
                {
                    Strings = strings, Female = female,
                    Stacks = info.StackAmount > 1 ? Math.Max(1, stacks) : 1,
                }) : "";
        string type = catalog.DispelLabel(spell?.DispelType ?? 0);
        // Aura text describes the applied effect; cast cost/range/cooldown are not aura properties.
        return new(spell?.Name ?? $"Spell {spellId}", type, null, null, null, null, description);
    }
}
