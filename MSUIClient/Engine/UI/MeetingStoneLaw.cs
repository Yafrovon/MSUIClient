using System.Numerics;

namespace MSUIClient.Engine.UI;

/// <summary>
/// Meeting stones: a right click puts the character, or the party it leads, in the queue of the
/// stone's dungeon. The queue is the server's; the client keeps the area it was last told.
/// </summary>
public static class MeetingStoneLaw
{
    public const uint ObjectType = 23;
    public const string PopupType = "CONFIRM_LEAVE_QUEUE";
    public const string Icon = @"Interface\Icons\INV_Misc_Rune_06";
    /// <summary>MiniMapMeetingStoneFrame: 23 right of and 65 below the map's top right corner,
    /// seated like the mail icon next to it.</summary>
    public static readonly Vector2 IconOffset = new(168, 87);
    /// <summary>Four others and the player are a full party.</summary>
    public const int FullPartyOthers = 4;

    public static readonly StaticPopupCoordinatorLaw.Definition LeaveDefinition = new(
        PopupType, HideOnEscape: true, HasAccept: true, HasCancel: true);

    public readonly record struct Line(string Key, string Fallback, bool Error = false,
        uint NamedArea = 0);

    /// <summary>Why a click on the stone does not ask to join, or null when it does. Levels are
    /// null while the stone's record is on its way; the server then decides alone.</summary>
    public static Line? JoinRefusal(int partyOthers, bool leader, bool raid, uint level,
        (int Min, int Max)? levels)
    {
        if (partyOthers > 0 && !leader)
            return new("ERR_MEETING_STONE_MUST_BE_LEADER", "Only the party leader can use a meeting stone.", true);
        if (partyOthers >= FullPartyOthers)
            return new("ERR_MEETING_STONE_GROUP_FULL", "Your group is full.", true);
        if (levels is { } range && (level < range.Min || level > range.Max))
            return new("ERR_MEETING_STONE_INVALID_LEVEL", "Your level does not fit this meeting stone.", true);
        if (raid)
            return new("ERR_MEETING_STONE_NO_RAID_GROUP", "Raid groups cannot use a meeting stone.", true);
        return null;
    }

    /// <summary>A member of a queued party cannot take it out of the queue.</summary>
    public static Line? LeaveRefusal(int partyOthers, bool leader) => partyOthers > 0 && !leader
        ? new("ERR_MEETING_STONE_NOT_LEADER", "Only the party leader can leave the queue.", true)
        : null;

    /// <summary>
    /// SMSG_MEETINGSTONE_SETQUEUE. Leaving names the area we were queued for, because the packet
    /// then carries none; being told again of the area we already know says nothing.
    /// </summary>
    public static Line? StatusLine(byte status, uint oldArea, uint newArea) => status switch
    {
        0 => oldArea == 0 ? null
            : new("ERR_MEETING_STONE_LEFT_QUEUE_S", "You left the queue for %s.", NamedArea: oldArea),
        1 => newArea == oldArea || newArea == 0 ? null
            : new("ERR_MEETING_STONE_IN_QUEUE_S", "You joined the queue for %s.", NamedArea: newArea),
        2 => new("ERR_MEETING_STONE_OTHER_MEMBER_LEFT", "A member left. Still looking for a party."),
        3 => new("ERR_MEETING_STONE_PARTY_KICKED_FROM_QUEUE", "The party left the queue because a member was removed."),
        4 => new("ERR_MEETING_STONE_MEMBER_STILL_IN_QUEUE", "Looking for a new party."),
        _ => null,
    };

    /// <summary>SMSG_MEETINGSTONE_JOINFAILED.</summary>
    public static Line? JoinFailed(byte reason) => reason switch
    {
        1 => JoinRefusal(1, false, false, 0, null),
        2 => JoinRefusal(FullPartyOthers, true, false, 0, null),
        3 => JoinRefusal(0, true, true, 0, null),
        _ => null,
    };
}
