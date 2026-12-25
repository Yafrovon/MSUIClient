namespace MSUIClient.Engine.UI;

/// <summary>
/// Which characters the chat face is baked with. The shipped ARIALN carries Cyrillic and the client
/// draws it; an installation whose ARIALN does not borrows those letters from a font already on this
/// computer. The other faces have none, and a character a face lacks is drawn as nothing.
/// </summary>
public static class ChatGlyphLaw
{
    public const ushort CyrillicFirst = 0x0400;
    public const ushort CyrillicLast = 0x04FF;

    /// <summary>The letter that tells whether a face has the alphabet at all.</summary>
    private const ushort Probe = 0x0430;

    private static readonly string[] SystemFaces = ["arialn.ttf", "arial.ttf", "tahoma.ttf", "segoeui.ttf"];

    /// <summary>The shared ranges with Cyrillic before the closing zero.</summary>
    public static ushort[] ChatRanges(IReadOnlyList<ushort> shared) =>
        [.. shared.TakeWhile(value => value != 0), CyrillicFirst, CyrillicLast, 0];

    /// <summary>The font to borrow Cyrillic from, or null when the face has it or nothing here does.</summary>
    public static string? Lender(byte[] face, string fontFolder, Func<string, byte[]?> read)
    {
        if (HasGlyph(face, Probe)) return null;
        foreach (string leaf in SystemFaces)
        {
            string path = Path.Combine(fontFolder, leaf);
            if (read(path) is { } data && HasGlyph(data, Probe)) return path;
        }
        return null;
    }

    /// <summary>Whether a TTF's format 4 character map covers the code point.</summary>
    public static bool HasGlyph(byte[] ttf, ushort codepoint)
    {
        try
        {
            for (int table = 0; table < U16(ttf, 4); table++)
            {
                int entry = 12 + table * 16;
                if (U32(ttf, entry) != 0x636D6170) continue; // 'cmap'
                int cmap = U32(ttf, entry + 8);
                for (int i = 0; i < U16(ttf, cmap + 2); i++)
                {
                    int map = cmap + U32(ttf, cmap + 8 + i * 8);
                    if (U16(ttf, map) == 4 && Covers(ttf, map, codepoint)) return true;
                }
            }
        }
        catch (IndexOutOfRangeException) { }
        return false;
    }

    private static bool Covers(byte[] ttf, int map, ushort codepoint)
    {
        int doubled = U16(ttf, map + 6);
        int ends = map + 14, starts = ends + doubled + 2, deltas = starts + doubled, offsets = deltas + doubled;
        for (int i = 0; i < doubled; i += 2)
        {
            if (codepoint > U16(ttf, ends + i)) continue;
            int start = U16(ttf, starts + i);
            if (codepoint < start) return false;
            int offset = U16(ttf, offsets + i);
            int glyph = offset == 0 ? codepoint : U16(ttf, offsets + i + offset + (codepoint - start) * 2);
            return glyph != 0 && (ushort)(glyph + U16(ttf, deltas + i)) != 0;
        }
        return false;
    }

    private static int U16(byte[] data, int at) => (data[at] << 8) | data[at + 1];
    private static int U32(byte[] data, int at) => (U16(data, at) << 16) | U16(data, at + 2);
}
