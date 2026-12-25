namespace MSUIClient.World;

/// <summary>
/// How far along its close-to-far colours a water vertex sits. The map stores one depth byte per
/// water vertex; a river or lake reaches its far colour at 42 of 255, the ocean only at the full
/// 255, which is why the sea darkens over a much longer slope than a lake does.
/// </summary>
public static class LiquidDepthLaw
{
    public const float RiverFullByte = 42f, OceanFullByte = 255f;

    /// <summary>Marks a surface that carries no depth byte (a building's pool).</summary>
    public const float NoByte = -1f;

    /// <summary>The depth-rate slider's neutral position: there the data is used as it is.</summary>
    public const float NeutralRate = 0.12f;

    public static float Ramp(byte depth, bool ocean)
        => MathF.Min(depth / (ocean ? OceanFullByte : RiverFullByte), 1f);

    /// <summary>What the shader draws: the authored ramp times the slider, or the old
    /// yards curve where nothing is authored.</summary>
    public static float Drawn(float ramp, float depthYards, float rate) => ramp >= 0f
        ? Math.Clamp(ramp * rate / NeutralRate, 0f, 1f)
        : 1f - MathF.Exp(-MathF.Max(depthYards, 0f) * rate);
}
