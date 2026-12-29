using System.Numerics;

namespace MSUIClient.Engine.UI;

/// <summary>Layout and slider arithmetic of the small Storybook pane, in unscaled UI units.</summary>
public static class StorybookPaneLaw
{
    public const float Width = 212f, Pad = 12f, Title = 24f, Checks = 24f, Slider = 32f, Buttons = 21f, Knob = 32f, Grip = 12f;
    public const int Sliders = 5;

    public static Vector2 Size => new(Width, Title + Checks + Sliders * Slider + Buttons + Pad);

    /// <summary>Left edge, a little above the middle: clear of the unit frames, chat and quests.</summary>
    public static Vector2 Origin(Vector2 display, Vector2 moved)
    {
        Vector2 room = Vector2.Max(display - Size, Vector2.Zero);
        return Vector2.Clamp(new Vector2(16f, room.Y * .42f) + moved, Vector2.Zero, room);
    }

    /// <summary>How far along its track the knob stands, 0 to 1.</summary>
    public static float Along(float value, float low, float high) => Math.Clamp((value - low) / (high - low), 0f, 1f);

    /// <summary>The value under the pointer, on a whole step so every reading can be found again.</summary>
    public static float Value(float along, float low, float high, float step) =>
        Math.Clamp(low + MathF.Round(Math.Clamp(along, 0f, 1f) * (high - low) / step) * step, low, high);
}
