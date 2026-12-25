namespace MSUIClient.Engine.UI;

/// <summary>
/// Which items are locked: greyed, and deaf to clicks. A lock belongs to the item, not to the
/// slot it lies in, and lasts until the server's answer shows.
/// </summary>
public static class ItemLockLaw
{
    /// <summary>
    /// Only a request the server never answers at all runs into this. An answer always moves the
    /// item, changes its count or comes back as a refusal.
    /// </summary>
    public const double NoAnswerSeconds = 15;

    public static bool StillPending(ulong lockedGuid, uint lockedCount, ulong guidInSlot,
        uint countInSlot, double ageSeconds) =>
        guidInSlot == lockedGuid && countInSlot == lockedCount && ageSeconds <= NoAnswerSeconds;

    /// <summary>Held by a window: opened for its loot, attached to a mail, up for auction, or in a trade.</summary>
    public static bool HeldByWindow(ulong item, ulong lootSource, ulong mailAttachment,
        ulong auctionItem, IEnumerable<ulong> tradeItems) =>
        item != 0 && (item == lootSource || item == mailAttachment || item == auctionItem ||
            tradeItems.Contains(item));
}
