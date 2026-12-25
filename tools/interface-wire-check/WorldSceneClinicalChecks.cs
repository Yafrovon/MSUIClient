using System.Numerics;
using MSUIClient;
using MSUIClient.Engine;
using MSUIClient.Formats;
using MSUIClient.World;
using MSUIClient.World.Units;
using MSUIClient.World.Wmo;

/// <summary>Light, fog, sky, water, building visibility and grass: the rules behind what a scene
/// looks like, run on worked numbers and on the shipped data.</summary>
internal static class WorldSceneClinicalChecks
{
    public static void Run()
    {
        CheckLightKeys();
        CheckBrightness();
        CheckClutter();
        CheckWaterDepth();
        CheckSceneMedium();
        CheckMotes();
        CheckSky();
        CheckUnitSun();
        CheckRoomFog();
        CheckPortalFlood();
        CheckGameData();
    }

    private static void CheckLightKeys()
    {
        static bool Is((int From, int To, float Fraction) s, int from, int to, float fraction) =>
            s.From == from && s.To == to && MathF.Abs(s.Fraction - fraction) < 1e-4f;
        float[] shuffled = [6f, 12f, 0f];
        Check(Is(LightKeyLaw.Segment(shuffled, 9f), 0, 1, .5f) && Is(LightKeyLaw.Segment(shuffled, 18f), 1, 2, .5f) &&
              Is(LightKeyLaw.Segment(shuffled, 3f), 2, 0, .5f),
            "an unsorted light row must be walked in file order as a cycle");
        Check(Is(LightKeyLaw.Segment([6f, 18f], 0f), 1, 0, .5f) && Is(LightKeyLaw.Segment([6f, 18f], 12f), 0, 1, .5f) &&
              Is(LightKeyLaw.Segment([7f], 3f), 0, 0, 0f),
            "a sorted light row must still wrap over midnight");
    }

    private static void CheckBrightness()
    {
        Check(!ScreenBrightnessLaw.Runs(new GameSettings().Display.ScreenBrightness) &&
              ScreenBrightnessLaw.Apply(.3f, 0f) == .3f, "screen brightness must be neutral by default");
        Check(ScreenBrightnessLaw.Apply(.25f, .5f) is > .499f and < .501f &&
              ScreenBrightnessLaw.Apply(.25f, -.5f) is > .124f and < .126f &&
              ScreenBrightnessLaw.Apply(0f, .5f) == 0f && ScreenBrightnessLaw.Apply(1f, -.5f) == 1f &&
              ScreenBrightnessLaw.Clamp(float.NaN) == 0f && ScreenBrightnessLaw.Clamp(9f) == .5f &&
              ScreenBrightnessLaw.Step(.06f) is > .049f and < .051f,
            "screen brightness must bend the middle of the picture and leave black and white alone");
    }

    private static void CheckClutter()
    {
        float depth = ClutterReachLaw.VisibleDepth(30f, 45f, .5f);
        Check(depth == 37.5f && ClutterReachLaw.Fade(30f, 30f, 45f) == 1f && ClutterReachLaw.Fade(45f, 30f, 45f) == 0f,
            "grass must fade by view depth between the two distances");
        float reach = ClutterReachLaw.ScatterRadius(45f, depth, 1f, .6f);
        Check(MathF.Abs(reach - 37.5f * MathF.Sqrt(2.36f)) < .01f && ClutterReachLaw.ScatterRadius(45f, 10f, 1f, .6f) == 45f,
            "grass must be planted out to the screen corners, and never less than the setting asks");
    }

    private static void CheckWaterDepth()
    {
        Check(LiquidDepthLaw.Ramp(42, ocean: false) == 1f && LiquidDepthLaw.Ramp(21, ocean: false) == .5f &&
              LiquidDepthLaw.Ramp(51, ocean: true) == .2f && LiquidDepthLaw.Ramp(255, ocean: true) == 1f,
            "a lake reaches its far colour at 42, the sea only at 255");
        Check(LiquidDepthLaw.Drawn(.5f, 100f, LiquidDepthLaw.NeutralRate) == .5f &&
              MathF.Abs(LiquidDepthLaw.Drawn(LiquidDepthLaw.NoByte, 10f, .12f) - (1f - MathF.Exp(-1.2f))) < 1e-5f,
            "the authored depth is used as it is at the slider's rest, and pools keep the yards curve");
        Check(LightIntBandTable.OceanCloseBand == 14 && LightIntBandTable.OceanFarBand == 15 &&
              LightIntBandTable.RiverCloseBand == 16 && LightIntBandTable.RiverFarBand == 17,
            "the four water colours are bands 14 to 17");
    }

    private static void CheckSceneMedium()
    {
        Check(SceneLightLaw.Classify(1, true) == EyeLiquid.Ocean && SceneLightLaw.Classify(1, false) == EyeLiquid.Water &&
              SceneLightLaw.Classify(4, true) == EyeLiquid.Water && SceneLightLaw.Classify(3, false) == EyeLiquid.Slime &&
              SceneLightLaw.Classify(6, false) == EyeLiquid.Magma, "the eye's liquid is misread");
        Check(SceneLightLaw.FixedParams(EyeLiquid.Slime) == 6 && SceneLightLaw.FixedParams(EyeLiquid.Magma) == 7 &&
              SceneLightLaw.FixedParams(EyeLiquid.Ocean) == 0, "slime and magma own one light set each");
        Check(SceneLightLaw.DepthScale(EyeLiquid.Water, -100f) == (1f, 1f) &&
              SceneLightLaw.DepthScale(EyeLiquid.Ocean, 0f) == (1f, 1f) &&
              SceneLightLaw.DepthScale(EyeLiquid.Ocean, -15f) == (.75f, .875f) &&
              SceneLightLaw.DepthScale(EyeLiquid.Ocean, -400f) == (.5f, .75f), "only the sea dims with depth");
        Check(ScreenMediumLaw.Death(Vector3.Zero) == Vector3.Zero && ScreenMediumLaw.Death(Vector3.One) == Vector3.One &&
              ScreenMediumLaw.Death(new Vector3(1f, 0f, 0f)) is var red && red.Z > red.X && red.Y > red.X &&
              red.X < .6f, "a ghost's world must lose its colours to a cold grey");
        Check(ScreenMediumLaw.WavePhase(3.174 * 2 + 1.587) is var phase && MathF.Abs(phase.X - .5f) < 1e-3f &&
              ScreenMediumLaw.WaveOffset(new Vector2(.3f, .7f), new Vector2(1920, 1080), phase).Length() <= 4.25f,
            "the underwater wobble must stay within three pixels a side and repeat");
    }

    private static void CheckMotes()
    {
        var field = new UnderwaterMoteField();
        var motes = new UnderwaterMoteField.Mote[UnderwaterMoteField.DrawLimit];
        int Collect() => field.Collect(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, 1f, .6f, motes);
        field.Update(EyeLiquid.None, Vector3.Zero, .1f);
        Check(Collect() == 0, "no specks may show in the air");
        field.Update(EyeLiquid.Water, Vector3.Zero, .1f);
        int seen = Collect();
        Vector3 before = field.Offset(0);
        field.Update(EyeLiquid.Water, new Vector3(1f, 0f, 0f), 0f);
        float moved = before.X - field.Offset(0).X;
        Check(seen > 300 && (MathF.Abs(moved - 1f) < .01f || MathF.Abs(moved + 29f) < .01f),
            "the specks must stay in place in the water while the eye swims past");
        for (int i = 0; i < 400; i++) field.Update(EyeLiquid.Water, new Vector3(i * .3f, 0f, 0f), .016f);
        for (int i = 0; i < UnderwaterMoteField.Count; i++)
            Check(MathF.Abs(field.Offset(i).X) <= 15.5f && MathF.Abs(field.Offset(i).Z) <= 15.5f, "a speck left its box");
        field.Update(EyeLiquid.Slime, Vector3.Zero, .1f);
        Check(Collect() == 0, "slime has no specks");
    }

    private static void CheckSky()
    {
        Check(CelestialLaw.SunDirection(12f).Z > .99f && CelestialLaw.SunDirection(0f).Z < 0f &&
              MathF.Abs(CelestialLaw.SunDirection(5.5f).Z - MathF.Cos(100f * MathF.PI / 180f)) < 1e-3f,
            "the drawn sun must be overhead at noon and below the horizon at night");
        Check(CelestialLaw.MoonDirection(0f).Z > .8f && CelestialLaw.MoonDirection(12f).Z < 0f,
            "the moon must stand high at midnight and be down at noon");
        Check(CelestialLaw.StarAlpha(0f) == 1f && CelestialLaw.StarAlpha(12f) == 0f && CelestialLaw.StarAlpha(5f) == 0f &&
              CelestialLaw.StarAlpha(3.75f) is > .4f and < .6f, "stars belong to the night");
        Check(CelestialLaw.StormAlpha(0f) == 1f && CelestialLaw.StormAlpha(1f) == 0f &&
              CelestialLaw.HorizonFade(0f) == 0f && CelestialLaw.HorizonFade(.1f) == 1f,
            "storm and horizon must hide the bodies");
        Check(CelestialLaw.GlareTarget(1f, .5f, 0f, false, 1f) == 1f && CelestialLaw.GlareTarget(1f, .5f, 1f, false, 1f) == 0f &&
              CelestialLaw.GlareTarget(1f, .5f, .5f, true, 1f) == 1f && CelestialLaw.GlareTarget(1f, .5f, 0f, true, 1f) == 0f &&
              CelestialLaw.GlareTarget(1f, .5f, 0f, false, 0f) == 0f && CelestialLaw.GlareTarget(1f, 0f, 0f, false, 1f) == 0f,
            "a glare must end behind cloud, behind a hill and at the horizon");
        // The light that falls on the world is a separate, settled rule: it never sets.
        var scene = new WorldAtmosphere { Mode = LightingMode.Parity112 };
        Vector3 grey = new(.5f);
        scene.SetAuthored(grey, grey, grey, grey, grey, grey, grey, grey, 100f, 400f);
        for (float h = 0f; h < 24f; h += .5f)
        {
            scene.TimeOfDayHours = h;
            scene.Evaluate();
            Check(scene.SunDirection.Z > 0f, "the scene light must never set");
        }
    }

    private static void CheckUnitSun()
    {
        Check(UnitGroundShadeLaw.Target(false, false, false) == 2.5f && UnitGroundShadeLaw.Target(false, false, true) == .5f &&
              UnitGroundShadeLaw.Target(false, true, true) == 2.5f && UnitGroundShadeLaw.Target(true, false, true) == 1f,
            "a unit takes 2.5 of the sun, 0.5 in painted shadow, 1 indoors, and a bridge has no painted shadow");
        float i = 2.5f;
        for (int f = 0; f < 6; f++) i = UnitGroundShadeLaw.Step(i, .5f, .1f);
        Check(i == .5f && UnitGroundShadeLaw.Step(2.5f, .5f, .3f) is > 1.49f and < 1.51f,
            "the change must take six tenths of a second, evenly");
        Check(UnitGroundShadeLaw.Shader(2.5f, .8f, 0f) == Vector2.Zero, "night must keep its exact old light");
        Vector2 day = UnitGroundShadeLaw.Shader(2.5f, .8f, 1f);
        Check(MathF.Abs(.8f * (1f + day.X) - 2.5f) < 1e-5f && day.Y == 1f,
            "by day the unit's strength counts from the raw sun colour, not the scene's scaled one");

        var map = new byte[64 * 64];
        map[2 * 64 + 5] = 255;   // row 2 from the north edge, column 5 from the west edge
        const float chunk = 533.33333f / 16f, texel = chunk / 64f;
        Check(UnitGroundShadeLaw.InPaintedShadow(map, 100f, 50f, 100f - 2.5f * texel, 50f - 5.5f * texel, chunk) &&
              !UnitGroundShadeLaw.InPaintedShadow(map, 100f, 50f, 100f - 5.5f * texel, 50f - 2.5f * texel, chunk) &&
              !UnitGroundShadeLaw.InPaintedShadow(null, 100f, 50f, 99f, 49f, chunk),
            "the painted shadow is read on the wrong axis");

        var shade = new UnitGroundShade { PaintedShadow = (x, _) => x > 10f, OnBuilding = p => p.Z > 5f };
        shade.BeginFrame(10, 1f, 1f, 1);
        Check(MathF.Abs(shade.For(1, Vector3.Zero, false).X - 1.5f) < 1e-5f, "a unit must appear fully lit, not ramp in");
        shade.BeginFrame(10.1, 1f, 1f, 1);
        shade.For(1, new Vector3(11f, 0f, 0f), false);
        Check(shade.IntensityOf(1) is > 2.1f and < 2.2f, "stepping into shadow must ease");
        shade.BeginFrame(10.2, 1f, 1f, 1);
        shade.For(2, new Vector3(20f, 0f, 9f), false);
        Check(shade.IntensityOf(2) == 2.5f, "a bridge over shadowed ground is in the sun");
        shade.BeginFrame(10.3, 0f, 1f, 1);
        Check(shade.For(1, new Vector3(11f, 0f, 0f), false) == Vector2.Zero, "at night the ground says nothing");
    }

    private static void CheckRoomFog()
    {
        static WmoFog Fog(uint flags, float x, float inner, float outer, float end, float grey) =>
            new(flags, new Vector3(x, 0f, 0f), inner, outer, end, .25f, new Vector3(grey));
        Check(WmoFogLaw.Select([Fog(0, 0, 0, 9, 100, 1)], [0, 0, 0, 0], Vector3.Zero) is null,
            "a building with one fog record keeps the outdoor fog");
        WmoFog[] two = [Fog(0, 0, 0, 0, 200, 0), Fog(0, 10, 5, 25, 80, 1)];
        Check(WmoFogLaw.Select(two, [1, 0, 0, 0], new Vector3(10, 0, 0))!.Value.End == 80f &&
              MathF.Abs(WmoFogLaw.Select(two, [1, 0, 0, 0], new Vector3(25, 0, 0))!.Value.End - 140f) < .01f &&
              WmoFogLaw.Select(two, [1, 0, 0, 0], new Vector3(40, 0, 0))!.Value.End == 200f,
            "a fog volume must blend in by its radius");
        two[1] = Fog(1, 10, 5, 25, 80, 1);
        Check(WmoFogLaw.Select(two, [1, 0, 0, 0], new Vector3(10, 0, 0))!.Value.End == 200f,
            "a record flagged 1 must not take part");
        var mixed = WmoFogLaw.Mix(Vector3.One, 50f, 300f, new WmoFogLaw.Fog(Vector3.Zero, 1000f, .2f), 1f, 350f);
        Check(mixed.End == 350f && mixed.Start == 70f && mixed.Color == Vector3.Zero &&
              WmoFogLaw.Mix(Vector3.One, 50f, 300f, default, 0f, 350f) == (Vector3.One, 50f, 300f),
            "a building's fog may never end beyond what is drawn");
    }

    /// <summary>A street of rooms along +X: room 0 (camera), room 1, outdoor walls 2 (straight ahead,
    /// through the doorway), 3 (far to the side) and 4 (flagged to draw always, behind the camera).</summary>
    private static WmoPortalFlood.Graph TestBuilding(uint secondRoomFlags)
    {
        static WmoPortal Door(int start, float x) => new()
        { StartVertex = (ushort)start, VertexCount = 4, NormalX = -1f, PlaneDistance = x };
        var vertices = new List<(float, float, float)>();
        foreach (float x in new[] { 10f, 20f })
            vertices.AddRange([(x, -1f, -1f), (x, 1f, -1f), (x, 1f, 1f), (x, -1f, 1f)]);
        WmoPortalRef Ref(int portal, int group, int side) =>
            new() { PortalIndex = (ushort)portal, GroupIndex = (ushort)group, Side = (short)side };
        WmoPortalFlood.Group Box(int index, uint flags, int start, int count, float x0, float x1, float y0, float y1) =>
            new(index, flags, start, count, new Vector3(x0, y0, -5), new Vector3(x1, y1, 5));
        return new WmoPortalFlood.Graph(
            [Box(0, 0x2000, 0, 1, 0, 10, -5, 5), Box(1, secondRoomFlags, 1, 2, 10, 20, -5, 5),
             Box(2, 0x8, 3, 1, 20, 60, -5, 5), Box(3, 0x8, 4, 0, 20, 30, 40, 60),
             Box(4, 0x10008, 4, 0, -60, -50, -5, 5)],
            [Door(0, 10f), Door(4, 20f)],
            [Ref(0, 1, 1), Ref(0, 0, -1), Ref(1, 2, 1), Ref(1, 1, -1)], vertices);
    }

    private static void CheckPortalFlood()
    {
        static Matrix4x4 View(Vector3 forward) => Matrix4x4.CreateLookAt(Vector3.Zero, forward, Vector3.UnitZ) *
            Matrix4x4.CreatePerspectiveFieldOfView(1f, 1.6f, .2f, 1000f);
        var graph = TestBuilding(0x2000);
        var eye = new Vector3(1f, 0f, 0f);
        var ahead = WmoPortalFlood.Compute(graph, [0], Matrix4x4.Identity, eye, View(Vector3.UnitX));
        Check(ahead.Visible.SetEquals([0, 1, 2, 4]) && ahead.Windows.Count == 1,
            "only the outdoor walls seen through the doorway may draw, plus the ones flagged to draw always");
        Check(ahead.SameInterior.SetEquals([0, 1]), "the camera's fog covers its interior and stops at the open air");
        var away = WmoPortalFlood.Compute(graph, [0], Matrix4x4.Identity, eye, View(-Vector3.UnitX));
        Check(away.Visible.SetEquals([0, 4]) && away.Windows.Count == 0, "a doorway behind the camera shows nothing");
        Check(WmoPortalFlood.Compute(TestBuilding(0x2040), [0], Matrix4x4.Identity, eye, View(Vector3.UnitX))
              .SameInterior.SetEquals([0]), "a daylit street must not take the room's fog");
        var outside = WmoPortalFlood.Compute(graph, null, Matrix4x4.Identity, new Vector3(50f, 0f, 0f), View(-Vector3.UnitX));
        Check(outside.Visible.SetEquals([0, 1, 2, 3, 4]) && outside.SameInterior.Count == 0,
            "from outside every outdoor group starts the walk");
        // The same building placed elsewhere must answer the same.
        Matrix4x4 placed = Matrix4x4.CreateRotationZ(MathF.PI / 2f) * Matrix4x4.CreateTranslation(1000f, 2000f, 30f);
        Check(WmoPortalFlood.Compute(graph, [0], placed, Vector3.Transform(eye, placed), View(Vector3.UnitY))
              .Visible.SetEquals([0, 1, 2, 4]), "the walk must follow the building's placement");
        Check(!WmoPortalFlood.Compute(graph, [99], Matrix4x4.Identity, eye, View(Vector3.UnitX)).Seeded,
            "an unknown room must leave the decision to the caller");
    }

    private static void CheckGameData()
    {
        string data = Path.Combine(ClientConfig.FindRepoRoot(), "GameData", "Data");
        if (!Directory.Exists(data)) return;

        var lighting = new ExteriorLighting();
        lighting.Load(data);
        Check(lighting.Ready, "the light tables did not load: " + lighting.Status);
        var elwynn = new Vector3(-9460f, 60f, 56f);
        var dry = lighting.Resolve(0, elwynn, 12f);
        var wet = lighting.Resolve(0, elwynn, 12f, liquid: EyeLiquid.Water);
        var dead = lighting.Resolve(0, elwynn, 12f, ghost: true);
        var deadInWater = lighting.Resolve(0, elwynn, 12f, liquid: EyeLiquid.Water, ghost: true);
        var lava = lighting.Resolve(0, elwynn, 12f, liquid: EyeLiquid.Magma);
        Check(wet.FogEnd < dry.FogEnd * .6f && wet.FogStart < 0f && wet.FogColor != dry.FogColor,
            "under water the zone's own close, coloured fog must be used");
        Check(dead.FogColor != dry.FogColor && MathF.Abs(dead.FogEnd - 180.6f) < 1f &&
              dead.FogColor == deadInWater.FogColor, "a ghost must get the death light, in water too");
        Check(lava.FogEnd is > 20f and < 35f && lava.FogColor is { X: > .7f, Z: < .05f }, "lava must close in red");
        Check(lighting.Params(12) is { Glow: > .64f and < .66f } p && MathF.Abs(p.WaterShallowAlpha - .5f) < .01f &&
              MathF.Abs(p.WaterDeepAlpha - 1f) < .01f && MathF.Abs(p.OceanShallowAlpha - .75f) < .01f,
            "the light set's glow and water opacities are read from the wrong columns");

        using var mpq = new MpqMount(data);
        foreach (string file in new[] { @"Environments\Stars\Stars.m2", @"Environments\Stars\DeathClouds.m2" })
            Check(mpq.ReadFile(file) is { } bytes && M2Reader.Parse(bytes) is not null, file + " is unreadable");

        const string deadmines = @"World\wmo\Dungeon\AZ_Deadmines\AZ_Deadmines_B.wmo";
        WmoRootData root = WmoReader.ParseRoot(mpq.ReadFile(deadmines)!)!;
        Check(root.Fogs.Count == 2 && MathF.Abs(root.Fogs[0].End - 111.1f) < .2f && root.Fogs[0].Color.X < .05f &&
              root.Fogs[1].Flags == 1, "the Deadmines' own teal fog is misread");
        CheckWaterBytes(data);
    }

    private static void CheckWaterBytes(string data)
    {
        // Crystal Lake in Elwynn: a shallow shore and a middle past the lake's full depth.
        var adt = AdtTerrainReader.ReadFromMpq(data, "Azeroth", 49, 32) ??
            throw new InvalidDataException("the Elwynn tile did not load");
        byte[] depths = [.. adt.Chunks!.Where(c => c?.Liquid is { Count: > 0 })
            .SelectMany(c => c.Liquid!).SelectMany(l => l.VertexDepths)];
        Check(depths.Length > 81 && depths.Min() < 10 && depths.Max() >= 42, "the map's water depth bytes are not read");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
