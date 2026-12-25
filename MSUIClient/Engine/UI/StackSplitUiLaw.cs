using System.Numerics;

namespace MSUIClient.Engine.UI;

/// <summary>Build-5875 StackSplitFrame geometry and spinner state transitions.</summary>
public static class StackSplitUiLaw
{
    public readonly record struct ScreenRect(Vector2 Min, Vector2 Size)
    {
        public Vector2 Max => Min + Size;
    }

    public static readonly Vector2 FrameSize = new(172f, 96f);
    public static readonly Vector2 PlateUvMax = new(.671875f, .75f);
    public static readonly Vector2 ArrowSize = new(16f, 16f);
    public static readonly Vector2 LeftArrow = new(11f, 22f);
    public static readonly Vector2 RightArrow = new(150f, 22f);
    public static readonly Vector2 CountRightEdge = new(122f, 24f);
    /// <summary>The coin beside the number when the frame counts money (CoinPickupFrame).</summary>
    public static readonly Vector2 CoinIcon = new(124f, 21f);
    public static readonly Vector2 ButtonSize = new(64f, 24f);
    public static readonly Vector2 OkayButton = new(19f, 52f);
    public static readonly Vector2 CancelButton = new(91f, 52f);

    public const string PlatePath = @"Interface\MoneyFrame\UI-MoneyFrame";
    public const string LeftArrowStem = @"Interface\MoneyFrame\Arrow-Left";
    public const string RightArrowStem = @"Interface\MoneyFrame\Arrow-Right";

    /// <summary>BOTTOMRIGHT of the frame is attached to TOPRIGHT of its owner item button.</summary>
    public static Vector2 Origin(Vector2 ownerTopRight, float scale) =>
        ownerTopRight - FrameSize * scale;

    public static ScreenRect Frame(Vector2 ownerTopRight, float scale) =>
        new(Origin(ownerTopRight, scale), FrameSize * scale);

    public static Vector2 Point(Vector2 frameMinimum, Vector2 logicalPoint, float scale) =>
        frameMinimum + logicalPoint * scale;

    public static ScreenRect Arrow(Vector2 frameMinimum, bool left, float scale) =>
        new(Point(frameMinimum, left ? LeftArrow : RightArrow, scale), ArrowSize * scale);

    public static int Clamp(int count, int maximum) => Math.Clamp(count, 1, Math.Max(1, maximum));

    public static (int Count, bool Typed) AppendDigit(
        int count, bool typed, int digit, int maximum)
    {
        if (digit is < 0 or > 9) return (Clamp(count, maximum), typed);
        long candidate = typed ? (long)count * 10 + digit : digit;
        if (candidate < 1) return (Clamp(count, maximum), typed);
        return ((int)Math.Clamp(candidate, 1, Math.Max(1, maximum)), true);
    }

    public static (int Count, bool Typed) Backspace(int count, int maximum)
    {
        int shortened = count / 10;
        return shortened < 1 ? (1, false) : (Clamp(shortened, maximum), true);
    }
}
