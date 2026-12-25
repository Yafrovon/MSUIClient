using System.Numerics;
using MSUIClient.World.Units;

namespace MSUIClient.Net;

// Unit motion that is not on the wire: another player's steps between packets (RemoteMotion.cs)
// and the ground under a server path (UnitGroundLaw.cs).
public sealed partial class EntityStore
{
    /// <summary>Ground, water and walls of the loaded world; null keeps every height as the server sent it.</summary>
    public IUnitGround? Ground { get; set; }

    /// <summary>Where the player looks. Units far from here are not measured against the ground.</summary>
    public Vector3 Viewer { get; set; }

    /// <summary>The body this client's controller moves, or 0. Nothing here may move it as well.</summary>
    public ulong LocallyDriven { get; set; }

    /// <summary>The logged-in character. An out-of-range list never removes it; a driven bot may truly leave.</summary>
    public ulong SessionGuid { get; set; }

    private bool _selfFlagMismatchLogged;

    private void NoteSelfFlag(ObjectUpdate u)
    {
        if (_selfFlagMismatchLogged || SessionGuid == 0 || u.Guid == SessionGuid || u.Movement?.IsSelf != true) return;
        _selfFlagMismatchLogged = true;
        Console.WriteLine($"[entities] the server marks {u.Guid:X16} as our own body, but we logged in as {SessionGuid:X16}");
    }

    /// <summary>
    /// A relayed MSG_MOVE_* for a body another client moves. It plays at its place on the sender's timeline;
    /// until the next one the body walks on by its own flags (<see cref="TickRemote"/>). Facing always comes
    /// from the sender, never from the direction of travel.
    /// </summary>
    public void ApplyRemotePlayerMove(ulong guid, MovementInfo mi, long nowMs)
    {
        if (TacticalFreezePoseLaw.IsFrozen(guid) ||
            !_entities.TryGetValue(guid, out var e) || !e.IsUnit) return;
        if (KeepsServerPath(e, mi)) return;

        RemoteMotion motion = e.Remote ??= new RemoteMotion();
        const uint busy = RemoteMotionLaw.Travel | (uint)(MovementFlags.TurnLeft | MovementFlags.TurnRight |
            MovementFlags.Falling | MovementFlags.FallingFar);
        bool standing = motion.Pending.Count == 0 && (!motion.Active || (e.MoveFlags & busy) == 0);
        long due = motion.Clock.Due(mi.Timestamp, nowMs, standing);
        if (due > nowMs)
        {
            motion.Pending.Enqueue((due, mi));
            return;
        }
        while (motion.Pending.TryDequeue(out var earlier)) PlayRemoteMove(e, motion, earlier.Move, earlier.DueMs);
        PlayRemoteMove(e, motion, mi, due);
    }

    /// <summary>
    /// A move that is an edge of its own (a knockback): it applies now, and its stamp may come from another
    /// clock, so the sender's timeline is not touched.
    /// </summary>
    public void ApplyRemoteMoveNow(ulong guid, MovementInfo mi, long nowMs)
    {
        if (TacticalFreezePoseLaw.IsFrozen(guid) ||
            !_entities.TryGetValue(guid, out var e) || !e.IsUnit) return;
        RemoteMotion motion = e.Remote ??= new RemoteMotion();
        motion.Pending.Clear();
        PlayRemoteMove(e, motion, mi, nowMs);
    }

    /// <summary>
    /// The core also sends MSG_MOVE_* (a bot's new facing) while its own path carries the unit, and says so with
    /// SplineEnabled. The path goes on; without the flag the packet ends it.
    /// </summary>
    private static bool KeepsServerPath(WorldEntity e, MovementInfo mi)
    {
        if (e.Spline is not { Id: not 0 } || (mi.Flags & (uint)MovementFlags.SplineEnabled) == 0) return false;
        e.MoveFlags = mi.Flags;
        return true;
    }

    private static void PlayRemoteMove(WorldEntity e, RemoteMotion motion, MovementInfo mi, long atMs)
    {
        if (KeepsServerPath(e, mi)) return;
        e.Spline = null;
        e.AirborneMotion = null;
        e.FacingFromSpline = false;
        e.MoveFlags = mi.Flags;
        e.Transport = mi.Transport;   // the full rider-local frame follows every ON_TRANSPORT relay
        e.MovementPitch = mi.Pitch;
        e.MovementJump = mi.Jump;
        e.Position = mi.Position;
        // A bot that ended a path here reports the server's height; it stays on the ground it was put on.
        if (e.Footing is { } footing && mi.Transport is null && LevelYards(footing.Position, mi.Position) < .1f &&
            MathF.Abs(footing.Position.Z - mi.Position.Z) < UnitGroundLaw.CornerSlack)
            e.Position.Z = footing.Position.Z;
        else e.Footing = null;
        e.Orientation = mi.Orientation;
        if (e.IsDead) { motion.Stop(); return; }
        if ((mi.Flags & (uint)MovementFlags.Falling) != 0 && mi.Jump is not null && mi.Transport is null)
            e.AirborneMotion = new ObservedJump(mi, atMs);
        motion.Begin(atMs);
        uint flags = RemoteMotionLaw.Effective(mi.Flags, e.Fields.UnitFlags);
        motion.Speed = (flags & RemoteMotionLaw.Travel) == 0 ? 0f : RemoteMotionLaw.TravelSpeed(flags, e.Speeds);
    }

    /// <summary>A player who comes into view while running has no packet yet: walk on from the create block.</summary>
    private static void BeginSightedMotion(WorldEntity e, long nowMs)
    {
        if (!e.IsPlayer || e.IsDead || e.Spline is not null ||
            (e.MoveFlags & RemoteMotionLaw.Travel) == 0) return;
        (e.Remote ??= new RemoteMotion()).Begin(nowMs);
        e.FacingFromSpline = false;
    }

    /// <summary>One frame of a relayed body. False: a spline or nothing moves it.</summary>
    private bool TickRemote(WorldEntity e, long nowMs)
    {
        if (e.Remote is not { } motion) return false;
        if (e.Guid == LocallyDriven) { motion.Stop(); return false; }
        while (motion.Pending.TryPeek(out var due) && due.DueMs <= nowMs)
        {
            motion.Pending.Dequeue();
            PlayRemoteMove(e, motion, due.Move, due.DueMs);
        }
        if (!motion.Active) return false;

        float seconds = Math.Clamp(nowMs - motion.PoseMs, 0, RemoteMotionLaw.LongestStepMs) / 1000f;
        motion.PoseMs = nowMs;
        if (e.AirborneMotion is { } airborne)
        {
            motion.Speed = 0f;
            Vector3 from = e.Position;
            e.Position = airborne.Sample(nowMs);
            // The landing packet can be late; the body does not sink through the floor until then.
            if (e.Position.Z < from.Z && NearViewer(e.Position) &&
                Ground?.FloorBetween(e.Position.X, e.Position.Y, from.Z + .1f, e.Position.Z) is { } floor)
                e.Position.Z = floor;
            return true;
        }

        uint flags = RemoteMotionLaw.Effective(e.MoveFlags, e.Fields.UnitFlags);
        if (nowMs - motion.AppliedMs > RemoteMotionLaw.SilenceMs && motion.Pending.Count == 0)
        {
            motion.Speed = 0f;
            return true;
        }

        TransportPose? deck = e.Transport;
        Vector3 start = deck?.Pos ?? e.Position;
        float yaw = deck?.Orientation ?? e.Orientation;
        RemoteMotionLaw.Pose pose = RemoteMotionLaw.Advance(start, yaw, flags, e.MovementPitch, e.Speeds, seconds);
        if (motion.Pending.TryPeek(out var next) && next.Move.Transport?.Guid == deck?.Guid)
            pose = RemoteMotionLaw.TowardNext(pose, flags, e.MovementPitch, e.Speeds, seconds,
                (next.DueMs - nowMs) / 1000f, next.Move.Transport?.Pos ?? next.Move.Position,
                next.Move.Transport?.Orientation ?? next.Move.Orientation);
        motion.Speed = pose.Speed;
        if (deck is { } aboard)
        {
            ApplySplinePose(e, pose.Position, pose.Yaw, aboard.Guid);
            return true;
        }
        e.Orientation = pose.Yaw;
        e.Position = StepOnWorld(e, start, pose.Position);
        return true;
    }

    /// <summary>The walked step against walls, floor and water surface.</summary>
    private Vector3 StepOnWorld(WorldEntity e, Vector3 from, Vector3 to)
    {
        if (Ground is not { } ground || to == from || !NearViewer(from)) return to;
        if ((e.MoveFlags & (uint)MovementFlags.Swimming) != 0)
        {
            // A swimmer at the surface looks up but does not climb out of the water.
            if (to.Z > from.Z && ground.LiquidSurface(from) is { } surface && from.Z > surface - 2f) to.Z = from.Z;
            return to;
        }
        if (!UnitGroundLaw.Walks(e.MoveFlags)) return to;
        to = ground.StepAgainstWalls(from, to);
        to.Z = UnitGroundLaw.AfterStep(ground, from, to, (e.MoveFlags & (uint)MovementFlags.WaterWalking) != 0);
        return to;
    }

    /// <summary>A point of a server path, at the height of the ground there.</summary>
    private Vector3 OnGround(WorldEntity e, CreatureSpline path, Vector3 at)
    {
        if (Ground is null || e.Guid == LocallyDriven || !NearViewer(at) || !UnitGroundLaw.Walks(path, e.MoveFlags))
        {
            e.Footing = null;
            return at;
        }
        float away = LevelYards(at, Viewer);
        if (e.Footing is { } last &&
            LevelYards(last.Position, at) < (away > UnitGroundLaw.NearYards ? UnitGroundLaw.FarStride : .05f))
            return at with { Z = at.Z + last.Offset };
        return Settle(e, at, path.NearestCornerYards());
    }

    /// <summary>The place a stop packet names. Only a unit the ground carried a moment ago is put on it.</summary>
    private Vector3 StoppedOnGround(WorldEntity e, MonsterMove stop)
    {
        if (e.Footing is null || Ground is null || stop.TransportGuid != 0 || !UnitGroundLaw.Walks(e.MoveFlags))
        {
            e.Footing = null;
            return stop.Start;
        }
        return Settle(e, stop.Start, float.PositiveInfinity);
    }

    private Vector3 Settle(WorldEntity e, Vector3 at, float cornerYards)
    {
        at.Z = UnitGroundLaw.Resolve(Ground!, at, e.Footing, cornerYards,
            (e.MoveFlags & (uint)MovementFlags.WaterWalking) != 0, out UnitFooting? footing);
        e.Footing = footing;
        return at;
    }

    private bool NearViewer(Vector3 at) => LevelYards(at, Viewer) <= UnitGroundLaw.FarYards;

    private static float LevelYards(Vector3 a, Vector3 b) =>
        Vector2.Distance(new Vector2(a.X, a.Y), new Vector2(b.X, b.Y));
}
