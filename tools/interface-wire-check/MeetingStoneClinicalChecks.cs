using MSUIClient.Engine.UI;
using MSUIClient.Net;

/// <summary>Joining, leaving and hearing about a meeting stone's queue.</summary>
internal static class MeetingStoneClinicalChecks
{
    public static void Run()
    {
        Check((ushort)Op.CMSG_MEETINGSTONE_JOIN == 0x292 && (ushort)Op.CMSG_MEETINGSTONE_LEAVE == 0x293 &&
              (ushort)Op.SMSG_MEETINGSTONE_SETQUEUE == 0x295 && (ushort)Op.CMSG_MEETINGSTONE_INFO == 0x296 &&
              (ushort)Op.SMSG_MEETINGSTONE_JOINFAILED == 0x2BB, "meeting stone opcodes");
        Check(MeetingStonePackets.Join(0x1122334455667788).SequenceEqual(Convert.FromHexString("8877665544332211")) &&
              MeetingStonePackets.ParseSetQueue(Convert.FromHexString("1800000001")) == (24u, (byte)1) &&
              MeetingStonePackets.ParseMemberAdded(Convert.FromHexString("0700000000000000")) == 7 &&
              MeetingStonePackets.ParseJoinFailed([2]) == 2, "meeting stone packet bodies");
        bool refused = false;
        try { MeetingStonePackets.ParseSetQueue([1, 2]); } catch (InvalidDataException) { refused = true; }
        Check(refused, "a short meeting stone packet was accepted");

        string? Join(int others, bool leader, bool raid, uint level, (int, int)? range) =>
            MeetingStoneLaw.JoinRefusal(others, leader, raid, level, range)?.Key;
        Check(Join(0, false, false, 20, (15, 25)) is null && Join(2, true, false, 20, (15, 25)) is null &&
              Join(2, false, false, 20, (15, 25)) == "ERR_MEETING_STONE_MUST_BE_LEADER" &&
              Join(4, true, false, 20, (15, 25)) == "ERR_MEETING_STONE_GROUP_FULL" &&
              Join(0, false, false, 30, (15, 25)) == "ERR_MEETING_STONE_INVALID_LEVEL" &&
              Join(0, false, false, 30, null) is null &&
              Join(2, true, true, 20, (15, 25)) == "ERR_MEETING_STONE_NO_RAID_GROUP",
            "who may use a meeting stone");
        Check(MeetingStoneLaw.LeaveRefusal(0, false) is null && MeetingStoneLaw.LeaveRefusal(2, true) is null &&
              MeetingStoneLaw.LeaveRefusal(2, false) is not null, "who may leave the queue");

        Check(MeetingStoneLaw.StatusLine(1, 0, 24) is { Key: "ERR_MEETING_STONE_IN_QUEUE_S", NamedArea: 24 } &&
              MeetingStoneLaw.StatusLine(1, 24, 24) is null &&
              MeetingStoneLaw.StatusLine(0, 24, 0) is { Key: "ERR_MEETING_STONE_LEFT_QUEUE_S", NamedArea: 24 } &&
              MeetingStoneLaw.StatusLine(0, 0, 0) is null &&
              MeetingStoneLaw.StatusLine(5, 24, 24) is null, "meeting stone status lines");
        Check(MeetingStoneLaw.JoinFailed(1)?.Key == "ERR_MEETING_STONE_MUST_BE_LEADER" &&
              MeetingStoneLaw.JoinFailed(2)?.Key == "ERR_MEETING_STONE_GROUP_FULL" &&
              MeetingStoneLaw.JoinFailed(3)?.Key == "ERR_MEETING_STONE_NO_RAID_GROUP" &&
              MeetingStoneLaw.JoinFailed(9) is null, "meeting stone refusal lines");

        // A stone cannot be used again while its own dungeon is the one queued for.
        Check(WorldCursorUiLaw.HighlightableGameObject(23, 0, 0, null, false, meetingStoneQueued: false) &&
              !WorldCursorUiLaw.HighlightableGameObject(23, 0, 0, null, false, meetingStoneQueued: true),
            "meeting stone highlight");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
