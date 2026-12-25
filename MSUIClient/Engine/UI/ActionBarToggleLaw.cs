namespace MSUIClient.Engine.UI;

/// <summary>
/// Which of the four extra action bars are up. The server keeps one byte per character
/// (PLAYER_FIELD_BYTES byte 2, CMSG_SET_ACTIONBAR_TOGGLES); 1.12 uses its low four bits. This client
/// also sets <see cref="Chosen"/>, which the server stores untouched, so that "all four off" can be
/// told from a character that never chose. Until a choice is made the bars follow the older MSUI
/// rule: the bottom two always, a side bar once something is on it.
/// </summary>
public static class ActionBarToggleLaw
{
    public const int BarCount = 4;
    public const byte BottomLeft = 0x1, BottomRight = 0x2, Right = 0x4, RightTwo = 0x8;
    public const byte Chosen = 0x80;

    public static byte Bit(int bar) => (byte)(1 << Math.Clamp(bar, 0, BarCount - 1));

    public static bool HasChoice(byte stored) => (stored & Chosen) != 0;

    /// <param name="bar">0 bottom left, 1 bottom right, 2 right, 3 right two.</param>
    /// <param name="populated">Whether the bar holds an action for the body being driven.</param>
    public static bool Visible(byte stored, int bar, bool populated) =>
        (stored & Bit(bar)) != 0 || !HasChoice(stored) && (bar < 2 || populated);

    /// <summary>The byte to send when one bar is switched. The other three keep what is on screen.</summary>
    public static byte Toggle(byte stored, int bar, bool on, Func<int, bool> populated)
    {
        byte next = Chosen;
        for (int i = 0; i < BarCount; i++)
            if (i == bar ? on : Visible(stored, i, populated(i))) next |= Bit(i);
        return next;
    }

    /// <summary>Empty wells: while something is being placed, or always when the player asks.</summary>
    public static bool ShowGrid(bool cursorPayloadHeld, bool alwaysShow) => cursorPayloadHeld || alwaysShow;
}
