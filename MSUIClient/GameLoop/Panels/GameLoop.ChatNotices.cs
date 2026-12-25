using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>
/// The lines the client writes on its own: lines waiting for a name, reputation, learned spells,
/// a groupmate's death, the ready check and the channel list.
/// </summary>
public sealed partial class GameLoop
{
    private readonly PendingChatLines _pendingChat = new();
    private readonly PartyDeathEdges _partyDeaths = new();
    private readonly ReadyCheckTally _readyCheck = new();
    private bool _whoAnswersInChat;

    /// <summary>Once per frame while in the world, whether or not the HUD is drawn.</summary>
    private void UpdateChatRuntime()
    {
        double now = NowSeconds();
        _pendingChat.Flush(now);
        ObserveOwnAwayFlags();
        if (IsMoving()) ClearAfkOnActivity();
        UpdateGuildRecruitmentChannel();
        UpdatePartyDeathLines();
        if (!_partyInGroup) _readyCheck.Stop();
        if (_readyCheck.Finish(now) is { } silent) PostReadyCheckResult(silent);
    }

    /// <summary>The per-character half of a session's end; the look is loaded with the next one.</summary>
    private void ResetChatSession()
    {
        PrepareChatFilter();
        _pendingChat.Clear();
        ResetCombatLog();
        _partyDeaths.Clear();
        _readyCheck.Stop();
        _channelSlots.Clear();
        _unsavedChannels.Clear();
        _whoAnswersInChat = false;
        _chatStickyType = ChatFrameLaw.MsgType.Say;
        _chatLookGuid = 0;
    }

    /// <summary>A player's name, asked for once; with <paramref name="force"/> the wait is over and
    /// an unknown one is written as such.</summary>
    private bool TryNamePlayer(ulong guid, bool force, out string name)
    {
        if (guid == 0) { name = ""; return true; }
        if (TryResolveChannelPlayer(guid, out name)) return true;
        if (_entities.TryGet(guid, out WorldEntity unit) && unit.IsCreature &&
            ResolveCreatureOrPetName(unit, "") is { Length: > 0 } creature)
        {
            name = creature;
            return true;
        }
        // An empty cached name is the server's answer that there is no such player.
        force |= _playerNames.ContainsKey(guid);
        if (force) name = InventoryGlobalString("UNKNOWN", "Unknown");
        return force;
    }

    // ── Reputation ──────────────────────────────────────────────────────────────────────────

    /// <summary>Writes one SMSG_SET_FACTION_STANDING. A driven companion's line carries his name:
    /// the standing that moved is his, not the player's.</summary>
    private void PostReputationChanges(ulong owner, ReputationState?[] before,
        IReadOnlyList<(uint Index, int Standing)> updates)
    {
        if (_factionCatalog is null || !_entities.TryGet(owner, out WorldEntity body)) return;
        var bytes = body.Fields.Bytes0;
        var changes = new List<ChatNoticeLaw.Standing>(updates.Count);
        foreach ((uint index, int standing) in updates)
        {
            if (!_factionCatalog.TryGetByReputationIndex((int)index, out FactionInfo faction))
            {
                changes.Add(default(ChatNoticeLaw.Standing) with { Faction = "" });
                continue;
            }
            int basis = faction.BaseStanding(bytes.Race, bytes.Class);
            changes.Add(new(faction.Name, basis + (before[index]?.Standing ?? 0), basis + standing,
                ReputationFrameUiLaw.IsVisible(before[index]?.Flags ?? 0)));
        }
        if (Settings.Controls.ShowReputationCombatText && owner == ControlledGuid)
            foreach (ChatNoticeLaw.Standing moved in changes)
                if (moved.Visible && moved.After != moved.Before)
                    QueueCenterCombatText(CombatTextLaw.Reputation(moved.Faction, moved.After - moved.Before),
                        CenterCombatTextStyle.Info);
        foreach (string line in ChatNoticeLaw.Reputation(changes, ReputationRankIndex,
                     bytes.Gender == 1, InventoryGlobalString))
            AddChatMessage(OwnerPrefix(owner) + line, ChatFrameLaw.MsgType.CombatFactionChange);
    }

    private string SessionPrefix() =>
        ChatNoticeLaw.SessionPrefix(ControlledGuid, LocalPlayerGuid, _net?.PlayerName);

    private string OwnerPrefix(ulong owner) =>
        owner != LocalPlayerGuid && TryAutoFollowName(owner, out string name) ? name + ": " : "";

    // ── Learned spells ──────────────────────────────────────────────────────────────────────

    private void PostSpellLearned(uint spellId, ulong owner)
    {
        NoteSpellForTabFlash(spellId, owner);
        if (ChatSpell(spellId) is { } spell && ChatNoticeLaw.Learned(spell.Attributes, spell.Name,
                spell.Rank, InventoryGlobalString) is { } line)
            AddChatMessage(OwnerPrefix(owner) + line);
    }

    private void PostSpellUnlearned(uint spellId, ulong owner)
    {
        if (ChatSpell(spellId) is { } spell && ChatNoticeLaw.Unlearned(spell.Attributes, spell.CastUi,
                spell.Name, InventoryGlobalString) is { } line)
            AddChatMessage(OwnerPrefix(owner) + line);
    }

    private SpellInfo? ChatSpell(uint spellId)
    {
        if (_mpq is not null) _spellCatalog ??= SpellCatalog.Load(_mpq);
        return _spellCatalog?.TryGet(spellId, out SpellInfo spell) == true ? spell : null;
    }

    // ── A groupmate's death ─────────────────────────────────────────────────────────────────

    private void UpdatePartyDeathLines()
    {
        if (!_partyInGroup) { _partyDeaths.Clear(); return; }
        PartyMember[] members = PartyFrameMembers();
        _partyDeaths.Keep(members.Select(member => member.Guid));
        foreach (PartyMember member in members)
        {
            if (member.Guid == LocalPlayerGuid) continue;
            PartyMemberView view = BuildPartyMemberView(member);
            bool known = view.Connected &&
                (view.Unit is not null || _partyStats.ContainsKey(member.Guid));
            if (_partyDeaths.Observe(member.Guid, known, view.Dead || view.Ghost))
                AddChatMessage(ChatNoticeLaw.Printf(
                    InventoryGlobalString("ERR_PLAYER_DIED_S", "%s died."), member.Name));
        }
    }

    // ── Ready check ─────────────────────────────────────────────────────────────────────────

    /// <summary>/readycheck: the leader's alone, as in the shipped slash handler.</summary>
    private void StartReadyCheckFromChat()
    {
        if (!_partyInGroup)
            AddChatMessage(InventoryGlobalString("ERR_NOT_IN_GROUP", "You are not in a group."));
        else if (!LeadsGroup)
            AddChatMessage(InventoryGlobalString("ERR_NOT_LEADER", "You do not lead the group."));
        else if (_readyCheck.Running)
            ShowUiError(InventoryGlobalString("ERR_READY_CHECK_IN_PROGRESS", "A ready check is running."));
        else _net?.StartReadyCheck();
    }

    /// <summary>The server echoes the start to the leader too. He is not asked; he waits for the
    /// others' answers.</summary>
    private bool BeginLedReadyCheck()
    {
        if (!LeadsGroup)
        {
            if (_playerNames.TryGetValue(_partyLeaderGuid, out string? leader) && leader.Length > 0)
                AddChatMessage(ChatNoticeLaw.Printf(InventoryGlobalString(
                    "ERR_RAID_LEADER_READY_CHECK_START_S", "%s started a ready check"), leader));
            return false;
        }
        StartReadyTally();
        AddChatMessage(InventoryGlobalString("READY_CHECK_START", "Ready check started."));
        return true;
    }

    // ── /chatlist ───────────────────────────────────────────────────────────────────────────

    private bool TryPostChannelList(ChannelListPacket packet, string display, bool force)
    {
        var members = new List<(string Name, byte Flags)>(packet.Members.Count);
        bool complete = true;
        foreach ((ulong guid, byte flags) in packet.Members)
        {
            // Every name is asked for in the same pass, so one round trip answers them all.
            complete &= TryNamePlayer(guid, force, out string name);
            members.Add((name, flags));
        }
        if (!complete) return false;
        foreach (string line in ChatChannelLaw.FormatList(display, packet.Flags, members))
            AddChatMessage(line, ChatFrameLaw.MsgType.ChannelList);
        return true;
    }

    // ── /who ────────────────────────────────────────────────────────────────────────────────

    /// <summary>A small answer to a typed /who goes to chat, a larger one opens the Who page.</summary>
    private void AnswerWho()
    {
        if (!_whoAnswersInChat) return;
        _whoAnswersInChat = false;
        if (_whoTotal > ChatNoticeLaw.WhoChatMaximum)
        {
            OpenWhoPage();
            return;
        }
        EnsureAreaTableForMinimap();
        foreach (string line in ChatNoticeLaw.Who(_who.Select(who => new ChatNoticeLaw.WhoLine(
                     who.Name, who.Guild, who.Level, RaceName((byte)who.Race), ClassName((byte)who.Class),
                     _areas?.ZoneName(who.Area) ?? "")).ToArray(), _whoTotal, InventoryGlobalString))
            AddChatMessage(line);
    }

    private void OpenWhoPage()
    {
        bool wasClosed = !_socialOpen && !_guildOpen;
        _guildOpen = false;
        _socialOpen = true;
        _socialPage = 1;
        if (wasClosed) PlayUiSound(FriendsFrameUiLaw.OpenSound, FriendsFrameUiLaw.SoundCategory);
    }
}
