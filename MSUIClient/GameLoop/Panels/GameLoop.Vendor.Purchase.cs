using System.Numerics;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    /// <summary>The stack-split box's owner id while it asks how many to buy.</summary>
    private const int VendorSplitContainer = -200;

    private sealed record VendorSplit(ulong Vendor, ulong Owner, uint Item);
    private VendorSplit? _vendorSplit;
    private bool _vendorSplitRowDrawn;
    private Vector2 _vendorSplitAnchor;
    private (uint Item, byte Count) _vendorLastBuy;

    /// <summary>
    /// The discount this creature gives the acting body. False when the standing is not known; the
    /// multiplier is then the plain price, which is what may be shown but not refused on.
    /// </summary>
    private bool TryNpcPriceMultiplier(ulong npcGuid, bool taxi, out float multiplier)
    {
        multiplier = 1f;
        if (_factions is null || !_entities.TryGet(npcGuid, out WorldEntity npc) ||
            !_entities.TryGet(ControlledGuid, out WorldEntity customer) ||
            !_factions.TryGet(npc.Fields.FactionTemplate, out FactionTemplateRow template)) return false;
        (byte race, byte playerClass, _, _) = customer.Fields.Bytes0;
        bool known = TryCurrentReputationRank(ControlledGuid, template.Faction, race, playerClass, out byte rank);
        // A faction without a standing of its own never discounts.
        if (!known && _factionCatalog?.TryGetById(template.Faction, out FactionInfo info) == true &&
            info.ReputationIndex < 0) known = true;
        multiplier = VendorPriceLaw.Multiplier(template.Faction, known && rank >= 5,
            customer.Fields.PlayerHonorRank, taxi);
        return known;
    }

    /// <summary>True, with the reason on screen, when the purse certainly cannot pay.</summary>
    private bool RefuseUnaffordableRepair(uint undiscounted, uint discounted, int items)
    {
        uint purse = _entities.TryGet(ControlledGuid, out WorldEntity self) ? self.Fields.Coinage : 0;
        ulong lowest = _vendor is { } open && TryNpcPriceMultiplier(open.VendorGuid, taxi: false, out _)
            ? discounted : VendorPriceLaw.Apply(undiscounted, VendorPriceLaw.LowestMultiplier);
        if (!VendorPriceLaw.TooDear(lowest, items, purse)) return false;
        ShowUiError(InventoryGlobalString("ERR_NOT_ENOUGH_MONEY"));
        return true;
    }

    /// <summary>Shift on a row asks how many. With a chat line open the left button links instead
    /// (LinkOrTryOnItem), so a row whose item is not known yet does nothing.</summary>
    private bool ShiftClickVendorRow(in VendorItem row, bool left)
    {
        if (left && _chatEditOpen) return true;
        if (_vendor is null || _vendorRepairMode || HasCarriedItem || row.Available == 0 ||
            VendorSplitMaximum(row, uint.MaxValue) <= 1) return false;
        int maximum = VendorSplitMaximum(row, CurrentPurse());
        if (maximum < 1)
        {
            ShowUiError(InventoryGlobalString("ERR_NOT_ENOUGH_MONEY"));
            return true;
        }
        if (maximum == 1) return false;
        OpenStackSplit(VendorSplitContainer, 0, maximum, _vendorSplitAnchor);
        _vendorSplit = new(_vendor.VendorGuid, ControlledGuid, row.ItemId);
        _vendorSplitRowDrawn = true;
        return true;
    }

    private uint CurrentPurse() =>
        _entities.TryGet(ControlledGuid, out WorldEntity self) ? self.Fields.Coinage : 0;

    private int VendorSplitMaximum(in VendorItem row, uint purse) => VendorPriceLaw.LargestPurchase(
        _items?.TryGet(row.ItemId, out ItemTemplate? item) == true && item is not null ? item.Stackable : 1,
        row.BuyCount, row.Price, purse, row.Available);

    /// <summary>The row the box belongs to was drawn: keep the box beside it.</summary>
    private void NoteVendorSplitRow(in VendorItem row, Vector2 topRight)
    {
        if (_splitContainer != VendorSplitContainer || _vendorSplit?.Item != row.ItemId) return;
        _vendorSplitRowDrawn = true;
        _vendorSplitAnchor = topRight;
    }

    /// <summary>Same vendor, same buyer, row still on the page; the limit follows purse and stock.</summary>
    private bool RefreshVendorSplit()
    {
        bool drawn = _vendorSplitRowDrawn;
        _vendorSplitRowDrawn = false;
        if (!drawn || _vendorSplit is not { } split || _vendor?.VendorGuid != split.Vendor ||
            ControlledGuid != split.Owner) return false;
        VendorItem row = _vendor.Items.FirstOrDefault(candidate => candidate.ItemId == split.Item);
        if (row.ItemId == 0 || row.Available == 0) return false;
        int maximum = VendorSplitMaximum(row, CurrentPurse());
        if (maximum < 1) return false;
        _splitMaximum = maximum;
        _splitCount = StackSplitUiLaw.Clamp(_splitCount, maximum);
        _splitOwnerTopRight = _vendorSplitAnchor;
        return true;
    }

    /// <summary>One request for the chosen number. A refusal is shown, never tried again.</summary>
    private void BuyVendorSplit(int count)
    {
        if (_vendorSplit is not { } split || count is < 1 or > byte.MaxValue ||
            _vendor?.VendorGuid != split.Vendor || ControlledGuid != split.Owner ||
            !CanAuthorControlledOrSelf) return;
        BuyVendorEntry(split.Item, (byte)count);
    }

    /// <summary>
    /// A right-click on the creature whose window is already open: a held item is sold to that
    /// vendor, and nothing is asked for again.
    /// </summary>
    private bool TryUseOpenNpcWindow(ulong npc)
    {
        if (npc == 0 || ActiveInteractionGuid() != npc) return false;
        if (_vendor?.VendorGuid != npc || !CanAuthorControlledOrSelf ||
            ResolveCarriedItem() is not { } item) return true;
        byte part = _carriedCount is { } count && count < item.Fields.ItemStackCount
            ? (byte)Math.Clamp(count, 1, byte.MaxValue) : (byte)0;
        if (!SellToOpenVendor(item.Guid, part)) return true;
        AddPendingBagLock(_carriedContainer, _carriedSlot, ++_pendingBagOperation);
        ClearCarriedItem();
        return true;
    }
}
