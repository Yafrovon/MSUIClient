using System.Numerics;
using MSUIClient;
using MSUIClient.Net;
using MSUIClient.Player;
using MSUIClient.World.Collision;

/// <summary>Ground or a building that is still loading holds the driven body, and always lets it go.</summary>
internal static class WorldHoldClinicalChecks
{
    public static void Run()
    {
        WorldHoldLaw.Hold hold = default;
        Check(!WorldHoldLaw.Step(hold, ready: true, 0.05f).Active, "a complete world holds the body");
        hold = WorldHoldLaw.Step(hold, ready: false, 0f);
        Check(hold.Active, "the first frame at missing ground is not held");
        Check(!WorldHoldLaw.Step(hold, ready: true, 0.05f).Active, "the hold outlives the loading");

        // Whatever the loader does the body is free after the limit, and stays free.
        float held = 0f;
        for (int i = 0; i < 1000 && hold.Active; i++) { hold = WorldHoldLaw.Step(hold, false, 0.05f); held += 0.05f; }
        Check(hold.GaveUp && held <= WorldHoldLaw.LimitSeconds + 0.1f, "a hold on ground that never comes does not end");
        for (int i = 0; i < 100; i++) hold = WorldHoldLaw.Step(hold, false, float.NaN);
        Check(!hold.Active, "a hold that gave up takes hold again over the same gap");
        hold = WorldHoldLaw.Step(hold, ready: true, 0.05f);
        Check(WorldHoldLaw.Step(hold, false, 0.05f).Active, "after a complete world the next gap does not hold");

        // At a missing tile that starts one yard ahead: forward is held, turning round is not.
        var size = new BodySize(0.306f, 2.03f, 1f);
        Vector3 feet = new(10f, 5f, 0f);
        Vector3 ahead = WorldHoldLaw.Reach(feet, WorldHoldLaw.Wish(1f, 0f, 0f) * 0.35f, size).Max;
        Vector3 away = WorldHoldLaw.Reach(feet, WorldHoldLaw.Wish(1f, 0f, MathF.PI) * 0.35f, size).Max;
        Vector3 still = WorldHoldLaw.Reach(feet, Vector3.Zero, size).Max;
        Check(ahead.X > 11f && away.X < 11f && still.X < 11f, "a body held at an edge cannot turn round and leave");
        Check(WorldHoldLaw.Reach(feet, new(0f, 0f, -3f), size).Min.Z <= -4f + 1e-4f, "a fall does not look below itself");

        // The keys mean the same direction here as in the controller.
        var flat = new CollisionWorld();
        BodyVolumeClinicalChecks.Box(flat, new(-50f, -50f, -1f), new(50f, 50f, 0f));
        flat.Build();
        foreach ((float forward, float strafe, float yaw) in new[] { (1f, 0f, 0.7f), (0f, 1f, 0.7f), (-1f, -1f, 2f) })
        {
            var body = new CharacterController(new MSUIClient.World.TerrainRenderer(null!, new ClientConfig(), null!, null!),
                new ClientConfig.MovementConfig()) { Collision = flat, TerrainAbsentByDesign = true };
            body.Teleport(0f, 0f, 0.05f);
            for (int i = 0; i < 30; i++) body.Update(1f / 60f, default);
            Vector3 from = body.Position;
            body.Update(0.05f, new MovementInput { Forward = forward, Strafe = strafe, Yaw = yaw });
            Vector3 moved = body.Position - from;
            Check(moved.Length() > 0.05f && Vector3.Dot(Vector3.Normalize(moved), WorldHoldLaw.Wish(forward, strafe, yaw)) > 0.7f,
                "the hold looks the wrong way");
        }

        // A building counts as solid only once the collision world was built with it.
        var solid = new CollisionWorld();
        Vector3 at = new(1f, 2f, 3f);
        Check(solid.HoldsPlacement("a.wmo", at), "a world that lists no placements (server vmaps) holds the body");
        solid.NotePlacement("a.wmo", at);
        Check(solid.HoldsPlacement("a.wmo", at) && !solid.HoldsPlacement("b.wmo", at) &&
              !solid.HoldsPlacement("a.wmo", at + Vector3.UnitX * 5f), "the collision world does not know what it was built from");

        Check((ushort)Op.CMSG_MOVE_TIME_SKIPPED == 0x02CE &&
              WorldSession.BuildMoveTimeSkippedBody(0x1122334455667788, 250).AsSpan().SequenceEqual(
                  new byte[] { 0x88, 0x77, 0x66, 0x55, 0x44, 0x33, 0x22, 0x11, 250, 0, 0, 0 }),
            "CMSG_MOVE_TIME_SKIPPED is not guid and milliseconds");

        string program = SourceText.Read(Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient", "Program.cs"));
        int gate = program.IndexOf("!HoldForLoadingWorld(_window.MovementDeltaSeconds, input))", StringComparison.Ordinal);
        Check(gate > 0 && program.IndexOf("_controller.Update(_window.MovementDeltaSeconds, input)", gate,
                StringComparison.Ordinal) - gate < 120 && program.Contains("PlaceLateBuildings();", StringComparison.Ordinal),
            "the controller's step is not behind the hold, or late buildings are never placed");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
