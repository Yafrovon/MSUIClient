using System.Text;
using MSUIClient.Formats;

namespace MSUIClient.Engine.UI;

/// <summary>
/// The tip of the day on the way into the world. The stored number is the NEXT row to show, it
/// walks the table in file order, and a number past the end starts over.
/// </summary>
public static class GameTipLaw
{
    public const string MpqPath = @"DBFilesClient\GameTips.dbc";
    public const float FontHeight = 0.018f;      // of the window height
    public const float LineSpacing = 0.005f;     // of the window height, between lines
    public const float Bottom = 0.1f;            // of the window height, below the last line
    public const float WrapWidth = 515f / 768f;  // of the window height
    public const float ShadowOffset = 0.001f;    // of the window size
    public const uint BodyColor = 0xd7c8c8c8;    // ARGB

    public readonly record struct Word(string Text, uint Color);

    public static IReadOnlyList<string> Read(byte[]? data)
    {
        if (data is null || DbcFile.Parse(data) is not { } dbc) return [];
        var tips = new List<string>(dbc.RecordCount);
        for (int row = 0; row < dbc.RecordCount; row++) tips.Add(dbc.GetLocalizedString(row, 1));
        return tips;
    }

    /// <summary>The row to show and the number to store. Null row when there is nothing to show;
    /// the stored number then stays as it is.</summary>
    public static (int? Row, int Next) Take(int stored, int count, bool enabled, uint characterLevel)
    {
        if (!enabled || count <= 0 || characterLevel == 0) return (null, stored);
        int row = stored < 0 || stored >= count ? 0 : stored;
        return (row, row + 1);
    }

    /// <summary>Words with the color each is drawn in, |cAARRGGBB and |r markup applied.</summary>
    public static List<Word> Words(string tip)
    {
        var words = new List<Word>();
        var current = new StringBuilder();
        uint color = BodyColor;
        void Flush()
        {
            if (current.Length > 0) words.Add(new Word(current.ToString(), color));
            current.Clear();
        }
        for (int i = 0; i < tip.Length; i++)
        {
            char c = tip[i];
            if (c == '|' && i + 9 < tip.Length && tip[i + 1] is 'c' or 'C' && uint.TryParse(
                    tip.AsSpan(i + 2, 8), System.Globalization.NumberStyles.HexNumber, null, out uint next))
            {
                Flush(); color = next; i += 9;
            }
            else if (c == '|' && i + 1 < tip.Length && tip[i + 1] is 'r' or 'R')
            {
                Flush(); color = BodyColor; i++;
            }
            else if (char.IsWhiteSpace(c)) Flush();
            else current.Append(c);
        }
        Flush();
        return words;
    }

    /// <summary>Break words into lines no wider than <paramref name="width"/>.</summary>
    public static List<List<Word>> Wrap(IReadOnlyList<Word> words, float width, float space,
        Func<string, float> measure)
    {
        var lines = new List<List<Word>>();
        float used = 0;
        foreach (Word word in words)
        {
            float w = measure(word.Text);
            if (lines.Count == 0 || used + space + w > width)
            {
                lines.Add([word]);
                used = w;
            }
            else
            {
                lines[^1].Add(word);
                used += space + w;
            }
        }
        return lines;
    }
}
