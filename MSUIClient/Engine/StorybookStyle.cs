using System.Numerics;

namespace MSUIClient.Engine;

/// <summary>Independent additions to the original illustration. All amounts are fractions.
/// Quality 0 halves the painting resolution, 1 uses a shorter filter, 2 is full detail.</summary>
public sealed class StorybookStyle
{
    public float Air { get; set; } = 1f;
    public float Light { get; set; } = 1f;
    public float Contact { get; set; } = 1f;
    public float Terrain { get; set; } = 1f;
    public float Roads { get; set; } = 1f;
    public float Foliage { get; set; } = 1f;
    public float Masonry { get; set; } = 1f;
    public float Figures { get; set; } = 1f;
    public float Palette { get; set; } = 1f;
    public float Finish { get; set; } = 1f;
    public float SoftPixels { get; set; } = 1f;
    public float Scenery { get; set; } = 1f;
    public float SunShadows { get; set; } = 1f;
    public bool Understory { get; set; }
    public bool Patina { get; set; } = true;
    public int Quality { get; set; } = 2;
    public int Fov { get; set; } // 0 keeps the original variable lens

    public static StorybookStyle Original() => new()
    {
        Air = 0, Light = 0, Contact = 0, Terrain = 0, Roads = 0, Foliage = 0,
        Masonry = 0, Figures = 0, Palette = 0, Finish = 0, SoftPixels = 0, Scenery = 0, SunShadows = 0, Patina = false
    };

    public static float Amount(float value) => Math.Clamp(value, 0f, 1f);

    public (Vector3 Sun, Vector3 Ambient) Lighting(Vector3 sun, Vector3 ambient, float daylight)
    {
        float t = Amount(Light) * Amount(daylight);
        return (sun * Vector3.Lerp(Vector3.One, new Vector3(1.24f, 1.18f, 1.07f), t),
                ambient * Vector3.Lerp(Vector3.One, new Vector3(.76f, .81f, .88f), t));
    }
}
