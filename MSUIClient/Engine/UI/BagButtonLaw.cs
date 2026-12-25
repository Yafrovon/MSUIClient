namespace MSUIClient.Engine.UI;

/// <summary>PutItemInBag / PutItemInBackpack: what dropping the held item on a bag button does.</summary>
public static class BagButtonLaw
{
    public enum Drop { Cancel, PlaceInSlot, Store, StoreSplit }

    /// <summary>The wire's "any free slot" for a split.</summary>
    public const byte AnySlot = 255;

    public static Drop Decide(bool backpack, bool slotEmpty, bool heldIsThatBag,
        bool heldLiesInThatBag, bool heldIsBag, bool heldFromBagSlot, bool split) =>
        !backpack && slotEmpty ? Drop.PlaceInSlot :
        heldIsThatBag || heldLiesInThatBag ? Drop.Cancel :
        split ? Drop.StoreSplit :
        !backpack && (heldIsBag || heldFromBagSlot) ? Drop.PlaceInSlot : Drop.Store;

    /// <summary>The bag byte of CMSG_AUTOSTORE_BAG_ITEM for a container this client can open.</summary>
    public static byte? WireBag(int container) => container switch
    {
        0 => InventoryUiLaw.PlayerInventoryBag,
        >= 1 and <= 4 => (byte)(18 + container),
        >= InventoryUiLaw.BankBagContainerFirst and <= InventoryUiLaw.BankBagContainerLast =>
            (byte)(InventoryUiLaw.BankBagWireFirst + container - InventoryUiLaw.BankBagContainerFirst),
        _ => null,
    };
}
