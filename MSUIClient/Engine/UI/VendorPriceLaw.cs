namespace MSUIClient.Engine.UI;

/// <summary>
/// What a vendor, an armourer or a flight master charges this customer, how many a purchase may
/// ask for, and which sentence a refusal shows. Vendor and trainer lists arrive with the discount
/// already in their prices; repairs and flights are priced here, by the server's own rule.
/// </summary>
public static class VendorPriceLaw
{
    /// <summary>The best price anyone can get: used when the standing is not known.</summary>
    public const float LowestMultiplier = .8f;

    /// <summary>The city factions and their battleground guards also honour the PvP rank.</summary>
    private static bool HonoursRank(uint faction) => faction is
        72 or 47 or 54 or 69 or 730 or 68 or 76 or 81 or 530 or 729;

    /// <param name="faction">The faction behind the vendor's faction template.</param>
    /// <param name="rankByte">The fourth byte of PLAYER_BYTES_3; 5 is the first real rank.</param>
    public static float Multiplier(uint faction, bool honored, byte rankByte, bool taxi)
    {
        if (faction == 0) return 1f;
        float multiplier = 1f;
        if (honored) multiplier -= .1f;
        int rank = rankByte > 4 ? rankByte - 4 : 0;
        if (!HonoursRank(faction)) return multiplier;
        if (!taxi) return rank >= 3 ? multiplier - .1f : multiplier;
        if (rank >= 2) multiplier -= .05f;
        if (rank >= 4) multiplier -= .05f;
        return multiplier;
    }

    /// <summary>One discounted price. Every item and every flight leg is rounded by itself.</summary>
    public static uint Apply(uint price, float multiplier) => (uint)(price * multiplier + .5f);

    /// <summary>
    /// True when the purse cannot cover it. Client and server may round an item's cost one copper
    /// apart, so that much is left for the server to judge.
    /// </summary>
    public static bool TooDear(ulong lowestCost, int items, uint purse) =>
        lowestCost > purse + (ulong)Math.Max(0, items);

    /// <summary>
    /// The most lots one purchase may ask for: one stack, what the purse covers, what is in stock.
    /// A row sold in lots, or one whose item is not known yet, goes one lot at a time.
    /// </summary>
    public static int LargestPurchase(uint stackSize, uint lotSize, uint price, uint purse, uint stock)
    {
        uint most = lotSize > 1 ? 1 : Math.Max(1, stackSize);
        if (stock != uint.MaxValue) most = Math.Min(most, stock / Math.Max(1, lotSize));
        if (price != 0) most = Math.Min(most, purse / price);
        return (int)Math.Min(most, byte.MaxValue);
    }

    public static string? BuyRefusalKey(byte reason) => reason switch
    {
        1 or 7 => "ERR_VENDOR_SOLD_OUT",
        2 => "ERR_NOT_ENOUGH_MONEY",
        4 => "ERR_VENDOR_HATES_YOU",
        5 => "ERR_VENDOR_TOO_FAR",
        6 => null,
        8 => "ERR_ITEM_MAX_COUNT",
        11 => "ERR_CANT_EQUIP_RANK",
        12 => "ERR_CANT_EQUIP_REPUTATION",
        _ => "ERR_ITEM_NOT_FOUND",
    };

    public static string? SellRefusalKey(byte reason) => reason switch
    {
        1 => "ERR_ITEM_NOT_FOUND",
        2 => "ERR_VENDOR_NOT_INTERESTED",
        3 => "ERR_VENDOR_HATES_YOU",
        4 => "ERR_NOT_OWNER",
        6 => "ERR_DESTROY_NONEMPTY_BAG",
        _ => null,
    };
}
