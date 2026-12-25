using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient.Engine.UI;

/// <summary>
/// The words and numbers of floating combat text: outcome words, the "(N absorbed)" part of a hit
/// that was only partly stopped, and the sign and scale of power changes.
/// </summary>
public static class CombatTextLaw
{
    public delegate string Strings(string key, string fallback);

    // SpellMissInfo 1..11. 0 is "no miss" and has no word.
    private static readonly string[] Words =
    [
        "Miss", "Resist", "Dodge", "Parry", "Block", "Evade", "Immune", "Immune", "Deflect", "Absorb", "Reflect",
    ];

    public static string? MissWord(byte code) => code is >= 1 and <= 11 ? Words[code - 1] : null;

    /// <summary>What a hit that did nothing says: the first of absorbed, blocked, resisted, or nothing.</summary>
    public static string? StoppedWord(uint absorb, int resist, uint blocked) =>
        absorb > 0 ? MissWord(10) : blocked > 0 ? MissWord(5) : resist > 0 ? MissWord(2) : null;

    /// <summary>
    /// The part of a hit that got stopped, e.g. "(20 resisted)": 1.12 names one only, resisted before
    /// blocked before absorbed. A negative resist is a vulnerability, not a reduction.
    /// </summary>
    public static string PartialSuffix(uint absorb, int resist, uint blocked, Strings? strings)
    {
        (string Key, string Fallback, uint Amount) part =
            resist > 0 ? ("RESIST_TRAILER", " (%d resisted)", (uint)resist)
            : blocked > 0 ? ("BLOCK_TRAILER", " (%d blocked)", blocked)
            : absorb > 0 ? ("ABSORB_TRAILER", " (%d absorbed)", absorb)
            : ("", "", 0);
        return part.Amount == 0 ? ""
            : ChatNoticeLaw.Printf(strings?.Invoke(part.Key, part.Fallback) ?? part.Fallback, part.Amount);
    }

    /// <summary>Damage taken: the number with its stopped part, or the word when nothing got through.</summary>
    public static string? Taken(uint damage, uint absorb, int resist, uint blocked, bool partial, Strings? strings) =>
        damage > 0
            ? $"-{damage}{(partial ? PartialSuffix(absorb, resist, blocked, strings) : "")}"
            : StoppedWord(absorb, resist, blocked);

    /// <summary>Rage travels in tenths. Happiness is no combat text.</summary>
    public static string? Power(uint power, uint amount, bool lost)
    {
        uint shown = power switch { 1 => amount / 10, 4 => 0, _ => amount };
        return shown == 0 ? null : $"{(lost ? '-' : '+')}{shown}";
    }

    public static string Reputation(string faction, int change) =>
        $"({faction} {(change > 0 ? "+" : "")}{change})";
}

/// <summary>
/// Which of the known reactive spells (Overpower, Revenge, Riposte...) just became usable. One entry
/// per spell name, its highest known rank; the first look at a spell book only takes the baseline.
/// </summary>
public sealed class ReactiveSpellWatch
{
    /// <summary>AttributesEx4 bit 9: the client announces the spell when it lights up.</summary>
    public const uint Announces = 0x200;

    private readonly Dictionary<string, bool> _usable = [];
    private ulong _body;

    public static bool IsReactive(in SpellInfo spell) => (spell.AttributesEx4 & Announces) != 0;

    public List<string> Refresh(ulong body, IEnumerable<SpellInfo> known, Func<SpellInfo, bool> usable)
    {
        if (body != _body) _usable.Clear();
        _body = body;
        var lit = new List<string>();
        foreach (SpellInfo spell in known.Where(spell => IsReactive(spell)).GroupBy(spell => spell.Name)
                     .Select(ranks => ranks.MaxBy(spell => SpellbookLaw.LeadingRankNumber(spell.Rank))))
        {
            bool now = usable(spell);
            if (now && _usable.TryGetValue(spell.Name, out bool before) && !before) lit.Add(spell.Name);
            _usable[spell.Name] = now;
        }
        return lit;
    }
}
