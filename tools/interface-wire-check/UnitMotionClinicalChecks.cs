using System.Numerics;
using MSUIClient;
using MSUIClient.Net;
using MSUIClient.World.Units;

/// <summary>Bodies between packets: another player's steps, and the ground under a server path.</summary>
internal static class UnitMotionClinicalChecks
{
    private const uint Forward = (uint)MovementFlags.Forward;
    private const ulong Player = 0x50, Creature = 0xF130000012340002;

    public static void Run()
    {
        CheckWalksOnBetweenPackets();
        CheckHeldBodies();
        CheckOwnership();
        CheckTimeline();
        CheckBlendDoesNotRunAhead();
        CheckTurnSwimAndDeck();
        CheckFreeze();
        CheckGroundUnderPaths();
        CheckBridgeCellarAndCrack();
        CheckGroundUnderPlayers();
        CheckSwimModeAndSelf();
        CheckWiring();
    }

    private static (EntityStore Store, WorldEntity Body) Observed(ObjectTypeId type = ObjectTypeId.Player)
    {
        var store = new EntityStore();
        var body = new WorldEntity
        {
            Guid = type == ObjectTypeId.Player ? Player : Creature, Type = type,
            Speeds = [2.5f, 7f, 4.5f, 4.722222f, 2.5f, MathF.PI],
        };
        store.AddSynthetic(body);
        return (store, body);
    }

    private static MovementInfo Move(uint flags, float x, uint stamp, float yaw = 0f) => new()
    {
        Flags = flags, Position = new Vector3(x, 0, 0), Orientation = yaw, Timestamp = stamp,
    };

    private static void CheckWalksOnBetweenPackets()
    {
        var (store, body) = Observed();
        store.ApplyRemotePlayerMove(Player, Move(Forward, 0f, 10_000), 1_000);
        float last = 0f;
        for (long now = 1_016; now <= 1_496; now += 16)
        {
            store.TickSplines(now);
            Check(body.Position.X > last && body.IsMoving && Near(body.MotionSpeed, 7f),
                "a running player must move every frame between two packets");
            last = body.Position.X;
        }
        Check(Near(body.Position.X, 7f * .496f), "a running player is not walked on at its own speed");
        Check(Near(RemoteMotionLaw.TravelSpeed(Forward | (uint)MovementFlags.WalkMode, body.Speeds), 2.5f) &&
              Near(RemoteMotionLaw.TravelSpeed((uint)MovementFlags.Backward, body.Speeds), 4.5f) &&
              Near(RemoteMotionLaw.TravelSpeed(Forward | (uint)MovementFlags.Swimming, body.Speeds), 4.722222f) &&
              Near(RemoteMotionLaw.TravelSpeed(Forward, null), 7f),
            "movement flags pick the wrong speed row");
        // A diagonal is not faster than a straight run.
        Vector3 diagonal = RemoteMotionLaw.Advance(Vector3.Zero, 0f,
            Forward | (uint)MovementFlags.StrafeLeft, 0f, body.Speeds, 1f).Position;
        Check(Near(diagonal.Length(), 7f) && diagonal.Y > 0f, "diagonal movement has the wrong length or side");

        store.ApplyRemotePlayerMove(Player, Move(0, 3.6f, 10_514, 1f), 1_514);
        store.TickSplines(1_530);
        store.TickSplines(1_630);
        Check(Near(body.Position.X, 3.6f) && Near(body.Orientation, 1f) && !body.IsMoving,
            "a stop packet must leave the body exactly where the sender stopped");

        // The server stops relaying a body that left our range: it must not run on for ever.
        (store, body) = Observed();
        store.ApplyRemotePlayerMove(Player, Move(Forward, 0f, 1), 1_000);
        for (long now = 1_016; now < 8_000; now += 16) store.TickSplines(now);
        Check(body.Position.X < 7f * 1.6f && !body.IsMoving, "a silent body ran on without packets");
    }

    private static void CheckHeldBodies()
    {
        foreach (string held in new[] { "root", "stun", "dead" })
        {
            var (store, body) = Observed();
            store.ApplyRemotePlayerMove(Player, Move(Forward, 0f, 1), 1_000);
            if (held == "root")
                store.ApplySplineMovementMode(new SplineMovementModeChange(Player, MovementFlags.Root, true));
            if (held == "stun") body.Fields.SetU32(ObjectFields.UNIT_FLAGS, 0x0004_0000);
            if (held == "dead")
            {
                body.Fields.SetU32(ObjectFields.UNIT_MAXHEALTH, 100);
                body.Fields.SetU32(ObjectFields.UNIT_HEALTH, 0);
            }
            store.TickSplines(1_200);
            Check(body.Position == Vector3.Zero && !body.IsMoving, $"a {held} body was walked on");
        }
    }

    private static void CheckOwnership()
    {
        var (store, body) = Observed();
        store.ApplyRemotePlayerMove(Player, Move(Forward, 0f, 1), 1_000);
        store.LocallyDriven = Player;
        store.TickSplines(1_200);
        Check(body.Position == Vector3.Zero, "the body this client drives was moved by the observer lane");

        // A bot turning on its server path sends a MSG_MOVE with SplineEnabled: the path goes on.
        (store, body) = Observed();
        store.ApplyMonsterMove(Path(Player, 7, 1_000, Vector3.Zero, new Vector3(10, 0, 0)), 1_000);
        store.TickSplines(1_100);
        store.ApplyRemotePlayerMove(Player, Move(Forward | (uint)MovementFlags.SplineEnabled, 1f, 1, 2f), 1_100);
        store.TickSplines(1_500);
        Check(body.Spline is not null && Near(body.Position.X, 5f), "a facing packet ended a bot's server path");
        store.ApplyRemotePlayerMove(Player, Move(0, 5f, 401, 2f), 1_500);
        store.TickSplines(1_600);
        Check(body.Spline is null && Near(body.Position.X, 5f), "a packet without SplineEnabled must end the path");

        // The server takes the body over: what was queued or walking stops.
        store.ApplyRemotePlayerMove(Player, Move(Forward, 5f, 501), 1_600);
        store.ApplyMonsterMove(Path(Player, 8, 1_000, new Vector3(5, 0, 0), new Vector3(5, 10, 0)), 1_700);
        store.TickSplines(2_200);
        Check(Near(body.Position.X, 5f) && Near(body.Position.Y, 5f) && Near(body.MotionSpeed, 10f),
            "a server path must take the body over from relayed movement");
    }

    private static void CheckTimeline()
    {
        // Heartbeats leave the sender every 500 ms; the network delivers them up to 90 ms late.
        var clock = new RemoteMoveClock();
        int[] jitter = [0, 60, 10, 90, 0, 40, 85, 5, 70, 20];
        long previous = 0;
        long worst = 0;
        for (int i = 0; i < jitter.Length; i++)
        {
            long due = clock.Due((uint)(50_000 + i * 500), 1_000 + i * 500 + jitter[i], standing: i == 0);
            if (i > 0) worst = Math.Max(worst, Math.Abs(due - previous - 500));
            previous = due;
        }
        Check(worst == 0, $"packets are not played on the sender's cadence (off by {worst} ms)");

        // MSG_MOVE_TIME_SKIPPED reports a stall of the sender. VMaNGOS stamps relays with its own clock at
        // receipt, so the stall is already in the next stamp. Adding the reported lag would play that packet late.
        clock = new RemoteMoveClock();
        clock.Due(1_000, 1_000, true);
        clock.Due(1_500, 1_500, false);
        const int stall = 800;
        Check(clock.Due(2_000 + stall, 2_000 + stall, false) == 2_000 + stall,
            "a sender stall is already in the server's stamps");
        // A knockback answered with another clock, or a wrapped clock, must not poison the timeline.
        clock.Due(900_000_000, 3_300, false);
        Check(clock.Due(3_300, 3_800, false) == 3_800 && clock.Due(3_800, 4_310, false) == 4_300,
            "a stamp from a foreign clock poisoned the timeline");
        clock = new RemoteMoveClock();
        clock.Due(uint.MaxValue - 99, 1_000, true);
        Check(clock.Due(400, 1_530, false) == 1_500, "the server clock's wrap broke the cadence");
    }

    private static void CheckBlendDoesNotRunAhead()
    {
        var (store, body) = Observed();
        store.ApplyRemotePlayerMove(Player, Move(Forward, 0f, 1_000), 1_000);
        // Early packet (due at 1500), and the sender really is half a yard ahead of our guess.
        for (long now = 1_010; now <= 1_400; now += 10) store.TickSplines(now);
        store.ApplyRemotePlayerMove(Player, Move(Forward, 4f, 1_500, .4f), 1_400);
        float last = body.Position.X;
        for (long now = 1_410; now <= 1_500; now += 10)
        {
            store.TickSplines(now);
            float step = body.Position.X - last;
            Check(step is > .06f and < .14f, $"closing a half-yard error jumped {step:F3} yd in one frame");
            last = body.Position.X;
        }
        Check(Near(body.Position.X, 4f) && Near(body.Orientation, .4f), "the body did not arrive where the packet put it");
    }

    private static void CheckTurnSwimAndDeck()
    {
        float[] speeds = [2.5f, 7f, 4.5f, 4.722222f, 2.5f, MathF.PI];
        RemoteMotionLaw.Pose turned = RemoteMotionLaw.Advance(Vector3.Zero, 0f,
            (uint)MovementFlags.TurnLeft, 0f, speeds, .5f);
        Check(Near(turned.Yaw, MathF.PI / 2f) && turned.Position == Vector3.Zero && turned.Speed == 0f,
            "a body turning on the spot must turn at its turn rate and stay");
        RemoteMotionLaw.Pose dive = RemoteMotionLaw.Advance(Vector3.Zero, 0f,
            Forward | (uint)MovementFlags.Swimming, -MathF.PI / 2f, speeds, 1f);
        Check(Near(dive.Position.Z, -4.722222f), "a swimmer must follow its pitch");

        var (store, body) = Observed();
        const ulong ship = 0x1FC0000000000001;
        store.AddSynthetic(new WorldEntity
        {
            Guid = ship, Type = ObjectTypeId.GameObject, Position = new Vector3(100, 0, 10),
        });
        store.Ground = new Land((_, _) => 0f);
        MovementInfo aboard = Move(Forward | (uint)MovementFlags.OnTransport, 101f, 1);
        aboard.Transport = new TransportPose(ship, new Vector3(1, 0, 2), 0f);
        store.ApplyRemotePlayerMove(Player, aboard, 1_000);
        store.TickSplines(1_200);
        Check(body.Transport is { } deck && Near(deck.Pos.X, 2.4f) && Near(deck.Pos.Z, 2f) &&
              Near(body.Position.X, 102.4f) && Near(body.Position.Z, 12f),
            "a player walking a deck must move in the ship's frame and never drop to the sea bed");
    }

    private static void CheckFreeze()
    {
        var (store, body) = Observed();
        store.ApplyRemotePlayerMove(Player, Move(Forward, 0f, 1), 1_000);
        store.TickSplines(1_100);
        try
        {
            TacticalFreezePoseLaw.ApplyLockSnapshot(991, true, [Player]);
            for (long now = 1_116; now < 9_000; now += 100) store.TickSplines(now);
            Check(Near(body.Position.X, .7f), "a frozen body moved");
        }
        finally { TacticalFreezePoseLaw.ApplyLockSnapshot(991, false, []); }
        store.TickSplines(9_000);
        store.TickSplines(9_100);
        Check(body.Position.X is > .7f and < 2.2f, "a thawed body skipped the frozen time");
    }

    // ---- ground ----

    /// <summary>A height field with optional floors above it, water, and one wall at x = WallX.</summary>
    private sealed class Land(Func<float, float, float?> terrain) : IUnitGround
    {
        public Func<float, float, float?>? Deck;
        public float? Water;
        public float WallX = float.PositiveInfinity;
        public int Asked;

        public float? FloorBetween(float x, float y, float top, float bottom)
        {
            Asked++;
            if (Deck?.Invoke(x, y) is { } deck && deck <= top && deck >= bottom) return deck;
            return terrain(x, y) is { } land && land <= top && land >= bottom ? land : null;
        }

        public float? LiquidSurface(Vector3 point) => Water;
        public Vector3 StepAgainstWalls(Vector3 from, Vector3 to) =>
            to.X > WallX ? to with { X = Math.Max(from.X, WallX) } : to;
    }

    private static MonsterMove Path(ulong guid, uint id, uint duration, params Vector3[] points) =>
        new() { Guid = guid, Start = points[0], SplineId = id, DurationMs = duration, Points = points };

    private static float? Hill(float x, float _) => 6f * MathF.Sin(x * MathF.PI / 40f);

    private static void CheckGroundUnderPaths()
    {
        // One 40-yard leg over a 6-yard hill: the straight line runs 6 yards inside it.
        var (store, body) = Observed(ObjectTypeId.Unit);
        store.Ground = new Land(Hill);
        store.ApplyMonsterMove(Path(Creature, 5, 10_000, Vector3.Zero, new Vector3(40, 0, 0)), 0);
        float worst = 0f;
        for (long now = 16; now <= 10_016; now += 16)
        {
            store.TickSplines(now);
            worst = MathF.Max(worst, MathF.Abs(body.Position.Z - Hill(body.Position.X, 0)!.Value));
        }
        Check(worst < .06f, $"a creature on a path is {worst:F2} yd off the ground");

        // The next leg goes back over the same hill, and a stop on top leaves it standing there.
        store.ApplyMonsterMove(Path(Creature, 6, 10_000, body.Position, Vector3.Zero), 20_000);
        for (long now = 20_016; now <= 25_000; now += 16) store.TickSplines(now);
        store.ApplyMonsterMove(new MonsterMove
            { Guid = Creature, Start = new Vector3(20, 0, 0), SplineId = 7, Stop = true }, 25_000);
        Check(Near(body.Position.Z, 6f) && body.Spline is null, "a stop on the hill dropped the creature into it");

        // Flying, falling, deck, hovering and swimming paths keep their own height; so do Encounter Lab's (id 0).
        foreach (string kind in new[] { "flying", "falling", "deck", "hover", "swim", "lab" })
        {
            (store, body) = Observed(ObjectTypeId.Unit);
            store.Ground = new Land((_, _) => 0f);
            store.AddSynthetic(new WorldEntity { Guid = 0x77, Type = ObjectTypeId.GameObject });
            if (kind == "hover") Grant(store, MovementFlags.Hover);
            if (kind == "swim") Grant(store, MovementFlags.Swimming);
            Vector3[] points = [new(0, 0, 2), new(10, 0, 2)];
            store.ApplyMonsterMove(new MonsterMove
            {
                Guid = Creature, Start = points[0], SplineId = kind == "lab" ? 0u : 9u, DurationMs = 1_000,
                Flying = kind == "flying", Falling = kind == "falling",
                TransportGuid = kind == "deck" ? 0x77ul : 0ul, Points = points,
            }, 0);
            store.TickSplines(500);
            Check(Near(body.Position.Z, 2f), $"a {kind} path was pulled to the ground");
        }

        // A creature that swims without telling us: well above the bed and under the surface.
        (store, body) = Observed(ObjectTypeId.Unit);
        store.Ground = new Land((_, _) => -3f) { Water = 0f };
        store.ApplyMonsterMove(Path(Creature, 5, 1_000, new Vector3(0, 0, -1), new Vector3(10, 0, -1)), 0);
        store.TickSplines(500);
        Check(Near(body.Position.Z, -1f), "a swimming creature was put on the sea bed");
        Grant(store, MovementFlags.WaterWalking);
        store.ApplyMonsterMove(Path(Creature, 6, 1_000, Vector3.Zero, new Vector3(10, 0, 0)), 1_000);
        store.TickSplines(1_500);
        Check(Near(body.Position.Z, 0f), "a water walker must stand on the surface");

        // Cost: nothing far away, few questions at middle distance, none for our own body.
        var land = new Land((_, _) => 0f);
        (store, body) = Observed(ObjectTypeId.Unit);
        store.Ground = land;
        store.Viewer = new Vector3(500, 0, 0);
        store.ApplyMonsterMove(Path(Creature, 5, 10_000, Vector3.Zero, new Vector3(40, 0, 0)), 0);
        for (long now = 16; now < 10_000; now += 16) store.TickSplines(now);
        Check(land.Asked == 0, "a unit out of sight asked for the ground");
        store.Viewer = new Vector3(20, 100, 0);
        store.ApplyMonsterMove(Path(Creature, 6, 10_000, Vector3.Zero, new Vector3(40, 0, 0)), 10_000);
        for (long now = 10_016; now < 20_000; now += 16) store.TickSplines(now);
        Check(land.Asked is > 20 and <= 45, $"a unit at middle distance asked {land.Asked} times over 40 yd");
        land.Asked = 0;
        store.Viewer = Vector3.Zero;
        store.LocallyDriven = Creature;
        store.ApplyMonsterMove(Path(Creature, 7, 10_000, Vector3.Zero, new Vector3(40, 0, 0)), 20_000);
        store.TickSplines(21_000);
        Check(land.Asked == 0, "the driven body was grounded by the observer lane");
    }

    private static void CheckBridgeCellarAndCrack()
    {
        // A bridge deck at 0, the ravine at -3: closer than the settle band is deep.
        var (store, body) = Observed(ObjectTypeId.Unit);
        store.Ground = new Land((_, _) => -3f)
        {
            Deck = (x, _) => x % 5f is > 2.4f and < 2.6f ? null : 0f,   // cracks between the planks
        };
        store.ApplyMonsterMove(Path(Creature, 5, 10_000, Vector3.Zero, new Vector3(40, 0, 0)), 0);
        for (long now = 16; now <= 10_016; now += 16)
        {
            store.TickSplines(now);
            Check(Near(body.Position.Z, 0f), $"a unit fell through a crack in the bridge at x={body.Position.X:F2}");
        }
        // No bridge collision loaded at all: hold the server's height, do not drop into a deep ravine.
        (store, body) = Observed(ObjectTypeId.Unit);
        store.Ground = new Land((_, _) => -30f);
        store.ApplyMonsterMove(Path(Creature, 5, 1_000, Vector3.Zero, new Vector3(10, 0, 0)), 0);
        store.TickSplines(500);
        Check(Near(body.Position.Z, 0f), "a unit on an unloaded bridge dropped to the terrain");
        // An upper floor at 5 over the walked floor at 0 is never climbed to, nor is terrain over a cellar.
        (store, body) = Observed(ObjectTypeId.Unit);
        store.Ground = new Land((_, _) => 0f) { Deck = (_, _) => 5f };
        store.ApplyMonsterMove(Path(Creature, 5, 1_000, Vector3.Zero, new Vector3(10, 0, 0)), 0);
        store.TickSplines(500);
        Check(Near(body.Position.Z, 0f), "a unit was lifted to the floor above");
    }

    private static void CheckGroundUnderPlayers()
    {
        var (store, body) = Observed();
        store.Ground = new Land((x, _) => x * .5f);
        store.ApplyRemotePlayerMove(Player, Move(Forward, 0f, 1), 1_000);
        for (long now = 1_016; now <= 1_496; now += 16) store.TickSplines(now);
        Check(body.Position.X > 3f && Near(body.Position.Z, body.Position.X * .5f),
            "a player walked on between packets left the slope");

        (store, body) = Observed();
        store.Ground = new Land((_, _) => 0f) { WallX = 1f };
        store.ApplyRemotePlayerMove(Player, Move(Forward, 0f, 1), 1_000);
        for (long now = 1_016; now <= 1_496; now += 16) store.TickSplines(now);
        Check(Near(body.Position.X, 1f), "a player pressing into a wall ran through it");
    }

    private static void CheckSwimModeAndSelf()
    {
        var writer = new PacketWriter();
        writer.WritePackedGuid(Creature);
        byte[] body = writer.ToArray();
        Check((ushort)Op.SMSG_SPLINE_MOVE_START_SWIM == 0x30B && (ushort)Op.SMSG_SPLINE_MOVE_STOP_SWIM == 0x30C &&
              SplineMovementModePackets.IsOpcode(Op.SMSG_SPLINE_MOVE_START_SWIM),
            "start/stop swim opcodes are missing");
        var (store, unit) = Observed(ObjectTypeId.Unit);
        store.ApplySplineMovementMode(SplineMovementModePackets.Parse(Op.SMSG_SPLINE_MOVE_START_SWIM, body));
        Check((Flags(unit) & (uint)MovementFlags.Swimming) != 0, "start swim did not reach the unit");
        store.ApplySplineMovementMode(SplineMovementModePackets.Parse(Op.SMSG_SPLINE_MOVE_STOP_SWIM, body));
        Check((Flags(unit) & (uint)MovementFlags.Swimming) == 0, "stop swim did not reach the unit");

        const ulong bot = 0x51;
        store.AddSynthetic(new WorldEntity { Guid = Player, Type = ObjectTypeId.Player });
        store.AddSynthetic(new WorldEntity { Guid = bot, Type = ObjectTypeId.Player });
        store.SessionGuid = Player;
        store.LocallyDriven = bot;
        store.Apply(new ObjectUpdate { Kind = UpdateKind.OutOfRange, Guids = [Player, bot, Creature] });
        Check(store.TryGet(Player, out _) && !store.TryGet(bot, out _) && !store.TryGet(Creature, out _),
            "out of range must keep the logged-in character only; a driven bot can really leave");
    }

    private static void CheckWiring()
    {
        string root = ClientConfig.FindRepoRoot();
        string Read(params string[] parts) => SourceText.Read(System.IO.Path.Combine([root, "MSUIClient", .. parts]));
        string net = Read("GameLoop", "Scene", "GameLoop.Net.cs");
        string knock = Read("GameLoop", "Scene", "GameLoop.Knockback.cs");
        string follow = Read("GameLoop", "Scene", "GameLoop.Follow.cs");
        string creatures = Read("World", "Units", "CreatureRenderer.cs");
        string players = Read("World", "Units", "PlayerRenderer.cs");
        Check(net.IndexOf("PrepareUnitMotion();", StringComparison.Ordinal) is > 0 and var prepare &&
              prepare < net.IndexOf("_entities.TickSplines(", StringComparison.Ordinal),
            "unit motion ticks before it knows the ground, the viewer and the driven body");
        Check(net.Contains("EndFollowAndLootForForcedMove();", StringComparison.Ordinal) &&
              knock.Contains("EndFollowAndLootForForcedMove();", StringComparison.Ordinal) &&
              follow.Contains("StopAutoFollow(showStatus: true);\n        ReleaseLoot();", StringComparison.Ordinal),
            "a knockback or short teleport must end /follow and close the loot window");
        Check(!creatures.Contains("Spline?.AverageSpeed", StringComparison.Ordinal) &&
              !players.Contains("Spline?.AverageSpeed", StringComparison.Ordinal),
            "the gait must come from MotionSpeed, or a player between packets slides without steps");
    }

    private static void Grant(EntityStore store, MovementFlags flag) =>
        store.ApplySplineMovementMode(new SplineMovementModeChange(Creature, flag, true));

    private static uint Flags(WorldEntity unit) => (uint)typeof(WorldEntity).GetField("MoveFlags",
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(unit)!;

    private static bool Near(float a, float b) => MathF.Abs(a - b) < .02f;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
