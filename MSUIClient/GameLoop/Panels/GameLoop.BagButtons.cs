using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>Item locks, right clicks that act on release, and dropping onto a bag's button.</summary>
public sealed partial class GameLoop
{
    private bool IsItemLocked(ulong guid) => guid != 0 && (_pendingBagLocks.ContainsKey(guid) ||
        ItemLockLaw.HeldByWindow(guid, _loot.Source, _mailOpen ? _mailAttachmentGuid : 0,
            _auctionOpen ? _auctionSellGuid : 0,
            _tradeOpen ? _tradeMine.Select(item => item?.LiveInstance?.Guid ?? 0) : []));

    /// <summary>The right button went down on the last item and came up on it: sliding off cancels.</summary>
    private static bool RightClickReleased() => ImGui.IsItemDeactivated() && ImGui.IsItemHovered() &&
        ImGui.IsMouseReleased(ImGuiMouseButton.Right);

    /// <summary>The cursor is over a panel, also while an item is being dragged or a popup is open.</summary>
    private static bool PointerOverAnyWindow() => ImGui.IsWindowHovered(ImGuiHoveredFlags.AnyWindow |
        ImGuiHoveredFlags.AllowWhenBlockedByActiveItem | ImGuiHoveredFlags.AllowWhenBlockedByPopup);

    private void HandleBagButtonDropTarget(int container)
    {
        if (!ImGui.BeginDragDropTarget()) return;
        ImGui.AcceptDragDropPayload("MSUI_INVENTORY_ITEM", ImGuiDragDropFlags.AcceptNoDrawDefaultRect);
        if (ImGui.IsMouseReleased(ImGuiMouseButton.Left) && HasCarriedItem) DropCarriedOnBagButton(container);
        ImGui.EndDragDropTarget();
    }

    /// <summary>Containers 0-4 are the backpack and worn bags, 5-10 the bank's bags.</summary>
    private void DropCarriedOnBagButton(int container)
    {
        if (!CanAuthorControlledOrSelf || _net is null || !HasCarriedItem || _giftWrap is not null ||
            BagButtonLaw.WireBag(container) is not { } wireBag ||
            !_entities.TryGet(ControlledGuid, out WorldEntity actor)) return;
        bool bank = container >= InventoryUiLaw.BankBagContainerFirst;
        int slotContainer = bank ? InventoryUiLaw.BankBagEquipmentContainer : InventoryUiLaw.EquipmentContainer;
        int slot = bank ? container - InventoryUiLaw.BankBagContainerFirst : 18 + container;
        ulong bag = container == 0 ? 0 : bank
            ? actor.Fields.PlayerBankBagSlot(slot) : actor.Fields.PlayerInventorySlot(slot);
        if (_vendorPickup is not null)
        {
            if (container != 0 && bag == 0) PlaceVendorPurchase(slotContainer, slot);
            else PlaceVendorPurchase(container, 0, anySlot: true);
            return;
        }
        if (ResolveCarriedItem() is not { } held) { ClearCarriedItem(); return; }
        BagButtonLaw.Drop drop = BagButtonLaw.Decide(container == 0, bag == 0, held.Guid == bag,
            _carriedContainer == container, held.Fields.ContainerNumSlots > 0,
            _carriedContainer == InventoryUiLaw.BankBagEquipmentContainer ||
            _carriedContainer == InventoryUiLaw.EquipmentContainer && _carriedSlot is >= 19 and <= 22,
            _carriedCount is not null);
        if (drop == BagButtonLaw.Drop.Cancel) { ClearCarriedItem(); return; }
        if (drop == BagButtonLaw.Drop.PlaceInSlot)
        {
            PickupOrPlaceItem(slotContainer, slot, bag, ignoreModifiers: true);
            return;
        }
        if (IsItemLocked(bag) || InventoryUiLaw.ToWire(_carriedContainer, _carriedSlot) is not { } source) return;
        bool sent = drop == BagButtonLaw.Drop.StoreSplit
            ? _net.SplitItem(source.Bag, source.Slot, wireBag, BagButtonLaw.AnySlot,
                (byte)Math.Clamp(_carriedCount!.Value, 1, byte.MaxValue))
            : _net.AutostoreBagItem(source.Bag, source.Slot, wireBag);
        if (!sent) return;
        PlayInventoryItemGesture(held, ItemSoundGesture.PutDown);
        AddPendingBagLock(_carriedContainer, _carriedSlot, ++_pendingBagOperation);
        EmitInterface("inventory", "store-in-bag", "SENT", held.Guid,
            $"bag={source.Bag};slot={source.Slot};destination={wireBag};count={_carriedCount ?? 0}");
        ClearCarriedItem();
    }
}
