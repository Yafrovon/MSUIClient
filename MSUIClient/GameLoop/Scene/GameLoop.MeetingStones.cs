using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>
/// The meeting stone queue: joining at a stone, the icon by the minimap with its Leave question,
/// and the server's lines. The server queues the session's own character, never a driven one.
/// </summary>
public sealed partial class GameLoop
{
    private uint _meetingStoneArea;
    private (ulong Player, int Map)? _meetingStoneAsked;
    private readonly List<ulong> _meetingStoneMembers = [];

    private int MeetingStonePartyOthers => _partyMembers.Count(member =>
        member.Guid != LocalPlayerGuid && (member.Subgroup & 0x7f) == (_partyOwnFlags & 0x7f));

    private void ResetMeetingStone()
    {
        _meetingStoneArea = 0;
        _meetingStoneAsked = null;
        _meetingStoneMembers.Clear();
        ExecuteStaticPopupPlan(StaticPopupCoordinatorLaw.HideByType(_staticPopupSlots, MeetingStoneLaw.PopupType));
    }

    /// <summary>Asks for the queue at every arrival in a world, and writes the member lines whose
    /// name has come in.</summary>
    private void UpdateMeetingStone()
    {
        if (_net is null || _net.State == NetState.CharacterSelect)
        {
            if (_meetingStoneAsked is not null || _meetingStoneArea != 0) ResetMeetingStone();
            return;
        }
        if (!_net.IsInWorld || !_entities.TryGet(LocalPlayerGuid, out _)) return;
        var here = (LocalPlayerGuid, _config.Start.Map);
        if (_meetingStoneAsked != here && _net.MeetingStoneStatus()) _meetingStoneAsked = here;
        foreach (ulong member in _meetingStoneMembers.ToArray())
        {
            if (!_playerNames.TryGetValue(member, out string? name)) continue;
            _meetingStoneMembers.Remove(member);
            if (name.Length > 0)
                AddChatMessage(LootChatLaw.Fill(InventoryGlobalString(
                    "ERR_MEETING_STONE_MEMBER_ADDED_S", "%s joined the group through the meeting stone."), name));
        }
    }

    private string JoinMeetingStone(WorldEntity stone)
    {
        if (ControlledGuid != LocalPlayerGuid || !_entities.TryGet(LocalPlayerGuid, out WorldEntity player))
        {
            ShowUiError("Only your own character can use a meeting stone.");
            return "REFUSED_COMPANION";
        }
        if (RefuseTacticalFreezeLiveCommand("using a meeting stone")) return "REFUSED_FROZEN";
        (int, int)? levels = _gameObjectTemplates.TryGetValue(stone.Entry, out GameObjectTemplate? template)
            ? (template.Data[0], template.Data[1]) : null;
        if (MeetingStoneLaw.JoinRefusal(MeetingStonePartyOthers, _partyLeaderGuid == LocalPlayerGuid,
                _partyGroupType == 1, player.Level, levels) is { } refusal)
        {
            ShowMeetingStoneLine(refusal);
            return "REFUSED_" + refusal.Key;
        }
        return _net!.MeetingStoneJoin(stone.Guid) ? "SENT_MEETING_STONE" : "SEND_FAILED";
    }

    private void ApplyMeetingStone(Op opcode, byte[] body)
    {
        MeetingStoneLaw.Line? line = null;
        switch (opcode)
        {
            case Op.SMSG_MEETINGSTONE_SETQUEUE:
                (uint area, byte status) = MeetingStonePackets.ParseSetQueue(body);
                line = MeetingStoneLaw.StatusLine(status, _meetingStoneArea, area);
                _meetingStoneArea = area;
                if (area == 0) ExecuteStaticPopupPlan(StaticPopupCoordinatorLaw.HideByType(
                    _staticPopupSlots, MeetingStoneLaw.PopupType));
                EmitInterface("meeting-stone", "queue", "DECODED", LocalPlayerGuid, $"area={area};status={status}");
                break;
            case Op.SMSG_MEETINGSTONE_MEMBER_ADDED:
                ulong member = MeetingStonePackets.ParseMemberAdded(body);
                _meetingStoneMembers.Add(member);
                if (!_playerNames.ContainsKey(member) && _queriedPlayerNames.Add(member)) _net?.NameQuery(member);
                break;
            case Op.SMSG_MEETINGSTONE_JOINFAILED:
                line = MeetingStoneLaw.JoinFailed(MeetingStonePackets.ParseJoinFailed(body));
                break;
            case Op.SMSG_MEETINGSTONE_COMPLETE:
                MeetingStonePackets.RequireEmpty(body);
                line = new("ERR_MEETING_STONE_SUCCESS", "Your group is complete.");
                break;
            case Op.SMSG_MEETINGSTONE_IN_PROGRESS:
                MeetingStonePackets.RequireEmpty(body);
                line = new("ERR_MEETING_STONE_IN_PROGRESS", "The meeting stone is still looking for members.");
                break;
        }
        if (line is { } shown) ShowMeetingStoneLine(shown);
    }

    private void ShowMeetingStoneLine(MeetingStoneLaw.Line line)
    {
        string text = InventoryGlobalString(line.Key, line.Fallback);
        if (line.NamedArea != 0) text = LootChatLaw.Fill(text, MeetingStoneAreaName(line.NamedArea));
        if (line.Error) ShowUiError(text);
        else AddChatMessage(text);
    }

    private string MeetingStoneAreaName(uint area)
    {
        EnsureAreaTableForMinimap();
        return _areas?.AreaName(area) is { Length: > 0 } name ? name : InventoryGlobalString("UNKNOWN", "Unknown");
    }

    private void DrawMinimapMeetingStone(ImDrawListPtr dl, Vector2 root, float s)
    {
        if (_meetingStoneArea == 0) return;
        Vector2 frame = root + MeetingStoneLaw.IconOffset;
        uint icon = _gameplayArt?.Handle(MeetingStoneLaw.Icon) ?? 0;
        if (icon != 0)
            dl.AddImage((nint)icon, (frame + new Vector2(7, 6)) * s, (frame + new Vector2(25, 24)) * s);
        DrawMinimapTexture(dl, frame, Vector2.Zero, new(52),
            @"Interface\Minimap\MiniMap-TrackingBorder", Vector2.Zero, Vector2.One);
        Vector2 hitMin = frame * s;
        if (!ImGui.IsMouseHoveringRect(hitMin, hitMin + new Vector2(33) * s, false)) return;
        string prepared = LootChatLaw.Fill(InventoryGlobalString("MEETINGSTONE_TOOLTIP", "Looking for more for %s"),
            MeetingStoneAreaName(_meetingStoneArea));
        OfferPreservedSharedGameTooltipRenderer(new("minimap-meeting-stone", _meetingStoneArea),
            () => HoverTip(prepared));
        if (!ImGui.IsMouseClicked(ImGuiMouseButton.Left)) return;
        bool dead = _entities.TryGet(LocalPlayerGuid, out WorldEntity player) && player.Fields.IsDead;
        ExecuteStaticPopupPlan(StaticPopupCoordinatorLaw.Show(_staticPopupSlots, MeetingStoneLaw.LeaveDefinition, dead));
    }

    private void ApplyMeetingStonePopupEffect(StaticPopupCoordinatorLaw.EffectKind kind)
    {
        if (kind != StaticPopupCoordinatorLaw.EffectKind.Accept || _meetingStoneArea == 0) return;
        if (MeetingStoneLaw.LeaveRefusal(MeetingStonePartyOthers, _partyLeaderGuid == LocalPlayerGuid) is { } refusal)
        {
            ShowMeetingStoneLine(refusal);
            return;
        }
        if (RefuseTacticalFreezeLiveCommand("leaving the meeting stone queue")) return;
        bool sent = _net?.MeetingStoneLeave() == true;
        EmitInterface("meeting-stone", "leave", sent ? "SENT" : "SEND_FAILED", LocalPlayerGuid, $"area={_meetingStoneArea}");
    }
}
