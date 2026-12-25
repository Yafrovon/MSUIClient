using System.Numerics;

namespace MSUIClient.Player;

/// <summary>
/// The 1.12 airborne arc: direction and speed are fixed when the feet leave the ground and hold
/// until they touch it again. Letting go of the keys does not stop the body in the air, and turning
/// changes only where it faces. The one exception is a body that left the ground without any
/// horizontal travel: its first movement key gives it a single slow drift.
/// </summary>
public static class AirborneArcLaw
{
    /// <summary>A launched body reads as a long fall this far below its launch height.</summary>
    public const float FallFarDrop = 1f / 9f;

    /// <summary>A body that merely lost the ground reads as a long fall after this long.</summary>
    public const float FallFarMs = 500f;

    /// <summary>Below this vertical travel an airborne body is resting on something.</summary>
    public const float RestingSpeed = 0.5f;

    /// <summary>How long it must rest before the keys steer it again.</summary>
    public const float RestingSeconds = 0.15f;

    /// <summary>
    /// Horizontal travel held by one arc. <see cref="Latched"/> is false on the ground and right
    /// after a teleport; <see cref="Directed"/> is true once the arc has a direction of its own.
    /// </summary>
    public readonly record struct Arc(bool Latched, bool Directed, Vector3 Velocity)
    {
        public static readonly Arc None = default;
    }

    /// <summary>Fix the arc at the travel the body leaves the ground with.</summary>
    public static Arc Launch(Vector3 horizontalVelocity)
    {
        Vector3 level = horizontalVelocity with { Z = 0f };
        return new Arc(true, level.LengthSquared() > 1e-6f, level);
    }

    /// <summary>
    /// One airborne step. <paramref name="keyDirection"/> is the direction the keys ask for (not
    /// normalised, zero for none) and is used only for the one drift of an undirected arc.
    /// </summary>
    public static Arc Step(Arc arc, Vector3 keyDirection, float walkSpeed, float runSpeed)
    {
        Vector3 level = keyDirection with { Z = 0f };
        if (arc.Directed || level.LengthSquared() <= 1e-6f) return arc;
        return new Arc(true, true,
            Vector3.Normalize(level) * MathF.Max(0f, MathF.Min(walkSpeed, runSpeed)));
    }

    /// <summary>
    /// A wedged body (a crevice between steep faces) never lands, so a locked direction would hold
    /// it there for good. True once it has stopped falling for long enough to be steered out.
    /// </summary>
    public static bool Resting(float restingSeconds) => restingSeconds >= RestingSeconds;

    /// <summary>Accumulate resting time; any real vertical travel starts it over.</summary>
    public static float RestingClock(float restingSeconds, float verticalTravel, float dt) =>
        dt > 0f && MathF.Abs(verticalTravel) < RestingSpeed * dt ? restingSeconds + dt : 0f;

    /// <summary>Whether this arc has become a long fall. The caller keeps the answer until landing.</summary>
    public static bool FallingFar(float launchSpeed, float launchZ, float feetZ, float fallMs) =>
        launchSpeed != 0f ? feetZ <= launchZ - FallFarDrop : fallMs >= FallFarMs;
}
