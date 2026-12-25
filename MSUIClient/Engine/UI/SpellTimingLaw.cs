using MSUIClient.Formats;

namespace MSUIClient.Engine.UI;

public static class SpellTimingLaw
{
    private static float Factor(float value) => float.IsFinite(value) && value >= 0 ? value : 1;

    public static uint GlobalCooldownMilliseconds(in SpellInfo spell, float castSpeed)
    {
        uint duration = spell.StartRecoveryMs;
        // Player::AddGCD: only the ordinary 1.5s spell category is haste-scaled.
        if (spell.StartRecoveryCategory == 133 && duration == 1500 &&
            spell.DamageClass is not (2 or 3) && (spell.Attributes & 0x12) == 0)
            return (uint)Math.Clamp(duration * Factor(castSpeed), 1000, 1500);
        return duration;
    }

    /// <summary>
    /// SpellEntry::GetCastTime's authored leg: the base, plus the per-level term from the spell's
    /// BaseLevel, never below the row's minimum. <paramref name="level"/> is the spell-line skill
    /// over five, 0 for a caster without the line.
    /// </summary>
    public static int AuthoredCastTime(in SpellInfo spell, uint level) => spell.CastTimePerLevelMs == 0
        ? spell.CastTimeMs
        : (int)Math.Clamp(Math.Max(spell.CastTimeMs +
            spell.CastTimePerLevelMs * ((long)level - spell.BaseLevel), spell.CastTimeMinMs), 0, int.MaxValue);

    /// <summary>
    /// SpellDuration's authored leg in milliseconds: the base plus the per-level term, capped at the
    /// row's maximum. Zero or less means the effect has no duration.
    /// </summary>
    public static int AuthoredDuration(in SpellInfo spell, uint level) => spell.DurationPerLevelMs == 0
        ? spell.DurationMs
        : (int)Math.Clamp(Math.Min(spell.DurationMs +
            spell.DurationPerLevelMs * ((long)level - spell.BaseLevel), spell.DurationMaxMs),
            int.MinValue, int.MaxValue);

    public static int CastTimeMilliseconds(in SpellInfo spell, float castSpeed)
    {
        if (spell.CastTimeMs <= 0) return 0;
        // Ability/tradeskill timing follows other core branches, not UNIT_MOD_CAST_SPEED.
        if ((spell.Attributes & 0x30) != 0) return spell.CastTimeMs;
        return (int)Math.Clamp((double)spell.CastTimeMs * Factor(castSpeed), 0, int.MaxValue);
    }
}
