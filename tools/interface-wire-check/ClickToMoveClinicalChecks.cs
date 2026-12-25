using System.Numerics;
using MSUIClient;
using MSUIClient.Engine;
using MSUIClient.Player;
using static MSUIClient.Player.ClickToMoveLaw;

/// <summary>Click-to-Move: which clicks walk, where the walk ends and what ends it.</summary>
internal static class ClickToMoveClinicalChecks
{
    public static void Run()
    {
        Check(!new GameSettings().Controls.ClickToMove, "Click-to-Move is on by default");
        var free = new Situation(true, true, false, true, true, true, false);
        Check(Allowed(free), "a free body may not walk");
        foreach (Situation busy in new[]
                 {
                     free with { Enabled = false }, free with { InWorld = false }, free with { CommandView = true },
                     free with { OwnsBody = false }, free with { Alive = false }, free with { Controllable = false },
                     free with { ClickHasOtherOwner = true },
                 })
            Check(!Allowed(busy), $"Click-to-Move takes a click that is not its own: {busy}");

        // From every side and at every frame rate the walk ends inside its stop, and only there.
        foreach (float dt in new[] { 0.004f, 1f / 60f, 0.05f, 0.2f })
        foreach (float speed in new[] { 3.5f, 7f, 14f })
        for (int side = 0; side < 8; side++)
        foreach ((Goal goal, float reach) in new[] { (Goal.Ground, 0f), (Goal.Talk, 5.5556f), (Goal.Use, 5f), (Goal.Loot, 5f), (Goal.Melee, 3f) })
        {
            float angle = side * MathF.PI / 4f + 0.1f;
            Vector3 target = new(30f * MathF.Cos(angle), 30f * MathF.Sin(angle), 1f);
            (Ending ending, Vector3 end) = Walk30(goal, reach, target, speed, dt, wallAt: float.MaxValue);
            float off = Vector3.Distance(end, target);
            float limit = goal is Goal.Ground or Goal.Melee ? 2f + speed * dt : reach;
            // A long frame may step over a small stop: the walk notices it is past the spot and ends there.
            bool over = goal is Goal.Ground or Goal.Melee && ending == Ending.MovedAway;
            Check((ending == Ending.Arrived || over) && off <= limit, $"{goal} at {speed} yd/s, dt {dt}: {ending}, {off:F2} yd from its target");
        }

        Check(Walk30(Goal.Ground, 0f, new(30f, 0f, 0f), 7f, 1f / 60f, wallAt: 10f).Ending == Ending.Stuck,
            "a walk against a wall never gives up");
        Check(Walk30(Goal.Ground, 0f, new(0.2f, 0f, 12f), 7f, 1f / 60f, wallAt: 50f).Ending is Ending.Arrived or Ending.Unreachable,
            "a point straight overhead never ends the walk");
        Check(TooFar(Goal.Use, Vector3.Zero, new(81f, 0f, 0f)) && TooFar(Goal.Melee, Vector3.Zero, new(81f, 0f, 0f)) &&
              !TooFar(Goal.Ground, Vector3.Zero, new(300f, 0f, 0f)) && TooFar(Goal.Loot, Vector3.Zero, new(float.NaN)),
            "the leash is not 80 yards for things and none for the ground");

        // Rooted: the walk waits, facing its target, and does not count as stuck.
        var walk = new Walk(Goal.Ground, StopFor(Goal.Ground, 0f));
        float facing = 1f;
        for (int i = 0; i < 200; i++)
        {
            Tick tick = Step(walk, Vector3.Zero, facing, new(20f, 0f, 0f), 7f, false, rooted: true, 0.05f);
            Check(!tick.Forward && tick.Ending == Ending.None, "a rooted body walks, or gives its walk up");
            walk = tick.Walk;
            facing = tick.Yaw;
        }
        Check(MathF.Abs(facing) < 0.05f, "a rooted body does not turn to its target");

        string root = Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient");
        string click = SourceText.Read(Path.Combine(root, "GameLoop", "Scene", "GameLoop.ClickToMove.cs"));
        string follow = SourceText.Read(Path.Combine(root, "GameLoop", "Scene", "GameLoop.Follow.cs"));
        Check(!click.Contains("_player", StringComparison.Ordinal) && !click.Contains("PlayerGuid", StringComparison.Ordinal) &&
              click.Contains("_clickWalkBody != ControlledGuid", StringComparison.Ordinal) &&
              click.Contains("CommandView: _freeView || TabletopActive || _creatorWorldRequested", StringComparison.Ordinal),
            "Click-to-Move asks about the login character, or works in the Command View");
        Check(follow.Split("StopClickWalk();").Length - 1 >= 3, "a new follow or a forced move leaves the walk running");
    }

    /// <summary>Walk on a flat floor to a wall at x = <paramref name="wallAt"/>.</summary>
    private static (Ending Ending, Vector3 At) Walk30(Goal goal, float reach, Vector3 target, float speed, float dt, float wallAt)
    {
        var walk = new Walk(goal, StopFor(goal, reach));
        Vector3 at = Vector3.Zero;
        float yaw = 0.3f;
        for (float t = 0f; t < 30f; t += dt)
        {
            Tick tick = Step(walk, at, yaw, target, speed, false, false, dt);
            yaw = tick.Yaw;
            if (tick.Ending != Ending.None) return (tick.Ending, at);
            walk = tick.Walk;
            if (!tick.Forward) continue;
            at += new Vector3(MathF.Cos(yaw), MathF.Sin(yaw), 0f) * (speed * dt);
            at.X = MathF.Min(at.X, wallAt);
        }
        return (Ending.None, at);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
