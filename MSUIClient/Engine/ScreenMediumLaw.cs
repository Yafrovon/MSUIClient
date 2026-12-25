using System.Numerics;

namespace MSUIClient.Engine;

/// <summary>The whole-screen look of being under water or dead, beside the zone glow.</summary>
public static class ScreenMediumLaw
{
    /// <summary>How much of the blurred picture veils the sharp one while the eye is in a liquid.</summary>
    public const float LiquidHaze = 84f / 255f;

    public const float WaveCells = 128f, WaveVerticalScale = 0.88f, WavePixels = 3f;
    public const float WaveRotation = MathF.PI / 18f;
    private const double WavePeriodU = 3.174, WavePeriodV = 2.805;

    /// <summary>The wave's two slow scrolls, 0..1, on a real clock.</summary>
    public static Vector2 WavePhase(double seconds) => new(
        (float)(seconds % WavePeriodU / WavePeriodU), (float)(seconds % WavePeriodV / WavePeriodV));

    /// <summary>The wobble at a screen point, in pixels.</summary>
    public static Vector2 WaveOffset(Vector2 uv, Vector2 screen, Vector2 phase)
    {
        (float s, float c) = MathF.SinCos(WaveRotation);
        float u = (c * uv.X - s * uv.Y) * screen.X / WaveCells + phase.X;
        float v = (s * uv.X + c * uv.Y) * WaveVerticalScale * screen.Y / WaveCells + phase.Y;
        return new Vector2(MathF.Sin(u * MathF.Tau), MathF.Sin(v * MathF.Tau)) * WavePixels;
    }

    /// <summary>
    /// Death's grade: the glowed picture becomes its own brightness, tinted most in the middle
    /// greys. Black stays black and white stays white.
    /// </summary>
    public static Vector3 Death(Vector3 glowed)
    {
        float luma = Math.Clamp(Vector3.Dot(glowed, new Vector3(0.299f, 0.587f, 0.144f)), 0f, 1f);
        float tint = Math.Clamp(4f * luma * (1f - luma), 0f, 1f);
        return Vector3.Min(new Vector3(luma) + new Vector3(83f, 147f, 168f) / 255f * tint, Vector3.One);
    }
}
