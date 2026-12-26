using System.Numerics;

namespace MSUIClient.Engine;

/// <summary>
/// How Storybook treats the time of day. The painting is always made from the place's own light at
/// noon, where grass, stone and cloth have their full range, and the hour is laid over it afterwards.
/// Painting the client's night directly leaves a handful of near-black steps, which reads as camouflage.
/// </summary>
public static class StorybookHourLaw
{
    /// <summary>The darkest the painting gets, as a share of its daylight.</summary>
    public const float Moonlit = .52f;
    private static readonly Vector3 Weights = new(.213f, .715f, .072f);
    private static readonly Vector3 Moon = new(.63f, .95f, 1.55f);

    /// <param name="now">Ambient plus sun as they are, on ground lit at an angle.</param>
    /// <param name="noon">The same place at noon.</param>
    /// <param name="night">0 by day, 1 at night.</param>
    /// <param name="outdoors">0 in a building or cave, whose light does not follow the sky.</param>
    /// <returns>Relight: scene colour to noon colour. Mood: noon painting to this hour's.</returns>
    public static (Vector3 Relight, Vector3 Mood) At(Vector3 now, Vector3 noon, float night, float outdoors)
    {
        now = Vector3.Max(now, new Vector3(.02f));
        noon = Vector3.Max(noon, new Vector3(.02f));
        Vector3 relight = Vector3.Clamp(noon / now, new Vector3(.6f), new Vector3(9f));
        Vector3 ratio = now / noon;
        float level = Vector3.Dot(ratio, Weights);
        // Evening colour comes from the zone. The moon is always the same cool silver.
        Vector3 tint = Vector3.Clamp(ratio / level, new Vector3(.55f), new Vector3(1.7f));
        tint = Vector3.Lerp(Vector3.One, tint, .65f);       // the ramps are warm already
        tint = Vector3.Lerp(tint, Moon, night * .85f);
        tint /= Vector3.Dot(tint, Weights);
        float light = float.Lerp(Moonlit, 1f, Math.Clamp((level - .22f) / .68f, 0f, 1f));
        return (Vector3.Lerp(Vector3.One, relight, outdoors), Vector3.Lerp(Vector3.One, tint * light, outdoors));
    }

    /// <summary>Ambient and sun together on open ground.</summary>
    public static Vector3 OpenGround(Vector3 ambient, Vector3 sun) => ambient + sun * .62f;
}
