namespace MSUIClient.Engine.UI;

/// <summary>
/// The Who list's sort: every column with the direction it was left in, the last clicked first and
/// the older ones deciding its ties. A click on the column already in front turns it around.
/// </summary>
public sealed class FriendsWhoSortChain
{
    /// <summary>One result with the names the list shows for its numbers, "" when unknown.</summary>
    public readonly record struct Row(
        FriendsFrameUiLaw.WhoEntry Entry, string Class, string Race, string Zone);

    private readonly List<(FriendsWhoSort Column, bool Reversed)> _chain =
    [
        (FriendsWhoSort.Zone, false), (FriendsWhoSort.Level, false), (FriendsWhoSort.Class, false),
        (FriendsWhoSort.Name, false), (FriendsWhoSort.Guild, false), (FriendsWhoSort.Race, false),
    ];

    public void Click(FriendsWhoSort column)
    {
        int at = _chain.FindIndex(link => link.Column == column);
        bool reversed = _chain[at].Reversed ^ at == 0;
        _chain.RemoveAt(at);
        _chain.Insert(0, (column, reversed));
    }

    public FriendsFrameUiLaw.WhoEntry[] Order(IEnumerable<Row> rows) =>
        rows.Order(Comparer<Row>.Create(Compare)).Select(row => row.Entry).ToArray();

    private int Compare(Row a, Row b)
    {
        foreach ((FriendsWhoSort column, bool reversed) in _chain)
        {
            int order = column switch
            {
                FriendsWhoSort.Level => a.Entry.Level.CompareTo(b.Entry.Level),
                FriendsWhoSort.Class => Names(a.Class, b.Class),
                FriendsWhoSort.Race => Names(a.Race, b.Race),
                FriendsWhoSort.Zone => Names(a.Zone, b.Zone),
                FriendsWhoSort.Guild => Text(a.Entry.Guild, b.Entry.Guild),
                _ => Text(a.Entry.Name, b.Entry.Name),
            };
            if (order != 0) return reversed ? -order : order;
        }
        return 0;
    }

    private static int Text(string a, string b) => StringComparer.OrdinalIgnoreCase.Compare(a, b);

    private static int Names(string a, string b) => GuildRosterSortLaw.CompareResolved(a, b);
}
