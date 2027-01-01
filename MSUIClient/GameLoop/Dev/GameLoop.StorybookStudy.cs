using System.Numerics;
using System.Text.Json;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>
/// Offline Storybook captures. One hidden client stays open and takes pictures on request, so a
/// shader or framing change is judged in about a second instead of a full start each time.
///
/// MSUI_STORYBOOK_STUDY names a folder. Put a request.json there (tools/storybook/study.py does):
/// every view gives a place, an hour and an output file. The shaders are reloaded from
/// MSUI_STORYBOOK_SHADERS first when that is set. The request file is removed when it is done.
/// Needs MSUI_HUD_PREVIEW=1 and MSUI_SETTINGS_PATH, so no player settings are read or written.
/// </summary>
public sealed partial class GameLoop
{
    private static readonly string? StudyFolder = Environment.GetEnvironmentVariable("MSUI_STORYBOOK_STUDY");
    private bool StorybookStudy => StudyFolder is not null && HudPreview && !_config.Server.Enabled;

    private sealed record StudyView(string Out, float? X = null, float? Y = null, float? Z = null, int Map = 0,
        float? Yaw = null, float? Pitch = null, float? Distance = null, float? Hour = null, float Orbit = 0f,
        bool Hud = true, bool Storybook = true, float? Warp = null, int Pixel = 0, float? Texture = null,
        string? Option = null, float? Bias = null, bool Figures = false, float Wait = .5f,
        int Frames = 0, float Step = 0f, string? Keys = null, float[]? Drag = null,
        bool Target = false, bool BookHud = true, string? Menu = null, float? Trees = null, bool Smooth = true,
        StorybookStyle? Style = null, float Rain = 0, int GroundPatch = 0, bool HeightGrid = false, string? Trial = null);
    private sealed record StudyRequest(StudyView[] Views, bool Quit = false);

    private static readonly JsonSerializerOptions StudyJson = new() { PropertyNameCaseInsensitive = true };
    private readonly Queue<StudyView> _studyViews = new();
    private StudyView? _studyView;
    private bool _studyMoved, _studyQuit, _studyBusy, _studyAtMenu;
    private double _studyReadyAt, _studyPollAt;

    // A run: the same view again and again, each a step further ahead, saved as name-00, name-01...
    private int _studyFrame;
    private Vector3 _studyRunFrom;

    private bool StudyHidesHud => _studyView is { Hud: false } or { Menu: not null };

    private void UpdateStorybookStudy()
    {
        if (!StorybookStudy || !CreatorLaunchActive || _gl is null) return;
        // Once a view has gone back to the menu screens it stays there until one asks for a place.
        if (!_worldLoadStarted && !(_studyAtMenu && _studyView is null or { Menu: not null })) EnterOfflineWorld();
        if (_worldLoading || CreatorInWorld && !_hudPreviewEntityReady) return;
        if (CreatorInWorld && _studyAtMenu && _studyView is not { Menu: not null })
        {
            // Leaving took the stand-in player away with everything else.
            _studyAtMenu = _hudPreviewEntityReady = false;
            return;
        }

        if (_studyView is null)
        {
            if (_studyViews.Count == 0) { PollStudyRequest(); return; }
            _studyView = _studyViews.Dequeue();
            _studyMoved = false;
        }
        StudyView view = _studyView;
        if (view.Menu is not null)
        {
            if (CreatorInWorld) { _studyAtMenu = _leaveCreatorRequested = true; return; }
            if (!_studyMoved) (_studyMoved, _studyReadyAt) = (true, NowSeconds() + view.Wait);
            Settings.Display.Storybook = view.Storybook;
            if (_painterly is not null) _painterly.Storybook = view.Storybook;
            return;
        }
        if (!CreatorInWorld) return;
        if (!_studyMoved)
        {
            _studyMoved = true;
            _studyFrame = 0;
            if (view.Keys is null && view.Drag is null)
            {
                _weatherVisual.Apply(view.Rain > 0 ? 1u : 0u, view.Rain, true, NowSeconds());
                Settings.Display.StorybookStyle = view.Style ?? new StorybookStyle();
                Settings.Display.RenderingTrials = view.Trial != null;
                if (view.Trial != null) Settings.Display.RenderingTrialId = view.Trial;
            }
            bool travels = view.X is not null && view.Y is not null && _controller is not null &&
                Vector2.Distance(new Vector2(_controller.Position.X, _controller.Position.Y),
                    new Vector2(view.X.Value, view.Y.Value)) > .5f;
            if (travels && !CreatorTeleport(view.Map, view.X!.Value, view.Y!.Value, view.Z, "study"))
                Console.WriteLine($"[study] cannot reach {view.X}, {view.Y} on map {view.Map}");
            if (view.Option is { } option)
            {
                // The Video page, scrolled to one setting the way the options search does it.
                OpenSettings();
                Go(MenuPage.Video);
                (_optionsFound, _optionsFoundScroll) = (option, true);
                (_optionsFoundUntil, _optionsFoundFrame) = (ImGuiNET.ImGui.GetTime() + 2.5, ImGuiNET.ImGui.GetFrameCount());
            }
            if (view.Figures) PlaceStudyFigures(view.Yaw ?? _window.Camera.Yaw);
            if (view.Keys is null && view.Drag is null) _selectionGuid = view.Target ? StudyFigureGuid(0) : 0;
            // Scenery keeps arriving after the ground does.
            _studyReadyAt = NowSeconds() + (travels ? MathF.Max(view.Wait, 5f) : view.Wait);
        }
        if (view.Frames > 0 && _controller is not null)
        {
            if (_studyFrame == 0) _studyRunFrom = _controller.Position;
            float yaw = view.Yaw ?? _controller.Yaw, far = view.Step * _studyFrame;
            Vector3 at = _studyRunFrom + new Vector3(MathF.Cos(yaw), MathF.Sin(yaw), 0f) * far;
            if (_terrain?.SampleHeight(at.X, at.Y) is float ground) at.Z = ground;
            _controller.Teleport(at.X, at.Y, at.Z);
            _window.Camera.Target = _controller.Position;
        }
        if (view.Keys is null && view.Drag is null) ComposeStudyView(view);
        else UseStudyHands(view);
    }

    /// <summary>Press "ControlLeft+P", or drag from one window pixel to another, through the ordinary input
    /// path. Everything else stays as the previous view left it.</summary>
    private void UseStudyHands(StudyView view)
    {
        float along = 1f - (float)(_studyReadyAt - NowSeconds()) / view.Wait;
        bool down = along is > .2f and < .7f;
        foreach (string name in (view.Keys ?? "").Split('+', StringSplitOptions.RemoveEmptyEntries))
            if (!down) _liveInputHeld.Remove(Enum.Parse<Silk.NET.Input.Key>(name));
            else _liveInputHeld.Add(Enum.Parse<Silk.NET.Input.Key>(name));
        if (view.Drag is not { Length: 4 } drag) return;
        float moved = Math.Clamp((along - .3f) / .3f, 0f, 1f);
        _liveGuiPointer = Vector2.Lerp(new Vector2(drag[0], drag[1]), new Vector2(drag[2], drag[3]), moved);
        _liveGuiDown = down;
    }

    // Townsfolk standing about as in the reference: display, yards ahead, yards to the right, turned by.
    private static readonly (int Display, float Ahead, float Right, float Turn)[] StudyFigures =
        [(3167, 2.4f, 3.3f, .5f), (1985, 8f, -3.6f, 2.7f), (3167, 13f, -1.6f, .2f), (1643, 19f, 3f, -.4f),
         (3167, 27f, -1f, .3f), (1985, 36f, 2.4f, 0f)];

    private static ulong StudyFigureGuid(int i) => 0xF1300000000A0000ul + (ulong)i;

    private void PlaceStudyFigures(float yaw)
    {
        if (_controller is null) return;
        var ahead = new Vector3(MathF.Cos(yaw), MathF.Sin(yaw), 0f);
        var right = new Vector3(MathF.Sin(yaw), -MathF.Cos(yaw), 0f);
        for (int i = 0; i < StudyFigures.Length; i++)
        {
            var figure = StudyFigures[i];
            Vector3 spot = _controller.Position + ahead * figure.Ahead + right * figure.Right;
            if (_terrain?.SampleHeight(spot.X, spot.Y) is float ground) spot.Z = ground;
            // Hostile, wounded, cursed twice over and looking at you: everything its frame can carry.
            ObjectFields fields = ObjectFields.ForSyntheticUnit(figure.Display, 1f);
            fields.SetU32(ObjectFields.UNIT_FACTIONTEMPLATE, 14);
            fields.SetU32(ObjectFields.UNIT_LEVEL, 32);
            fields.SetU32(ObjectFields.UNIT_HEALTH, 900);
            fields.SetU32(ObjectFields.UNIT_MAXHEALTH, 1300);
            fields.SetU32(ObjectFields.UNIT_POWER1, 400);
            fields.SetU32(ObjectFields.UNIT_MAXPOWER1, 500);
            fields.SetU32(ObjectFields.UNIT_TARGET, (uint)LocalPlayerGuid);
            fields.SetU32(ObjectFields.UNIT_TARGET + 1, (uint)(LocalPlayerGuid >> 32));
            for (ushort slot = 32; slot < 34; slot++)
                fields.SetU32((ushort)(ObjectFields.UNIT_AURA + slot), slot == 32 ? 116u : 133u);
            fields.SetU32(ObjectFields.UNIT_AURAFLAGS + 4, 0x99);
            _entities.AddSynthetic(new WorldEntity
            {
                Guid = StudyFigureGuid(i), Type = ObjectTypeId.Unit, Position = spot,
                Fields = fields, Orientation = yaw + MathF.PI + figure.Turn,
            });
        }
    }

    private void ComposeStudyView(StudyView view)
    {
        Settings.Display.Storybook = view.Storybook;
        Settings.Display.StorybookHud = view.BookHud;
        Settings.Display.StorybookWarp = view.Warp ?? new GameSettings.DisplaySettings().StorybookWarp;
        Settings.Display.StorybookTrees = view.Trees ?? new GameSettings.DisplaySettings().StorybookTrees;
        if (_painterly is not null) _painterly.Storybook = view.Storybook;
        if (_painterly?.Book is { } book)
        {
            book.FixedClock = true;
            book.Pixel = view.Pixel;
            book.Smooth = view.Smooth;
            if (view.Bias is float bias) book.DetailBias = bias;
            else book.DetailBias = -.5f;
            book.Texture = view.Texture ?? Settings.Display.StorybookTexture;
        }
        if (view.Hour is float hour) PinWorldClockAt(hour);
        Camera camera = _window.Camera;
        if (view.Yaw is float yaw)
        {
            camera.Yaw = yaw;
            if (_controller is not null) _controller.Yaw = yaw;
        }
        camera.OrbitYaw = view.Orbit;
        float boom = camera.EffectiveDistance;
        if (view.Storybook) FrameStorybookView();
        if (view.Pitch is float pitch) camera.Pitch = pitch;
        // Framing pulls the eye in. Undo that, or a wider zoom never gets out there.
        if (view.Distance is float distance) (camera.Distance, camera.EffectiveDistance) = (distance, boom);
    }

    /// <summary>The character screen's own scene with a stand-in: the real one needs a login.</summary>
    private void DrawStudyCharacterScreen()
    {
        if (_studyView is not { Menu: "character" } || _booth is null || _worldLoadStarted) return;
        _booth.SetCreateLook(1, 0, 1, 2, 1, 9, 2, 3, BuildStartOutfit());
        _booth.Render((int)_window.FramebufferSize.X, (int)_window.FramebufferSize.Y);
    }

    private bool _studyChatSeeded;

    /// <summary>Text for the two panels that are empty without a server.</summary>
    private void DrawStudyPanels()
    {
        if (!_studyChatSeeded)
        {
            _studyChatSeeded = true;
            void Line(string text, ChatFrameLaw.MsgType type) => _chat.Add(text, type, (_, _) => true);
            Line("Welcome to World of Warcraft!", ChatFrameLaw.MsgType.System);
            Line("Joined Channel: [General - Northshire]", ChatFrameLaw.MsgType.ChannelNotice);
            Line("Joined Channel: [LocalDefense - Northshire]", ChatFrameLaw.MsgType.ChannelNotice);
            Line("Brother Paxton says: May the Light be with you.", ChatFrameLaw.MsgType.MonsterSay);
            Line("[1. General] Alaric: LFM Kobolds at Echo Ridge!", ChatFrameLaw.MsgType.Channel);
            Line("You feel rested.", ChatFrameLaw.MsgType.System);
        }
        DrawQuestWatchLines([
            new(1, "The Brotherhood of Light", Title: true, Finished: false),
            new(1, " - Speak with Brother Jared", Title: false, Finished: false),
            new(2, "Kobold Camp Cleanup", Title: true, Finished: false),
            new(2, " - Kobold Vermin: 0/10", Title: false, Finished: false),
        ]);
    }

    private void PollStudyRequest()
    {
        if (NowSeconds() < _studyPollAt) return;
        _studyPollAt = NowSeconds() + .1;
        string path = Path.Combine(StudyFolder!, "request.json");
        if (_studyBusy) { File.Delete(path); _studyBusy = false; }
        if (_studyQuit) { _quitRequested = true; return; }
        if (!File.Exists(path)) return;
        try
        {
            var request = JsonSerializer.Deserialize<StudyRequest>(File.ReadAllText(path), StudyJson);
            if (Environment.GetEnvironmentVariable("MSUI_STORYBOOK_SHADERS") is { Length: > 0 } shaders)
            {
                _painterly?.LoadStorybook(shaders);
                InvalidatePainterlyArt();
            }
            foreach (StudyView view in request?.Views ?? []) _studyViews.Enqueue(view);
            _studyQuit = request?.Quit ?? false;
            _studyBusy = true;
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            Console.WriteLine($"[study] request not readable: {ex.Message}");
            if (ex is JsonException) File.Delete(path);
        }
    }

    /// <summary>After the last overlay, while the finished frame can still be read.</summary>
    private void FinishStorybookStudy()
    {
        if (_studyView is not { } view || !_studyMoved || _worldLoading || NowSeconds() < _studyReadyAt) return;
        if (view.Frames > 0)
        {
            TrySaveGameplayScreenshot(Path.ChangeExtension(view.Out, null) + $"-{_studyFrame:00}.png");
            if (++_studyFrame < view.Frames) return;
        }
        bool saved = TrySaveGameplayScreenshot(view.Out);
        Console.WriteLine($"[study-scene] weather={_weatherVisual.WeatherKind} storm={_weatherVisual.StormBlend:F2} " +
                          $"sun={_atmosphere.SunDirection:F3} trees={_terrain?.StorybookTreeCount} height={_controller?.Position.Z} " +
                          $"shadowCasters={_unitShadows?.DrawnLastFrame} ground={_foliage?.InstanceCount}");
        Console.WriteLine($"[study] saved={saved} trial={_painterly?.Book?.Trial?.Id ?? "off"} depth={_painterly?.DepthAvailable} painting={_painterly?.Book?.Size} " +
                          $"window={_window.FramebufferSize} gpu={_gpuProfiler?[GpuFrameProfiler.Pass.Illustration]:F2}ms " +
                          $"feet={_controller?.Position} eye={_window.Camera.Position} boom={_window.Camera.EffectiveDistance:F1} fov={_window.Camera.FieldOfViewDegrees:F0} pitch={_window.Camera.Pitch:F2} relight={_painterly?.Book?.Relight:F2} mood={_painterly?.Book?.Mood:F2} {view.Out}");
        ReportStudyMarks();
        if (view.Option is not null) ToggleSettingsFromMicroButton();
        _studyView = null;
    }

    private readonly List<Vector3> _studyMarks = [];

    /// <summary>Ground points under a few pixels, and where the points of the previous view landed in
    /// this one. study.py compares the pictures there: clicks and name tags have to agree with them.</summary>
    private void ReportStudyMarks()
    {
        Vector2 size = _window.FramebufferSize;
        Camera camera = _window.Camera;
        static string P(Vector2 p) => FormattableString.Invariant($"{p.X:F2},{p.Y:F2}");
        int radius = _studyView?.GroundPatch ?? 0;
        var book = _painterly?.Book;
        bool Visible(Vector2 pixel, Vector3 at)
        {
            if (radius == 0) return true;
            float expected = -Vector3.Transform(at - camera.Position, camera.RelativeView).Z;
            return book != null && book.TryStudyGround(pixel, radius, out float z) &&
                MathF.Abs(expected - z) <= .04f * expected + .025f;
        }
        var landed = _studyMarks.Select(mark =>
            camera.TryWorldToScreen(mark, size, out Vector2 pixel) && Visible(pixel, mark) ? P(pixel) : "-");
        Console.WriteLine($"[study-marks] landed {string.Join(' ', landed)}");
        _studyMarks.Clear();
        var taken = new List<string>();
        // Keep the original sites and sample between them when testing visibility.
        int subdivisions = radius > 0 ? 2 : 1;
        float step = .15f / subdivisions;
        for (int row = 0; row <= 2 * subdivisions; row++)
            for (int column = 0; column <= 6 * subdivisions; column++)
            {
                Vector2 pixel = size * new Vector2(.05f + step * column, .55f + step * row);
                if (camera.ScreenPointToRay(pixel, size) is not { } ray || _terrain is null) continue;
                // A billboard or an approximate bilinear height can be several pixels
                // off the rendered triangles after an orbit. Test the actual surface
                // for lens alignment and keep --height-grid for the independent CPU check.
                if (radius > 0 && _studyView?.HeightGrid != true)
                {
                    if (book == null || !book.TryStudyGround(pixel, radius, out float z)) continue;
                    float forward = -Vector3.TransformNormal(ray.Direction, camera.RelativeView).Z;
                    if (forward <= 0 || z / forward > 60f) continue;
                    _studyMarks.Add(ray.Origin + ray.Direction * (z / forward));
                    taken.Add(P(pixel));
                    continue;
                }
                for (float t = 1f; t < 60f; t += .02f)
                {
                    Vector3 at = ray.Origin + ray.Direction * t;
                    if (_terrain.SampleHeight(at.X, at.Y) is not float ground || at.Z > ground) continue;
                    if (!Visible(pixel, at)) break;
                    _studyMarks.Add(at);
                    taken.Add(P(pixel));
                    break;
                }
            }
        Console.WriteLine($"[study-marks] taken {string.Join(' ', taken)}");
    }
}
