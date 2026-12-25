using System.Numerics;

namespace MSUIClient.World;

/// <summary>
/// Where the VISIBLE sun, moon and stars are and how strongly they show, from 1.12's own day
/// tables. This is drawing only. The light that falls on the world keeps its separate,
/// never-setting direction (WorldAtmosphere.SunDirection) and is not touched by anything here.
/// </summary>
public static class CelestialLaw
{
    private readonly record struct Key(float Day, float Value);

    private const float Degree = MathF.PI / 180f;
    private const float Azimuth = 45f * Degree;

    // Angle from the zenith, in degrees; past 90 is below the horizon.
    private static readonly Key[] SunAngle =
        [new(0.2291667f, 100f), new(0.4965278f, 5f), new(0.5f, 5f), new(0.5034722f, 5f), new(0.8958333f, 100f)];
    private static readonly Key[] MoonAngle =
        [new(0f, 35f), new(0.003472f, 35f), new(0.166667f, 100f), new(0.916667f, 100f), new(0.996528f, 35f)];
    private static readonly Key[] SunScale =
        [new(0.25f, 2f), new(0.28125f, 1f), new(0.84375f, 1f), new(0.875f, 2f)];
    private static readonly Key[] MoonScale =
        [new(0.041667f, 1f), new(0.166667f, 1.5f), new(0.916667f, 1.5f), new(0.999306f, 1f)];
    private static readonly Key[] Stars =
        [new(0f, 1f), new(0.125f, 1f), new(0.1875f, 0f), new(0.9375f, 0f)];
    private static readonly Key[] SunFlare =
        [new(0.2708333f, 0f), new(0.3125f, 1f), new(0.8125f, 1f), new(0.875f, 0f)];
    private static readonly Key[] MoonFlare =
        [new(0.0833333f, 1f), new(0.1354167f, 0f), new(0.9479167f, 0f), new(0.999306f, 1f)];

    public const float SunRise = 4f, MoonRise = 1f / 0.33f, FlareFall = 1f / 0.66f;
    public const float GlareDistance = 12f;

    /// <summary>Direction TO the sun, world space, Z up.</summary>
    public static Vector3 SunDirection(float hours) => Direction(Sample(SunAngle, hours));
    public static Vector3 MoonDirection(float hours) => Direction(Sample(MoonAngle, hours));

    /// <summary>Disc width as a share of its distance.</summary>
    public static float SunSize(float hours) => 0.0833f * Sample(SunScale, hours);
    public static float MoonSize(float hours) => 0.0833f * 1.75f * Sample(MoonScale, hours);
    public static float MoonGlareSize(float hours) => 2f * Sample(MoonScale, hours);
    public static float SunFlareStrength(float hours) => Sample(SunFlare, hours);
    public static float MoonFlareStrength(float hours) => Sample(MoonFlare, hours);

    /// <summary>The star dome's alpha, as the byte the client makes of it; the last step is none.</summary>
    public static float StarAlpha(float hours)
    {
        float level = MathF.Truncate(Sample(Stars, hours) * 254f + 1f);
        return level < 2f ? 0f : level / 255f;
    }

    /// <summary>A disc fades in over the first two degrees above the horizon.</summary>
    public static float HorizonFade(float sinElevation) => Math.Clamp(30f * sinElevation, 0f, 1f);

    /// <summary>A storm covers the bodies as it builds.</summary>
    public static float StormAlpha(float stormBlend)
        => stormBlend <= 0f ? 1f : MathF.Floor(255f * (1f - MathF.Min(stormBlend, 1f))) / 255f;

    /// <summary>How squarely the camera looks at the body: 0 past about 45 degrees, 1 dead on.</summary>
    public static float Facing(Vector3 forward, Vector3 toBody)
        => Math.Clamp((Vector3.Dot(forward, toBody) - 0.7f) / 0.3f, 0f, 1f);

    /// <summary>What a glare tends to. <paramref name="cloud"/> is the coverage in front of the
    /// body: cloud dims the sun's, while the moon's halo shows best in thin cloud.</summary>
    public static float GlareTarget(float dayStrength, float sinElevation, float cloud, bool moon,
        float visibleShare)
    {
        float t = Math.Clamp(sinElevation / 0.035f, 0f, 1f);
        float open = moon ? 1f - MathF.Abs(2f * (cloud - 0.5f)) : 1f - cloud;
        return dayStrength * t * t * (3f - 2f * t) * open * visibleShare;
    }

    public static float Slew(float current, float target, float rise, float seconds)
        => current + Math.Clamp(target - current, -FlareFall * seconds, rise * seconds);

    private static Vector3 Direction(float degrees)
    {
        (float s, float c) = MathF.SinCos(degrees * Degree);
        return new Vector3(s * MathF.Cos(Azimuth), s * MathF.Sin(Azimuth), c);
    }

    /// <summary>Straight lines between keys, wrapping over midnight.</summary>
    private static float Sample(Key[] keys, float hours)
    {
        float day = hours / 24f;
        day -= MathF.Floor(day);
        int next = 0;
        while (next < keys.Length && keys[next].Day < day) next++;
        Key b = keys[next % keys.Length], a = keys[(next + keys.Length - 1) % keys.Length];
        float span = b.Day - a.Day, into = day - a.Day;
        if (span <= 0f) span += 1f;
        if (into < 0f) into += 1f;
        return a.Value + (b.Value - a.Value) * Math.Clamp(into / span, 0f, 1f);
    }
}
