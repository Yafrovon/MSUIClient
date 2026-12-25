namespace MSUIClient.Engine.UI;

public enum ClientSlashCommand
{
    Target, Assist, Yield, Time, ChatLog, CombatLog,
    Friends, RemoveFriend, Ignore, Unignore,
    GuildInvite, GuildRemove, GuildPromote, GuildDemote, GuildLeader, GuildQuit, GuildDisband,
    GuildMotd, GuildRoster, GuildInfo, GuildWho,
}

/// <summary>
/// The GlobalStrings SLASH_* aliases of the stock verbs that target, manage friends and run a
/// guild. This is their one table: the chat dispatcher resolves through it and the Macro Book's
/// linter reads the same names.
/// </summary>
public static class ClientSlashCommandLaw
{
    public static readonly IReadOnlyDictionary<string, ClientSlashCommand> Aliases =
        new Dictionary<string, ClientSlashCommand>(StringComparer.OrdinalIgnoreCase)
        {
            ["/target"] = ClientSlashCommand.Target, ["/tar"] = ClientSlashCommand.Target,
            ["/assist"] = ClientSlashCommand.Assist, ["/a"] = ClientSlashCommand.Assist,
            ["/yield"] = ClientSlashCommand.Yield, ["/concede"] = ClientSlashCommand.Yield,
            ["/forfeit"] = ClientSlashCommand.Yield,
            ["/time"] = ClientSlashCommand.Time,
            ["/chatlog"] = ClientSlashCommand.ChatLog,
            ["/combatlog"] = ClientSlashCommand.CombatLog,
            ["/friend"] = ClientSlashCommand.Friends, ["/friends"] = ClientSlashCommand.Friends,
            ["/addfriend"] = ClientSlashCommand.Friends,
            ["/removefriend"] = ClientSlashCommand.RemoveFriend,
            ["/remfriend"] = ClientSlashCommand.RemoveFriend,
            ["/ignore"] = ClientSlashCommand.Ignore, ["/addignore"] = ClientSlashCommand.Ignore,
            ["/unignore"] = ClientSlashCommand.Unignore,
            ["/ginvite"] = ClientSlashCommand.GuildInvite,
            ["/guildinvite"] = ClientSlashCommand.GuildInvite,
            ["/gremove"] = ClientSlashCommand.GuildRemove,
            ["/guildremove"] = ClientSlashCommand.GuildRemove,
            ["/gpromote"] = ClientSlashCommand.GuildPromote,
            ["/guildpromote"] = ClientSlashCommand.GuildPromote,
            ["/gdemote"] = ClientSlashCommand.GuildDemote,
            ["/guilddemote"] = ClientSlashCommand.GuildDemote,
            ["/gleader"] = ClientSlashCommand.GuildLeader,
            ["/guildleader"] = ClientSlashCommand.GuildLeader,
            ["/gquit"] = ClientSlashCommand.GuildQuit, ["/guildquit"] = ClientSlashCommand.GuildQuit,
            ["/gdisband"] = ClientSlashCommand.GuildDisband,
            ["/guilddisband"] = ClientSlashCommand.GuildDisband,
            ["/gmotd"] = ClientSlashCommand.GuildMotd, ["/guildmotd"] = ClientSlashCommand.GuildMotd,
            ["/groster"] = ClientSlashCommand.GuildRoster,
            ["/guildroster"] = ClientSlashCommand.GuildRoster,
            ["/ginfo"] = ClientSlashCommand.GuildInfo, ["/guildinfo"] = ClientSlashCommand.GuildInfo,
            ["/glist"] = ClientSlashCommand.GuildWho, ["/gwho"] = ClientSlashCommand.GuildWho,
            ["/whoguild"] = ClientSlashCommand.GuildWho,
        };

    public static ClientSlashCommand? Resolve(string command) =>
        Aliases.TryGetValue(command, out ClientSlashCommand verb) ? verb : null;
}

/// <summary>
/// The 1.12 client's one by-name search, behind /target, /assist and an emote's name. A whole name
/// wins; otherwise the longest common beginning does ("/target Rag" and "/target Ragnar" both find
/// Ragnaros), and between equals the nearer unit. A group member out of sight takes part at
/// <see cref="UnseenDistance"/>, so any unit in sight with an equal match is preferred.
/// </summary>
public static class UnitNameSearchLaw
{
    public const float UnseenDistance = float.MaxValue;

    public readonly record struct Candidate(ulong Guid, string Name, float DistanceSquared);

    public static ulong Resolve(string query, IEnumerable<Candidate> candidates)
    {
        string wanted = query.Trim();
        if (wanted.Length == 0) return 0;
        (bool Exact, int Prefix, float Distance, ulong Guid) best = default;
        foreach (Candidate unit in candidates)
        {
            if (unit.Guid == 0 || unit.Name.Length == 0) continue;
            bool exact = wanted.Equals(unit.Name, StringComparison.OrdinalIgnoreCase);
            int prefix = CommonPrefix(wanted, unit.Name);
            if (prefix == 0) continue;
            bool better = best.Guid == 0 ||
                (exact != best.Exact ? exact
                    : prefix != best.Prefix ? prefix > best.Prefix
                    : unit.DistanceSquared != best.Distance ? unit.DistanceSquared < best.Distance
                    : unit.Guid < best.Guid);
            if (better) best = (exact, prefix, unit.DistanceSquared, unit.Guid);
        }
        return best.Guid;
    }

    /// <summary>The GlobalStrings key of a search that found nobody; both are red errors.</summary>
    public static string MissKey(string query) =>
        query.Trim().Length == 0 ? "ERR_GENERIC_NO_TARGET" : "ERR_UNIT_NOT_FOUND";

    private static int CommonPrefix(string left, string right)
    {
        int count = Math.Min(left.Length, right.Length);
        int i = 0;
        while (i < count && char.ToUpperInvariant(left[i]) == char.ToUpperInvariant(right[i])) i++;
        return i;
    }
}
