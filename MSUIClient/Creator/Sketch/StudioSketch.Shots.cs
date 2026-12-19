using System.Numerics;
using MSUIClient.Engine.UI;
using static MSUIClient.Creator.Sketch.SketchShapeKind;
using static MSUIClient.Creator.Sketch.SketchSurface;
using static System.MathF;

namespace MSUIClient.Creator.Sketch;

// Shots (Arsenal, December 19): missiles loosed from a bow, a gun or the hand, and what
// each leaves where it lands. A flight's +X is its heading. Visuals only.
public static partial class StudioSketch
{
    private static readonly Vector3 Wood = new(.62f, .44f, .26f), Steel = new(.86f, .88f, .93f), Iron = new(.3f, .31f, .36f),
        Hemp = new(.74f, .62f, .4f), Dust = new(.62f, .55f, .46f), Soot = new(.09f, .08f, .08f);

    private static SketchPiece Board(Sculpt s, string name, Vector3 at, float w, float h, Vector3 tint, Vector3 along, Vector3 across)
    {
        var p = s.Add(name, Rect, at, w, h, tint, Plank, Pose(along, across));
        p.Look.Blend = SketchBlend.Solid;
        return p;
    }

    // An arrow from nock to point. Returns its parts so a landing can move them together.
    private static List<SketchPiece> ArrowParts(Sculpt s, string name, Vector3 point, Vector3 heading, float length, Vector3 fletch,
        bool head = true)
    {
        var d = Vector3.Normalize(heading);
        var nock = point - d * length;
        var side = Vector3.Normalize(Vector3.Cross(d, Abs(d.Z) > .9f ? Vector3.UnitX : Up));
        var over = Vector3.Cross(side, d);
        var parts = new List<SketchPiece> { s.Limb(name + " shaft", nock, point - d * .3f, .075f, Wood, Bark) };
        parts[0].Shape.Segments = 6;
        if (head)
        {
            parts.Add(s.Limb(name + " head", point - d * .36f, point, .2f, Steel, Ivory, kind: Cone));
            parts[1].Shape.Segments = 4;
        }
        // Slender vanes. A board near square reads as a disc.
        parts.Add(Board(s, name + " vane", nock + d * .34f, .5f, .12f, fletch, d, side));
        parts.Add(Board(s, name + " cross vane", nock + d * .34f, .5f, .12f, fletch, d, over));
        return parts;
    }

    private static void ShotFlight(Sculpt s, StudioPlan plan, Vector3 main, Vector3 light)
    {
        Vector3 x = Vector3.UnitX, y = Vector3.UnitY;
        void Wake(Vector3 at, float length, SketchTrailPreset preset = SketchTrailPreset.SoftWide)
        {
            var p = s.Light("Wake", at, .5f, main, Spark, .5f);
            if (!plan.Trail) return;
            p.Extras.Trail.Preset = preset;
            p.Extras.Trail.Colour = main;
            p.Extras.Trail.Length = length * plan.Wake;
        }
        switch (plan.Form)
        {
            case StudioForm.Arrow:
                ArrowParts(s, "Arrow", new(1.4f, 0, 0), x, 2.7f, Vector3.Lerp(light, Vector3.One, .5f));
                s.Light("Glint", new(1.4f, 0, 0), .7f, light, Starburst, .8f);
                s.Streak("Draught", new(-3.2f, 0, 0), new(-.4f, 0, 0), .3f, main, .5f);
                Wake(new(-1.2f, 0, 0), .26f, SketchTrailPreset.ThinWhite);
                break;
            case StudioForm.Quarrel:
                s.Limb("Stock", new(-.8f, 0, 0), new(.45f, 0, 0), .15f, Wood * .7f, Bark).Shape.Segments = 6;
                s.Limb("Head", new(.4f, 0, 0), new(1.05f, 0, 0), .38f, Iron * 1.6f, Ivory, kind: Cone).Shape.Segments = 4;
                Board(s, "Leather", new(-.6f, 0, 0), .5f, .14f, Hemp * .7f, x, Up);
                Board(s, "Leather across", new(-.6f, 0, 0), .5f, .14f, Hemp * .7f, x, y);
                s.Light("Glint", new(1.05f, 0, 0), .8f, light, Starburst, .9f);
                s.Streak("Draught", new(-3.6f, 0, 0), new(-.2f, 0, 0), .5f, main, .6f);
                s.Streak("Hard line", new(-2, 0, 0), new(.4f, 0, 0), .18f, Vector3.One, .7f);
                Wake(new(-.8f, 0, 0), .22f);
                break;
            case StudioForm.Slug:
            {
                s.Ovoid("Slug", default, x, .24f, .56f, new(.92f, .7f, .32f), Bronze);
                s.Streak("Tracer", new(-3.6f, 0, 0), new(.25f, 0, 0), .5f, light, .9f);
                s.Streak("Tracer core", new(-1.8f, 0, 0), new(.25f, 0, 0), .2f, Vector3.One, .95f);
                var smoke = s.Light("Powder", new(-.4f, 0, 0), .6f, new(.5f, .5f, .5f), Smoke, .4f);
                smoke.Extras.Sparks.Preset = SketchSparkPreset.Smoke;
                smoke.Extras.Sparks.Rate = 30;
                s.Light("Heat", new(.2f, 0, 0), 1.1f, main, Corona, .6f);
                break;
            }
            case StudioForm.Pellets:
                for (int i = 0; i < 9; i++)
                {
                    float a = i * 2.4f, r = .12f + .5f * Sqrt(i / 9f), back = .35f * (i % 3);
                    var at = new Vector3(-back, r * Cos(a), r * Sin(a));
                    s.Ovoid($"Pellet {i}", at, x, .15f, .2f, Iron * 1.5f, Ivory).Shape.Segments = 10;
                    s.Streak($"Trace {i}", at - x * 1.3f, at, .16f, i % 2 == 0 ? light : main, .7f);
                }
                s.Light("Powder", new(-.6f, 0, 0), 1.6f, new(.5f, .5f, .5f), Smoke, .3f);
                break;
            case StudioForm.Tomahawk:
            {
                var (_, turn, arm) = s.Hinge("Tumble", default, y);
                turn.Motion.SpinDegreesPerSecond = -560;
                On(s.Limb("Haft", new(0, 0, -.8f), new(0, 0, .55f), .11f, Wood, Bark), arm).Shape.Segments = 6;
                // The bit is a wedge: wide at the edge, narrow at the eye.
                On(s.Limb("Bit", new(.5f, 0, .38f), new(0, 0, .38f), .46f, Steel * .62f, Ivory, kind: Cone), arm).Shape.Segments = 4;
                On(s.Limb("Poll", new(0, 0, .38f), new(-.16f, 0, .38f), .16f, Iron * 1.3f, Stud), arm).Shape.Segments = 6;
                On(s.Streak("Edge", new(.52f, 0, .16f), new(.52f, 0, .6f), .16f, light, .9f), arm);
                On(s.Limb("Wrap", new(0, 0, -.5f), new(0, 0, -.2f), .14f, Hemp * .6f, Bark), arm).Shape.Segments = 6;
                Wake(default, .28f);
                break;
            }
            case StudioForm.Javelin:
            {
                s.Limb("Shaft", new(-2, 0, 0), new(1.2f, 0, 0), .09f, Wood, Bark).Shape.Segments = 6;
                s.Limb("Head", new(1.15f, 0, 0), new(2, 0, 0), .26f, Steel, Ivory, kind: FacetedBlade);
                s.Limb("Collar", new(1.05f, 0, 0), new(1.2f, 0, 0), .16f, main * .8f, Runestone).Shape.Segments = 8;
                var pennant = s.Streak("Pennant", new(-1.9f, 0, .2f), new(-.9f, 0, .12f), .34f, main, .9f);
                pennant.Motion.JitterDegrees = 9;
                pennant.Motion.JitterSmooth = true;
                s.Light("Glint", new(2, 0, 0), .8f, light, Starburst, .8f);
                s.Streak("Draught", new(-4, 0, 0), new(-1, 0, 0), .34f, main, .5f);
                Wake(new(-2, 0, 0), .3f);
                break;
            }
            case StudioForm.Bola:
            {
                var (_, turn, arm) = s.Hinge("Whirl", default, new(.25f, .5f, .83f));
                turn.Motion.SpinDegreesPerSecond = 640;
                On(s.Limb("Cord", new(-.8f, 0, 0), new(.8f, 0, 0), .05f, Hemp, Bark), arm).Shape.Segments = 6;
                for (int k = -1; k <= 1; k += 2)
                {
                    On(s.Ovoid($"Weight {k}", new(.85f * k, 0, 0), x, .34f, .4f, Iron * 1.3f, Stud), arm);
                    On(s.Light($"Shine {k}", new(.85f * k, 0, 0), .8f, light, Spark, .6f), arm);
                }
                On(s.Ovoid("Knot", default, x, .14f, .14f, Hemp * .8f, Bark), arm);
                s.Floor("Blur", default, 1.9f, main, Slipstream, .3f).Place.Facing = SketchFacing.FaceCamera;
                Wake(default, .2f);
                break;
            }
            case StudioForm.Bomb:
            {
                var hub = s.Hub("Tumble", default);
                hub.Motion.SpinDegreesPerSecond = 200;
                On(s.Ovoid("Shell", default, Up, .66f, .66f, Iron, Stud), hub);
                On(s.Limb("Neck", new(0, 0, .28f), new(0, 0, .42f), .2f, Iron * 1.4f, Stud), hub).Shape.Segments = 8;
                On(s.Limb("Fuse", new(0, 0, .4f), new(-.14f, 0, .62f), .05f, Hemp, Bark), hub).Shape.Segments = 5;
                var spark = s.Light("Fuse spark", new(-.14f, 0, .66f), .7f, light, Starburst, 1);
                spark.Motion.FlashEvery = .1f;
                spark.Motion.FlashOn = .07f;
                spark.Extras.Sparks.Preset = SketchSparkPreset.Sparkle;
                spark.Extras.Sparks.Colour = light;
                spark.Extras.Sparks.Rate = 40;
                var smoke = s.Light("Fuse smoke", new(-.3f, 0, .5f), .5f, new(.5f, .5f, .5f), Smoke, .35f);
                smoke.Extras.Sparks.Preset = SketchSparkPreset.Smoke;
                smoke.Extras.Sparks.Rate = 22;
                break;
            }
            default: // Net
            {
                var axis = Vector3.Normalize(new Vector3(.75f, .25f, .6f));
                var u = Vector3.Normalize(Vector3.Cross(axis, Up));
                var v = Vector3.Cross(axis, u);
                var (_, turn, arm) = s.Hinge("Spin", default, axis);
                turn.Motion.SpinDegreesPerSecond = 300;
                var net = On(s.Add("Net", Disc, default, 2.3f, 2.3f, Hemp, Web, Pose(u, v)), arm);
                net.Look.Blend = SketchBlend.Alpha;
                On(s.Add("Net sheen", Disc, default, 2.3f, 2.3f, light, Web, Pose(u, v), .35f), arm);
                for (int i = 0; i < 6; i++)
                {
                    var at = 1.15f * (Cos(Tau * i / 6) * u + Sin(Tau * i / 6) * v);
                    On(s.Ovoid($"Weight {i}", at, Up, .22f, .22f, Iron * 1.4f, Stud), arm).Shape.Segments = 10;
                }
                Wake(default, .2f);
                break;
            }
        }
    }

    private static SketchDoc ShotLanding(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var chest = new Vector3(0, 0, .85f);
        var fletch = Vector3.Lerp(light, Vector3.One, .5f);
        float hold = 1.4f;
        switch (plan.Burst)
        {
            case 64: // Quiver: the arrow stands in the ground and shakes
            {
                var point = new Vector3(.25f, .15f, -.25f);
                var hub = s.Hub("Shake", point);
                hub.Motion.JitterDegrees = 5;
                hub.Motion.JitterRate = 26;
                foreach (var p in ArrowParts(s, "Arrow", point, new(.35f, .2f, -1), 2.6f, fletch, false)) On(p, hub);
                Flash(s, "Strike", chest, 2.6f, light, 0);
                Flash(s, "Bite", new(.25f, .15f, .1f), 1.4f, light, .02f, .2f);
                Scatter(s, "Clod", 6, Cone, new(.25f, .15f, .1f), .9f, .7f, .14f, .2f, Dust * .7f, Masonry, .02f, .5f);
                Puffs(s, "Dust", 4, new(.25f, .15f, .1f), .4f, 1, Dust, 0, .7f, .5f, .45f, true);
                Rays(s, "Sting", 6, chest, 1.6f, .4f, light, main, 0);
                Ripple(s, "Thud", 3.6f, main, 0);
                hold = 1.5f;
                break;
            }
            case 65: // Arrowfall: arrows come down in turn and stand in a ring
            {
                var shade = Stain(s, "Shadow", 5.6f, new(.02f, .02f, .03f));
                shade.Look.Alpha = .5f;
                for (int i = 0; i < 18; i++)
                {
                    float a = i * 2.4f, r = i == 0 ? 0 : .5f + 1.75f * Sqrt(i / 18f), start = .05f * i, lean = .12f + .05f * (i % 4);
                    var point = Polar(a, r, -.3f);
                    var heading = Vector3.Normalize(new Vector3(lean * Cos(a * 1.7f), lean * Sin(a * 1.7f), -1));
                    var fall = Arrive(s.Hub($"Fall {i}", point), -heading * 9, start, .12f);
                    foreach (var p in ArrowParts(s, $"Arrow {i}", point, heading, 2.2f + .2f * (i % 3), i % 3 == 0 ? main : fletch, false))
                        Late(On(p, fall), start);
                    Brief(s.Light($"Dust {i}", Polar(a, r, .15f), .9f, Dust, Smoke, .5f), start + .11f, .4f, .4f).Look.Blend = SketchBlend.Alpha;
                    if (i % 3 == 0) Flash(s, $"Hit {i}", Polar(a, r, .2f), 1.3f, light, start + .11f, .16f);
                }
                Ripple(s, "First", 4, main, .1f);
                Ripple(s, "Last", 6.4f, light, .9f);
                hold = 2.2f;
                break;
            }
            case 66: // Impale: straight through, with sparks either side
                Brief(s.Streak("Through", new(-3, 0, .9f), new(3, 0, .9f), .5f, light, .95f), 0, .22f, .3f);
                Brief(s.Streak("Through core", new(-3, 0, .9f), new(3, 0, .9f), .18f, Vector3.One, 1), 0, .16f, .3f);
                for (int k = -1; k <= 1; k += 2)
                {
                    var ring = s.Add($"Punch {k}", Torus, new(.35f * k, 0, .9f), 1.5f, 1.5f, k < 0 ? main : light, Runestone, Pose(Vector3.UnitY, Up), .85f);
                    ring.Shape.Thickness = .04f;
                    ring.Shape.Segments = 28;
                    Brief(ring, .03f, .3f, .15f);
                    ring.Motion.Direction = SketchDirection.Custom;
                    ring.Motion.CustomDirection = new(k, 0, 0);
                    ring.Motion.Distance = .9f;
                    for (int i = 0; i < 5; i++)
                    {
                        var spark = s.Streak($"Spark {k}/{i}", new(.2f * k, 0, .9f), new(1.7f * k, .5f * (i - 2), .9f + .35f * (i % 3 - 1)), .26f,
                            Steel, .9f);
                        Brief(spark, .02f * i, .26f, .3f);
                    }
                }
                Flash(s, "Punch", chest, 3, light, 0);
                Scatter(s, "Filing", 7, Cone, chest, 1.9f, .6f, .07f, .26f, Steel, Plain, .02f, .4f, .95f);
                Ripple(s, "Stagger", 4.4f, main, 0);
                hold = 1;
                break;
            case 67: // Flak: a black burst with a hot core
                Flash(s, "Core", chest, 3.4f, light, 0, .22f);
                Brief(s.Ovoid("Fire", chest, Up, 1.3f, 1.3f, main, Plasma, .8f), 0, .22f, .2f);
                Puffs(s, "Smoke", 8, chest, .7f, 1.9f, Soot, .03f, 1, .5f, .8f, true);
                Puffs(s, "Smoke heart", 3, chest, .2f, 1.7f, Soot * 2, .02f, 1.1f, .7f, .8f, true);
                for (int i = 0; i < 12; i++)
                {
                    float a = i * 2.4f, e = .9f * Sin(i * 1.3f);
                    var line = s.Streak($"Shrapnel {i}", chest, chest + new Vector3(Cos(a) * Cos(e), Sin(a) * Cos(e), Sin(e)) * (1.8f + .4f * (i % 3)),
                        .16f, i % 3 == 0 ? light : Steel, .9f);
                    Brief(line, .01f * (i % 4), .22f, .2f);
                }
                Ripple(s, "Report", 5, main, 0, .4f);
                hold = 1.4f;
                break;
            case 68: // Pepper: spurts of dust where the shot lands
                for (int i = 0; i < 13; i++)
                {
                    float a = i * 2.4f, r = i == 0 ? 0 : .3f + 1.6f * Sqrt(i / 13f), start = .02f * i;
                    var at = Polar(a, r, .1f);
                    Stain(s, $"Pock {i}", .5f, Soot, start).Motion.FadeIn = .03f;
                    Flash(s, $"Hit {i}", at, .9f, i % 3 == 0 ? light : Steel, start, .12f);
                    var spurt = s.Streak($"Spurt {i}", at, at + new Vector3(.2f * Cos(a), .2f * Sin(a), .9f + .3f * (i % 3)), .34f, Dust, .7f);
                    Brief(spurt, start, .3f, .3f).Look.Blend = SketchBlend.Alpha;
                }
                Flash(s, "Sting", chest, 2.4f, light, .04f);
                Puffs(s, "Dust", 5, default, 1.5f, 1.5f, Dust, .1f, .8f, .5f, .4f, true);
                Ripple(s, "Scatter", 5.4f, main, 0, .4f);
                hold = 1.1f;
                break;
            case 69: // Hatchet: it bites in beside the target and the haft shakes
            {
                var bit = new Vector3(.3f, .2f, .05f);
                var up = Vector3.Normalize(new Vector3(-.5f, -.1f, 1));
                var side = Vector3.Normalize(Vector3.Cross(up, Vector3.UnitY));
                var hub = s.Hub("Shake", bit);
                hub.Motion.JitterDegrees = 4;
                hub.Motion.JitterRate = 24;
                On(s.Limb("Haft", bit + up * .1f, bit + up * 1.5f, .11f, Wood, Bark), hub).Shape.Segments = 6;
                On(s.Limb("Bit", bit - up * .25f, bit + up * .22f, .46f, Steel * .62f, Ivory, kind: Cone), hub).Shape.Segments = 4;
                Flash(s, "Chop", chest, 2.8f, light, 0);
                Scatter(s, "Chip", 8, Cone, bit + Up * .2f, 1.3f, .9f, .1f, .3f, Wood, Bark, .02f, .55f);
                Rays(s, "Bite", 5, bit + Up * .3f, 1.4f, .5f, Steel, main, 0);
                Puffs(s, "Dust", 3, bit, .4f, 1, Dust, 0, .6f, .4f, .45f, true);
                Ripple(s, "Thud", 3.8f, main, 0);
                hold = 1.5f;
                break;
            }
            case 70: // Planted: the javelin stands and its pennant flies
            {
                var foot = new Vector3(.2f, 0, -.4f);
                var up = Vector3.Normalize(new Vector3(-.22f, .08f, 1));
                var hub = s.Hub("Shake", foot);
                hub.Motion.JitterDegrees = 3;
                hub.Motion.JitterRate = 20;
                On(s.Limb("Shaft", foot, foot + up * 3.5f, .09f, Wood, Bark), hub).Shape.Segments = 6;
                On(s.Limb("Butt", foot + up * 3.45f, foot + up * 3.7f, .13f, Iron * 1.5f, Stud), hub).Shape.Segments = 6;
                var pennant = On(s.Streak("Pennant", foot + up * 3.1f + new Vector3(-1.1f, 0, .1f), foot + up * 3.2f, .4f, main, .9f), hub);
                pennant.Motion.JitterDegrees = 10;
                pennant.Motion.JitterSmooth = true;
                Stain(s, "Crack", 3.2f, Soot * .6f, 0, Fracture);
                Flash(s, "Drive", new(.2f, 0, .2f), 3, light, 0);
                Scatter(s, "Clod", 7, Cone, new(.2f, 0, .15f), 1.4f, 1, .16f, .22f, Dust * .7f, Masonry, .02f, .55f);
                Puffs(s, "Dust", 5, default, .8f, 1.4f, Dust, 0, .8f, .6f, .45f, true);
                Ripple(s, "Shock", 5.4f, main, 0);
                Ripple(s, "Tremor", 4, light, .12f);
                hold = 1.7f;
                break;
            }
            case 71: // Entangle: cords draw tight and the weights swing home
            {
                for (int i = 0; i < 3; i++)
                {
                    var cord = s.Add($"Cord {i}", Torus, new(0, 0, .35f + .4f * i), 1.05f, 1.05f, Hemp, Bark, new(8 * (i - 1), 6 * i, 0));
                    cord.Shape.Thickness = .05f;
                    cord.Shape.Segments = 24;
                    Sprout(cord, .05f * i, .22f, 2.6f).Motion.SwingDegrees = 220;
                }
                var hub = s.Hub("Swing", chest);
                hub.Motion.SpinDegreesPerSecond = 520;
                Brief(hub, 0, .5f);
                for (int k = -1; k <= 1; k += 2)
                {
                    var weight = On(s.Ovoid($"Weight {k}", chest, Up, .34f, .4f, Iron * 1.3f, Stud), hub);
                    weight.Motion.Path.AddRange([chest + new Vector3(1.6f * k, 0, .2f), chest + new Vector3(.5f * k, 0, 0)]);
                    Brief(weight, 0, .5f).Motion.FadeOut = .02f;
                    Late(s.Ovoid($"Hung weight {k}", new(.3f * k, .42f, .5f), Up, .34f, .4f, Iron * 1.3f, Stud), .5f);
                }
                Flash(s, "Clack", chest + Vector3.UnitY * .42f, 1.8f, light, .5f, .2f);
                Flash(s, "Snag", chest, 2.4f, light, 0);
                Ripple(s, "Bound", 4, main, .22f);
                hold = 1.7f;
                break;
            }
            case 72: // Detonate: fire, a black mushroom and shrapnel
            {
                Stain(s, "Scorch", 5.4f, Soot * .5f);
                Flash(s, "Blast", new(0, 0, .8f), 6, light, 0, .26f);
                Brief(s.Ovoid("Fireball", new(0, 0, .8f), Up, 2.6f, 2.4f, main, Plasma, .85f), 0, .3f, .15f);
                Brief(s.Ovoid("White heat", new(0, 0, .8f), Up, 1.5f, 1.5f, light, Plasma, .9f), 0, .2f, .15f);
                Puffs(s, "Stem", 4, new(0, 0, .8f), .3f, 1.7f, Soot, .14f, 1.3f, 1.4f, .8f, true);
                Puffs(s, "Cap", 7, new(0, 0, 2.5f), 1, 2.1f, Soot * 1.6f, .26f, 1.3f, .9f, .8f, true);
                Brief(s.Light("Cap glow", new(0, 0, 2.6f), 2.6f, main, Corona, .5f), .26f, .7f, .5f);
                Scatter(s, "Shrapnel", 10, Cone, new(0, 0, .5f), 3, 1.5f, .12f, .32f, Iron * 1.6f, Ivory, .01f, .7f);
                Scatter(s, "Cinder", 8, Sphere, new(0, 0, .5f), 2.4f, 2.2f, .14f, .14f, light, Plasma, .02f, .8f, .9f);
                Rays(s, "Flare", 10, new(0, 0, .6f), 3, .8f, light, main, 0, .26f, .7f);
                Ripple(s, "Blast wave", 8.4f, light, 0, .45f);
                Ripple(s, "Fire ring", 6, main, .08f);
                hold = 1.9f;
                break;
            }
            default: // Enmesh: the net settles in a dome and is pegged down
            {
                var dome = s.Add("Net", Sphere, default, 2.9f, 2.9f, Hemp, Web);
                dome.Look.Blend = SketchBlend.Alpha;
                dome.Shape.Segments = 20;
                Sprout(dome, 0, .22f, 1.9f);
                Sprout(s.Add("Net sheen", Sphere, default, 2.94f, 2.94f, light, Web, default, .3f), 0, .22f, 1.9f).Shape.Segments = 20;
                for (int i = 0; i < 6; i++)
                {
                    float a = Tau * i / 6 + .2f;
                    var peg = s.Limb($"Peg {i}", Polar(a, 1.55f, .5f), Polar(a, 1.4f, -.1f), .16f, Wood, Bark, kind: Cone);
                    peg.Shape.Segments = 6;
                    Arrive(peg, new(0, 0, 1.6f), .18f + .05f * i, .08f);
                    Late(s.Ovoid($"Weight {i}", Polar(a, 1.45f, .12f), Up, .24f, .24f, Iron * 1.4f, Stud), .2f).Shape.Segments = 10;
                    Flash(s, $"Knock {i}", Polar(a, 1.45f, .15f), 1, light, .26f + .05f * i, .14f);
                }
                Flash(s, "Catch", chest, 2.6f, light, .05f);
                Puffs(s, "Dust", 5, default, 1.5f, 1.3f, Dust, .2f, .7f, .4f, .4f, true);
                Ripple(s, "Settle", 5, main, .2f);
                hold = 1.9f;
                break;
            }
        }
        s.Hold(hold);
        return Finish(s.Doc, plan);
    }
}
