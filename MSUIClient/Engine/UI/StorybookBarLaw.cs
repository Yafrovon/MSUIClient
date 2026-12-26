using System.Numerics;

namespace MSUIClient.Engine.UI;

/// <summary>The Storybook bar: one 1024-wide stone plinth with twelve large spell slots. The micro
/// menu folds into two rows on the left and the bags into a block on the right, so the spells get
/// the room. Every control keeps its authored size times one of two scales, including drag targets.</summary>
public readonly record struct StorybookBarLaw(Vector2 TopLeft, float Scale)
{
    public const float Height = 89, RailHeight = 17;        // the rail keeps 4 for the frame under it
    public const float Rise = Height - 53;
    // The slots share this band. The experience rail lies below it.
    private const float BandTop = 5, BandMiddle = 36;
    private const float Side = .74f;                        // micro menu, bags, arrows
    private const int MenuColumns = 4;
    private const float MenuLeft = 8, MenuWidth = (26 * (MenuColumns - 1) + 29) * Side;
    private const float BagPitch = 39 * Side, BagsLeft = 1024 - 8 - BagPitch * 3, KeyLeft = BagsLeft - 21 * Side;
    private const float ArrowsLeft = KeyLeft - 6 - 34 * Side;
    private const float SlotsLeft = MenuLeft + MenuWidth + 9;
    private const float SlotUnits = 42 * 11 + 36;
    private const float Main = (ArrowsLeft - 3 - SlotsLeft) / SlotUnits;

    public float ButtonScale => Main * Scale;
    public float SideScale => Side * Scale;
    /// <summary>Labels grow a little with the slots, not by their full enlargement.</summary>
    public float TextScale => 1.2f * Scale;

    private Vector2 At(float x, float y) => TopLeft + new Vector2(x, y) * Scale;
    public Vector2 FirstButton => At(SlotsLeft, BandMiddle - 18 * Main);
    public Vector2 SlotsMin => At(SlotsLeft - 4, 2);
    public Vector2 SlotsSize => new Vector2(ArrowsLeft + 34 * Side - SlotsLeft + 6, Height - RailHeight - 3) * Scale;
    public Vector2 Arrow(bool up) => At(ArrowsLeft + 16 * Side, BandMiddle + (up ? -19 : 19));
    public Vector2 PageNumber => At(ArrowsLeft + 16 * Side, BandMiddle);
    public Vector2 Meter => At(KeyLeft + 5, 0);
    public Vector2 Rail => At(0, Height - RailHeight);

    // The authored 29x58 button has 18 clear pixels above its art. Tuck them behind the row above.
    public Vector2 Menu => At(MenuLeft, BandTop - 18 * Side);
    public static Vector2 MenuCell(int index) => new(index % MenuColumns * 26, index / MenuColumns * 42);
    public static Vector2 MenuSize => new(26 * (MenuColumns - 1) + 29, 58 + 42);

    /// <summary>Containers 4 to 1 in a square, the backpack (0) beside them.</summary>
    public Vector2 Bag(int container) => container == 0
        ? At(BagsLeft + BagPitch * 2 + 1, BandMiddle - 18 * Side)
        : At(BagsLeft + (4 - container) % 2 * BagPitch, BandTop + 2 + (4 - container) / 2 * (BagPitch + 1));
    public Vector2 Key => At(KeyLeft, BandMiddle - 19.5f * Side);
    public Vector2 BagsMin => At(KeyLeft - 1, 2);
    public Vector2 BagsSize => new Vector2(1024 - KeyLeft, Height - RailHeight - 3) * Scale;

    public bool ContainsButton(Vector2 pixel) =>
        MultiActionBarUiLaw.InHorizontalButton(pixel.X / ButtonScale, pixel.Y / ButtonScale,
            FirstButton.X / ButtonScale, FirstButton.Y / ButtonScale - 2);
}
