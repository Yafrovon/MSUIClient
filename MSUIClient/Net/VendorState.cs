namespace MSUIClient.Net;

public readonly record struct VendorItem(uint Slot, uint ItemId, uint DisplayId,
    uint Available, uint Price, uint MaxDurability, uint BuyCount);

public sealed record VendorInventory(ulong VendorGuid, byte Error,
    IReadOnlyList<VendorItem> Items);

public readonly record struct VendorStockUpdate(ulong VendorGuid, uint VendorSlot,
    uint NewCount, uint PurchaseCount);

public readonly record struct VendorBuyFailure(ulong VendorGuid, uint ItemEntry,
    byte Reason);

public readonly record struct VendorSellFailure(ulong VendorGuid, ulong ItemGuid,
    byte Reason);

public static class VendorPackets
{
    public static VendorInventory ParseList(byte[] body)
    {
        var r = new PacketReader(body);
        ulong guid = r.ReadU64();
        byte count = r.ReadU8();
        if (count == 0)
        {
            byte error = r.ReadU8();
            if (r.Remaining != 0) throw new InvalidDataException("SMSG_LIST_INVENTORY error tail");
            return new VendorInventory(guid, error, []);
        }
        var items = new List<VendorItem>(count);
        for (int i = 0; i < count; i++)
            items.Add(new(r.ReadU32(), r.ReadU32(), r.ReadU32(), r.ReadU32(),
                r.ReadU32(), r.ReadU32(), r.ReadU32()));
        if (r.Remaining != 0) throw new InvalidDataException($"SMSG_LIST_INVENTORY has {r.Remaining} trailing byte(s)");
        return new VendorInventory(guid, 0, items);
    }

    public static VendorStockUpdate ParseStockUpdate(byte[] body)
    {
        var r = new PacketReader(body);
        var result = new VendorStockUpdate(r.ReadU64(), r.ReadU32(), r.ReadU32(), r.ReadU32());
        RequireConsumed(r, "SMSG_BUY_ITEM");
        return result;
    }

    public static VendorBuyFailure ParseBuyFailure(byte[] body)
    {
        var r = new PacketReader(body);
        var result = new VendorBuyFailure(r.ReadU64(), r.ReadU32(), r.ReadU8());
        RequireConsumed(r, "SMSG_BUY_FAILED");
        return result;
    }

    public static VendorSellFailure ParseSellFailure(byte[] body)
    {
        var r = new PacketReader(body);
        var result = new VendorSellFailure(r.ReadU64(), r.ReadU64(), r.ReadU8());
        RequireConsumed(r, "SMSG_SELL_ITEM");
        return result;
    }

    private static void RequireConsumed(PacketReader r, string packet)
    {
        if (r.Remaining != 0)
            throw new InvalidDataException($"{packet} has {r.Remaining} trailing byte(s)");
    }
}
