using MSUIClient.Engine.UI;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private const double AuctionListAnswerSeconds = 5;
    private readonly AuctionOutbidBook _auctionOutbid = new();
    private (uint Auction, uint Price, ulong Bidder) _auctionBidSent;
    private double _auctionListAskedUntil;

    /// <summary>The server drops a list request that arrives while it still answers another.</summary>
    private bool AuctionListPending => NowSeconds() < _auctionListAskedUntil;

    private void NoteAuctionListAsked(bool sent)
    {
        if (sent) _auctionListAskedUntil = NowSeconds() + AuctionListAnswerSeconds;
    }

    private long AuctionTimeLeft(AuctionList list, AuctionListEntry row) =>
        AuctionListLaw.Remaining(row.TimeLeftMs, NowSeconds() - list.ArrivedAt);

    private string AuctionTimeLeftText(AuctionList list, AuctionListEntry row) =>
        AuctionFrameUiLaw.TimeLeftText((uint)Math.Max(0, AuctionTimeLeft(list, row)));

    private void RemoveEndedAuctions()
    {
        foreach (AuctionList list in _auctionLists)
        {
            if (list.Rows.RemoveAll(row => AuctionListLaw.Ended(AuctionTimeLeft(list, row))) == 0) continue;
            if (list.Rows.All(row => row.Id != list.SelectedId)) list.SelectedId = 0;
        }
    }

    /// <summary>The auction is over for everybody: no list keeps offering it.</summary>
    private void RemoveAuctionRows(uint auction)
    {
        _auctionOutbid.Settled(auction);
        foreach (AuctionList list in _auctionLists)
        {
            list.Rows.RemoveAll(row => row.Id == auction);
            if (list.SelectedId == auction) list.SelectedId = 0;
        }
    }

    private void ApplyAuctionBid(uint auction, ulong bidder, uint bid, uint increment)
    {
        foreach (AuctionList list in _auctionLists)
            AuctionListLaw.ApplyBid(list.Rows, auction, bidder, bid, increment);
    }

    private uint AuctionIconTint(ItemTemplate item) =>
        _entities.TryGet(ControlledGuid, out WorldEntity actor) && ItemRequirementRefusal(item, actor) is not null
            ? 0xff1a1aff : 0xffffffff;
}
