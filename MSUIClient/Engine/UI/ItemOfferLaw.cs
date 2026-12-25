namespace MSUIClient.Engine.UI;

/// <summary>
/// Which items the trade, mail and auction windows refuse before anything is sent. Each refusal is
/// one the server also makes, so nothing it would take is ever blocked here. Results are
/// GlobalStrings keys; null means the item may go.
/// </summary>
public static class ItemOfferLaw
{
    public enum Window { Trade, Mail, Auction }

    public const uint ConjuredFlag = 0x2;

    /// <param name="Bonding">The template's bonding: 4 and 5 are quest items.</param>
    /// <param name="Timed">This copy carries a running-out time.</param>
    /// <param name="WornBag">It sits in one of the four bag slots.</param>
    public readonly record struct Item(uint Bonding, uint TemplateFlags, bool Timed, bool Bound,
        bool BagWithItems, bool WornBag);

    public static string? Refusal(Window window, in Item item, bool keptByOwner = false)
    {
        // The seventh trade slot never changes hands, so the server takes any item there.
        if (window == Window.Trade && keptByOwner) return null;
        if (item.Bound)
            return (window, item.Bonding is 4 or 5) switch
            {
                (Window.Trade, true) => "ERR_TRADE_QUEST_ITEM",
                (Window.Trade, false) => "ERR_TRADE_BOUND_ITEM",
                (Window.Mail, true) => "ERR_MAIL_QUEST_ITEM",
                (Window.Mail, false) => "ERR_MAIL_BOUND_ITEM",
                (_, true) => "ERR_AUCTION_QUEST_ITEM",
                _ => "ERR_AUCTION_BOUND_ITEM",
            };
        // Conjured and timed items may be traded, but neither mailed nor auctioned.
        if (window != Window.Trade && ((item.TemplateFlags & ConjuredFlag) != 0 || item.Timed))
            return window == Window.Mail ? "ERR_MAIL_CONJURED_ITEM" : "ERR_AUCTION_CONJURED_ITEM";
        if (item.BagWithItems)
            return window switch
            {
                Window.Trade => "ERR_TRADE_BAG",
                Window.Mail => "ERR_MAIL_BAG",
                _ => "ERR_AUCTION_BAG",
            };
        if (item.WornBag)
            return "ERR_TRADE_EQUIPPED_BAG";   // the archives have this one sentence for all three
        return null;
    }
}
