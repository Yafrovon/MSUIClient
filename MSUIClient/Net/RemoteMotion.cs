using System.Numerics;

namespace MSUIClient.Net;

// How a body that another client moves (a real player, or a bot another human drives) is shown
// between its movement packets. The packets carry flags and a pose; the sender reports again only
// on a change or every half second. So the body is walked on from its last packet with its own
// flags and speeds, and each packet is played at its place on the sender's timeline instead of
// whenever the network delivered it. The rules follow the 1.12 client as Benilla documents them
// (net/motion/relay.rs, remote.rs). Bodies the server drives use splines and never come here.

/// <summary>
/// When a relayed move is due on our clock. VMaNGOS writes its own millisecond clock into every
/// relayed packet, so the gaps between stamps are the sender's real cadence and the difference to our
/// arrival times is network and batching jitter.
/// </summary>
public sealed class RemoteMoveClock
{
    private const long EarliestMs = -500, LatestMs = 1000;
    private const long ForeignMs = 5000;   // stamps and arrivals this far apart are not one timeline
    private const int Window = 32;

    private readonly long[] _lateness = new long[Window];
    private int _next;
    private long _bufferMs = 50;
    private bool _started;
    private uint _lastStamp;
    private long _lastDueMs;

    public RemoteMoveClock()
    {
        for (int i = 0; i < Window; i++) _lateness[i] = i < Window / 2 ? -50 : 50;
    }

    /// <summary>Forget the timeline (a teleport or a fresh sighting); the jitter history is kept.</summary>
    public void Restart() => _started = false;

    /// <summary>
    /// The local time at which this packet applies. At or before <paramref name="nowMs"/>: apply it now
    /// and walk the body on by the difference. <paramref name="standing"/>: the body is not moving and has
    /// nothing queued, the only moment the timeline may be shifted to the current jitter.
    /// </summary>
    public long Due(uint stamp, long nowMs, bool standing)
    {
        // A stamp from another clock (or a long stall here) says nothing about the cadence: start over.
        if (!_started || Math.Abs(unchecked((int)(stamp - _lastStamp)) - (nowMs - _lastDueMs)) > ForeignMs)
        {
            _started = true;
            _lastStamp = stamp;
            _lastDueMs = nowMs;
        }
        int step = unchecked((int)(stamp - _lastStamp));   // the server clock wraps
        if (step > 0) _lastStamp = stamp;
        else step = 0;

        long arrivalGap = nowMs - _lastDueMs;
        _lateness[_next] = _bufferMs + arrivalGap - step;
        _next = (_next + 1) % Window;

        long lead = step - arrivalGap;
        if (standing)
        {
            long worst = _lateness.Max();
            lead = Math.Clamp(lead + worst - _bufferMs, EarliestMs, LatestMs);
            if (nowMs + lead < _lastDueMs) lead = _lastDueMs - nowMs;
            _bufferMs = worst;
        }
        _lastDueMs = nowMs + Math.Clamp(lead, EarliestMs, LatestMs);
        return _lastDueMs;
    }
}

/// <summary>The relayed state of one observed body. Position and facing live on the entity.</summary>
public sealed class RemoteMotion
{
    /// <summary>Packets that are not due yet, in order.</summary>
    public readonly Queue<(long DueMs, MovementInfo Move)> Pending = new();
    public readonly RemoteMoveClock Clock = new();

    /// <summary>The body's motion comes from relayed packets; false while a spline, the server or we own it.</summary>
    public bool Active { get; private set; }

    /// <summary>Speed the body is walked at, yards per second; 0 while it stands. Picks the gait.</summary>
    public float Speed { get; internal set; }

    /// <summary>The time the shown pose stands for.</summary>
    public long PoseMs { get; internal set; }

    /// <summary>When the last packet applied.</summary>
    public long AppliedMs { get; private set; }

    public void Begin(long atMs)
    {
        Active = true;
        PoseMs = AppliedMs = atMs;
    }

    /// <summary>Another owner takes the body. Queued packets are older than that and are dropped.</summary>
    public void Stop()
    {
        Active = false;
        Speed = 0f;
        Pending.Clear();
    }

    /// <summary>Take a Tactical Freeze out of the timeline.</summary>
    public void RebaseAfterPause(long pausedMs)
    {
        if (pausedMs <= 0) return;
        PoseMs += pausedMs;
        AppliedMs += pausedMs;
        for (int i = Pending.Count; i > 0; i--)
        {
            var (due, move) = Pending.Dequeue();
            Pending.Enqueue((due + pausedMs, move));
        }
    }
}

/// <summary>The arithmetic of walking an observed body on from its flags.</summary>
public static class RemoteMotionLaw
{
    public const uint Travel = (uint)(MovementFlags.Forward | MovementFlags.Backward |
                                      MovementFlags.StrafeLeft | MovementFlags.StrafeRight);
    private const uint Turning = (uint)(MovementFlags.TurnLeft | MovementFlags.TurnRight);
    private const uint UnitFlagStunned = 0x0004_0000;

    /// <summary>
    /// Without a packet for this long the body stands. A moving client reports every 500 ms, so a longer
    /// silence means the server stopped relaying it, and a body that ran on alone would leave the world.
    /// </summary>
    public const long SilenceMs = 1500;

    /// <summary>The most time one frame walks (a long stall is not replayed).</summary>
    public const long LongestStepMs = 500;

    /// <summary>The pose error below which a waiting packet needs no blend (1/36 yard).</summary>
    private const float ReconcileTolerance = 0.0277778f;
    /// <summary>An error past this is a jump of the body, not drift; the packet places it when it is due.</summary>
    private const float ReconcileReach = 10f;

    // [walk, run, run back, swim, swim back, turn rate]
    private static readonly float[] DefaultSpeeds = [2.5f, 7f, 4.5f, 4.722222f, 2.5f, MathF.PI];

    public readonly record struct Pose(Vector3 Position, float Yaw, float Speed);

    private static float SpeedOf(float[]? speeds, MovementSpeedKind kind)
    {
        int i = (int)kind;
        // A snared body can legitimately stand at 0; only a missing table falls back.
        return speeds is { Length: >= 6 } && float.IsFinite(speeds[i]) && speeds[i] >= 0f
            ? speeds[i] : DefaultSpeeds[i];
    }

    /// <summary>The flags that still move or turn the body: a spline, a root or a stun holds it.</summary>
    public static uint Effective(uint flags, uint unitFlags)
    {
        const uint held = (uint)(MovementFlags.Root | MovementFlags.SplineEnabled);
        return (flags & held) != 0 || (unitFlags & UnitFlagStunned) != 0
            ? flags & ~(Travel | Turning) : flags;
    }

    public static float TravelSpeed(uint flags, float[]? speeds)
    {
        bool back = (flags & (uint)MovementFlags.Backward) != 0;
        // Core Unit::GetSpeedForMovementInfo: swim first, then walk mode, then run.
        if ((flags & (uint)MovementFlags.Swimming) != 0)
            return SpeedOf(speeds, back ? MovementSpeedKind.SwimBack : MovementSpeedKind.Swim);
        if ((flags & (uint)MovementFlags.WalkMode) != 0) return SpeedOf(speeds, MovementSpeedKind.Walk);
        return SpeedOf(speeds, back ? MovementSpeedKind.RunBack : MovementSpeedKind.Run);
    }

    /// <summary>Where a body with these flags stands <paramref name="seconds"/> later on open ground.</summary>
    public static Pose Advance(Vector3 position, float yaw, uint flags, float pitch, float[]? speeds, float seconds)
    {
        float turn = 0f;
        if ((flags & (uint)MovementFlags.TurnLeft) != 0) turn += 1f;
        if ((flags & (uint)MovementFlags.TurnRight) != 0) turn -= 1f;
        float swing = turn * SpeedOf(speeds, MovementSpeedKind.TurnRate) * seconds;
        float heading = yaw + swing * 0.5f;   // the chord of the arc walked while turning

        float ahead = 0f, left = 0f;
        if ((flags & (uint)MovementFlags.Forward) != 0) ahead += 1f;
        if ((flags & (uint)MovementFlags.Backward) != 0) ahead -= 1f;
        if ((flags & (uint)MovementFlags.StrafeLeft) != 0) left += 1f;
        if ((flags & (uint)MovementFlags.StrafeRight) != 0) left -= 1f;
        bool swimming = (flags & (uint)MovementFlags.Swimming) != 0;
        float level = swimming ? MathF.Cos(pitch) : 1f, rise = swimming ? MathF.Sin(pitch) : 0f;
        float cos = MathF.Cos(heading), sin = MathF.Sin(heading);
        var direction = new Vector3(ahead * cos * level - left * sin, ahead * sin * level + left * cos, ahead * rise);
        float length = direction.Length();
        if (length < 1e-4f) return new Pose(position, yaw + swing, 0f);
        float speed = TravelSpeed(flags, speeds);
        return new Pose(position + direction * (speed * seconds / length), yaw + swing, speed);
    }

    /// <summary>
    /// The body is about to receive <paramref name="next"/> in <paramref name="remaining"/> seconds. When it
    /// would not arrive where that packet puts it, close the error evenly over the time that is left.
    /// </summary>
    public static Pose TowardNext(Pose now, uint flags, float pitch, float[]? speeds, float seconds,
        float remaining, Vector3 nextPosition, float nextYaw)
    {
        if (remaining <= 0f) return now;
        float share = seconds / (seconds + remaining);
        Pose arriving = Advance(now.Position, now.Yaw, flags, pitch, speeds, remaining);
        Vector3 miss = arriving.Position - nextPosition;
        if ((flags & (uint)MovementFlags.Swimming) == 0) miss.Z = 0f;
        float error = miss.Length();
        Vector3 position = error is < ReconcileTolerance or > ReconcileReach
            ? now.Position : now.Position - miss * share;
        float turn = MathF.IEEERemainder(nextYaw - arriving.Yaw, MathF.Tau);
        return new Pose(position, now.Yaw + turn * share, now.Speed);
    }
}
