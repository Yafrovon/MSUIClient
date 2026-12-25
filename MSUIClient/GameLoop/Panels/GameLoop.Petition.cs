using System.Numerics;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>
/// Founding a guild: the guild master's window and the charter's signature sheet. The server answers every one of
/// these packets for the logged-in character, never for a driven one, so all of it runs on your own body and says
/// so while you drive somebody else.
/// </summary>
public sealed partial class GameLoop
{
    private PetitionShowList? _registrar;
    private bool _registrarPurchasePage, _registrarNameFocus;
    private readonly byte[] _registrarName = new byte[128];

    private PetitionSignatures? _petition;
    private readonly Dictionary<uint, PetitionInfo> _petitionInfos = [];
    private double _petitionSignSentAt, _petitionTurnInSentAt;
    /// <summary>"%s has signed" and "%s has declined" wait here until the server has named the player.</summary>
    private readonly List<(ulong Guid, string Key)> _petitionNameLines = [];

    private ulong _petitionRenameItem;
    private readonly byte[] _petitionRenameInput = new byte[128];
    private bool _petitionRenameFocusRequested, _petitionRenameEditFocused;

    /// <summary>The session ended or changed: nobody is told anything.</summary>
    private void ResetPetitions()
    {
        _registrar = null; _petition = null;
        _registrarPurchasePage = _registrarNameFocus = false;
        _petitionInfos.Clear(); _petitionNameLines.Clear();
        _petitionSignSentAt = _petitionTurnInSentAt = 0;
        Array.Clear(_registrarName);
        HidePetitionRename();
    }

    private string PetitionText(string key) => InventoryGlobalString(key, PetitionUiLaw.Fallback(key));
    private void PetitionError(string key, string name = "") =>
        ShowUiError(PetitionText(key).Replace("%s", name));

    private bool RefuseOwnCharacterService(string action)
    {
        if (ControlledGuid == LocalPlayerGuid) return false;
        ShowUiError($"Only your own character can do that. Stop driving {ResolveUnitName(ControlledGuid)} before {action}.");
        return true;
    }

    private bool PetitionCommandRefused(string action) =>
        _net is not { IsInWorld: true } || RefuseOwnCharacterService(action) ||
        RefuseTacticalFreezeLiveCommand(action);

    private PetitionInfo? PetitionRecord(uint petitionId) =>
        _petitionInfos.TryGetValue(petitionId, out PetitionInfo info) ? info : null;

    private uint PetitionMaxSignatures(PetitionSignatures sheet) =>
        PetitionRecord(sheet.PetitionId)?.MaxSignatures is > 0 and var max ? max : PetitionUiLaw.SheetRows;

    /// <summary>Your charter, wherever you keep it: the server takes it from the bank as well.</summary>
    private ulong OwnCharterItem()
    {
        foreach (WorldEntity entity in _entities.Entities.Values)
        {
            if (entity.Type != ObjectTypeId.Item || entity.Fields.ItemOwner != LocalPlayerGuid) continue;
            uint flags = _items is not null && _items.TryGet(entity.Entry, out ItemTemplate? item) && item is not null
                ? item.Flags : 0;
            if (PetitionUiLaw.IsCharter(entity.Entry, flags)) return entity.Guid;
        }
        return 0;
    }

    // ---- the guild master ---------------------------------------------------------------------------------

    private bool RegistrarAvailable(ulong guid) =>
        TryGetSessionBodyPose(out WorldBodyPose body) && _entities.TryGet(guid, out WorldEntity npc) &&
        npc.IsCreature && !npc.IsDead && PetitionUiLaw.SellsCharters(npc.NpcFlags) &&
        NpcSessionUiLaw.InRange(Vector3.DistanceSquared(body.Position, npc.Position));

    private void ApplyPetitionShowList(byte[] body)
    {
        PetitionShowList? list = PetitionPackets.ParseShowList(body);
        bool open = list is { } offer && RegistrarAvailable(offer.Npc);
        EmitInterface("petition", "show-list", open ? "OPEN" : "REFUSED", list?.Npc ?? 0,
            $"cost={list?.Cost ?? 0};body={Convert.ToHexString(body)}");
        if (!open) return;
        bool wasOpen = _registrar is not null;
        _registrar = list;
        _registrarPurchasePage = false;
        Array.Clear(_registrarName);
        if (!wasOpen) PlayUiSound("igQuestListOpen", "ui.petition");
    }

    private bool CloseRegistrar(bool playSound = true)
    {
        if (_registrar is null) return false;
        _registrar = null;
        _registrarPurchasePage = false;
        Array.Clear(_registrarName);
        if (playSound) PlayUiSound("igQuestListClose", "ui.petition");
        return true;
    }

    private void ShowRegistrarPurchasePage()
    {
        _registrarPurchasePage = _registrarNameFocus = true;
        Array.Clear(_registrarName);
    }

    /// <summary>The purchase page has named the price; this is its one paid action. The window goes with the send,
    /// so a second press has nothing to press.</summary>
    private bool BuyCharter()
    {
        if (_registrar is not { } offer || PetitionCommandRefused("buying a guild charter") ||
            RefuseTacticalFrozenActor(offer.Npc, "buy a charter from it") || !RegistrarAvailable(offer.Npc)) return false;
        string name = PetitionUiLaw.ReadName(_registrarName);
        uint purse = _entities.TryGet(LocalPlayerGuid, out WorldEntity self) ? self.Fields.Coinage : 0;
        if (PetitionUiLaw.BuyProblem(CurrentGuildId() != 0, OwnCharterItem() != 0, name, purse, offer.Cost) is { } problem)
        {
            PetitionError(problem);
            _registrarNameFocus = true;
            return false;
        }
        bool sent = _net!.Petition(Op.CMSG_PETITION_BUY, PetitionPackets.BuildBuy(offer.Npc, name, offer.Index));
        EmitInterface("petition", "buy", sent ? "SENT" : "SEND_FAILED", offer.Npc,
            $"name={SanitizeEvidence(name)};cost={offer.Cost}");
        if (sent) CloseRegistrar();
        return sent;
    }

    private bool TurnInCharter()
    {
        if (_registrar is not { } offer || PetitionUiLaw.Waiting(_petitionTurnInSentAt, NowSeconds()) ||
            PetitionCommandRefused("handing in a guild charter") || !RegistrarAvailable(offer.Npc)) return false;
        ulong charter = OwnCharterItem();
        if (PetitionUiLaw.TurnInProblem(CurrentGuildId() != 0, charter != 0) is { } problem)
        {
            PetitionError(problem);
            return false;
        }
        bool sent = _net!.Petition(Op.CMSG_TURN_IN_PETITION, PetitionPackets.BuildGuid(charter));
        if (sent) _petitionTurnInSentAt = NowSeconds();
        EmitInterface("petition", "turn-in", sent ? "SENT" : "SEND_FAILED", charter, "");
        return sent;
    }

    private void ApplyTurnInPetitionResult(byte[] body)
    {
        uint result = PetitionPackets.ParseTurnInResult(body);
        _petitionTurnInSentAt = 0;
        PetitionUiLaw.Answer answer = PetitionUiLaw.TurnInAnswer(result);
        if (answer.Key.Length > 0) PetitionError(answer.Key);
        if (answer.Closes)
        {
            CloseRegistrar();
            ClosePetition();   // the charter is gone
        }
        EmitInterface("petition", "turn-in-result", result == 0 ? "SUCCESS" : $"FAILED-{result}", 0, "");
    }

    // ---- the signature sheet ------------------------------------------------------------------------------

    /// <summary>Right-click on a charter in your bags.</summary>
    private bool OpenCharterItem(ulong item)
    {
        if (PetitionCommandRefused("opening a guild charter")) return false;
        if (CurrentGuildId() != 0)
        {
            PetitionError("ERR_ALREADY_IN_GUILD");   // the server would not answer
            return false;
        }
        bool sent = _net!.Petition(Op.CMSG_PETITION_SHOW_SIGNATURES, PetitionPackets.BuildGuid(item));
        EmitInterface("petition", "show-signatures", sent ? "SENT" : "SEND_FAILED", item, "");
        return sent;
    }

    private void ApplyPetitionSignatures(byte[] body)
    {
        PetitionSignatures sheet = PetitionPackets.ParseSignatures(body);
        bool ignored = _ignored.Contains(sheet.Owner);
        EmitInterface("petition", "signatures", ignored ? "IGNORED" : "OPEN", sheet.Item,
            $"owner=0x{sheet.Owner:X16};petition={sheet.PetitionId};signers={sheet.Signers.Count}");
        if (ignored) return;
        bool wasOpen = _petition is not null;
        if (_petition is { } shown && shown.Item != sheet.Item) ClosePetition(playSound: false);
        if (_petition is null) _petitionSignSentAt = 0;
        _petition = sheet;
        // Always asked: a rename since the last look changes the title.
        _net?.Petition(Op.CMSG_PETITION_QUERY, PetitionPackets.BuildQuery(sheet.PetitionId, sheet.Item));
        if (!wasOpen) PlayUiSound("igQuestListOpen", "ui.petition");
    }

    private void ApplyPetitionQuery(byte[] body)
    {
        PetitionInfo info = PetitionPackets.ParseQuery(body);
        _petitionInfos[info.PetitionId] = info;
        EmitInterface("petition", "query", "DECODED", 0,
            $"petition={info.PetitionId};name={SanitizeEvidence(info.Name)};max={info.MaxSignatures}");
    }

    private bool ClosePetition(bool playSound = true)
    {
        if (_petition is not { } sheet) return false;
        _petition = null;
        HidePetitionRename();
        if (PetitionUiLaw.DeclinesOnClose(sheet, LocalPlayerGuid, _petitionSignSentAt > 0))
            _net?.Petition(Op.MSG_PETITION_DECLINE, PetitionPackets.BuildGuid(sheet.Item));
        _petitionSignSentAt = 0;
        if (playSound) PlayUiSound("igQuestListClose", "ui.petition");
        return true;
    }

    private bool SignPetition()
    {
        if (_petition is not { } sheet || PetitionUiLaw.Waiting(_petitionSignSentAt, NowSeconds()) ||
            !PetitionUiLaw.CanSign(sheet, LocalPlayerGuid, PetitionMaxSignatures(sheet)) ||
            PetitionCommandRefused("signing a guild charter")) return false;
        if (CurrentGuildId() != 0) { PetitionError("ERR_PETITION_IN_GUILD"); return false; }
        bool sent = _net!.Petition(Op.CMSG_PETITION_SIGN, PetitionPackets.BuildSign(sheet.Item));
        if (sent) _petitionSignSentAt = NowSeconds();
        EmitInterface("petition", "sign", sent ? "SENT" : "SEND_FAILED", sheet.Item, "");
        return sent;
    }

    private void ApplyPetitionSignResult(byte[] body)
    {
        PetitionSignResult result = PetitionPackets.ParseSignResult(body);
        EmitInterface("petition", "sign-result", result.Result == 0 ? "SUCCESS" : $"FAILED-{result.Result}",
            result.Item, $"signer=0x{result.Signer:X16}");
        if (result.Signer != LocalPlayerGuid)
        {
            // The owner's copy of somebody else's signature.
            if (result.Result != 0) return;
            if (_petition is { } mine && mine.Item == result.Item)
                _petition = PetitionUiLaw.WithSigner(mine, result.Signer);
            _petitionNameLines.Add((result.Signer, "ERR_PETITION_SIGNED_S"));
            return;
        }
        PetitionUiLaw.Answer answer = PetitionUiLaw.SignAnswer(result.Result);
        if (answer.Error) PetitionError(answer.Key);
        else AddChatMessage(PetitionText(answer.Key));
        if (_petition is not { } sheet || sheet.Item != result.Item) return;
        if (answer.Closes)
        {
            // Answered: closing now is no refusal to sign.
            _petitionSignSentAt = NowSeconds();
            ClosePetition();
        }
        else _petitionSignSentAt = 0;
    }

    private void ApplyPetitionDecline(byte[] body)
    {
        ulong decliner = PetitionPackets.ParseDecline(body);
        _petitionNameLines.Add((decliner, "ERR_PETITION_DECLINED_S"));
        EmitInterface("petition", "decline", "RECEIVED", decliner, "");
    }

    private bool RequestSignature()
    {
        if (_petition is not { } sheet || sheet.Owner != LocalPlayerGuid ||
            !PetitionUiLaw.CanRequest(sheet, PetitionMaxSignatures(sheet)) ||
            PetitionCommandRefused("asking for a signature")) return false;
        ulong guid = _selectionGuid;
        bool exists = _entities.TryGet(guid, out WorldEntity target);
        RaceTeam? own = BattlefieldRaceTeam(LocalPlayerGuid), theirs = BattlefieldRaceTeam(guid);
        (PetitionUiLaw.OfferOutcome outcome, string key) = PetitionUiLaw.Offer(new(exists,
            exists && target.IsPlayer, guid == LocalPlayerGuid,
            own is not null && theirs is not null && own != theirs,
            exists && target.IsPlayer && target.Fields.PlayerGuildId != 0));
        string name = exists && target.IsPlayer ? TryResolveGroupLootName(guid) ?? "" : "";
        if (outcome == PetitionUiLaw.OfferOutcome.Silent) return false;
        if (outcome == PetitionUiLaw.OfferOutcome.Refuse) { PetitionError(key, name); return false; }
        bool sent = _net!.Petition(Op.CMSG_OFFER_PETITION, PetitionPackets.BuildOffer(sheet.Item, guid));
        if (sent) _petitionNameLines.Add((guid, key));
        if (sent && IsRtsGroupableBot(guid))
            AddChatMessage($"{ResolveUnitName(guid)} is a bot. Bots do not answer guild charters yet.");
        EmitInterface("petition", "offer", sent ? "SENT" : "SEND_FAILED", guid, $"item=0x{sheet.Item:X16}");
        return sent;
    }

    // ---- renaming -----------------------------------------------------------------------------------------

    private void ShowPetitionRename()
    {
        if (_petition is not { } sheet || sheet.Owner != LocalPlayerGuid ||
            PetitionCommandRefused("renaming the guild")) return;
        HidePetitionRename();
        _petitionRenameItem = sheet.Item;
        bool dead = _entities.TryGet(LocalPlayerGuid, out WorldEntity self) && self.IsDead;
        ExecuteStaticPopupPlan(StaticPopupCoordinatorLaw.Show(_staticPopupSlots, PetitionUiLaw.RenameDefinition, dead));
    }

    private void HidePetitionRename()
    {
        ExecuteStaticPopupPlan(StaticPopupCoordinatorLaw.HideByType(_staticPopupSlots, PetitionUiLaw.RenamePopupType));
        _petitionRenameItem = 0;
    }

    private bool SubmitPetitionRename()
    {
        ulong item = _petitionRenameItem;
        if (item == 0 || PetitionCommandRefused("renaming the guild")) return false;
        string name = PetitionUiLaw.ReadName(_petitionRenameInput);
        if (PetitionUiLaw.NameProblem(name) is { } problem) { PetitionError(problem); return false; }
        bool sent = _net!.Petition(Op.MSG_PETITION_RENAME, PetitionPackets.BuildRename(item, name));
        EmitInterface("petition", "rename", sent ? "SENT" : "SEND_FAILED", item, $"name={SanitizeEvidence(name)}");
        return sent;
    }

    private void ApplyPetitionRename(byte[] body)
    {
        (ulong item, string name) = PetitionPackets.ParseRename(body);
        EmitInterface("petition", "rename-result", "SUCCESS", item, $"name={SanitizeEvidence(name)}");
        if (_petition is { } sheet && sheet.Item == item &&
            _petitionInfos.TryGetValue(sheet.PetitionId, out PetitionInfo info))
            _petitionInfos[sheet.PetitionId] = info with { Name = name };
    }

    private void ApplyPetitionRenamePopupEffect(StaticPopupCoordinatorLaw.Effect effect)
    {
        switch (effect.Kind)
        {
            case StaticPopupCoordinatorLaw.EffectKind.ClearEditBox:
                Array.Clear(_petitionRenameInput); break;
            case StaticPopupCoordinatorLaw.EffectKind.OnShow:
                _petitionRenameFocusRequested = true; break;
            case StaticPopupCoordinatorLaw.EffectKind.Accept:
            case StaticPopupCoordinatorLaw.EffectKind.EditBoxEnter:
                SubmitPetitionRename(); break;
            case StaticPopupCoordinatorLaw.EffectKind.OnHide:
                Array.Clear(_petitionRenameInput);
                _petitionRenameFocusRequested = _petitionRenameEditFocused = false;
                _petitionRenameItem = 0;
                if (_chatEditOpen) _chatEditJustOpened = true;
                break;
        }
    }

    // ---- every frame --------------------------------------------------------------------------------------

    private void UpdatePetitionLifecycle()
    {
        if (_registrar is { } offer && !RegistrarAvailable(offer.Npc))
        {
            CloseRegistrar();
            EmitInterface("petition", "lifecycle-close", "CLOSED", offer.Npc, "registrar");
        }
        // Your own charter was destroyed or handed in while its sheet was open.
        if (_petition is { } sheet && sheet.Owner == LocalPlayerGuid && !_entities.TryGet(sheet.Item, out _))
            ClosePetition();
        for (int i = 0; i < _petitionNameLines.Count;)
        {
            (ulong guid, string key) = _petitionNameLines[i];
            if (TryResolveGroupLootName(guid) is not { } name) { i++; continue; }
            AddChatMessage(PetitionText(key).Replace("%s", name));
            _petitionNameLines.RemoveAt(i);
        }
    }
}
