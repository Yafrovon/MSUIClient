using System.Numerics;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;

/// <summary>The Storybook lens bends the finished picture, so everything that maps between the screen
/// and the world has to bend with it: clicks, name plates, ground targets and sky rays.</summary>
internal static class StorybookLensClinicalChecks
{
    public static void Run()
    {
        PlainCameraIsUntouched();
        var size = new Vector2(2560, 1440);
        foreach (float warp in new[] { 0f, .4f, .75f, 1f })
            foreach (float aspect in new[] { 4f / 3f, 16f / 9f, 21f / 9f })
                foreach (float pitch in new[] { -.9f, -.2f, 0f, .27f, .7f, 1.4f })
                    foreach (float zoom in new[] { 2f, StorybookLensLaw.FramedZoom, 16f, 40f })
                        Lens(Camera(warp, aspect, pitch, zoom), new Vector2(size.Y * aspect, size.Y),
                            $"warp {warp} aspect {aspect:F2} pitch {pitch} zoom {zoom:F0}");
        FixedProfiles();
        RenderingTrials();
        DepthSurvivesTheWheel();
        FramingPutsTheHorizonHigh();
        PixelSizes();
        PaneStaysReachable();
        TargetStepsAside();
        OnlyTreesAreSmall();
        HoursComeBackToNoon();
        EveryPixelIsLookedAtAllOver();
    }

    /// <summary>Smooth edges come from looking at each pixel from places spread evenly inside it. A lens
    /// that moves further than that shakes the picture. One that is not put back moves clicks and names.</summary>
    private static void EveryPixelIsLookedAtAllOver()
    {
        var size = new Vector2(2560, 1369);
        var quarters = new int[4];
        Vector2 mean = Vector2.Zero;
        for (int frame = 0; frame < StorybookSettleLaw.Round; frame++)
        {
            Vector2 at = StorybookSettleLaw.Within(frame);
            Check(MathF.Abs(at.X) <= .5f && MathF.Abs(at.Y) <= .5f, $"frame {frame} looks outside its pixel: {at}");
            quarters[(at.X < 0f ? 0 : 1) + (at.Y < 0f ? 0 : 2)]++;
            mean += at / StorybookSettleLaw.Round;

            Camera camera = Camera(0f, size.X / size.Y, .27f, 9f);
            Vector3 world = camera.EyeTarget + new Vector3(3f, -2f, 1f);
            camera.TryProjectToScreen(world, size, out Vector2 still, out _);
            camera.Jitter = at * 2f / size;
            camera.TryProjectToScreen(world, size, out Vector2 moved, out _);
            Check(Vector2.Distance(moved - still, new Vector2(at.X, -at.Y)) < .02f, $"frame {frame} moves the lens by {moved - still}, not {at}");
        }
        Check(quarters.All(n => n >= 1) && mean.Length() < .1f, $"the pixel is looked at unevenly: {string.Join(' ', quarters)}, middle {mean}");
        Check(StorybookSettleLaw.Within(-1) == StorybookSettleLaw.Within(StorybookSettleLaw.Round - 1), "the round does not repeat");
    }

    /// <summary>Only trees are drawn small. Told by name, so held against what each model was seen to be.</summary>
    private static void OnlyTreesAreSmall()
    {
        foreach (string no in new[] { "StormwindStreetlamp01", "SilverPineDocks01", "SnakeSpineGiant01", "InnBedCanopy", "ElwynnTreeStump01", "PineCone" })
            Check(!StorybookTreeLaw.IsTree(@"World\Generic\" + no + ".m2"), $"{no} would be drawn as a small tree");
        string index = Path.Combine("MSUIClient", "Data", "model-index", "agent-tags.json");
        if (!File.Exists(index)) return;
        using var models = System.Text.Json.JsonDocument.Parse(File.ReadAllText(index));
        int trees = 0;
        var wrong = new List<string>();
        foreach (var model in models.RootElement.EnumerateObject())
        {
            if (!model.Name.EndsWith(".m2", StringComparison.OrdinalIgnoreCase) || !StorybookTreeLaw.IsTree(model.Name)) continue;
            trees++;
            if (!model.Value.GetProperty("function").EnumerateArray().Any(f => f.GetString() is { } what &&
                    new[] { "tree", "conifer", "palm", "sapling" }.Any(what.Contains))) wrong.Add(model.Name);
        }
        Check(trees > 350, $"only {trees} models count as trees");
        Check(wrong.Count <= 1, "not trees: " + string.Join(", ", wrong));     // DeadWindPassRockTree06 is an arch
        Check(StorybookTreeLaw.Size(0f) == Vector2.One, "trees are small although they are switched off");
    }

    private static void HoursComeBackToNoon()
    {
        Vector3 noon = new(.95f, .85f, .65f), night = new(.35f, .6f, .75f);
        var day = StorybookHourLaw.At(noon, noon, 0f, 1f);
        Check(Vector3.Distance(day.Relight, Vector3.One) < 1e-4f && Vector3.Distance(day.Mood, Vector3.One) < 1e-3f,
            $"noon is changed: {day}");
        var dark = StorybookHourLaw.At(night, noon, 1f, 1f);
        Check(Vector3.Distance(night * dark.Relight, noon) < 1e-3f, "night is not painted from the light of noon");
        Check(dark.Mood.Z > dark.Mood.X && dark.Mood.Y is > .4f and < 1f, $"night is not dim and cool: {dark.Mood}");
        var room = StorybookHourLaw.At(night, noon, 1f, 0f);
        Check(room.Relight == Vector3.One && room.Mood == Vector3.One, "the hour reaches indoors");
        Check(float.IsFinite(StorybookHourLaw.At(default, default, 1f, 1f).Relight.X), "a place without light breaks the picture");
    }

    private static Camera Camera(float warp, float aspect, float pitch, float zoom) => new()
    {
        Target = new Vector3(-8999, -82, 86), Yaw = -.59f, Pitch = pitch, Distance = zoom, EffectiveDistance = StorybookLensLaw.At(warp, zoom).Boom,
        EyeHeight = 2.6f, AspectRatio = aspect, FieldOfViewDegrees = StorybookLensLaw.At(warp, zoom).Degrees,
        LensLevel = 1f, LensCurve = warp * StorybookLensLaw.FullCurve,
    };

    private static void Lens(Camera camera, Vector2 size, string what)
    {
        // Pixel -> world -> pixel, out to the corners.
        for (int i = 0; i <= 8; i++)
            for (int j = 0; j <= 8; j++)
            {
                Vector2 pixel = size * new Vector2(i, j) / 8f;
                var ray = camera.ScreenPointToRay(pixel, size) ?? throw new InvalidOperationException($"no ray: {what}");
                Check(camera.TryProjectToScreen(ray.Origin + ray.Direction * 40f, size, out Vector2 back, out _) &&
                      Vector2.Distance(pixel, back) < .6f, $"{what}: {pixel} came back as {back}");
                // The scene is only rendered as far as -1..1. No corner may read beyond it.
                Vector2 ndc = pixel / size * 2f - Vector2.One;
                Vector2 source = StorybookLensLaw.Unbend(new Vector2(ndc.X, -ndc.Y), camera.LensHalfWidth,
                    camera.LensCurve, camera.LensSlide);
                Check(MathF.Abs(source.X) < 1.0005f && MathF.Abs(source.Y) < 1.0005f,
                    $"{what}: the picture needs {source}, outside the rendered frame");
            }
        // The body stays where an ordinary camera shows it: the look target is the picture's middle.
        Check(camera.TryProjectToScreen(camera.EyeTarget, size, out Vector2 middle, out _) &&
              Vector2.Distance(middle, size * .5f) < 1f, $"{what}: look target is at {middle}");
        // Uprights stay upright at the edges while the lens can be held level.
        if (MathF.Abs(camera.Pitch) > .05f) return;
        foreach (float side in new[] { -5f, 5f })
        {
            Vector3 foot = camera.Position + camera.FlatForward * 9f + camera.FlatRight * side;
            camera.TryProjectToScreen(foot, size, out Vector2 low, out _);
            camera.TryProjectToScreen(foot + Vector3.UnitZ * 4f, size, out Vector2 high, out _);
            Check(MathF.Abs(low.X - high.X) < .75f, $"{what}: an upright leans by {high.X - low.X} pixels");
        }
    }

    private static void FixedProfiles()
    {
        var size = new Vector2(1448, 1086);
        foreach (int fov in new[] {32, 38, 44, 50, 82})
        {
            float distance = StorybookLensLaw.Framing(fov);
            var view = StorybookLensLaw.Profile(fov, .75f, distance);
            float half = MathF.Tan(view.Degrees * MathF.PI / 360f);
            Check(view.Degrees == fov && view.Boom == distance, $"wrong physical boom at {fov}");
            Check(StorybookLensLaw.Profile(fov, .75f, 0f).Boom == 0f, $"lost first person at {fov}");
            Camera camera = Camera(.75f, size.X / size.Y, MathF.Atan(.37f * half), distance);
            camera.EffectiveDistance = view.Boom;
            camera.FieldOfViewDegrees = view.Degrees;
            Lens(camera, size, $"fixed {fov}");
            camera.TryProjectToScreen(camera.Target, size, out Vector2 feet, out _);
            camera.TryProjectToScreen(camera.Target + 2.04f * Vector3.UnitZ, size, out Vector2 crown, out _);
            float share = (feet.Y - crown.Y) / size.Y;
            Check(share is >= .16f and <= .22f && feet.Y / size.Y is >= .745f and <= .80f,
                $"fixed {fov}: figure {share:P1}, feet {feet.Y / size.Y:P1}");
        }
        var original = StorybookStyle.Original();
        Check(original.SoftPixels == 0 && original.Scenery == 0 && original.SunShadows == 0, "original finish or cast shadows changed");
        Vector3 tint = new(.7f, .6f, .5f);
        Check(original.Lighting(tint,tint,1f) == (tint,tint), "original light changed");
        Check(new StorybookStyle().Lighting(tint,tint,0f) == (tint,tint), "sunlight applied inside");
        var (sun, sky) = new StorybookStyle().Lighting(Vector3.One,Vector3.One,1f);
        Check(sun.X > sun.Z && sky.Z > sky.X && sky.Y < .86f && sun.Y > 1.14f, "daylight split missing");
    }

    private static void PlainCameraIsUntouched()
    {
        var camera = new Camera { Target = new Vector3(10, 20, 30), Pitch = .5f, Yaw = 1f };
        Matrix4x4 plain = Matrix4x4.CreatePerspectiveFieldOfView(camera.FieldOfViewDegrees * MathF.PI / 180f,
            camera.AspectRatio, camera.NearPlane, camera.FarPlane);
        Check(camera.Projection == plain && camera.LensAxis == camera.Forward && camera.LensMargin == 1f &&
              camera.LensSlide == 0f, "an ordinary camera must not notice the Storybook lens");
        Check(StorybookLensLaw.Bend(new Vector2(.3f, -.8f), 1.4f, 0f, .2f) == new Vector2(.3f, -.8f),
            "zero curve must not move a pixel");
    }

    /// <summary>Scrolling out used to take the eye away and the whole effect with it. The body has to
    /// get as small as without the lens, while what stands behind it keeps shrinking fast.</summary>
    private static void DepthSurvivesTheWheel()
    {
        static float Shrinks(float boom, float behind) => (boom + behind) / boom;
        foreach (float warp in new[] { 0f, .3f, .75f, 1f })
        {
            var last = StorybookLensLaw.At(warp, 0f);
            for (float zoom = .05f; zoom <= 40f; zoom += .05f)
            {
                var (boom, degrees) = StorybookLensLaw.At(warp, zoom);
                float plain = zoom * MathF.Tan(StorybookLensLaw.NarrowDegrees * MathF.PI / 360f);
                float size = boom * MathF.Tan(degrees * MathF.PI / 360f);
                Check(MathF.Abs(size - plain) < .002f * plain + 1e-4f, $"warp {warp} zoom {zoom:F2}: the body changes size");
                Check(boom <= zoom + 1e-4f && boom >= last.Boom - 1e-4f && boom - last.Boom < .06f &&
                      degrees >= last.Degrees - .01f && degrees - last.Degrees < 1.2f,
                    $"warp {warp} zoom {zoom:F2}: the wheel jumps from {last} to {(boom, degrees)}");
                last = (boom, degrees);
            }
        }
        foreach (float zoom in new[] { StorybookLensLaw.FramedZoom, 12f, 16f })
            Check(Shrinks(StorybookLensLaw.At(.75f, zoom).Boom, 8f) > 2.1f,
                $"zoom {zoom:F0}: eight yards behind the body look like {Shrinks(StorybookLensLaw.At(.75f, zoom).Boom, 8f):F2}x");
    }

    private static void FramingPutsTheHorizonHigh()
    {
        foreach (float warp in new[] { 0f, .75f, 1f })
        {
            float half = MathF.Tan(StorybookLensLaw.At(warp, StorybookLensLaw.FramedZoom).Degrees * MathF.PI / 360f);
            Camera camera = Camera(warp, 16f / 9f, MathF.Atan(StorybookLensLaw.HorizonRise * half), StorybookLensLaw.FramedZoom);
            var size = new Vector2(1600, 900);
            camera.TryProjectToScreen(camera.Target, size, out Vector2 feet, out _);
            camera.TryProjectToScreen(camera.Target + Vector3.UnitZ * 2f, size, out Vector2 head, out _);
            camera.TryProjectToScreen(camera.Position + camera.FlatForward * 1500f, size, out Vector2 horizon, out _);
            Check((feet.Y - head.Y) / size.Y is > .17f and < .24f, $"warp {warp}: body is {(feet.Y - head.Y) / size.Y:P0} of the picture");
            Check(horizon.Y / size.Y is > .28f and < .38f, $"warp {warp}: horizon at {horizon.Y / size.Y:P0}");
        }
    }

    private static void PaneStaysReachable()
    {
        foreach (var display in new[] { new Vector2(640, 480), new Vector2(1600, 900), new Vector2(3840, 2160), new Vector2(100, 100) })
            foreach (var moved in new[] { Vector2.Zero, new Vector2(9000, -9000), new Vector2(-9000, 9000) })
            {
                Vector2 at = StorybookPaneLaw.Origin(display, moved), end = at + StorybookPaneLaw.Size;
                Check(at.X >= 0 && at.Y >= 0 && (display.X < 640 || end.X <= display.X && end.Y <= display.Y),
                    $"the pane leaves a {display} screen at {at}");
            }
        foreach (var (low, high, step) in new[] { (0f, 1f, .01f), (0f, 6f, 1f), (0f, 1.5f, .01f) })
        {
            Check(StorybookPaneLaw.Value(-3f, low, high, step) == low && StorybookPaneLaw.Value(9f, low, high, step) == high,
                "a pane slider does not reach its ends");
            for (float value = low; value <= high; value += step)
                Check(MathF.Abs(StorybookPaneLaw.Value(StorybookPaneLaw.Along(value, low, high), low, high, step) - value) < .001f,
                    $"a pane slider moves by itself at {value}");
        }
    }

    private static void TargetStepsAside()
    {
        HudLayoutLaw.SnapBox Box(float x, float y) => new(new Vector2(x, y), new Vector2(218, 106));
        var panel = new HudLayoutLaw.SnapBox(new Vector2(20, 16), new Vector2(252, 92));
        // Stock place, a place saved in a layout, and one just too close.
        foreach (float x in new[] { 257f, 260f, 280f })
            Check(MathF.Abs(x + HudLayoutLaw.SideStep(Box(x, 8), panel, 16) - 288) < .01f, $"a target at {x} still touches your panel");
        foreach (var clear in new[] { Box(288, 8), Box(700, 8), Box(30, 108) })
            Check(HudLayoutLaw.SideStep(clear, panel, 16) == 0f, $"a target at {clear.Min} was clear and still moved");
        // Your panel moved to the middle: the target goes to the nearer side, never off the screen.
        panel = panel with { Min = new Vector2(600, 16) };
        Check(HudLayoutLaw.SideStep(Box(400, 8), panel, 16) == -34f && HudLayoutLaw.SideStep(Box(800, 8), panel, 16) == 68f,
            "a target does not take the nearer side");
        Check(HudLayoutLaw.SideStep(Box(60, 8), panel with { Min = new Vector2(100, 16) }, 16) == 308f, "a target left the screen");
    }

    private static void PixelSizes() =>
        Check(StorybookPass.PixelFor(1080, 0) == 1 && StorybookPass.PixelFor(1440, 0) == 1 &&
              StorybookPass.PixelFor(2160, 0) == 2 && StorybookPass.PixelFor(600, 0) == 1 &&
              StorybookPass.PixelFor(1440, 5) == 5, "painted pixel sizes drifted");

    private static void RenderingTrials()
    {
        var display = new GameSettings.DisplaySettings { Storybook = false, Painterly = true };
        var saved = display.StorybookStyle;
        saved.Fov = 44;
        Check(RenderingTrial.Active(display) == null, "trials should start off");
        int count = RenderingTrial.Titles.Length;
        Check(count >= 3 && RenderingTrial.At(-1) == RenderingTrial.At(count - 1) &&
            RenderingTrial.At(count) == RenderingTrial.At(0), "trial cycle does not wrap");
        display.RenderingTrials = true;
        for (int i = 0; i < count; i++)
        {
            display.RenderingTrialId = RenderingTrial.At(i).Id;
            var trial = RenderingTrial.Active(display);
            Check(trial?.Style is { SoftPixels: 0, Scenery: 0, SunShadows: 0 }, "a saved trial inherited the new treatment");
            Check(trial != null && RenderingTrial.Index(trial.Id) == i && trial.Style != saved, "trial selection");
        }
        display.RenderingTrials = false;
        Check(RenderingTrial.Active(display) == null && display.RenderingTrialId == RenderingTrial.At(-1).Id &&
            !display.Storybook && display.Painterly && display.StorybookStyle == saved && saved.Fov == 44,
            "turning off trials should preserve the last choice and the usual display");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("storybook-lens-check: " + message);
    }
}
