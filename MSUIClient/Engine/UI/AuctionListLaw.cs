using MSUIClient.Net;

namespace MSUIClient.Engine.UI;

/// <summary>What happens to auction rows after they arrive: they age, end, and take new bids.</summary>
public static class AuctionListLaw
{
    /// <summary>An ended auction stays readable this long before its row goes.</summary>
    public const long EndedGraceMs = 10_000;

    /// <summary>Milliseconds left now; below zero past the end, also when the server sent it that way.</summary>
    public static long Remaining(uint wireMs, double secondsHeld) =>
        (wireMs >= AuctionFrameUiLaw.TimeLeftImplausibleMs ? wireMs - 0x1_0000_0000L : wireMs) -
        (long)(Math.Max(0, secondsHeld) * 1000);

    public static bool Ended(long remainingMs) => remainingMs < -EndedGraceMs;

    /// <summary>The one order that rows with equal sort keys always come in.</summary>
    public static IEnumerable<AuctionListEntry> InTieOrder(IEnumerable<AuctionListEntry> rows,
        Func<AuctionListEntry, string> name) =>
        rows.OrderBy(name, StringComparer.OrdinalIgnoreCase).ThenBy(row => row.Buyout)
            .ThenBy(row => row.Bid == 0 ? row.StartBid : row.Bid).ThenBy(row => row.Id);

    /// <summary>Write an accepted or newer bid into the rows held for that auction.</summary>
    public static void ApplyBid(List<AuctionListEntry> rows, uint auction, ulong bidder, uint bid, uint increment)
    {
        int index = rows.FindIndex(row => row.Id == auction);
        if (index >= 0) rows[index] = rows[index] with { Bidder = bidder, Bid = bid, MinIncrement = increment };
    }
}

/// <summary>
/// The auctions a character lost the high bid on. The server lists only the auctions it still
/// leads, and adds the ones the client names.
/// </summary>
public sealed class AuctionOutbidBook
{
    private readonly Dictionary<(ulong Bidder, uint House), List<uint>> _lost = [];

    public void Lost(ulong bidder, uint house, uint auction)
    {
        if (!_lost.TryGetValue((bidder, house), out List<uint>? ids)) _lost[(bidder, house)] = ids = [];
        if (!ids.Contains(auction)) ids.Add(auction);
    }

    /// <summary>The auction was bid on again, or is over.</summary>
    public void Settled(uint auction)
    {
        foreach (List<uint> ids in _lost.Values) ids.Remove(auction);
    }

    public IReadOnlyList<uint> For(ulong bidder, uint house) =>
        _lost.TryGetValue((bidder, house), out List<uint>? ids) ? ids : [];
}
