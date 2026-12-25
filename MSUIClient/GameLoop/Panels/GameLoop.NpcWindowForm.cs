using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private (ulong Body, byte Form) _npcWindowForm;

    /// <summary>The body being driven has just taken a form that cannot talk to people: the open
    /// NPC windows close. Only the change closes them. A window that a shifted body opens stays,
    /// because the server serves it.</summary>
    private void UpdateNpcWindowsForForm()
    {
        if (!_entities.TryGet(ControlledGuid, out WorldEntity body) || !body.IsPlayer) return;
        (ulong Body, byte Form) before = _npcWindowForm;
        _npcWindowForm = (body.Guid, (byte)body.Fields.ShapeshiftForm);
        if (before.Body != body.Guid) return;
        ShapeshiftFormInfo? taken = _shapeshiftForms?.TryGet(_npcWindowForm.Form,
            out ShapeshiftFormInfo row) == true ? row : null;
        if (!SpellFormLaw.EndsNpcTalk(before.Form, _npcWindowForm.Form, taken)) return;

        bool closed = _gossipMenu is not null || _gossipGreeting is not null;
        if (closed) ResetGossip();
        ulong giver = QuestGiverGuid();
        if (giver != 0 && !GuidInfo.IsItem(giver) && !GuidInfo.IsPlayer(giver))
        {
            CloseQuestNpcFrame(playSound: true);
            closed = true;
        }
        closed |= CloseVendorSession();
        closed |= CloseTrainerSession();
        closed |= CloseBankSession();
        closed |= CloseTaxiMap();
        if (_auctionOpen) { ResetAuction(); closed = true; }
        if (_stableOpen) { ResetStable(); closed = true; }
        if (_tabardOpen) { _tabardOpen = false; _tabardVendorGuid = 0; closed = true; }
        if (closed)
            EmitInterface("gossip", "lifecycle-close", "CLOSED", body.Guid, $"form={_npcWindowForm.Form}");
    }
}
