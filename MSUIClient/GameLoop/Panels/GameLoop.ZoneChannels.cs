using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;

namespace MSUIClient;

/// <summary>Zone-channel auto-join (General / Trade / LocalDefense) — see <see cref="ZoneChannelLaw"/>.</summary>
public sealed partial class GameLoop
{
    private ChatChannelsCatalog? _chatChannelCatalog;
    private bool _chatChannelCatalogLoaded;
    /// <summary>The zone and the guild membership of the last walk.</summary>
    private uint _zoneChannelsZone;
    private bool _zoneChannelsGuilded;

    /// <summary>World entry: walk again. The numbers stay, because the server keeps a character in
    /// his channels across a map change; a new session clears them with the chat.</summary>
    private void ResetZoneChannels() => _zoneChannelsZone = 0;

    private void LoadChatChannelCatalog()
    {
        if (_chatChannelCatalogLoaded || _mpq is null) return;
        _chatChannelCatalogLoaded = true;
        try { _chatChannelCatalog = ChatChannelsCatalog.Load(_mpq); }
        catch (Exception e) { Console.WriteLine($"[chat] ChatChannels.dbc load failed: {e.Message}"); }
    }

    /// <summary>
    /// Re-walk on the SESSION body's zone (the one CMSG_ZONEUPDATE reports): channels belong to
    /// the logged-in character, not to a possessed bot or the observer rig.
    /// </summary>
    private void RefreshZoneChannels(uint reportedZoneId)
    {
        if (_net is not { IsInWorld: true } || reportedZoneId == 0) return;
        LoadChatChannelCatalog();
        if (_chatChannelCatalog is null || _areas is null) return;
        uint zoneId = _areas.ParentZoneId(reportedZoneId);
        if (zoneId == 0) zoneId = reportedZoneId;
        if (zoneId == _zoneChannelsZone) return;
        _zoneChannelsZone = zoneId;
        WalkZoneChannels();
        RestoreCustomChannels();
    }

    private void WalkZoneChannels()
    {
        if (_net is not { IsInWorld: true } || _zoneChannelsZone == 0 ||
            _chatChannelCatalog is null || _areas is null) return;
        uint zoneId = _zoneChannelsZone;
        string zoneName = _areas.ZoneName(zoneId);
        bool inCity = ((_areas.Flags(zoneId) ?? 0) & ZoneChannelLaw.AreaFlagTradeChannel) != 0;
        string? cityWord = _areas.FirstIdWithFlag(ZoneChannelLaw.AreaFlagCityNameRow) is uint cityRow
            ? _areas.AreaName(cityRow) : null;
        ChatCharacterSettings? own = OwnChatSettings(create: false);
        _zoneChannelsGuilded = CurrentGuildId() != 0;
        // A guild member is not a recruit: his recruitment channel goes, number and all.
        foreach (ChatChannelsCatalog.Row row in _chatChannelCatalog.Rows)
            if (row.IsGuildRecruitment && _zoneChannelsGuilded &&
                own?.JoinedZoneRows.Contains(row.Id) != true && _channelSlots.DropRow(row.Id) is { } held)
                _net.LeaveChannel(held);
        List<ZoneChannelWant> wanted = ZoneChannelLaw.Wanted(_chatChannelCatalog, zoneName, inCity,
            cityWord, own?.LeftZoneRows ?? [], own?.JoinedZoneRows ?? [], _zoneChannelsGuilded,
            _channelSlots.HasRow);
        List<ChannelWireEdit> edits = _channelSlots.Walk(wanted);
        foreach (ChannelWireEdit edit in edits)
            if (edit.Join) _net.JoinChannel(edit.Name);
            else _net.LeaveChannel(edit.Name);
        EmitInterface("chat", "zone-channels", "WALKED", _net.PlayerGuid,
            $"zone={zoneId};name={SanitizeEvidence(zoneName)};city={inCity};" +
            $"leave={edits.Count(edit => !edit.Join)};join={edits.Count(edit => edit.Join)};" +
            $"held={string.Join('|', _channelSlots.Names)}");
    }

    /// <summary>Joining or leaving a guild changes the recruitment channel at once.</summary>
    private void UpdateGuildRecruitmentChannel()
    {
        if (_zoneChannelsZone != 0 && _entities.TryGet(LocalPlayerGuid, out _) &&
            CurrentGuildId() != 0 != _zoneChannelsGuilded) WalkZoneChannels();
    }
}
