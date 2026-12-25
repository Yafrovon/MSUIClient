namespace MSUIClient.Engine.UI;

/// <summary>
/// Frozen build-5875 group-state laws that are observable outside the PartyFrame renderer:
/// roster-diff system lines, packet-specific notices, command feedback, and raid-target state.
/// </summary>
public static class GroupUiLaw
{
    public const uint OperationInvite = 0;
    public const uint OperationLeave = 2;

    public const uint ResultOk = 0;
    public const uint ResultBadPlayerName = 1;
    public const uint ResultTargetNotInGroup = 2;
    public const uint ResultGroupFull = 3;
    public const uint ResultAlreadyInGroup = 4;
    public const uint ResultNotInGroup = 5;
    public const uint ResultNotLeader = 6;
    public const uint ResultWrongFaction = 7;
    public const uint ResultIgnoringYou = 8;

    /// <summary>One system line of a roster change: its GlobalStrings key and the text for its %s.
    /// An argument that is itself a key (an item quality) is looked up first.</summary>
    public readonly record struct Notice(string Key, string Argument = "", bool ArgumentIsKey = false);

    /// <summary>
    /// What one SMSG_GROUP_LIST says. Members are named only against a group that was already held:
    /// a list that seats us into someone's group names nobody, a group we just founded names its
    /// first member, and our own exit is announced by its own opcode. A raid has its own wording and
    /// a line for ourselves.
    /// </summary>
    public static IReadOnlyList<Notice> RosterLines(byte previousGroupType,
        IReadOnlyList<PartyRosterWireMember> previousMembers, PartyRosterWire current, ulong ownGuid)
    {
        bool leaving = current.LeaderGuid == 0;
        bool raid = !leaving && current.GroupType == 1;
        bool raidHeld = previousGroupType == 1;
        bool held = raidHeld || previousMembers.Count > 0;
        IEnumerable<string> arrived = Except(current.Members, previousMembers);
        IEnumerable<string> gone = Except(previousMembers, current.Members);
        var lines = new List<Notice>();

        if (raid)
        {
            if (!raidHeld) lines.Add(new("ERR_RAID_YOU_JOINED"));
            else
            {
                lines.AddRange(arrived.Select(name => new Notice("ERR_RAID_MEMBER_ADDED_S", name)));
                lines.AddRange(gone.Select(name => new Notice("ERR_RAID_MEMBER_REMOVED_S", name)));
            }
            return lines;
        }
        if (raidHeld) lines.Add(new("ERR_RAID_YOU_LEFT"));
        else if (held && !leaving)
        {
            lines.AddRange(arrived.Select(name => new Notice("ERR_JOINED_GROUP_S", name)));
            lines.AddRange(gone.Select(name => new Notice("ERR_LEFT_GROUP_S", name)));
        }
        else if (!held && !leaving && current.LeaderGuid == ownGuid && current.Members.Length > 0)
            lines.Add(new("ERR_JOINED_GROUP_S", current.Members[^1].Name));
        return lines;
    }

    /// <summary>The join chime belongs to the party seats: anyone seated when we enter a group, or a
    /// newcomer to a party we were in. A raid arrival is silent.</summary>
    public static bool RosterChimes(byte previousGroupType,
        IReadOnlyList<PartyRosterWireMember> previousMembers, PartyRosterWire current)
    {
        if (current.LeaderGuid == 0) return false;
        bool held = previousGroupType == 1 || previousMembers.Count > 0;
        return (!held || current.GroupType != 1) && current.Members.Any(member =>
            ((member.MemberFlags ^ current.OwnFlags) & 0x7f) == 0 &&
            !previousMembers.Any(old => old.Guid == member.Guid));
    }

    /// <summary>The loot rules a list changed, in the client's order: method, master, threshold. A
    /// list without members carries no loot tail and says nothing.</summary>
    public static IReadOnlyList<Notice> LootLines(uint method, ulong master, uint threshold,
        PartyRosterWire current, string? masterName)
    {
        var lines = new List<Notice>();
        if (current.LeaderGuid == 0 || current.Members.Length == 0) return lines;
        if (method != current.LootMethod && current.LootMethod < LootMethodKeys.Length)
            lines.Add(new(LootMethodKeys[current.LootMethod]));
        if (master != current.MasterLooterGuid && current.MasterLooterGuid != 0 &&
            current.LootMethod == 2 && !string.IsNullOrEmpty(masterName))
            lines.Add(new("ERR_NEW_LOOT_MASTER_S", masterName));
        if (threshold != current.LootThreshold)
            lines.Add(new("ERR_SET_LOOT_THRESHOLD_S",
                $"ITEM_QUALITY{current.LootThreshold}_DESC", ArgumentIsKey: true));
        return lines;
    }

    private static readonly string[] LootMethodKeys =
    [
        "ERR_SET_LOOT_FREEFORALL", "ERR_SET_LOOT_ROUNDROBIN", "ERR_SET_LOOT_MASTER",
        "ERR_SET_LOOT_GROUP", "ERR_SET_LOOT_NBG",
    ];

    /// <param name="globalString">GlobalStrings by key, with a fallback for a missing file.</param>
    public static string Text(in Notice notice, Func<string, string, string> globalString)
    {
        string argument = notice.ArgumentIsKey
            ? globalString(notice.Argument, notice.Argument) : notice.Argument;
        string template = globalString(notice.Key, notice.Key switch
        {
            "ERR_JOINED_GROUP_S" => "%s joins the party.",
            "ERR_LEFT_GROUP_S" => "%s leaves the party.",
            "ERR_RAID_MEMBER_ADDED_S" => "%s has joined the raid group",
            "ERR_RAID_MEMBER_REMOVED_S" => "%s has left the raid group",
            "ERR_RAID_YOU_JOINED" => "You have joined a raid group",
            "ERR_RAID_YOU_LEFT" => "You have left the raid group",
            _ => notice.Argument.Length == 0 ? notice.Key : notice.Key + ": %s",
        });
        return template.Replace("%s", argument, StringComparison.Ordinal);
    }

    private static IEnumerable<string> Except(IReadOnlyList<PartyRosterWireMember> of,
        IReadOnlyList<PartyRosterWireMember> without) =>
        of.Where(member => !without.Any(other => other.Guid == member.Guid))
            .Select(member => member.Name);

    public static string InvitedLine(string inviter) =>
        $"{inviter} has invited you to join a group.";

    public static string DeclinedLine(string name) =>
        $"{name} declines your group invitation.";

    public static string UninvitedLine => "You have been removed from the group.";

    public static string[] DestroyedLines(bool inGroup) => inGroup
        ? ["Your group has been disbanded."]
        : [];

    public static string LeaderChangedLine(string name, string? ownName) =>
        string.Equals(name, ownName, StringComparison.Ordinal)
            ? "You are now the group leader."
            : $"{name} is now the group leader.";

    public static string[] CommandResultLines(PartyCommandResultWire wire)
    {
        if (wire.Result == ResultOk)
        {
            return wire.Operation switch
            {
                // Turning a party into a raid answers with this same result and no name: nothing to say.
                OperationInvite when wire.Member.Length == 0 => [],
                OperationInvite => [$"You have invited {wire.Member} to join your group."],
                OperationLeave => ["You leave the group."],
                _ => [],
            };
        }

        string line = wire.Result switch
        {
            ResultBadPlayerName => $"Cannot find '{wire.Member}'.",
            ResultTargetNotInGroup => $"{wire.Member} is not in your party.",
            ResultGroupFull => "Your party is full.",
            ResultAlreadyInGroup => $"{wire.Member} is already in a group.",
            ResultNotInGroup => "You aren't in a party.",
            ResultNotLeader => "You are not the party leader.",
            ResultWrongFaction => "Target is not part of your alliance.",
            ResultIgnoringYou => $"{wire.Member} is ignoring you.",
            _ => $"Party command failed ({wire.Result}).",
        };
        return [line];
    }

    public static void ApplyRaidTarget(ulong[] board, byte icon, ulong guid)
    {
        ArgumentNullException.ThrowIfNull(board);
        if (icon < board.Length) board[icon] = guid;
    }

    public static void ApplyRaidTargetList(ulong[] board,
        IReadOnlyList<PartyRaidTargetEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(board);
        Array.Clear(board);
        foreach (PartyRaidTargetEntry entry in entries)
            ApplyRaidTarget(board, entry.Icon, entry.Guid);
    }

    /// <summary>Lua-facing raid mark scale: 1..8, or zero when unmarked.</summary>
    public static byte RaidTargetIndex(IReadOnlyList<ulong> board, ulong guid)
    {
        if (guid == 0) return 0;
        for (int i = 0; i < board.Count; i++)
            if (board[i] == guid) return checked((byte)(i + 1));
        return 0;
    }
}
