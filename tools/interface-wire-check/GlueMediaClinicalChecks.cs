using System.Text;
using MSUIClient;
using MSUIClient.Engine.Movies;
using MSUIClient.Engine.UI;

/// <summary>
/// The login screen's Cinematics, Credits and Terms of Use: which files are played, how the movie
/// container, its captions and the two pages are read, and that the buttons do something.
/// </summary>
internal static class GlueMediaClinicalChecks
{
    public static void Run()
    {
        Files();
        Container();
        Captions();
        Pages();
        Seams();
    }

    private static void Files()
    {
        string[] folders = [.. GlueMediaLaw.MovieFolders(@"D:\Data", [null, "", @"C:\Game"])];
        Check(folders.Length == 2 && folders[0].StartsWith(@"D:\Data", StringComparison.Ordinal) &&
              folders[1].StartsWith(@"C:\Game", StringComparison.Ordinal),
            "the client's own data folder comes before an installed client");
        List<string> large = GlueMediaLaw.FindMovies(folders, 1920f, path => path.StartsWith(@"C:\Game"));
        Check(large.Select(Path.GetFileName).SequenceEqual(["Logo_1024.avi", "WOW_Intro_1024.avi"]),
            "a wide window plays the logo, then the introduction, in the large size");
        List<string> only = GlueMediaLaw.FindMovies(folders, 1920f, path => path.EndsWith("Intro_800.avi"));
        Check(only.Count == 1, "a movie that exists only in the other size must still play");
        Check(GlueMediaLaw.FindMovies(folders, 1920f, _ => false).Count == 0 &&
              GlueMediaLaw.MoviesMissing.Contains("not found", StringComparison.Ordinal),
            "no files must be said, not ignored");
        Check(!new MSUIClient.Engine.GameSettings().PlayOpeningMovie &&
              !GlueMediaLaw.PlaysAtStart(false, false, true) && !GlueMediaLaw.PlaysAtStart(true, true, true) &&
              !GlueMediaLaw.PlaysAtStart(true, false, false) && GlueMediaLaw.PlaysAtStart(true, false, true),
            "the opening movie plays at start only when asked, and never in a scripted run");
    }

    private static void Container()
    {
        foreach (bool index in (bool[])[true, false])
        {
            AviFile? movie = AviFile.Parse(Avi(index), out string error);
            Check(movie is { Width: 32, Height: 16, Codec: "DXGM", FramesPerSecond: 25.0, AudioFormat: 0x55 } &&
                  movie.Frames.Select(f => f.Length).SequenceEqual([4, 0, 3]) &&
                  movie.Bytes[movie.Frames[2].Offset] == 9 &&
                  movie.Audio.SequenceEqual(new byte[] { 1, 2, 3 }),
                $"the movie container is read wrong (index {index}): {error}");
        }
        Check(AviFile.Parse(new byte[64], out string bad) is null && bad.Length > 0 &&
              AviFile.Parse(Avi(true)[..150], out bad) is null && bad.Length > 0,
            "a damaged movie must name what is wrong");

        // White and black of the TV range, and colour in the right channel (V is red).
        var rgba = new byte[2 * 2 * 4];
        MoviePlayer.ToRgba([235, 16, 235, 16, 128, 128], 2, 2, 2, 2, rgba);
        Check(rgba[0] == 255 && rgba[1] == 255 && rgba[4] == 0 && rgba[7] == 255, "the movie's brightness drifted");
        MoviePlayer.ToRgba([100, 100, 100, 100, 128, 220], 2, 2, 2, 2, rgba);
        Check(rgba[0] > rgba[2] && rgba[2] > rgba[1], "the movie's red and blue are swapped");
    }

    private static void Captions()
    {
        List<MovieCaption> captions = GlueMediaLaw.ParseCaptions(
            [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("00:00:02:00 - 00:00:04:10\r\nFirst\r\n\r\nnoise\r\n" +
                "00:01:00:00 - 00:01:05:00\r\nSecond\r\n")]);
        Check(captions.Count == 2 && captions[0].Start == 2.0 && Math.Abs(captions[0].End - 4.41) < 1e-9 &&
              captions[1] == new MovieCaption(60, 65, "Second"), "the caption file is read wrong");
        Check(GlueMediaLaw.CaptionAt(captions, 1).Alpha == 0f && GlueMediaLaw.CaptionAt(captions, 3.5) == ("First", 1f) &&
              GlueMediaLaw.CaptionAt(captions, 2.5).Alpha == 0.5f && GlueMediaLaw.CaptionAt(captions, 30).Alpha == 0f,
            "captions must fade in, hold and go");
        Check(GlueMediaLaw.ParseCaptions(null).Count == 0, "a movie without captions still plays");
    }

    private static void Pages()
    {
        List<GluePageBlock> blocks = GlueMediaLaw.ParsePage(Encoding.UTF8.GetBytes(
            "<html><body><h1 align=\"center\">Big</h1><br/><p align=\"right\">A &amp; B\r\n  C</p><h2>Sub</h2></body></html>"));
        Check(blocks.SequenceEqual([
                new GluePageBlock(GluePageStyle.Heading, 1, "Big"), new GluePageBlock(GluePageStyle.Body, 0, ""),
                new GluePageBlock(GluePageStyle.Body, 2, "A & B C"),
                new GluePageBlock(GluePageStyle.Subheading, 0, "Sub")]),
            "credits.html and tos.html are read wrong: " + string.Join(" | ", blocks));
        var (lines, height) = GlueMediaLaw.Layout(
            [new(GluePageStyle.Body, 0, "aaa bbb ccc"), new(GluePageStyle.Body, 0, ""), new(GluePageStyle.Body, 0, "toolongword x")],
            7f, (_, text) => text.Length, _ => 10f);
        Check(lines.Select(l => l.Text).SequenceEqual(["aaa bbb", "ccc", "toolongword", "x"]) &&
              lines.Select(l => l.Top).SequenceEqual([0f, 10f, 30f, 40f]) && height == 50f,
            "the page must wrap between words and keep its blank lines");
        Check(GlueMediaLaw.CreditsArtAt(0f) == 0 && GlueMediaLaw.CreditsArtAt(1f) == GlueMediaLaw.CreditsArt.Length - 1,
            "the credits' pictures must run from the first to the last");
    }

    /// <summary>What only the source can show: each button's click is used.</summary>
    private static void Seams()
    {
        string net = SourceText.Read(Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient", "GameLoop", "Scene",
            "GameLoop.Net.cs"));
        foreach (string page in (string[])["Movie", "Credits", "Terms"])
            Check(net.Contains($"OpenGlueMedia(GlueMedia.{page})", StringComparison.Ordinal),
                $"the login screen's {page} button does nothing");
    }

    /// <summary>Two streams (32 by 16 video at 25 a second, MP3), three pictures of which one is empty.</summary>
    private static byte[] Avi(bool index)
    {
        static byte[] U(params int[] values) => [.. values.SelectMany(BitConverter.GetBytes)];
        static byte[] Chunk(string id, byte[] body) =>
            [.. Encoding.ASCII.GetBytes(id), .. U(body.Length), .. body, .. new byte[body.Length & 1]];
        static byte[] List(string kind, params byte[][] parts) =>
            Chunk("LIST", [.. Encoding.ASCII.GetBytes(kind), .. parts.SelectMany(p => p)]);
        static byte[] Stream(string kind, byte[] format) => List("strl",
            Chunk("strh", [.. Encoding.ASCII.GetBytes(kind), .. new byte[16], .. U(40, 1000), .. new byte[28]]),
            Chunk("strf", format));

        byte[][] chunks = [Chunk("00dc", [1, 1, 1, 1]), Chunk("01wb", [1, 2]), Chunk("00dc", []),
            Chunk("01wb", [3]), Chunk("00dc", [9, 9, 9])];
        byte[] entries = [];
        int offset = 4;
        foreach (byte[] chunk in chunks)
        {
            entries = [.. entries, .. chunk[..4], .. U(0, offset), .. chunk[4..8]];
            offset += chunk.Length;
        }
        byte[] body =
        [
            .. Encoding.ASCII.GetBytes("AVI "),
            .. List("hdrl",
                Stream("vids", [.. U(40, 32, 16, 0), .. Encoding.ASCII.GetBytes("DXGM"), .. new byte[20]]),
                Stream("auds", [0x55, 0, .. new byte[28]])),
            .. List("movi", chunks),
            .. index ? Chunk("idx1", entries) : [],
        ];
        return Chunk("RIFF", body);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("GlueMedia: " + message);
    }
}
