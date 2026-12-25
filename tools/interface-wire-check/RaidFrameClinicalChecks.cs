using System.Numerics;
using MSUIClient;
using MSUIClient.Engine.UI;

/// <summary>The Raid tab: seats, dragging, rights, pull-outs, and a ready check that knows bots do not
/// answer. Run alone with --raid-frame-only.</summary>
internal static class RaidFrameClinicalChecks
{
    private const byte Online = PartyFrameUiLaw.Online, Dead = PartyFrameUiLaw.Dead,
        Ghost = PartyFrameUiLaw.Ghost;

    public static void Run()
    {
        Seats();
        Dragging();
        Rights();
        Pullouts();
        ReadyCheck();
        Wiring();
    }

    private static void Seats()
    {
        Check(FriendsFrameUiLaw.OuterTabs.Length == FriendsFrameUiLaw.OuterTabCount &&
              FriendsFrameUiLaw.OuterTabs[FriendsFrameUiLaw.RaidPage] == "Raid" &&
              FriendsFrameUiLaw.ShellFor(FriendsFrameUiLaw.RaidPage, false).BottomLeft ==
                  FriendsFrameUiLaw.RaidBottomLeft,
            "the social window has no Raid tab with its own page art");
        Check(RaidFrameUiLaw.Group(0).Min == new Vector2(16, 70) &&
              RaidFrameUiLaw.Group(1).Min == new Vector2(181, 70) &&
              RaidFrameUiLaw.Group(7).Min == new Vector2(181, 352) &&
              RaidFrameUiLaw.Seat(0).Min == new Vector2(19, 73) &&
              RaidFrameUiLaw.Seat(4).Y - RaidFrameUiLaw.Seat(3).Y == 15 &&
              RaidFrameUiLaw.GroupLabel(0).Bottom == 70,
            "raid group geometry drift");
        for (int seat = 0; seat < RaidFrameUiLaw.SeatCount; seat++)
            Check(RaidFrameUiLaw.SeatAt(RaidFrameUiLaw.Seat(seat).Center) == seat,
                $"seat {seat} is not found under its own centre");
        Check(RaidFrameUiLaw.SeatAt(new(5, 5)) == -1, "a point outside every group is no seat");

        Span<byte> taken = stackalloc byte[RaidFrameUiLaw.GroupCount];
        taken.Clear();
        var seated = new HashSet<int>();
        for (int member = 0; member < 40; member++)
            seated.Add(RaidFrameUiLaw.TakeSeat((byte)(member % 8), taken));
        Check(seated.Count == 40 && !seated.Contains(-1), "forty members must take forty seats");
        Check(RaidFrameUiLaw.TakeSeat(2, taken) == -1 && RaidFrameUiLaw.TakeSeat(9, taken) == -1,
            "a sixth member or an unknown group must not take someone else's seat");
        FriendsFrameUiLaw.LogicalRect ready = RaidFrameUiLaw.ReadyCheck, info = RaidFrameUiLaw.RaidInfo(true);
        Check(info.X >= ready.Right && RaidFrameUiLaw.RaidInfo(false).X >= RaidFrameUiLaw.Convert.Right,
            "the raid buttons overlap");
    }

    private static void Dragging()
    {
        Check(RaidFrameUiLaw.Drop(0, 7, occupied: true) == new RaidDrop(RaidDropKind.Swap, 1, 7) &&
              RaidFrameUiLaw.Drop(0, 39, occupied: false) == new RaidDrop(RaidDropKind.Move, 7, -1),
            "another group's member swaps, its empty seat moves");
        Check(RaidFrameUiLaw.Drop(0, 4, occupied: false).Kind == RaidDropKind.None &&
              RaidFrameUiLaw.Drop(0, 1, occupied: true).Kind == RaidDropKind.None &&
              RaidFrameUiLaw.Drop(0, -1, occupied: false).Kind == RaidDropKind.None &&
              RaidFrameUiLaw.Drop(-1, 7, occupied: true).Kind == RaidDropKind.None,
            "a drop on the own group, beside the groups or of a member who left must send nothing");
    }

    private static void Rights()
    {
        Check(RaidFrameUiLaw.CanMoveMembers(true, true) && !RaidFrameUiLaw.CanMoveMembers(true, false) &&
              !RaidFrameUiLaw.CanMoveMembers(false, true) &&
              RaidFrameUiLaw.CanAddMembers(false, true) && !RaidFrameUiLaw.CanAddMembers(false, false) &&
              RaidFrameUiLaw.CanConvert(false, true, 1) && !RaidFrameUiLaw.CanConvert(false, false, 4) &&
              !RaidFrameUiLaw.CanConvert(true, true, 4) && !RaidFrameUiLaw.CanConvert(false, true, 0),
            "raid window rights drift");
        UnitPopupRow[] Rows(bool leads, bool assists, bool memberLeads, bool memberAssists) =>
            UnitPopupUiLaw.VisibleRaidRows(leads, assists, memberLeads, memberAssists);
        Check(Rows(true, false, false, false).SequenceEqual([UnitPopupRow.RaidLeader,
                  UnitPopupRow.RaidPromote, UnitPopupRow.RaidRemove, UnitPopupRow.Cancel]) &&
              Rows(true, false, false, true).SequenceEqual([UnitPopupRow.RaidLeader,
                  UnitPopupRow.RaidDemote, UnitPopupRow.RaidRemove, UnitPopupRow.Cancel]) &&
              Rows(false, true, false, false).SequenceEqual([UnitPopupRow.RaidRemove, UnitPopupRow.Cancel]) &&
              !UnitPopupUiLaw.ShouldOpen(Rows(false, true, true, false)) &&
              !UnitPopupUiLaw.ShouldOpen(Rows(false, false, false, false)),
            "the raid menu offers a verb the server would drop, or hides one it takes");
        Check(!UnitPopupUiLaw.RowEnabled(UnitPopupRow.RaidPromote, true, true, true, connected: false, 0) &&
              UnitPopupUiLaw.RowEnabled(UnitPopupRow.RaidRemove, true, true, true, connected: false, 0) &&
              !UnitPopupUiLaw.IsCheckable(UnitPopupRow.RaidLeader) &&
              !UnitPopupUiLaw.IsCheckable(UnitPopupRow.RaidRemove),
            "an offline member can be removed but not promoted");
        Check(ConfirmPopupUiLaw.IsConfirmPopup(ConfirmPopupUiLaw.RaidLeaderPopupType) &&
              ConfirmPopupUiLaw.RaidLeaderDefinition is { HasAccept: true, HasCancel: true, HideOnEscape: true } &&
              ConfirmPopupUiLaw.RaidLeaderText("Aldor").Contains("Aldor", StringComparison.Ordinal) &&
              ConfirmPopupUiLaw.Captions(ConfirmPopupUiLaw.RaidLeaderPopupType) == ("Accept", "Cancel"),
            "handing over the raid is not asked first");
    }

    private static void Pullouts()
    {
        Check(new RaidPulloutKey(false, 2).Shows(2, 1) && !new RaidPulloutKey(false, 2).Shows(1, 2) &&
              new RaidPulloutKey(true, 5).Shows(0, 5) && !new RaidPulloutKey(true, 5).Shows(5, 1),
            "a pull-out shows the wrong members");
        Check(RaidFrameUiLaw.PulloutHeight(5) == 179 && RaidFrameUiLaw.PulloutButton(1).Y == 43 &&
              RaidFrameUiLaw.PulloutButton(4).Bottom <= RaidFrameUiLaw.PulloutHeight(5) &&
              RaidFrameUiLaw.PulloutAura(3).Min == new Vector2(76, 14),
            "pull-out geometry drift");
        Vector2 kept = RaidFrameUiLaw.ClampPullout(new(5000, -40), 179, new(1024, 768));
        Check(kept == new Vector2(952, RaidFrameUiLaw.PulloutLabelHeight),
            "a pull-out can be lost off the screen");
    }

    private static void ReadyCheck()
    {
        RaidReadyProblem Far(byte roster, byte? reported, uint? zone)
        {
            (bool online, bool dead, bool ghost) = RaidFrameUiLaw.FarState(roster, reported);
            return RaidFrameUiLaw.JudgeBot(online, dead, ghost, nearby: false, zone, here: 2717);
        }
        Check(RaidFrameUiLaw.JudgeBot(true, false, false, true, null, 2717) == RaidReadyProblem.None &&
              RaidFrameUiLaw.JudgeBot(true, true, false, true, 2717, 2717) == RaidReadyProblem.Dead &&
              RaidFrameUiLaw.JudgeBot(true, false, true, true, 2717, 2717) == RaidReadyProblem.Ghost &&
              RaidFrameUiLaw.JudgeBot(false, false, false, true, 2717, 2717) == RaidReadyProblem.Offline,
            "a dead or offline bot counted as ready");
        Check(Far(Online, Online, 2717) == RaidReadyProblem.None &&
              Far(0, Online, 2717) == RaidReadyProblem.Offline &&
              Far(Online, Online | Dead, 2717) == RaidReadyProblem.Dead &&
              Far(Online | Dead, Online, 2717) == RaidReadyProblem.None &&
              Far(Online | Ghost, null, 2717) == RaidReadyProblem.Ghost &&
              Far(Online, Online, 1537) == RaidReadyProblem.Elsewhere &&
              Far(Online, null, null) == RaidReadyProblem.Unknown,
            "a bot out of sight is judged wrongly");
        Check(RaidFrameUiLaw.JudgeBot(true, false, false, false, 1537, 0) == RaidReadyProblem.None,
            "without the own zone nobody is called absent");

        string Key(string key, string fallback) => key == "RAID_MEMBERS_AFK" ? "AFK: %s" : key;
        List<string> clean = RaidFrameUiLaw.ReadyResult([], [], Key);
        Check(clean.SequenceEqual(["READY_CHECK_NO_AFK"]), "39 healthy bots must give the all-clear");
        List<string> mixed = RaidFrameUiLaw.ReadyResult(
            [("Aldor", "dead"), ("Berta", "offline")], ["Berta", "Carl"], Key);
        Check(mixed.SequenceEqual(["Not ready: Aldor (dead), Berta (offline)", "AFK: Carl"]),
            "the result must name each problem once, then the silent players");
        Check(RaidFrameUiLaw.ReadyResult([("Aldor", "dead")], [], Key).Count == 1,
            "a dead bot and nobody AFK is not an all-clear");
        Check(RaidFrameUiLaw.ProblemText(RaidReadyProblem.Elsewhere, "Ironforge") == "in Ironforge" &&
              Enum.GetValues<RaidReadyProblem>().Where(problem => problem != RaidReadyProblem.None)
                  .All(problem => RaidFrameUiLaw.ProblemText(problem, "").Length > 0),
            "a problem without words");

        var tally = new ReadyCheckTally();
        tally.Start([], 10, RaidFrameUiLaw.ReadySettleSeconds);
        Check(tally.Finish(11) is null && tally.Finish(12) is { Count: 0 },
            "an all-bot raid must wait for the reports, then finish without the thirty seconds");
    }

    private static void Wiring()
    {
        string root = Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient", "GameLoop");
        string raid = SourceText.Read(Path.Combine(root, "Panels", "GameLoop.Raid.cs"));
        string popup = SourceText.Read(Path.Combine(root, "Hud", "GameLoop.UnitPopup.cs"));
        string chat = SourceText.Read(Path.Combine(root, "Panels", "GameLoop.Chat.cs"));
        string notices = SourceText.Read(Path.Combine(root, "Panels", "GameLoop.ChatNotices.cs"));
        int confirm = raid.IndexOf("private void ConfirmRaidLeaderChange()", StringComparison.Ordinal);
        int send = raid.IndexOf("GroupSetLeader(", StringComparison.Ordinal);
        Check(confirm >= 0 && send > confirm && raid.LastIndexOf("GroupSetLeader(", StringComparison.Ordinal) == send &&
              popup.Contains("case UnitPopupRow.Promote when InRaidGroup:", StringComparison.Ordinal) &&
              chat.Contains("else if (InRaidGroup) AskRaidLeaderChange(member.Guid, member.Name);",
                  StringComparison.Ordinal),
            "a raid can change its leader without the confirmation");
        Check(notices.Contains("PostReadyCheckResult(silent)", StringComparison.Ordinal) &&
              notices.Contains("StartReadyTally();", StringComparison.Ordinal),
            "the ready check still waits for bots to answer");
        foreach (string action in new[] { "moving a raid member", "changing raid assistants",
                     "converting the party to a raid", "inviting a party member" })
            Check(raid.Contains($"RefuseTacticalFreezeLiveCommand(\"{action}\")", StringComparison.Ordinal),
                $"a raid verb ignores the Tactical Freeze: {action}");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
