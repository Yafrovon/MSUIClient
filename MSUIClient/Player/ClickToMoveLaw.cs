using System.Numerics;
using MSUIClient.Engine.UI;

namespace MSUIClient.Player;

/// <summary>
/// 1.12 Click-to-Move: which walk a click starts, how near it ends, how it turns and when it gives up.
/// The walk only holds "forward" and turns the body, so it obeys every wall, root and speed there is.
/// </summary>
public static class ClickToMoveLaw
{
    public enum Goal { None, Ground, Talk, Loot, Use, Melee }

    public enum Ending { None, Arrived, TooFar, Stuck, Unreachable, MovedAway }

    /// <summary>One walk under way. The target itself is the caller's: it may move.</summary>
    public readonly record struct Walk(Goal Goal, float Stop)
    {
        /// <summary>Turn speed, fixed by the first turn.</summary>
        public float TurnRate { get; init; }
        /// <summary>The body has faced the target once.</summary>
        public bool Aligned { get; init; }
        /// <summary>Forward was held last frame, from <see cref="LastPosition"/>.</summary>
        public bool Held { get; init; }
        public Vector3 LastPosition { get; init; }
        public float StuckSeconds { get; init; }
        public bool Active => Goal != Goal.None;
    }

    public readonly record struct Tick(Walk Walk, float Yaw, bool Forward, Ending Ending);

    /// <summary>The ground walk ends this far short of the point.</summary>
    public const float GroundStop = 0.5f;
    /// <summary>A talk ends at half the reach of an NPC's service.</summary>
    public const float TalkStop = NpcSessionUiLaw.ServiceRange * 0.5f;
    /// <summary>Loot and use end inside this part of their reach.</summary>
    public const float ReachFraction = 0.9f;
    /// <summary>No walk to a unit or object starts or lasts beyond this. A walk to the ground has no limit.</summary>
    public const float Leash = 80f;
    public const float TurnNarrow = 800f * MathF.PI / 180f;
    public const float TurnWide = 1200f * MathF.PI / 180f;
    /// <summary>Slower than this while facing the target and holding forward is stuck.</summary>
    public const float StuckSpeed = 0.17f;
    /// <summary>
    /// 1.12 calls one still frame stuck. Here a frame can be a tenth of the time it was then, so the
    /// body has to stand still for as long as a slow frame of the day lasted.
    /// </summary>
    public const float StuckAfter = 0.1f;
    private const float FlatSnap = 0.5f;

    /// <summary>What decides whether a click may walk the body at all.</summary>
    public readonly record struct Situation(bool Enabled, bool InWorld, bool CommandView, bool OwnsBody,
        bool Alive, bool Controllable, bool ClickHasOtherOwner);

    public static bool Allowed(in Situation s) =>
        s.Enabled && s.InWorld && !s.CommandView && s.OwnsBody && s.Alive && s.Controllable && !s.ClickHasOtherOwner;

    public static bool Leashed(Goal goal) => goal is not (Goal.Ground or Goal.None);

    public static bool TooFar(Goal goal, Vector3 body, Vector3 target) =>
        Leashed(goal) && !(Vector3.DistanceSquared(body, target) < Leash * Leash);

    /// <summary>How near to stop, for a goal with the given reach. Melee stops at a body's own depth.</summary>
    public static float StopFor(Goal goal, float reach) => goal switch
    {
        Goal.Ground => GroundStop,
        Goal.Talk => TalkStop,
        Goal.Loot or Goal.Use => reach * ReachFraction,
        Goal.Melee => MathF.Sqrt(MathF.Max(0.01f, reach - WorldCursorUiLaw.MeleeReachOffset)),
        _ => 0f,
    };

    /// <summary>
    /// A faster body ends a ground walk a little earlier. Where a reach is the limit speed changes
    /// nothing: stopping earlier would leave a mounted rider too far away to do what was clicked.
    /// </summary>
    public static float ArriveDistance(Goal goal, float stop, float speed) =>
        goal == Goal.Ground ? stop * SpeedScale(speed) : stop;

    private static float SpeedScale(float speed) => MathF.Max(1f, speed / AutoFollowUiLaw.SpeedNorm);

    /// <summary>Distance to the goal. Right over or under it only the level part counts, unless swimming.</summary>
    public static float Distance(in Walk walk, Vector3 delta, float speed, bool swimming)
    {
        float flat = new Vector2(delta.X, delta.Y).Length();
        float snap = walk.Goal == Goal.Melee ? walk.Stop
            : walk.Goal == Goal.Talk ? FlatSnap : FlatSnap * SpeedScale(speed);
        return !swimming && flat <= snap ? flat : delta.Length();
    }

    public static Tick Step(Walk walk, Vector3 body, float yaw, Vector3 target, float speed, bool swimming,
        bool rooted, float dt)
    {
        Tick End(Ending ending, float facing) => new(default, facing, false, ending);
        Vector3 delta = target - body;
        if (TooFar(walk.Goal, body, target)) return End(Ending.TooFar, yaw);
        // Lined up and yet farther off than a frame ago: carried away, or sliding past it.
        if (walk.Aligned && walk.Held && walk.Goal != Goal.Talk &&
            Vector3.Distance(walk.LastPosition, target) < Vector3.Distance(body, target) - 1e-3f)
            return End(Ending.MovedAway, yaw);

        float flat = new Vector2(delta.X, delta.Y).Length();
        float bearing = flat > 1e-4f ? MathF.Atan2(delta.Y, delta.X) : yaw;
        if (Distance(walk, delta, speed, swimming) <= ArriveDistance(walk.Goal, walk.Stop, speed))
            return End(Ending.Arrived, walk.Goal is Goal.Ground or Goal.Melee ? yaw : bearing);
        if (AutoFollowUiLaw.VerticallyDegenerate(delta)) return End(Ending.Unreachable, yaw);

        float remaining = AutoFollowUiLaw.WrapPi(bearing - yaw);
        bool turning = MathF.Abs(remaining) > AutoFollowUiLaw.TurnDeadzone;
        float rate = walk.TurnRate;
        if (turning)
        {
            if (rate <= 0f) rate = MathF.Abs(remaining) > 2f * MathF.PI / 3f ? TurnWide : TurnNarrow;
            float budget = rate * MathF.Max(0f, dt);
            yaw = AutoFollowUiLaw.WrapPi(yaw + Math.Clamp(remaining, -budget, budget));
        }
        float stuck = 0f;
        if (walk.Held && !turning && Vector3.Distance(body, walk.LastPosition) < StuckSpeed * dt)
        {
            stuck = walk.StuckSeconds + dt;
            if (stuck >= StuckAfter) return End(Ending.Stuck, yaw);
        }
        bool forward = !rooted;
        return new Tick(walk with
        {
            TurnRate = rate, Aligned = walk.Aligned || !turning, Held = forward, LastPosition = body, StuckSeconds = stuck,
        }, yaw, forward, Ending.None);
    }
}
