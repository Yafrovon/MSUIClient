namespace MSUIClient.Player;

/// <summary>How deep a swimmer floats, measured against the top of its own body.</summary>
public enum SwimDepthBand { Surface, Submerged, Clear }

/// <summary>
/// The direction a swimmer aims up or down. It belongs to the body, not to the camera: the mouse
/// sets it only while it steers, the pitch keys move it, and otherwise it stays where it was left.
/// Radians, positive upward.
/// </summary>
public static class SwimAimLaw
{
    /// <summary>The mover's own limit (about 83 degrees).</summary>
    public const float Limit = 1.45f;

    /// <summary>Water over the head before the body counts as submerged, and then as well under.</summary>
    public const float SubmergedDepth = 2f / 9f;
    public const float ClearDepth = 5f / 9f;

    /// <summary>
    /// A mouse aim shallower than this does not dive from the surface, so looking slightly down
    /// while swimming along the top does not sink the body.
    /// </summary>
    public const float DiveAngle = 18f * MathF.PI / 180f;

    public static SwimDepthBand Band(float surfaceZ, float feetZ, float bodyHeight)
    {
        float over = surfaceZ - feetZ - bodyHeight;
        return over < SubmergedDepth ? SwimDepthBand.Surface
            : over < ClearDepth ? SwimDepthBand.Submerged
            : SwimDepthBand.Clear;
    }

    /// <param name="held">The aim left by the previous frame.</param>
    /// <param name="mouseSteers">The right button is steering in the world.</param>
    /// <param name="lookPitch">Where the camera looks: positive upward.</param>
    /// <param name="keys">+1 pitch up, -1 pitch down.</param>
    /// <param name="turnRate">Radians a second, the same rate the turn keys use.</param>
    /// <param name="mayLevel">False while something else owns the stroke (auto follow, drink).</param>
    public static float Next(float held, bool mouseSteers, float lookPitch, int keys,
        float turnRate, float dt, SwimDepthBand band, bool mayLevel)
    {
        float aim = mouseSteers ? lookPitch : held + keys * turnRate * dt;
        aim = Math.Clamp(aim, -Limit, Limit);
        if (band != SwimDepthBand.Surface || !mayLevel || !mouseSteers && keys != 0) return aim;
        return !mouseSteers || aim > -DiveAngle && aim < 0f ? 0f : aim;
    }

    /// <summary>
    /// How far a swimming body leans along its stroke, positive nose up. Only a stroke ahead or back
    /// leans it: treading water, strafing and rising on the jump key keep the body level.
    /// </summary>
    public static float BodyTilt(bool swimming, bool strokesAheadOrBack, float pitch) =>
        swimming && strokesAheadOrBack && float.IsFinite(pitch) ? Math.Clamp(pitch, -Limit, Limit) : 0f;

    /// <summary>The lean in model space (ahead is +X, up is +Y), about the feet.</summary>
    public static System.Numerics.Matrix4x4 BodyLean(float tilt) =>
        System.Numerics.Matrix4x4.CreateRotationZ(tilt);
}
