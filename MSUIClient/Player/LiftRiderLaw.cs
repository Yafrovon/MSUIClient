using System.Numerics;
using MSUIClient.World.Collision;

namespace MSUIClient.Player;

/// <summary>
/// A body on a moving deck. A lift moves its rider against the world: what stands in the way (a beam,
/// the lip of a landing, the roof of the shaft) stops the rider, who leaves the lift there and falls.
/// Ships and zeppelins carry theirs through anything, as in 1.12.
/// </summary>
public static class LiftRiderLaw
{
    /// <summary>Squared travel (yards) below which a lift is standing still.</summary>
    public const float StillSquared = 1f / 1048576f;

    /// <summary>A deck this far above the feet of a body it lost does not pick it up again.</summary>
    public const float LostDeckAbove = 0.02f;

    /// <summary>
    /// Half the width swept for a body that collides as rays: its middle. Its shoulders may already
    /// stand in a landing the ray solver let them into, and that must not throw it off.
    /// </summary>
    public const float MiddleHalfWidth = 0.2f;

    /// <summary>
    /// Where the deck takes a rider from <paramref name="from"/> to <paramref name="to"/>. True when
    /// something stopped it on the way: it is at <paramref name="at"/> and off the lift.
    /// </summary>
    public static bool Carry(BodyShape body, Vector3 from, Vector3 to, ReadOnlySpan<SolidFace> world, out Vector3 at)
    {
        at = to;
        Vector3 travel = to - from;
        if (!(travel.LengthSquared() >= StillSquared)) return false;
        float distance = travel.Length();
        Vector3 direction = travel / distance;
        // The feet stand on the deck, and a landing's floor is flush with it when it docks.
        Vector3 lift = new(0f, 0f, 0.05f);
        var shape = body with { Height = MathF.Max(0.1f, body.Height - lift.Z) };
        if (!BodySweep.Sweep(shape, from + lift, direction, distance, world, default, out BodySweep.Contact stop))
            return false;
        at = from + direction * MathF.Max(0f, stop.Distance - BodySweep.Touch);
        return true;
    }

    /// <summary>
    /// The height a fall began at, moved with the deck the falling body rides. A jump on a lift is as
    /// high as a jump on the ground, however far the lift goes meanwhile.
    /// </summary>
    public static float? CarryFallStart(float? startZ, float fromZ, float toZ) =>
        startZ is float z ? z + (toZ - fromZ) : null;

    /// <summary>Whether a deck may take up a body it lost: only from below.</summary>
    public static bool TakesUp(bool lostByThisDeck, float deckZ, float feetZ) =>
        !lostByThisDeck || deckZ <= feetZ + LostDeckAbove;
}
