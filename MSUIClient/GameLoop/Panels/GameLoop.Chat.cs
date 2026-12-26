using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    // ── functional-input state (stage 3) ──────────────────────────────────────
    private string _chatInput = "";
    private int _chatInputCursorPos;
    private bool _chatEditCursorToEnd;
    private ImGuiInputTextCallback? _chatEditCallback;
    private bool _chatEditJustOpened, _chatEditActivated;
    // Sender GUIDs already NAME_QUERY'd, so an unresolved sender is asked once.
    private readonly HashSet<ulong> _chatNameQueried = [];
    private readonly List<CombatXpGain> _pendingChatXp = [];
    private List<string?> _chatChannels => _channelSlots.Names;
    private bool _chatMenuOpen, _chatMenuOpenedThisFrame;
    private ChatMenuLevel _chatMenuSubmenu;
    private double _chatMenuCloseAt;
    private string _chatLastTellTarget = "";
    private double _chatWhisperQuietUntil;
    private ExplorationSoundCatalog? _explorationSounds;
    private ChatLanguageCatalog? _chatLanguages;
    private bool _chatLanguageLoadAttempted;

    // The cleaned lines with their 1.12 message types (the type picks the colour through
    // ChatFrameLaw), MaxLines of them for each tab.
    private readonly ChatHistory _chat = new(ChatWindowBook.Slots, ChatFrameLaw.MaxLines);
    private readonly List<UiTextMarkupLine> _chatRows = [];

    private bool _chatEditOpen;                       // edit box shown (Enter) - wired in a later stage
    private ChatFrameLaw.MsgType _chatSendType = ChatFrameLaw.MsgType.Say;
    private int _chatSelectedTab;                     // the docked window in front, by slot

    // ── right-click tab settings menu ───────────────────────────────────────
    // Per-tab visible-type allowlist. A tab with no entry falls back to
    // ChatFrameLaw.VisibleInTab's hardcoded default (seeded into an entry the
    // first time that tab's Channels/System/Other menu is touched).
    private readonly Dictionary<int, HashSet<ChatFrameLaw.MsgType>> _chatVisibilityOverrides = new();
    // Global per-type color overrides (ImGui ABGR). Absent type falls back to
    // ChatFrameLaw.Color's hardcoded default. Global, not per-tab, matching the
    // stock client (a channel's color is the same everywhere it appears).
    private readonly Dictionary<ChatFrameLaw.MsgType, uint> _chatColorOverrides = new();
    private int _chatFontSizePt = 14; // matches ChatFontNormal's shipped size

    private bool _chatTabMenuOpen;
    private int _chatTabMenuTab;
    private Vector2 _chatTabMenuAnchor;
    private double _chatTabMenuCloseAt;
    // Up to 3 levels deep (Root -> Channels -> Party -> its flyout). Index 0 is
    // always Root; a None level at index N means depth N+ is closed.
    private readonly ChatTabMenuLevel[] _chatTabMenuStack =
        [ChatTabMenuLevel.Root, ChatTabMenuLevel.None, ChatTabMenuLevel.None];
    private readonly int[] _chatTabMenuHover = [-1, -1, -1];
    private readonly int[] _chatTabMenuParentRow = [-1, -1, -1];
    private ChatFrameLaw.MsgType? _chatColorPickerType;
    private Vector3 _chatColorPickerValue;

    private bool ChatTypeVisible(ChatFrameLaw.MsgType type, int tab) =>
        _chatVisibilityOverrides.TryGetValue(tab, out var set)
            ? set.Contains(type)
            : ChatFrameLaw.VisibleInTab(type, tab);

    /// <summary>Whether any tab shows this type; a line no tab shows need not be composed.</summary>
    private bool ChatTypeShown(ChatFrameLaw.MsgType type)
    {
        foreach (ChatWindow window in _chatWindows.Open)
            if (ChatTypeVisible(type, window.Slot)) return true;
        return false;
    }

    private uint ChatTypeColor(ChatFrameLaw.MsgType type) =>
        _chatColorOverrides.TryGetValue(type, out uint c) ? c : ChatFrameLaw.Color(type);

    /// <summary>Copies today's hardcoded defaults into an explicit per-tab set, the first
    /// time that tab's visibility is ever touched from the menu, so toggling one type
    /// doesn't silently reset every other type's visibility to "hidden".</summary>
    private HashSet<ChatFrameLaw.MsgType> EnsureVisibilitySeeded(int tab)
    {
        if (_chatVisibilityOverrides.TryGetValue(tab, out var set)) return set;
        set = [];
        foreach (ChatFrameLaw.MsgType type in Enum.GetValues<ChatFrameLaw.MsgType>())
            if (ChatFrameLaw.VisibleInTab(type, tab)) set.Add(type);
        _chatVisibilityOverrides[tab] = set;
        return set;
    }

    private void ToggleChatTypeVisible(ChatFrameLaw.MsgType type, int tab)
    {
        if (type == ChatFrameLaw.MsgType.Channel) { ToggleAllChatChannels(tab); return; }
        var set = EnsureVisibilitySeeded(tab);
        if (!set.Remove(type)) set.Add(type);
        SaveChatLook();
    }

    private void AddChatMessage(string text) => AddChatMessage(text, ChatFrameLaw.MsgType.System);

    /// <param name="channel">The channel the line belongs to; a window can leave it out.</param>
    private void AddChatMessage(string text, ChatFrameLaw.MsgType type, string channel = "")
    {
        // A multi-line MOTD (or any server string carrying a raw \r/\n) must not
        // survive into the stored line: the markup-aware wrapper owns pixel width,
        // so an embedded newline reaches the renderer unaccounted-for and its
        // second physical text row spills into the pitch slot reserved for the
        // chat entry above it - the exact overlap this was added to chase down.
        string cleaned = string.Join(' ', text.Replace('\r', ' ')
            .Replace('\n', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim();
        if (cleaned.Length == 0) return;
        StoreChatLine(cleaned, type, channel);
    }

    /// <summary>One clean single-row text into the tabs that show its type, and the log file.</summary>
    private void StoreChatLine(string text, ChatFrameLaw.MsgType type, string channel = "")
    {
        EnsureChatLook();
        _chat.Add(text, type, (kind, slot) => _chatWindows.Get(slot) is { } window &&
            ChatTypeVisible(kind, slot) && window.ShowsChannel(channel));
        WriteChatLog(text, type);
    }

    private void ApplyPlayTimeWarning(byte[] body)
    {
        string? text = PlayTimeWarningUiLaw.Text(PlayTimeWarningPackets.Parse(body), InventoryGlobalString);
        if (text is null) return;
        AddChatMessage(text, ChatFrameLaw.MsgType.System);
        ShowUiError(text);
    }

    private void ApplyExplorationExperience(byte[] body)
    {
        ExplorationExperiencePacket packet = ExplorationPackets.Parse(body);

        // The jingle is independent of whether AreaTable can name the id and plays
        // even for a zero-XP discovery (max level / an unleveled area).
        if (World.Sound.AudioFeaturePolicy.ExpandedWorldAudioEnabled && _mpq is not null)
            _explorationSounds ??= ExplorationSoundCatalog.Load(_mpq);
        if (World.Sound.AudioFeaturePolicy.ExpandedWorldAudioEnabled &&
            _entities.TryGet(ControlledGuid, out WorldEntity player) &&
            _explorationSounds?.Kit(player.Fields.Bytes0.Race) is uint kit)
        {
            PlaySpellSound(ControlledGuid, kit, trackHold: false);
        }

        EnsureAreaTableForMinimap();
        string area = _areas?.AreaName(packet.AreaId) ?? "";
        if (area.Length == 0) return;
        ShowUiInfo(ChatFrameLaw.FormatExplorationToast(area));
        if (packet.Experience > 0)
            AddChatMessage(SessionPrefix() + ChatFrameLaw.FormatExplorationLine(area, packet.Experience),
                ChatFrameLaw.MsgType.System);
    }

    // ── stage 2: live incoming (SMSG_MESSAGECHAT / SMSG_NOTIFICATION) ──────────

    /// <summary>
    /// Parse a 1.12 SMSG_MESSAGECHAT body and post it typed+coloured. Wire body:
    /// u8 type, u32 language, then a per-type sender block (MONSTER_* carry the
    /// name inline; CHANNEL carries the channel name then the sender GUID; all
    /// others just the sender GUID), then u32 msgLen, the message cstring, u8 tag.
    /// The dispatcher wraps this in try/catch, so a malformed body logs, not crashes.
    /// </summary>
    private void HandleMessageChat(byte[] body)
    {
        ChatMessagePacket packet = ChatPackets.ParseMessage(body);
        ChatFrameLaw.IgnoredSenderAction ignored = ChatFrameLaw.IgnoredSender(
            _ignored.Contains(packet.SenderGuid), (ChatFrameLaw.MsgType)packet.Type,
            packet.Language, packet.ChatTag);
        if (ignored == ChatFrameLaw.IgnoredSenderAction.DropAndNotify)
            _net?.ChatIgnored(packet.SenderGuid);
        if (ignored != ChatFrameLaw.IgnoredSenderAction.Continue) return;
        _pendingChat.PostOrHold(force => TryPostWireChat(packet, force), NowSeconds());
    }

    /// <summary>Compose one decoded line. False means a name in it is still in flight; the line is
    /// held and tried again when a name or creature query answers. With <paramref name="force"/>
    /// the wait is over and it is written with what is known.</summary>
    private bool TryPostWireChat(ChatMessagePacket packet, bool force)
    {
        var type = (ChatFrameLaw.MsgType)packet.Type;
        string message = packet.Text;
        string sender = packet.SenderName;
        if (sender.Length == 0 && !ChatFrameLaw.IsVerbatim(type) &&
            !TryNamePlayer(packet.SenderGuid, force, out sender)) return false;
        if (ChatFrameLaw.MacroExpanded(type))
        {
            ulong subjectGuid = packet.TargetGuid != 0 ? packet.TargetGuid : packet.SenderGuid;
            if (!TryResolveChatMacroSubject(subjectGuid, out QuestTextMacroLaw.Subject? subject))
            {
                if (!force) return false;
                string unknown = InventoryGlobalString("UNKNOWN", "Unknown");
                subject = new QuestTextMacroLaw.Subject(unknown, unknown, unknown, 0);
            }
            QuestTextMacroLaw.Expansion expansion =
                QuestTextMacroLaw.ExpandChecked(message, subject, _questWorldStates);
            if (!expansion.Clean) return true; // the reference drops a known-unexpandable line
            message = expansion.Text;
        }

        message = ApplyChatLanguage(type, packet.Language, message,
            out uint effectiveLanguage, out uint defaultLanguage);
        if (FilterIncomingChat(type, packet.SenderGuid, message) is not { } filtered) return true;
        message = filtered;

        if (type == ChatFrameLaw.MsgType.Whisper && sender.Length > 0)
            _chatLastTellTarget = sender;
        if (type == ChatFrameLaw.MsgType.Whisper)
        {
            double now = NowSeconds();
            if (ChatFeedbackLaw.WhisperAlertDue(now, _chatWhisperQuietUntil))
                PlayUiSound("TellMessage", "ui.chat");
            _chatWhisperQuietUntil = now + ChatFeedbackLaw.WhisperQuietSeconds;
        }
        else if (type == ChatFrameLaw.MsgType.RaidWarning)
            PlayUiSound("RaidWarning", "ui.chat");
        if (type == ChatFrameLaw.MsgType.System) UpdateGmModeFrom(message);
        string channel = packet.Channel.Length == 0 ? "" :
            ChatChannelLaw.DisplayName(_chatChannels, packet.Channel);
        string line = ChatFrameLaw.FormatLine(type, sender, channel, message, packet.ChatTag,
            effectiveLanguage, defaultLanguage);
        AddChatMessage(line, type, packet.Channel);
        PushRaidNotice(type, message, line);
        TrySpawnChatBubble(packet.SenderGuid, type, message);
        return true;
    }

    private string ApplyChatLanguage(ChatFrameLaw.MsgType type, uint wireLanguage, string text,
        out uint effectiveLanguage, out uint defaultLanguage)
    {
        bool havePlayer = _entities.TryGet(LocalPlayerGuid, out WorldEntity self) && self.IsPlayer;
        uint flags = havePlayer ? self.Fields.PlayerFlags : 0;
        byte race = havePlayer ? self.Fields.Bytes0.Race : _net?.Player?.Race ?? 0;
        defaultLanguage = race == 0 ? 0 : ChatLanguageLaw.DefaultLanguage(race);
        effectiveLanguage = ChatLanguageLaw.EffectiveLanguage(
            type, wireLanguage, havePlayer, flags);
        if (effectiveLanguage == 0 || !havePlayer) return text;
        if (_mpq is null) return text;

        if (!_chatLanguageLoadAttempted)
        {
            _chatLanguageLoadAttempted = true;
            _chatLanguages = ChatLanguageCatalog.Load(_mpq);
        }
        _spellCatalog ??= SpellCatalog.Load(_mpq);
        _skillLines ??= SkillLineCatalog.Load(_mpq);
        if (_chatLanguages is null || _spellCatalog is null || _skillLines is null) return text;

        uint skill = 0;
        foreach (uint knownSpell in _actions.KnownSpells.OrderBy(id => id))
        {
            if (_spellCatalog.DeclaredLanguage(knownSpell) != effectiveLanguage) continue;
            uint skillLine = _skillLines.SpellLine(knownSpell);
            if (skillLine != 0) skill = self.Fields.PlayerLanguageSkillValue(skillLine);
        }
        return _chatLanguages.GarbleChat(effectiveLanguage, skill, text);
    }

    private bool TryResolveChatMacroSubject(ulong guid, out QuestTextMacroLaw.Subject? subject)
    {
        subject = null;
        if (guid == 0) return true;

        string? name = null;
        if (guid == LocalPlayerGuid && _net?.PlayerName is { Length: > 0 } own) name = own;
        else if (_playerNames.TryGetValue(guid, out string? known) && known.Length > 0) name = known;

        if (_entities.TryGet(guid, out WorldEntity unit))
        {
            if (unit.IsCreature)
            {
                if (!_creatureNames.TryGetValue(unit.Entry, out name) || name.Length == 0)
                {
                    if (_net is not null && TryBeginCreatureQuery(unit.Entry))
                        _net.CreatureQuery(unit.Entry, guid);
                    return false;
                }
                // The reference's non-player arm substitutes the unit name for race/class.
                subject = new QuestTextMacroLaw.Subject(name, name, name, unit.Fields.Bytes0.Gender);
                return true;
            }
            if (name is not null)
            {
                var bytes = unit.Fields.Bytes0;
                subject = new QuestTextMacroLaw.Subject(name, RaceName(bytes.Race),
                    ClassName(bytes.Class), bytes.Gender);
                return true;
            }
        }

        if (name is not null)
        {
            subject = _playerTraits.TryGetValue(guid, out PlayerTraits traits)
                ? new QuestTextMacroLaw.Subject(name, RaceName(traits.Race),
                    ClassName(traits.Class), traits.Gender)
                : new QuestTextMacroLaw.Subject(name, "", "", 0);
            return true;
        }
        if (_chatNameQueried.Add(guid)) _net?.NameQuery(guid);
        return false;
    }

    private void PostCombatXpGain(CombatXpGain xp)
    {
        // Non-kill awards use the unnamed global string. A named kill follows
        // Benilla's ask-and-defer route so the feed never invents a placeholder.
        if (!xp.Kill || xp.Victim == 0)
        {
            PostXpLine(null, xp);
            return;
        }
        CombatLog?.NoteAward(xp.Victim, NowSeconds());

        if (!TryResolveCombatXpVictim(xp.Victim, out string name))
        {
            _pendingChatXp.Add(xp);
            BeginCombatXpVictimQuery(xp.Victim);
            return;
        }

        PostXpLine(name, xp);
    }

    private void PostXpLine(string? victim, CombatXpGain xp) => AddChatMessage(
        SessionPrefix() + ChatFrameLaw.FormatXpGain(victim, xp.Total,
            victim is not null && xp.Total >= xp.Base ? xp.Total - xp.Base : 0,
            xp.Group, InventoryGlobalString),
        ChatFrameLaw.MsgType.CombatXpGain);

    private bool TryResolveCombatXpVictim(ulong guid, out string name)
    {
        if (_playerNames.TryGetValue(guid, out string? player) && player.Length > 0)
        {
            name = player;
            return true;
        }

        uint entry = GuidInfo.Entry(guid) ??
            (_entities.TryGet(guid, out WorldEntity entity) ? entity.Entry : 0);
        if (entry != 0 && _creatureNames.TryGetValue(entry, out string? creature) &&
            creature.Length > 0)
        {
            name = creature;
            return true;
        }

        // A completed negative query follows the reference's bounded fallback.
        if (entry != 0 && _creatureQueryRecords.ContainsKey(entry))
        {
            name = "Unknown";
            return true;
        }

        name = "";
        return false;
    }

    private void BeginCombatXpVictimQuery(ulong guid)
    {
        if (_net is null) return;
        uint entry = GuidInfo.Entry(guid) ??
            (_entities.TryGet(guid, out WorldEntity entity) ? entity.Entry : 0);
        if (entry != 0)
        {
            if (TryBeginCreatureQuery(entry)) _net.CreatureQuery(entry, guid);
        }
        else if (_chatNameQueried.Add(guid)) _net.NameQuery(guid);
    }

    private void FlushPendingChatXp(ulong guid = 0)
    {
        foreach (CombatXpGain xp in _pendingChatXp.ToArray())
        {
            if (guid != 0 && xp.Victim != guid) continue;
            if (!TryResolveCombatXpVictim(xp.Victim, out string name)) continue;
            PostXpLine(name, xp);
            _pendingChatXp.Remove(xp);
        }
    }

    private void HandleChannelNotice(byte[] body)
    {
        ChannelNoticePacket packet = ChannelPackets.ParseNotice(body);
        _pendingChat.PostOrHold(force => TryPostChannelNotice(packet, force), NowSeconds());
    }

    private bool TryPostChannelNotice(ChannelNoticePacket packet, bool force)
    {
        string first = packet.Name;
        if (packet.FirstGuid != 0 && !TryNamePlayer(packet.FirstGuid, force, out first)) return false;
        if (!TryNamePlayer(packet.SecondGuid, force, out string second)) return false;

        // ChannelSlotBook owns the numbers: a join of ours takes one before its line is composed,
        // a leave gives it back after, and a border keeps it.
        bool renamed = false;
        if (packet.Notice == ChannelNotice.YouJoined)
        {
            renamed = _channelSlots.Confirm(packet.Channel);
            if (_channelSlots.RowOf(packet.Channel) == 0) SaveCustomChannel(packet.Channel, joined: true);
        }
        string display = ChatChannelLaw.DisplayName(_chatChannels, packet.Channel);
        if (packet.Notice == ChannelNotice.YouLeft)
        {
            SaveCustomChannel(packet.Channel, joined: false);
            if (_channelSlots.Leave(packet.Channel) is not { } left) return true;
            display = left;
        }
        else if (packet.Notice == ChannelNotice.NotMember &&
            _channelSlots.WalkLeaveRefused(packet.Channel)) return true;
        if (renamed)
        {
            AddChatMessage(ChatNoticeLaw.Printf(InventoryGlobalString("CHAT_YOU_CHANGED_NOTICE",
                "Channel is now: [%s]"), display), ChatFrameLaw.MsgType.ChannelNotice, packet.Channel);
            return true;
        }
        if (packet.Notice == ChannelNotice.ModeChange)
        {
            foreach ((string key, string fallback) in
                     ChatChannelLaw.ModeChangeLines(packet.OldFlags, packet.NewFlags))
                AddChatMessage(ChatNoticeLaw.Printf(InventoryGlobalString(key, fallback), display, first),
                    ChatFrameLaw.MsgType.ChannelNotice, packet.Channel);
            return true;
        }

        if (packet.Notice is ChannelNotice.Joined or ChannelNotice.Left)
        {
            AddChatMessage(ChatChannelLaw.FormatMember(display, first,
                    packet.Notice == ChannelNotice.Joined),
                packet.Notice == ChannelNotice.Joined
                    ? ChatFrameLaw.MsgType.ChannelJoin : ChatFrameLaw.MsgType.ChannelLeave, packet.Channel);
        }
        else if (ChatChannelLaw.FormatNotice(packet.Notice, display, first, second) is { } line)
        {
            AddChatMessage(line, packet.Notice == ChannelNotice.Invite
                ? ChatFrameLaw.MsgType.ChannelNoticeUser : ChatFrameLaw.MsgType.ChannelNotice, packet.Channel);
        }
        return true;
    }

    private bool TryResolveChannelPlayer(ulong guid, out string name)
    {
        if (guid == LocalPlayerGuid && _net?.PlayerName is { Length: > 0 } own)
        {
            name = own;
            return true;
        }
        if (_playerNames.TryGetValue(guid, out string? known) && known.Length > 0)
        {
            name = known;
            return true;
        }
        if (_chatNameQueried.Add(guid)) _net?.NameQuery(guid);
        name = "";
        return false;
    }

    private void HandleChannelList(byte[] body)
    {
        ChannelListPacket packet = ChannelPackets.ParseList(body);
        string display = ChatChannelLaw.DisplayName(_chatChannels, packet.Channel);
        _pendingChat.PostOrHold(force => TryPostChannelList(packet, display, force), NowSeconds());
    }

    /// <summary>SMSG_NOTIFICATION is a lone cstring - post it as a system line.</summary>
    private void HandleNotification(byte[] body) =>
        AddChatMessage(new PacketReader(body).ReadCString(), ChatFrameLaw.MsgType.System);

    /// <summary>
    /// SMSG_TEXT_EMOTE (0x0105): u64 sourceGuid, u32 textEmote, u32 emoteNum
    /// (unused in 1.12 - EmotesTextLaw picks the sentence by viewer perspective
    /// and gender, not by this counter), u32 namlen, then the target's name
    /// cstring (namlen==1 is just the lone NUL byte for "no target" - ReadCString
    /// handles that correctly without needing the length itself).
    ///
    /// The server sends raw ids only; VMaNGOS never resolves EmotesText.dbc's
    /// text array server-side (confirmed against its own EmotesTextEntry struct,
    /// which only reads Id and the animation id), so building the sentence is
    /// entirely on us - see EmotesTextLaw's doc comment for the full derivation.
    /// </summary>
    private void HandleTextEmoteReceive(byte[] body)
    {
        var r = new PacketReader(body);
        ulong sourceGuid = r.ReadU64();
        uint textEmote = r.ReadU32();
        r.ReadU32();                                   // emoteNum - unused, see above
        r.ReadU32();                                   // namlen - ReadCString doesn't need it
        string targetName = r.ReadCString();
        if (_ignored.Contains(sourceGuid)) return;

        bool hasTarget = targetName.Length > 0;
        bool viewerIsEmoter = sourceGuid == LocalPlayerGuid;
        bool viewerIsTarget = hasTarget &&
            string.Equals(targetName, _net?.PlayerName, StringComparison.OrdinalIgnoreCase);
        bool emoterIsFemale = _entities.TryGet(sourceGuid, out WorldEntity emoter) &&
            emoter.Fields.Bytes0.Gender == 1;

        // SMSG_TEXT_EMOTE is also the receive-side voice trigger. Race/sex are
        // descriptor data, never inferred from the name or display; absent race
        // stays silent. The server echo routes our own emotes through this same path.
        if (World.Sound.AudioFeaturePolicy.ExpandedWorldAudioEnabled &&
            _soundscapePlaybackArmed && emoter is not null && _spellSounds is not null &&
            _controller is not null && EmoteVoiceAudible(sourceGuid))
        {
            var traits = emoter.Fields.Bytes0;
            if (traits.Race != 0 && _emoteTextSounds?.TryGet(
                    textEmote, traits.Race, traits.Gender, out uint voiceKit) == true)
            {
                Vector3 source = TryGetWorldBodyPose(sourceGuid, out WorldBodyPose bodyPose)
                    ? bodyPose.Position
                    : emoter.Position;
                KeepOneEmoteVoice(sourceGuid, _spellSounds.Play(voiceKit, sourceGuid, source,
                    _controller.Position, forceLoop: false, trackHold: false, category: "sfx"));
            }
        }

        _pendingChat.PostOrHold(force =>
        {
            if (!TryNamePlayer(sourceGuid, force, out string emoterName)) return false;
            string? line = EmotesTextLaw.Resolve((int)textEmote, hasTarget, viewerIsEmoter,
                viewerIsTarget, emoterIsFemale, emoterName, targetName);
            if (line is not null) AddChatMessage(line, ChatFrameLaw.MsgType.TextEmote);
            return true;
        }, NowSeconds());
    }

    // The GM-mode flag the combat dev-tools read used to be scraped from server
    // chat by the old crude decoder; keep that side effect on system lines.
    private void UpdateGmModeFrom(string text)
    {
        if (text.Contains("GM mode is ON", StringComparison.OrdinalIgnoreCase)) _serverGmMode = true;
        else if (text.Contains("GM mode is OFF", StringComparison.OrdinalIgnoreCase)) _serverGmMode = false;
    }

    private void DrawChatFrame()
    {
        if (_gameplayArt is null) return;
        EnsureChatLook();
        float s = GameplayUiScale();
        Vector2 logicalDisplay = ImGui.GetIO().DisplaySize / s;
        // Authored BOTTOMLEFT (32, 85) - what ChatFrameLaw.FrameOrigin(logicalDisplay) says - and
        // in the free view 124 higher, clearing the SQUARE minimap that docks in that corner.
        // Those are the frame's two authored placements in the HUD layout registry (PLAN_21);
        // the player's own position, if any, comes back through the same call. The chat's own
        // clamp still runs after it: it knows about the tabs above and the edit box below.
        HudFrameResult chatFrame = HudFrame(HudLayoutLaw.ChatFrameId, "Chat",
            HudPlacement.At(HudAnchor.BottomLeft, ChatFrameLaw.AnchorX, -ChatFrameLaw.AnchorBottomY),
            ChatFrameLaw.FrameRect.Size,
            authoredCommand: HudPlacement.At(HudAnchor.BottomLeft, ChatFrameLaw.AnchorX,
                -ChatFrameLaw.AnchorBottomY - HudLayoutLaw.ChatCommandLift));
        Vector2 root = ChatFrameLaw.ClampFrameOrigin(chatFrame.LogicalOrigin, logicalDisplay);
        if (StorybookHud && !_freeView)
        {
            float edit = _chatEditOpen ? ChatFrameLaw.EditHeight + ChatFrameLaw.EditDrop : 0f;
            // The scroll column moves inside the panel, so its old margin goes.
            if (root.X == ChatFrameLaw.AnchorX) root.X -= 18;
            root.Y = MathF.Min(root.Y, logicalDisplay.Y - ChatFrameLaw.FrameHeight -
                StorybookBarClearance(left: true) - edit);
            root.Y = MathF.Max(root.Y, ChatFrameLaw.ClampFrameOrigin(root, logicalDisplay).Y);
        }
        Vector2 rootPx = root * s;
        ImDrawListPtr dl = ImGui.GetBackgroundDrawList();
        if (chatFrame.Hidden)
        {
            // Hidden in the active HUD layout. Chat still takes input: Enter opens the edit box
            // in its usual seat, so a line can be typed and sent without the log coming back.
            if (_chatEditOpen) DrawChatEditBox(dl, root, s);
            return;
        }

        UpdateChatTabDrag(root, logicalDisplay, s);
        // Typing and a tab on its way to the dock keep it revealed.
        StepChatReveal(ref _chatReveals[0], root, s, hold: _chatEditOpen || _chatDragging);

        if (_uiParityArmed && _uiParityPanel == "chat-frame")
        {
            BeginUiParityFrame(rootPx, s);
            CollectUiParity("ChatFrame1", "ScrollingMessageFrame", rootPx,
                ChatFrameLaw.FrameScaledSize(s),
                parent: "", point: "BOTTOMLEFT", offsetX: "32", offsetY: "85", strata: "BACKGROUND");
            CollectUiParity("ChatFrame1/FontString", "FontString", rootPx,
                ChatFrameLaw.FrameScaledSize(s),
                parent: "ChatFrame1", font: "ChatFontNormal", fontPath: @"Fonts\ARIALN.TTF",
                fontSize: "14", color: "#FFFFFFFF", strata: "BACKGROUND");
            CollectUiParity("ChatFrame1Background", "Texture",
                (root + ChatFrameLaw.BackgroundRect.Min) * s,
                ChatFrameLaw.BackgroundRect.Size * s,
                parent: "ChatFrame1", point: "TOPLEFT", offsetX: "-2", offsetY: "3",
                texture: ChatFrameLaw.Background, layer: "BACKGROUND", strata: "BACKGROUND");
        }

        if (StorybookHud) DrawStorybookChatPanel(dl, rootPx, s);
        else DrawChatChrome(dl, root, s, _chatReveals[0].Value);
        DrawChatMessages(dl, root, s, _chatSelectedTab);
        // The left button column is always visible; all four seats come from the FrameXML anchor
        // chain frozen in ChatFrameLaw rather than an ImGui-derived ladder.
        // Storybook stands the same column on the panel's right edge.
        Vector2 column = StorybookHud ? new Vector2(ChatFrameLaw.FrameWidth + ChatFrameLaw.ControlButtonSize, 0) : default;
        DrawChatMenuButton(dl, root + column + ChatFrameLaw.MenuButtonRect.Min);
        DrawChatScrollButton(dl, root + column + ChatFrameLaw.ScrollUpButtonRect.Min,
            "ScrollUp", () => _chatScroll++);
        DrawChatScrollButton(dl, root + column + ChatFrameLaw.ScrollDownButtonRect.Min, "ScrollDown",
            () => _chatScroll = Math.Max(0, _chatScroll - 1));
        DrawChatScrollButton(dl, root + column + ChatFrameLaw.ScrollEndButtonRect.Min,
            "ScrollEnd", () => _chatScroll = 0);
        DrawChatTabs(dl, root, s, _chatReveals[0].Value);
        DrawFloatingChatWindows(dl, logicalDisplay, s);
        DrawChatMenu(root + column + ChatFrameLaw.MenuButtonRect.Min);
        DrawChatTabMenu();

        if (_chatEditOpen) DrawChatEditBox(dl, root, s);

        if (_uiParityArmed && _uiParityPanel == "chat-frame") MarkUiParityFrameComplete();
    }

    /// <summary>
    /// FCF reveal: a cursor that rests STILL on the frame's hover rect (expanded
    /// 45 up into the tabs, 10 down, 5 sides) for RevealDelay arms the reveal;
    /// leaving disarms it. The reveal eases toward its target over FadeTime, and
    /// every chrome alpha is (its target × reveal).
    /// </summary>
    private static void StepChatReveal(ref ChatReveal reveal, Vector2 root, float s, bool hold)
    {
        float dt = ImGui.GetIO().DeltaTime;
        ChatFrameLaw.ScreenRect hover = ChatFrameLaw.HoverScreenRect(root, s);
        bool over = ImGui.IsMouseHoveringRect(hover.Min, hover.Max, false);
        bool moved = ImGui.GetIO().MouseDelta.LengthSquared() > 0.01f;

        if (over)
        {
            reveal.Hover = moved ? 0f : reveal.Hover + dt;
            if (reveal.Hover > ChatFrameLaw.RevealDelay) reveal.Target = 1f;
        }
        else
        {
            reveal.Target = 0f;
            reveal.Hover = 0f;
        }
        if (hold) reveal.Target = 1f;

        float span = dt / ChatFrameLaw.FadeTime;
        if (reveal.Value < reveal.Target) reveal.Value = MathF.Min(reveal.Target, reveal.Value + span);
        else if (reveal.Value > reveal.Target) reveal.Value = MathF.Max(reveal.Target, reveal.Value - span);
    }

    /// <summary>Background + 8-slice border, both white art vertex-tinted BLACK
    /// (FCF_SetWindowColor ships 0,0,0), at ChromeAlpha × reveal.</summary>
    private void DrawChatChrome(ImDrawListPtr dl, Vector2 root, float s, float reveal)
    {
        if (reveal <= 0.001f) return;
        uint tint = BlackAlpha(ChatFrameLaw.ChromeAlpha * reveal);

        // Background stretches -2/+2 in x, +3/-6 in y past the frame rect.
        DrawChatTexture(dl, root + ChatFrameLaw.BackgroundRect.Min,
            ChatFrameLaw.BackgroundRect.Size, ChatFrameLaw.Background,
            Vector2.Zero, Vector2.One, tint);

        for (int slice = 0; slice < 8; slice++)
        {
            ChatFrameLaw.LogicalRect rect = ChatFrameLaw.BorderRect(slice);
            DrawBorderSlice(dl, root + rect.Min, rect.Size, slice, tint);
        }
    }

    private void DrawBorderSlice(ImDrawListPtr dl, Vector2 min, Vector2 size, int slice, uint tint)
    {
        DrawChatTexture(dl, min, size, ChatFrameLaw.Border,
            ChatFrameLaw.BorderUvMin(slice), ChatFrameLaw.BorderUvMax(slice), tint);
    }

    private void DrawChatMessages(ImDrawListPtr dl, Vector2 root, float s, int tab)
    {
        // Font size (menu-configurable, default 14pt matching ChatFontNormal) scales
        // glyph rendering/measurement/pitch independently of the frame's own size —
        // the frame stays anchored at `s`, only the text within it grows or shrinks.
        float sChat = s * (_chatFontSizePt / 14f);
        float wrapPx = (ChatFrameLaw.FrameWidth - 8f) * s;
        float pitch = GameText.LinePitch(ChatFrameLaw.ChatFont, sChat);
        if (pitch <= 0f) return;

        List<UiTextMarkupLine> lines = _chatRows;
        int newRows = _chat.Rows(tab, sChat, wrapPx,
            type => ChatTypeVisible(type, tab), ChatTypeColor,
            glyph => GameText.MeasureWidth(ChatFrameLaw.ChatFont, glyph, sChat), lines);
        ref int scroll = ref _chatScrolls[tab];
        if (newRows > 0) scroll = ChatFrameLaw.HoldScroll(scroll, newRows);
        int maxVisible = Math.Max(1, (int)(ChatFrameLaw.FrameHeight * s / pitch));
        scroll = Math.Clamp(scroll, 0, Math.Max(0, lines.Count - maxVisible));
        int bottom = lines.Count - scroll;
        int top = Math.Max(0, bottom - maxVisible);

        for (int i = bottom - 1, row = 0; i >= top; i--, row++)
        {
            Vector2 at = ChatFrameLaw.MessagePosition(root, row, pitch, s);
            foreach (UiTextColorRun run in lines[i].Runs)
            {
                uint runColor = ImGui.ColorConvertFloat4ToU32(run.Color);
                GameText.Draw(dl, ChatFrameLaw.ChatFont, run.Text, at, sChat, runColor);
                float width = GameText.MeasureWidth(ChatFrameLaw.ChatFont, run.Text, sChat);
                if (run.Link is { Markup.Length: > 0 } link && width > 0)
                {
                    // Chat is painted on the background draw list and has no
                    // ImGui window. A window-bound InvisibleButton here activates
                    // ImGui's otherwise-hidden Debug##Default fallback. Link
                    // interaction is purely rectangular, like the chat controls.
                    Vector2 linkSize = ChatFrameLaw.LinkHitSize(width, pitch);
                    if (ImGui.IsMouseHoveringRect(at, at + linkSize, false))
                    {
                        ChatFrameLaw.ScreenLine underline =
                            ChatFrameLaw.LinkUnderline(at, width, pitch);
                        dl.AddLine(underline.Start, underline.End, runColor, MathF.Max(1, s));
                        if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                            ActivateChatLink(link, ImGuiMouseButton.Left);
                        else if (ImGui.IsMouseClicked(ImGuiMouseButton.Right))
                            ActivateChatLink(link, ImGuiMouseButton.Right);
                    }
                }
                at.X += width;
            }
        }
    }

    private void DrawChatScrollButton(ImDrawListPtr dl, Vector2 logicalMin, string direction, Action click)
    {
        float s = GameplayUiScale();
        Vector2 min = logicalMin * s,
            size = ChatFrameLaw.ControlButtonScaledSize(s);
        bool hovered = ImGui.IsMouseHoveringRect(min, min + size, false);
        bool pressed = hovered && ImGui.IsMouseDown(ImGuiMouseButton.Left);
        string texture = $@"Interface\ChatFrame\UI-ChatIcon-{direction}-{(pressed ? "Down" : "Up")}";
        uint handle = _gameplayArt?.Handle(texture) ?? 0;
        // Always visible (the reference keeps the scroll column up regardless of hover).
        if (handle != 0) dl.AddImage((nint)handle, min, min + size);
        // UI-Common-MouseHilight, ADD-blended - same hover overlay every other icon
        // button in this codebase uses (DrawChatTabs above, Mail's page buttons, …).
        if (hovered)
        {
            uint hi = _gameplayArt?.AdditiveHandle(@"Interface\Buttons\UI-Common-MouseHilight") ?? 0;
            if (hi != 0) dl.AddImage((nint)hi, min, min + size);
        }
        if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            click();
            PlayUiSound(ChatFeedbackLaw.ScrollCue(direction), "ui.chat-scroll");
        }

        if (!_uiParityArmed || _uiParityPanel != "chat-frame") return;
        string name = direction switch { "ScrollUp" => "ChatFrame1UpButton",
            "ScrollDown" => "ChatFrame1DownButton", _ => "ChatFrame1BottomButton" };
        string point = direction == "ScrollUp" ? "BOTTOM" : direction == "ScrollDown" ? "BOTTOM" : "BOTTOMLEFT";
        string relative = direction == "ScrollUp" ? "ChatFrame1DownButton"
            : direction == "ScrollDown" ? "ChatFrame1BottomButton" : "";
        string relativePoint = direction is "ScrollUp" or "ScrollDown" ? "TOP" : "";
        string ox = direction == "ScrollEnd" ? "-32" : direction == "ScrollDown" ? "0" : "";
        string oy = direction == "ScrollEnd" ? "-4" : direction == "ScrollDown" ? "-2" : "";
        CollectUiParity(name, "Button", min, size, parent: "ChatFrame1", point: point,
            relativeTo: relative, relativePoint: relativePoint, offsetX: ox, offsetY: oy,
            texture: texture, strata: "BACKGROUND");
        CollectUiParity(name + "/NormalTexture", "NormalTexture", min, size, parent: name,
            texture: texture, strata: "BACKGROUND");
    }

    /// <summary>
    /// The docked tab row (General, Combat Log, …): each a 3-slice ChatFrameTab
    /// auto-sized to label+37, label in GameFontNormalSmall (FRIZQT 10 gold),
    /// UI-Character-Tab-Highlight (ADD) on mouseover. The tabs fade with the frame
    /// - selected at 1.0 × reveal, unselected at 0.5 × reveal. Label and highlight
    /// both sit below the tab centre (FrameXML y=-5 / -7, screen-down).
    /// </summary>
    private void DrawChatTabs(ImDrawListPtr dl, Vector2 root, float s, float reveal)
    {
        if (reveal <= 0.001f) return;
        float Natural(ChatWindow window) =>
            GameText.MeasureWidth(ChatFrameLaw.TabFont, ChatWindowName(window), s) / s + 5f;
        float total = 0;
        int docked = 0;
        foreach (ChatWindow window in _chatWindows.Open)
        {
            if (!window.Docked) continue;
            total += Natural(window) + ChatFrameLaw.TabCap * 2;
            docked++;
        }
        _chatDockTabs.Clear();
        float x = 0f;   // logical x from root
        foreach (ChatWindow window in _chatWindows.Open)
        {
            if (!window.Docked) continue;
            int slot = window.Slot;
            _chatDockTabs.Add((slot, x));
            float middle = ChatWindowBook.TabMiddle(Natural(window), total, docked);
            x += DrawChatTab(dl, root, x, middle, ChatWindowName(window), slot,
                slot == _chatSelectedTab ? ChatFrameLaw.TabSelectedAlpha : ChatFrameLaw.TabUnselectedAlpha,
                reveal, s);
        }
    }

    private float DrawChatTab(ImDrawListPtr dl, Vector2 root, float x, float midW, string label, int slot,
        float strength, float reveal, float s)
    {
        ChatFrameLaw.TabLayout tab = ChatFrameLaw.TabGeometry(root, x, midW, s,
            GameText.EmPixels(ChatFrameLaw.TabFont, s));
        float alpha = strength * reveal;
        uint tint = WhiteAlpha(alpha);

        DrawChatTexture(dl, tab.Left.Min, tab.Left.Size, ChatFrameLaw.Tab,
            ChatFrameLaw.TabLeftUvMin, ChatFrameLaw.TabLeftUvMax, tint);
        DrawChatTexture(dl, tab.Middle.Min, tab.Middle.Size, ChatFrameLaw.Tab,
            ChatFrameLaw.TabMiddleUvMin, ChatFrameLaw.TabMiddleUvMax, tint);
        DrawChatTexture(dl, tab.Right.Min, tab.Right.Size, ChatFrameLaw.Tab,
            ChatFrameLaw.TabRightUvMin, Vector2.One, tint);

        if (ImGui.IsMouseHoveringRect(tab.Hit.Min * s,
                (tab.Hit.Min + tab.Hit.Size) * s, false))
        {
            uint hl = _gameplayArt?.AdditiveHandle(ChatFrameLaw.TabHighlight) ?? 0;
            if (hl != 0)
                dl.AddImage((nint)hl,
                    tab.Highlight.Min * s,
                    (tab.Highlight.Min + tab.Highlight.Size) * s,
                    Vector2.Zero, Vector2.One, WhiteAlpha(reveal));
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                if (_chatWindows.Get(slot) is { Docked: true }) SelectChatTab(slot);
            }
            else if (ImGui.IsMouseClicked(ImGuiMouseButton.Right))
                OpenChatTabMenu(slot, tab.Hit.Min * s);
        }

        uint labelColor = WithAlpha(FontObjectLaw.Get(ChatFrameLaw.TabFont).Color, alpha);
        GameText.Draw(dl, ChatFrameLaw.TabFont, ChatWindowBook.FitLabel(label, midW * s,
            text => GameText.MeasureWidth(ChatFrameLaw.TabFont, text, s)), tab.LabelPosition, s, labelColor);
        CatchChatTab(slot, tab.Hit, s);
        return tab.Width;
    }

    /// <summary>The speech-bubble ChatFrameMenuButton, always visible.</summary>
    private void DrawChatMenuButton(ImDrawListPtr dl, Vector2 logicalMin)
    {
        float s = GameplayUiScale();
        Vector2 min = logicalMin * s,
            size = ChatFrameLaw.ControlButtonScaledSize(s);
        bool hovered = ImGui.IsMouseHoveringRect(min, min + size, false);
        bool pressed = hovered && ImGui.IsMouseDown(ImGuiMouseButton.Left);
        string texture = pressed
            ? @"Interface\ChatFrame\UI-ChatIcon-Chat-Down" : ChatFrameLaw.MenuButton;
        uint handle = _gameplayArt?.Handle(texture) ?? 0;
        if (handle != 0) dl.AddImage((nint)handle, min, min + size);
        if (hovered)
        {
            uint hi = _gameplayArt?.AdditiveHandle(@"Interface\Buttons\UI-Common-MouseHilight") ?? 0;
            if (hi != 0) dl.AddImage((nint)hi, min, min + size);
        }
        if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            _chatMenuOpen = true;
            _chatMenuOpenedThisFrame = true;
            _chatMenuSubmenu = ChatMenuLevel.None;
            _chatMenuCloseAt = NowSeconds() + ChatMenuUiLaw.TimeoutSeconds;
            PlayUiSound(ChatMenuUiLaw.OpenSound, ChatMenuUiLaw.SoundCategory);
        }
    }

    private void OpenChatTabMenu(int tab, Vector2 screenAnchor)
    {
        _chatTabMenuOpen = true;
        _chatTabMenuTab = tab;
        _chatTabMenuAnchor = screenAnchor;
        _chatTabMenuStack[0] = ChatTabMenuLevel.Root;
        _chatTabMenuStack[1] = ChatTabMenuLevel.None;
        _chatTabMenuStack[2] = ChatTabMenuLevel.None;
        _chatTabMenuHover[0] = _chatTabMenuHover[1] = _chatTabMenuHover[2] = -1;
        _chatTabMenuParentRow[0] = _chatTabMenuParentRow[1] = _chatTabMenuParentRow[2] = -1;
        _chatTabMenuCloseAt = NowSeconds() + ChatTabMenuUiLaw.TimeoutSeconds;
        _chatColorPickerType = null;
        PlayUiSound("igMainMenuOpen"); // same open cue as OpenUnitPopup's right-click menu
    }

    private void CloseChatTabMenu()
    {
        _chatTabMenuOpen = false;
        _chatColorPickerType = null;
    }

    /// <summary>A row's own word, or 1.12's name for it from the player's archives.</summary>
    private string ChatTabMenuLabel(ChatTabMenuRow row) => row.LabelKey is { } key
        ? InventoryGlobalString(key, row.Label) : row.Label;

    private static float MeasureMenuLabel(string label, float s) =>
        GameText.MeasureWidth("GameFontNormal", label, s) / s;

    /// <summary>
    /// The chat tab right-click settings menu: up to 3 flyout levels (e.g. Root ->
    /// Channels -> Party), each row a Header (label only), Submenu (opens the next
    /// level on hover), FontSize (radio-style point size), or MsgType (checkbox for
    /// per-tab visibility + a color swatch opening an inline ColorEdit3 popup).
    /// Modeled on DrawChatMenu/DrawChatMenuLevel's hover-and-timeout pattern, extended
    /// one level deeper and with row kinds beyond plain labeled actions.
    /// </summary>
    private void DrawChatTabMenu()
    {
        if (!_chatTabMenuOpen) return;
        if (_chatWindows.Get(_chatTabMenuTab) is null) { CloseChatTabMenu(); return; }
        float s = GameplayUiScale();
        Vector2 display = ImGui.GetIO().DisplaySize / s;
        Vector2 mouse = ImGui.GetIO().MousePos / s;

        Span<Vector2> origins = stackalloc Vector2[3];
        Span<float> widths = stackalloc float[3];
        var rowSets = new IReadOnlyList<ChatTabMenuRow>[3];
        bool overAny = false;
        int depths = 0;

        for (int depth = 0; depth < 3; depth++)
        {
            if (_chatTabMenuStack[depth] == ChatTabMenuLevel.None) break;
            depths = depth + 1;
            IReadOnlyList<ChatTabMenuRow> rows = ChatTabMenuRows(_chatTabMenuStack[depth]);
            rowSets[depth] = rows;
            float width = ChatTabMenuUiLaw.ContentWidth(rows,
                row => MeasureMenuLabel(ChatTabMenuLabel(row), s));
            widths[depth] = width;
            origins[depth] = depth == 0
                ? ChatTabMenuUiLaw.RootOrigin(_chatTabMenuAnchor / s, rows.Count, width, display)
                : ChatTabMenuUiLaw.SubmenuOrigin(origins[depth - 1], _chatTabMenuParentRow[depth],
                    widths[depth - 1], rows.Count, width, display);

            int hover = ChatTabMenuUiLaw.HitRow(mouse, origins[depth], rows.Count, width);
            _chatTabMenuHover[depth] = hover;
            if (ChatTabMenuUiLaw.Contains(mouse, origins[depth], rows.Count, width)) overAny = true;

            if (hover < 0 || rows[hover].Kind == ChatTabMenuRowKind.Header) continue;
            ChatTabMenuLevel nested = rows[hover].Nested;
            if (nested != ChatTabMenuLevel.None)
            {
                if (depth + 1 < 3 && _chatTabMenuStack[depth + 1] != nested)
                {
                    _chatTabMenuStack[depth + 1] = nested;
                    _chatTabMenuParentRow[depth + 1] = hover;
                    if (depth + 2 < 3) _chatTabMenuStack[depth + 2] = ChatTabMenuLevel.None;
                }
            }
            else
            {
                // A leaf row is hovered — anything deeper than this depth is stale.
                if (depth + 1 < 3) _chatTabMenuStack[depth + 1] = ChatTabMenuLevel.None;
                if (depth + 2 < 3) _chatTabMenuStack[depth + 2] = ChatTabMenuLevel.None;
            }
        }

        bool colorPickerOpen = _chatColorPickerType is not null && ImGui.IsPopupOpen("##chat-color-picker");
        if (overAny || colorPickerOpen)
            _chatTabMenuCloseAt = NowSeconds() + ChatTabMenuUiLaw.TimeoutSeconds;
        else if (NowSeconds() >= _chatTabMenuCloseAt)
        {
            CloseChatTabMenu();
            return;
        }

        ImDrawListPtr dl = ImGui.GetForegroundDrawList();
        for (int depth = 0; depth < depths; depth++)
            DrawChatTabMenuLevel(dl, origins[depth], rowSets[depth], _chatTabMenuHover[depth], widths[depth], s);

        DrawChatColorPickerPopup(s);

        if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) && !colorPickerOpen)
        {
            for (int depth = depths - 1; depth >= 0; depth--)
            {
                int hover = _chatTabMenuHover[depth];
                if (hover < 0) continue;
                ChatTabMenuRow row = rowSets[depth][hover];
                switch (row.Kind)
                {
                    case ChatTabMenuRowKind.FontSize:
                        _chatFontSizePt = row.FontPt;
                        SaveChatLook();
                        CloseChatTabMenu();
                        break;
                    case ChatTabMenuRowKind.LockWindow:
                        // "Unlock" opens the HUD layout editor with chat selected; "Lock" is
                        // Save & Exit. One mover for every frame, not a chat-only handle.
                        if (_hudEditMode) ExitHudEditMode(save: true);
                        else EnterHudEditMode(HudLayoutLaw.ChatFrameId);
                        CloseChatTabMenu();
                        break;
                    case ChatTabMenuRowKind.Channel when row.Channel is { } channel:
                        ToggleChatChannel(channel, _chatTabMenuTab);
                        break;
                    case ChatTabMenuRowKind.RenameWindow or ChatTabMenuRowKind.NewWindow or
                        ChatTabMenuRowKind.CloseWindow or ChatTabMenuRowKind.UndockWindow or
                        ChatTabMenuRowKind.DockWindow:
                        RunChatWindowRow(row.Kind, _chatTabMenuTab);
                        CloseChatTabMenu();
                        break;
                    case ChatTabMenuRowKind.MsgType when row.Type is { } type:
                        Vector2 swatchOrigin = origins[depth] + ChatTabMenuUiLaw.SwatchOrigin(hover, widths[depth]);
                        bool onSwatch = mouse.X >= swatchOrigin.X &&
                            mouse.X < swatchOrigin.X + ChatTabMenuUiLaw.SwatchSize &&
                            mouse.Y >= swatchOrigin.Y && mouse.Y < swatchOrigin.Y + ChatTabMenuUiLaw.SwatchSize;
                        if (onSwatch)
                        {
                            _chatColorPickerType = type;
                            Vector4 current = ImGui.ColorConvertU32ToFloat4(ChatTypeColor(type));
                            _chatColorPickerValue = new Vector3(current.X, current.Y, current.Z);
                            ImGui.SetNextWindowPos((swatchOrigin + new Vector2(ChatTabMenuUiLaw.SwatchSize, 0f)) * s);
                            ImGui.OpenPopup("##chat-color-picker");
                        }
                        else
                        {
                            ToggleChatTypeVisible(type, _chatTabMenuTab);
                        }
                        break;
                }
                break;
            }
            if (!overAny && !colorPickerOpen) CloseChatTabMenu();
        }
    }

    private void DrawChatTabMenuLevel(ImDrawListPtr dl, Vector2 logicalOrigin,
        IReadOnlyList<ChatTabMenuRow> rows, int hoveredRow, float contentWidth, float s)
    {
        Vector2 origin = logicalOrigin * s;
        Vector2 size = ChatTabMenuUiLaw.CardSize(rows.Count, contentWidth) * s;
        _skin!.DrawBackdrop(dl, origin, origin + size, WowSkin.Tooltip);

        uint highlight = _gameplayArt?.AdditiveHandle(
            @"Interface\QuestFrame\UI-QuestTitleHighlight") ?? 0;

        for (int i = 0; i < rows.Count; i++)
        {
            ChatTabMenuRow row = rows[i];
            Vector2 rowMin = (logicalOrigin + ChatTabMenuUiLaw.RowOrigin(i, contentWidth)) * s;
            Vector2 rowSize = ChatTabMenuUiLaw.RowSize(contentWidth) * s;
            bool hovered = i == hoveredRow && row.Kind != ChatTabMenuRowKind.Header;
            if (hovered && highlight != 0)
                dl.AddImage((nint)highlight, rowMin, rowMin + rowSize);

            string font = row.Kind == ChatTabMenuRowKind.Header ? "GameFontNormal"
                : hovered ? "GameFontHighlight" : "GameFontNormal";
            Vector2 textPos = (logicalOrigin + ChatTabMenuUiLaw.TextOrigin(i, contentWidth)) * s;
            if (row.Kind == ChatTabMenuRowKind.Header)
                GameText.Draw(dl, font, ChatTabMenuLabel(row), textPos, s, ImGui.ColorConvertFloat4ToU32(WowSkin.Gold));
            else
                GameText.Draw(dl, font, ChatTabMenuLabel(row), textPos, s);

            if (row.Kind == ChatTabMenuRowKind.FontSize)
            {
                if (row.FontPt == _chatFontSizePt)
                    GameText.Draw(dl, font, "X",
                        (logicalOrigin + ChatTabMenuUiLaw.CheckOrigin(i, contentWidth)) * s, s);
            }
            else if (row.Kind == ChatTabMenuRowKind.LockWindow)
            {
                // Checked means locked: the frame moves only while the HUD layout editor is up.
                if (!_hudEditMode)
                    GameText.Draw(dl, font, "X",
                        (logicalOrigin + ChatTabMenuUiLaw.CheckOrigin(i, contentWidth)) * s, s);
            }
            else if (row.Channel is { } channel)
            {
                if (ChatChannelTicked(channel, _chatTabMenuTab))
                    GameText.Draw(dl, font, "X",
                        (logicalOrigin + ChatTabMenuUiLaw.CheckOrigin(i, contentWidth)) * s, s);
            }
            else if (row.Kind == ChatTabMenuRowKind.MsgType && row.Type is { } type)
            {
                if (ChatTypeTicked(type, _chatTabMenuTab))
                    GameText.Draw(dl, font, "X",
                        (logicalOrigin + ChatTabMenuUiLaw.CheckOrigin(i, contentWidth)) * s, s);

                Vector2 swatchMin = (logicalOrigin + ChatTabMenuUiLaw.SwatchOrigin(i, contentWidth)) * s;
                Vector2 swatchSize = new Vector2(ChatTabMenuUiLaw.SwatchSize, ChatTabMenuUiLaw.SwatchSize) * s;
                uint swatchColor = ChatTypeColor(type) | 0xFF000000u;
                dl.AddRectFilled(swatchMin, swatchMin + swatchSize, swatchColor);
                dl.AddRect(swatchMin, swatchMin + swatchSize, 0xFF000000u);
            }

            if (row.Nested != ChatTabMenuLevel.None)
            {
                Vector2 arrowPos = rowMin + new Vector2(rowSize.X - ChatTabMenuUiLaw.ArrowWidth * s, 2f * s);
                GameText.Draw(dl, font, ">", arrowPos, s);
            }
        }
    }

    /// <summary>ColorEdit3 popup for whichever MsgType's swatch was clicked. Writing the
    /// override happens live as the user drags, matching stock WoW's color picker feel.</summary>
    private void DrawChatColorPickerPopup(float s)
    {
        if (_chatColorPickerType is not { } type) return;
        if (ImGui.BeginPopup("##chat-color-picker"))
        {
            if (ImGui.ColorEdit3("##chat-color-value", ref _chatColorPickerValue))
                _chatColorOverrides[type] = ImGui.ColorConvertFloat4ToU32(
                    new Vector4(_chatColorPickerValue, 1f)) | 0xFF000000u;
            ImGui.EndPopup();
        }
        else
        {
            _chatColorPickerType = null;
            SaveChatLook();
        }
    }

    private void DrawChatMenu(Vector2 buttonMin)
    {
        if (!_chatMenuOpen) return;
        float s = GameplayUiScale();
        Vector2 display = ImGui.GetIO().DisplaySize / s;
        Vector2 mouse = ImGui.GetIO().MousePos / s;
        IReadOnlyList<ChatMenuRow> rootRows = ChatMenuUiLaw.Rows(ChatMenuLevel.Root);
        Vector2 rootOrigin = ChatMenuUiLaw.RootOrigin(buttonMin, rootRows.Count, display);
        int rootHover = ChatMenuUiLaw.HitRow(mouse, rootOrigin, rootRows.Count);

        if (rootHover >= 0)
        {
            ChatMenuLevel nested = rootRows[rootHover].Nested;
            if (nested != ChatMenuLevel.None) _chatMenuSubmenu = nested;
            else _chatMenuSubmenu = ChatMenuLevel.None;
        }

        IReadOnlyList<ChatMenuRow> childRows = ChatMenuUiLaw.Rows(_chatMenuSubmenu);
        int parentRow = _chatMenuSubmenu switch
        {
            ChatMenuLevel.Emote => 5,
            ChatMenuLevel.VoiceEmote => 7,
            _ => -1,
        };
        Vector2 childOrigin = parentRow >= 0
            ? ChatMenuUiLaw.SubmenuOrigin(rootOrigin, parentRow, childRows.Count, display)
            : Vector2.Zero;
        int childHover = parentRow >= 0
            ? ChatMenuUiLaw.HitRow(mouse, childOrigin, childRows.Count) : -1;

        bool overRoot = ChatMenuUiLaw.Contains(mouse, rootOrigin, rootRows.Count);
        bool overChild = parentRow >= 0 &&
            ChatMenuUiLaw.Contains(mouse, childOrigin, childRows.Count);
        if (overRoot || overChild)
            _chatMenuCloseAt = NowSeconds() + ChatMenuUiLaw.TimeoutSeconds;
        else if (NowSeconds() >= _chatMenuCloseAt)
        {
            CloseChatMenu();
            return;
        }

        ImDrawListPtr dl = ImGui.GetForegroundDrawList();
        DrawChatMenuLevel(dl, rootOrigin, rootRows, rootHover, s);
        if (parentRow >= 0)
            DrawChatMenuLevel(dl, childOrigin, childRows, childHover, s);

        if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            if (childHover >= 0)
            {
                ChatMenuRow row = childRows[childHover];
                if (row.Command.Length > 0)
                {
                    _chatInput = row.Command;
                    SubmitChat();
                }
                PlayUiSound(ChatMenuUiLaw.RowSound, ChatMenuUiLaw.SoundCategory);
                CloseChatMenu();
            }
            else if (rootHover >= 0)
            {
                ChatMenuRow row = rootRows[rootHover];
                if (row.InputPrefix.Length > 0)
                {
                    string prefill = row.InputPrefix == "/r " && _chatLastTellTarget.Length > 0
                        ? $"/w {_chatLastTellTarget} " : row.InputPrefix;
                    OpenChatEditWith(prefill);
                }
                PlayUiSound(ChatMenuUiLaw.RowSound, ChatMenuUiLaw.SoundCategory);
                CloseChatMenu();
            }
            else if (!_chatMenuOpenedThisFrame) CloseChatMenu();
        }
        _chatMenuOpenedThisFrame = false;
    }

    private void DrawChatMenuLevel(ImDrawListPtr dl, Vector2 logicalOrigin,
        IReadOnlyList<ChatMenuRow> rows, int hoveredRow, float s)
    {
        Vector2 origin = logicalOrigin * s;
        Vector2 size = ChatMenuUiLaw.CardScaledSize(rows.Count, s);
        _skin!.DrawBackdrop(dl, origin, origin + size, WowSkin.Tooltip);
        uint highlight = _gameplayArt?.AdditiveHandle(
            @"Interface\QuestFrame\UI-QuestTitleHighlight") ?? 0;

        for (int i = 0; i < rows.Count; i++)
        {
            ChatMenuRow row = rows[i];
            Vector2 rowMin = (logicalOrigin + ChatMenuUiLaw.RowOrigin(i)) * s;
            Vector2 rowSize = ChatMenuUiLaw.RowSize * s;
            if (i == hoveredRow && highlight != 0)
                dl.AddImage((nint)highlight, rowMin, rowMin + rowSize);
            string font = i == hoveredRow ? "GameFontHighlight" : "GameFontNormal";
            GameText.Draw(dl, font, row.Label,
                (logicalOrigin + ChatMenuUiLaw.TextOrigin(i)) * s, s);
            if (row.Shortcut.Length == 0) continue;
            float shortcutWidth = GameText.MeasureWidth(font, row.Shortcut, s);
            Vector2 shortcutPos = ChatMenuUiLaw.ShortcutPosition(
                rowMin, rowSize, shortcutWidth, s);
            GameText.Draw(dl, font, row.Shortcut, shortcutPos, s);
        }
    }

    private void CloseChatMenu()
    {
        _chatMenuOpen = false;
        _chatMenuOpenedThisFrame = false;
        _chatMenuSubmenu = ChatMenuLevel.None;
    }

    /// <summary>
    /// The chat input: opaque 3-piece UI-ChatInputBorder, header ("Say:"/"Guild:"…)
    /// in ChatFontNormal coloured by the current send type. Shown only while typing.
    /// </summary>
    private void DrawChatEditBox(ImDrawListPtr dl, Vector2 root, float s)
    {
        _chatSendType = PeekChatType(_chatInput);
        string header = ChatFrameLaw.Header(_chatSendType);
        uint color = ChatTypeColor(_chatSendType);
        float sChat = s * (_chatFontSizePt / 14f);
        int em = GameText.EmPixels(ChatFrameLaw.ChatFont, sChat);
        float headerWidth = GameText.MeasureWidth(ChatFrameLaw.ChatFont, header, sChat);
        // EmPixels is a metric from the custom bitmap-font system, not ImGui's own font
        // atlas, so em alone renders visibly smaller in ImGui.InputText than the header
        // beside it (reported 2026-08-30) — EditBoxScaleCorrection compensates. Fed into
        // EditGeometry too, so the box's own padding/height accounts for the actual
        // (corrected) rendered text size instead of overflowing below a box sized for
        // the smaller, uncorrected one (reported the same day, second round).
        const float EditBoxScaleCorrection = 1.25f;
        float correctedInputFontSize = em * EditBoxScaleCorrection;
        ChatFrameLaw.EditLayout edit = ChatFrameLaw.EditGeometry(
            root, s, em, headerWidth, correctedInputFontSize);

        DrawChatTexture(dl, edit.Left.Min, edit.Left.Size,
            ChatFrameLaw.EditLeft, Vector2.Zero, Vector2.One, 0xffffffffu);
        DrawChatTexture(dl, edit.Middle.Min, edit.Middle.Size,
            ChatFrameLaw.EditRight, Vector2.Zero, ChatFrameLaw.EditMiddleUvMax, 0xffffffffu);
        DrawChatTexture(dl, edit.Right.Min, edit.Right.Size,
            ChatFrameLaw.EditRight, ChatFrameLaw.EditRightUvMin, Vector2.One, 0xffffffffu);

        // The header reflects the send type peeked from a leading /slash, and tints
        // both it and the typed text (Say white, Guild green, Whisper pink…).
        GameText.Draw(dl, ChatFrameLaw.ChatFont, header, edit.HeaderPosition, sChat, color);

        // The editable field is a fully-transparent ImGui InputText overlaid after the
        // header — kept only for keyboard capture, cursor bookkeeping and click-to-position;
        // its own glyphs are never shown. ImGui.PushFont with the baked ChatFontNormal was
        // tried here first: it made InputText's internal cursor/selection code treat that
        // font as active too, and the widget rendered garbled/unreadable text (reported
        // 2026-08-30) — the game's baked bitmap fonts live in their own texture atlas,
        // separate from ImGui's, and InputText's internal rendering doesn't handle a
        // foreign-atlas font the way plain AddText calls (used below) do. Drawing the real
        // text manually, in the same font/position as the header, avoids that path entirely.
        // Known limitation: the invisible InputText still auto-scrolls internally once the
        // typed text overflows the box width, but this manual overlay always draws from the
        // start — very long messages may run past the box's right edge. Not hit at the 255-char
        // cap and this box's default width; revisit if it turns out to matter in practice.
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, edit.FramePadding);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, 0u);
        ImGui.PushStyleColor(ImGuiCol.Text, WithAlpha(color, 0f));
        ImGui.SetNextWindowPos(edit.InputPosition);
        ImGui.SetNextWindowSize(edit.InputSize);
        bool active = false;
        if (ImGui.Begin("##chat-input-window", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground |
                ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoNav))
        {
            if (_chatEditJustOpened) { ImGui.SetKeyboardFocusHere(); _chatEditJustOpened = false; }
            ImGui.SetNextItemWidth(edit.InputSize.X);
            unsafe { _chatEditCallback ??= ChatEditCursorCallback; }
            // Sizing here only drives ImGui's internal click-to-position/scroll metrics for
            // the invisible widget — it no longer affects anything visible.
            float baseFs = ImGui.GetFontSize();
            ImGui.SetWindowFontScale(baseFs > 0f ? correctedInputFontSize / baseFs : 1f);
            bool submit = ImGui.InputText("##chat-edit", ref _chatInput, 255,
                ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.CallbackAlways,
                _chatEditCallback);
            ImGui.SetWindowFontScale(1f);
            active = ImGui.IsItemActive();
            if (active) _chatEditActivated = true;
            if (submit) SubmitChat();
            else if (_chatEditActivated && !active && ChatInputLaw.KeepsLineOpen(ImGui.GetIO().KeyShift,
                         ImGui.IsMouseClicked(ImGuiMouseButton.Left)))
            {
                // A Shift-click elsewhere is about to link something into this line.
                (_chatEditJustOpened, _chatEditActivated, _chatEditCursorToEnd) = (true, false, true);
            }
            else if (_chatEditActivated && !active) CloseChatEdit();   // escape / click-away
        }
        ImGui.End();
        ImGui.PopStyleColor(2);
        ImGui.PopStyleVar(2);

        // The real, visible text — same font/position/tint as the header, so both halves
        // of the line read as one continuous string.
        Vector2 textOrigin = new(edit.InputPosition.X, edit.HeaderPosition.Y);
        GameText.Draw(dl, ChatFrameLaw.ChatFont, _chatInput, textOrigin, sChat, color);

        // A manual caret: ImGui's own follows ImGuiCol.Text, which is now transparent.
        if (active)
        {
            int caretIndex = Math.Clamp(_chatInputCursorPos, 0, _chatInput.Length);
            float caretX = textOrigin.X +
                GameText.MeasureWidth(ChatFrameLaw.ChatFont, _chatInput[..caretIndex], sChat);
            dl.AddLine(new Vector2(caretX, textOrigin.Y), new Vector2(caretX, textOrigin.Y + em),
                color, MathF.Max(1f, s));
        }
    }

    private void OpenChatEdit()
    {
        _chatEditOpen = true;
        _chatEditJustOpened = true;
        _chatEditActivated = false;
        _chatInput = "";
        _chatSendType = _chatBaseType = ChatTypeOnOpen();
        _chatHistory.Rewind();
    }

    /// <summary>ChatFrame_SendTell: open the edit box pre-filled (e.g. "/w Name ").</summary>
    private void OpenChatEditWith(string prefill)
    {
        OpenChatEdit();
        _chatInput = prefill;
        _chatEditCursorToEnd = true;
    }

    private void InsertChatText(string text)
    {
        int room = Math.Max(0, 255 - _chatInput.Length);
        if (room > 0) _chatInput += text[..Math.Min(text.Length, room)];
        _chatEditCursorToEnd = true;
    }

    // Focus via SetKeyboardFocusHere selects the whole buffer, so the first keystroke would
    // replace a prefill; the one-shot branch parks the caret at the end instead. Runs every
    // frame (CallbackAlways) regardless, to keep _chatInputCursorPos - read by the manual
    // caret draw in DrawChatEditBox - in sync with typing, arrow keys and mouse clicks.
    private unsafe int ChatEditCursorCallback(ImGuiInputTextCallbackData* data)
    {
        if (_chatEditCursorToEnd)
        {
            data->CursorPos = data->BufTextLen;
            data->SelectionStart = data->BufTextLen;
            data->SelectionEnd = data->BufTextLen;
            _chatEditCursorToEnd = false;
        }
        RecallChatLine(data);
        _chatInputCursorPos = data->CursorPos;
        return 0;
    }

    private void CloseChatEdit()
    {
        _chatEditOpen = false;
        _chatEditActivated = false;
        _chatInput = "";
    }

    private void SubmitChat()
    {
        SubmitTypedChatLine(_chatInput);
        CloseChatEdit();
    }

    /// <summary>Shared ChatFrame submission path for typed input and EXECUTE_CHAT_LINE macros.
    /// Returns the chat type of a line that was chat; a macro's unprefixed line is always Say.</summary>
    private ChatFrameLaw.MsgType? SubmitChatLine(string input,
        ChatFrameLaw.MsgType baseType = ChatFrameLaw.MsgType.Say)
    {
        string raw = input.Trim();
        if (raw.StartsWith('/'))
        {
            int split = raw.IndexOf(' ');
            string command = (split < 0 ? raw : raw[..split]).ToLowerInvariant();
            if (command is "/r" or "/reply")
            {
                if (_chatLastTellTarget.Length == 0)
                {
                    AddChatMessage("You have nobody to reply to yet.");
                    return null;
                }
                string text = split < 0 ? "" : raw[(split + 1)..].TrimStart();
                raw = $"/w {_chatLastTellTarget} {text}";
            }
        }
        if (raw.Length > 0 && !TrySubmitClientSlashCommand(raw) && !TrySubmitTextEmote(raw))
        {
            if (ParseChatCommand(raw, baseType) is not { } parsed)
            {
                AddChatMessage(InventoryGlobalString("HELP_TEXT_SIMPLE",
                    "Type '/help' for a listing of a few commands."));
                return null;
            }
            (ChatFrameLaw.MsgType type, string? target, string message) = parsed;
            // The server echoes our own line back as SMSG_MESSAGECHAT, so there is
            // no local echo here - it appears when the round-trip lands.
            SendChatLine(type, target, message);
            return type;
        }
        return null;
    }

    /// <summary>Client-owned slash verbs that send a non-chat opcode.</summary>
    private bool TrySubmitClientSlashCommand(string raw)
    {
        if (!raw.StartsWith('/')) return false;
        int space = raw.IndexOf(' ');
        string command = (space < 0 ? raw : raw[..space]).ToLowerInvariant();
        string args = space < 0 ? "" : raw[(space + 1)..];
        if (command == "/partytest")
        {
            string mode = args.ToLowerInvariant();
            switch (mode)
            {
                case "off":
                    ResetParty();
                    break;
                case "invite":
                    ShowPartyTestInvite();
                    break;
                case "mark":
                    PartyTestSandboxLaw.ApplyRaidTarget(
                        _partyRaidTargets, _selectionGuid, requested: 8);
                    break;
                default:
                    ApplyPartyTestRoster(lead: mode == "lead");
                    break;
            }
            return true;
        }
        if (ClientSlashCommandLaw.Resolve(command) is { } verb)
        {
            RunClientSlashCommand(verb, args);
            return true;
        }
        // The shipped 1.12 verbs that had no arm at all (2026-09-01): each routes to the same
        // action its FrameXML slash handler runs.
        switch (command)
        {
            case "/macro" or "/m":
                OpenMacros(); return true;
            case "/help" or "/h" or "/?" or "/chat" or "/chathelp" or "/macrohelp":
                AddChatMessage("Chat: /say, /party, /raid, /guild, /whisper <name> <message>, /reply.");
                AddChatMessage("Players: /who, /friend <name>, /ignore <name>, /inspect, /trade, /duel.");
                AddChatMessage("Combat: /target <name>, /assist <name>, /follow, /cast <spell>, /use <item>.");
                AddChatMessage("Guild: /ginvite, /gremove, /gpromote, /gdemote, /gmotd, /groster, /gquit.");
                AddChatMessage("Character: /played, /logout, /quit. Interface: /editui.");
                return true;
            case "/logout" or "/camp":
                RequestLogout(quitting: false); return true;
            // MSUI: the HUD layout editor (PLAN_21), also Options -> Interface -> Edit HUD layout.
            case "/editui" or "/edithud" or "/hudlayout":
                ToggleHudEditMode(); return true;
            // MSUI: WoW Karting (shared_docs/WOW_KARTING.md) - join/leave/start the kart race.
            case "/kart" or "/race":
                return HandleKartSlash(args);
            case "/quit" or "/exit":
                RequestLogout(quitting: true); return true;
            case "/inspect" or "/ins":
                if (_selectionGuid != 0) RequestInspect(_selectionGuid);
                return true;
            case "/trade" or "/tr":
                if (_selectionGuid != 0 && _selectionGuid != ControlledGuid) RequestTradeWith(_selectionGuid);
                return true;
            case "/duel":
                if (_selectionGuid != 0) StartDuelWith(_selectionGuid);
                return true;
            case "/who":
                if (args.Trim().Length > 0) ChatWho(args.Trim());
                else if (!_socialOpen || _socialPage != 1) ToggleSocialTab(1);
                return true;
            case "/readycheck" or "/rc":
                StartReadyCheckFromChat(); return true;
            case "/convertraid" or "/raidconvert":
                if (!RefuseTacticalFreezeLiveCommand("converting the party to a raid"))
                    _net?.GroupRaidConvert();
                return true;
        }
        // "/raid <message>" is RAID CHAT (SLASH_RAID); only the bare verb opens the Raid Info
        // panel. Matching "/raid" regardless of its arguments made raid chat unreachable
        // except through "/ra". Reported 2026-09-01.
        if (command is "/raidinfo" or "/saved" || command == "/raid" && string.IsNullOrWhiteSpace(args))
        {
            // Raid Info (spec P1): the saved-instance list + reset timers. Toggle the
            // panel; opening it pulls a fresh SMSG_RAID_INSTANCE_INFO.
            ToggleRaidInfoPanel();
            return true;
        }
        if (command is "/stable" or "/stables")
        {
            // Pet stables (spec P3): open the stablemaster window for the current
            // target. The window opens when the server returns the pet list.
            if (_stableOpen) _stableOpen = false;
            else OpenStableForTarget();
            return true;
        }
        if (command is "/companions" or "/comp")
        {
            // Companions (COMPANIONS v1): summon/dismiss the account's own alts as
            // AI party members. Toggle the window; opening it pulls a fresh list.
            ToggleCompanionsPanel();
            return true;
        }
        if (ChatChannelLaw.TryResolveAdmin(_chatChannels, command, args, out var channelAdmin))
        {
            if (channelAdmin.Channel.Length > 0)
            {
                switch (channelAdmin.Command)
                {
                    case ChannelAdminCommand.Password:
                        _net?.ChannelPassword(channelAdmin.Channel, channelAdmin.Value);
                        break;
                    case ChannelAdminCommand.SetOwner:
                        _net?.ChannelSetOwner(channelAdmin.Channel, channelAdmin.Value);
                        break;
                    case ChannelAdminCommand.Owner:
                        _net?.ChannelOwner(channelAdmin.Channel);
                        break;
                    case ChannelAdminCommand.Moderator:
                        _net?.ChannelModerator(channelAdmin.Channel, channelAdmin.Value);
                        break;
                    case ChannelAdminCommand.Unmoderator:
                        _net?.ChannelUnmoderator(channelAdmin.Channel, channelAdmin.Value);
                        break;
                    case ChannelAdminCommand.Mute:
                        _net?.ChannelMute(channelAdmin.Channel, channelAdmin.Value);
                        break;
                    case ChannelAdminCommand.Unmute:
                        _net?.ChannelUnmute(channelAdmin.Channel, channelAdmin.Value);
                        break;
                    case ChannelAdminCommand.Invite:
                        _net?.ChannelInvite(channelAdmin.Channel, channelAdmin.Value);
                        break;
                    case ChannelAdminCommand.Kick:
                        _net?.ChannelKick(channelAdmin.Channel, channelAdmin.Value);
                        break;
                    case ChannelAdminCommand.Ban:
                        _net?.ChannelBan(channelAdmin.Channel, channelAdmin.Value);
                        break;
                    case ChannelAdminCommand.Unban:
                        _net?.ChannelUnban(channelAdmin.Channel, channelAdmin.Value);
                        break;
                    case ChannelAdminCommand.Announcements:
                        _net?.ChannelAnnouncements(channelAdmin.Channel);
                        break;
                    case ChannelAdminCommand.Moderate:
                        _net?.ChannelModerate(channelAdmin.Channel);
                        break;
                }
            }
            return true;
        }
        if (args.Length == 0 && PartyLeadCommandLaw.IsClaimLead(command))
        {
            RequestPartyLeadClaim();
            return true;
        }
        // Vanilla's loot-method verbs (/ffa, /roundrobin, /master NAME). The leader-only gate is
        // the server's; a non-leader's request is dropped there exactly as in the reference.
        if (LootMethodSlashCommandLaw.Resolve(command) is { } lootMethod)
        {
            ulong master = 0;
            if (LootMethodSlashCommandLaw.NeedsTarget(lootMethod))
            {
                string? target = ResolveGroupSlashTarget(args);
                if (target is null) return true;   // vanilla's bare /master is a silent no-op
                master = target.Equals(_net?.PlayerName, StringComparison.OrdinalIgnoreCase)
                    ? _net?.PlayerGuid ?? 0 : KnownPlayerGuid(target);
                if (master == 0)
                {
                    AddChatMessage($"{target} is not in your party.");
                    return true;
                }
            }
            if (!RefuseTacticalFreezeLiveCommand("changing party loot rules") &&
                !RefuseTacticalFrozenActor(master, "make them master looter") &&
                !TryPartyTestLoot(lootMethod, master, _partyLootThreshold))
                _net?.GroupLootMethod(lootMethod, master, _partyLootThreshold);
            return true;
        }
        if (GroupSlashCommandLaw.Resolve(command) is { } groupCommand)
        {
            string? name = ResolveGroupSlashTarget(args);
            if (name is null) return true; // vanilla's bare/no-player-target silent no-op
            switch (groupCommand)
            {
                case GroupSlashCommand.Invite:
                    if (!RefuseTacticalFreezeLiveCommand("inviting a party member") &&
                        !RefuseTacticalFrozenActor(KnownPlayerGuid(name),
                            "invite them to a party"))
                        _net?.GroupInvite(name);
                    break;
                case GroupSlashCommand.Uninvite:
                {
                    PartyMember? member = _partyMembers.FirstOrDefault(member =>
                        member.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                    if (RefuseTacticalFreezeLiveCommand("removing a party member") ||
                        RefuseTacticalFrozenActor(member?.Guid ?? 0,
                            "remove them from the party"))
                        break;
                    if (member is null || !TryPartyTestUninvite(member.Guid))
                        _net?.GroupUninvite(name);
                    break;
                }
                case GroupSlashCommand.Promote:
                {
                    PartyMember? member = _partyMembers.FirstOrDefault(member =>
                        member.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                    if (member is null) AddChatMessage($"{name} is not in your party.");
                    else if (InRaidGroup) AskRaidLeaderChange(member.Guid, member.Name);
                    else if (!RefuseTacticalFreezeLiveCommand("promoting a party member") &&
                        !RefuseTacticalFrozenActor(member.Guid, "promote them") &&
                        !TryPartyTestPromote(member.Guid))
                        _net?.GroupSetLeader(member.Guid);
                    break;
                }
            }
            return true;
        }
        switch (command)
        {
            case "/cast" or "/spell":
            {
                string name = args.Trim();
                if (name.Length == 0) return true;
                SpellInfo? spell = _spellCatalog?.FindKnownByName(name, _actions.KnownSpells);
                if (spell is { } found) TryCast(found.Id);
                else if (!TryCastPetSpellByName(name)) AddChatMessage($"Unknown spell: {name}");
                return true;
            }
            case "/use":
            {
                string name = args.Trim();
                if (name.Length == 0) return true;
                ItemTemplate? item = _items?.FindByName(name);
                if (item is not null) UseItemAction(item.Entry);
                else AddChatMessage($"Unknown item: {name}");
                return true;
            }
            case "/startattack":
                if (!_freeView) StartAttackCommand();
                else if (_selectionGuid != 0) CommitSelection(_selectionGuid, beginAttack: true);
                return true;
            case "/stopattack":
                StopAttack("slash-command");
                return true;
            case "/follow" or "/fol" or "/f":
            {
                string query = args.Trim();
                if (query.Length > 0)
                {
                    if (TryResolveAutoFollowByName(query, out ulong guid, out string name))
                        StartAutoFollow(guid, name);
                }
                else if (_selectionGuid != 0 &&
                    _entities.TryGet(_selectionGuid, out WorldEntity target))
                {
                    StartAutoFollow(_selectionGuid, AutoFollowTargetName(_selectionGuid, target));
                }
                return true;
            }
            case "/join" or "/channel" or "/chan":
            {
                string[] words = args.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length == 0 || TryJoinZoneChannel(words[0])) return true;
                string password = words.Length > 1 ? words[1].Trim() : "";
                if (password.Length > 0) _unsavedChannels.Add(words[0]);
                else _unsavedChannels.Remove(words[0]);
                _net?.JoinChannel(words[0], password);
                return true;
            }
            case "/leave" or "/chatleave" or "/chatexit":
            {
                string selector = args.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .FirstOrDefault() ?? "";
                string name = ResolveChannelSelector(selector);
                if (name.Length > 0 && !RememberLeftChannel(selector, name)) _net?.LeaveChannel(name);
                return true;
            }
            case "/chatlist" or "/chatwho" or "/chatinfo":
            {
                string selector = args.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .FirstOrDefault() ?? "";
                string name = ResolveChannelSelector(selector);
                if (name.Length > 0) _net?.ChannelList(name);
                else if (selector.Length == 0)
                    AddChatMessage(ChatChannelLaw.FormatOwn(_chatChannels), ChatFrameLaw.MsgType.ChannelList);
                return true;
            }
            case "/pvp":
                if (!RefuseTacticalFreezeLiveCommand("changing PvP hostility"))
                    _net?.TogglePvp();
                return true;
            case "/played":
                _net?.PlayedTime();
                return true;
            case "/random" or "/rand" or "/rnd" or "/roll":
            {
                uint[] values = args.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Select(word => uint.TryParse(word, out uint value) ? (uint?)value : null)
                    .Where(value => value.HasValue).Select(value => value!.Value).Take(2).ToArray();
                (uint min, uint max) = values.Length switch
                {
                    >= 2 => (values[0], values[1]),
                    1 => (1u, values[0]),
                    _ => (1u, 100u),
                };
                _net?.RandomRoll(min, max);
                return true;
            }
            default:
                return false;
        }
    }

    private bool TrySetLocalStandState(byte standState)
    {
        if (!CanAuthorControlledGameplay ||
            !StandStateUiLaw.IsClientState(standState) ||
            !_entities.TryGet(ControlledGuid, out WorldEntity self) ||
            StandStateUiLaw.Refused(PostureGate(self), standState) ||
            _net?.StandStateChange(standState) != true) return false;
        bool changed = self.Fields.UnitStandState != standState;
        self.Fields.SetUnitStandState(standState);
        CloseLootOnStandState(standState, requested: true);
        // Leaving one's feet ends the swing and puts a drawn weapon away (0x5f07e7, 0x6127cc).
        if (changed && standState != StandStateUiLaw.Stand)
        {
            StopAttack("sit-down");
            SetVisualSheath(0);
        }
        return true;
    }

    private StandStateUiLaw.Gate PostureGate(WorldEntity body) => new(
        Mounted: body.Fields.MountDisplayId != 0,
        OnTaxi: (body.Fields.UnitFlags & UnitFlagTaxi) != 0,
        ReadsDead: body.Fields.ReadsDead,
        Channelling: body.Fields.ChannelSpell != 0,
        Casting: _castBarPhase is CastBarPhase.Casting,
        Translating: IsMoving(),
        Turning: BindingDown(GameBinding.TurnLeft) || BindingDown(GameBinding.TurnRight),
        Swimming: ControllerOwnsControlledBodyPose && _controller is { Swimming: true });

    private void ApplyStandStateUpdate(byte[] body, ulong actorGuid)
    {
        if (body.Length != 1) throw new InvalidDataException("Stand state update requires one byte");
        if (_entities.TryGet(actorGuid, out WorldEntity actor)) actor.Fields.SetUnitStandState(body[0]);
        if (actorGuid == ControlledGuid) CloseLootOnStandState(body[0], requested: false);
    }

    private string ResolveChannelSelector(string selector)
    {
        if (ChatChannelLaw.Find(_chatChannels, selector) is { } joined) return joined;
        return int.TryParse(selector, out _) ? "" : selector;
    }

    private string? ResolveGroupSlashTarget(string args)
    {
        string name = args.Trim();
        if (name.Length > 0) return name;
        if (_selectionGuid == 0 || !_entities.TryGet(_selectionGuid, out WorldEntity target) ||
            !target.IsPlayer) return null;
        return _playerNames.TryGetValue(_selectionGuid, out string? known) && known.Length > 0
            ? known : null;
    }

    private void HandlePlayedTime(byte[] body)
    {
        ChatPackets.PlayedTime played = ChatPackets.ParsePlayedTime(body);
        (string total, string level) = ChatFrameLaw.FormatPlayedTime(played.Total, played.Level);
        AddChatMessage(total);
        AddChatMessage(level);
    }

    private void HandleRandomRoll(byte[] body)
    {
        ChatPackets.RandomRoll roll = ChatPackets.ParseRandomRoll(body);
        _pendingChat.PostOrHold(force =>
        {
            if (!TryNamePlayer(roll.Guid, force, out string name)) return false;
            AddChatMessage(ChatFrameLaw.FormatRandomRoll(name, roll.Result, roll.Minimum, roll.Maximum));
            return true;
        }, NowSeconds());
    }

    /// <summary>
    /// One of the 169 numbered text emotes (/wave, /dance, ...)? Sends
    /// CMSG_TEXT_EMOTE against the named player ("/wave Bob"; untargeted if nobody by
    /// that name is known), else the current target, and returns true. Runs before
    /// ordinary chat/slash parsing; a verb that is also a chat type ("/e is thinking")
    /// with words after it is chat, not an emote.
    /// </summary>
    private bool TrySubmitTextEmote(string raw)
    {
        if (!raw.StartsWith('/')) return false;
        int space = raw.IndexOf(' ');
        string command = (space < 0 ? raw : raw[..space]).ToLowerInvariant();
        string named = space < 0 ? "" : raw[(space + 1)..].Trim();
        if (EmoteCommandLaw.Resolve(command) is not { } id) return false;
        if (named.Length > 0 && (ChatInputLaw.SendType(command) is not null ||
                ChatInputLaw.IsWhisperCommand(command))) return false;
        if (!CanAuthorControlledGameplay)
        {
            ShowUiError("Cannot emote while in Free View.");
            return true;
        }

        if (IsMoving() && _emotes?.TryGetTextEmote((uint)id, out EmoteInfo emote) == true &&
            (emote.Flags & World.Units.ActionAnimationLaw.EmoteNeedsStandingStill) != 0)
        {
            // The client rejects these itself, with no round trip: Emotes.dbc marks the emotes that
            // need the feet still (/sit, /kneel, /dance, /beg...), unlike ordinary ones, which play
            // while moving. Nothing is sent: not the chat-text emote, not a stand-state change.
            ShowUiError(InventoryGlobalString("ERR_NOEMOTEWHILERUNNING",
                "You can't do that while moving!"));
            return true;
        }

        byte? pose = StandStateUiLaw.ResolveCommand(command);
        // The server emotes as the logged-in character. A pose belongs to the driven body, so while
        // that is a companion the pose goes out alone: the character standing by did not sit down.
        if (pose is null || ControlledGuid == LocalPlayerGuid)
            _net?.SendTextEmote((uint)id, named.Length == 0 ? _selectionGuid
                : SlashTokenGuid(named) ?? FindUnitByName(named, playersOnly: true));
        if (pose is { } requested) SubmitStandStateChange((UnitStandState)requested);
        return true;
    }

    /// <summary>Whether the local player currently has movement keys held - the
    /// same intent signal BuildUnitState feeds the renderer, not a
    /// server-confirmed velocity. Real client validation is instant and
    /// client-only, so this matches it rather than waiting on a spline.</summary>
    private bool IsMoving() => MathF.Abs(_moveForward) > 0.01f || MathF.Abs(_moveStrafe) > 0.01f;

    /// <summary>
    /// /sit and /kneel toggle like the real client: asking for the state you
    /// are already in stands you back up rather than restating it. /sleep and
    /// /stand do not need that check - re-sleeping is a no-op server-side, and
    /// /stand only ever means Stand regardless of current state.
    /// </summary>
    private void SubmitStandStateChange(UnitStandState requested)
    {
        UnitStandState current = _entities.TryGet(ControlledGuid, out WorldEntity self)
            ? (UnitStandState)self.Fields.StandState : UnitStandState.Stand;
        bool togglesOff = requested is UnitStandState.Sit or UnitStandState.Kneel && current == requested;
        // SetStandState is client-volunteered in 1.12: commit locally now so the body reacts
        // on this frame, then send the u32 for the server to relay to nearby observers.
        byte standState = (byte)(togglesOff ? UnitStandState.Stand : requested);
        TrySetLocalStandState(standState);
    }

    /// <summary>
    /// Split a typed line into (type, target, message). A leading /slash picks the
    /// channel (/s /y /g /o /p /raid, and /w Name for a whisper); anything else is
    /// <paramref name="baseType"/>. Null for an unknown slash.
    /// </summary>
    private (ChatFrameLaw.MsgType, string?, string)? ParseChatCommand(string raw,
        ChatFrameLaw.MsgType baseType)
    {
        if (!raw.StartsWith('/')) return (baseType, null, raw);
        int sp = raw.IndexOf(' ');
        string cmd = (sp < 0 ? raw : raw[..sp]).ToLowerInvariant();
        string rest = sp < 0 ? "" : raw[(sp + 1)..].TrimStart();
        if (ChatChannelLaw.TryResolveSend(_chatChannels, cmd, rest,
                out string channel, out string channelMessage))
            return (ChatFrameLaw.MsgType.Channel, channel, channelMessage);
        if (ChatInputLaw.SendType(cmd) is { } type) return (type, null, rest);
        if (!ChatInputLaw.IsWhisperCommand(cmd)) return null;
        int sp2 = rest.IndexOf(' ');
        string target = sp2 < 0 ? rest : rest[..sp2];
        string msg = sp2 < 0 ? "" : rest[(sp2 + 1)..].TrimStart();
        return (ChatFrameLaw.MsgType.Whisper, target.Length > 0 ? target : null, msg);
    }

    /// <summary>The send type implied by a leading /slash, for the header display.</summary>
    private ChatFrameLaw.MsgType PeekChatType(string input)
    {
        string raw = input.TrimStart();
        if (!raw.StartsWith('/')) return _chatBaseType;
        int sp = raw.IndexOf(' ');
        string cmd = (sp < 0 ? raw : raw[..sp]).ToLowerInvariant();
        string rest = sp < 0 ? "" : raw[(sp + 1)..].TrimStart();
        if (ChatChannelLaw.TryResolveSend(_chatChannels, cmd, rest, out _, out _))
            return ChatFrameLaw.MsgType.Channel;
        return ChatInputLaw.IsWhisperCommand(cmd) ? ChatFrameLaw.MsgType.Whisper
            : ChatInputLaw.SendType(cmd) ?? _chatBaseType;
    }

    private void DrawChatTexture(ImDrawListPtr dl, Vector2 logicalMin, Vector2 logicalSize,
        string texture, Vector2 uv0, Vector2 uv1, uint tint)
    {
        uint handle = _gameplayArt?.Handle(texture) ?? 0;
        if (handle == 0) return;
        float s = GameplayUiScale();
        Vector2 min = logicalMin * s;
        dl.AddImage((nint)handle, min, min + logicalSize * s, uv0, uv1, tint);
    }

    // ABGR white/black at a given 0..1 alpha (WithAlpha lives in Program.Nameplates.cs).
    private static uint WhiteAlpha(float a) => WithAlpha(0xFFFFFFFFu, a);
    private static uint BlackAlpha(float a) => WithAlpha(0xFF000000u, a);
}
