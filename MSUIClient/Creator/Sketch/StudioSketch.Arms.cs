using System.Numerics;
using MSUIClient.Engine.UI;
using static MSUIClient.Creator.Sketch.SketchShapeKind;
using static MSUIClient.Creator.Sketch.SketchSurface;
using static System.MathF;

namespace MSUIClient.Creator.Sketch;

// Weapon attacks (Arsenal, December 19). A melee attack is made in reach of the target:
// the swing draws on the caster (cast stage, +X forward, +Y left) and the answer draws on
// the target. The caster's own attack animation carries the weapon. Visuals only.
public static partial class StudioSketch
{
    private static Vector3 Polar(float angle, float radius, float z = 0) => new(radius * Cos(angle), radius * Sin(angle), z);

    private static SketchPiece Flash(Sculpt s, string name, Vector3 at, float size, Vector3 tint, float t, float life = .3f) =>
        Brief(s.Light(name, at, size, tint, Starburst, 1), t, life, .3f);

    private static SketchPiece Ripple(Sculpt s, string name, float size, Vector3 tint, float t, float life = .55f, float z = .12f) =>
        Brief(s.Floor(name, new(0, 0, z), size, tint, Wave, .85f), t, life, .15f);

    // A dark stain that stays under the effect.
    private static SketchPiece Stain(Sculpt s, string name, float size, Vector3 tint, float t = 0, SketchSurface surface = Veil)
    {
        var p = Late(s.Floor(name, new(0, 0, .06f), size, tint, surface, .85f), t);
        p.Look.Blend = SketchBlend.Alpha;
        p.Motion.FadeIn = .1f;
        return p;
    }

    // Pieces thrown out on arcs from one point: chips, stones, splinters.
    private static void Scatter(Sculpt s, string name, int n, SketchShapeKind kind, Vector3 from, float reach, float height,
        float w, float h, Vector3 tint, SketchSurface surface, float t, float life = .55f, float? glow = null)
    {
        for (int i = 0; i < n; i++)
        {
            float a = i * 2.4f + .3f, r = reach * (.7f + .15f * (i % 3));
            var p = s.Add($"{name} {i}", kind, default, w * (.8f + .2f * (i % 3)), h * (.8f + .25f * (i % 2)), tint, surface,
                new(i * 31, 40, i * 137), glow);
            if (kind is Cone or Cylinder) p.Shape.Segments = 6;
            Arc(p, from, new(from.X + r * Cos(a), from.Y + r * Sin(a), .06f), height * (.7f + .3f * (i % 3)), 8);
            Brief(p, t + .012f * (i % 5), life * (.85f + .15f * (i % 3)));
            p.Motion.SwingDegrees = 240;
            p.Motion.FadeOut = .1f;
        }
    }

    // Soft clouds that swell and rise. Dark ones blend over the scene instead of adding to it.
    private static void Puffs(Sculpt s, string name, int n, Vector3 centre, float radius, float size, Vector3 tint, float t,
        float life = .9f, float rise = .8f, float alpha = .45f, bool dark = false)
    {
        for (int i = 0; i < n; i++)
        {
            float a = Tau * i / n + .4f;
            var p = s.Light($"{name} {i}", centre + Polar(a, radius * (.6f + .4f * (i % 2)), .15f * (i % 3)),
                size * (.8f + .2f * (i % 3)), tint, Smoke, alpha);
            if (dark) p.Look.Blend = SketchBlend.Alpha;
            Brief(p, t + .04f * i, life, .4f);
            p.Motion.Direction = SketchDirection.Up;
            p.Motion.Distance = rise;
        }
    }

    private static void Rays(Sculpt s, string name, int n, Vector3 centre, float reach, float lift, Vector3 a, Vector3 b,
        float t, float life = .3f, float width = .5f)
    {
        for (int i = 0; i < n; i++)
        {
            float angle = Tau * i / n + .2f;
            Brief(s.Streak($"{name} {i}", centre + Polar(angle, .15f), centre + Polar(angle, reach, lift * (i % 3 - .6f)),
                width, i % 2 == 0 ? a : b, .85f), t, life, .4f);
        }
    }

    // A blade's wake: lit segments along an arc with a soft sheet inside it, shown in turn
    // so the cut sweeps. Angles are degrees from x toward y in the plane the two span.
    private static void Cut(Sculpt s, string name, Vector3 c, Vector3 x, Vector3 y, float radius, float from, float to,
        Vector3 edge, Vector3 body, float t, float sweep = .14f, float width = .34f, int steps = 9, float linger = .24f,
        bool sheet = true)
    {
        Vector3 Dir(float deg) => Cos(deg * PI / 180) * x + Sin(deg * PI / 180) * y;
        for (int i = 0; i < steps; i++)
        {
            float a = from + (to - from) * i / steps, b = from + (to - from) * (i + 1.15f) / steps;
            float swell = Sin(PI * (i + .5f) / steps), start = t + sweep * i / steps;
            Brief(s.Limb($"{name} {i}", c + radius * Dir(a), c + radius * Dir(b), width * (.25f + .75f * swell), body, Plasma, .7f),
                start, linger);
            Brief(s.Limb($"{name} edge {i}", c + radius * Dir(a), c + radius * Dir(b), width * .3f * (.3f + .7f * swell), edge,
                Plain, .95f), start, linger * .8f);
            if (!sheet || i % 2 == 1) continue;
            var mid = Dir((a + b) * .5f);
            var fan = s.Add($"{name} sheet {i}", Rect, c + radius * .72f * mid, radius * .5f * Abs(to - from) / steps * PI / 90,
                radius * .5f, body, Veil, Pose(Dir((a + b) * .5f + 90), mid), .3f * swell);
            Brief(fan, start, linger * .9f);
        }
    }

    // A thrust: a needle of light out and back.
    private static void Thrust(Sculpt s, string name, Vector3 from, Vector3 to, Vector3 edge, Vector3 body, float t, float width = .3f)
    {
        Brief(s.Streak(name, from, to, width * 2, body, .9f), t, .2f, .3f);
        Brief(s.Limb(name + " edge", Vector3.Lerp(from, to, .25f), to, width * .22f, edge, Plain, .95f, Cone), t, .16f, .3f);
        Brief(s.Light(name + " point", to, width * 3.4f, edge, Starburst, 1), t + .03f, .14f, .3f);
    }

    // ── The swing, on the caster ─────────────────────────────────────────────

    private static SketchDoc MeleeSwing(StudioPlan plan)
    {
        var s = new Sculpt("cast");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var steel = Vector3.Lerp(light, Vector3.One, .6f);
        Vector3 fwd = Vector3.UnitX, left = Vector3.UnitY, up = Up, chest = new(.1f, 0, 1.15f);
        const float t = .2f;
        switch (plan.Burst)
        {
            case 52: // Hew: one wide level cut, right to left
                Cut(s, "Cleave", chest, fwd, left, 2.35f, -85, 85, steel, main, t, width: .42f);
                Cut(s, "Low wake", chest - up * .25f, fwd, left, 2, -70, 70, steel, light, t + .03f, width: .2f, sheet: false);
                break;
            case 53: // Updraft: a rising cut from the ground to overhead
                Cut(s, "Rising cut", new(.2f, 0, 1), fwd, up, 2.2f, -35, 115, steel, main, t, width: .4f);
                for (int i = 0; i < 4; i++)
                    Brief(s.Streak($"Lift {i}", new(1.5f + .2f * i, .3f * (i - 1.5f), .1f), new(1.7f + .2f * i, .3f * (i - 1.5f), 3 + .3f * i),
                        .4f, i % 2 == 0 ? light : main, .7f), t + .1f + .03f * i, .4f, .3f);
                break;
            case 54: // Punctures: seven quick thrusts
                for (int i = 0; i < 7; i++)
                {
                    float y = .32f * Sin(i * 2.1f), z = .55f + .16f * ((i * 3) % 7);
                    Thrust(s, $"Thrust {i}", new(.5f, y * .4f, z + .1f), new(2.25f, y, z), steel, main, .1f + .055f * i, .22f);
                }
                break;
            case 55: // Saltire: two diagonal cuts that cross
                Cut(s, "First cut", chest, fwd, Vector3.Normalize(new(0, .7f, .7f)), 2.3f, -70, 70, steel, main, t, sweep: .1f);
                Cut(s, "Second cut", chest, fwd, Vector3.Normalize(new(0, -.7f, .7f)), 2.3f, -70, 70, steel, light, t + .14f, sweep: .1f);
                break;
            case 56: // Upheaval: an overhead chop into the ground
                Cut(s, "Chop", new(.2f, 0, 1), fwd, up, 2.3f, 125, -28, steel, main, t, width: .55f);
                Brief(s.Streak("Driven", new(2.1f, 0, 2.2f), new(2.1f, 0, .1f), .7f, light, .8f), t + .12f, .2f, .3f);
                break;
            case 57: // Daze: a plate of force thrust forward
            {
                var plate = s.Add("Plate", Disc, new(.7f, 0, 1.1f), 1.7f, 1.7f, light, Sundial, Pose(left, up), .85f);
                plate.Motion.Path.AddRange([new(.6f, 0, 1.1f), new(1.75f, 0, 1.1f)]);
                Brief(plate, t, .3f, .5f);
                for (int i = 0; i < 3; i++)
                {
                    var ring = s.Add($"Push {i}", Torus, new(.9f + .35f * i, 0, 1.1f), 1.3f + .4f * i, 1.3f + .4f * i, i == 1 ? main : light,
                        Runestone, Aim(fwd), .8f);
                    ring.Shape.Thickness = .04f;
                    ring.Shape.Segments = 28;
                    Brief(ring, t + .04f * i, .26f, .5f);
                }
                break;
            }
            case 58: // Gyre: full turns at two heights
                Cut(s, "Turn", new(0, 0, 1.35f), fwd, left, 2.3f, -30, 330, steel, main, t - .06f, sweep: .3f, steps: 14, width: .36f, sheet: false);
                Cut(s, "Low turn", new(0, 0, .7f), fwd, left, 2, 150, 510, steel, light, t, sweep: .3f, steps: 14, width: .26f, sheet: false);
                Brief(s.Floor("Whirl", new(0, 0, .1f), 5, main, Accretion, .6f), t - .05f, .5f, .5f).Motion.SwingDegrees = 300;
                break;
            case 59: // Rime: a frozen diagonal cut that hangs as mist
                Cut(s, "Frost cut", chest, fwd, Vector3.Normalize(new(0, .5f, .86f)), 2.3f, -75, 70, Vector3.One, main, t, width: .4f, linger: .34f);
                Puffs(s, "Rime mist", 5, new(1.7f, 0, 1.1f), .7f, 1.5f, light, t + .1f, .7f, .2f, .3f);
                break;
            case 60: // Sear: a level cut that leaves flames along it
                Cut(s, "Burning cut", chest, fwd, left, 2.3f, 80, -80, light, main, t, width: .4f);
                for (int i = 0; i < 6; i++)
                {
                    float a = (60 - 24 * i) * PI / 180;
                    var tongue = s.Add($"Left flame {i}", Rect, chest + Polar(a, 2.2f, -.1f), .4f, .8f, i % 2 == 0 ? light : main, Flame,
                        new(0, 0, i * 40), .85f);
                    tongue.Place.Offset = new(0, 0, .45f);
                    Brief(tongue, t + .02f * i, .5f, .2f);
                }
                break;
            case 61: // Galvanize: an overhead chop wreathed in arcs
                Cut(s, "Storm chop", new(.2f, 0, 1), fwd, up, 2.3f, 120, -20, Vector3.One, main, t, width: .4f);
                for (int i = 0; i < 6; i++)
                {
                    float a = (110 - 24 * i) * PI / 180, b = (86 - 24 * i) * PI / 180;
                    var arc = s.Streak($"Arc {i}", new(.2f + 2.5f * Cos(a), .2f * (i % 2 * 2 - 1), 1 + 2.5f * Sin(a)),
                        new(.2f + 2.1f * Cos(b), -.2f * (i % 2 * 2 - 1), 1 + 2.1f * Sin(b)), .5f, light, .9f, Plain);
                    arc.Look.Image = @"Spells\Lightning3.blp";
                    Brief(arc, t + .02f * i, .3f).Motion.FlashEvery = .08f;
                    arc.Motion.JitterDegrees = 14;
                    arc.Motion.JitterSeed = i;
                }
                break;
            case 62: // Envenom: two stabs that close on one point
                Thrust(s, "Left fang", new(.5f, .5f, 1.5f), new(2.2f, .14f, 1), steel, main, t - .04f, .26f);
                Thrust(s, "Right fang", new(.5f, -.5f, 1.5f), new(2.2f, -.14f, 1), steel, main, t + .08f, .26f);
                break;
            default: // Sunder: a heavy cut from high left to low right
                Cut(s, "Sundering cut", chest, fwd, Vector3.Normalize(new(0, .6f, .8f)), 2.35f, 75, -70, steel, main, t, width: .5f);
                Brief(s.Light("Bite", new(2, 0, 1), 1.6f, light, Starburst, 1), t + .14f, .2f, .3f);
                break;
        }
        s.Hold(.9f);
        return s.Doc;
    }

    // ── The answer, on the target ────────────────────────────────────────────

    private static SketchDoc MeleeLanding(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var steel = Vector3.Lerp(light, Vector3.One, .6f);
        var chest = new Vector3(0, 0, .85f);
        var dust = new Vector3(.62f, .55f, .46f);
        float hold = 1.2f;
        switch (plan.Burst)
        {
            case 52: // Hew: a ring of steel parts either side
                Flash(s, "Bite", chest, 3, steel, 0);
                for (int i = 0; i < 12; i++)
                {
                    float a = Tau * i / 12, b = Tau * (i + 1.1f) / 12;
                    var seg = s.Limb($"Ring {i}", chest + Polar(a, .9f), chest + Polar(b, .9f), .12f, i % 2 == 0 ? steel : main, Plasma, .85f);
                    Brief(seg, .02f, .5f);
                    seg.Motion.Direction = SketchDirection.Custom;
                    seg.Motion.CustomDirection = new(0, Sin(a + Tau / 24) >= 0 ? 1 : -1, .25f);
                    seg.Motion.Distance = 1.1f;
                }
                Scatter(s, "Spark", 10, Cone, chest, 2, .9f, .07f, .3f, steel, Plain, .02f, .4f, .95f);
                Rays(s, "Shear", 8, chest, 2.2f, .3f, steel, main, 0);
                Ripple(s, "Cleft", 5, main, .04f);
                break;
            case 53: // Updraft: dust and stones go up in a column
                Flash(s, "Lift", new(0, 0, .4f), 2.6f, light, 0);
                for (int i = 0; i < 7; i++)
                {
                    float a = Tau * i / 7;
                    var gust = s.Streak($"Updraft {i}", Polar(a, .5f, .1f), Polar(a + .5f, .35f, 3.4f + .4f * (i % 3)), .5f,
                        i % 2 == 0 ? light : main, .75f);
                    Brief(gust, .03f * i, .5f, .3f);
                    gust.Motion.Direction = SketchDirection.Up;
                    gust.Motion.Distance = 1;
                }
                Scatter(s, "Stone", 9, Cone, new(0, 0, .2f), .9f, 3.4f, .2f, .3f, dust * .8f, Masonry, .02f, .8f);
                Puffs(s, "Dust", 6, default, .9f, 1.7f, dust, 0, .9f, 1.6f, .5f, true);
                Ripple(s, "Kick", 4.4f, main, 0);
                hold = 1.3f;
                break;
            case 54: // Punctures: marks appear in turn, then flash together
                for (int i = 0; i < 7; i++)
                {
                    var at = new Vector3(0, .32f * Sin(i * 2.1f), .4f + .16f * ((i * 3) % 7));
                    Brief(s.Light($"Mark {i}", at, .7f, steel, Starburst, 1), .055f * i, .14f, .3f);
                    Brief(s.Light($"Wound {i}", at, .34f, main, Spark, .9f), .055f * i, .62f - .055f * i);
                }
                Flash(s, "Burst", chest, 3.4f, light, .56f);
                Rays(s, "Release", 10, chest, 2.1f, .5f, light, main, .56f);
                Ripple(s, "Stagger", 4.6f, main, .56f);
                break;
            case 55: // Saltire: the cross holds, then splits
            {
                for (int k = 0; k < 2; k++)
                {
                    float side = k * 2 - 1;
                    Vector3 low = new(-.85f * side, -.85f * side, .05f), high = new(.85f * side, .85f * side, 1.85f);
                    Brief(s.Streak($"Cut {k}", low, high, .6f, k == 0 ? main : light, .95f), .14f * k, .62f - .14f * k);
                    Brief(s.Limb($"Edge {k}", low, high, .07f, steel, Plain, .95f), .14f * k, .5f);
                }
                Flash(s, "Crossing", new(0, 0, .95f), 1.6f, steel, .14f, .2f);
                Flash(s, "Split", new(0, 0, .95f), 3.6f, light, .6f);
                Scatter(s, "Drop", 8, Sphere, new(0, 0, .95f), 1.6f, .8f, .12f, .2f, main, Plasma, .6f, .5f);
                Rays(s, "Parting", 4, new(0, 0, .95f), 2.4f, 1, steel, main, .6f, .3f, .6f);
                Ripple(s, "Mark", 4.6f, main, .6f);
                break;
            }
            case 56: // Upheaval: slabs tilt up around a cracked floor
                Stain(s, "Crack", 5, new(.05f, .04f, .03f), 0, Fracture);
                Late(s.Floor("Fault glow", new(0, 0, .09f), 4.4f, main, Fracture, .8f), 0).Motion.FadeIn = .06f;
                for (int i = 0; i < 7; i++)
                {
                    float a = Tau * i / 7 + .3f;
                    var slab = s.Limb($"Slab {i}", Polar(a, 1.2f, -.2f), Polar(a, 2, .7f + .25f * (i % 3)), .7f, dust * .75f, Masonry);
                    slab.Shape.Segments = 4;
                    Sprout(slab, .02f * i, .14f, .1f);
                }
                Flash(s, "Slam", new(0, 0, .3f), 4, light, 0);
                Scatter(s, "Pebble", 8, Cone, new(0, 0, .2f), 2.4f, 1.6f, .16f, .22f, dust * .8f, Masonry, .03f, .7f);
                Puffs(s, "Dust", 7, default, 1.7f, 1.8f, dust, .03f, 1, .9f, .5f, true);
                Ripple(s, "Shock", 7, main, 0);
                hold = 1.5f;
                break;
            case 57: // Daze: the blow rings and stars circle the head
            {
                Flash(s, "Clang", chest, 3.4f, light, 0);
                for (int i = 0; i < 3; i++)
                {
                    var ring = s.Add($"Ring {i}", Torus, chest, 1.2f + .9f * i, 1.2f + .9f * i, i == 1 ? main : light, Runestone,
                        Aim(new(1, 1, 0)), .85f);
                    ring.Shape.Thickness = .03f;
                    ring.Shape.Segments = 32;
                    Brief(ring, .05f * i, .34f, .3f);
                }
                var hub = s.Hub("Daze", new(0, 0, 1.75f));
                hub.Motion.SpinDegreesPerSecond = 300;
                Late(hub, .2f);
                for (int i = 0; i < 5; i++)
                    Late(On(s.Light($"Star {i}", new Vector3(0, 0, 1.75f) + Polar(Tau * i / 5, .62f, .08f * (i % 2)), .5f,
                        i % 2 == 0 ? light : main, Starburst, 1), hub), .2f).Motion.FadeIn = .1f;
                var halo = Late(On(s.Add("Halo", Torus, new(0, 0, 1.75f), 1.24f, 1.24f, main, Runestone, default, .5f), hub), .2f);
                halo.Shape.Thickness = .02f;
                halo.Shape.Segments = 28;
                Ripple(s, "Stagger", 4.8f, main, 0);
                hold = 1.6f;
                break;
            }
            case 58: // Gyre: level cuts ring the target at three heights
                for (int i = 0; i < 3; i++)
                    Cut(s, $"Round {i}", new(0, 0, .45f + .45f * i), Vector3.UnitX, Vector3.UnitY, 1, 120 * i, 120 * i + 300,
                        steel, i == 1 ? light : main, .08f * i, .16f, .2f, 8, .2f, false);
                Scatter(s, "Spark", 9, Cone, chest, 1.9f, .7f, .07f, .28f, steel, Plain, .1f, .4f, .95f);
                Puffs(s, "Dust", 6, default, 1.5f, 1.5f, dust, 0, .8f, .5f, .45f, true);
                Ripple(s, "Wind", 6, main, 0);
                Ripple(s, "Second wind", 5, light, .16f);
                break;
            case 59: // Rime: icicles sprout around the cut and break
            {
                var ice = new Vector3(.82f, .95f, 1);
                Late(s.Floor("Frost", new(0, 0, .08f), 5, light, Fracture, .8f), 0).Motion.GrowFrom = .2f;
                Flash(s, "Chill", chest, 2.8f, Vector3.One, 0);
                for (int i = 0; i < 9; i++)
                {
                    float a = Tau * i / 9 + .2f, len = 1.5f + .5f * (i % 3);
                    var spike = s.Limb($"Icicle {i}", Polar(a, .45f, .05f), Polar(a, .45f + len * .8f, len * .75f), .46f, ice, Ivory, kind: Cone);
                    spike.Shape.Segments = 6;
                    Sprout(spike, .03f * i, .1f, .05f);
                    Brief(spike, .03f * i, .78f - .03f * i).Motion.GrowFrom = .05f;
                    spike.Motion.FadeOut = .06f;
                    Sprout(s.Limb($"Glint {i}", Polar(a, .45f, .05f), Polar(a, .45f + len * .8f, len * .75f), .5f, main, Plasma, .35f, Cone),
                        .03f * i, .1f, .05f);
                }
                Puffs(s, "Cold", 5, new(0, 0, .5f), 1.1f, 1.7f, light, .05f, .9f, .4f, .3f);
                Flash(s, "Shatter", chest, 3, Vector3.One, .78f);
                Scatter(s, "Chip", 10, Cone, chest, 2, .8f, .1f, .34f, ice, Ivory, .78f, .45f);
                hold = 1.45f;
                break;
            }
            case 60: // Sear: a burning line that smoulders
            {
                Stain(s, "Scorch", 4, new(.04f, .02f, .02f));
                Brief(s.Streak("Seared line", new(0, -1.3f, .75f), new(0, 1.3f, 1), .5f, light, .95f), 0, 1, .6f).Motion.FadeOut = .5f;
                Brief(s.Streak("Seared cross", new(-1.3f, 0, .75f), new(1.3f, 0, 1), .5f, light, .95f), 0, 1, .6f).Motion.FadeOut = .5f;
                Flash(s, "Flare", chest, 3, light, 0);
                for (int i = 0; i < 7; i++)
                {
                    float a = i * 2.4f, r = .25f + .12f * (i % 4), h = 1 + .3f * (i % 3);
                    var tongue = s.Add($"Tongue {i}", Rect, Polar(a, r, .5f), h * .5f, h, i % 3 == 0 ? light : main, Flame, new(0, 0, i * 53), .85f);
                    tongue.Place.Offset = new(0, 0, h * .7f);
                    Brief(tongue, .04f * i, .8f, .15f);
                    tongue.Motion.JitterDegrees = 7;
                    tongue.Motion.JitterSmooth = true;
                    tongue.Motion.JitterSeed = i;
                }
                var cinder = Brief(s.Light("Cinders", chest, 1.6f, main, Corona, .5f), 0, 1);
                cinder.Extras.Sparks.Preset = SketchSparkPreset.Embers;
                cinder.Extras.Sparks.Colour = light;
                cinder.Extras.Sparks.Rate = 36;
                cinder.Extras.Sparks.Speed = 2.4f;
                Puffs(s, "Smoke", 3, new(0, 0, 1.8f), .3f, 1.8f, new(.3f, .27f, .26f), .4f, .9f, 1.2f, .4f, true);
                Ripple(s, "Heat", 4.8f, main, 0);
                hold = 1.5f;
                break;
            }
            case 61: // Galvanize: arcs close a ring around the target
            {
                Flash(s, "Strike", chest, 3.4f, Vector3.One, 0);
                for (int i = 0; i < 8; i++)
                {
                    float a = Tau * i / 8, b = Tau * (i + 1) / 8;
                    var arc = s.Streak($"Arc {i}", Polar(a, 1.15f, .5f + .7f * (i % 2)), Polar(b, 1.15f, .5f + .7f * ((i + 1) % 2)), .6f,
                        i % 2 == 0 ? light : main, .95f, Plain);
                    arc.Look.Image = @"Spells\Lightning3.blp";
                    Brief(arc, .03f * i, .8f).Motion.FlashEvery = .1f;
                    arc.Motion.FlashOn = .07f;
                    arc.Motion.JitterDegrees = 10;
                    arc.Motion.JitterSeed = 60 + i;
                }
                var hub = s.Hub("Orbit", chest);
                hub.Motion.SpinDegreesPerSecond = -420;
                for (int i = 0; i < 3; i++)
                    Brief(On(s.Light($"Ball {i}", chest + Polar(Tau * i / 3, 1.15f), .7f, Vector3.One, Starburst, 1), hub), .05f, .85f);
                Brief(s.Streak("Earth", new(0, 0, 2.6f), new(0, 0, .1f), .9f, light, .9f), .5f, .2f, .3f);
                Flash(s, "Ground", new(0, 0, .3f), 3.2f, light, .5f);
                Ripple(s, "Shock", 5.6f, light, 0);
                Ripple(s, "Aftershock", 4.6f, main, .5f);
                hold = 1.3f;
                break;
            }
            case 62: // Envenom: two marks drip into a bubbling pool
            {
                var venom = Vector3.Lerp(main, new(.1f, .3f, .05f), .4f);
                var pool = Stain(s, "Pool", 3.4f, venom * .5f, .1f);
                pool.Motion.GrowFrom = .2f;
                pool.Motion.Duration = .9f;
                for (int k = 0; k < 2; k++)
                {
                    var mark = new Vector3(0, .2f * (k * 2 - 1), 1.05f);
                    Flash(s, $"Bite {k}", mark, 1.3f, light, .12f * k, .2f);
                    Brief(s.Light($"Fang mark {k}", mark, .4f, light, Spark, 1), .12f * k, 1.3f);
                    for (int i = 0; i < 4; i++)
                    {
                        var drop = s.Ovoid($"Drip {k}/{i}", mark, Up, .12f, .26f, main, Plasma);
                        drop.Motion.Path.AddRange([mark, new(mark.X, mark.Y * (1 + i), .1f)]);
                        Brief(drop, .2f + .2f * i + .1f * k, .3f).Motion.Ease = SketchEase.Linear;
                    }
                }
                for (int i = 0; i < 6; i++)
                {
                    float a = i * 2.4f, r = .3f + .9f * Sqrt(i / 6f), size = .3f + .08f * (i % 3);
                    Brief(s.Ovoid($"Bubble {i}", Polar(a, r, .1f), Up, size, size, light, Plasma, .6f), .4f + .14f * i, .34f, .1f);
                    Brief(s.Light($"Pop {i}", Polar(a, r, .25f), size * 2, light, Starburst, .8f), .72f + .14f * i, .14f, .4f);
                }
                Puffs(s, "Fume", 4, new(0, 0, .3f), .8f, 1.4f, main, .5f, .9f, 1, .25f);
                hold = 1.7f;
                break;
            }
            default: // Sunder: plates break away and fall
            {
                var bronze = new Vector3(.86f, .62f, .32f);
                Flash(s, "Break", chest, 3.6f, light, 0);
                for (int i = 0; i < 7; i++)
                {
                    float a = i * 2.4f + .4f, r = 1.5f + .3f * (i % 3);
                    var plate = s.Add($"Plate {i}", BevelBlock, default, .7f + .1f * (i % 3), .34f, bronze, Bronze, new(i * 40, 30, i * 100));
                    Arc(plate, chest + Polar(a, .25f, .15f * (i % 3)), Polar(a, r, .08f), .9f + .25f * (i % 3), 10);
                    Brief(plate, .01f * i, .62f + .06f * (i % 3)).Motion.SwingDegrees = 200;
                    plate.Motion.FadeOut = .12f;
                    Brief(s.Light($"Clank {i}", Polar(a, r, .12f), .9f, steel, Starburst, .9f), .6f + .06f * (i % 3), .14f, .4f);
                }
                Scatter(s, "Rivet", 8, Sphere, chest, 2.2f, .7f, .09f, .09f, steel, Plain, .01f, .45f, .95f);
                Rays(s, "Rend", 6, chest, 2, .4f, steel, main, 0);
                Ripple(s, "Shock", 5, main, 0);
                hold = 1.4f;
                break;
            }
        }
        s.Hold(hold);
        return Finish(s.Doc, plan);
    }
}
