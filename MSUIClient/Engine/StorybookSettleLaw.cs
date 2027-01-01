using System.Numerics;

namespace MSUIClient.Engine;

/// <summary>
/// Smooth edges without blur. Each frame is drawn with the lens moved by a fraction of a pixel, and
/// storybook-settle.frag lays the paintings over each other. After eight frames every pixel has been
/// looked at from eight places, which is what it takes to know how much of it a roof covers.
/// </summary>
public static class StorybookSettleLaw
{
    public const int Round = 8;
    /// <summary>How much of the settled picture each new painting makes up.</summary>
    public const float Share = .09f;
    /// <summary>A jump this far in one frame is a teleport, not a run.</summary>
    public const float Leap = 8f;

    /// <summary>Where frame <paramref name="frame"/> looks inside its pixel, -.5 to .5 each way: a Halton
    /// sequence, whose every few steps already cover the pixel evenly.</summary>
    public static Vector2 Within(int frame)
    {
        int i = (frame % Round + Round) % Round + 1;
        return new Vector2(Halton(i, 2) - .5f, Halton(i, 3) - .5f);
    }

    private static float Halton(int i, int radix)
    {
        float value = 0f, part = 1f;
        for (; i > 0; i /= radix) value += (part /= radix) * (i % radix);
        return value;
    }
}
