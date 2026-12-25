namespace MSUIClient.Engine;

/// <summary>
/// The Video options' screen brightness. 1.12's Gamma slider runs -0.5..0.5 in steps of 0.1 and
/// drives the display ramp <c>out = in ^ (1 - slider)</c>, so 0 is the finished picture untouched
/// and a positive value lifts the dark end while black and white stay where they are.
/// </summary>
public static class ScreenBrightnessLaw
{
    public const float Minimum = -0.5f, Maximum = 0.5f, Neutral = 0f;

    public static float Clamp(float brightness)
        => float.IsFinite(brightness) ? Math.Clamp(brightness, Minimum, Maximum) : Neutral;

    /// <summary>What the slider stores: steps of 0.05, so 0 can be found again by hand.</summary>
    public static float Step(float brightness) => Clamp(MathF.Round(brightness * 20f) / 20f);

    public static float Exponent(float brightness) => 1f - Clamp(brightness);

    /// <summary>At the neutral setting the pass does not run: the frame is not read or rewritten.</summary>
    public static bool Runs(float brightness) => Clamp(brightness) != Neutral;

    public static float Apply(float channel, float brightness)
        => Runs(brightness) ? MathF.Pow(Math.Clamp(channel, 0f, 1f), Exponent(brightness)) : channel;
}
