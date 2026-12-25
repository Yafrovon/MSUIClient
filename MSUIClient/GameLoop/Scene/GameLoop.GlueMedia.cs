using System.Diagnostics;
using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine;
using MSUIClient.Engine.Movies;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;
using MSUIClient.World.Sound;
using Silk.NET.OpenGL;
using Texture = MSUIClient.Engine.Texture;

namespace MSUIClient;

/// <summary>
/// What the login screen's Cinematics, Credits and Terms of Use buttons open: the two opening movies
/// from the player's own files, the credits roll and the terms, both read from the archives. Each covers
/// the login screen and closes with Escape. The rules are <see cref="GlueMediaLaw"/>.
/// </summary>
public sealed partial class GameLoop
{
    private enum GlueMedia { None, Movie, Credits, Terms, Notice }

    private GlueMedia _glueMedia;
    private string _glueNotice = "";
    private bool _openingMovieChecked;

    private MoviePlayer? _movie;
    private Texture? _movieTexture;
    private readonly List<string> _movieQueue = [];
    private List<MovieCaption> _movieCaptions = [];
    private long _movieStarted, _movieVoice;

    private List<GluePageLine> _gluePage = [];
    private List<GluePageBlock> _gluePageBlocks = [];
    private float _gluePageHeight, _gluePageScale, _glueScroll;
    private long _glueTick;
    private int _creditsArt = -1, _creditsArtOld = -1;
    private float _creditsArtAlpha, _creditsArtOldAlpha;
    private readonly Dictionary<string, Task<(byte[] Bgra, int Width, int Height)?>> _glueArtLoads = [];
    private readonly Dictionary<string, Texture?> _glueArt = [];

    private const string MovieSoundPath = @"msui\movie.wav";
    private const ImGuiWindowFlags GlueMediaWindow = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove |
        ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoNav |
        ImGuiWindowFlags.NoScrollWithMouse;

    /// <summary>The title theme is silent under a movie, which has its own sound.</summary>
    private bool GlueMovieOpen => _glueMedia == GlueMedia.Movie;

    private bool AtLoginScreen => !_worldLoadStarted && (GlueFrontDoorActive || _config.Server.Enabled &&
        _net?.State is NetState.Idle or NetState.Failed or NetState.Disconnected);

    /// <summary>One frame of the opened screen; true while it stands in for the login screen.</summary>
    private bool DrawGlueMedia()
    {
        if (!_openingMovieChecked) CheckOpeningMovie();
        DisposeRetiredGlueArt();
        if (_glueMedia == GlueMedia.None) return false;
        // A login that goes on by itself (auto-connect) must not run behind a movie.
        if (!AtLoginScreen) { CloseGlueMedia(); return false; }

        DrawPlainPointer();
        long tick = Stopwatch.GetTimestamp();
        float dt = (float)Math.Min(Stopwatch.GetElapsedTime(_glueTick, tick).TotalSeconds, 0.25);
        _glueTick = tick;

        Vector2 size = ImGui.GetIO().DisplaySize;
        ImGui.SetNextWindowPos(Vector2.Zero, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        bool open = ImGui.Begin("##glue-media", GlueMediaWindow);
        ImGui.PopStyleVar(2);
        if (open)
        {
            ImDrawListPtr dl = ImGui.GetWindowDrawList();
            dl.PushClipRectFullScreen();
            float scale = MathF.Max(size.Y / GlueCanvasH, 0.5f), saved = _skin?.Scale ?? 1f;
            if (_skin is not null) _skin.Scale = scale;
            switch (_glueMedia)
            {
                case GlueMedia.Movie: DrawGlueMovie(dl, size, scale); break;
                case GlueMedia.Credits: DrawGlueCredits(dl, size, scale, dt); break;
                case GlueMedia.Terms: DrawGlueTerms(dl, size, scale); break;
                case GlueMedia.Notice: DrawGlueNotice(dl, size, scale); break;
            }
            if (_skin is not null) _skin.Scale = saved;
            dl.PopClipRect();
        }
        ImGui.End();
        if (_glueMedia != GlueMedia.None && ImGui.IsKeyPressed(ImGuiKey.Escape, false)) CloseGlueMedia();
        DrawScreenshotStatus();
        return true;
    }

    private void OpenGlueMedia(GlueMedia media)
    {
        CloseGlueMedia();
        _glueTick = Stopwatch.GetTimestamp();
        switch (media)
        {
            case GlueMedia.Movie:
                _movieQueue.AddRange(GlueMediaLaw.FindMovies(
                    GlueMediaLaw.MovieFolders(_config.ClientDataPath, InstalledClients()),
                    ImGui.GetIO().DisplaySize.X, File.Exists));
                if (_movieQueue.Count == 0) { ShowGlueNotice(GlueMediaLaw.MoviesMissing); return; }
                _glueMedia = GlueMedia.Movie;
                NextGlueMovie();
                return;
            case GlueMedia.Credits:
                PlayUiSound("gsTitleCredits");
                OpenGluePage(media, GlueMediaLaw.CreditsPath, GlueString("CREDITS", "Credits"));
                return;
            case GlueMedia.Terms:
                OpenGluePage(media, GlueMediaLaw.TermsPath, GlueString("TOS_FRAME_TITLE", "Terms of Use"));
                return;
        }
    }

    private void OpenGluePage(GlueMedia media, string path, string name)
    {
        if (_mpq?.ReadFile(path) is not { } file) { ShowGlueNotice(GlueMediaLaw.PageMissing(name)); return; }
        _gluePageBlocks = GlueMediaLaw.ParsePage(file);
        (_gluePageScale, _glueScroll) = (0f, 0f);
        (_creditsArt, _creditsArtOld, _creditsArtAlpha, _creditsArtOldAlpha) = (-1, -1, 0f, 0f);
        _glueMedia = media;
    }

    private void ShowGlueNotice(string text) => (_glueNotice, _glueMedia) = (text, GlueMedia.Notice);

    private void CloseGlueMedia()
    {
        _glueMedia = GlueMedia.None;
        _movieQueue.Clear();
        StopGlueMovie();
        _gluePageBlocks = [];
        _gluePage = [];
        _glueArtLoads.Clear();
        // A page can close itself while its art is still in this frame's draw list.
        foreach (Texture? texture in _glueArt.Values) if (texture is not null) _glueArtRetired.Add(texture);
        _glueArt.Clear();
    }

    private readonly List<Texture> _glueArtRetired = [];

    private void DisposeRetiredGlueArt()
    {
        foreach (Texture texture in _glueArtRetired) texture.Dispose();
        _glueArtRetired.Clear();
    }

    private bool ConsumeGlueMediaEscape()
    {
        if (_glueMedia == GlueMedia.None) return false;
        CloseGlueMedia();
        return true;
    }

    /// <summary>The option in Interface Options: the movies once, before the login screen.</summary>
    private void CheckOpeningMovie()
    {
        _openingMovieChecked = true;
        if (!Settings.PlayOpeningMovie ||
            !GlueMediaLaw.PlaysAtStart(Settings.PlayOpeningMovie, AutomatedRun, AtLoginScreen)) return;
        Settings.PlayOpeningMovie = false;
        SettingsFile?.Save();
        OpenGlueMedia(GlueMedia.Movie);
    }

    /// <summary>A 1.12 client on this computer: where its installer says it is, and the folder
    /// setup-gamedata.ps1 names.</summary>
    private static IEnumerable<string?> InstalledClients()
    {
        if (OperatingSystem.IsWindows())
            foreach (string root in (string[])[@"SOFTWARE\WOW6432Node", "SOFTWARE"])
            {
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    root + @"\Blizzard Entertainment\World of Warcraft");
                yield return key?.GetValue("InstallPath") as string;
            }
        yield return @"C:\WoW Vanilla";
    }

    // ── the movies ──────────────────────────────────────────────────────────────────────────────────

    private void NextGlueMovie()
    {
        StopGlueMovie();
        if (_movieQueue.Count == 0) { CloseGlueMedia(); return; }
        string path = _movieQueue[0];
        _movieQueue.RemoveAt(0);
        _movieCaptions = GlueMediaLaw.ParseCaptions(_mpq?.ReadFile(
            Path.Combine(GlueMediaLaw.CinematicsFolder, Path.GetFileNameWithoutExtension(path) + ".sbt")));
        _movie = new MoviePlayer(path, mp3 =>
            Mp3Decoder.TryDecode(mp3, Path.GetFileName(path), out byte[] wav) ? wav : null);
        Console.WriteLine($"[movie] {path}");
    }

    private void StopGlueMovie()
    {
        _movie?.Dispose();
        _movie = null;
        _movieTexture?.Dispose();
        _movieTexture = null;
        _movieStarted = 0;
        if (_movieVoice != 0) _audioMixer?.Stop(_movieVoice);
        _movieVoice = 0;
        _audioMixer?.RemoveCustomFile(MovieSoundPath);
    }

    private unsafe void DrawGlueMovie(ImDrawListPtr dl, Vector2 size, float scale)
    {
        dl.AddRectFilled(Vector2.Zero, size, 0xFF000000);
        if (ImGui.IsKeyPressed(ImGuiKey.Space, false) || ImGui.IsKeyPressed(ImGuiKey.Enter, false) ||
            ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false))
        {
            NextGlueMovie();
            return;
        }
        if (_movie is not { } movie || _gl is null) return;
        if (movie.Error is { } error)
        {
            CloseGlueMedia();
            ShowGlueNotice(GlueMediaLaw.MovieUnplayable(error));
            return;
        }
        if (!movie.Ready) return;

        if (_movieStarted == 0)
        {
            if (movie.Sound is { } wav && _audioMixer is not null)
            {
                _audioMixer.RegisterCustomFile(MovieSoundPath, wav);
                _movieVoice = _audioMixer.Play(new AudioPlayRequest(MovieSoundPath, "movie",
                    _audioMixer.CategoryAmp("movie"), Looping: false, RequestedCue: "opening-movie"));
            }
            _movieStarted = Stopwatch.GetTimestamp();
        }
        double clock = Stopwatch.GetElapsedTime(_movieStarted).TotalSeconds;
        if (movie.Over(clock)) { NextGlueMovie(); return; }

        if (movie.Take(clock) is { } rgba)
        {
            if (_movieTexture is null)
                _movieTexture = Texture.FromRgbaNoMips(_gl, rgba, movie.Width, movie.Height);
            else
            {
                _movieTexture.Bind();
                fixed (byte* pixels = rgba)
                    _gl.TexSubImage2D(TextureTarget.Texture2D, 0, 0, 0, (uint)movie.Width, (uint)movie.Height,
                        PixelFormat.Rgba, PixelType.UnsignedByte, pixels);
                _gl.BindTexture(TextureTarget.Texture2D, 0);
            }
            movie.Return(rgba);
        }
        if (_movieTexture is null) return;

        float fit = MathF.Min(size.X / movie.Width, size.Y / movie.Height);
        Vector2 half = new Vector2(movie.Width, movie.Height) * fit * 0.5f, middle = size * 0.5f;
        dl.AddImage((nint)_movieTexture.Handle, middle - half, middle + half);

        (string text, float alpha) = GlueMediaLaw.CaptionAt(_movieCaptions, clock);
        if (alpha <= 0f) return;
        // MovieFrameSubtitleArea: 800 by 138 under the picture, the text in its middle.
        var (lines, height) = GlueMediaLaw.Layout([new GluePageBlock(GluePageStyle.Heading, 1, text)],
            800f * scale, (_, part) => GameText.MeasurePlain(part, 22f, scale), _ => 24f * scale);
        float top = (630f + 69f) * scale - height * 0.5f;
        uint shade = (uint)MathF.Round(alpha * 255f) << 24;
        foreach (GluePageLine line in lines)
            GameText.DrawPlainCentered(dl, line.Text, new Vector2(middle.X, top + line.Top + 12f * scale),
                22f, scale, shade | 0x0000C7FF, shade);
    }

    // ── the credits and the terms ───────────────────────────────────────────────────────────────────

    private void LayoutGluePage(float widthUnits, float scale)
    {
        if (_gluePageScale == scale) return;
        float part = _gluePageHeight > 0f ? _glueScroll / _gluePageHeight : 0f;
        _gluePageScale = scale;
        (_gluePage, _gluePageHeight) = GlueMediaLaw.Layout(_gluePageBlocks, widthUnits * scale,
            (style, text) => GameText.MeasurePlain(text, GluePageFont(style), scale),
            style => MathF.Round(GluePageFont(style) * scale) + MathF.Round(2f * scale));
        _glueScroll = part * _gluePageHeight;
    }

    private float GluePageFont(GluePageStyle style) => _glueMedia == GlueMedia.Credits
        ? style switch { GluePageStyle.Heading => 18f, GluePageStyle.Subheading => 15f, _ => 12f }
        : style == GluePageStyle.Body ? 12f : 15f;

    private void DrawGluePageLines(ImDrawListPtr dl, Vector2 min, Vector2 max, float scroll, float scale)
    {
        dl.PushClipRect(min, max, true);
        foreach (GluePageLine line in _gluePage)
        {
            float y = min.Y + line.Top - scroll;
            if (y < min.Y - 40f * scale) continue;
            if (y > max.Y) break;
            float font = GluePageFont(line.Style);
            float width = GameText.MeasurePlain(line.Text, font, scale);
            float x = line.Align == 1 || _glueMedia == GlueMedia.Credits
                ? (min.X + max.X - width) * 0.5f : line.Align == 2 ? max.X - width : min.X;
            bool gold = _glueMedia == GlueMedia.Credits
                ? line.Style == GluePageStyle.Heading : line.Style != GluePageStyle.Body;
            GameText.DrawPlain(dl, line.Text, new Vector2(x, y), font, scale,
                gold ? 0xFF00C7FF : 0xFFFFFFFF, 0xFF000000, outline: _glueMedia == GlueMedia.Credits ? 1 : 0);
        }
        dl.PopClipRect();
    }

    private void DrawGlueCredits(ImDrawListPtr dl, Vector2 size, float scale, float dt)
    {
        const float Band = 128f, Column = 250f;
        dl.AddRectFilled(Vector2.Zero, size, 0xFF000000);
        LayoutGluePage(Column, scale);
        float end = _gluePageHeight + size.Y;
        _glueScroll += GlueMediaLaw.CreditsRate * scale * dt;
        _glueScroll = MathF.Max(0f, _glueScroll - ImGui.GetIO().MouseWheel * 60f * scale);
        if (_glueScroll >= end) { CloseGlueMedia(); return; }

        // The parchment, mirrored onwards for a window wider than 1024.
        int columns = (int)MathF.Ceiling(size.X / (256f * scale));
        for (int i = 0; i < columns; i++)
        {
            int inPair = i % 8, tile = inPair < 4 ? inPair + 1 : 8 - inPair;
            Vector2 left = inPair < 4 ? Vector2.Zero : Vector2.UnitX, right = Vector2.One - left;
            for (int row = 0; row < 2; row++)
                GlueArtTile(dl, $"Parchment{tile + row * 4}", new Vector2(i * 256f, Band + row * 256f) * scale,
                    256f, scale, 1f, left, right);
        }

        int art = GlueMediaLaw.CreditsArtAt(_glueScroll / end);
        if (art != _creditsArt)
        {
            (_creditsArtOld, _creditsArtOldAlpha) = (_creditsArt, _creditsArtAlpha);
            (_creditsArt, _creditsArtAlpha) = (art, 0f);
        }
        if (_creditsArtOld >= 0)
        {
            _creditsArtOldAlpha = MathF.Max(0f, _creditsArtOldAlpha - GlueMediaLaw.CreditsFadeRate * dt);
            DrawCreditsArt(dl, _creditsArtOld, _creditsArtOldAlpha, scale);
        }
        // The next picture fades in once its tiles are read, and never holds a frame for them.
        if (DrawCreditsArt(dl, _creditsArt, _creditsArtAlpha, scale))
            _creditsArtAlpha = MathF.Min(GlueMediaLaw.CreditsArt[_creditsArt].MaxAlpha,
                _creditsArtAlpha + GlueMediaLaw.CreditsFadeRate * dt);

        for (float x = 0f; x < size.X; x += 128f * scale)
        {
            GlueArtTile(dl, "Border1", new Vector2(x, (Band - 54f) * scale), 128f, scale, 1f,
                Vector2.Zero, Vector2.One, 64f);
            GlueArtTile(dl, "Border1", new Vector2(x, (Band + 512f - 15f) * scale), 128f, scale, 1f,
                Vector2.Zero, Vector2.One, 64f);
        }

        float columnLeft = size.X - (50f + Column) * scale;
        var min = new Vector2(columnLeft, 14f * scale);
        var max = new Vector2(columnLeft + Column * scale, 754f * scale);
        DrawGluePageLines(dl, min, max, _glueScroll, scale);
        // The text comes out of the black and goes back into it.
        const uint black = 0xFF000000, clear = 0x00000000;
        float shade = 128f * scale;
        dl.AddRectFilledMultiColor(new Vector2(min.X, 0f), new Vector2(max.X, shade), black, black, clear, clear);
        dl.AddRectFilledMultiColor(new Vector2(min.X, size.Y - shade), new Vector2(max.X, size.Y),
            clear, clear, black, black);
        _skin?.GlueImage(dl, "glue.logo", new Vector2(3f, 7f) * scale, new Vector2(259f, 135f) * scale);
        DropCreditsArtExcept(_creditsArt, _creditsArtOldAlpha > 0f ? _creditsArtOld : -1);
    }

    /// <summary>False while one of the picture's tiles is still being read.</summary>
    private bool DrawCreditsArt(ImDrawListPtr dl, int index, float alpha, float scale)
    {
        GlueMediaLaw.Art art = GlueMediaLaw.CreditsArt[index];
        bool ready = true;
        int tile = 1;
        for (int row = 0; row < 2; row++)
            for (int x = 0; x < art.Width; x += 256, tile++)
                ready &= GlueArtTile(dl, art.File + tile,
                    new Vector2(art.OffsetX + x, 128f + row * 256f) * scale,
                    MathF.Min(256f, art.Width - x), scale, alpha, Vector2.Zero, Vector2.One, 256f);
        return ready;
    }

    private void DropCreditsArtExcept(int a, int b)
    {
        if (_glueArt.Count < 60) return;
        foreach (string name in _glueArt.Keys.Where(name => !name.StartsWith("Parchment") &&
                     !name.StartsWith("Border") && !Belongs(name, a) && !Belongs(name, b)).ToArray())
        {
            _glueArt[name]?.Dispose();
            _glueArt.Remove(name);
        }

        static bool Belongs(string name, int art) => art >= 0 &&
            name[..^1].Equals(GlueMediaLaw.CreditsArt[art].File, StringComparison.Ordinal);
    }

    private bool GlueArtTile(ImDrawListPtr dl, string name, Vector2 min, float width, float scale, float alpha,
        Vector2 uv0, Vector2 uv1, float height = 256f) =>
        GlueArtImage(dl, @"Interface\Glues\Credits\" + name + ".blp", name, min,
            min + new Vector2(width, height) * scale, alpha, uv0, uv1);

    /// <summary>Draw a picture from the archives, read and decoded off this thread. False until it is
    /// there; a missing one counts as there, and draws nothing.</summary>
    private bool GlueArtImage(ImDrawListPtr dl, string path, string name, Vector2 min, Vector2 max, float alpha,
        Vector2 uv0, Vector2 uv1)
    {
        if (!_glueArt.TryGetValue(name, out Texture? texture))
        {
            if (_mpq is not { } mpq || _gl is null) return true;
            if (!_glueArtLoads.TryGetValue(name, out var load))
                _glueArtLoads[name] = load = Task.Run<(byte[], int, int)?>(() =>
                {
                    try
                    {
                        return mpq.ReadFile(path) is { } blp
                            ? (BlpDecoder.GetPixels(blp, 0, out int w, out int h), w, h) : null;
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[glue] {path}: {ex.Message}");
                        return null;
                    }
                });
            if (!load.IsCompleted) return false;
            _glueArtLoads.Remove(name);
            texture = load.Result is { } picture ? Texture.From2D(_gl, picture.Bgra, picture.Width, picture.Height,
                mipmaps: false, repeat: false) : null;
            _glueArt[name] = texture;
        }
        if (texture is not null && alpha > 0f)
            dl.AddImage((nint)texture.Handle, min, max, uv0, uv1, (uint)MathF.Round(alpha * 255f) << 24 | 0xFFFFFF);
        return true;
    }

    private void DrawGlueTerms(ImDrawListPtr dl, Vector2 size, float scale)
    {
        // TOSFrame: 640 by 512 in the middle, the help window's art with its own right corner.
        Vector2 frame = new((size.X - 640f * scale) * 0.5f, (size.Y - 512f * scale) * 0.5f);
        void Piece(string name, string path, float x, float y, float width, float height, Vector2 uv0, Vector2 uv1) =>
            GlueArtImage(dl, path, name, frame + new Vector2(x, y) * scale,
                frame + new Vector2(x + width, y + height) * scale, 1f, uv0, uv1);
        void Whole(string name, string path, float x, float y, float width) =>
            Piece(name, path, x, y, width, 256f, Vector2.Zero, Vector2.One);
        Whole("tos.tl", @"Interface\HelpFrame\HelpFrame-TopLeft.blp", 0f, 0f, 256f);
        Whole("tos.t", @"Interface\HelpFrame\HelpFrame-Top.blp", 256f, 0f, 256f);
        Whole("tos.tr", @"Interface\Glues\Login\Glues-TOS-TopRight.blp", 512f, 0f, 128f);
        Whole("tos.bl", @"Interface\HelpFrame\HelpFrame-BotLeft.blp", 0f, 256f, 256f);
        Whole("tos.b", @"Interface\HelpFrame\HelpFrame-Bottom.blp", 256f, 256f, 256f);
        Whole("tos.br", @"Interface\HelpFrame\HelpFrame-BotRight.blp", 512f, 256f, 128f);
        _skin?.GlueImage(dl, "dialog.header", frame + new Vector2(98f, -12f) * scale,
            frame + new Vector2(518f, 52f) * scale);
        GameText.DrawPlainCentered(dl, GlueString("TOS_FRAME_TITLE", "Terms of Use"),
            frame + new Vector2(308f, 9f) * scale, 15f, scale, 0xFF00C7FF, 0xFF000000);

        const float ViewHeight = 407f;
        Vector2 min = frame + new Vector2(20f, 56f) * scale, max = min + new Vector2(540f, ViewHeight) * scale;
        LayoutGluePage(530f, scale);
        float range = MathF.Max(0f, _gluePageHeight - ViewHeight * scale);
        float step = ViewHeight * scale * 0.5f;
        _glueScroll -= ImGui.GetIO().MouseWheel * step * 0.25f;
        if (ImGui.IsKeyPressed(ImGuiKey.PageDown)) _glueScroll += step * 1.8f;
        if (ImGui.IsKeyPressed(ImGuiKey.PageUp)) _glueScroll -= step * 1.8f;

        // UI-Character-ScrollBar holds the track's top, its foot and, stretched between, its middle.
        const string track = @"Interface\PaperDollInfoFrame\UI-Character-ScrollBar.blp";
        Piece("tos.track", track, 558f, 51f, 31f, 256f, Vector2.Zero, new Vector2(0.484375f, 1f));
        Piece("tos.track", track, 558f, 307f, 31f, 52f, new Vector2(0f, 0.75f), new Vector2(0.484375f, 1f));
        Piece("tos.track", track, 558f, 359f, 31f, 106f, new Vector2(0.515625f, 0f), new Vector2(1f, 0.4140625f));
        DrawGlueScrollBar(dl, new Vector2(frame.X + 566f * scale, min.Y), ViewHeight * scale, 16f * scale,
            range, step);
        _glueScroll = Math.Clamp(_glueScroll, 0f, range);
        DrawGluePageLines(dl, min, max, _glueScroll, scale);

        var button = new Vector2(130f, 32f) * scale;
        ImGui.SetCursorScreenPos(frame + new Vector2(596f - 130f - 8f, 470f) * scale);
        if (_skin?.GlueButton(GlueString("OKAY", "Okay"), button, captionPx: 15f * scale) == true) CloseGlueMedia();
    }

    private void DrawGlueScrollBar(ImDrawListPtr dl, Vector2 top, float height, float width, float range, float step)
    {
        bool Arrow(string id, string art, float y)
        {
            Vector2 min = top + new Vector2(0f, y), size = new(width, width);
            ImGui.SetCursorScreenPos(min);
            bool clicked = ImGui.InvisibleButton(id, size);
            // The control is the middle quarter of its sheet.
            _skin?.GlueImageUv(dl, ImGui.IsItemActive() ? art + ".dn" : art, min, min + size,
                new Vector2(0.25f), new Vector2(0.75f));
            return clicked;
        }
        if (Arrow("##glue-up", "scroll.up", 0f)) _glueScroll -= step;
        if (Arrow("##glue-down", "scroll.dn", height - width)) _glueScroll += step;

        float travel = height - 3f * width;
        if (range <= 0f || travel <= 0f) return;
        ImGui.SetCursorScreenPos(top + new Vector2(0f, width));
        ImGui.InvisibleButton("##glue-track", new Vector2(width, height - 2f * width));
        if (ImGui.IsItemActive())
            _glueScroll = (ImGui.GetIO().MousePos.Y - top.Y - 1.5f * width) / travel * range;
        Vector2 knob = top + new Vector2(0f, width + travel * Math.Clamp(_glueScroll / range, 0f, 1f));
        _skin?.GlueImageUv(dl, "scroll.knob", knob, knob + new Vector2(width), new Vector2(0.25f), new Vector2(0.75f));
    }

    /// <summary>GlueDialog with one line of explanation and one button.</summary>
    private void DrawGlueNotice(ImDrawListPtr dl, Vector2 size, float scale)
    {
        var (lines, height) = GlueMediaLaw.Layout([new GluePageBlock(GluePageStyle.Body, 1, _glueNotice)],
            420f * scale, (_, text) => GameText.MeasurePlain(text, 15f, scale), _ => 18f * scale);
        Vector2 box = new(480f * scale, height + 96f * scale), min = (size - box) * 0.5f;
        if (_skin is not null) _skin.DrawBackdrop(dl, min, min + box, WowSkin.Dialog);
        else dl.AddRectFilled(min, min + box, 0xE0000000);
        foreach (GluePageLine line in lines)
            GameText.DrawPlainCentered(dl, line.Text,
                new Vector2(size.X * 0.5f, min.Y + 32f * scale + line.Top + 9f * scale), 15f, scale,
                0xFF00C7FF, 0xFF000000);
        var button = new Vector2(130f, 32f) * scale;
        ImGui.SetCursorScreenPos(new Vector2((size.X - button.X) * 0.5f, min.Y + box.Y - button.Y - 18f * scale));
        bool okay = _skin?.GlueButton(GlueString("OKAY", "Okay"), button, captionPx: 15f * scale) == true;
        if (okay || ImGui.IsKeyPressed(ImGuiKey.Enter, false)) CloseGlueMedia();
    }
}
