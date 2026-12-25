using System.Numerics;

namespace MSUIClient.Player;

/// <summary>
/// What happens to a step whose surroundings are not all there. 1.12 grows a box around the step and
/// asks the world for everything in it; when part of the answer is still loading it does not take the
/// step at all, so nothing is walked through and nothing is fallen through. A body in the air hangs
/// where it is and goes on falling afterwards.
///
/// Ground that failed to load, or that the map does not have, is an answer: it holds nobody. And no
/// hold outlasts <see cref="LimitSeconds"/>, whatever the loader does.
/// </summary>
public static class WorldHoldLaw
{
    /// <summary>The longest one hold may last. After that the body is free until all is loaded again.</summary>
    public const float LimitSeconds = 8f;

    /// <summary>How far ahead a walker looks, per yard of step height: tan 50 degrees.</summary>
    public const float SlopeReach = 1.1917536f;

    /// <summary>Where one hold stands. <see cref="GaveUp"/> lasts until the surroundings are complete once.</summary>
    public readonly record struct Hold(float Seconds, bool GaveUp)
    {
        public bool Active => Seconds > 0f && !GaveUp;
    }

    public static Hold Step(Hold hold, bool ready, float dt)
    {
        if (ready) return default;
        if (hold.GaveUp) return hold;
        float seconds = hold.Seconds + MathF.Max(0f, float.IsFinite(dt) ? dt : 0f);
        return new Hold(MathF.Max(seconds, float.Epsilon), seconds >= LimitSeconds);
    }

    /// <summary>
    /// The box a step may touch. It reaches ahead along <paramref name="travel"/> and barely behind,
    /// so a body held at an edge can always turn round and walk away from it.
    /// </summary>
    public static (Vector3 Min, Vector3 Max) Reach(Vector3 feet, Vector3 travel, BodySize size)
    {
        Vector3 level = travel with { Z = 0f };
        float distance = level.Length();
        float aside = size.HalfWidth * MathF.Sqrt(2f);
        Vector3 min = feet - new Vector3(aside, aside, size.Step);
        Vector3 max = feet + new Vector3(aside, aside, size.Height);
        if (distance > 1e-6f)
        {
            Vector3 ahead = level * ((distance + size.Step * SlopeReach) / distance);
            min = Vector3.Min(min, min + ahead);
            max = Vector3.Max(max, max + ahead);
        }
        if (travel.Z < 0f) min.Z += travel.Z; else max.Z += travel.Z;
        return (min, max);
    }

    /// <summary>The horizontal direction the keys ask for, in the world, at most one long.</summary>
    public static Vector3 Wish(float forward, float strafe, float yaw)
    {
        (float sin, float cos) = MathF.SinCos(yaw);
        var wish = new Vector3(cos * forward + sin * strafe, sin * forward - cos * strafe, 0f);
        return wish.LengthSquared() > 1f ? Vector3.Normalize(wish) : wish;
    }
}
