using System.Numerics;

namespace MSUIClient.Engine;

/// <summary>
/// The lens of a painted view: a wide angle seen from close by, so the near ground is large and
/// the middle distance already looks far away.
///
/// Two corrections keep that from looking like a wide-angle photograph. The lens is held LEVEL
/// and slid down to frame the character, so walls, trees and lamp posts stand upright on the
/// picture. And the sides are CURVED in (the "vedutismo" projection of 18th century city views,
/// today called Panini), so a tree at the edge is not stretched sideways.
///
/// Coordinates here are tangents measured from the lens axis. Level sliding is part of the
/// projection matrix. The curve is not a matrix: the scene is rendered <see cref="Margin"/>
/// wider and <see cref="StorybookPass"/> bends it while it picks its pixels.
/// </summary>
public static class StorybookLensLaw
{
    public const float NarrowDegrees = 58f, FullCurve = .45f;
    private static readonly float NarrowHalf = MathF.Tan(NarrowDegrees * MathF.PI / 360f);
    /// <summary>From here in the lens stays narrow, so a close look at a face is not bent.</summary>
    private const float Near = 3.5f;
    /// <summary>At full depth, how much of a scroll outwards opens the lens instead of backing the eye off.</summary>
    private const float FullPull = .8f;
    // About 103 degrees. Beyond it the sides tear, so the eye has to back off after all.
    private const float WidestHalf = 1.25f;
    /// <summary>The body's share of the picture and the height of the horizon, as in the study.</summary>
    public const float BodyFraming = 4.75f, HorizonRise = .37f;
    // Past this the lens starts to follow the look. A level lens cannot frame a view from above.
    private const float LevelReach = 24f * MathF.PI / 180f;

    /// <summary>
    /// The wheel says how large the body is on the picture, as a distance through the narrow lens.
    /// How fast everything BEHIND the body shrinks depends on one thing only: how close the eye is.
    /// An eye that backs off with the wheel has lost the whole effect at the usual playing zoom, so
    /// most of a scroll opens the lens and the eye stays near.
    /// </summary>
    /// <returns>Yards from the eye to the body, and the lens in vertical degrees.</returns>
    public static (float Boom, float Degrees) At(float warp, float zoom)
    {
        float boom = zoom <= Near ? zoom
            : zoom * MathF.Pow(Near / zoom, FullPull * Math.Clamp(warp, 0f, 1f));
        float half = boom <= 0f ? NarrowHalf : NarrowHalf * zoom / boom;
        if (half > WidestHalf) (boom, half) = (NarrowHalf * zoom / WidestHalf, WidestHalf);
        return (boom, MathF.Atan(half) * 360f / MathF.PI);
    }

    // A fixed lens compensates at framing time, then lets the wheel, saved
    // views and collision all work in actual yards, including first person.
    public static (float Boom, float Degrees) Profile(int fov, float warp, float zoom)
    {
        return Fixed(fov) ? (zoom, fov) : At(warp, zoom);
    }

    private static bool Fixed(int fov) => fov is 32 or 38 or 44 or 50 or 82;

    public static float Framing(int fov) => Fixed(fov) ? 5.27f / MathF.Tan(fov * MathF.PI / 360f) : FramedZoom;

    /// <summary>The zoom that gives the body its share of the study's picture.</summary>
    public static float FramedZoom => BodyFraming / NarrowHalf;

    /// <summary>How much of a look elevation the slide carries. The lens axis tilts by the rest.</summary>
    public static float Slide(float lookElevation, float level)
    {
        float t = lookElevation / LevelReach;
        t *= t;
        return level * lookElevation / MathF.Pow(1f + t * t, .25f);
    }

    /// <summary>Flat to curved: the factor for a point at horizontal tangent <paramref name="x"/>.</summary>
    public static float Shrink(float x, float curve)
    {
        float cos = 1f / MathF.Sqrt(1f + x * x);
        return (curve + 1f) * cos / (curve + cos);
    }

    /// <summary>Curved to flat, the exact inverse of <see cref="Shrink"/>.</summary>
    public static float Stretch(float x, float curve)
    {
        float k = x / (curve + 1f);
        k *= k;
        float root = MathF.Sqrt(MathF.Max(0f, k * k * curve * curve - (k + 1f) * (k * curve * curve - 1f)));
        float cos = MathF.Max((root - k * curve) / (k + 1f), .02f);
        return (curve + cos) / ((curve + 1f) * cos);
    }

    /// <summary>How much wider than the picture the scene has to be rendered to fill its corners.</summary>
    public static float Margin(float halfWidth, float curve) => curve <= 0f ? 1f : Stretch(halfWidth, curve);

    /// <summary>Rendered position to picture position, both in -1..1 with y up.</summary>
    public static Vector2 Bend(Vector2 ndc, float halfWidth, float curve, float slide)
    {
        if (curve <= 0f) return ndc;
        float margin = Margin(halfWidth, curve);
        float k = margin * Shrink(ndc.X * margin * halfWidth, curve);
        return new Vector2(ndc.X * k, (ndc.Y + slide) * k - slide);
    }

    /// <summary>Picture position to rendered position.</summary>
    public static Vector2 Unbend(Vector2 ndc, float halfWidth, float curve, float slide)
    {
        if (curve <= 0f) return ndc;
        float k = Stretch(ndc.X * halfWidth, curve) / Margin(halfWidth, curve);
        return new Vector2(ndc.X * k, (ndc.Y + slide) * k - slide);
    }
}
