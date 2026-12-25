using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private DurabilityTables? _durabilityTables;
    private bool _durabilityTablesLoaded;

    private DurabilityTables? MerchantDurabilityTables()
    {
        if (_durabilityTablesLoaded) return _durabilityTables;
        _durabilityTablesLoaded = true;
        if (_mpq is null) return null;
        try { _durabilityTables = DurabilityTables.Load(_mpq); }
        catch { _durabilityTables = null; }
        return _durabilityTables;
    }

    private uint MerchantRepairItemCost(WorldEntity item)
    {
        if (MerchantDurabilityTables() is not { } tables || _items is null)
            return 0;
        if (!_items.TryGet(item.Entry, out ItemTemplate? template) || template is null)
        {
            if (_net is not null) _items.Require(item.Entry, item.Guid, _net);
            return 0;
        }
        return tables.RepairCost(new MerchantFrameUiLaw.RepairItem(
            template.Class, template.Subclass, template.ItemLevel, template.Quality,
            item.Fields.ItemDurability, item.Fields.ItemMaxDurability));
    }

    private uint ComputeVendorRepairAllCost(WorldEntity player) =>
        ComputeVendorRepairAllCost(player, out _, out _);

    private uint ComputeVendorRepairAllCost(WorldEntity player, out uint undiscounted, out int damaged)
    {
        ulong total = 0, plain = 0;
        int count = 0;
        float multiplier = 1f;
        if (_vendor is { } open) TryNpcPriceMultiplier(open.VendorGuid, taxi: false, out multiplier);
        var seen = new HashSet<ulong>();
        void Add(ulong guid)
        {
            if (guid == 0 || !seen.Add(guid) || !_entities.TryGet(guid, out WorldEntity item))
                return;
            uint cost = MerchantRepairItemCost(item);
            if (cost == 0) return;
            count++;
            plain += cost;
            total += Math.Max(1u, VendorPriceLaw.Apply(cost, multiplier));
        }

        for (int slot = 0; slot < 19; slot++) Add(player.Fields.PlayerInventorySlot(slot));
        for (int slot = 0; slot < 16; slot++) Add(player.Fields.PlayerBackpackSlot(slot));
        for (int bagSlot = 19; bagSlot < 23; bagSlot++)
        {
            ulong bagGuid = player.Fields.PlayerInventorySlot(bagSlot);
            if (bagGuid == 0 || !_entities.TryGet(bagGuid, out WorldEntity bag)) continue;
            int slots = (int)Math.Min(36u, bag.Fields.ContainerNumSlots);
            for (int slot = 0; slot < slots; slot++) Add(bag.Fields.ContainerSlot(slot));
        }
        undiscounted = (uint)Math.Min(plain, uint.MaxValue);
        damaged = count;
        return (uint)Math.Min(total, uint.MaxValue);
    }

    private bool VendorCanRepair()
        => _vendor is { } inventory &&
           _entities.TryGet(inventory.VendorGuid, out WorldEntity vendor) &&
           (vendor.NpcFlags & MerchantFrameUiLaw.RepairVendorNpcFlag) != 0;

    private bool TryRepairMerchantItem(ulong itemGuid)
    {
        if (!_vendorRepairMode) return false;
        if (_vendor is null || itemGuid == 0 || !VendorCanRepair()) return true;
        if (RefuseTacticalFreezeLiveCommand("repairing an item")) return true;
        if (RefuseTacticalFrozenActor(_vendor.VendorGuid, "repair an item through it"))
            return true;
        uint cost = _entities.TryGet(itemGuid, out WorldEntity item) ? MerchantRepairItemCost(item) : 0;
        TryNpcPriceMultiplier(_vendor.VendorGuid, taxi: false, out float multiplier);
        if (cost != 0 && RefuseUnaffordableRepair(cost, VendorPriceLaw.Apply(cost, multiplier), 1)) return true;
        if (_net?.RepairItem(_vendor.VendorGuid, itemGuid) == true && cost != 0)
            PlayUiSound("ITEM_REPAIR", "ui.vendor");
        return true;
    }

    private bool RepairAllVendorItems(WorldEntity player)
    {
        if (_vendor is null || _net is null || !VendorCanRepair()) return false;
        uint cost = ComputeVendorRepairAllCost(player, out uint undiscounted, out int damaged);
        if (cost == 0) return false;
        if (RefuseTacticalFreezeLiveCommand("repairing items")) return false;
        if (RefuseTacticalFrozenActor(_vendor.VendorGuid, "repair items through it"))
            return false;
        if (RefuseUnaffordableRepair(undiscounted, cost, damaged)) return false;
        return _net.RepairItem(_vendor.VendorGuid, 0);
    }
}
