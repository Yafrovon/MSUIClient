using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    /// <summary>An item dropped on a player, waiting for the window it asked for.</summary>
    private (ulong Actor, ulong Item)? _tradeDropOffer;

    /// <summary>The player asked to trade, until a chat line can name them.</summary>
    private ulong _tradeAskedLineFor;
    private bool _tradeOfferTouched;   // our column was edited here since the window opened
    private bool _tradeSawNpcWindow;
    private double _tradeCancelledLineAt = double.NegativeInfinity;

    /// <summary>True when the item may not be offered there; the reason is already on screen.</summary>
    private bool RefuseItemOffer(ItemOfferLaw.Window window, WorldEntity instance, bool keptByOwner = false)
    {
        ItemTemplate? template = null;
        _items?.TryGet(instance.Entry, out template);
        bool contents = false;
        int slots = (int)Math.Min(36u, instance.Fields.ContainerNumSlots);
        for (int slot = 0; slot < slots && !contents; slot++)
            contents = instance.Fields.ContainerSlot(slot) != 0;
        bool worn = false;
        if (_entities.TryGet(ControlledGuid, out WorldEntity owner))
            for (int bag = 19; bag < 23 && !worn; bag++)
                worn = owner.Fields.PlayerInventorySlot(bag) == instance.Guid;
        var item = new ItemOfferLaw.Item(template?.Bonding ?? 0, template?.Flags ?? 0,
            instance.Fields.ItemDuration != 0, ItemIsBound(instance), contents, worn);
        if (ItemOfferLaw.Refusal(window, item, keptByOwner) is not { } key) return false;
        ShowUiError(InventoryGlobalString(key, "You can't offer that item."));
        EmitInterface("item-offer", window.ToString(), "REFUSED", instance.Guid,
            $"item={instance.Entry};key={key}");
        return true;
    }

    private void CloseTrade()
    {
        if (!_tradeOpen) return;
        _net?.CancelTrade();
        ResetTrade();
    }

    private void ShowTradeStatusLine(in TradePackets.Status wire)
    {
        if (TradeOfferLaw.StatusLine(wire.Code, wire.Result, wire.Side, _tradeInitiateInFlight) is not { } line)
            return;
        if (line.Kind == TradeOfferLaw.LineKind.Chat)
        {
            if (_playerNames.TryGetValue(_tradePartnerGuid, out string? name))
                AddChatMessage(LootChatLaw.Fill(InventoryGlobalString(line.Key, "%s"), name));
            return;
        }
        if (line.Kind == TradeOfferLaw.LineKind.Info)
        {
            // Our own cancel can be answered a second time by the server's copy.
            if (wire.Code == 3 && NowSeconds() - _tradeCancelledLineAt < 1) return;
            if (wire.Code == 3) _tradeCancelledLineAt = NowSeconds();
            ShowUiInfo(InventoryGlobalString(line.Key, wire.Code == 8 ? "Trade complete." : "Trade cancelled."));
            return;
        }
        if (TradeFrameUiLaw.ErrorForStatus(wire.Code) is { } error)
            ShowUiError(TradeFrameUiLaw.FormatStatusError(error,
                _playerNames.GetValueOrDefault(_tradePartnerGuid, ""), InventoryGlobalString));
        else
            ShowUiError(LootChatLaw.Fill(InventoryGlobalString(line.Key, "The trade could not be completed."), 1));
    }

    /// <summary>The server sent one of our offers back.</summary>
    private void TakeBackTradeOffer(byte slot)
    {
        if (slot == TradeOfferLaw.MoneySlot) _tradeMoney = 0;
        else if (slot < _tradeMine.Length) _tradeMine[slot] = null;
    }

    private void UpdateTradeLifecycle()
    {
        if (_tradeAskedLineFor != 0 && _playerNames.TryGetValue(_tradeAskedLineFor, out string? asked))
        {
            AddChatMessage(LootChatLaw.Fill(InventoryGlobalString("ERR_INITIATE_TRADE_S",
                "You asked %s to trade."), asked));
            _tradeAskedLineFor = 0;
        }

        bool npcWindow = _vendor is not null || _gossipMenu is not null || QuestGiverGuid() != 0 ||
            _trainer is not null || _bankOpen || _taxiOpen || _auctionOpen || _mailOpen || _tabardOpen;
        bool npcWindowOpened = npcWindow && !_tradeSawNpcWindow;
        _tradeSawNpcWindow = npcWindow;
        if (!_tradeOpen || _net is not { IsInWorld: true }) return;
        if (npcWindowOpened) { CloseTrade(); return; }

        if (TryGetInteractionBodyPose(out WorldBodyPose body))
        {
            bool present = _entities.TryGet(_tradePartnerGuid, out WorldEntity partner);
            if (TradeOfferLaw.LeashBroken(present, present
                    ? Vector3.DistanceSquared(body.Position, partner.Position) : 0))
            {
                EmitInterface("trade", "leash", "CANCELLED", _tradePartnerGuid, $"partnerPresent={present}");
                CloseTrade();
                return;
            }
        }
        FollowOfferedItems();
    }

    /// <summary>Keep the offer true to the bags and the purse it is made from.</summary>
    private void FollowOfferedItems()
    {
        if (!_entities.TryGet(ControlledGuid, out WorldEntity self) || !CanAuthorControlledOrSelf) return;
        for (int slot = 0; slot < _tradeMine.Length; slot++)
        {
            if (_tradeMine[slot] is not { LiveInstance: { } offered } row) continue;
            if (FindCarriedPosition(offered.Guid) is not { } at)
            {
                if (_net?.ClearTradeItem((byte)slot) == true) TradeOfferChanged(slot, null);
                continue;
            }
            // The server looks at the item itself; only the partner's picture of it needs sending.
            uint count = Math.Max(1, offered.Fields.ItemStackCount);
            if (count == row.Count || InventoryUiLaw.ToWire(at.Container, at.Slot) is not { } wire) continue;
            if (_net?.ClearTradeItem((byte)slot) == true && _net.SetTradeItem((byte)slot, wire.Bag, wire.Slot))
                TradeOfferChanged(slot, row with { Count = count });
        }
        int affordable = TradeOfferLaw.OfferedMoney(_tradeMoney, self.Fields.Coinage);
        if (affordable == _tradeMoney || _net?.SetTradeGold((uint)affordable) != true) return;
        _tradeMoney = affordable;
        _tradeAccepted = _tradePartnerAccepted = false;
    }

    private void TradeOfferChanged(int slot, TradeItem? row)
    {
        _tradeMine[slot] = row;
        _tradeOfferTouched = true;
        _tradeAccepted = _tradePartnerAccepted = false;
    }

    /// <summary>Where the acting body carries that item, the bank left out.</summary>
    private (int Container, int Slot)? FindCarriedPosition(ulong guid)
    {
        if (guid == 0) return null;
        (int Container, int Slots)[] places =
        [
            (0, InventoryUiLaw.BackpackSlots), (1, 36), (2, 36), (3, 36), (4, 36),
            (InventoryUiLaw.KeyringContainer, InventoryUiLaw.KeyringAddressableSlots),
            (InventoryUiLaw.EquipmentContainer, 23),
        ];
        foreach ((int container, int slots) in places)
            for (int slot = 0; slot < slots; slot++)
                if (ResolveInventoryItem(container, slot)?.Guid == guid) return (container, slot);
        return null;
    }

    private void ClickOwnTradeSlot(int slot)
    {
        TradeItem? row = _tradeMine[slot];
        switch (TradeOfferLaw.Click(ResolveCarriedItem() is not null, row is not null))
        {
            case TradeOfferLaw.SlotAction.Place:
                OfferCarriedInTrade(slot);
                break;
            case TradeOfferLaw.SlotAction.Arm:
                _tradePlaceSlot = slot;
                break;
            case TradeOfferLaw.SlotAction.TakeBack:
                if (_net?.ClearTradeItem((byte)slot) != true) return;
                TradeOfferChanged(slot, null);
                _tradePlaceSlot = -1;
                // The item comes back onto the cursor, ready for another slot.
                if (!HasCarriedItem && FindCarriedPosition(row!.LiveInstance?.Guid ?? 0) is { } at)
                    PickupOrPlaceItem(at.Container, at.Slot, row.LiveInstance!.Guid, ignoreModifiers: true);
                break;
        }
    }

    /// <summary>A drag let go over one of our slots, or over the window beside them.</summary>
    private void AcceptTradeDrop(int slot)
    {
        if (!ImGui.BeginDragDropTarget()) return;
        ImGui.AcceptDragDropPayload("MSUI_INVENTORY_ITEM", ImGuiDragDropFlags.AcceptNoDrawDefaultRect);
        if (ImGui.IsMouseReleased(ImGuiMouseButton.Left) && ResolveCarriedItem() is not null)
            OfferCarriedInTrade(slot);
        ImGui.EndDragDropTarget();
    }

    private void OfferCarriedInTrade(int slot)
    {
        if (ResolveCarriedItem() is not { } item) return;
        if (slot < 0) slot = TradeOfferLaw.FirstFreeSlot([.. _tradeMine.Select(row => row is not null)]);
        if (slot < 0) return;
        // The server offers the whole stack at a position, so a part of one cannot be offered.
        if (_carriedCount is { } part && part < item.Fields.ItemStackCount)
        {
            ShowUiError(InventoryGlobalString("ERR_SPLIT_FAILED", "You can only offer a whole stack."));
            return;
        }
        if (_carriedContainer is InventoryUiLaw.BankContainer or InventoryUiLaw.BankBagEquipmentContainer or
                (>= InventoryUiLaw.BankBagContainerFirst and <= InventoryUiLaw.BankBagContainerLast) ||
            InventoryUiLaw.ToWire(_carriedContainer, _carriedSlot) is not { } wire) return;
        _tradePlaceSlot = slot;
        if (PlaceTradeItem(wire.Bag, wire.Slot, item))
        {
            PlayInventoryItemGesture(item, ItemSoundGesture.PutDown);
            ClearCarriedItem();
        }
        _tradePlaceSlot = -1;
    }

    /// <summary>
    /// A held item dropped on a friendly player asks them to trade and goes into the window when it
    /// opens. True when the drop was used, so neither a selection nor the destroy question follows.
    /// </summary>
    private bool TryTradeCarriedWith(ulong guid)
    {
        if (HeldMoney != 0) return TryTradeMoneyWith(guid);
        if (guid == 0 || guid == ControlledGuid || ResolveCarriedItem() is not { } item ||
            !CanAuthorControlledOrSelf || !_entities.TryGet(guid, out WorldEntity player) || !player.IsPlayer ||
            !_entities.TryGet(ControlledGuid, out WorldEntity self) ||
            ReactionBetween(self, player) != FactionReaction.Friendly) return false;
        if (_tradeOpen)
        {
            if (guid != _tradePartnerGuid) return false;
            OfferCarriedInTrade(-1);
            return true;
        }
        if (_carriedCount is { } part && part < item.Fields.ItemStackCount)
        {
            ShowUiError(InventoryGlobalString("ERR_SPLIT_FAILED", "You can only offer a whole stack."));
            return true;
        }
        if (RequestTradeWith(guid)) _tradeDropOffer = (ControlledGuid, item.Guid);
        ClearCarriedItem();
        return true;
    }

    private void OfferDroppedItem()
    {
        (ulong Actor, ulong Item)? drop = _tradeDropOffer;
        _tradeDropOffer = null;
        if (drop is not { } offer || offer.Actor != ControlledGuid ||
            FindCarriedPosition(offer.Item) is not { } at ||
            InventoryUiLaw.ToWire(at.Container, at.Slot) is not { } wire) return;
        _tradePlaceSlot = 0;
        PlaceTradeItem(wire.Bag, wire.Slot, ResolveInventoryItem(at.Container, at.Slot));
        _tradePlaceSlot = -1;
    }

    /// <summary>An armed item spell clicked on the partner's last slot: enchanting for them.</summary>
    private void ClickPartnerEnchantSlot(TradeItem? row)
    {
        uint spellId = _itemCastSpell;
        if (spellId == 0 || row is null || _enchantConfirmation is not null ||
            _spellCatalog?.TryGet(spellId, out SpellInfo spell) != true) return;
        if (!CastTargetLaw.AcceptsItem(spell))
        {
            RefuseCast(spellId, "LOCAL_INVALID_ITEM_TARGET", "Invalid target");
            return;
        }
        if (_items?.TryGet(row.Entry, out ItemTemplate? template) == true && template is not null)
        {
            // Binding it is the owner's affair, so only the replacement is asked about.
            EnchantBindVerdict verdict = EnchantConfirmUiLaw.Decide(spell, new EnchantClickedItem(
                template.Class, template.Subclass, template.InventoryType, AlreadyBound: true,
                row.PermanentEnchant), _enchantCatalog, bindConfirmed: true);
            if (verdict.Kind == EnchantBindKind.Refuse)
            {
                RefuseCast(spellId, "LOCAL_INVALID_ITEM_TARGET", "Invalid target");
                return;
            }
            if (verdict.Kind == EnchantBindKind.ConfirmReplace)
            {
                ShowEnchantConfirmation(new(EnchantConfirmationKind.Replace, spellId, 0,
                    _enchantCatalog?.Name(verdict.ExistingEnchant) ?? "",
                    _enchantCatalog?.Name(verdict.NewEnchant) ?? "", TradeEntry: row.Entry));
                return;
            }
        }
        CommitTradeSlotCast(spellId);
    }

    private void AcceptTradeEnchant(EnchantConfirmation answer)
    {
        if (_tradeOpen && _itemCastSpell == answer.SpellId &&
            _tradeTheirs[TradeOfferLaw.EnchantSlot]?.Entry == answer.TradeEntry)
            CommitTradeSlotCast(answer.SpellId);
        if (ReferenceEquals(_enchantConfirmation, answer)) ClearEnchantConfirmation();
    }

    private void CommitTradeSlotCast(uint spellId)
    {
        if (RefuseTacticalFreezeLiveCommand("enchanting in a trade") ||
            RefuseTacticalFrozenActor(_tradePartnerGuid, "change a trade with them")) return;
        if (CommitItemTargetUse(spellId, TradeOfferLaw.EnchantSlot, TradeOfferLaw.TargetTradeItem)) return;
        if (!CanAuthorControlledGameplay || _net is null || _spellCatalog is null ||
            !_spellCatalog.TryGet(spellId, out SpellInfo spell)) return;
        if (RefuseSpellForm(spell) || RefuseSpellReactive(spell, 0, checkTarget: false)) return;
        bool sent = _net.CastSpellOnItem(spellId, TradeOfferLaw.EnchantSlot, TradeOfferLaw.TargetTradeItem);
        EmitCastVerdict(spellId, CastTargetReason.ItemTargeting, TradeOfferLaw.EnchantSlot, sent);
        // The server only notes the spell and casts it when both accept, so there is no cast bar
        // and no global cooldown to wait for here.
        if (sent) CancelItemTargeting();
    }
}
