using System.Numerics;
using MSUIClient;
using MSUIClient.Engine;
using MSUIClient.Player;
using MSUIClient.World;
using MSUIClient.World.Collision;

/// <summary>
/// The driven body as a volume (Full body collision). Each scene is walked by the ray solver too:
/// where the two differ, the check says which one is the 1.12 answer.
/// Real buildings are walked by tools/body-collision-audit.
/// </summary>
internal static class BodyVolumeClinicalChecks
{
    private static readonly BodySize Human = BodySizeLaw.For(0.6111f, 2.0313f, 1f, 1f);

    public static void Run()
    {
        Check(Near(Human.HalfWidth, 0.30555f) && Near(Human.Height, 2.0313f) && Near(Human.Step, 1f),
            "a human is not the width and height of its model row");
        BodySize tauren = BodySizeLaw.For(0.5899f, 1.6533f, 1.35f, 1.35f);
        BodySize enlarged = BodySizeLaw.For(0.6111f, 2.0313f, 1.3f, 1f);
        BodySize none = BodySizeLaw.For(0f, 0f, float.NaN, 0f);
        Check(Near(tauren.Height, 1.6533f * 1.35f) && Near(tauren.Step, 1f) && Near(enlarged.Step, 1.3f) &&
              Near(enlarged.HalfWidth, Human.HalfWidth * 1.3f) && none.Valid &&
              Near(none.HalfWidth, BodySizeLaw.DefaultHalfWidth),
            "scale does not reach the body's size, or a race steps other than one yard");

        // A shoulder does not pass a post that stands beside the centre line.
        var post = new CollisionWorld();
        Box(post, new(-2f, -20f, -1f), new(20f, 20f, 0f));
        Box(post, new(5f, 0.2f, 0f), new(5.3f, 0.35f, 3f));
        Walker volume = Walk(post, true, 0f, 0.05f, 60, out bool shoulder);
        Walker aside = Walk(post, true, -0.15f, 0.05f, 60, out bool asideShoulder);
        Walk(post, false, 0f, 0.05f, 60, out bool rayShoulder);
        Check(!shoulder && !asideShoulder && volume.Body.Position.X < 5f && aside.Body.Position.X > 8f,
            "the volume passes its shoulder through a post, or a step aside does not clear it");
        Check(rayShoulder, "the ray solver now clears the post too: this scene no longer tells them apart");

        // Too narrow a gap stops the body; one that fits lets it through.
        foreach ((float half, bool fits) in new[] { (0.25f, false), (0.4f, true) })
        {
            var gap = new CollisionWorld();
            Box(gap, new(-2f, -20f, -1f), new(20f, 20f, 0f));
            Box(gap, new(5f, half, 0f), new(5.5f, 20f, 4f));
            Box(gap, new(5f, -20f, 0f), new(5.5f, -half, 4f));
            Check(Walk(gap, true, 0f, 0.05f, 60, out _).Body.Position.X > 6f == fits,
                $"a gap {half * 2f} wide {(fits ? "stops" : "lets through")} a human");
        }

        // Stairs: up and down at every frame rate, each step taken whole (owner rule: no easing).
        var stairs = new CollisionWorld();
        Box(stairs, new(-5f, -5f, -1f), new(2f, 5f, 0f));
        for (int i = 0; i < 10; i++) Box(stairs, new(2f + i * 0.5f, -5f, -1f), new(2.5f + i * 0.5f, 5f, 0.4f * (i + 1)));
        Box(stairs, new(7f, -5f, -1f), new(20f, 5f, 4f));
        foreach (float dt in new[] { 0.004f, 1f / 60f, 0.05f, 0.25f })
        {
            Walker up = Walk(stairs, true, 0f, dt, (int)(1.8f / dt), out _);
            Check(up.Body.Position.X > 8f && Near(up.Body.Position.Z, 4f), $"stairs stop the body at dt {dt}: {up.Body.Position}");
            float taken = 0f;
            for (; taken < 3f && up.Body.Position.X > 1f; taken += dt)
                up.Body.Update(dt, new MovementInput { Forward = 1f, Yaw = MathF.PI });
            Check(taken < 2.3f && Near(up.Body.Position.Z, 0f), $"the way down the stairs fails at dt {dt}: {up.Body.Position} after {taken}");
        }

        // A thin wall holds a fast mount at two frames a second.
        var wall = new CollisionWorld();
        Box(wall, new(-5f, -20f, -1f), new(60f, 20f, 0f));
        Box(wall, new(10f, -20f, 0f), new(10.02f, 20f, 6f));
        Check(Walk(wall, true, 0f, 0.5f, 20, out _, speed: 20f).Body.Position.X < 10f, "a fast mount tunnels through a wall");

        // A body put inside a wall can leave it.
        var inside = new CollisionWorld();
        Box(inside, new(-5f, -20f, -1f), new(20f, 20f, 0f));
        Box(inside, new(3f, -20f, 0f), new(3.2f, 20f, 6f));
        Walker stuck = New(inside, true, new(3.1f, 0f, 0.1f));
        for (int i = 0; i < 120; i++) stuck.Body.Update(1f / 60f, new MovementInput { Forward = 1f, Yaw = MathF.PI });
        Check(stuck.Body.Position.X < 1f, "a body inside a wall cannot walk out of it");

        // Squeezing never becomes a way through: from outside, five directions of pushing at a closed
        // corner leave the body on its own side, and a shut door holds a body that stands in its frame.
        var cell = new CollisionWorld();
        Box(cell, new(-5f, -5f, -1f), new(5f, 5f, 0f));
        Box(cell, new(0.32f, -5f, 0f), new(0.4f, 5f, 4f));
        Box(cell, new(-0.4f, -5f, 0f), new(-0.32f, 5f, 4f));
        Box(cell, new(-5f, 0.32f, 0f), new(5f, 0.4f, 4f));
        Box(cell, new(-5f, -0.4f, 0f), new(5f, -0.32f, 4f));
        Walker caged = New(cell, true, new(0f, 0f, 0.05f));
        for (int i = 0; i < 1600; i++)
            caged.Body.Update(1f / 60f, new MovementInput { Forward = 1f, Yaw = i / 50 * MathF.PI / 4f });
        Check(MathF.Abs(caged.Body.Position.X) < 0.32f && MathF.Abs(caged.Body.Position.Y) < 0.32f,
            $"a caged body squeezes through a wall: {caged.Body.Position}");
        var hall = new CollisionWorld();
        Box(hall, new(-5f, -20f, -1f), new(20f, 20f, 0f));
        Walker shut = New(hall, true, new(0f, 0f, 0.1f));
        var door = new CollisionWorld();
        Box(door, new(0.1f, -5f, 0f), new(0.3f, 5f, 4f));
        door.Build();
        shut.Body.DynamicCollisionProbe = (origin, direction, reach) => door.Raycast(origin, direction, reach);
        shut.Body.DynamicCollisionGather = (min, max, into) => door.GatherFaces(min, max, into);
        for (int i = 0; i < 300; i++) shut.Body.Update(1f / 60f, new MovementInput { Forward = 1f });
        Check(shut.Body.Position.X < 0.1f, $"a body squeezes through a shut door: {shut.Body.Position}");

        Check(!new GameSettings().Controls.FullBodyCollision,
            "full body collision is on by default although the audit still finds routes it loses");
    }

    private readonly record struct Walker(CharacterController Body);

    private static Walker New(CollisionWorld world, bool volume, Vector3 at)
    {
        world.Build();
        var body = new CharacterController(new TerrainRenderer(null!, new ClientConfig(), null!, null!),
            new ClientConfig.MovementConfig())
        {
            Collision = world, TerrainAbsentByDesign = true, VolumeBody = volume, Size = volume ? Human : null,
        };
        body.Teleport(at.X, at.Y, at.Z);
        for (int i = 0; i < 30; i++) body.Update(1f / 60f, default);
        return new Walker(body);
    }

    private static Walker Walk(CollisionWorld world, bool volume, float yaw, float dt, int frames, out bool shoulder,
        float speed = 7f)
    {
        Walker walker = New(world, volume, new(0f, 0f, 0.1f));
        walker.Body.ApplyServerSpeed(MSUIClient.Net.MovementSpeedKind.Run, speed);
        shoulder = false;
        var near = new List<SolidFace>();
        for (int i = 0; i < frames; i++)
        {
            walker.Body.Update(dt, new MovementInput { Forward = 1f, Yaw = yaw });
            Vector3 at = walker.Body.Position;
            near.Clear();
            world.GatherFaces(at - new Vector3(0.3f, 0.3f, 0f), at + new Vector3(0.3f, 0.3f, 2f), near);
            foreach (SolidFace face in near)
                if (face.Max.Z > at.Z + 1.2f && BodySweep.OverlapLevel(new BodyShape(0.3f, 2f), at, face, out _, out float push))
                    shoulder |= push > 0.02f;
        }
        return walker;
    }

    internal static void Box(CollisionWorld world, Vector3 lo, Vector3 hi)
    {
        Vector3 P(int i) => new((i & 1) == 0 ? lo.X : hi.X, (i & 2) == 0 ? lo.Y : hi.Y, (i & 4) == 0 ? lo.Z : hi.Z);
        void Quad(int a, int b, int c, int d) { world.AddTriangle(P(a), P(b), P(c)); world.AddTriangle(P(a), P(c), P(d)); }
        Quad(0, 2, 3, 1); Quad(4, 5, 7, 6); Quad(0, 1, 5, 4); Quad(2, 6, 7, 3); Quad(0, 4, 6, 2); Quad(1, 3, 7, 5);
    }

    private static bool Near(float a, float b) => MathF.Abs(a - b) < 0.02f;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
