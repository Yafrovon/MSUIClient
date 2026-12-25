using System.Numerics;
using LogicalRect = MSUIClient.Engine.UI.FriendsFrameUiLaw.LogicalRect;

namespace MSUIClient.Engine.UI;

/// <summary>What stops a group member from being ready, as far as the client can see.</summary>
public enum RaidReadyProblem { None, Offline, Dead, Ghost, Elsewhere, Unknown }

public enum RaidDropKind { None, Move, Swap }

/// <summary>What a drag in the raid window ends in: a move to a group or a swap with a seat.</summary>
public readonly record struct RaidDrop(RaidDropKind Kind, byte Group, int Seat);

/// <summary>One pull-out's filter: a raid group (0..7) or a class id.</summary>
public readonly record struct RaidPulloutKey(bool ByClass, byte Value)
{
    public bool Shows(byte group, byte classId) => ByClass ? classId == Value : group == Value;
}

/// <summary>
/// The Raid tab of the social window (RaidFrame.xml, Blizzard_RaidUI): where its controls sit, which
/// seat a member takes, what a drag means, who may do what, and the pull-out columns. Also the ready
/// check's verdict on the player's own bots, who never answer one themselves.
/// </summary>
public static class RaidFrameUiLaw
{
    public const int GroupCount = 8;
    public const int SlotsPerGroup = 5;
    public const int SeatCount = GroupCount * SlotsPerGroup;
    /// <summary>Levels, deaths and auras are re-read this often, not every frame.</summary>
    public const double RefreshSeconds = .25;
    public const float DragThreshold = 4;

    public const string GroupOutlinePath = @"Interface\RaidFrame\UI-RaidFrame-GroupOutline";
    public const string GroupButtonPath = @"Interface\RaidFrame\UI-RaidFrame-GroupButton";
    public static readonly Vector2 GroupOutlineUv = new(.6640625f, .625f);
    public static readonly Vector2 SeatUv = new(.640625f, .4375f);
    public static readonly Vector2 SeatHighlightUvMin = new(0, .46875f);
    public static readonly Vector2 SeatHighlightUvMax = new(.640625f, .90625f);

    public static readonly Vector2 DescriptionOrigin = new(29, 85);
    public const float DescriptionWidth = 300;
    public static readonly LogicalRect Convert = new(72, 37, 115, 21);
    public static readonly LogicalRect AddMember = new(71, 37, 90, 21);
    public static readonly LogicalRect ReadyCheck = new(163, 37, 90, 21);

    /// <summary>Raid Info sits right of Ready Check for the leader, right of Convert otherwise.</summary>
    public static LogicalRect RaidInfo(bool readyCheckShown) =>
        new(readyCheckShown ? 255 : 252, 37, 90, 21);

    // Button columns inside one seat.
    public const float RankX = 1;
    public const float NameX = 21, NameWidth = 60;
    public const float LevelCenterX = 97;
    public const float ClassX = 110, ClassWidth = 46;

    public static LogicalRect Group(int group) =>
        new(16 + group % 2 * 165, 70 + group / 2 * 94, 162, 80);

    public static LogicalRect GroupLabel(int group)
    {
        LogicalRect box = Group(group);
        return new(box.X + 3, box.Y - 14, 156, 14);
    }

    public static LogicalRect Seat(int seat)
    {
        LogicalRect box = Group(seat / SlotsPerGroup);
        return new(box.X + 3, box.Y + 3 + seat % SlotsPerGroup * 15, 156, 14);
    }

    /// <summary>The seat under a point of the frame, or -1.</summary>
    public static int SeatAt(Vector2 point)
    {
        for (int seat = 0; seat < SeatCount; seat++)
        {
            LogicalRect box = Seat(seat);
            if (point.X >= box.X && point.X < box.Right && point.Y >= box.Y && point.Y < box.Bottom)
                return seat;
        }
        return -1;
    }

    /// <summary>The next free seat of a group, or -1 when the group is full or does not exist.
    /// <paramref name="taken"/> counts each group's members so far.</summary>
    public static int TakeSeat(byte group, Span<byte> taken) =>
        group >= GroupCount || taken[group] >= SlotsPerGroup ? -1
            : group * SlotsPerGroup + taken[group]++;

    /// <summary>Another group's occupied seat swaps, its empty seat moves, the own group does
    /// nothing.</summary>
    public static RaidDrop Drop(int fromSeat, int toSeat, bool occupied)
    {
        if (fromSeat < 0 || toSeat < 0 || fromSeat / SlotsPerGroup == toSeat / SlotsPerGroup)
            return default;
        byte group = (byte)(toSeat / SlotsPerGroup);
        return occupied ? new(RaidDropKind.Swap, group, toSeat) : new(RaidDropKind.Move, group, -1);
    }

    // ── Rights ───────────────────────────────────────────────────────────────────────────────

    /// <summary>The 1.12 window lets only the leader drag members.</summary>
    public static bool CanMoveMembers(bool inRaid, bool leader) => inRaid && leader;

    public static bool CanAddMembers(bool leader, bool assistant) => leader || assistant;

    public static bool CanConvert(bool inRaid, bool leader, int others) =>
        !inRaid && leader && others > 0;

    // ── Pull-outs ────────────────────────────────────────────────────────────────────────────

    public const string PulloutFramePath = @"Interface\RaidFrame\UI-RaidFrame-HealthBar";
    public const string PulloutBarPath = @"Interface\TargetingFrame\UI-StatusBar";
    public const float PulloutWidth = 72;
    public const float PulloutLabelHeight = 13;
    public const float PulloutStep = 33;
    public const int PulloutAuras = 4;
    public static readonly Vector4 PulloutFill = new(.09f, .09f, .19f, .7f);
    public static readonly Vector4 PulloutEdge = new(.5f, .5f, .5f, .7f);

    public static float PulloutHeight(int members) => members * PulloutStep + 14;

    /// <summary>One member's 57x25 button inside the pull-out.</summary>
    public static LogicalRect PulloutButton(int index) => new(8.5f, 10 + index * PulloutStep, 57, 25);

    // Relative to the member button.
    public static readonly LogicalRect PulloutFrameArt = new(0, 9, 64, 16);
    public static readonly LogicalRect PulloutName = new(2, -3, 52, 12);
    public static readonly LogicalRect PulloutHealth = new(3, 11, 51, 4);
    public static readonly LogicalRect PulloutPower = new(3, 18, 51, 4);

    /// <summary>The four small buffs or debuffs in a square right of the button.</summary>
    public static LogicalRect PulloutAura(int index) =>
        new(63 + index % 2 * 13, 1 + index / 2 * 13, 12, 12);

    /// <summary>Keeps a pull-out, with the name above it, on the screen.</summary>
    public static Vector2 ClampPullout(Vector2 origin, float height, Vector2 screen) => new(
        Math.Clamp(origin.X, 0, MathF.Max(0, screen.X - PulloutWidth)),
        Math.Clamp(origin.Y, PulloutLabelHeight, MathF.Max(PulloutLabelHeight, screen.Y - height)));

    /// <summary>
    /// A member out of sight. The group list alone says who is online; for life and death the later
    /// member report wins, because the list is sent only when the group changes.
    /// </summary>
    public static (bool Online, bool Dead, bool Ghost) FarState(byte rosterStatus, byte? reported)
    {
        byte life = reported ?? rosterStatus;
        return (PartyFrameUiLaw.Has(rosterStatus, PartyFrameUiLaw.Online),
            PartyFrameUiLaw.Has(life, PartyFrameUiLaw.Dead),
            PartyFrameUiLaw.Has(life, PartyFrameUiLaw.Ghost));
    }

    // ── Ready check ──────────────────────────────────────────────────────────────────────────

    /// <summary>How long the result waits, so that the state asked for at the start has arrived.</summary>
    public const double ReadySettleSeconds = 2;

    /// <summary>
    /// A bot never answers, so it counts as ready only when nothing known speaks against it.
    /// <paramref name="nearby"/>: its body is in sight, so its place needs no zone.
    /// <paramref name="zone"/> is null when the server has not said; <paramref name="here"/> is 0
    /// when the own zone is not known.
    /// </summary>
    public static RaidReadyProblem JudgeBot(bool online, bool dead, bool ghost, bool nearby,
        uint? zone, uint here)
    {
        if (!online) return RaidReadyProblem.Offline;
        if (ghost) return RaidReadyProblem.Ghost;
        if (dead) return RaidReadyProblem.Dead;
        if (nearby) return RaidReadyProblem.None;
        if (zone is not { } where) return RaidReadyProblem.Unknown;
        return here != 0 && where != 0 && where != here
            ? RaidReadyProblem.Elsewhere : RaidReadyProblem.None;
    }

    public static string ProblemText(RaidReadyProblem problem, string zone) => problem switch
    {
        RaidReadyProblem.Offline => "offline",
        RaidReadyProblem.Dead => "dead",
        RaidReadyProblem.Ghost => "a ghost",
        RaidReadyProblem.Elsewhere => zone.Length > 0 ? $"in {zone}" : "in another zone",
        RaidReadyProblem.Unknown => "state unknown",
        _ => "",
    };

    /// <summary>
    /// The result lines: the members with a known problem, then the players who did not answer. The
    /// stock all-clear appears only when there is neither.
    /// </summary>
    public static List<string> ReadyResult(IReadOnlyList<(string Name, string Problem)> problems,
        IReadOnlyList<string> silent, ChatNoticeLaw.Strings strings)
    {
        var lines = new List<string>(2);
        if (problems.Count > 0)
            lines.Add("Not ready: " + string.Join(", ",
                problems.Select(row => $"{row.Name} ({row.Problem})")));
        string[] unheard = silent.Where(name => problems.All(row => row.Name != name)).ToArray();
        if (unheard.Length > 0)
            lines.Add(ChatNoticeLaw.Printf(strings("RAID_MEMBERS_AFK", "No answer from: %s"),
                string.Join(", ", unheard)));
        if (lines.Count == 0)
            lines.Add(strings("READY_CHECK_NO_AFK", "Everyone answered the ready check."));
        return lines;
    }
}
