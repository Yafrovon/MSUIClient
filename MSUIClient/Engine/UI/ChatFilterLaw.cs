using System.Text;
using System.Text.RegularExpressions;
using MSUIClient.Formats;

namespace MSUIClient.Engine.UI;

/// <summary>1.12's chat filters: which lines they look at and how a pattern reads.</summary>
public static class ChatFilterLaw
{
    // The client's own word and space classes; .NET's differ outside ASCII.
    private const string Word = @"0-9A-Z_a-z\xC0-\xD6\xD8-\xDD\xDF-\xF6\xF8-\xFF";
    private const string Space = @"\t\n\f\r \xA0";
    private const string Edge = $"(?:(?<=[{Word}])(?![{Word}])|(?<![{Word}])(?=[{Word}]))";

    /// <summary>
    /// Only what another player typed. Your own lines, orders and commands keep their words, and a
    /// creature's or the server's text is never touched.
    /// </summary>
    public static bool Covers(ChatFrameLaw.MsgType type, bool ownLine) => !ownLine && type is
        ChatFrameLaw.MsgType.Say or ChatFrameLaw.MsgType.Party or ChatFrameLaw.MsgType.Raid or
        ChatFrameLaw.MsgType.Guild or ChatFrameLaw.MsgType.Officer or ChatFrameLaw.MsgType.Yell or
        ChatFrameLaw.MsgType.Whisper or ChatFrameLaw.MsgType.Emote or ChatFrameLaw.MsgType.Channel or
        ChatFrameLaw.MsgType.Afk or ChatFrameLaw.MsgType.Dnd or ChatFrameLaw.MsgType.RaidWarning or
        ChatFrameLaw.MsgType.Battleground;

    /// <summary>
    /// A shipped pattern for .NET: the word edges <c>\&lt;</c>, <c>\&gt;</c> and <c>\b</c> and the
    /// space class take the client's own character sets, everything else is the same language.
    /// </summary>
    public static string Translate(string pattern)
    {
        var text = new StringBuilder(pattern.Length + 64);
        bool inClass = false;
        for (int i = 0; i < pattern.Length; i++)
        {
            char c = pattern[i];
            if (c == '\\' && i + 1 < pattern.Length)
            {
                char next = pattern[++i];
                if (!inClass && next is '<' or '>' or 'b') text.Append(Edge);
                else if (next == 's') text.Append(inClass ? Space : $"[{Space}]");
                else text.Append('\\').Append(next);
                continue;
            }
            if (c == '[') inClass = true;
            else if (c == ']') inClass = false;
            text.Append(c);
        }
        return text.ToString();
    }

    /// <summary>
    /// The characters of a line that are link and colour markup, not words. A matched word may
    /// include a link's name but never its codes, so a masked line still draws and clicks.
    /// </summary>
    public static bool[] Markup(string text)
    {
        var codes = new bool[text.Length];
        for (int i = 0; i + 1 < text.Length; i++)
        {
            if (text[i] != '|') continue;
            int end = text[i + 1] switch
            {
                'c' => Math.Min(text.Length, i + 10),
                'H' => text.IndexOf("|h", i + 2, StringComparison.Ordinal) is >= 0 and var close ? close + 2 : text.Length,
                _ => i + 2,
            };
            for (int k = i; k < end; k++) codes[k] = true;
            i = end - 1;
        }
        return codes;
    }
}

/// <summary>
/// The compiled lists. Each masked character becomes the next of a fixed run of symbols, and the
/// run carries on from one word and one line to the next.
/// </summary>
public sealed class ChatFilter
{
    private const string Symbols = "!@#$%^&*";
    private readonly Regex[] _profanity, _spam;
    private int _symbol;

    public ChatFilter(ChatFilterCatalog lists)
    {
        _profanity = Compile(lists.Profanity);
        _spam = Compile(lists.Spam);
    }

    public int ProfanityCount => _profanity.Length;
    public int SpamCount => _spam.Length;

    /// <summary>A row that is not a valid expression is skipped, as the original does.</summary>
    private static Regex[] Compile(IReadOnlyList<string> patterns)
    {
        var compiled = new List<Regex>(patterns.Count);
        foreach (string pattern in patterns)
            try { compiled.Add(new Regex(ChatFilterLaw.Translate(pattern), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)); }
            catch (ArgumentException) { }
        return [.. compiled];
    }

    public bool IsSpam(string text) => _spam.Any(pattern => pattern.IsMatch(text));

    public string Mask(string text)
    {
        char[]? masked = null;
        bool[]? markup = null;
        foreach (Regex pattern in _profanity)
        {
            // Each pattern reads what the ones before it left.
            string subject = masked is null ? text : new string(masked);
            foreach (Match match in pattern.Matches(subject))
            {
                masked ??= text.ToCharArray();
                markup ??= ChatFilterLaw.Markup(text);
                for (int i = match.Index; i < match.Index + match.Length; i++)
                    if (!markup[i]) masked[i] = Symbols[_symbol++ & 7];
            }
        }
        return masked is null ? text : new string(masked);
    }
}
