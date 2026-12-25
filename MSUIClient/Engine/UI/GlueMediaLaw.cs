using System.Net;
using System.Text;

namespace MSUIClient.Engine.UI;

/// <summary>A line of a movie's .sbt file.</summary>
public readonly record struct MovieCaption(double Start, double End, string Text);

public enum GluePageStyle { Body, Heading, Subheading }

/// <summary>One paragraph of credits.html or tos.html; an empty text is a blank line.</summary>
public readonly record struct GluePageBlock(GluePageStyle Style, int Align, string Text);

/// <summary>A paragraph's line after wrapping, at its height from the page's top.</summary>
public readonly record struct GluePageLine(GluePageStyle Style, int Align, string Text, float Top);

/// <summary>
/// The login screen's opening movies, credits and terms of use (1.12's MovieFrame, CreditsFrame and
/// TOSFrame), apart from their drawing: file names, captions, page text and timing. The texts come from
/// the player's archives.
/// </summary>
public static class GlueMediaLaw
{
    public const string CreditsPath = @"Data\Credits.html";
    public const string TermsPath = @"Data\tos.html";
    public const string CinematicsFolder = @"Interface\Cinematics";
    public const float CaptionFadeIn = 1f, CaptionFadeOut = 0.5f;
    /// <summary>The credits climb this many units of the 768-high screen a second.</summary>
    public const float CreditsRate = 40f;
    public const float CreditsFadeRate = 0.4f;

    /// <summary>What a click on Cinematics says when there is nothing to play.</summary>
    public const string MoviesMissing = "The opening movies were not found. Copy the Interface\\Cinematics " +
        "folder of a World of Warcraft 1.12 client into GameData\\Data.";
    public static string MovieUnplayable(string reason) => $"The opening movie cannot be played: {reason}.";
    public static string PageMissing(string name) => $"The {name} text is not in your game archives.";

    /// <summary>The two movies in playing order, small or large by the window's width.</summary>
    public static string[] MovieNames(float windowWidth) =>
        windowWidth < 1024f ? ["Logo_800", "WOW_Intro_800"] : ["Logo_1024", "WOW_Intro_1024"];

    /// <summary>
    /// The folders that may hold the movies, best first: beside the client's own archives (where
    /// setup-gamedata.ps1 -CopyFrom puts them), then an installed 1.12 client. The archives never
    /// hold the movies themselves.
    /// </summary>
    public static IEnumerable<string> MovieFolders(string clientDataPath, IEnumerable<string?> installs)
    {
        yield return Path.Combine(clientDataPath, CinematicsFolder);
        foreach (string? install in installs)
            if (!string.IsNullOrWhiteSpace(install))
                yield return Path.Combine(install, "Data", CinematicsFolder);
    }

    /// <summary>The files to play. A movie missing in the wanted size is taken in the other.</summary>
    public static List<string> FindMovies(IEnumerable<string> folders, float windowWidth,
        Func<string, bool> exists)
    {
        string[] wanted = MovieNames(windowWidth), other = MovieNames(windowWidth < 1024f ? 1024f : 800f);
        foreach (string folder in folders)
        {
            var found = new List<string>();
            for (int i = 0; i < wanted.Length; i++)
            {
                string first = Path.Combine(folder, wanted[i] + ".avi");
                string second = Path.Combine(folder, other[i] + ".avi");
                if (exists(first)) found.Add(first);
                else if (exists(second)) found.Add(second);
            }
            if (found.Count > 0) return found;
        }
        return [];
    }

    /// <summary>The opening movie before the login screen: only when asked for, and never in a scripted
    /// run or on top of a launch that skips the login screen.</summary>
    public static bool PlaysAtStart(bool asked, bool automated, bool atLogin) => asked && !automated && atLogin;

    /// <summary>
    /// Read an .sbt file: a line "HH:MM:SS:FF - HH:MM:SS:FF" and the caption under it, a frame being
    /// 41 ms. Any other line is passed over.
    /// </summary>
    public static List<MovieCaption> ParseCaptions(byte[]? file)
    {
        var captions = new List<MovieCaption>();
        if (file is null) return captions;
        string[] lines = Decode(file).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i + 1 < lines.Length; i++)
        {
            string[] ends = lines[i].Split(" - ");
            if (ends.Length != 2 || CaptionTime(ends[0]) is not double start ||
                CaptionTime(ends[1]) is not double end) continue;
            captions.Add(new MovieCaption(start, end, lines[++i].Trim()));
        }
        return captions;
    }

    private static double? CaptionTime(string text)
    {
        string[] parts = text.Trim().Split(':');
        if (parts.Length != 4) return null;
        Span<int> n = stackalloc int[4];
        for (int i = 0; i < 4; i++)
            if (!int.TryParse(parts[i], out n[i])) return null;
        return n[0] * 3600 + n[1] * 60 + n[2] + n[3] * 0.041;
    }

    /// <summary>The caption on screen at <paramref name="time"/> and how solid it is.</summary>
    public static (string Text, float Alpha) CaptionAt(IReadOnlyList<MovieCaption> captions, double time)
    {
        for (int i = captions.Count - 1; i >= 0; i--)
        {
            MovieCaption caption = captions[i];
            if (time < caption.Start) continue;
            float alpha = time <= caption.End
                ? (float)((time - caption.Start) / CaptionFadeIn)
                : 1f - (float)((time - caption.End) / CaptionFadeOut);
            return alpha > 0f ? (caption.Text, MathF.Min(alpha, 1f)) : ("", 0f);
        }
        return ("", 0f);
    }

    /// <summary>Read the small HTML of the glue pages: p and h1 to h4 with an align, and br.</summary>
    public static List<GluePageBlock> ParsePage(byte[] file)
    {
        string html = Decode(file);
        var blocks = new List<GluePageBlock>();
        var text = new StringBuilder();
        GluePageStyle style = GluePageStyle.Body;
        int align = 0;

        void Flush()
        {
            string line = WebUtility.HtmlDecode(string.Join(' ', text.ToString()
                .Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)));
            text.Clear();
            if (line.Length > 0) blocks.Add(new GluePageBlock(style, align, line));
        }

        int at = 0;
        while (at < html.Length)
        {
            int open = html.IndexOf('<', at);
            int close = open < 0 ? -1 : html.IndexOf('>', open);
            if (close < 0) { text.Append(html, at, html.Length - at); break; }
            text.Append(html, at, open - at);
            string tag = html[(open + 1)..close].Trim().ToLowerInvariant();
            at = close + 1;
            string name = new([.. tag.TrimStart('/').TakeWhile(char.IsLetterOrDigit)]);
            if (name is not ("p" or "h1" or "h2" or "h3" or "h4" or "br" or "body")) continue;
            Flush();
            if (name == "br") { blocks.Add(new GluePageBlock(GluePageStyle.Body, 0, "")); continue; }
            bool opens = tag[0] != '/';
            style = !opens ? GluePageStyle.Body : name switch
            {
                "h1" => GluePageStyle.Heading,
                "h2" or "h3" or "h4" => GluePageStyle.Subheading,
                _ => GluePageStyle.Body,
            };
            align = !opens ? 0 : tag.Contains("center") ? 1 : tag.Contains("right") ? 2 : 0;
        }
        Flush();
        return blocks;
    }

    /// <summary>Break the page into lines no wider than <paramref name="width"/>. Returns them with the
    /// page's full height.</summary>
    public static (List<GluePageLine> Lines, float Height) Layout(IEnumerable<GluePageBlock> blocks,
        float width, Func<GluePageStyle, string, float> measure, Func<GluePageStyle, float> lineHeight)
    {
        var lines = new List<GluePageLine>();
        float top = 0f;
        foreach (GluePageBlock block in blocks)
        {
            float height = lineHeight(block.Style);
            if (block.Text.Length == 0) { top += height; continue; }
            string line = "";
            float used = 0f, space = measure(block.Style, " ");
            foreach (string word in block.Text.Split(' '))
            {
                float size = measure(block.Style, word);
                if (line.Length > 0 && used + space + size > width)
                {
                    lines.Add(new GluePageLine(block.Style, block.Align, line, top));
                    top += height;
                    (line, used) = ("", 0f);
                }
                used += line.Length > 0 ? space + size : size;
                line = line.Length > 0 ? line + " " + word : word;
            }
            lines.Add(new GluePageLine(block.Style, block.Align, line, top));
            top += height;
        }
        return (lines, top);
    }

    private static string Decode(byte[] file)
    {
        int skip = file.Length >= 3 && file[0] == 0xEF && file[1] == 0xBB && file[2] == 0xBF ? 3 : 0;
        try { return new UTF8Encoding(false, true).GetString(file, skip, file.Length - skip); }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(file, skip, file.Length - skip); }
    }

    /// <summary>One picture of the credits, cut into 256-wide tiles named file1, file2, and so on.</summary>
    public readonly record struct Art(string File, int Width, int OffsetX, float MaxAlpha);

    public static readonly Art[] CreditsArt =
    [
        new("Acrest", 512, 128, .5f), new("Tauren", 640, 0, .7f), new("Centaur", 768, 0, .7f),
        new("HordeBanner", 512, 128, .5f), new("Naga", 512, 128, .4f), new("NightsHollow", 512, 0, .7f),
        new("Ocean", 768, 0, .7f), new("Orc", 256, 192, .7f), new("Strangle", 512, 0, .7f),
        new("Troll", 640, 0, .6f), new("TrollBanner", 512, 128, .5f), new("Zepplin", 768, 0, .5f),
        new("drake", 768, 0, .5f), new("DwarfCrest", 512, 128, .5f), new("Dwarfhunter", 512, 128, .6f),
        new("gargoyle", 512, 128, .5f), new("NightelfCrest", 512, 128, .5f), new("Nightelves", 768, 0, .7f),
        new("Orccamp", 768, 0, .7f), new("DragonIsles", 768, 0, .7f), new("tauren_hunter", 512, 128, .7f),
        new("Darnasis", 768, 0, .7f), new("ForsakenCrest", 512, 128, .5f), new("ShootingDwarf", 768, 0, .6f),
        new("Thunderbluff", 768, 0, .7f), new("tolbarad", 768, 0, .7f), new("TaurenCrest", 512, 128, .5f),
        new("razorfen", 768, 0, .7f), new("swampofsorrows", 768, 0, .7f), new("Desolace", 512, 0, .7f),
        new("SouthernDesolace", 768, 0, .7f), new("undeadcrest", 512, 128, .5f),
        new("TirisfallGlades", 768, 0, .7f), new("ThousandNeedles", 768, 0, .7f), new("Elemental", 512, 0, .7f),
        new("Badlands", 768, 0, .7f), new("BlastedLands", 768, 0, .7f), new("Fellwood", 768, 0, .7f),
        new("OrcShield", 512, 128, .5f),
    ];

    /// <summary>Which picture belongs to how far the credits have run (0 to 1), counted from 0.</summary>
    public static int CreditsArtAt(float part) =>
        Math.Clamp((int)MathF.Ceiling(CreditsArt.Length * part) - 1, 0, CreditsArt.Length - 1);
}
