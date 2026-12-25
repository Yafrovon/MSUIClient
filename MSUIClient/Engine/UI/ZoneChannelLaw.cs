using MSUIClient.Formats;

namespace MSUIClient.Engine.UI;

/// <summary>
/// The zone-channel auto-join — the client half of a handshake the server does not perform.
/// vmangos's Player::UpdateLocalChannels is an empty function ("Updated client-side"): a client
/// that never sends CMSG_JOIN_CHANNEL sits in no channel at all, silently. Until 2026-09-01 that
/// was MSUI: "/join" worked and General / Trade / LocalDefense simply never existed.
///
/// The walk is ChatChannels.dbc's INITIAL rows composed against the player's current ZONE and
/// sent as ordinary joins; it re-runs whenever the zone (or the in-a-capital answer) changes.
/// Zone-dependent rows carry the zone name inside the channel name, so crossing a border is
/// genuinely leaving one channel and joining another — LEAVE(old) then JOIN(new), per row, under
/// the number <see cref="ChannelSlotBook"/> keeps for the row.
/// </summary>
public static class ZoneChannelLaw
{
    /// <summary>AreaTable.dbc 0x08 (vmangos AREA_FLAG_SLAVE_CAPITAL, "Allow trade channel"): the six capitals.</summary>
    public const uint AreaFlagTradeChannel = 0x08;
    /// <summary>AreaTable.dbc 0x200: the sentinel row whose name is the shared city word ("City").</summary>
    public const uint AreaFlagCityNameRow = 0x200;

    /// <summary>
    /// The rows that should hold a number, in DBC row order, composed for this zone. A row joined by
    /// default counts unless the player left it; any other only once he asked for it. The guild
    /// recruitment row joins by itself for a guildless player in a capital and then behaves like
    /// Trade. Unknown zone or missing city word joins nothing half-named.
    /// </summary>
    public static List<ZoneChannelWant> Wanted(ChatChannelsCatalog catalog, string zoneName, bool inCity,
        string? cityWord, IReadOnlyCollection<uint> left, IReadOnlyCollection<uint> joined,
        bool guilded, Func<uint, bool> numbered)
    {
        var wanted = new List<ZoneChannelWant>();
        foreach (ChatChannelsCatalog.Row row in catalog.Rows)
        {
            if (left.Contains(row.Id)) continue;
            bool byDefault = row.IsGuildRecruitment
                ? !guilded && (inCity || numbered(row.Id)) : row.IsInitial;
            if (!byDefault && !joined.Contains(row.Id)) continue;
            if (Compose(row, zoneName, cityWord) is not { } name) continue;
            wanted.Add(new(row.Id, name, !row.IsCityOnly || inCity));
        }
        return wanted;
    }

    /// <summary>The channel name of a row here; null while a needed word is unknown.</summary>
    public static string? Compose(in ChatChannelsCatalog.Row row, string zoneName, string? cityWord) =>
        row.TakesCityName && string.IsNullOrEmpty(cityWord) ||
        row.IsZoneDependent && !row.TakesCityName && string.IsNullOrEmpty(zoneName)
            ? null : row.JoinableName(zoneName, cityWord ?? "");

    /// <summary>The row a player means by "General" or by a full composed name; null for a custom
    /// channel.</summary>
    public static ChatChannelsCatalog.Row? RowFor(ChatChannelsCatalog catalog, string typed)
    {
        string shortName = ChatFrameLaw.StripChannelZone(typed);
        foreach (ChatChannelsCatalog.Row row in catalog.Rows)
            if (row.Shortcut.Length > 0 &&
                row.Shortcut.Equals(shortName, StringComparison.OrdinalIgnoreCase)) return row;
        return null;
    }
}
