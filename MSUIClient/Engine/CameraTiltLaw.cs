namespace MSUIClient.Engine;

/// <summary>
/// 1.12's smart pivot. A camera pressed against the ground or a wall cannot swing any lower, so an
/// upward drag tilts the view where it stands instead of crushing the camera into the body.
/// Angles are radians; a tilt is positive upward, a pitch is positive looking down (Camera.Pitch).
/// </summary>
public static class CameraTiltLaw
{
    /// <summary>A drag that turns more than this in one step is not a vertical one.</summary>
    public const float VerticalDragYaw = .05f;
    /// <summary>How fast an unused tilt eases back.</summary>
    public const float ReturnSpeed = 90f * MathF.PI / 180f;

    /// <summary>The camera is stuck low: held in by something, not above the body, on a body at rest.</summary>
    public static bool Holds(bool enabled, bool translating, float pitch, bool clipped) =>
        enabled && !translating && pitch <= 0f && clipped;

    /// <summary>
    /// Split one mouse step between the tilt and the ordinary pitch. A tilt is always unwound first
    /// on the way back down.
    /// </summary>
    public static (float Tilt, float PitchDelta) Route(float tilt, float pitch, float pitchDelta,
        float yawDelta, bool holds, float pitchLimit)
    {
        bool start = holds && pitchDelta < 0f && MathF.Abs(yawDelta) < VerticalDragYaw;
        if (pitchDelta == 0f || tilt <= 0f && !start) return (tilt, pitchDelta);
        float wanted = tilt - pitchDelta;
        if (wanted < 0f) return (0f, -wanted);
        return (MathF.Min(wanted, MathF.Max(0f, pitchLimit + pitch)), 0f);
    }

    public static float Ease(float tilt, bool holds, float dt) =>
        holds ? tilt : MathF.Max(0f, tilt - ReturnSpeed * dt);
}
