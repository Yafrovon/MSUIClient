using System.Numerics;
using MSUIClient.Net;

internal static class MonsterMoveClinicalChecks
{
    public static void Run()
    {
        Vector3 start = new(4, 8, 0), endpoint = new(12, 8, 0);
        CheckLinearPathAsTheCoreWritesIt();
        CheckPathInTwoPackets();

        Vector3 spot = new(4, 18, 3);
        var spotBody = Head(0x88, start, moveType: 2);
        spotBody.WriteVector3(spot);
        AppendEndpointSpline(spotBody, endpoint);
        MonsterMove spotMove = MonsterMoveParser.Parse(spotBody.ToArray()) ??
            throw new InvalidDataException("spot-facing monster move was dropped");
        Check(spotMove.Facing.Kind == MonsterMoveFacingKind.Spot &&
              Near(MonsterMoveFacingLaw.Resolve(spotMove.Facing, start, _ => null),
                  MathF.PI / 2f),
            "moveType 2 spot-facing law drift");

        var targetBody = Head(0x99, start, moveType: 3);
        targetBody.WriteU64(0x1234);
        AppendEndpointSpline(targetBody, endpoint);
        MonsterMove targetMove = MonsterMoveParser.Parse(targetBody.ToArray()) ??
            throw new InvalidDataException("target-facing monster move was dropped");
        float? targetFacing = MonsterMoveFacingLaw.Resolve(targetMove.Facing, start,
            guid => guid == 0x1234 ? new Vector3(14, 8, 9) : null);
        Check(targetMove.Facing.TargetGuid == 0x1234 && Near(targetFacing, 0),
            "moveType 3 target-facing law drift");

        var entities = new EntityStore();
        var mover = new WorldEntity { Guid = 0x99, Type = ObjectTypeId.Unit, Position = start };
        var target = new WorldEntity
            { Guid = 0x1234, Type = ObjectTypeId.Player, Position = new Vector3(4, 18, 0) };
        entities.AddSynthetic(mover);
        entities.AddSynthetic(target);
        entities.ApplyMonsterMove(targetMove, nowMs: 1);
        // Core MoveSpline::ComputePosition uses path direction until splineflags.done.
        entities.TickSplines(251);
        Check(Near(mover.Orientation, 0), "moving spline must face its travel direction");
        target.Position = new Vector3(12, 18, 0);
        entities.TickSplines(501);
        Check(mover.Position == endpoint && Near(mover.Orientation, MathF.PI / 2f),
            "arrival must resolve final facing against the target's current position");

        CheckCreateTimeSplineResume();
        CheckUpdateObjectTransportSurfaces();
    }

    private static void CheckUpdateObjectTransportSurfaces()
    {
        const ulong riderGuid = 0xAA;
        const ulong transportGuid = 0x1FC000000002B074;
        const ulong goGuid = 0xF1100000000000BB;
        var writer = new PacketWriter();
        writer.WriteU32(2);
        writer.WriteU8(1); // packet contains transport-related create data

        writer.WriteU8((byte)UpdateKind.CreateObject);
        writer.WritePackedGuid(riderGuid);
        writer.WriteU8((byte)ObjectTypeId.Unit);
        writer.WriteU8(0x20); // UPDATE_FLAG_LIVING
        writer.WriteU32((uint)MovementFlags.OnTransport);
        writer.WriteU32(123);
        writer.WriteVector3(new Vector3(100f, 200f, 5f));
        writer.WriteF32(1f);
        writer.WriteU64(transportGuid);
        writer.WriteVector3(new Vector3(2f, 3f, 0.5f));
        writer.WriteF32(0.25f);
        writer.WriteF32(0f); // LIVING fall time is f32 in UPDATE_OBJECT
        foreach (float speed in new[] { 2.5f, 7f, 4.5f, 4.7222223f, 2.5f, MathF.PI })
            writer.WriteF32(speed);
        writer.WriteU8(0); // empty descriptor mask

        writer.WriteU8((byte)UpdateKind.CreateObject2);
        writer.WritePackedGuid(goGuid);
        writer.WriteU8((byte)ObjectTypeId.GameObject);
        writer.WriteU8(0x42); // UPDATE_FLAG_HAS_POSITION | UPDATE_FLAG_TRANSPORT
        writer.WriteVector3(new Vector3(-10f, 20f, 7f));
        writer.WriteF32(0.75f);
        writer.WriteU32(456_789); // path-domain cycle anchor
        writer.WriteU8(0); // empty descriptor mask

        ObjectUpdateBuffer updates = UpdateObjectParser.Parse(writer.ToArray());
        TransportPose wanted = new(transportGuid, new Vector3(2f, 3f, 0.5f), 0.25f);
        Check(updates.Count == 2 && updates[0].Movement?.Transport == wanted &&
              updates[0].Movement?.Speeds is { Length: 6 } speeds && speeds[0] == 2.5f &&
              updates[1].Movement?.TransportProgress == 456_789,
            "UPDATE_OBJECT transport rider tail or GO path-progress surface/alignment drift");

        var store = new EntityStore();
        store.Apply(updates[0], nowMs: 9_000);
        store.Apply(updates[1], nowMs: 9_001);
        Check(store.TryGet(riderGuid, out WorldEntity rider) && rider.Transport == wanted &&
              store.TryGet(goGuid, out WorldEntity transport) &&
              transport.TransportProgress == 456_789 &&
              transport.TransportProgressReceivedMs == 9_001,
            "transport rider/local clock fields did not reach the entity layer");

        var relay = new MovementInfo
        {
            Flags = (uint)MovementFlags.OnTransport,
            Position = new Vector3(101f, 201f, 5f),
            Orientation = 1.1f,
            Transport = new TransportPose(transportGuid, new Vector3(4f, 5f, 0.5f), 0.5f),
        };
        rider.Type = ObjectTypeId.Player; // exercise the observed-player relay arm
        store.ApplyRemotePlayerMove(riderGuid, relay, 9_100);
        Check(rider.Transport == relay.Transport,
            "MSG_MOVE observer relay discarded its rider-local transport frame");
    }

    private static void CheckCreateTimeSplineResume()
    {
        const ulong guid = 0xF130000012340001;
        var writer = new PacketWriter();
        writer.WriteU32(1);                         // update count
        writer.WriteU8(0);                          // packet has_transport
        writer.WriteU8((byte)UpdateKind.CreateObject2);
        writer.WritePackedGuid(guid);
        writer.WriteU8((byte)ObjectTypeId.Unit);
        writer.WriteU8(0x20);                       // UPDATE_FLAG_LIVING
        writer.WriteU32((uint)MovementFlags.SplineEnabled);
        writer.WriteU32(123);                       // movement timestamp
        writer.WriteVector3(new Vector3(5, 0, 0));  // server's current create pose
        writer.WriteF32(0);
        writer.WriteF32(0);                         // fall time
        for (int i = 0; i < 6; i++) writer.WriteF32(i + 1);
        writer.WriteU32(0);                         // non-cyclic linear ground path
        writer.WriteU32(250);                       // already ridden
        writer.WriteU32(1_000);                     // whole duration
        writer.WriteU32(77);                        // spline id
        writer.WriteU32(5);                         // raw control count
        writer.WriteVector3(new Vector3(-10, 0, 0)); // phantom head
        writer.WriteVector3(new Vector3(0, 0, 0));
        writer.WriteVector3(new Vector3(10, 0, 0));
        writer.WriteVector3(new Vector3(20, 0, 0));
        writer.WriteVector3(new Vector3(20, 0, 0)); // virtual tail
        writer.WriteVector3(new Vector3(20, 0, 0)); // duplicated final destination
        writer.WriteU8(0);                          // empty create-field mask

        ObjectUpdateBuffer updates = UpdateObjectParser.Parse(writer.ToArray());
        Check(updates.Count == 1 && updates[0].Movement?.Spline is { } parsed &&
              parsed.Path.SequenceEqual(new[]
              {
                  new Vector3(0, 0, 0), new Vector3(10, 0, 0), new Vector3(20, 0, 0)
              }) && parsed.Id == 77 && parsed.TimePassedMs == 250 &&
              parsed.DurationMs == 1_000 && !parsed.Flying && !parsed.Cyclic,
            "create spline parse did not trim phantom controls or retain timing/flags");

        var store = new EntityStore();
        store.Apply(updates[0], nowMs: 5_000);
        Check(store.TryGet(guid, out WorldEntity entity) && entity.Spline is { } resumed &&
              resumed.Id == 77 && !resumed.Flying && !resumed.Cyclic,
            "create-time live spline did not reach the entity layer");
        store.TickSplines(5_000);
        Check(MathF.Abs(entity.Position.X - 5f) < .001f,
            "create-time spline did not resume at time_passed/duration");
        store.TickSplines(5_500);
        Check(MathF.Abs(entity.Position.X - 15f) < .001f && entity.IsMoving,
            "resumed create-time spline did not continue from the server-authored fraction");
        store.TickSplines(5_750);
        Check(MathF.Abs(entity.Position.X - 20f) < .001f && !entity.IsMoving,
            "resumed create-time spline did not finish at the endpoint");

        CreatureSpline? finished = CreatureSpline.Resume(
            new CreateSpline([Vector3.Zero, Vector3.One], 9, 1_000, 1_000, false, false),
            nowMs: 5_000);
        CreatureSpline? flying = CreatureSpline.Resume(
            new CreateSpline([Vector3.Zero, Vector3.One], 10, 0, 1_000, true, false),
            nowMs: 5_000);
        Check(finished is null && flying is { Flying: true, Id: 10 },
            "a create pose at or beyond spline duration must remain authoritative and stationary");
        CreatureSpline? cyclic = CreatureSpline.Resume(
            new CreateSpline([Vector3.Zero, new Vector3(10, 0, 0), new Vector3(20, 0, 0)],
                11, 250, 1_000, false, true), nowMs: 5_000);
        Check(cyclic is not null && cyclic.Sample(5_750, out Vector3 lapStart, out _) &&
              lapStart == Vector3.Zero && cyclic.Sample(6_250, out Vector3 nextLap, out _) &&
              nextLap == new Vector3(20, 0, 0),
            "cyclic create spline must close its path and continue across duration boundaries");
    }

    /// <summary>
    /// PacketBuilder::WriteLinearPath: count = corners after the start, the destination, then for every corner
    /// before it the packed (destination - corner). One corner carries no offset, two corners carry one.
    /// </summary>
    private static byte[] CorePacket(ulong guid, uint splineId, uint duration, Vector3[] realPath, int first, int last)
    {
        var writer = new PacketWriter();
        writer.WritePackedGuid(guid);
        writer.WriteVector3(realPath[0]);
        writer.WriteU32(splineId);
        writer.WriteU8(0);
        writer.WriteU32(0x100);
        writer.WriteU32(duration);
        writer.WriteU32((uint)(last - first + 1));
        writer.WriteVector3(realPath[last]);
        for (int i = first; i < last; i++)
        {
            Vector3 offset = realPath[last] - realPath[i];
            uint packed = ((uint)(int)(offset.X * 4f) & 0x7FF) | (((uint)(int)(offset.Y * 4f) & 0x7FF) << 11) |
                (((uint)(int)(offset.Z * 4f) & 0x3FF) << 22);
            writer.WriteU32(packed);
        }
        return writer.ToArray();
    }

    private static void CheckLinearPathAsTheCoreWritesIt()
    {
        Vector3[] walk = [new(4, 8, 0), new(4, 18, 1), new(14, 18, 2), new(14, -8, 0.5f), new(30, -8, 0)];
        for (int corners = 1; corners < walk.Length; corners++)
        {
            Vector3[] path = walk[..(corners + 1)];
            MonsterMove move = MonsterMoveParser.Parse(CorePacket(0x77, 7, 1_000, path, 1, corners)) ??
                throw new InvalidDataException($"a path with {corners} corner(s) was dropped");
            Check(move.Points.SequenceEqual(path) && move.DurationMs == 1_000,
                $"a path with {corners} corner(s) came out as [{string.Join(' ', move.Points)}]");
        }
    }

    /// <summary>A path over MaxPointsPerPacket comes in parts, each starting again at the path's origin.</summary>
    private static void CheckPathInTwoPackets()
    {
        Vector3[] path = [new(0, 0, 0), new(10, 0, 0), new(20, 0, 0), new(30, 0, 0), new(40, 0, 0)];
        var store = new EntityStore();
        var walker = new WorldEntity { Guid = 0x77, Type = ObjectTypeId.Unit };
        store.AddSynthetic(walker);
        store.ApplyMonsterMove(MonsterMoveParser.Parse(CorePacket(0x77, 7, 2_000, path, 1, 2))!, 0);
        store.TickSplines(1_500);
        Check(walker.Position == new Vector3(15, 0, 0), "first part of a long path drifted");
        store.ApplyMonsterMove(MonsterMoveParser.Parse(CorePacket(0x77, 7, 2_500, path, 3, 4))!, 1_500);
        store.TickSplines(1_500);
        Check(walker.Position == new Vector3(15, 0, 0), "the second part threw the unit back to the path's origin");
        store.TickSplines(2_750);
        Check(Vector3.Distance(walker.Position, new Vector3(27.5f, 0, 0)) < .01f, "the joined path lost its pace");
        store.TickSplines(4_000);
        Check(walker.Position == new Vector3(40, 0, 0) && walker.Spline is null, "the joined path has the wrong end");
        // Another id is a new path, from its own start.
        store.ApplyMonsterMove(MonsterMoveParser.Parse(CorePacket(0x77, 8, 1_000, path, 1, 2))!, 5_000);
        store.TickSplines(5_000);
        Check(walker.Position == Vector3.Zero, "a new path was joined to the old one");
        // A unit that came into view mid-walk already has every corner; the later part adds none.
        walker.Spline = CreatureSpline.Resume(new CreateSpline(path, 9, 1_000, 4_000, false, false), 6_000);
        store.ApplyMonsterMove(MonsterMoveParser.Parse(CorePacket(0x77, 9, 2_500, path, 3, 4))!, 6_500);
        store.TickSplines(8_000);
        Check(walker.Position == new Vector3(30, 0, 0), "a path known whole was lengthened by its second part");
    }

    private static PacketWriter Head(ulong guid, Vector3 start, byte moveType)
    {
        var writer = new PacketWriter();
        writer.WritePackedGuid(guid);
        writer.WriteVector3(start);
        writer.WriteU32(7);
        writer.WriteU8(moveType);
        return writer;
    }

    private static void AppendEndpointSpline(PacketWriter writer, Vector3 endpoint)
    {
        writer.WriteU32(0);
        writer.WriteU32(500);
        writer.WriteU32(1);
        writer.WriteVector3(endpoint);
    }

    private static bool Near(float? actual, float expected) =>
        actual is { } value && MathF.Abs(value - expected) < .0001f;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
