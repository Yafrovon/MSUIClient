namespace MSUIClient.World;

/// <summary>
/// How far out ground clutter must be planted when it fades by VIEW DEPTH.
///
/// The fade is a plane across the picture. A tuft in a screen corner at that depth stands further
/// away than one straight ahead, so a disc of the fade distance itself would run out before the
/// fade does, and the corners would show the rim of the disc.
/// </summary>
public static class ClutterReachLaw
{
    /// <summary>The coverage left at a view depth: 1 up to the start, 0 at the end.</summary>
    public static float Fade(float viewDepth, float fadeStart, float fadeEnd)
        => Math.Clamp((fadeEnd - viewDepth) / MathF.Max(fadeEnd - fadeStart, 1f), 0f, 1f);

    /// <summary>The depth past which even an opaque texel fails the alpha cut.</summary>
    public static float VisibleDepth(float fadeStart, float fadeEnd, float alphaCutoff)
        => fadeEnd - Math.Clamp(alphaCutoff, 0f, 1f) * MathF.Max(fadeEnd - fadeStart, 1f);

    /// <summary>The planting radius that keeps the screen corners filled up to that depth.
    /// Never less than the player's own radius setting.</summary>
    public static float ScatterRadius(float radius, float visibleDepth, float tanHalfWidth, float tanHalfHeight)
        => MathF.Max(radius, visibleDepth *
            MathF.Sqrt(1f + tanHalfWidth * tanHalfWidth + tanHalfHeight * tanHalfHeight));
}
