using MSUIClient.Formats;

namespace MSUIClient.Engine.UI;

/// <summary>
/// What a trainer row is about. The row carries a teaching spell; the player wants to read about
/// the spell it teaches, or about the item when that spell makes one.
/// </summary>
public static class TrainerServiceDetailLaw
{
    public const uint TradeSkillTrainerType = 2;
    public const uint TradeSkillAttribute = 0x20;

    public delegate bool SpellLookup(uint id, out SpellInfo spell);

    /// <summary>The spell taught by the first teaching effect that names a known one.</summary>
    public static SpellInfo? Taught(in SpellInfo wire, SpellLookup lookup)
    {
        int count = Math.Min(wire.EffectIds?.Length ?? 0, wire.EffectTriggerSpells?.Length ?? 0);
        for (int i = 0; i < count; i++)
            if (wire.EffectIds![i] is 36 or 57 && wire.EffectTriggerSpells![i] != 0 &&
                lookup(wire.EffectTriggerSpells[i], out SpellInfo taught)) return taught;
        return null;
    }

    public static bool ShowsProduct(in SpellInfo taught) => (taught.Attributes & TradeSkillAttribute) != 0;

    /// <summary>
    /// The teaching spell's own text, else the taught spell's, else the made item's. A riding
    /// lesson already learned never shows its own sales text.
    /// </summary>
    public static string Description(uint trainerType, byte state, in SpellInfo wire, SpellInfo? taught,
        string productText, Func<SpellInfo, string> expand)
    {
        bool own = trainerType != TrainerFrameUiLaw.MountTrainerType || state != TrainerFrameUiLaw.UsedState;
        if (own && !string.IsNullOrWhiteSpace(wire.Description)) return expand(wire);
        if (taught is { } spell && !string.IsNullOrWhiteSpace(spell.Description)) return expand(spell);
        return trainerType == TradeSkillTrainerType && productText.Length > 0 ? productText : expand(wire);
    }
}
