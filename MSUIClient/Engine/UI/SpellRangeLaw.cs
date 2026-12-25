using MSUIClient.Formats;

namespace MSUIClient.Engine.UI;

/// <summary>One end of a range test.</summary>
/// <param name="Reach">UNIT_FIELD_COMBATREACH.</param>
/// <param name="ChasesAtRunSpeed">Moving forward, sideways or in a jump, faster than twice walk speed.</param>
public readonly record struct SpellRangeUnit(float Reach, bool IsPlayer = false, bool ChasesAtRunSpeed = false);

/// <summary>
/// The 1.12 min/max range of a spell between two units, shared by the press refusal and the action
/// button. When both units run, the melee row (and any spell on a player) reaches 2.6667 yd further.
/// </summary>
public static class SpellRangeLaw
{
    public const float MeleeReachAdd = 1.3333f;
    public const float MeleeFloor = 5f;
    public const float MovingBonus = 2.6667f;
    public const float OnNextSwingMax = 100f;
    /// <summary>Forward, both strafes and the jump bit; backward does not count.</summary>
    public const uint MovingFlags = 0x200D;

    public static bool ChasesAtRunSpeed(uint moveFlags, float speed, float walkSpeed) =>
        (moveFlags & MovingFlags) != 0 && speed > 2f * walkSpeed;

    /// <summary>The reach in yards, or null when the row does not limit the spell.</summary>
    /// <param name="row">The SpellRange row after the caster's own range modifiers.</param>
    /// <param name="rangedModRange">The worn ranged item's percentage, when known.</param>
    public static (float Min, float Max)? Bounds(in SpellInfo spell, SpellRangeRow row,
        in SpellRangeUnit caster, in SpellRangeUnit target, float? rangedModRange = null)
    {
        if (spell.OnNextSwing) return (0f, OnNextSwingMax);
        float min, max;
        if (row.Melee)
        {
            min = 0f;
            max = MathF.Max(caster.Reach + target.Reach + MeleeReachAdd, MeleeFloor);
        }
        else
        {
            if (row.Min <= 0f && row.Max <= 0f) return null;
            float reach = caster.Reach + target.Reach;
            max = row.Max + reach;
            min = row.Min != 0f ? row.Min + reach : 0f;
        }
        if (caster.ChasesAtRunSpeed && target.ChasesAtRunSpeed && (row.Melee || target.IsPlayer))
            max += MovingBonus;
        // Bows, guns, wands and thrown weapons all carry 100. A zero (relics) would forbid the
        // shot outright, which is the server's call to make.
        if ((spell.Attributes & 0x2) != 0 && caster.IsPlayer && rangedModRange is > 0f)
            max *= rangedModRange.Value * .01f;
        return (min, max);
    }
}
