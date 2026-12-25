namespace MSUIClient.Engine.UI;

/// <summary>What a trade click, a trade status and the trade distance mean in build 5875.</summary>
public static class TradeOfferLaw
{
    public enum SlotAction { Arm, Place, TakeBack }
    public enum LineKind { Error, Info, Chat }
    public readonly record struct Line(string Key, LineKind Kind);

    /// <summary>The "will not be traded" slot, which the partner may enchant.</summary>
    public const int EnchantSlot = 6;

    /// <summary>The wire slot in a bounced offer that means the money.</summary>
    public const byte MoneySlot = 0xff;

    /// <summary>TARGET_FLAG_TRADE_ITEM: the packed guid after it is the trade slot.</summary>
    public const ushort TargetTradeItem = 0x1000;

    /// <summary>The server's own trade distance; past it an accept is refused.</summary>
    public const float LeashDistance = 11.11f;

    public static bool LeashBroken(bool partnerPresent, float distanceSquared) =>
        !partnerPresent || distanceSquared > LeashDistance * LeashDistance;

    /// <summary>A held item goes into the slot, also over another; a bare click takes one back.</summary>
    public static SlotAction Click(bool holdingItem, bool filled) =>
        holdingItem ? SlotAction.Place : filled ? SlotAction.TakeBack : SlotAction.Arm;

    /// <summary>First free slot that changes hands, or -1.</summary>
    public static int FirstFreeSlot(IReadOnlyList<bool> filled)
    {
        for (int slot = 0; slot < EnchantSlot && slot < filled.Count; slot++)
            if (!filled[slot]) return slot;
        return -1;
    }

    /// <summary>The server drops an offer above the purse without a word, so it is never sent.</summary>
    public static int OfferedMoney(int wanted, uint purse) =>
        (int)Math.Min((uint)Math.Max(0, wanted), Math.Min(purse, int.MaxValue));

    /// <summary>Each column shows the spell the OTHER side cast on its last slot.</summary>
    public static uint EnchantOnColumn(bool mine, uint castByMe, uint castByPartner) =>
        mine ? castByPartner : castByMe;

    /// <summary>
    /// Busy and ignoring name the partner, and only for the side that asked: the one who refused
    /// gets the same status back. Everything else speaks to whoever receives it.
    /// </summary>
    public static Line? StatusLine(uint status, uint result, byte side, bool weAsked) => status switch
    {
        3 => new("ERR_TRADE_CANCELLED", LineKind.Info),
        8 => new("ERR_TRADE_COMPLETE", LineKind.Info),
        12 => CloseReason(result, side) is { } key ? new Line(key, LineKind.Error) : null,
        0 or 5 or 14 => weAsked && TradeFrameUiLaw.ErrorForStatus(status) is { } named
            ? new Line(named.GlobalStringKey, LineKind.Chat) : null,
        _ => TradeFrameUiLaw.ErrorForStatus(status) is { } error
            ? new Line(error.GlobalStringKey, LineKind.Error) : null,
    };

    /// <summary>Why the server closed the window. The side byte says whose bags it speaks of.</summary>
    public static string? CloseReason(uint result, byte side) => (result, side) switch
    {
        (0, _) => null,
        (4, 0) => "ERR_TRADE_TARGET_BAG_FULL",
        (4, _) => "ERR_TRADE_BAG_FULL",
        (17, 0) => "ERR_TRADE_MAX_COUNT_EXCEEDED",
        (17, _) => "ERR_TRADE_TARGET_MAX_COUNT_EXCEEDED",
        (28, 0) => "ERR_SPELL_FAILED_REAGENTS_GENERIC",
        (28, _) => null,
        _ => result <= byte.MaxValue && !InventoryErrorUiLaw.IsSilent((byte)result)
            ? InventoryErrorUiLaw.GlobalStringKey((byte)result) : null,
    };

    /// <summary>
    /// The server reports these two without always ending its own side of the trade, which would
    /// leave both players unable to trade again. Leaving is then ours to say.
    /// </summary>
    public static bool AnswerWithCancel(uint status) => status is 3 or 12;
}
