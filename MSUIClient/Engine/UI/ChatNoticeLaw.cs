using System.Text;

namespace MSUIClient.Engine.UI;

/// <summary>
/// System lines the 1.12 engine composes itself rather than receiving as text: reputation, learned
/// spells, small /who answers. Every sentence comes from the player's own GlobalStrings by key; the
/// law only decides which one and with what.
/// </summary>
public static class ChatNoticeLaw
{
    /// <summary>
    /// The server tells experience, honor, a level, worn equipment and a discovery only for the
    /// logged-in character. While another body is driven the line starts with that character's name.
    /// </summary>
    public static string SessionPrefix(ulong driven, ulong session, string? sessionName) =>
        driven != 0 && session != 0 && driven != session && sessionName is { Length: > 0 }
            ? sessionName + ": " : "";

    /// <summary>GlobalStrings by key, with the text to use when the key is missing.</summary>
    public delegate string Strings(string key, string fallback);

    /// <summary>Lua string.format for the forms GlobalStrings uses: %s, %d, %02d and %1$s.</summary>
    public static string Printf(string template, params object[] values)
    {
        var result = new StringBuilder(template.Length + 32);
        int next = 0;
        for (int i = 0; i < template.Length; i++)
        {
            if (template[i] != '%' || i + 1 == template.Length) { result.Append(template[i]); continue; }
            if (template[i + 1] == '%') { result.Append('%'); i++; continue; }
            int at = i + 1, number = 0;
            bool zero = template[at] == '0';
            while (at < template.Length && char.IsAsciiDigit(template[at]))
                number = number * 10 + template[at++] - '0';
            int index = next, width = number;
            if (at < template.Length && template[at] == '$' && number > 0)
            {
                index = number - 1;
                width = 0;
                at++;
            }
            if (at >= template.Length || template[at] is not ('s' or 'd') || index >= values.Length)
            {
                result.Append('%');
                continue;
            }
            string text = Convert.ToString(values[index],
                System.Globalization.CultureInfo.InvariantCulture) ?? "";
            result.Append(width == 0 ? text : text.PadLeft(width, zero ? '0' : ' '));
            next = index + 1;
            i = at;
        }
        return result.ToString();
    }

    // ── Reputation (SMSG_SET_FACTION_STANDING) ───────────────────────────────────────────────

    public readonly record struct Standing(string Faction, int Before, int After, bool Visible);

    /// <summary>
    /// One packet's lines. The first entry is the faction that was acted on and prints the amount;
    /// the rest are its spill-over and print only a new rank. A faction the player has not met
    /// prints nothing.
    /// </summary>
    /// <param name="rank">Rank 0 (Hated) to 7 (Exalted) of a total standing.</param>
    public static List<string> Reputation(IReadOnlyList<Standing> changes, Func<int, byte> rank,
        bool female, Strings strings)
    {
        var lines = new List<string>();
        for (int i = 0; i < changes.Count; i++)
        {
            Standing change = changes[i];
            int delta = change.After - change.Before;
            if (!change.Visible || change.Faction.Length == 0 || delta == 0) continue;
            if (i == 0)
                lines.Add(delta > 0
                    ? Printf(strings("FACTION_STANDING_INCREASED", "%s reputation: +%d."), change.Faction, delta)
                    : Printf(strings("FACTION_STANDING_DECREASED", "%s reputation: -%d."), change.Faction, -delta));
            byte now = rank(change.After);
            if (now == rank(change.Before)) continue;
            string key = $"FACTION_STANDING_LABEL{now + 1}";
            string label = strings(key, "");
            if (female) label = strings(key + "_FEMALE", label);
            lines.Add(Printf(strings("FACTION_STANDING_CHANGED", "You are now %s with %s."),
                label, change.Faction));
        }
        return lines;
    }

    // ── Learned and unlearned spells ─────────────────────────────────────────────────────────

    private const uint AttributeAbility = 0x10;
    private const uint AttributeTradeSkill = 0x20;
    private const uint AttributeHidden = 0x80;

    public static string? Learned(uint attributes, string name, string rank, Strings strings)
    {
        if (name.Length == 0 || (attributes & AttributeHidden) != 0) return null;
        if ((attributes & AttributeTradeSkill) != 0)
            return Printf(strings("ERR_LEARN_RECIPE_S", "New recipe: %s."), name);
        string ranked = rank.Length == 0 ? name : $"{name} ({rank})";
        return (attributes & AttributeAbility) != 0
            ? Printf(strings("ERR_LEARN_ABILITY_S", "New ability: %s."), ranked)
            : Printf(strings("ERR_LEARN_SPELL_S", "New spell: %s."), ranked);
    }

    public static string? Unlearned(uint attributes, uint castUi, string name, Strings strings) =>
        name.Length == 0 || castUi != 0 || (attributes & (AttributeHidden | AttributeTradeSkill)) != 0
            ? null : Printf(strings("ERR_SPELL_UNLEARNED_S", "Unlearned: %s."), name);

    // ── /who ────────────────────────────────────────────────────────────────────────────────

    /// <summary>A /who typed in chat answers in chat up to this many players, else in the window.</summary>
    public const int WhoChatMaximum = 3;

    public readonly record struct WhoLine(string Name, string Guild, uint Level, string Race,
        string Class, string Zone);

    public static List<string> Who(IReadOnlyList<WhoLine> players, uint total, Strings strings)
    {
        var lines = players.Select(who => who.Guild.Length == 0
            ? Printf(strings("WHO_LIST_FORMAT", "|Hplayer:%s|h[%s]|h: %d %s %s - %s"),
                who.Name, who.Name, who.Level, who.Race, who.Class, who.Zone)
            : Printf(strings("WHO_LIST_GUILD_FORMAT", "|Hplayer:%s|h[%s]|h: %d %s %s <%s> - %s"),
                who.Name, who.Name, who.Level, who.Race, who.Class, who.Guild, who.Zone)).ToList();
        lines.Add(Printf(total == 1 ? strings("WHO_NUM_RESULTS", "%d player")
            : strings("WHO_NUM_RESULTS_P1", "%d players"), total));
        return lines;
    }
}

/// <summary>Whose death is news: the step from alive to dead of a member seen alive before. A member
/// first seen dead, or out of sight and unknown, is not.</summary>
public sealed class PartyDeathEdges
{
    private readonly HashSet<ulong> _alive = [];

    public void Clear() => _alive.Clear();

    public void Keep(IEnumerable<ulong> members) => _alive.IntersectWith(members);

    public bool Observe(ulong member, bool known, bool dead)
    {
        if (!known) return false;
        if (dead) return _alive.Remove(member);
        _alive.Add(member);
        return false;
    }
}

/// <summary>The leader's side of a ready check: the members who still owe an answer, for thirty
/// seconds or until nobody does.</summary>
public sealed class ReadyCheckTally
{
    public const double Seconds = 30;

    private readonly List<(ulong Guid, string Name)> _silent = [];
    private double _until, _settled;

    public bool Running { get; private set; }

    /// <param name="settle">The result waits at least this long, for what else it reports.</param>
    public void Start(IEnumerable<(ulong Guid, string Name)> asked, double now, double settle = 0)
    {
        _silent.Clear();
        _silent.AddRange(asked);
        _until = now + Seconds;
        _settled = now + settle;
        Running = true;
    }

    public void Stop() { Running = false; _silent.Clear(); }

    public void Answer(ulong member) => _silent.RemoveAll(row => row.Guid == member);

    /// <summary>The names still silent, once, when the check ends; empty means everyone answered.
    /// Null while it runs.</summary>
    public IReadOnlyList<string>? Finish(double now)
    {
        if (!Running || now < _settled || _silent.Count > 0 && now < _until) return null;
        string[] names = _silent.Select(row => row.Name).ToArray();
        Stop();
        return names;
    }
}
