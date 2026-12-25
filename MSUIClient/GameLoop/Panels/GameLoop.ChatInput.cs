using System.Numerics;
using System.Text;
using ImGuiNET;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>
/// The typed side of chat: the type a new line opens in, the recalled lines, what happens to a
/// line before it is sent, and the slash verbs of <see cref="ClientSlashCommandLaw"/>.
/// </summary>
public sealed partial class GameLoop
{
    private ChatFrameLaw.MsgType _chatStickyType = ChatFrameLaw.MsgType.Say;
    /// <summary>The type of an unprefixed line in the open edit box.</summary>
    private ChatFrameLaw.MsgType _chatBaseType = ChatFrameLaw.MsgType.Say;
    private readonly ChatInputHistory _chatHistory = new();
    private readonly ChatAwayState _chatAway = new();
    private readonly Random _drunkDice = new();

    private bool InRaidGroup => _partyInGroup && _partyGroupType == 1;
    private bool LeadsGroup => _partyInGroup && _partyLeaderGuid != 0 && _partyLeaderGuid == LocalPlayerGuid;

    private ChatSendLaw.Sender ChatSender() => new(_partyInGroup, InRaidGroup, LeadsGroup,
        (_partyOwnFlags & 0x80) != 0,
        _entities.TryGet(LocalPlayerGuid, out WorldEntity self) && self.IsDead);

    private ChatFrameLaw.MsgType ChatTypeOnOpen() => ChatInputLaw.OnOpen(
        _chatStickyType, _partyInGroup, InRaidGroup, CurrentGuildId() != 0);

    /// <summary>A line from the edit box: remembered, and its type kept for the next line.</summary>
    private void SubmitTypedChatLine(string line)
    {
        _chatHistory.Add(ChatInputLaw.HistoryText(line, _chatBaseType));
        if (SubmitChatLine(line, _chatBaseType) is { } sent)
            _chatStickyType = ChatInputLaw.AfterSend(_chatStickyType, sent);
    }

    /// <summary>Alt-Up / Alt-Down walk the sent lines; the arrows alone stay with the caret.</summary>
    private unsafe void RecallChatLine(ImGuiInputTextCallbackData* data)
    {
        if (!ImGui.GetIO().KeyAlt) return;
        string? line = ImGui.IsKeyPressed(ImGuiKey.UpArrow) ? _chatHistory.Older()
            : ImGui.IsKeyPressed(ImGuiKey.DownArrow) ? _chatHistory.Newer() : null;
        if (line is null) return;
        var text = new ImGuiInputTextCallbackDataPtr(data);
        text.DeleteChars(0, text.BufTextLen);
        text.InsertChars(0, line);
    }

    /// <summary>Everything between the parsed line and CMSG_MESSAGECHAT.</summary>
    private void SendChatLine(ChatFrameLaw.MsgType type, string? target, string message)
    {
        ObserveOwnAwayFlags();
        if (type is ChatFrameLaw.MsgType.Afk or ChatFrameLaw.MsgType.Dnd)
        {
            SendAwayLine(type, message);
            return;
        }
        if (message.Length == 0) return;
        ClearAfkOnActivity();
        ChatSendLaw.Sender sender = ChatSender();
        if (!ChatInputLaw.IsServerCommand(message))
        {
            if (ChatSendLaw.Refusal(type, sender) is { } key)
            {
                string refusal = InventoryGlobalString(key, "That chat cannot be used now.");
                if (ChatSendLaw.RefusalIsScreenError(key)) ShowUiError(refusal);
                else AddChatMessage(refusal);
                return;
            }
            message = ChatSendLaw.ExpandTokens(message, ChatTargetName(),
                InventoryGlobalString("TARGET_TOKEN_NOT_FOUND", "<no target>"));
            if (_entities.TryGet(LocalPlayerGuid, out WorldEntity self) &&
                self.Fields.PlayerDrunkByte is > 0 and byte drunk)
                message = ChatSendLaw.Slur(message, ChatSendLaw.DrunkStrength(drunk),
                    _drunkDice.NextSingle, InventoryGlobalString("SLURRED_SPEECH", "%s ..."));
            if (message.Length > ChatInputLaw.MaxLineChars) message = message[..ChatInputLaw.MaxLineChars];
        }
        _net?.SendChat((uint)ChatSendLaw.OutgoingType(type, sender), target, message);
        if (type == ChatFrameLaw.MsgType.Whisper && target is { Length: > 0 }) _lastToldTarget = target;
    }

    /// <summary>The name behind %t: the target of the body being driven.</summary>
    private string? ChatTargetName()
    {
        if (_selectionGuid == 0) return null;
        if (TryAutoFollowName(_selectionGuid, out string player)) return player;
        return _entities.TryGet(_selectionGuid, out WorldEntity unit) && unit.IsCreature
            ? ResolveCreatureOrPetName(unit, "") : null;
    }

    // ── AFK and DND ─────────────────────────────────────────────────────────────────────────

    private void ObserveOwnAwayFlags()
    {
        if (_entities.TryGet(LocalPlayerGuid, out WorldEntity self))
            _chatAway.Observe(self.Fields.PlayerFlags, NowSeconds());
    }

    private void SendAwayLine(ChatFrameLaw.MsgType type, string message)
    {
        bool afk = type == ChatFrameLaw.MsgType.Afk;
        ChatAwayLaw.Outcome outcome = afk
            ? ChatAwayLaw.Afk(_chatAway.IsAfk, message,
                InventoryGlobalString("DEFAULT_AFK_MESSAGE", "Away"))
            : ChatAwayLaw.Dnd(_chatAway.IsDnd, message,
                InventoryGlobalString("DEFAULT_DND_MESSAGE", "Busy"));
        if (outcome.LineKey is { } key)
            AddChatMessage(ChatNoticeLaw.Printf(
                InventoryGlobalString(key, afk ? "AFK: %s" : "DND: %s"), outcome.Body));
        if (_net?.SendChat((uint)type, null, outcome.Body) != true) return;
        bool on = outcome.Body.Length > 0;
        if (afk) _chatAway.ExpectAfk(on, NowSeconds());
        else _chatAway.ExpectDnd(on, NowSeconds());
    }

    /// <summary>With Auto Clear AFK on, talking or walking ends a standing AFK, whichever body walks.</summary>
    private void ClearAfkOnActivity()
    {
        bool inCombat = _entities.TryGet(LocalPlayerGuid, out WorldEntity self) &&
            (self.Fields.UnitFlags & 0x80000) != 0;
        if (ChatAwayLaw.ClearsAfk(_chatAway.IsAfk, inCombat, acted: Settings.Controls.AutoClearAfk))
            SendAwayLine(ChatFrameLaw.MsgType.Afk, "");
    }

    // ── Names to units ──────────────────────────────────────────────────────────────────────

    /// <summary>The client's by-name search from the body being driven: any named unit in sight, or
    /// a group member out of sight. Only names already known take part; nothing is asked for.</summary>
    private ulong FindUnitByName(string query, bool playersOnly)
    {
        if (!TryGetInteractionBodyPose(out WorldBodyPose body)) return 0;
        var candidates = new List<UnitNameSearchLaw.Candidate>();
        foreach (WorldEntity unit in _entities.Entities.Values)
        {
            string name;
            if (unit.IsPlayer) { if (!TryAutoFollowName(unit.Guid, out name)) continue; }
            else if (unit.IsCreature && !playersOnly) name = ResolveCreatureOrPetName(unit, "");
            else continue;
            candidates.Add(new(unit.Guid, name, Vector3.DistanceSquared(body.Position, unit.Position)));
        }
        foreach (PartyMember member in _partyMembers)
            if (!_entities.TryGet(member.Guid, out _))
                candidates.Add(new(member.Guid, member.Name, UnitNameSearchLaw.UnseenDistance));
        return UnitNameSearchLaw.Resolve(query, candidates);
    }

    /// <summary>The name a verb acts on: the typed one, else the targeted player's. A unit token
    /// (target, player, party2, raid7) stands for that unit's name.</summary>
    private string? ResolveSlashPlayerName(string args)
    {
        string typed = args.Trim();
        return typed.Length > 0 && SlashTokenGuid(typed) is { } guid
            ? TryAutoFollowName(guid, out string name) ? name : null
            : ResolveGroupSlashTarget(typed);
    }

    private ulong? SlashTokenGuid(string token)
    {
        string unit = token.ToLowerInvariant();
        if (unit == "target") return _selectionGuid;
        if (unit == "player") return ControlledGuid;
        if (unit.StartsWith("party", StringComparison.Ordinal) &&
            int.TryParse(unit.AsSpan(5), out int seat) && seat is >= 1 and <= 4)
        {
            PartyMember[] seats = PartyFrameMembers();
            return seat <= seats.Length ? seats[seat - 1].Guid : 0;
        }
        if (unit.StartsWith("raid", StringComparison.Ordinal) &&
            int.TryParse(unit.AsSpan(4), out int row) && row is >= 1 and <= 40)
            return row <= _partyMembers.Count ? _partyMembers[row - 1].Guid : 0;
        return null;
    }

    // ── The stock verbs ─────────────────────────────────────────────────────────────────────

    /// <summary>Runs one <see cref="ClientSlashCommandLaw"/> verb. /target and /assist act for the
    /// body being driven; friends, guild and duel verbs belong to the logged-in character.</summary>
    private void RunClientSlashCommand(ClientSlashCommand verb, string args)
    {
        string text = args.Trim();
        switch (verb)
        {
            case ClientSlashCommand.Target: SlashTarget(text); break;
            case ClientSlashCommand.Assist: SlashAssist(text); break;
            case ClientSlashCommand.Yield:
                if (_duelArbiter != 0) _net?.DuelCancelled(_duelArbiter);
                break;
            case ClientSlashCommand.Time:
                (int hour, int minute) = GameTimeUiLaw.TimeParts(_worldClock.CurrentHours);
                AddChatMessage(ChatNoticeLaw.Printf(hour >= 12
                        ? InventoryGlobalString("TIME_TWELVEHOURPM", "%d:%02d PM")
                        : InventoryGlobalString("TIME_TWELVEHOURAM", "%d:%02d AM"),
                    hour % 12 == 0 ? 12 : hour % 12, minute));
                break;
            case ClientSlashCommand.ChatLog: ToggleChatLog(combat: false); break;
            case ClientSlashCommand.CombatLog: ToggleChatLog(combat: true); break;
            case ClientSlashCommand.Friends:
                if (ResolveSlashPlayerName(text) is { } friend) _net?.AddFriend(friend);
                else OpenSocial();
                break;
            case ClientSlashCommand.RemoveFriend:
                if (ResolveSlashPlayerName(text) is { } former && KnownPlayerGuid(former) is > 0 and ulong gone &&
                    _friends.Any(row => row.Guid == gone))
                    _net?.DeleteFriend(gone);
                break;
            case ClientSlashCommand.Ignore: SlashIgnore(text, remove: false); break;
            case ClientSlashCommand.Unignore: SlashIgnore(text, remove: true); break;
            case ClientSlashCommand.GuildInvite: WithSlashName(text, name => _net?.GuildInvite(name)); break;
            case ClientSlashCommand.GuildRemove: WithSlashName(text, name => _net?.GuildRemove(name)); break;
            case ClientSlashCommand.GuildPromote: WithSlashName(text, name => PromoteGuildMember(name)); break;
            case ClientSlashCommand.GuildDemote: WithSlashName(text, name => DemoteGuildMember(name)); break;
            case ClientSlashCommand.GuildLeader: WithSlashName(text, name => _net?.GuildLeader(name)); break;
            case ClientSlashCommand.GuildQuit: LeaveGuild(); break;
            case ClientSlashCommand.GuildDisband:
                if (CurrentGuildId() != 0 && CurrentGuildRank() == 0) ShowGuildDisbandPopup();
                break;
            case ClientSlashCommand.GuildMotd: if (text.Length > 0) SetGuildMotd(text); break;
            case ClientSlashCommand.GuildRoster: if (!_guildOpen) ToggleSocialTab(2); break;
            case ClientSlashCommand.GuildInfo: _net?.GuildInfo(); break;
            case ClientSlashCommand.GuildWho:
                if (CurrentGuildId() != 0 && _guildName.Length > 0) ChatWho($"g-\"{_guildName}\"");
                break;
        }
    }

    private void ShowGuildDisbandPopup() => ExecuteStaticPopupPlan(StaticPopupCoordinatorLaw.Show(
        _staticPopupSlots, ConfirmPopupUiLaw.GuildDisbandDefinition,
        _entities.TryGet(LocalPlayerGuid, out WorldEntity self) && self.IsDead));

    private string GuildDisbandPromptText() =>
        InventoryGlobalString("CONFIRM_GUILD_DISBAND", "Disband your guild?");

    private void WithSlashName(string args, Action<string> act)
    {
        if (ResolveSlashPlayerName(args) is { } name) act(name);
    }

    private void SlashTarget(string text)
    {
        if (!CanAuthorControlledGameplay) return;
        ulong guid = text.Length == 0
            ? _entities.TryGet(_selectionGuid, out WorldEntity now) && now.IsPlayer ? _selectionGuid : 0
            : SlashTokenGuid(text) ?? FindUnitByName(text, playersOnly: false);
        if (guid != 0) CommitSelection(guid, beginAttack: false);
        else if (text.Length > 0) ShowUnitNameMiss(text);
    }

    private void SlashAssist(string text)
    {
        if (!CanAuthorControlledGameplay) return;
        ulong basis = text.Length == 0 ? _selectionGuid
            : SlashTokenGuid(text) ?? FindUnitByName(text, playersOnly: true);
        if (basis == 0 || !_entities.TryGet(basis, out WorldEntity unit))
        {
            ShowUnitNameMiss(text);
            return;
        }
        if (unit.Fields.Target is > 0 and ulong assisted) SelectAssisted(assisted);
    }

    private void ShowUnitNameMiss(string text)
    {
        string key = UnitNameSearchLaw.MissKey(text);
        ShowUiError(InventoryGlobalString(key, text.Length == 0 ? "No target." : "No such unit."));
    }

    /// <summary>/ignore turns a name on or off; without a name both verbs open the ignore list.</summary>
    private void SlashIgnore(string text, bool remove)
    {
        if (ResolveSlashPlayerName(text) is not { } name)
        {
            OpenSocial();
            _showIgnore = true;
            return;
        }
        ulong guid = KnownPlayerGuid(name);
        if (guid != 0 && _ignored.Contains(guid)) _net?.DeleteIgnore(guid);
        else if (!remove) _net?.AddIgnore(name);
    }

    /// <summary>A /who from chat. A small answer is printed; the Who page keeps its own.</summary>
    private void ChatWho(string filter)
    {
        bool pageOpen = _socialOpen && _socialPage == 1;
        SendWhoFilter(filter);
        _whoAnswersInChat = !pageOpen;
    }

    // ── /chatlog and /combatlog ─────────────────────────────────────────────────────────────

    private StreamWriter? _chatLogFile, _combatLogFile;

    private void ToggleChatLog(bool combat)
    {
        ref StreamWriter? file = ref combat ? ref _combatLogFile : ref _chatLogFile;
        string prefix = combat ? "COMBATLOG" : "CHATLOG";
        if (file is not null)
        {
            file.Dispose();
            file = null;
            AddChatMessage(InventoryGlobalString(prefix + "DISABLED", "Logging is off."));
            return;
        }
        string path = Path.Combine(_config.RepoRoot, "Logs", combat ? "WoWCombatLog.txt" : "WoWChatLog.txt");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            file = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write,
                FileShare.ReadWrite)) { AutoFlush = true };
            AddChatMessage(InventoryGlobalString(prefix + "ENABLED", $"Logging to {path}"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AddChatMessage($"Could not write {path}: {ex.Message}");
        }
    }

    private void WriteChatLog(string line, ChatFrameLaw.MsgType type)
    {
        bool combat = ChatFrameLaw.IsCombatType(type);
        if ((combat ? _combatLogFile : _chatLogFile) is not { } file) return;
        var plain = new StringBuilder();
        foreach (UiTextMarkupLine row in UiTextMarkupLaw.Parse(line, Vector4.One))
            foreach (UiTextColorRun run in row.Runs) plain.Append(run.Text);
        try
        {
            file.WriteLine($"{DateTime.Now:M/d HH:mm:ss.fff}  {plain}");
        }
        catch (IOException ex)
        {
            Console.WriteLine($"[chat] log write failed, logging stopped: {ex.Message}");
            if (combat) _combatLogFile = null;
            else _chatLogFile = null;
        }
    }
}
