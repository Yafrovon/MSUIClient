using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;
using LogicalRect = MSUIClient.Engine.UI.FriendsFrameUiLaw.LogicalRect;

namespace MSUIClient;

/// <summary>
/// The Raid tab of the social window: the eight groups, moving members, the raid's verbs, and the
/// group and class pull-outs. The seats are rebuilt when the roster changes and otherwise four times
/// a second; nothing here asks the server for anything on its own.
///
/// Every verb acts for the session character, never for a driven bot: the server reads group
/// commands from the player's own session.
/// </summary>
public sealed partial class GameLoop
{
    private sealed class RaidSeat
    {
        public ulong Guid;
        public string Name = "", SeatName = "", PulloutName = "", LevelText = "", ClassText = "";
        public string Rank = "";
        public uint Level, Color;
        public byte Class, Group, RosterStatus;
        public bool Online, Dead;
    }

    private sealed class RaidPullout
    {
        public required RaidPulloutKey Key;
        public required string WindowId, Caption;
        public Vector2 Origin;
        public bool ShowBuffs, HideBackground;
        public int Count;
        public readonly int[] Seats = new int[RaidFrameUiLaw.SeatCount];
        public readonly uint[] Icons = new uint[RaidFrameUiLaw.SeatCount * RaidFrameUiLaw.PulloutAuras];
        public readonly uint[] IconBorders = new uint[RaidFrameUiLaw.SeatCount * RaidFrameUiLaw.PulloutAuras];
    }

    private enum RaidDragKind { None, Member, Pullout }

    private const uint RaidOfflineColor = 0xff808080;
    private const uint RaidDeadColor = 0xff1a1aff;

    private static readonly string[] RaidSeatIds = Enumerable.Range(0, RaidFrameUiLaw.SeatCount)
        .Select(seat => $"##raid-seat-{seat}").ToArray();
    private static readonly string[] RaidLabelIds = Enumerable.Range(0, RaidFrameUiLaw.GroupCount)
        .Select(group => $"##raid-group-{group}").ToArray();
    private static readonly string[] RaidPulloutButtonIds = Enumerable.Range(0, RaidFrameUiLaw.SeatCount)
        .Select(index => $"##raid-pullout-member-{index}").ToArray();

    private readonly RaidSeat[] _raidSeats = Enumerable.Range(0, RaidFrameUiLaw.SeatCount)
        .Select(_ => new RaidSeat()).ToArray();
    private int _raidSeatRevision = -1;
    private double _raidSeatRefreshAt;
    private float _raidSeatScale;
    private string[]? _raidGroupCaptions;
    private IReadOnlyList<UiTextMarkupLine>? _raidDescription;
    private float _raidDescriptionScale;

    private RaidDragKind _raidDragKind;
    private ulong _raidDragGuid;
    private RaidPulloutKey _raidDragPullout;
    private Vector2 _raidPressAt;
    private bool _raidDragging;
    private int _raidPageFrame;

    private readonly List<RaidPullout> _raidPullouts = [];
    private RaidPullout? _raidPulloutHeld;
    private Vector2 _raidPulloutGrab;
    private bool _raidPulloutMoving;
    private RaidPullout? _raidPulloutMenu;
    private Vector2 _raidPulloutMenuAt;
    private bool _raidPulloutMenuJustOpened;

    private ulong _raidLeaderPendingGuid;
    private readonly HashSet<ulong> _readyCheckBots = [];

    private bool AssistsRaid => InRaidGroup && (_partyOwnFlags & 0x80) != 0;

    // ── The seats ────────────────────────────────────────────────────────────────────────────

    private void RefreshRaidSeats(float s)
    {
        double now = NowSeconds();
        if (_raidSeatRevision == _partyRosterRevision && _raidSeatScale == s && now < _raidSeatRefreshAt)
            return;
        bool rescaled = _raidSeatScale != s;
        _raidSeatRevision = _partyRosterRevision;
        _raidSeatScale = s;
        _raidSeatRefreshAt = now + RaidFrameUiLaw.RefreshSeconds;

        Span<byte> taken = stackalloc byte[RaidFrameUiLaw.GroupCount];
        taken.Clear();
        if (InRaidGroup)
        {
            foreach (PartyMember own in OwnCharacterPartyRow())
                SeatRaidMember(own, (byte)(_partyOwnFlags & 0x7f), (_partyOwnFlags & 0x80) != 0,
                    taken, s, rescaled);
            foreach (PartyMember member in _partyMembers)
                SeatRaidMember(member, member.Subgroup, member.Flags != 0, taken, s, rescaled);
        }
        for (int seat = 0; seat < _raidSeats.Length; seat++)
            if (seat % RaidFrameUiLaw.SlotsPerGroup >= taken[seat / RaidFrameUiLaw.SlotsPerGroup])
                _raidSeats[seat].Guid = 0;
        foreach (RaidPullout pullout in _raidPullouts) RefreshRaidPullout(pullout);
    }

    private void SeatRaidMember(PartyMember member, byte group, bool assistant, Span<byte> taken,
        float s, bool rescaled)
    {
        int index = RaidFrameUiLaw.TakeSeat(group, taken);
        if (index < 0) return;
        RaidSeat seat = _raidSeats[index];
        if (seat.Guid != member.Guid || seat.Name != member.Name || rescaled)
        {
            seat.Guid = member.Guid;
            seat.Name = member.Name;
            seat.SeatName = GameText.EllipsizeToBox("GameFontNormalSmall", member.Name,
                RaidFrameUiLaw.NameWidth, 14, s);
            seat.PulloutName = GameText.EllipsizeToBox("GameFontNormalSmall", member.Name,
                RaidFrameUiLaw.PulloutName.Width, 12, s);
            seat.Class = 0;
            seat.ClassText = "";
        }
        seat.Group = group;
        seat.RosterStatus = member.Status;
        seat.Rank = member.Guid == _partyLeaderGuid ? InventoryGlobalString("RAID_LEADER_TOKEN", "(L)")
            : assistant ? InventoryGlobalString("RAID_ASSISTANT_TOKEN", "(A)") : "";

        WorldEntity? unit = _entities.TryGet(member.Guid, out WorldEntity found) ? found : null;
        _partyStats.TryGetValue(member.Guid, out PartyMemberStatsSnapshot stats);
        byte classId = unit is { IsPlayer: true } ? unit.Fields.Bytes0.Class
            : _playerTraits.TryGetValue(member.Guid, out PlayerTraits traits) ? traits.Class : (byte)0;
        if (classId != seat.Class)
        {
            seat.Class = classId;
            seat.ClassText = GameText.EllipsizeToBox("GameFontNormalSmall", ClassIdName(classId),
                RaidFrameUiLaw.ClassWidth, 14, s);
        }
        uint level = unit?.Fields.Level ?? stats.Level ??
            (member.Guid == LocalPlayerGuid ? _net?.Player?.Level ?? 0u : 0u);
        if (level != seat.Level || seat.LevelText.Length == 0 && level != 0)
        {
            seat.Level = level;
            seat.LevelText = level == 0 ? "" : level.ToString();
        }
        (bool online, bool dead, bool ghost) = RaidMemberLife(member.Guid, member.Status, unit, stats);
        seat.Online = online;
        seat.Dead = dead || ghost;
        seat.Color = !online ? RaidOfflineColor : seat.Dead ? RaidDeadColor
            : CommanderClassColor(ClassIdName(classId));
    }

    private static (bool Online, bool Dead, bool Ghost) RaidMemberLife(ulong guid, byte rosterStatus,
        WorldEntity? unit, in PartyMemberStatsSnapshot stats) => unit is { IsPlayer: true }
        ? (true, unit.IsDead, unit.Fields.PlayerIsGhost)
        : RaidFrameUiLaw.FarState(rosterStatus, stats.Status);

    private int RaidSeatOf(ulong guid)
    {
        if (guid == 0) return -1;
        for (int seat = 0; seat < _raidSeats.Length; seat++)
            if (_raidSeats[seat].Guid == guid) return seat;
        return -1;
    }

    private string RaidGroupCaption(int group)
    {
        if (_raidGroupCaptions is null)
        {
            string word = InventoryGlobalString("GROUP", "Group");
            _raidGroupCaptions = Enumerable.Range(1, RaidFrameUiLaw.GroupCount)
                .Select(number => $"{word} {number}").ToArray();
        }
        return _raidGroupCaptions[group];
    }

    // ── The page ─────────────────────────────────────────────────────────────────────────────

    private void DrawRaidPage(ImDrawListPtr dl, Vector2 origin, float s)
    {
        DrawRaidButtons(dl, origin, s);
        if (!InRaidGroup)
        {
            _raidDragKind = RaidDragKind.None;
            DrawRaidDescription(dl, origin, s);
            return;
        }
        // A drag that was under way when the page closed is over, not dropped on reopening.
        int frame = ImGui.GetFrameCount();
        if (frame != _raidPageFrame + 1) _raidDragKind = RaidDragKind.None;
        _raidPageFrame = frame;
        RefreshRaidSeats(s);
        Vector2 mouse = ImGui.GetIO().MousePos;
        if (_raidDragKind != RaidDragKind.None && !_raidDragging &&
            Vector2.Distance(mouse, _raidPressAt) > RaidFrameUiLaw.DragThreshold)
            _raidDragging = true;
        int dropSeat = _raidDragging && _raidDragKind == RaidDragKind.Member
            ? RaidFrameUiLaw.SeatAt((mouse - origin) / s) : -1;

        uint outline = _gameplayArt?.Handle(RaidFrameUiLaw.GroupOutlinePath) ?? 0;
        for (int group = 0; group < RaidFrameUiLaw.GroupCount; group++)
        {
            LogicalRect box = RaidFrameUiLaw.Group(group);
            Vector2 min = origin + box.Min * s;
            if (outline != 0)
                dl.AddImage((nint)outline, min, min + box.Size * s, Vector2.Zero,
                    RaidFrameUiLaw.GroupOutlineUv);
            LogicalRect label = RaidFrameUiLaw.GroupLabel(group);
            ImGui.SetCursorScreenPos(origin + label.Min * s);
            ImGui.InvisibleButton(RaidLabelIds[group], label.Size * s);
            bool hovered = ImGui.IsItemHovered();
            if (ImGui.IsItemActivated())
                PressRaidDrag(RaidDragKind.Pullout, 0, new(false, (byte)group), mouse);
            GameText.DrawCentered(dl, hovered ? "GameFontHighlightSmall" : "GameFontNormalSmall",
                RaidGroupCaption(group), origin + label.Center * s, s);
        }
        for (int seat = 0; seat < RaidFrameUiLaw.SeatCount; seat++)
            DrawRaidSeat(dl, origin, s, seat, seat == dropSeat, mouse);

        if (_raidDragging && _raidDragKind == RaidDragKind.Member &&
            RaidSeatOf(_raidDragGuid) is >= 0 and var dragged)
        {
            dl.PushClipRectFullScreen();
            Vector2 size = RaidFrameUiLaw.Seat(0).Size * s;
            DrawRaidSeatFace(dl, mouse - size * .5f, s, _raidSeats[dragged]);
            dl.PopClipRect();
        }
        if (_raidDragKind != RaidDragKind.None && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
            FinishRaidDrag(dropSeat, mouse, s);
    }

    private void DrawRaidSeat(ImDrawListPtr dl, Vector2 origin, float s, int index, bool dropTarget,
        Vector2 mouse)
    {
        LogicalRect box = RaidFrameUiLaw.Seat(index);
        Vector2 min = origin + box.Min * s, size = box.Size * s;
        RaidSeat seat = _raidSeats[index];
        if (seat.Guid == 0)
        {
            GameText.DrawCentered(dl, "GameFontDarkGraySmall", InventoryGlobalString("EMPTY", "Empty"),
                min + size * .5f, s);
            if (dropTarget) DrawRaidSeatHighlight(dl, min, size);
            return;
        }
        ImGui.SetCursorScreenPos(min);
        bool released = ImGui.InvisibleButton(RaidSeatIds[index], size,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
        bool hovered = ImGui.IsItemHovered();
        NoteHovercastFrameHover(seat.Guid, hovered);
        if (ImGui.IsItemActivated() && ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            // The class column tears off a class pull-out; the rest of the button is the member.
            if (seat.Class != 0 && mouse.X >= min.X + RaidFrameUiLaw.ClassX * s)
                PressRaidDrag(RaidDragKind.Pullout, 0, new(true, seat.Class), mouse);
            else if (RaidFrameUiLaw.CanMoveMembers(InRaidGroup, LeadsGroup))
                PressRaidDrag(RaidDragKind.Member, seat.Guid, default, mouse);
        }
        bool lifted = _raidDragging && _raidDragKind == RaidDragKind.Member && _raidDragGuid == seat.Guid;
        if (!lifted) DrawRaidSeatFace(dl, min, s, seat);
        if (hovered && !_raidDragging || dropTarget) DrawRaidSeatHighlight(dl, min, size);
        if (hovered && !_raidDragging)
            OfferVanillaNewbieTooltip(new("raid-seat", seat.Guid), seat.Name, RaidMemberDetail(seat));
        if (released && !_raidDragging)
            ClickRaidMember(seat.Guid, ImGui.IsMouseReleased(ImGuiMouseButton.Right), mouse);
    }

    private void DrawRaidSeatHighlight(ImDrawListPtr dl, Vector2 min, Vector2 size)
    {
        uint highlight = _gameplayArt?.AdditiveHandle(RaidFrameUiLaw.GroupButtonPath) ?? 0;
        if (highlight != 0)
            dl.AddImage((nint)highlight, min, min + size, RaidFrameUiLaw.SeatHighlightUvMin,
                RaidFrameUiLaw.SeatHighlightUvMax);
    }

    private void DrawRaidSeatFace(ImDrawListPtr dl, Vector2 min, float s, RaidSeat seat)
    {
        LogicalRect box = RaidFrameUiLaw.Seat(0);
        uint face = _gameplayArt?.Handle(RaidFrameUiLaw.GroupButtonPath) ?? 0;
        if (face != 0)
            dl.AddImage((nint)face, min, min + box.Size * s, Vector2.Zero, RaidFrameUiLaw.SeatUv);
        const string font = "GameFontNormalSmall";
        float top = GameText.BoxCenteredTop(font, min.Y, box.Height, s);
        void Column(string text, float x)
        {
            if (text.Length > 0) GameText.Draw(dl, font, text, new(min.X + x * s, top), s, seat.Color);
        }
        Column(seat.Rank, RaidFrameUiLaw.RankX);
        Column(seat.SeatName, RaidFrameUiLaw.NameX);
        Column(seat.ClassText, RaidFrameUiLaw.ClassX);
        if (seat.LevelText.Length > 0)
            GameText.DrawCentered(dl, font, seat.LevelText,
                min + new Vector2(RaidFrameUiLaw.LevelCenterX, box.Height * .5f) * s, s, seat.Color);
    }

    private string RaidMemberDetail(RaidSeat seat)
    {
        string life = !seat.Online ? InventoryGlobalString("PLAYER_OFFLINE", "Offline")
            : seat.Dead ? InventoryGlobalString("DEAD", "Dead") : "";
        string who = seat.Level == 0 ? ClassIdName(seat.Class) : $"Level {seat.Level} {ClassIdName(seat.Class)}";
        EnsureAreaTableForMinimap();
        string zone = seat.Online && !_entities.TryGet(seat.Guid, out _) &&
            _partyStats.TryGetValue(seat.Guid, out PartyMemberStatsSnapshot stats) && stats.Zone is { } area
            ? _areas?.ZoneName(area) ?? "" : "";
        return string.Join(" - ", new[] { who, life, zone }.Where(part => part.Length > 0));
    }

    private void DrawRaidButtons(ImDrawListPtr dl, Vector2 origin, float s)
    {
        bool inRaid = InRaidGroup, leads = LeadsGroup;
        bool Pressed(string id, string caption, LogicalRect box, bool enabled) => VanillaButton(dl, id,
            caption, origin + box.Min * s, box.Size, s, enabled, "GameFontNormalSmall",
            "GameFontHighlightSmall", "GameFontDisableSmall");
        if (!inRaid)
        {
            if (Pressed("##raid-convert", InventoryGlobalString("CONVERT_TO_RAID", "Convert To Raid"),
                    RaidFrameUiLaw.Convert,
                    RaidFrameUiLaw.CanConvert(inRaid, leads, _partyMembers.Count)) &&
                !RefuseTacticalFreezeLiveCommand("converting the party to a raid"))
                _net?.GroupRaidConvert();
        }
        else
        {
            if (Pressed("##raid-add", InventoryGlobalString("ADD_RAID_MEMBER", "Add Member"),
                    RaidFrameUiLaw.AddMember, RaidFrameUiLaw.CanAddMembers(leads, AssistsRaid)))
                AddRaidMember();
            if (leads && Pressed("##raid-ready", InventoryGlobalString("READY_CHECK", "Ready Check"),
                    RaidFrameUiLaw.ReadyCheck, true))
                StartReadyCheckFromChat();
        }
        // Stock greys this without a saved instance; the panel here also resets dungeons, so it opens.
        if (Pressed("##raid-info", InventoryGlobalString("RAID_INFO", "Raid Info"),
                RaidFrameUiLaw.RaidInfo(inRaid && leads), true))
            ToggleRaidInfoPanel();
    }

    private void DrawRaidDescription(ImDrawListPtr dl, Vector2 origin, float s)
    {
        const string font = "GameFontNormal";
        if (_raidDescription is null || _raidDescriptionScale != s)
        {
            _raidDescriptionScale = s;
            _raidDescription = UiTextMarkupLaw.Wrap(
                InventoryGlobalString("RAID_DESCRIPTION", "A raid holds up to eight groups of five."),
                ImGui.ColorConvertU32ToFloat4(FontObjectLaw.Get(font).Color),
                text => GameText.MeasureWidth(font, text, s), RaidFrameUiLaw.DescriptionWidth * s);
        }
        Vector2 at = origin + RaidFrameUiLaw.DescriptionOrigin * s;
        foreach (UiTextMarkupLine line in _raidDescription)
        {
            float x = at.X;
            foreach (UiTextColorRun run in line.Runs)
            {
                GameText.Draw(dl, font, run.Text, at with { X = x }, s,
                    ImGui.ColorConvertFloat4ToU32(run.Color));
                x += GameText.MeasureWidth(font, run.Text, s);
            }
            at.Y += GameText.LinePitch(font, s);
        }
    }

    // ── Verbs ────────────────────────────────────────────────────────────────────────────────

    private void PressRaidDrag(RaidDragKind kind, ulong guid, RaidPulloutKey pullout, Vector2 mouse)
    {
        _raidDragKind = kind;
        _raidDragGuid = guid;
        _raidDragPullout = pullout;
        _raidPressAt = mouse;
        _raidDragging = false;
    }

    private void FinishRaidDrag(int dropSeat, Vector2 mouse, float s)
    {
        RaidDragKind kind = _raidDragging ? _raidDragKind : RaidDragKind.None;
        _raidDragKind = RaidDragKind.None;
        _raidDragging = false;
        if (kind == RaidDragKind.Pullout) OpenRaidPullout(_raidDragPullout, mouse / s);
        else if (kind == RaidDragKind.Member) DropRaidMember(RaidSeatOf(_raidDragGuid), dropSeat);
    }

    /// <summary>The server answers a move with a new group list; until then nothing changes here.</summary>
    private void DropRaidMember(int fromSeat, int toSeat)
    {
        if (!RaidFrameUiLaw.CanMoveMembers(InRaidGroup, LeadsGroup)) return;
        RaidDrop drop = RaidFrameUiLaw.Drop(fromSeat, toSeat,
            toSeat >= 0 && _raidSeats[toSeat].Guid != 0);
        if (drop.Kind == RaidDropKind.None) return;
        RaidSeat member = _raidSeats[fromSeat];
        if (RefuseTacticalFreezeLiveCommand("moving a raid member") ||
            RefuseTacticalFrozenActor(member.Guid, "move them to another group"))
            return;
        if (drop.Kind == RaidDropKind.Move)
        {
            _net?.GroupChangeSubGroup(member.Name, drop.Group);
            return;
        }
        RaidSeat other = _raidSeats[drop.Seat];
        if (!RefuseTacticalFrozenActor(other.Guid, "move them to another group"))
            _net?.GroupSwapSubGroup(member.Name, other.Name);
    }

    /// <summary>Left targets the member (or takes the pending spell), right opens the raid menu, as on
    /// a party portrait.</summary>
    private void ClickRaidMember(ulong guid, bool right, Vector2 mouse)
    {
        if (TryUnitFrameSpellClick(guid, right)) return;
        if (_rtsUnitCastSpellId != 0)
        {
            if (right) CancelRtsUnitCastTargeting(silent: false);
            else TryCommitRtsUnitCastTarget(guid);
        }
        else if (right)
            OpenUnitPopup(guid, guid == LocalPlayerGuid ? UnitPopupWhich.Self : UnitPopupWhich.Raid,
                mouse, InspectBinding.Target);
        else if (BindingClaimsPointerNow(GameBinding.CrpgTakeControl, BindingPointerKey.Button1))
            SwitchControlTo(guid);
        else
            CommitSelection(guid, beginAttack: false);
    }

    private UnitPopupRow[] RaidPopupRows(ulong guid)
    {
        PartyMember? member = _partyMembers.Find(row => row.Guid == guid);
        return member is null || !InRaidGroup ? [UnitPopupRow.Cancel]
            : UnitPopupUiLaw.VisibleRaidRows(LeadsGroup, AssistsRaid,
                memberLeads: guid == _partyLeaderGuid, memberAssists: member.Flags != 0);
    }

    private string UnitPopupRowText(UnitPopupRow row) => row switch
    {
        UnitPopupRow.RaidLeader => InventoryGlobalString("NEW_LEADER", "Make Leader"),
        UnitPopupRow.RaidPromote => InventoryGlobalString("PROMOTE", "Promote"),
        UnitPopupRow.RaidDemote => InventoryGlobalString("DEMOTE", "Demote"),
        UnitPopupRow.RaidRemove => InventoryGlobalString("REMOVE", "Remove"),
        _ => UnitPopupUiLaw.RowText(row, _partyLootMethod, _partyLootThreshold),
    };

    private void SetRaidAssistant(ulong guid, bool assistant)
    {
        if (!RefuseTacticalFreezeLiveCommand("changing raid assistants") &&
            !RefuseTacticalFrozenActor(guid, assistant ? "promote them" : "demote them"))
            _net?.GroupAssistantLeader(guid, assistant);
    }

    /// <summary>Handing over the raid is the one verb that cannot be taken back by the player, so
    /// it is asked first.</summary>
    private void AskRaidLeaderChange(ulong guid, string name)
    {
        if (RefuseTacticalFreezeLiveCommand("promoting a party member") ||
            RefuseTacticalFrozenActor(guid, "promote them"))
            return;
        ExecuteStaticPopupPlan(StaticPopupCoordinatorLaw.Show(_staticPopupSlots,
            ConfirmPopupUiLaw.RaidLeaderDefinition, playerDeadOrGhost: false, dataToken: name));
        _raidLeaderPendingGuid = guid;
    }

    private void ConfirmRaidLeaderChange()
    {
        ulong guid = _raidLeaderPendingGuid;
        _raidLeaderPendingGuid = 0;
        if (guid == 0 || !LeadsGroup || _partyMembers.All(member => member.Guid != guid)) return;
        if (!RefuseTacticalFreezeLiveCommand("promoting a party member") &&
            !RefuseTacticalFrozenActor(guid, "promote them") &&
            !TryPartyTestPromote(guid))
            _net?.GroupSetLeader(guid);
    }

    /// <summary>A friendly player who is targeted and not in the raid is invited at once; otherwise a
    /// name is asked for.</summary>
    private void AddRaidMember()
    {
        if (_entities.TryGet(_selectionGuid, out WorldEntity unit) && unit.IsPlayer &&
            CanAssistFollowTarget(unit) && !IsPartyMemberGuid(unit.Guid) &&
            _playerNames.TryGetValue(unit.Guid, out string? name) && name.Length > 0)
        {
            InviteRaidMember(name);
            return;
        }
        ExecuteStaticPopupPlan(StaticPopupCoordinatorLaw.Show(_staticPopupSlots,
            FriendsFrameUiLaw.AddRaidMemberPopupDefinition, playerDeadOrGhost: false));
    }

    private void InviteRaidMember(string name)
    {
        if (name.Length > 0 && !RefuseTacticalFreezeLiveCommand("inviting a party member") &&
            !RefuseTacticalFrozenActor(KnownPlayerGuid(name), "invite them to a party"))
            _net?.GroupInvite(name);
    }

    // ── Ready check: the player's own bots ───────────────────────────────────────────────────

    /// <summary>Bots do not answer a ready check. The player's own are judged from what the client
    /// knows, so the tally waits only for people.</summary>
    private bool IsOwnRaidBot(ulong guid)
    {
        foreach ((ulong member, byte flags) in _suiRoster)
            if (member == guid)
                return (flags & (SuiRosterControllable | SuiRosterPossessed | SuiRosterOwnCompanion)) != 0;
        return false;
    }

    private void StartReadyTally()
    {
        _readyCheckBots.Clear();
        var asked = new List<(ulong Guid, string Name)>();
        foreach (PartyMember member in _partyMembers)
        {
            if (IsOwnRaidBot(member.Guid))
            {
                _readyCheckBots.Add(member.Guid);
                // One report per bot out of sight, on the leader's own click.
                if (PartyFrameUiLaw.Has(member.Status, PartyFrameUiLaw.Online) &&
                    !_entities.TryGet(member.Guid, out _))
                    _net?.RequestPartyMemberStats(member.Guid);
            }
            else if (PartyFrameUiLaw.Has(member.Status, PartyFrameUiLaw.Online))
                asked.Add((member.Guid, member.Name));
        }
        _readyCheck.Start(asked, NowSeconds(), RaidFrameUiLaw.ReadySettleSeconds);
    }

    private void PostReadyCheckResult(IReadOnlyList<string> silent)
    {
        EnsureAreaTableForMinimap();
        uint here = RaidPlaceZone();
        var problems = new List<(string Name, string Problem)>();
        foreach (PartyMember member in _partyMembers)
        {
            WorldEntity? unit = _entities.TryGet(member.Guid, out WorldEntity found) ? found : null;
            _partyStats.TryGetValue(member.Guid, out PartyMemberStatsSnapshot stats);
            (bool online, bool dead, bool ghost) = RaidMemberLife(member.Guid, member.Status, unit, stats);
            RaidReadyProblem problem = _readyCheckBots.Contains(member.Guid)
                ? RaidFrameUiLaw.JudgeBot(online, dead, ghost, unit is not null, stats.Zone, here)
                : online ? RaidReadyProblem.None : RaidReadyProblem.Offline;
            if (problem != RaidReadyProblem.None)
                problems.Add((member.Name, RaidFrameUiLaw.ProblemText(problem,
                    stats.Zone is { } zone ? _areas?.ZoneName(zone) ?? "" : "")));
        }
        _readyCheckBots.Clear();
        foreach (string line in RaidFrameUiLaw.ReadyResult(problems, silent, InventoryGlobalString))
            AddChatMessage(line);
    }

    /// <summary>The zone the raid is judged against: the leader's own, or the driven body's.</summary>
    private uint RaidPlaceZone()
    {
        uint shown = _areas?.ParentZoneId(_minimapAreaId) ?? 0;
        if (shown == 0) shown = _minimapAreaId;
        uint reported = _minimapReportedZoneId;
        return ControlledGuid == LocalPlayerGuid
            ? reported != 0 ? reported : shown
            : shown != 0 ? shown : reported;
    }

    // ── Pull-outs ────────────────────────────────────────────────────────────────────────────

    /// <summary>One pull-out per group or class; asking again brings the open one to the cursor.</summary>
    private void OpenRaidPullout(RaidPulloutKey key, Vector2 at)
    {
        RaidPullout? pullout = _raidPullouts.Find(open => open.Key == key);
        if (pullout is null)
        {
            pullout = new RaidPullout
            {
                Key = key,
                WindowId = $"##raid-pullout-{(key.ByClass ? "class" : "group")}-{key.Value}",
                Caption = key.ByClass ? ClassIdName(key.Value) : RaidGroupCaption(key.Value),
            };
            _raidPullouts.Add(pullout);
        }
        pullout.Origin = at - new Vector2(RaidFrameUiLaw.PulloutWidth * .5f, 0);
        RefreshRaidPullout(pullout);
    }

    private void RefreshRaidPullout(RaidPullout pullout)
    {
        pullout.Count = 0;
        for (int index = 0; index < _raidSeats.Length; index++)
        {
            RaidSeat seat = _raidSeats[index];
            if (seat.Guid == 0 || !pullout.Key.Shows(seat.Group, seat.Class)) continue;
            FillRaidPulloutAuras(pullout, pullout.Count, seat.Guid);
            pullout.Seats[pullout.Count++] = index;
        }
    }

    private void FillRaidPulloutAuras(RaidPullout pullout, int row, ulong guid)
    {
        int at = row * RaidFrameUiLaw.PulloutAuras, end = at + RaidFrameUiLaw.PulloutAuras;
        Array.Clear(pullout.Icons, at, RaidFrameUiLaw.PulloutAuras);
        void Add(uint spellId)
        {
            if (at >= end || !TryVisibleAuraSpell(spellId, out SpellInfo? spell)) return;
            uint icon = _gameplayArt?.Handle(spell?.IconPath ?? "") ?? 0;
            if (icon == 0) return;
            pullout.Icons[at] = icon;
            pullout.IconBorders[at++] = pullout.ShowBuffs ? 0
                : ImGui.ColorConvertFloat4ToU32(BuffUiLaw.DebuffColor(spell?.DispelType ?? 0));
        }
        if (_entities.TryGet(guid, out WorldEntity unit))
        {
            foreach (var aura in unit.Fields.Auras())
                if (aura.Slot >= 32 != pullout.ShowBuffs) Add(aura.SpellId);
        }
        else if (_partyStats.TryGetValue(guid, out PartyMemberStatsSnapshot stats) &&
                 (pullout.ShowBuffs ? stats.Auras : stats.NegativeAuras) is { } spells)
            foreach (ushort spell in spells)
                if (spell != 0) Add(spell);
    }

    private void DrawRaidPullouts()
    {
        if (_raidPullouts.Count == 0) return;
        if (!InRaidGroup || _gameplayArt is null || _skin is null)
        {
            _raidPullouts.Clear();
            _raidPulloutHeld = _raidPulloutMenu = null;
            return;
        }
        float s = GameplayUiScale();
        RefreshRaidSeats(s);
        if (_raidPulloutHeld is { } held && ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            Vector2 mouse = ImGui.GetIO().MousePos;
            if (Vector2.Distance(mouse, _raidPressAt) > RaidFrameUiLaw.DragThreshold)
                _raidPulloutMoving = true;
            if (_raidPulloutMoving) held.Origin = mouse / s - _raidPulloutGrab;
        }
        Vector2 screen = ImGui.GetIO().DisplaySize / s;
        for (int index = _raidPullouts.Count - 1; index >= 0; index--)
        {
            RaidPullout pullout = _raidPullouts[index];
            if (pullout.Count == 0)
            {
                CloseRaidPullout(pullout);
                continue;
            }
            pullout.Origin = RaidFrameUiLaw.ClampPullout(pullout.Origin,
                RaidFrameUiLaw.PulloutHeight(pullout.Count), screen);
            DrawRaidPullout(pullout, s);
        }
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            _raidPulloutHeld = null;
            _raidPulloutMoving = false;
        }
        DrawRaidPulloutMenu(s);
    }

    private void CloseRaidPullout(RaidPullout pullout)
    {
        _raidPullouts.Remove(pullout);
        if (_raidPulloutMenu == pullout) _raidPulloutMenu = null;
        if (_raidPulloutHeld == pullout) _raidPulloutHeld = null;
    }

    private void DrawRaidPullout(RaidPullout pullout, float s)
    {
        float height = RaidFrameUiLaw.PulloutHeight(pullout.Count);
        bool anyAura = false;
        for (int icon = 0; icon < pullout.Count * RaidFrameUiLaw.PulloutAuras; icon++)
            anyAura |= pullout.Icons[icon] != 0;
        Vector2 frame = pullout.Origin * s;
        Vector2 above = new(0, RaidFrameUiLaw.PulloutLabelHeight * s);
        // The auras hang over the frame's right edge; the window is only that wide while there are any.
        Vector2 window = new(anyAura ? 98 : RaidFrameUiLaw.PulloutWidth, height);
        ImGui.SetNextWindowPos(frame - above, ImGuiCond.Always);
        ImGui.SetNextWindowSize(window * s + above, ImGuiCond.Always);
        ImGui.SetNextWindowBgAlpha(0);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        bool begun = ImGui.Begin(pullout.WindowId, VanillaWindowFlags | ImGuiWindowFlags.NoFocusOnAppearing);
        ImGui.PopStyleVar(2);
        if (!begun) { ImGui.End(); return; }
        PassWheelToWorld();
        ImDrawListPtr dl = ImGui.GetWindowDrawList();
        Vector2 mouse = ImGui.GetIO().MousePos;
        Vector2 size = new Vector2(RaidFrameUiLaw.PulloutWidth, height) * s;
        if (!pullout.HideBackground)
            _skin!.DrawBackdrop(dl, frame, frame + size, WowSkin.Tooltip,
                RaidFrameUiLaw.PulloutFill, RaidFrameUiLaw.PulloutEdge);
        GameText.DrawCentered(dl, "GameFontNormalSmall", pullout.Caption,
            frame + new Vector2(size.X, -above.Y) * .5f, s);
        for (int row = 0; row < pullout.Count; row++) DrawRaidPulloutMember(dl, pullout, row, frame, s, mouse);

        ImGui.SetCursorScreenPos(frame - above);
        bool released = ImGui.InvisibleButton("##raid-pullout-frame", size + above,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
        HoldRaidPullout(pullout, mouse, s);
        if (released && ImGui.IsMouseReleased(ImGuiMouseButton.Right)) OpenRaidPulloutMenu(pullout, mouse);
        ImGui.End();
    }

    private void HoldRaidPullout(RaidPullout pullout, Vector2 mouse, float s)
    {
        if (!ImGui.IsItemActivated() || !ImGui.IsMouseDown(ImGuiMouseButton.Left)) return;
        _raidPulloutHeld = pullout;
        _raidPulloutGrab = mouse / s - pullout.Origin;
        _raidPulloutMoving = false;
        _raidPressAt = mouse;
    }

    private void DrawRaidPulloutMember(ImDrawListPtr dl, RaidPullout pullout, int row, Vector2 frame,
        float s, Vector2 mouse)
    {
        RaidSeat seat = _raidSeats[pullout.Seats[row]];
        LogicalRect box = RaidFrameUiLaw.PulloutButton(row);
        Vector2 min = frame + box.Min * s;
        ImGui.SetCursorScreenPos(min);
        bool released = ImGui.InvisibleButton(RaidPulloutButtonIds[row], box.Size * s,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
        bool hovered = ImGui.IsItemHovered();
        NoteHovercastFrameHover(seat.Guid, hovered);
        HoldRaidPullout(pullout, mouse, s);
        if (hovered && !_raidPulloutMoving)
            OfferVanillaNewbieTooltip(new("raid-pullout", seat.Guid), seat.Name, RaidMemberDetail(seat));
        if (released && ImGui.IsMouseReleased(ImGuiMouseButton.Right)) OpenRaidPulloutMenu(pullout, mouse);
        else if (released && !_raidPulloutMoving) ClickRaidMember(seat.Guid, right: false, mouse);

        // Health and power are read live; everything else comes from the seat.
        WorldEntity? unit = _entities.TryGet(seat.Guid, out WorldEntity found) ? found : null;
        _partyStats.TryGetValue(seat.Guid, out PartyMemberStatsSnapshot stats);
        uint health = unit?.Fields.Health ?? stats.Health ?? 0u;
        uint healthMax = unit?.Fields.MaxHealth ?? stats.MaxHealth ?? 0u;
        uint power = unit?.Fields.ActivePower ?? stats.Power ?? 0u;
        uint powerMax = unit?.Fields.ActiveMaxPower ?? stats.MaxPower ?? 0u;
        byte powerType = unit?.Fields.PowerType ?? stats.PowerType ?? 0;
        DrawRaidPulloutBar(dl, min, RaidFrameUiLaw.PulloutHealth, s,
            !seat.Online ? 1 : healthMax == 0 ? 0 : (float)health / healthMax,
            seat.Online ? 0xff00ff00 : RaidOfflineColor);
        DrawRaidPulloutBar(dl, min, RaidFrameUiLaw.PulloutPower, s,
            !seat.Online || powerMax == 0 ? 0 : (float)power / powerMax,
            ImGui.ColorConvertFloat4ToU32(PowerColor(powerType)));
        uint art = _gameplayArt!.Handle(RaidFrameUiLaw.PulloutFramePath);
        Vector2 artMin = min + RaidFrameUiLaw.PulloutFrameArt.Min * s;
        if (art != 0)
            dl.AddImage((nint)art, artMin, artMin + RaidFrameUiLaw.PulloutFrameArt.Size * s, Vector2.Zero,
                new Vector2(1, .5f));
        GameText.DrawCentered(dl, "GameFontNormalSmall", seat.PulloutName,
            min + RaidFrameUiLaw.PulloutName.Center * s, s, seat.Color);

        uint border = _gameplayArt.Handle(@"Interface\Buttons\UI-Debuff-Overlays");
        for (int slot = 0; slot < RaidFrameUiLaw.PulloutAuras; slot++)
        {
            int at = row * RaidFrameUiLaw.PulloutAuras + slot;
            if (pullout.Icons[at] == 0) break;
            LogicalRect aura = RaidFrameUiLaw.PulloutAura(slot);
            Vector2 iconMin = min + aura.Min * s;
            dl.AddImage((nint)pullout.Icons[at], iconMin, iconMin + aura.Size * s);
            if (pullout.IconBorders[at] == 0 || border == 0) continue;
            Vector2 half = new(.5f * s);
            dl.AddImage((nint)border, iconMin - half, iconMin + aura.Size * s + half,
                new Vector2(BuffUiLaw.DebuffTexCoords.X, BuffUiLaw.DebuffTexCoords.Y),
                new Vector2(BuffUiLaw.DebuffTexCoords.Z, BuffUiLaw.DebuffTexCoords.W),
                pullout.IconBorders[at]);
        }
    }

    private void DrawRaidPulloutBar(ImDrawListPtr dl, Vector2 min, LogicalRect bar, float s,
        float fraction, uint color)
    {
        fraction = Math.Clamp(fraction, 0, 1);
        uint art = _gameplayArt!.Handle(RaidFrameUiLaw.PulloutBarPath);
        if (fraction <= 0 || art == 0) return;
        Vector2 at = min + bar.Min * s;
        dl.AddImage((nint)art, at, at + new Vector2(bar.Width * fraction, bar.Height) * s, Vector2.Zero,
            new Vector2(fraction, 1), color);
    }

    private void OpenRaidPulloutMenu(RaidPullout pullout, Vector2 mouse)
    {
        _raidPulloutMenu = pullout;
        _raidPulloutMenuAt = mouse;
        _raidPulloutMenuJustOpened = true;
        PlayUiSound("igMainMenuOpen");
    }

    /// <summary>Buffs or debuffs, the background, close: the pull-out's own dropdown.</summary>
    private void DrawRaidPulloutMenu(float s)
    {
        if (_raidPulloutMenu is not { } pullout || _skin is null) return;
        ReadOnlySpan<string> rows =
        [
            InventoryGlobalString("SHOW_BUFFS", "Show Buffs"),
            InventoryGlobalString("SHOW_DEBUFFS", "Show Debuffs"),
            InventoryGlobalString("HIDE_PULLOUT_BG", "Hide Background"),
            InventoryGlobalString("CLOSE", "Close"),
        ];
        ReadOnlySpan<bool> marks = [pullout.ShowBuffs, !pullout.ShowBuffs, pullout.HideBackground, false];
        float widest = 0;
        foreach (string row in rows)
            widest = MathF.Max(widest, GameText.MeasureWidth("GameFontHighlightSmall", row, s) / s);
        float width = UnitPopupUiLaw.CardWidth([new UnitPopupWidthMeasure(widest, false, false, false)]);
        Vector2 size = new Vector2(width, UnitPopupUiLaw.MenuHeight(rows.Length, hasTitle: false)) * s;
        Vector2 origin = UnitPopupUiLaw.ClampOrigin(_raidPulloutMenuAt, size, ImGui.GetIO().DisplaySize);
        ImGui.SetNextWindowPos(origin, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.SetNextWindowBgAlpha(0);
        if (_raidPulloutMenuJustOpened) ImGui.SetNextWindowFocus();
        if (!ImGui.Begin("##raid-pullout-menu", VanillaWindowFlags)) { ImGui.End(); return; }
        ImDrawListPtr dl = ImGui.GetWindowDrawList();
        _skin.DrawBackdrop(dl, origin, origin + size, WowSkin.Tooltip,
            UnitPopupUiLaw.MenuBackdropFillTint, UnitPopupUiLaw.MenuBackdropEdgeTint);
        int clicked = -1;
        for (int row = 0; row < rows.Length; row++)
        {
            Vector2 min = origin + UnitPopupUiLaw.RowOrigin(row, hasTitle: false, checkable: true) * s;
            Vector2 rowSize = UnitPopupUiLaw.RowSize(width, checkable: true) * s;
            ImGui.SetCursorScreenPos(min);
            if (ImGui.InvisibleButton(RaidPulloutButtonIds[row], rowSize)) clicked = row;
            uint highlight = ImGui.IsItemHovered()
                ? _gameplayArt!.AdditiveHandle(@"Interface\QuestFrame\UI-QuestTitleHighlight") : 0;
            if (highlight != 0) dl.AddImage((nint)highlight, min, min + rowSize);
            uint check = marks[row] ? _gameplayArt!.Handle(@"Interface\Buttons\UI-CheckBox-Check") : 0;
            Vector2 checkMin = origin + UnitPopupUiLaw.CheckOrigin(row) * s;
            if (check != 0) dl.AddImage((nint)check, checkMin, checkMin + UnitPopupUiLaw.CheckSize * s);
            GameText.Draw(dl, "GameFontHighlightSmall", rows[row],
                origin + UnitPopupUiLaw.RowTextOrigin(row, hasTitle: false, checkable: true) * s, s);
        }
        bool hovered = ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);
        ImGui.End();

        bool outside = !hovered && !_raidPulloutMenuJustOpened &&
            (ImGui.IsMouseClicked(ImGuiMouseButton.Left) || ImGui.IsMouseClicked(ImGuiMouseButton.Right));
        _raidPulloutMenuJustOpened = false;
        if (clicked < 0 && !outside) return;
        _raidPulloutMenu = null;
        if (clicked < 0) return;
        PlayUiSound("UChatScrollButton");
        if (clicked == 3) { CloseRaidPullout(pullout); return; }
        if (clicked == 2) pullout.HideBackground = !pullout.HideBackground;
        else pullout.ShowBuffs = clicked == 0;
        RefreshRaidPullout(pullout);
    }
}
