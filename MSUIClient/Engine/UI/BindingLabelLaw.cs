using Silk.NET.Input;

namespace MSUIClient.Engine.UI;

/// <summary>
/// The short key text on an action button (GetBindingText with its abbreviation flag): s-, c-, a-
/// for one modifier, a dot for two or more, and the KEY_ names of GlobalStrings.
/// </summary>
public static class BindingLabelLaw
{
    public const string ManyModifiers = "·";
    /// <summary>ActionButtonTemplate's HotKey box.</summary>
    public const float BoxWidth = 36f;

    /// <param name="globalString">A GlobalStrings value, or null/empty when there is none.</param>
    /// <param name="layoutName">What the player's keyboard layout prints on that key, or null.</param>
    public static string Short(in BindingChord chord, Func<string, string?> globalString,
        Func<Key, string?> layoutName)
    {
        if (!chord.IsBound || BindingChordLaw.IsModifierOnly(chord)) return "";
        int modifiers = (chord.Alt ? 1 : 0) + (chord.Control ? 1 : 0) + (chord.Shift ? 1 : 0);
        if (modifiers > 1) return ManyModifiers;
        string prefix = chord.Alt ? "a-" : chord.Control ? "c-" : chord.Shift ? "s-" : "";
        string token = BindingChordLaw.Canonical(new BindingChord(chord.Key, Pointer: chord.Pointer));
        string? name = chord.Pointer == BindingPointerKey.None && HasLayoutName(chord.Key)
            ? layoutName(chord.Key) : null;
        if (string.IsNullOrEmpty(name)) name = globalString("KEY_" + token);
        return prefix + (string.IsNullOrEmpty(name) ? token : name);
    }

    /// <summary>
    /// The text to draw. A slot with no key borrows the place for a red dot while its spell is out
    /// of range, otherwise nothing would show it.
    /// </summary>
    public static string ForButton(string label, bool outOfRange, Func<string, float> width)
    {
        if (label.Length == 0) return outOfRange ? ManyModifiers : "";
        while (label.Length > 1 && width(label) > BoxWidth) label = label[..^1];
        return label;
    }

    /// <summary>Keys whose print depends on the layout. The keypad does not: its "1" would read as
    /// the number row.</summary>
    public static bool HasLayoutName(Key key) => key is >= Key.A and <= Key.Z or
        >= Key.Number0 and <= Key.Number9 or Key.Minus or Key.Equal or Key.LeftBracket or
        Key.RightBracket or Key.BackSlash or Key.Semicolon or Key.Apostrophe or Key.Comma or
        Key.Period or Key.Slash or Key.GraveAccent or Key.World1 or Key.World2;
}
