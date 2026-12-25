using System.Buffers.Binary;
using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>
/// What surrounds the loot window: the corpse click, auto-loot, the tie to the target, the
/// closes on movement, and the loot and money chat lines. Decisions: LootInteractionLaw, LootChatLaw.
/// </summary>
public sealed partial class GameLoop
{
    /// <summary>The open source auto-loot still owes a sweep, once every row's record is known.</summary>
    private ulong _lootSweepSource;
    private bool _soloMoneySaid;

    private readonly record struct PendingReceive(ulong Player, bool Self, bool Received,
        bool Created, bool ShowInChat, uint Entry, uint RandomPropertyId, uint Count);
    private readonly List<PendingReceive> _pendingReceives = [];

    /// <summary>Auto Loot (Interface Options); Shift inverts it.</summary>
    private bool AutoLootWanted => Settings.Controls.AutoLoot != ImGui.GetIO().KeyShift;

    /// <summary>This client moves the interacting body: neither the Command View nor a parked mover.</summary>
    private bool DrivesInteractionBody =>
        CanAuthorControlledGameplay && !_freeView && !_movementSender.Parked;

    private bool LootSourceIsItem => _loot.IsOpen &&
        _entities.TryGet(_loot.Source, out WorldEntity source) &&
        source.Type is ObjectTypeId.Item or ObjectTypeId.Container;

    private void ClearLootSession()
    {
        _lootAutoAllArmed = null;
        _lootSweepSource = 0;
        _soloMoneySaid = false;
        ClearBindConfirm(BindConfirmUiLaw.LootType);
    }

    private void ClickCorpse(WorldEntity corpse)
    {
        if (_freeView)
        {
            if (corpse.Fields.Lootable) RequestLoot(corpse.Guid);
            return;
        }
        uint skinning = KnownSkinningSpell();
        bool mounted = _entities.TryGet(ControlledGuid, out WorldEntity actor) && actor.MountDisplayId != 0;
        switch (LootInteractionLaw.ClickCorpse(mounted, corpse.Fields.Lootable,
                    (corpse.Fields.UnitFlags & WorldCursorUiLaw.Skinnable) != 0, skinning != 0))
        {
            case LootInteractionLaw.CorpseClick.Loot:
                RequestLoot(corpse.Guid);
                break;
            case LootInteractionLaw.CorpseClick.Skin:
                _lootAutoAllArmed = (corpse.Guid, AutoLootWanted);
                TryCast(skinning, corpse.Guid);
                break;
        }
    }

    /// <summary>The acting body's best skinning rank (skill line 393), or 0.</summary>
    private uint KnownSkinningSpell()
    {
        if (_skillLines is null || _spellCatalog is null) return 0;
        uint best = 0;
        foreach (uint id in ActionsFor(ControlledGuid).KnownSpells)
            if (id > best && _skillLines.SpellLine(id) == 393 &&
                _spellCatalog.TryGet(id, out SpellInfo spell) &&
                spell.EffectIds?.Contains(LootInteractionLaw.SkinningEffect) == true) best = id;
        return best;
    }

    private bool RefuseLootPosture(ulong guid, WorldEntity actor)
    {
        if (_freeView) return false;   // a commanded body walks, dismounts and loots on its own terms
        LootInteractionLaw.RequestVerdict verdict = LootInteractionLaw.Request(
            actor.MountDisplayId != 0, actor.Fields.UnitStandState,
            DrivesInteractionBody && LootInteractionLaw.IsMoving(_movementSender.LastFlags));
        if (verdict == LootInteractionLaw.RequestVerdict.Send) return false;
        if (verdict == LootInteractionLaw.RequestVerdict.NotStanding)
            ShowUiError(InventoryGlobalString("ERR_LOOT_NOTSTANDING", "You need to be standing up to loot something!"));
        EmitInterface("loot", "request", "REFUSED_POSTURE", guid,
            $"mounted={actor.MountDisplayId != 0};stand={actor.Fields.UnitStandState};flags=0x{_movementSender.LastFlags:X}");
        return true;
    }

    private void BeginLootSession(ulong source)
    {
        bool auto = _lootAutoAllArmed is { } armed && armed.Source == source ? armed.Auto : AutoLootWanted;
        ClearLootSession();
        _lootSweepSource = auto ? source : 0;
        if (!_freeView && _selectionGuid != source &&
            _entities.TryGet(source, out WorldEntity body) && body.IsUnit)
            CommitSelection(source, beginAttack: false);
    }

    private void TryLootSweep()
    {
        if (_lootSweepSource == 0 || !_loot.IsOpen || _loot.Source != _lootSweepSource) return;
        foreach (LootItem row in _loot.Items)
            if (_items?.TryGet(row.ItemId, out ItemTemplate? template) != true || template is null) return;
        _lootSweepSource = 0;
        TakeAllLoot();
    }

    private bool LootRowAsksToBind(uint itemId) =>
        _items?.TryGet(itemId, out ItemTemplate? item) == true && item is not null &&
        LootInteractionLaw.AsksToBind(true, item.Bonding, item.Quality);

    private void ShowLootBind(LootItem row)
    {
        ulong source = _loot.Source, actor = ControlledGuid;
        ShowBindConfirm(new(BindConfirmUiLaw.LootType, row.ItemId,
            () => _loot.IsOpen && _loot.Source == source && ControlledGuid == actor &&
                _loot.Items.Any(item => item.Slot == row.Slot && item.ItemId == row.ItemId),
            () =>
            {
                if (!RefuseTacticalFreezeLiveCommand("taking loot") &&
                    !RefuseTacticalFrozenActor(source, "take loot from it")) TakeLootRow(row);
            }));
    }

    private void TakeLootRow(LootItem row)
    {
        if (_net is null) return;
        if (row.DisplayInfoId != 0) PlayItemPickupSound(row.DisplayInfoId);
        bool sent = _net.AutostoreLootItem(row.Slot);
        EmitInterface("loot", "item", sent ? "SENT" : "SEND_FAILED", _loot.Source,
            $"slot={row.Slot};body={Convert.ToHexString(WorldSession.BuildAutostoreLootBody(row.Slot))}");
    }

    private void DropLootedTarget(ulong source)
    {
        bool unit = _entities.TryGet(source, out WorldEntity body) && body.IsUnit;
        if (LootInteractionLaw.DropsTargetOnClose(_freeView, _selectionGuid, source, unit,
                unit ? body!.Fields.Health : 0))
            CommitSelection(0, beginAttack: false);
    }

    private void CloseLootOnTargetChange(ulong selection)
    {
        if (!_loot.IsOpen) return;
        bool unit = _entities.TryGet(_loot.Source, out WorldEntity source) && source.IsUnit;
        if (LootInteractionLaw.ClosesOnTargetChange(_freeView, _loot.Source, unit, selection)) ReleaseLoot();
    }

    /// <summary>Sitting down also stops the swing; only our own request does, not a server update.</summary>
    private void CloseLootOnStandState(byte standState, bool requested)
    {
        if (_loot.IsOpen && LootInteractionLaw.ClosesOnStandState(standState, LootSourceIsItem)) ReleaseLoot();
        if (requested && standState != StandStateUiLaw.Stand) StopAttack("stand-state");
    }

    // ── chat lines ───────────────────────────────────────────────────────────

    /// <summary>The coloured, clickable link, with the random suffix in its name and payload.</summary>
    private string LootLink(ItemTemplate item, uint randomProperty) => UiTextMarkupLaw.ItemLink(
        item.Entry, _itemRandomProperties?.ItemName(item.Name, unchecked((int)randomProperty)) ?? item.Name,
        item.Quality, randomProperty);

    /// <summary>False while the receiver's name is still on its way.</summary>
    private bool TryShowReceiveLine(in PendingReceive line, ItemTemplate item)
    {
        // "You" is the body being driven. The commander's own character is named beside it.
        bool you = line.Player == ControlledGuid;
        if (LootChatLaw.ItemPushKey(you, line.Received, line.Created, line.ShowInChat, line.Count)
            is not { } key) return true;
        string link = LootLink(item, line.RandomPropertyId);
        if (you)
        {
            AddChatMessage(LootChatLaw.Fill(InventoryGlobalString(key, "%s"), link, line.Count),
                ChatFrameLaw.MsgType.Loot);
            return true;
        }
        if (TryResolveGroupLootName(line.Player) is not { } name) return false;
        AddChatMessage(LootChatLaw.Fill(InventoryGlobalString(key, "%s: %s"), name, link, line.Count),
            ChatFrameLaw.MsgType.Loot);
        return true;
    }

    private string LootCoins(uint copper) => LootChatLaw.Coins(copper,
        InventoryGlobalString("GOLD", "Gold"), InventoryGlobalString("SILVER", "Silver"),
        InventoryGlobalString("COPPER", "Copper"));

    /// <summary>SMSG_LOOT_MONEY_NOTIFY: our share of what the group looted.</summary>
    private void ApplyLootMoneyNotify(byte[] body, ulong receiver)
    {
        if (body.Length < 4 || receiver != ControlledGuid) return;
        string coins = LootCoins(BinaryPrimitives.ReadUInt32LittleEndian(body));
        if (coins.Length > 0)
            AddChatMessage(LootChatLaw.Fill(InventoryGlobalString("LOOT_MONEY_SPLIT", "%s"), coins),
                ChatFrameLaw.MsgType.Money);
    }

    /// <summary>Alone there is no notify, so the client says it, once per window.</summary>
    private void ShowSoloLootMoney(uint copper)
    {
        if (_soloMoneySaid || _partyMembers.Count != 0 || LootCoins(copper) is not { Length: > 0 } coins) return;
        _soloMoneySaid = true;
        AddChatMessage(LootChatLaw.Fill(InventoryGlobalString("YOU_LOOT_MONEY", "%s"), coins),
            ChatFrameLaw.MsgType.Money);
    }
}
