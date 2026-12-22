using System.Numerics;
using MSUIClient.Engine.UI;
using static MSUIClient.Creator.Sketch.SketchShapeKind;
using static MSUIClient.Creator.Sketch.SketchSurface;
using static System.MathF;

namespace MSUIClient.Creator.Sketch;

// Casts with a subject of their own (Arsenal, December 19). The weather pieces follow the
// thunderhead: a sky, something falling from it and what it does to the ground, all at once.
// Each is drawn so it reads from the side and from behind the caster. Visuals only.
public static partial class StudioSketch
{
    // A cloud that gathers and stays.
    private static void CloudBank(Sculpt s, string name, int n, Vector3 centre, float radius, float size, Vector3 tint, float t,
        float alpha = .5f, bool dark = false)
    {
        for (int i = 0; i < n; i++)
        {
            float a = Tau * i / n;
            var p = s.Light($"{name} {i}", centre + Polar(a, i == 0 ? 0 : radius, .3f * (i % 2)), size * (.85f + .15f * (i % 3)), tint, Smoke, alpha);
            if (dark) p.Look.Blend = SketchBlend.Alpha;
            Sprout(p, t + .04f * i, .4f, .3f).Motion.FadeIn = .2f;
        }
    }

    // Streaks that fall from a height in turn: rain, hail, embers.
    private static void Fall(Sculpt s, string name, int n, float radius, float top, float length, Vector3 a, Vector3 b, float t,
        float span, float slant = .2f, float width = .16f, float time = .32f)
    {
        for (int i = 0; i < n; i++)
        {
            float angle = i * 2.4f, r = radius * Sqrt((i + .5f) / n);
            var at = Polar(angle, r, top) - new Vector3(slant * top, 0, 0);
            var drop = s.Streak($"{name} {i}", at + new Vector3(-slant * length, 0, length), at, width, i % 2 == 0 ? a : b, .8f);
            Brief(drop, t + span * ((i * 7) % n) / n, time).Motion.Ease = SketchEase.Linear;
            drop.Motion.FadeOut = .04f;
            drop.Motion.Direction = SketchDirection.Custom;
            drop.Motion.CustomDirection = Vector3.Normalize(new(slant, 0, -1));
            drop.Motion.Distance = top;
        }
    }

    private static Vector3 TurnX(Vector3 p, Vector3 pivot, float degrees)
    {
        float c = Cos(degrees * PI / 180), sn = Sin(degrees * PI / 180);
        var d = p - pivot;
        return pivot + new Vector3(d.X, d.Y * c - d.Z * sn, d.Y * sn + d.Z * c);
    }

    private static SketchDoc WonderLanding(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var chest = new Vector3(0, 0, .85f);
        var diag = Vector3.Normalize(new Vector3(1, 1, 0));
        float hold = 2.4f;
        switch (plan.Burst)
        {
            case 74: // Whiteout
            {
                var snow = new Vector3(.9f, .95f, 1);
                CloudBank(s, "Snow cloud", 7, new(0, 0, 5), 1.8f, 3.8f, new(.3f, .34f, .42f), 0, .45f);
                Late(s.Floor("Frost", new(0, 0, .08f), 6.4f, light, Fracture, .7f), .2f).Motion.GrowFrom = .15f;
                s.Doc.Pieces[^1].Motion.Duration = 1.6f;
                for (int i = 0; i < 30; i++)
                {
                    float a = i * 2.4f, r = 2.4f * Sqrt((i + .5f) / 30);
                    var flake = s.Light($"Flake {i}", Polar(a, r, 4.8f), .26f + .08f * (i % 3), snow, Starburst, .9f);
                    Brief(flake, .15f + 1.3f * ((i * 7) % 30) / 30, 1.1f).Motion.Ease = SketchEase.Linear;
                    flake.Motion.Direction = SketchDirection.Custom;
                    flake.Motion.CustomDirection = Vector3.Normalize(new(.25f, .1f, -1));
                    flake.Motion.Distance = 4.7f;
                    flake.Motion.JitterYards = .2f;
                    flake.Motion.JitterSmooth = true;
                    flake.Motion.JitterSeed = i;
                }
                for (int i = 0; i < 8; i++)
                {
                    float a = Tau * i / 8 + .3f, r = .9f + .7f * (i % 2), h = .8f + .35f * (i % 3);
                    var ice = s.Limb($"Icicle {i}", Polar(a, r), Polar(a, r * 1.08f, h), .34f, snow, Ivory, kind: Cone);
                    ice.Shape.Segments = 6;
                    Sprout(ice, .5f + .1f * i, .3f, .05f);
                }
                for (int i = 0; i < 4; i++)
                {
                    var gust = s.Streak($"Gust {i}", new(-3.4f, 1.2f * (i - 1.5f), .7f + .5f * i), new(-.6f, 1.2f * (i - 1.5f), .6f + .5f * i), .5f, snow, .5f, Slipstream);
                    Brief(gust, .3f + .35f * i, .5f).Motion.Distance = 4.5f;
                }
                Puffs(s, "Ground mist", 6, default, 1.9f, 2, light, .4f, 1.6f, .3f, .22f);
                Flash(s, "Bite", chest, 2.6f, snow, .1f);
                hold = 2.8f;
                break;
            }
            case 75: // Rainbow
            {
                CloudBank(s, "Rain cloud", 6, new(0, 0, 4.7f), 1.5f, 3.6f, new(.28f, .33f, .46f), 0, .45f);
                Fall(s, "Rain", 30, 2.2f, 4.4f, .8f, light, main, .2f, 1);
                for (int i = 0; i < 8; i++)
                    Brief(s.Floor($"Splash {i}", Polar(i * 2.4f, .4f + 1.6f * Sqrt(i / 8f), .1f), 1.1f, light, Wave, .7f), .5f + .1f * i, .34f, .15f);
                // The cloud thins, the sun comes through and the bow stands across the rain.
                Brief(s.Light("Sun", new(1.2f, 1.2f, 4.9f), 3.4f, new(1, .9f, .5f), Starburst, .9f), 1.15f, 1.5f, .3f).Motion.FadeIn = .3f;
                for (int i = 0; i < 5; i++)
                    Brief(s.Streak($"Sunbeam {i}", new(1.2f, 1.2f, 4.8f), Polar(i * 1.26f, .9f, .2f), .7f, new(1, .92f, .6f), .45f), 1.2f + .05f * i, 1.3f, .6f);
                Vector3[] bow = [new(1, .15f, .1f), new(1, .6f, .1f), new(1, .95f, .2f), new(.2f, .9f, .3f), new(.2f, .5f, 1), new(.55f, .25f, 1)];
                for (int i = 0; i < bow.Length; i++)
                {
                    // Solid bands keep their colours. Lit ones wash out to white where they overlap.
                    float d = 6 - .34f * i;
                    var band = s.Add($"Bow {i}", Torus, default, d, d, bow[i], Plasma, Aim(new(.35f, -.94f, 0)));
                    band.Shape.Thickness = .03f;
                    band.Shape.Segments = 40;
                    Brief(band, 1.2f + .03f * i, 1.5f).Motion.FadeIn = .4f;
                }
                Puffs(s, "Mist", 5, default, 1.6f, 1.6f, light, .9f, 1.2f, .4f, .2f);
                for (int i = 0; i < 6; i++)
                {
                    var mote = s.Light($"Mote {i}", Polar(Tau * i / 6, .7f, .3f), .5f, light, Spark, .9f);
                    Brief(mote, 1.3f + .06f * i, .9f).Motion.Direction = SketchDirection.Up;
                    mote.Motion.Distance = 2;
                }
                hold = 2.8f;
                break;
            }
            case 76: // Sirocco
            {
                var sand = new Vector3(.86f, .7f, .44f);
                Late(s.Floor("Swirl", new(0, 0, .09f), 6.4f, sand, Accretion, .6f), 0).Motion.SwingDegrees = 420;
                s.Doc.Pieces[^1].Motion.Duration = 2.2f;
                var wall = s.Hub("Wall", default);
                wall.Motion.SpinDegreesPerSecond = 130;
                for (int i = 0; i < 9; i++)
                {
                    var puff = On(s.Light($"Dust {i}", Polar(Tau * i / 9, 2 + .3f * (i % 2), .5f + .7f * (i % 3)), 3.4f, sand * .8f, Smoke, .7f), wall);
                    puff.Look.Blend = SketchBlend.Alpha;
                    Sprout(puff, .04f * i, .4f, .3f).Motion.FadeIn = .2f;
                }
                // A dust devil: rings that widen with height and sway together.
                for (int i = 0; i < 8; i++)
                {
                    float d = .7f + .34f * i;
                    var ring = s.Add($"Devil {i}", Torus, new(.3f, -.2f, .2f + .5f * i), d, d, i % 2 == 0 ? sand : light, Slipstream, default, .9f);
                    ring.Shape.Thickness = .34f;
                    ring.Shape.Segments = 20;
                    Sprout(ring, .1f + .05f * i, .25f, .2f);
                    ring.Motion.SpinDegreesPerSecond = 500;
                    ring.Motion.OrbitRadius = .08f + .05f * i;
                    ring.Motion.OrbitTurnsPerSecond = 1.1f;
                }
                for (int i = 0; i < 14; i++)
                {
                    float y = 2.2f * Sin(i * 1.9f), z = .3f + .2f * (i % 9);
                    var lash = s.Streak($"Sand {i}", new(-3.8f, y, z), new(-2.2f, y + .1f, z + .08f), .28f, i % 2 == 0 ? sand : light, .6f, Slipstream);
                    Brief(lash, .15f * i, .34f).Motion.Distance = 6.5f;
                    lash.Motion.Ease = SketchEase.Linear;
                }
                Scatter(s, "Pebble", 8, Cone, new(0, 0, .15f), 2, .7f, .12f, .16f, sand * .6f, Masonry, .3f, .6f);
                Flash(s, "Scour", chest, 2.4f, light, .2f);
                hold = 2.6f;
                break;
            }
            case 77: // Starfall
            {
                var night = s.Add("Night", Disc, new(0, 0, 7), 7.5f, 7.5f, new(.03f, .03f, .1f), Veil);
                night.Place.Facing = SketchFacing.Flat;
                night.Look.Blend = SketchBlend.Alpha;
                night.Motion.FadeIn = .3f;
                for (int i = 0; i < 11; i++)
                {
                    var star = s.Light($"Star {i}", Polar(i * 2.4f, 3 * Sqrt((i + .5f) / 11), 6.9f), .5f + .2f * (i % 3), i % 3 == 0 ? light : Vector3.One, Starburst, 1);
                    star.Motion.FadeIn = .3f;
                    star.Motion.FlashEvery = .5f + .07f * i;
                    star.Motion.FlashOn = .4f;
                }
                for (int i = 0; i < 7; i++)
                {
                    float a = i * 2.4f, r = i == 0 ? 0 : .7f + 1.5f * Sqrt(i / 7f), start = .35f + .24f * i;
                    var land = Polar(a, r, .3f);
                    var from = new Vector3(-2.6f, 1.4f, 6.6f);
                    var fall = Arrive(s.Hub($"Fall {i}", land), from, start, .22f);
                    fall.Motion.Ease = SketchEase.Linear;
                    Brief(On(s.Ovoid($"Meteor {i}", land, -from, .7f, 1.2f, light, Plasma), fall), start, .23f).Motion.FadeOut = .02f;
                    Brief(On(s.Streak($"Tail {i}", land + Vector3.Normalize(from) * 4.2f, land, 1.1f, i % 2 == 0 ? main : light, .9f), fall), start, .25f)
                        .Motion.FadeOut = .05f;
                    Flash(s, $"Strike {i}", land, 2.4f, light, start + .21f, .25f);
                    Ripple(s, $"Ring {i}", 2.6f, main, start + .21f, .4f).Place.Origin = new(land.X, land.Y, .12f);
                    for (int k = 0; k < 3; k++)
                    {
                        var cinder = s.Light($"Cinder {i}/{k}", land, .4f, light, Spark, .9f);
                        Arc(cinder, land, land + Polar(a + 2.1f * k, .9f, -.2f), .8f, 6);
                        Brief(cinder, start + .21f, .45f);
                    }
                }
                hold = 2.7f;
                break;
            }
            case 78: // Twister
            {
                var air = new Vector3(.75f, .8f, .86f);
                Late(s.Floor("Scour", new(0, 0, .09f), 6, main, Accretion, .6f), 0).Motion.SwingDegrees = -500;
                s.Doc.Pieces[^1].Motion.Duration = 2.3f;
                for (int i = 0; i < 11; i++)
                {
                    float d = .7f + .36f * i + .04f * i * i * .3f;
                    var ring = s.Add($"Funnel {i}", Torus, new(0, 0, .15f + .52f * i), d, d, i % 3 == 0 ? light : air, Slipstream, default, .5f);
                    ring.Shape.Thickness = .26f;
                    ring.Shape.Segments = 22;
                    Sprout(ring, .04f * i, .22f, .2f);
                    ring.Motion.SpinDegreesPerSecond = -620;
                    ring.Motion.OrbitRadius = .05f + .06f * i;
                    ring.Motion.OrbitTurnsPerSecond = .9f;
                }
                var carry = s.Hub("Carry", default);
                carry.Motion.SpinDegreesPerSecond = -300;
                for (int i = 0; i < 9; i++)
                {
                    float z = .5f + .55f * i, r = .6f + .22f * i;
                    var at = Polar(Tau * i / 9 * 2.3f, r, z);
                    var bit = i % 3 == 0
                        ? Board(s, $"Plank {i}", at, .7f, .16f, Wood, new(Cos(i), Sin(i), .3f), Up)
                        : s.Add($"Clod {i}", Cone, at, .22f, .3f, Dust * .7f, Masonry, new(i * 40, 30, 0));
                    Late(On(bit, carry), .15f + .05f * i).Motion.FadeIn = .1f;
                }
                CloudBank(s, "Cap", 5, new(0, 0, 6.2f), 1.7f, 4, new(.3f, .34f, .44f), .2f);
                for (int i = 0; i < 3; i++)
                    Brief(s.Light($"Flicker {i}", Polar(2.1f * i, 1.2f, 6), 2.6f, light, Spark, .8f), .7f + .4f * i, .12f);
                Puffs(s, "Skirt", 7, default, 1.3f, 1.9f, Dust, .05f, 1.5f, .5f, .45f, true);
                Flash(s, "Seize", chest, 2.6f, light, .1f);
                hold = 2.7f;
                break;
            }
            case 79: // Eruption
            {
                var rock = new Vector3(.34f, .27f, .24f);
                Stain(s, "Scorch", 6.4f, Soot * .5f);
                var cone = s.Add("Cone", Cone, new(0, 0, .7f), 3.4f, 1.9f, rock, Masonry);
                cone.Shape.Segments = 9;
                Arrive(cone, new(0, 0, -2), 0, .3f);
                Late(s.Light("Crater", new(0, 0, 1.6f), 2.2f, light, Spark, .9f), .25f).Motion.FadeIn = .1f;
                for (int i = 0; i < 6; i++)
                {
                    float a = Tau * i / 6 + .3f;
                    var flow = s.Streak($"Flow {i}", Polar(a, 1.5f, .25f), Polar(a, .25f, 1.6f), .34f, i % 2 == 0 ? main : light, .9f, Plasma);
                    Late(flow, .5f + .1f * i).Motion.FadeIn = .3f;
                }
                for (int i = 0; i < 7; i++)
                {
                    float h = 2 + .5f * (i % 3), r = i == 0 ? 0 : .25f;
                    var jet = s.Add($"Fountain {i}", Rect, Polar(i * 1.05f, r, 1.5f), h * .5f, h, i % 2 == 0 ? light : main, Flame, new(0, 0, i * 51), .9f);
                    jet.Place.Offset = new(0, 0, h * .75f);
                    Sprout(jet, .28f + .03f * i, .16f, .1f);
                    jet.Motion.JitterDegrees = 6;
                    jet.Motion.JitterSmooth = true;
                    jet.Motion.JitterSeed = i;
                }
                for (int i = 0; i < 10; i++)
                {
                    float a = i * 2.4f, r = 1.7f + .5f * (i % 3), start = .32f + .13f * i;
                    var bomb = s.Ovoid($"Bomb {i}", default, Up, .32f, .32f, light, Plasma);
                    Arc(bomb, new(0, 0, 1.7f), Polar(a, r, .1f), 2.6f + .5f * (i % 3), 10);
                    Brief(bomb, start, .7f).Motion.FadeOut = .03f;
                    bomb.Extras.Trail.Preset = SketchTrailPreset.Glow;
                    bomb.Extras.Trail.Colour = main;
                    bomb.Extras.Trail.Length = .2f;
                    Flash(s, $"Splat {i}", Polar(a, r, .15f), 1.6f, main, start + .68f, .22f);
                }
                CloudBank(s, "Ash", 7, new(0, 0, 5), 1.6f, 3.6f, Soot * 1.5f, .4f, .7f, true);
                Late(s.Light("Ash glow", new(0, 0, 4.3f), 3.4f, main, Spark, .5f), .5f).Motion.FadeIn = .3f;
                Flash(s, "Burst", new(0, 0, 1.7f), 5, light, .28f);
                Ripple(s, "Quake", 8, main, .05f);
                Ripple(s, "Blast", 7, light, .3f);
                hold = 2.8f;
                break;
            }
            case 80: // Borealis
            {
                var violet = new Vector3(.6f, .3f, 1);
                var teal = new Vector3(.2f, 1, .8f);
                for (int i = 0; i < 9; i++)
                {
                    float u = (i - 4) * .62f, bend = .7f * Sin(i * .9f);
                    var at = diag * u + new Vector3(-diag.Y, diag.X, 0) * bend + Up * (3.6f + .25f * Sin(i * 1.7f));
                    var tangent = diag + new Vector3(-diag.Y, diag.X, 0) * .6f * Cos(i * .9f);
                    var curtain = s.Add($"Curtain {i}", Rect, at, 1.15f, 3.1f, i % 3 == 0 ? violet : i % 3 == 1 ? main : teal, Veil, Pose(tangent, Up), .5f);
                    Sprout(curtain, .08f * i, .5f, .4f).Motion.FadeIn = .4f;
                    curtain.Motion.JitterYards = .22f;
                    curtain.Motion.JitterRate = 1.4f;
                    curtain.Motion.JitterSmooth = true;
                    curtain.Motion.JitterSeed = i;
                    var ray = s.Streak($"Ray {i}", at - Up * 1.5f, at + Up * 1.7f, .5f, i % 2 == 0 ? light : teal, .5f);
                    Late(ray, .2f + .08f * i).Motion.FadeIn = .3f;
                    ray.Motion.FlashEvery = .9f + .1f * i;
                    ray.Motion.FlashOn = .6f;
                }
                for (int i = 0; i < 10; i++)
                {
                    var star = s.Light($"Star {i}", Polar(i * 2.4f, 3 * Sqrt((i + .5f) / 10), 5.4f + .2f * (i % 3)), .4f, Vector3.One, Starburst, 1);
                    star.Motion.FlashEvery = .4f + .06f * i;
                    star.Motion.FlashOn = .3f;
                }
                Late(s.Floor("Glow", new(0, 0, .09f), 5.4f, main, Sundial, .5f), 0).Motion.SwingDegrees = 40;
                for (int i = 0; i < 12; i++)
                {
                    var mote = s.Light($"Mote {i}", Polar(i * 2.4f, .4f + 1.3f * Sqrt(i / 12f), .2f), .4f, i % 2 == 0 ? light : teal, Spark, .9f);
                    Brief(mote, .3f + .15f * i, 1).Motion.Direction = SketchDirection.Up;
                    mote.Motion.Distance = 2.8f;
                }
                hold = 2.9f;
                break;
            }
            case 81: // Breaker
            {
                var sea = Vector3.Lerp(main, new(.05f, .3f, .5f), .4f);
                var foam = new Vector3(.92f, .97f, 1);
                var across = new Vector3(-diag.Y, diag.X, 0);
                // The wave's section from foot to curling lip. It rears, rolls forward and falls.
                (float X, float Z)[] section = [(-1.5f, .1f), (-1.7f, .8f), (-1.6f, 1.5f), (-1.2f, 2.2f), (-.6f, 2.7f), (.1f, 2.8f), (.7f, 2.5f)];
                var roll = s.Hub("Roll", default);
                roll.Motion.Path.AddRange([-diag * 1.4f, -diag * 1.3f, diag * .5f]);
                Brief(roll, 0, 1.1f);
                for (int i = 0; i < section.Length; i++)
                {
                    var centre = diag * section[i].X + Up * section[i].Z;
                    float thick = 1 - .09f * i;
                    var water = On(s.Limb($"Water {i}", centre - across * 2.4f, centre + across * 2.4f, thick, sea, Plasma), roll);
                    water.Look.UvScroll = new(.2f, .4f);
                    Brief(Sprout(water, .06f * i, .35f, .1f), .05f * i, 1.05f - .05f * i).Motion.GrowFrom = .1f;
                    var sheen = On(s.Limb($"Sheen {i}", centre - across * 2.4f, centre + across * 2.4f, thick + .08f, light, Plasma, .4f), roll);
                    Brief(sheen, .05f * i, 1.05f - .05f * i).Motion.GrowFrom = .1f;
                }
                for (int i = 0; i < 7; i++)
                {
                    var crest = On(s.Light($"Crest {i}", diag * .8f + across * (.75f * (i - 3)) + Up * 2.6f, 1.3f, foam, Smoke, .7f), roll);
                    Brief(crest, .45f, .65f, .4f);
                }
                Flash(s, "Crash", new(0, 0, .6f), 5, foam, 1.05f, .3f);
                Scatter(s, "Droplet", 12, Sphere, new(0, 0, .5f), 3, 1.8f, .16f, .2f, light, Plasma, 1.05f, .7f, .9f);
                for (int i = 0; i < 9; i++)
                {
                    float a = Tau * i / 9;
                    Brief(s.Streak($"Spray {i}", Polar(a, .5f, .2f), Polar(a, 1.5f, 2.6f + .5f * (i % 3)), .6f, i % 2 == 0 ? foam : light, .75f), 1.05f + .02f * i, .45f, .3f);
                }
                Puffs(s, "Spume", 7, new(0, 0, .5f), 1.6f, 2.2f, foam, 1.05f, 1, .8f, .4f);
                Brief(s.Floor("Wash", new(0, 0, .1f), 9, main, Accretion, .7f), 1.05f, 1.3f, .2f).Motion.SwingDegrees = 60;
                Ripple(s, "Foam line", 8, foam, 1.13f, .9f);
                Ripple(s, "Backwash", 6, light, 1.5f, .8f);
                hold = 2.7f;
                break;
            }
            case 82: // Locusts
            {
                var shell = new Vector3(.34f, .28f, .1f);
                Puffs(s, "Haze", 5, chest, .9f, 2.8f, new(.12f, .13f, .04f), 0, 2.2f, .2f, .5f, true);
                for (int i = 0; i < 40; i++)
                {
                    float a = i * 2.4f, r = .3f + 1.3f * Sqrt((i + .5f) / 40), z = .3f + 1.9f * ((i * 11) % 40) / 40f;
                    var bug = s.Ovoid($"Locust {i}", Polar(a, r, z), new(Cos(a * 3), Sin(a * 3), .2f), .28f, .62f, i % 5 == 0 ? main : shell, Plain);
                    bug.Shape.Segments = 8;
                    Late(bug, .02f * i).Motion.FadeIn = .1f;
                    bug.Motion.OrbitRadius = .28f + .12f * (i % 4);
                    bug.Motion.OrbitTurnsPerSecond = (1.6f + .35f * (i % 5)) * (i % 2 * 2 - 1);
                    bug.Motion.OrbitAxis = (SketchDirection)(i % 3);
                    bug.Motion.JitterYards = .22f;
                    bug.Motion.JitterRate = 9;
                    bug.Motion.JitterSeed = i;
                    if (i % 2 == 0)
                    {
                        var wing = s.Light($"Wing {i}", Polar(a, r, z), 1, light, Spark, .7f);
                        wing.Motion = bug.Motion.Clone();
                        wing.Motion.FlashEvery = .08f;
                        wing.Motion.FlashOn = .04f;
                    }
                }
                for (int i = 0; i < 9; i++)
                    Flash(s, $"Bite {i}", chest + new Vector3(.3f * Cos(i * 2.4f), .3f * Sin(i * 2.4f), .4f * Sin(i * 1.7f)), 1, light, .3f + .2f * i, .14f);
                Ripple(s, "Descend", 4.4f, main, 0);
                hold = 2.4f;
                break;
            }
            case 83: // Hourglass
            {
                var brass = new Vector3(1, .74f, .27f);
                var grain = new Vector3(1, .7f, .24f);
                const float waist = 1.75f, top = 3.3f, stop = 1.75f;
                Late(s.Floor("Dial", new(0, 0, .08f), 5.4f, main, Sundial, .7f), 0).Motion.SwingDegrees = 200;
                s.Doc.Pieces[^1].Motion.Duration = stop;
                foreach (float z in (float[])[.12f, top])
                {
                    var plate = s.Add($"Plate {z}", Cylinder, new(0, 0, z), 2.3f, .2f, brass, Machined);
                    plate.Shape.Segments = 20;
                    Sprout(plate, 0, .2f, .2f);
                }
                // Twelve hours stand around the dial and light in turn until the sand runs out.
                for (int i = 0; i < 12; i++)
                {
                    float a = Tau * i / 12, tall = i % 3 == 0 ? .62f : .36f, tick = .3f + (stop - .3f) * i / 12;
                    var hour = s.Limb($"Hour {i}", Polar(a, 2.25f, .04f), Polar(a, 2.25f, .04f + tall), i % 3 == 0 ? .26f : .18f, brass, Machined);
                    hour.Shape.Segments = 6;
                    Sprout(hour, .02f * i, .16f, .1f);
                    Brief(s.Light($"Hour light {i}", Polar(a, 2.25f, .12f + tall), .7f, light, Spark, .9f), tick, stop + .5f - tick, .3f);
                }
                for (int i = 0; i < 3; i++)
                    Sprout(s.Limb($"Post {i}", Polar(Tau * i / 3 + .5f, 1.02f, .15f), Polar(Tau * i / 3 + .5f, 1.02f, top), .17f, brass * .86f, Machined), .05f * i, .22f, .1f);
                // Two glass bulbs meet at the waist. The sand above shrinks as the heap below grows.
                Sprout(s.Limb("Upper glass", new(0, 0, top - .08f), new(0, 0, waist), 1.9f, light, Plasma, .4f, Cone), .1f, .25f, .2f).Shape.Segments = 20;
                Sprout(s.Limb("Lower glass", new(0, 0, .2f), new(0, 0, waist), 1.9f, light, Plasma, .4f, Cone), .1f, .25f, .2f).Shape.Segments = 20;
                var upper = s.Limb("Upper sand", new(0, 0, top - .5f), new(0, 0, waist + .05f), 1.3f, grain, Mint, kind: Cone);
                // Pivot at the waist so the sand sinks toward it.
                upper.Place.Origin = new(0, 0, waist + .05f);
                upper.Place.Offset = new(0, 0, -upper.Shape.Height * .5f);
                upper.Shape.Segments = 16;
                Late(upper, .3f).Motion.GrowTo = .25f;
                upper.Motion.Duration = stop - .3f;
                var heap = s.Limb("Heap", new(0, 0, .22f), new(0, 0, 1), 1.5f, grain, Mint, kind: Cone);
                heap.Shape.Segments = 16;
                Sprout(heap, .3f, stop - .3f, .12f);
                var stream = s.Streak("Sand stream", new(0, 0, waist), new(0, 0, .4f), .32f, grain, .95f);
                Brief(stream, .3f, stop - .3f).Motion.FlashEvery = .06f;
                stream.Motion.FlashOn = .05f;
                for (int i = 0; i < 4; i++) Flash(s, $"Tick {i}", new(0, 0, waist), 1.1f, light, .45f + .32f * i, .12f);
                // The last grain falls and the moment holds.
                Flash(s, "Stop", new(0, 0, waist), 5, Vector3.One, stop);
                for (int i = 0; i < 2; i++)
                {
                    var still = s.Add($"Stillness {i}", Torus, new(0, 0, .9f + .9f * i), 3.4f, 3.4f, i == 0 ? light : main, Runestone, default, .85f);
                    still.Shape.Thickness = .02f;
                    still.Shape.Segments = 40;
                    Brief(still, stop + .05f * i, .7f, .2f);
                }
                Ripple(s, "Hush", 7, light, stop, .7f);
                hold = 2.7f;
                break;
            }
            case 84: // Constellation
            {
                var side = new Vector3(-diag.Y, diag.X, 0);
                (float U, float Z)[] figure = [(-2, 3.2f), (-1.2f, 4.3f), (-.3f, 3.6f), (.5f, 4.7f), (1.3f, 3.9f), (2, 4.9f), (1.1f, 2.9f)];
                Vector3 At(int i) => side * figure[i].U + Up * figure[i].Z;
                var veil = s.Light("Night", side * 0 + Up * 4, 7, new(.04f, .05f, .16f), Smoke, .6f);
                veil.Look.Blend = SketchBlend.Alpha;
                veil.Motion.FadeIn = .2f;
                for (int i = 0; i < figure.Length; i++)
                {
                    float start = .13f * i;
                    Flash(s, $"Kindle {i}", At(i), 1.6f, light, start, .2f);
                    var star = Late(s.Light($"Star {i}", At(i), .9f, i % 2 == 0 ? Vector3.One : light, Starburst, 1), start);
                    star.Motion.FlashEvery = .45f + .05f * i;
                    star.Motion.FlashOn = .38f;
                    if (i == 0) continue;
                    var line = s.Streak($"Line {i}", At(i - 1), At(i), .16f, main, .9f, Plain);
                    Late(line, start).Motion.FadeIn = .1f;
                }
                const float strike = 1.15f;
                for (int i = 0; i < figure.Length; i++)
                {
                    Flash(s, $"Answer {i}", At(i), 2, Vector3.One, strike, .25f);
                    Brief(s.Streak($"Fall {i}", At(i), new(0, 0, .5f), .5f, i % 2 == 0 ? light : main, .85f), strike + .02f * i, .3f, .3f);
                }
                Flash(s, "Strike", new(0, 0, .6f), 5, light, strike + .1f);
                Rays(s, "Scatter", 9, new(0, 0, .5f), 2.4f, .6f, light, main, strike + .1f);
                Ripple(s, "Starlight", 6.4f, light, strike + .1f);
                Ripple(s, "Echo", 5, main, strike + .25f);
                hold = 2.3f;
                break;
            }
            case 85: // Ossuary
            {
                var bone = new Vector3(1, .97f, .86f);
                Stain(s, "Grave", 5.6f, new(.03f, .04f, .03f), 0, Fracture);
                Late(s.Light("Grave light", new(0, 0, 1), 3.4f, main, Corona, .5f), .5f).Motion.FadeIn = .4f;
                for (int i = 0; i < 6; i++)
                {
                    float x = -1.5f + .6f * i, start = .08f * i;
                    Sprout(s.Ovoid($"Vertebra {i}", new(x, 0, 2.5f), Vector3.UnitX, .42f, .56f, bone, SketchSurface.Bone), .5f + start, .12f, .1f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        // A rib is drawn closed, laid open about its foot, and swung shut by its hinge.
                        var foot = new Vector3(x, 1.5f * side, 0);
                        var (_, turn, arm) = s.Hinge($"Rib {i}/{side}", foot, Vector3.UnitX);
                        turn.Motion.StartAt = .2f + start;
                        turn.Motion.Duration = .32f;
                        turn.Motion.SwingDegrees = 72 * side;
                        Vector3 prev = foot;
                        for (int k = 1; k <= 4; k++)
                        {
                            float t = k / 4f, lean = PI / 2 * t;
                            var next = new Vector3(x, side * (1.5f - 1.45f * Sin(lean) * (.4f + .6f * t)), 2.5f * Sin(lean * .5f + PI / 4 * t));
                            if (k == 4) next = new(x, .12f * side, 2.5f);
                            // Earth-stained at the foot, bleached toward the spine.
                            var seg = s.Limb($"Rib {i}/{side}/{k}", TurnX(prev, foot, -72 * side), TurnX(next, foot, -72 * side),
                                .27f - .04f * k, bone * new Vector3(.88f + .03f * k, .86f + .035f * k, .8f + .05f * k), SketchSurface.Bone,
                                kind: k == 4 ? Cone : Cylinder);
                            seg.Shape.Segments = 8;
                            Sprout(On(seg, arm), start, .2f, .1f);
                            prev = next;
                        }
                    }
                    Flash(s, $"Snap {i}", new(x, 0, 2.5f), 1.2f, light, .52f + start, .14f);
                }
                Puffs(s, "Bone dust", 6, default, 1.7f, 1.6f, bone * .8f, .1f, 1, .5f, .35f, true);
                Flash(s, "Close", new(0, 0, 1.3f), 4.4f, light, 1.05f);
                Ripple(s, "Rise", 6, main, 0);
                Ripple(s, "Shut", 5, light, 1.05f);
                hold = 2.6f;
                break;
            }
            case 86: // Fates
            {
                Vector3[] inks = [new(1, .78f, .25f), new(.45f, .7f, 1), new(1, .25f, .2f)];
                SketchSurface[] signs = [Sundial, Iris, Fracture];
                // A standing card is a line from the side. All three ride one slow wheel,
                // so each turns its face to every camera before it burns.
                var wheel = Upright(s, "Wheel of fates", default);
                wheel.Turn.Motion.SpinDegreesPerSecond = 104;
                for (int i = 0; i < 3; i++)
                {
                    int first = s.Doc.Pieces.Count;
                    float a = Tau * i / 3 + .5f, fall = .18f * i, turn = .75f + .22f * i, burn = 1.75f;
                    var at = Polar(a, 1.8f, 1.5f);
                    var across = new Vector3(-Sin(a), Cos(a), 0);
                    var drop = Arrive(s.Hub($"Card {i}", at), new(0, 0, 6), fall, .16f);
                    var back = On(Board(s, $"Back {i}", at, 1.5f, 2.3f, new(.42f, .17f, .6f), across, Up), drop);
                    Brief(back, fall, turn - fall).Motion.FadeOut = .02f;
                    back.Look.Surface = Folio;
                    Brief(On(s.Add($"Back sign {i}", Disc, at + Polar(a, .03f), 1.2f, 1.2f, light, Runestone, Pose(across, Up), .7f), drop), fall, turn - fall);
                    Flash(s, $"Land {i}", at - Up * 1.1f, 1.4f, light, fall + .15f, .16f);
                    // It turns: the face shows its sign in its own colour.
                    Flash(s, $"Turn {i}", at, 2.6f, inks[i], turn, .22f);
                    var face = Board(s, $"Face {i}", at, 1.5f, 2.3f, new(1, .95f, .8f), across, Up);
                    face.Look.Surface = Folio;
                    Brief(face, turn, burn - turn + .3f).Motion.FadeOut = .25f;
                    foreach (float off in (float[])[.03f, -.03f])
                        Brief(s.Add($"Sign {i}/{off}", Disc, at + Polar(a, off), 1.5f, 1.5f, inks[i], signs[i], Pose(across, Up), .95f), turn, burn - turn + .3f);
                    Brief(s.Streak($"Thread {i}", at, chest, .4f, inks[i], .8f), turn + .1f, .5f, .3f);
                    // Then it burns from the foot.
                    for (int k = 0; k < 3; k++)
                    {
                        var flame = s.Add($"Flame {i}/{k}", Rect, at + across * (.3f * (k - 1)) - Up * .7f, .5f, 1.3f, k == 1 ? light : inks[i], Flame,
                            Pose(across, Up), .9f);
                        flame.Place.Offset = new(0, 0, .6f);
                        Brief(flame, burn + .04f * k, .5f, .15f);
                    }
                    foreach (var piece in s.Doc.Pieces.Skip(first)) piece.Place.Parent ??= wheel.Arm.Name;
                }
                Flash(s, "Reading", chest, 4.6f, light, 1.75f);
                Rays(s, "Fate", 9, chest, 2.4f, .7f, inks[0], inks[2], 1.75f);
                Ripple(s, "Dealt", 5, main, 0);
                Ripple(s, "Read", 6.4f, light, 1.75f);
                hold = 2.6f;
                break;
            }
            case 87: // Crescendo
            {
                var side = new Vector3(-diag.Y, diag.X, 0);
                for (int k = 0; k < 5; k++)
                {
                    var stave = s.Streak($"Stave {k}", side * -3.4f + Up * (.7f + .3f * k), side * 3.4f + Up * (.95f + .3f * k), .09f, k % 2 == 0 ? light : main, .6f, Plain);
                    Sprout(stave, .04f * k, .3f, .1f).Motion.JitterYards = .05f;
                    stave.Motion.JitterSmooth = true;
                    stave.Motion.JitterSeed = k;
                }
                for (int i = 0; i < 9; i++)
                {
                    float u = -2.8f + .7f * i, start = .15f + .16f * i, lift = 1.2f + .16f * i;
                    var at = side * u + Up * (.8f + .3f * (i * 2 % 5));
                    // A lit head on a white stem. A dark head vanished against the grass.
                    var head = s.Ovoid($"Note {i}", at, side + Up * .5f, .66f, .9f, i % 2 == 0 ? light : main, Plasma, .95f);
                    Brief(head, start, .5f).Motion.Direction = SketchDirection.Up;
                    head.Motion.Distance = lift;
                    head.Motion.FadeOut = .04f;
                    var stem = s.Limb($"Stem {i}", at + side * .3f, at + side * .3f + Up * 1.5f, .13f, Vector3.One, Plain, .95f);
                    stem.Motion = head.Motion.Clone();
                    var flag = s.Streak($"Flag {i}", at + side * .3f + Up * 1.5f, at + side * .95f + Up * .95f, .46f, light, .9f);
                    flag.Motion = head.Motion.Clone();
                    // Each note bursts where it stops, a little higher and wider than the last.
                    var burst = at + Up * lift;
                    Flash(s, $"Sound {i}", burst, 1.3f + .16f * i, light, start + .48f, .2f);
                    var ring = s.Light($"Ring {i}", burst, 1.2f + .2f * i, i % 2 == 0 ? main : light, Wave, .8f);
                    Brief(ring, start + .48f, .34f, .2f);
                }
                for (int i = 0; i < 4; i++)
                {
                    var wave = s.Add($"Swell {i}", Torus, chest, 1.2f + i, 1.2f + i, i % 2 == 0 ? light : main, Runestone, default, .8f);
                    wave.Shape.Thickness = .025f;
                    wave.Shape.Segments = 36;
                    Brief(wave, 1.65f + .06f * i, .45f, .3f);
                }
                Flash(s, "Finale", chest, 5, light, 1.65f);
                Rays(s, "Fanfare", 10, chest, 2.6f, .8f, light, main, 1.65f);
                Ripple(s, "Downbeat", 6.4f, main, 1.65f);
                hold = 2.5f;
                break;
            }
            case 88: // Grindworks
            {
                (Vector3 At, float D, float Spin, Vector3 Axis)[] gears =
                [
                    (new(.95f, .2f, 1.05f), 2.3f, 150, new(.55f, -.62f, .56f)),
                    (new(-.8f, .85f, 1.35f), 1.75f, -197, new(-.66f, .5f, .56f)),
                    (new(-.5f, -1, 1.95f), 1.45f, 233, new(.42f, .7f, .58f))
                ];
                // Polished brass drives blued steel and a copper idler. Each keeps its own colour.
                Vector3[] metals = [new(1, .79f, .36f), new(.63f, .71f, .84f), new(.97f, .52f, .31f)];
                var spark = new Vector3(1, .66f, .24f);
                Stain(s, "Oil", 4.4f, Soot * .5f);
                for (int g = 0; g < gears.Length; g++)
                {
                    var (at, d, spin, axis) = gears[g];
                    axis = Vector3.Normalize(axis);
                    var u = Vector3.Normalize(Vector3.Cross(axis, Up));
                    var v = Vector3.Cross(axis, u);
                    var (mount, turn, arm) = s.Hinge($"Gear {g}", at, axis);
                    turn.Motion.SpinDegreesPerSecond = spin;
                    float start = .12f * g;
                    var metal = metals[g];
                    var rim = On(s.Add($"Rim {g}", Torus, at, d, d, metal, Machined, Aim(axis)), arm);
                    rim.Shape.Thickness = .22f;
                    rim.Shape.Segments = 24;
                    Sprout(rim, start, .2f, .1f);
                    int teeth = (int)(d * 5);
                    for (int i = 0; i < teeth; i++)
                    {
                        var dir = Cos(Tau * i / teeth) * u + Sin(Tau * i / teeth) * v;
                        var tooth = On(s.Limb($"Tooth {g}/{i}", at + dir * (d * .5f), at + dir * (d * .5f + .3f), .27f,
                            Vector3.Lerp(metal, Vector3.One, .22f), Machined), arm);
                        tooth.Shape.Segments = 4;
                        Sprout(tooth, start, .2f, .1f);
                    }
                    for (int i = 0; i < 2; i++)
                    {
                        var dir = Cos(PI * i / 2) * u + Sin(PI * i / 2) * v;
                        Sprout(On(s.Limb($"Spoke {g}/{i}", at - dir * (d * .46f), at + dir * (d * .46f), .15f, metal * .6f, Machined), arm), start, .2f, .1f)
                            .Shape.Segments = 6;
                    }
                    Sprout(On(s.Ovoid($"Boss {g}", at, axis, .46f, .36f, new(.24f, .24f, .27f), Machined), arm), start, .2f, .1f);
                    var grind = s.Light($"Grind {g}", at + u * (d * .55f), 1.2f, spark, Starburst, 1);
                    Late(grind, .4f + start).Motion.FlashEvery = .09f;
                    grind.Motion.FlashOn = .05f;
                    grind.Extras.Sparks.Preset = SketchSparkPreset.Sparkle;
                    grind.Extras.Sparks.Colour = spark;
                    grind.Extras.Sparks.Rate = 46;
                }
                Scatter(s, "Filing", 9, Cone, chest, 2, .8f, .09f, .32f, spark, Plain, .6f, .45f, .95f);
                Scatter(s, "Second filing", 9, Cone, chest, 2.2f, .9f, .09f, .32f, spark, Plain, 1.3f, .45f, .95f);
                Flash(s, "Mesh", chest, 3, light, .4f);
                Flash(s, "Bind", chest, 4.4f, light, 1.9f);
                Ripple(s, "Wind up", 5, main, 0);
                Ripple(s, "Seize", 6, light, 1.9f);
                hold = 2.6f;
                break;
            }
            case 89: // Fairyring
            {
                var cream = new Vector3(.95f, .92f, .82f);
                Late(s.Floor("Ring glow", new(0, 0, .08f), 5, main, Sundial, .5f), 0).Motion.SwingDegrees = -40;
                for (int i = 0; i < 9; i++)
                {
                    float a = Tau * i / 9 + .2f, h = .5f + .22f * (i % 3), start = .08f * i;
                    var foot = Polar(a, 1.7f);
                    var stem = s.Limb($"Stem {i}", foot, foot + Up * h, .24f + .05f * (i % 2), cream, SketchSurface.Bone);
                    stem.Shape.Segments = 8;
                    Sprout(stem, start, .18f, .05f);
                    float broad = .78f + .16f * (i % 3);
                    var cap = s.Ovoid($"Cap {i}", foot + Up * (h + .06f), Up, broad, .46f, Vector3.Lerp(i % 3 == 0 ? light : main, Vector3.One, .12f),
                        SketchSurface.Bone);
                    cap.Place.Offset = new(0, 0, 0);
                    Sprout(cap, start + .08f, .16f, .05f);
                    for (int k = 0; k < 2; k++)
                    {
                        var wart = s.Light($"Wart {i}/{k}", foot + Up * (h + .24f) + Polar(a + 2.1f * k + i, .19f * broad), .2f, cream, Spark, .9f);
                        Late(wart, start + .2f).Motion.FadeIn = .1f;
                    }
                    Flash(s, $"Pop {i}", foot + Up * h, 1.2f, light, start + .2f, .14f);
                    var gill = s.Light($"Gill light {i}", foot + Up * (h - .05f), .9f, light, Spark, .6f);
                    Late(gill, start + .3f).Motion.FadeIn = .2f;
                }
                for (int i = 0; i < 16; i++)
                {
                    float a = i * 2.4f, r = .3f + 1.5f * Sqrt(i / 16f);
                    var spore = s.Light($"Spore {i}", Polar(a, r, .5f), .3f + .08f * (i % 3), i % 2 == 0 ? light : main, Spark, .9f);
                    Brief(spore, .7f + .09f * i, 1.1f).Motion.Direction = SketchDirection.Up;
                    spore.Motion.Distance = 2.2f + .3f * (i % 3);
                    spore.Motion.JitterYards = .2f;
                    spore.Motion.JitterSmooth = true;
                    spore.Motion.JitterSeed = i;
                }
                for (int i = 0; i < 5; i++)
                {
                    var fly = s.Light($"Firefly {i}", Polar(Tau * i / 5, 1.2f, .9f + .3f * i), .5f, new(.9f, 1, .4f), Starburst, 1);
                    Late(fly, .5f + .1f * i).Motion.OrbitRadius = .5f;
                    fly.Motion.OrbitTurnsPerSecond = .7f * (i % 2 * 2 - 1);
                    fly.Motion.FlashEvery = .5f + .1f * i;
                    fly.Motion.FlashOn = .35f;
                }
                Ripple(s, "Dew", 5.4f, light, .8f);
                hold = 2.8f;
                break;
            }
            case 90: // Anchor
            {
                var across = new Vector3(-diag.Y, diag.X, 0);
                var iron = new Vector3(.66f, .7f, .8f);
                var rope = new Vector3(.84f, .7f, .46f);
                var drop = Arrive(s.Hub("Drop", default), new(0, 0, 10), .15f, .24f);
                drop.Motion.Ease = SketchEase.Linear;
                SketchPiece Part(SketchPiece p) => Late(On(p, drop), .15f);
                Part(s.Limb("Shank", new(0, 0, .15f), new(0, 0, 4), .46f, iron, Forged)).Shape.Segments = 10;
                Part(s.Limb("Stock", across * -1.5f + Up * 3.4f, across * 1.5f + Up * 3.4f, .42f, new(1, .86f, .6f), Bark)).Shape.Segments = 8;
                // Tarred rope seizes the stock to the shank, and both stock ends are shod.
                Part(s.Limb("Seizing", new(0, 0, 3.12f), new(0, 0, 3.68f), .56f, rope, Bark)).Shape.Segments = 10;
                foreach (int end in (int[])[-1, 1])
                    Part(s.Limb($"Shoe {end}", across * (1.36f * end) + Up * 3.4f, across * (1.58f * end) + Up * 3.4f, .42f, iron * 1.15f, Forged)).Shape.Segments = 8;
                var eye = Part(s.Add("Ring", Torus, new(0, 0, 4.35f), .9f, .9f, iron * 1.1f, Forged, Aim(across)));
                eye.Shape.Thickness = .22f;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 prev = new(0, 0, .2f);
                    for (int k = 1; k <= 3; k++)
                    {
                        var next = diag * (side * (.62f * k)) + Up * (.2f + .14f * k * k);
                        Part(s.Limb($"Arm {side}/{k}", prev, next, .46f - .04f * k, iron, Forged)).Shape.Segments = 10;
                        prev = next;
                    }
                    var tip = prev + diag * (side * .2f) + Up * 1.1f;
                    Part(s.Limb($"Fluke {side}", prev - Up * .15f, tip, .96f, iron * 1.12f, Forged, kind: Cone)).Shape.Segments = 4;
                    // Sea water runs off the palm of each fluke.
                    Part(s.Streak($"Wet edge {side}", prev - Up * .05f, tip, .12f, light, .7f));
                }
                for (int i = 0; i < 9; i++)
                {
                    var link = Part(s.Add($"Link {i}", Torus, new(0, 0, 4.95f + .56f * i), .62f, .62f, iron * (i % 2 == 0 ? 1 : .72f), Forged,
                        Aim(i % 2 == 0 ? across : diag)));
                    link.Shape.Thickness = .24f;
                    link.Shape.Segments = 12;
                    link.Motion.JitterDegrees = 6;
                    link.Motion.JitterRate = 14;
                    link.Motion.JitterSeed = i;
                }
                Brief(s.Streak("Plunge", new(0, 0, 9), new(0, 0, .3f), .9f, light, .6f), .15f, .3f, .4f);
                const float land = .39f;
                Stain(s, "Crater", 5, Soot * .5f, land, Fracture);
                Flash(s, "Impact", new(0, 0, .4f), 6, light, land);
                Scatter(s, "Droplet", 12, Sphere, new(0, 0, .3f), 3, 2, .16f, .2f, light, Plasma, land, .75f, .9f);
                Scatter(s, "Stone", 7, Cone, new(0, 0, .2f), 2.4f, 1.4f, .18f, .24f, Dust * .7f, Masonry, land, .65f);
                for (int i = 0; i < 9; i++)
                {
                    float a = Tau * i / 9;
                    Brief(s.Streak($"Spray {i}", Polar(a, .5f, .2f), Polar(a, 1.4f, 2.6f + .5f * (i % 3)), .6f, i % 2 == 0 ? Vector3.One : light, .75f), land + .02f * i, .45f, .3f);
                }
                Puffs(s, "Spume", 6, new(0, 0, .4f), 1.4f, 2, new(.9f, .96f, 1), land, 1, .7f, .35f);
                Ripple(s, "Shock", 8.4f, light, land, .5f);
                Ripple(s, "Swell", 6.4f, main, land + .15f, .8f);
                Ripple(s, "Wash", 5, light, land + .5f, .8f);
                hold = 2.5f;
                break;
            }
            default: // Crows
            {
                // Blue-black plumage. Bark's furrows read as feather tracts at this size.
                var black = new Vector3(.21f, .21f, .33f);
                var gloss = new Vector3(.29f, .31f, .48f);
                var horn = new Vector3(.56f, .53f, .48f);
                var shade = Stain(s, "Shadow", 5, new(.02f, .02f, .04f));
                shade.Look.Alpha = .5f;
                // Two rings wheel in opposite directions. Each bird's own course carries it
                // down its ring to the target and out again, so it always flies along its heading.
                var rings = new[] { Upright(s, "Sunwise", default), Upright(s, "Widdershins", default) };
                rings[0].Turn.Motion.SpinDegreesPerSecond = 205;
                rings[1].Turn.Motion.SpinDegreesPerSecond = -170;
                const float pass = 1.6f, dive = .55f;
                for (int i = 0; i < 8; i++)
                {
                    int turn = i % 2 == 0 ? 1 : -1;
                    float a0 = Tau * i / 8, start = .15f * i;
                    var radial = Polar(a0, 1);
                    var ahead = turn * new Vector3(-radial.Y, radial.X, 0);
                    var left = Vector3.Cross(Up, ahead);
                    var bird = s.Hub($"Crow {i}", default);
                    float before = 0, total = 0;
                    for (int k = 0; k <= 20; k++)
                    {
                        float t = k / 20f, r = t < dive ? 3.5f - 5.4f * t : .53f + 7 * (t - dive), z = t < dive ? 4.7f - 6.6f * t : 1.07f + 9 * (t - dive);
                        bird.Motion.Path.Add(radial * r + Up * z);
                        if (k == 0) continue;
                        total += Vector3.Distance(bird.Motion.Path[k], bird.Motion.Path[k - 1]);
                        if (k == 11) before = total;
                    }
                    var at = bird.Place.Origin = bird.Motion.Path[0];
                    Brief(On(bird, rings[i % 2].Arm), start, pass).Motion.Ease = SketchEase.Linear;
                    SketchPiece Ride(SketchPiece p)
                    {
                        Brief(On(p, bird), start, pass).Motion.FadeIn = .12f;
                        p.Motion.FadeOut = .2f;
                        return p;
                    }
                    Ride(s.Ovoid($"Body {i}", at, ahead, .46f, 1.1f, black, Bark)).Shape.Segments = 10;
                    Ride(s.Ovoid($"Head {i}", at + ahead * .58f + Up * .12f, ahead, .32f, .4f, black * 1.2f, Bark)).Shape.Segments = 8;
                    Ride(s.Limb($"Beak {i}", at + ahead * .7f + Up * .1f, at + ahead * 1.08f + Up * .02f, .15f, horn, Ivory, kind: Cone)).Shape.Segments = 5;
                    Ride(s.Light($"Eye {i}", at + ahead * .64f + Up * .2f, .36f, light, Spark, .95f));
                    Ride(Board(s, $"Tail {i}", at - ahead * .86f, .36f, .42f, black * .9f, left, -ahead));
                    for (int side = -1; side <= 1; side += 2)
                    {
                        // A feather-cut board draws 1.67 times its nominal length about its centre.
                        // The hand beats far more than the arm, and a little later.
                        (Vector3 Root, Vector3 Along, float Length, float Chord, float Beat, Vector3 Tint)[] wing =
                        [
                            (left * (side * .12f) + Up * .08f, left * side + Up * .42f - ahead * .08f, 1.05f, .48f, .12f, black),
                            (left * (side * .74f) + Up * .4f, left * side + Up * .62f - ahead * .3f, 1.25f, .4f, .46f, gloss)
                        ];
                        for (int j = 0; j < wing.Length; j++)
                        {
                            var along = Vector3.Normalize(wing[j].Along);
                            var feather = Ride(Board(s, $"Wing {i}/{side}/{j}", at + wing[j].Root + along * (wing[j].Length * .5f),
                                wing[j].Chord, wing[j].Length / 1.67f, wing[j].Tint, ahead, along));
                            var rest = feather.Place.Origin;
                            for (int k = 0; k <= 36; k++)
                                feather.Motion.Path.Add(rest + Up * (wing[j].Beat * Sin(Tau * 5 * k / 36 - .9f * j)));
                            feather.Motion.Ease = SketchEase.Linear;
                        }
                    }
                    Flash(s, $"Peck {i}", chest + Polar(a0 * 3, .3f, .3f * Sin(i)), 1.3f, light, start + pass * before / total, .14f);
                }
                for (int i = 0; i < 10; i++)
                {
                    float a = i * 2.4f, r = .4f + 1.5f * Sqrt(i / 10f);
                    var feather = Board(s, $"Feather {i}", Polar(a, r, 2.2f + .2f * (i % 4)), .2f, .3f, i % 3 == 0 ? gloss : black,
                        Polar(a + 1.3f, 1), Polar(a, .6f, .8f));
                    Brief(feather, 1.1f + .1f * i, 1.2f).Motion.Ease = SketchEase.Linear;
                    feather.Motion.Direction = SketchDirection.Custom;
                    feather.Motion.CustomDirection = new(0, 0, -1);
                    feather.Motion.Distance = 2;
                    feather.Motion.SwingDegrees = 160;
                    feather.Motion.JitterYards = .15f;
                    feather.Motion.JitterSmooth = true;
                    feather.Motion.JitterSeed = i;
                }
                Puffs(s, "Dusk", 3, chest, .8f, 2.4f, main * .5f, .7f, 1.2f, .3f, .22f);
                Ripple(s, "Wheel", 5.4f, main, .1f);
                Ripple(s, "Strike", 4.4f, light, 1);
                hold = 3.2f;
                break;
            }
        }
        s.Hold(hold);
        return Finish(s.Doc, plan);
    }
}
