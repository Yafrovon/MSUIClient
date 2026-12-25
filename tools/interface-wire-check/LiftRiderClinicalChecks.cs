using System.Numerics;
using System.Runtime.InteropServices;
using MSUIClient;
using MSUIClient.Player;
using MSUIClient.World.Collision;
using MSUIClient.World.Units;

/// <summary>A lift carries its rider, and loses one it runs into a beam or a lip.</summary>
internal static class LiftRiderClinicalChecks
{
    private static readonly BodyShape Middle = new(LiftRiderLaw.MiddleHalfWidth, 2.1f);
    private static readonly BodyShape Human = new(0.30555f, 2.0313f);

    public static void Run()
    {
        // A shaft four yards wide with a landing at 0 and one at 60: up and down, unhindered.
        var shaft = new CollisionWorld();
        BodyVolumeClinicalChecks.Box(shaft, new(-3f, -3f, -5f), new(-2f, 3f, 70f));
        BodyVolumeClinicalChecks.Box(shaft, new(-3f, 2f, -5f), new(3f, 3f, 70f));
        BodyVolumeClinicalChecks.Box(shaft, new(2f, -3f, -1f), new(8f, 3f, 0f));
        BodyVolumeClinicalChecks.Box(shaft, new(2f, -3f, 59f), new(8f, 3f, 60f));
        shaft.Build();
        foreach (BodyShape body in new[] { Middle, Human })
        foreach (Vector3 spot in new[] { Vector3.Zero, new Vector3(-1.65f, 0f, 0f), new Vector3(1.6f, 1.6f, 0f) })
        {
            Check(!Ride(shaft, body, spot, 60f, 0.7f, out Vector3 top) && Close(top.Z, 60f), "a clear shaft throws its rider off going up");
            Check(!Ride(shaft, body, spot with { Z = 60f }, -60f, 0.7f, out Vector3 down) && Close(down.Z, 0f),
                "a clear shaft throws its rider off going down");
        }
        Check(!Ride(shaft, Middle, new(1.75f, 0f, 58f), 0f, 0.05f, out _), "a lift at rest throws its rider off");

        // Under the upper landing's lip the rider's head meets the floor: off the lift, not through it.
        Check(Ride(shaft, Middle, new(2.1f, 0f, 1f), 59f, 0.7f, out Vector3 lip) && lip.Z < 57f && lip.Z > 55f,
            "a rider is carried up through a landing");
        // One long frame does not carry it through either.
        Check(Ride(shaft, Middle, new(2.1f, 0f, 1f), 59f, 59f, out Vector3 leap) && leap.Z < 57f,
            "a slow frame carries the rider through a landing");

        Check(LiftRiderLaw.TakesUp(false, 5f, 0f) && !LiftRiderLaw.TakesUp(true, 5f, 0f) && LiftRiderLaw.TakesUp(true, -5f, 0f),
            "a lift takes a lost rider up again from above, or never again");

        // A hop on a lift that sinks 30 yards meanwhile is still a hop (09-42).
        float? start = null;
        float feet = 100f;
        bool air = false;
        float? landed = null;
        for (int i = 0; i <= 10; i++)
        {
            start = LiftRiderLaw.CarryFallStart(start, feet, feet - 3f);
            feet -= 3f;
            float before = feet;
            bool now = i is > 0 and < 10;
            HardLandingArcStep step = HardLandingSoundLaw.Step(air, now, start, before, feet);
            start = step.StartZ;
            landed = step.Descent ?? landed;
            air = now;
        }
        Check(landed is float descent && !HardLandingSoundLaw.IsHardLanding(descent) && MathF.Abs(descent) < 0.1f,
            "a hop on a sinking lift lands as a fall of the lift's whole way");
        Check(LiftRiderLaw.CarryFallStart(null, 0f, 5f) is null, "a body on its feet gets a fall start");

        string scene = Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient", "GameLoop", "Scene");
        string transports = SourceText.Read(Path.Combine(scene, "GameLoop.Transports.cs"));
        string body2 = SourceText.Read(Path.Combine(scene, "GameLoop.BodyCollision.cs"));
        Check(transports.Contains("CarryDrivenBody(ride.Guid, world.Position)", StringComparison.Ordinal) &&
              transports.Contains("!DeckMayTakeUp(deck)", StringComparison.Ordinal) &&
              body2.Contains("_elevatorTransports.ContainsKey(deck)", StringComparison.Ordinal) &&
              body2.Contains("LiftRiderLaw.Carry(", StringComparison.Ordinal) &&
              body2.Contains("LiftRiderLaw.CarryFallStart(_controlledFallStartZ", StringComparison.Ordinal),
            "the driven rider's carry no longer goes through the lift law, or ships are swept too");
    }

    /// <summary>Ride in pieces of <paramref name="piece"/> yards; true when something stopped the rider.</summary>
    private static bool Ride(CollisionWorld world, BodyShape body, Vector3 at, float rise, float piece, out Vector3 end)
    {
        end = at;
        var faces = new List<SolidFace>();
        for (float left = MathF.Abs(rise); left > 0f; left -= piece)
        {
            Vector3 to = end + new Vector3(0f, 0f, MathF.Sign(rise) * MathF.Min(left, piece));
            faces.Clear();
            world.GatherFaces(Vector3.Min(end, to) - new Vector3(1f), Vector3.Max(end, to) + new Vector3(1f, 1f, 3f), faces);
            if (LiftRiderLaw.Carry(body, end, to, CollectionsMarshal.AsSpan(faces), out end)) return true;
        }
        return false;
    }

    private static bool Close(float a, float b) => MathF.Abs(a - b) < 0.01f;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
