using MSUIClient.Formats;

namespace MSUIClient.Engine.UI;

/// <summary>
/// The lock lines of an item or a world object: "Locked", then what its first requirement slot
/// asks for, coloured by what the driven body can open.
/// </summary>
public static class LockTooltipLaw
{
    /// <summary>The colour of a requirement against a skill: the same steps as a recipe's difficulty.</summary>
    public static GameTooltipTextTone SkillTone(uint required, int points) => (points - (long)required) switch
    {
        < 0 => GameTooltipTextTone.Red,
        < 25 => GameTooltipTextTone.SkillOrange,
        < 50 => GameTooltipTextTone.SkillYellow,
        < 100 => GameTooltipTextTone.LockOpen,
        _ => GameTooltipTextTone.SkillGray,
    };

    private static GameTooltipTextTone LockedTone(in GameObjectLockOutcome outcome, GameObjectLockMatch? tried) =>
        outcome.Kind switch
        {
            GameObjectLockOutcomeKind.Unmet => GameTooltipTextTone.Red,
            GameObjectLockOutcomeKind.OpenBySpell when tried is { } match =>
                SkillTone(match.Required, match.Points),
            _ => GameTooltipTextTone.LockOpen,
        };

    /// <summary>
    /// A world object says "Locked" only while its locked flag is up. The second line is the first
    /// lock slot's when that slot applies in the object's present state: a key by name, a skill by
    /// its lock type. A flag-locked door never names a lockpicking the player lacks.
    /// </summary>
    public static List<GameTooltipGameObjectLine> ObjectLines(IReadOnlyList<LockSlot> slots,
        uint state, bool flagLocked, in GameObjectLockOutcome outcome, GameObjectLockMatch? tried,
        Func<uint, string?> itemName, Func<uint, string?> lockTypeName, Func<string, string, string> strings)
    {
        var lines = new List<GameTooltipGameObjectLine>();
        if (flagLocked) lines.Add(new(strings("LOCKED", "Locked"), LockedTone(outcome, tried)));
        if (slots.Count == 0 || !slots[0].Available(state, flagLocked)) return lines;
        if (slots[0].KeyType == LockCatalog.KeySkill && tried is null)
        {
            if (!flagLocked)
                lines.Add(new(Requires("LOCKED_WITH_SPELL", TypeName(slots[0], lockTypeName, strings), strings),
                    GameTooltipTextTone.Red));
        }
        else if (Requirement(slots[0], tried, itemName, lockTypeName, strings) is { } line) lines.Add(line);
        return lines;
    }

    /// <summary>A lockbox in a bag. Its slots have no state to wait for, and a warrior is told nothing.</summary>
    public static List<GameTooltipGameObjectLine> ItemLines(IReadOnlyList<LockSlot> slots,
        in GameObjectLockOutcome outcome, GameObjectLockMatch? tried,
        Func<uint, string?> itemName, Func<uint, string?> lockTypeName, Func<string, string, string> strings)
    {
        var lines = new List<GameTooltipGameObjectLine>
            { new(strings("LOCKED", "Locked"), LockedTone(outcome, tried)) };
        if (slots.Count > 0 && Requirement(slots[0], tried, itemName, lockTypeName, strings) is { } line)
            lines.Add(line);
        return lines;
    }

    private static GameTooltipGameObjectLine? Requirement(in LockSlot slot, GameObjectLockMatch? tried,
        Func<uint, string?> itemName, Func<uint, string?> lockTypeName, Func<string, string, string> strings) =>
        slot.KeyType switch
        {
            LockCatalog.KeyItem when itemName(slot.Index) is { Length: > 0 } key =>
                new(Requires("LOCKED_WITH_ITEM", key, strings), GameTooltipTextTone.White),
            LockCatalog.KeySkill when tried is { } match =>
                new(Requires("LOCKED_WITH_SPELL_KNOWN", TypeName(slot, lockTypeName, strings), strings),
                    SkillTone(match.Required, match.Points)),
            _ => null,
        };

    private static string TypeName(in LockSlot slot, Func<uint, string?> lockTypeName,
        Func<string, string, string> strings) =>
        lockTypeName(slot.Index) is { Length: > 0 } name ? name : strings("UNKNOWN", "Unknown");

    private static string Requires(string key, string what, Func<string, string, string> strings) =>
        SpellTooltipLaw.Format(strings(key, "Requires %s"), what);
}
