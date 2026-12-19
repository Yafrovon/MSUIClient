using System.Numerics;
using MSUIClient.Engine.UI;
using static MSUIClient.Creator.Sketch.SketchShapeKind;
using static MSUIClient.Creator.Sketch.SketchSurface;
using static System.MathF;

namespace MSUIClient.Creator.Sketch;

// Sculpted creatures (December 19). Jointed bodies use Sculpt.Hinge. Visuals only.
//   Hooded asp   a cobra rears out of its coil and strikes
//   Pounce       a panther leaps the whole way and two paws rake the target
//   Great eagle  an eagle climbs and stoops
//   Widow        a spider drops on a thread and bites
//   Kraken       tentacles rise out of a dark pool and curl in
//   Hellgrasp    a hand of burning rock breaks the ground and closes
public static partial class StudioSketch
{
    // ── Hooded asp ───────────────────────────────────────────────────────────

    private static SketchDoc Cobra(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var scales = new Vector3(.42f, .62f, .24f);
        var belly = new Vector3(.95f, .88f, .6f);
        var den = new Vector3(-1.95f, 0, 0);
        var shade = s.Floor("Shadow", new(-.7f, 0, .06f), 6.2f, new(.02f, .04f, .02f), Veil, .7f);
        shade.Look.Blend = SketchBlend.Alpha;
        var rise = Arrive(s.Hub("Rise", den), -Up * 3.7f, 0, .22f);
        for (int i = 0; i < 3; i++)
        {
            var coil = On(s.Add($"Coil {i}", Torus, den + Up * (.22f + .32f * i), 1.7f - .34f * i, 1.7f - .34f * i,
                scales, Plasma), rise);
            coil.Shape.Thickness = .24f + .04f * i;
            coil.Shape.Segments = 22;
        }
        Vector3[] spine = [den + Up * .85f, den + new Vector3(-.1f, 0, 1.7f), den + new Vector3(.16f, 0, 2.5f),
            den + new Vector3(.6f, 0, 3.1f)];
        On(s.Limb("Trunk", spine[0], spine[1], .54f, scales, Plasma), rise);
        // Everything above the first bend lunges toward the target as one.
        var (mount, strike, arm) = s.Hinge("Strike", spine[1], Vector3.UnitY);
        mount.Place.Parent = rise.Name;
        // It stands and spreads its hood for most of a second before the lunge.
        const float lunge = .8f;
        strike.Motion.StartAt = lunge;
        strike.Motion.Duration = .09f;
        strike.Motion.SwingDegrees = 46;
        On(s.Ovoid("Bend", spine[1], Up, .54f, .54f, scales, Plasma), arm);
        On(s.Limb("Neck", spine[1], spine[2], .48f, scales, Plasma), arm);
        On(s.Ovoid("Nape", spine[2], Up, .46f, .46f, scales, Plasma), arm);
        On(s.Limb("Throat", spine[2], spine[3], .42f, scales, Plasma), arm);
        On(s.Limb("Belly", spine[1] + new Vector3(.16f, 0, 0), spine[3] + new Vector3(.12f, 0, -.08f), .3f, belly, Ivory), arm);
        var hoodAt = Vector3.Lerp(spine[1], spine[3], .64f) - Vector3.UnitX * .04f;
        var hood = On(s.Add("Hood", Rect, hoodAt, 1.3f, 1.25f, scales * 1.25f, Plank,
            Pose(Vector3.UnitY, spine[3] - spine[1])), arm);
        hood.Look.Blend = SketchBlend.Solid;
        Sprout(hood, .2f, .16f, .3f);
        Sprout(On(s.Light("Hood mark", hoodAt + new Vector3(.34f, 0, .1f), .9f, light, Corona, .85f), arm), .3f, .12f, .3f);
        var aim = Vector3.Normalize(new Vector3(1, 0, -.22f));
        var head = spine[3] + aim * .42f;
        On(s.Ovoid("Head", head, aim, .52f, .9f, scales, Plasma), arm);
        On(s.Ovoid("Jaw", head + aim * .16f - Up * .16f, aim, .36f, .62f, belly, Ivory), arm);
        for (int side = -1; side <= 1; side += 2)
        {
            On(s.Light($"Eye {side}", head + new Vector3(.16f, side * .22f, .14f), .34f, light, Spark, 1), arm);
            var fang = On(s.Limb($"Fang {side}", head + aim * .38f + new Vector3(0, side * .1f, -.08f),
                head + aim * .5f + new Vector3(0, side * .1f, -.42f), .1f, Bone, Ivory, kind: Cone), arm);
            fang.Shape.Segments = 6;
            var tongue = On(s.Streak($"Tongue {side}", head + aim * .4f - Up * .12f,
                head + aim * 1.05f + new Vector3(0, side * .14f, -.2f), .1f, new(1, .2f, .25f), .9f, Spark), arm);
            tongue.Motion.FlashEvery = .17f;
            tongue.Motion.FlashOn = .09f;
        }
        // The bite lands where the swing carries the head.
        var bite = new Vector3(-.1f, 0, 1.8f);
        Brief(s.Light("Bite", bite, 2.8f, light, Starburst, 1), lunge + .07f, .3f, .3f);
        Brief(s.Floor("Venom pool", new(0, 0, .09f), 5.2f, main, Wave, .85f), lunge + .08f, .95f, .15f);
        for (int i = 0; i < 8; i++)
        {
            float a = i * 2.4f, reach = .7f + .3f * (i % 3);
            var drop = s.Ovoid($"Venom {i}", default, Up, .16f, .3f, i % 3 == 0 ? light : main, Plasma, 1);
            Arc(drop, bite, new(reach * Cos(a), reach * Sin(a), .08f), .5f + .2f * (i % 3), 8);
            Brief(drop, lunge + .08f + .025f * i, .48f);
            drop.Motion.FadeOut = .08f;
        }
        for (int i = 0; i < 4; i++)
        {
            float a = Tau * i / 4 + .4f;
            var fume = s.Light($"Fume {i}", new(.9f * Cos(a), .9f * Sin(a), .5f), 2.2f, main * .7f, Smoke, .5f);
            Brief(fume, lunge + .12f + .06f * i, 1, .5f);
            fume.Motion.Direction = SketchDirection.Up;
            fume.Motion.Distance = 1.1f;
        }
        s.Hold(2.15f);
        return s.Doc;
    }

    // ── Pounce ───────────────────────────────────────────────────────────────

    // Held in the stretch of a leap, so the body needs no gait. The route's arc pitches it.
    private static void PantherFlight(Sculpt s, StudioPlan plan, Vector3 main, Vector3 light)
    {
        static Vector3 P(float x, float y, float z) => new Vector3(x, y, z) * .8f;
        var fur = new Vector3(.22f, .3f, .36f);
        var hub = s.Hub("Leap", default);
        SketchPiece Ride(SketchPiece p) => On(p, hub);
        Ride(s.Ovoid("Chest", P(.45f, 0, .05f), Vector3.UnitX, .64f, 1.1f, fur, Plasma));
        Ride(s.Ovoid("Loin", P(-.45f, 0, .1f), new(1, 0, -.1f), .5f, 1.25f, fur, Plasma));
        Ride(s.Ovoid("Haunch", P(-1.1f, 0, .12f), new(1, 0, .3f), .62f, .8f, fur, Plasma));
        Ride(s.Ovoid("Spirit", P(.1f, 0, .08f), Vector3.UnitX, .7f, 2.3f, main, Plasma, .3f)).Look.UvScroll = new(.4f, .1f);
        Ride(s.Limb("Neck", P(.9f, 0, .2f), P(1.38f, 0, .44f), .38f, fur, Plasma));
        Ride(s.Ovoid("Head", P(1.56f, 0, .5f), Vector3.UnitX, .42f, .52f, fur, Plasma));
        Ride(s.Ovoid("Muzzle", P(1.84f, 0, .42f), Vector3.UnitX, .25f, .3f, fur * 1.2f, Plasma));
        Vector3[] tail = [P(-1.5f, 0, .3f), P(-2.1f, 0, .55f), P(-2.7f, 0, .5f), P(-3.25f, 0, .78f)];
        for (int j = 1; j < tail.Length; j++)
            Ride(s.Limb($"Tail {j}", tail[j - 1], tail[j], .15f - .025f * j, fur, Plasma));
        for (int side = -1; side <= 1; side += 2)
        {
            var ear = Ride(s.Limb($"Ear {side}", P(1.48f, side * .17f, .68f), P(1.36f, side * .22f, .98f), .2f, fur, Plasma, kind: Cone));
            ear.Shape.Segments = 6;
            var eye = P(1.8f, side * .14f, .57f);
            Ride(s.Light($"Eye {side}", eye, .3f, light, Spark, 1));
            if (plan.Trail)
                Ride(s.Streak($"Eye fire {side}", eye - new Vector3(.9f * plan.Wake, 0, -.1f), eye, .2f, light, .85f));
            Ride(s.Streak($"Flank {side}", P(-2.2f, side * .3f, .3f), P(.9f, side * .3f, .35f), .5f, main, .55f));
            // Fore legs reach, hind legs trail.
            Vector3[] fore = [P(.7f, side * .25f, -.1f), P(1.35f, side * .3f, -.5f), P(2.05f, side * .3f, -.42f)];
            Vector3[] hind = [P(-1.15f, side * .28f, 0), P(-1.6f, side * .33f, -.5f), P(-2.4f, side * .33f, -.3f)];
            foreach (var (leg, name) in new[] { (fore, "Fore"), (hind, "Hind") })
            {
                Ride(s.Limb($"{name} thigh {side}", leg[0], leg[1], name == "Fore" ? .26f : .3f, fur, Plasma));
                Ride(s.Limb($"{name} shin {side}", leg[1], leg[2], .17f, fur, Plasma));
                var paw = leg[2] + Vector3.Normalize(leg[2] - leg[1]) * .08f;
                Ride(s.Ovoid($"{name} paw {side}", paw, leg[2] - leg[1], .22f, .32f, fur * 1.2f, Plasma));
                if (name != "Fore") continue;
                for (int k = -1; k <= 1; k++)
                {
                    var claw = Ride(s.Limb($"Claw {side}/{k}", paw + new Vector3(.08f, k * .07f, 0),
                        paw + new Vector3(.3f, k * .09f, -.14f), .07f, Bone, Ivory, kind: Cone));
                    claw.Shape.Segments = 5;
                }
            }
        }
    }

    // A broad pad, four toes and four hooked claws that reach along `forward`.
    private static void Paw(Sculpt s, string id, SketchPiece hub, Vector3 at, Vector3 forward, Vector3 face,
        Vector3 fur, Vector3 glow)
    {
        forward = Vector3.Normalize(forward);
        face = Vector3.Normalize(face);
        var across = Vector3.Cross(face, forward);
        On(s.Ovoid($"Pad {id}", at, face, 1.1f, .6f, fur, Plasma), hub);
        On(s.Ovoid($"Pad light {id}", at, face, 1.18f, .66f, glow, Plasma, .35f), hub).Look.UvScroll = new(.3f, .2f);
        for (int k = 0; k < 4; k++)
        {
            float spread = k - 1.5f;
            var toe = at + forward * (.62f - .1f * Abs(spread)) + across * (spread * .3f);
            On(s.Ovoid($"Toe {id}/{k}", toe, forward, .32f, .44f, fur, Plasma), hub);
            var claw = On(s.Limb($"Claw {id}/{k}", toe + forward * .14f, toe + forward * .72f - face * .26f, .15f,
                Bone, Ivory, kind: Cone), hub);
            claw.Shape.Segments = 6;
        }
    }

    private static SketchDoc Maul(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var fur = new Vector3(.22f, .3f, .36f);
        var scorch = s.Floor("Torn ground", new(0, 0, .06f), 6, new(.03f, .03f, .02f), Veil, .8f);
        scorch.Look.Blend = SketchBlend.Alpha;
        Brief(s.Floor("Shock", new(0, 0, .14f), 7.5f, main, Wave, .9f), .1f, .6f, .12f);
        // Two paws cross through the target one after the other.
        for (int i = 0; i < 2; i++)
        {
            int side = 1 - 2 * i;
            float start = .04f + .26f * i;
            var from = new Vector3(-.5f * side, 2.1f * side, 2.6f);
            var to = new Vector3(.6f * side, -1.9f * side, .7f);
            var travel = Vector3.Normalize(to - from);
            var hub = s.Hub($"Swipe {i}", from);
            for (int k = 0; k <= 10; k++)
            {
                float t = k / 10f;
                hub.Motion.Path.Add(Vector3.Lerp(from, to, t) + Vector3.UnitX * (side * .5f * Sin(PI * t)));
            }
            hub.Motion.StartAt = start;
            hub.Motion.Duration = .17f;
            int before = s.Doc.Pieces.Count;
            Paw(s, $"{i}", hub, from, travel, new(side * .9f, 0, -.3f), fur, main);
            for (int k = before; k < s.Doc.Pieces.Count; k++) Brief(s.Doc.Pieces[k], start, .34f);
            var across = Vector3.Normalize(Vector3.Cross(travel, Vector3.UnitX));
            for (int k = 0; k < 4; k++)
            {
                var shift = across * ((k - 1.5f) * .34f);
                Brief(s.Streak($"Rake {i}/{k}", from + shift, to + shift + travel * .6f, .5f, k % 2 == 0 ? light : main, .95f),
                    start + .07f, .36f, .6f);
            }
            var print = s.Floor($"Print {i}", new(.7f * side, -.9f * side, .08f), 1.7f, main, Pawprint, .7f);
            print.Place.CustomEuler = new(90, 0, 35 * side);
            print.Place.Facing = SketchFacing.Custom;
            Sprout(print, start + .16f, .12f, .5f);
        }
        Brief(s.Light("Impact", new(0, 0, 1.2f), 4.4f, light, Starburst, 1), .2f, .3f, .3f);
        for (int i = 0; i < 8; i++)
        {
            float a = i * 2.4f, reach = 1.3f + .4f * (i % 3);
            var clod = s.Add($"Clod {i}", Cone, default, .2f + .06f * (i % 3), .44f, new(.3f, .24f, .16f), Runestone,
                new(i * 21, 30, i * 137));
            clod.Shape.Segments = 6;
            var start = new Vector3(.5f * Cos(a), .5f * Sin(a), .1f);
            Arc(clod, start, start + reach * new Vector3(Cos(a), Sin(a), 0), .6f + .2f * (i % 3), 8);
            Brief(clod, .2f + .03f * (i % 4), .5f);
            clod.Motion.SwingDegrees = 220;
        }
        for (int i = 0; i < 5; i++)
        {
            float a = Tau * i / 5;
            var dust = s.Light($"Dust {i}", new(1.6f * Cos(a), 1.6f * Sin(a), .5f), 2.3f, new(.5f, .47f, .38f), Smoke, .5f);
            Brief(dust, .1f + .04f * i, 1, .5f);
            dust.Motion.Direction = SketchDirection.Up;
            dust.Motion.Distance = 1;
        }
        s.Hold(1.55f);
        return s.Doc;
    }

    // ── Great eagle ──────────────────────────────────────────────────────────

    private static void EagleFlight(Sculpt s, StudioPlan plan, Vector3 main, Vector3 light)
    {
        var brown = new Vector3(.62f, .4f, .22f);
        var umber = new Vector3(.42f, .27f, .16f);
        var tan = new Vector3(.78f, .56f, .34f);
        var white = new Vector3(.97f, .95f, .9f);
        var horn = new Vector3(1, .74f, .22f);
        s.Ovoid("Body", default, Vector3.UnitX, .62f, 1.5f, umber, Bark);
        s.Ovoid("Breast", new(.3f, 0, -.08f), Vector3.UnitX, .56f, .8f, brown, Bark);
        s.Ovoid("Head", new(.86f, 0, .14f), new(1, 0, -.15f), .42f, .5f, white, Ivory);
        var beak = s.Limb("Beak", new(1.02f, 0, .12f), new(1.4f, 0, -.02f), .22f, horn, Ivory, kind: Cone);
        beak.Shape.Segments = 7;
        s.Limb("Hook", new(1.34f, 0, .02f), new(1.36f, 0, -.2f), .1f, horn, Ivory, kind: Cone).Shape.Segments = 5;
        // A board is a flat cut-out. Its width runs across the feather and its height along it.
        SketchPiece Vane(string name, Vector3 root, Vector3 along, Vector3 across, float length, Vector3 tint)
        {
            var p = s.Add(name, Rect, root + Vector3.Normalize(along) * (length * .8f), .46f, length, tint, Plank, Pose(across, along));
            p.Look.Blend = SketchBlend.Solid;
            return p;
        }
        for (int i = -2; i <= 2; i++)
            Vane($"Tail {i}", new(-.62f, i * .07f, 0), new(-1, i * .26f, -.04f), Vector3.UnitY, .62f, i % 2 == 0 ? white : brown);
        for (int side = -1; side <= 1; side += 2)
        {
            var eye = new Vector3(.98f, side * .17f, .22f);
            s.Light($"Eye {side}", eye, .26f, light, Spark, 1);
            Vector3[] spar = [new(.12f, side * .22f, .12f), new(.3f, side * 1.05f, .36f), new(.02f, side * 2.15f, .3f)];
            // Each beat lifts the outer wing more than the shoulder.
            void Beat(SketchPiece p, float span)
            {
                var rest = p.Place.Origin;
                for (int k = 0; k <= 32; k++)
                {
                    float beat = 2 * Tau * k / 32 - span * .9f;
                    p.Motion.Path.Add(rest + new Vector3(0, -side * .1f * span * (1 - Cos(beat)), .42f * span * span * Sin(beat)));
                }
            }
            Beat(s.Limb($"Arm {side}", spar[0], spar[1], .24f, umber, Bark), .25f);
            Beat(s.Limb($"Hand {side}", spar[1], spar[2], .17f, umber, Bark, kind: Cone), .75f);
            for (int j = 0; j < 10; j++)
            {
                float t = (j + .4f) / 10, span = .15f + .85f * t;
                var root = t < .5f ? Vector3.Lerp(spar[0], spar[1], t * 2) : Vector3.Lerp(spar[1], spar[2], t * 2 - 1);
                var along = new Vector3(-1, side * (.1f + .75f * t * t), -.05f);
                Beat(Vane($"Flight feather {side}/{j}", root, along, new(0, side, .1f), .82f + .2f * Sin(PI * t),
                    j % 2 == 0 ? brown : tan), span);
            }
            // Feet tucked back, talons open.
            var ankle = new Vector3(-.18f, side * .17f, -.26f);
            var foot = new Vector3(.12f, side * .2f, -.56f);
            s.Limb($"Leg {side}", ankle, foot, .13f, horn, Ivory);
            for (int k = -1; k <= 1; k++)
            {
                var talon = s.Limb($"Talon {side}/{k}", foot, foot + new Vector3(.3f, k * .13f, -.2f), .09f,
                    new(.12f, .1f, .1f), Runestone, kind: Cone);
                talon.Shape.Segments = 5;
            }
            if (plan.Trail)
                s.Streak($"Slipstream {side}", spar[2] + new Vector3(-1.8f * plan.Wake, side * .1f, 0), spar[2], .34f, main, .6f);
        }
    }

    // ── Widow ────────────────────────────────────────────────────────────────

    private static SketchDoc Widow(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var shell = new Vector3(.3f, .2f, .36f);
        var silk = new Vector3(.9f, .88f, 1);
        var mark = new Vector3(1, .12f, .1f);
        Sprout(s.Floor("Web", new(0, 0, .07f), 7, silk, Web, .7f), .3f, .25f, .2f).Motion.SwingDegrees = 14;
        var shade = s.Floor("Shadow", new(0, 0, .06f), 5.4f, new(.03f, .02f, .05f), Veil, .65f);
        shade.Look.Blend = SketchBlend.Alpha;
        // The whole spider drops as one on its thread and lands astride the target.
        var body = new Vector3(0, 0, 2.7f);
        var drop = Arrive(s.Hub("Descent", body), Up * 6.5f, 0, .34f);
        SketchPiece Ride(SketchPiece p) => On(p, drop);
        Ride(s.Ovoid("Abdomen", body + new Vector3(-.85f, 0, .12f), new(-1, 0, .25f), 1.35f, 1.75f, shell, Plasma));
        Ride(s.Ovoid("Sheen", body + new Vector3(-.85f, 0, .12f), new(-1, 0, .25f), 1.42f, 1.82f, main, Plasma, .28f))
            .Look.UvScroll = new(.2f, .1f);
        var hourglass = Ride(s.Add("Hourglass", Disc, body + new Vector3(-.8f, 0, -.58f), .5f, .5f, mark, Stud, new(-90, 0, 0)));
        hourglass.Look.Alpha = 1;
        Ride(s.Ovoid("Thorax", body + new Vector3(.22f, 0, -.08f), Vector3.UnitX, .84f, 1.05f, shell, Plasma));
        Ride(s.Streak("Thread", body + new Vector3(-.9f, 0, 9), body + new Vector3(-.9f, 0, .7f), .12f, silk, .8f, Spark));
        for (int side = -1; side <= 1; side += 2)
        {
            for (int k = 0; k < 3; k++)
                Ride(s.Light($"Eye {side}/{k}", body + new Vector3(.72f - .08f * k, side * (.1f + .12f * k), .1f + .09f * k),
                    .2f, light, Spark, 1));
            var fang = Ride(s.Limb($"Fang {side}", body + new Vector3(.68f, side * .16f, -.3f),
                body + new Vector3(.74f, side * .1f, -.88f), .2f, Bone, Ivory, kind: Cone));
            fang.Shape.Segments = 6;
            Late(Ride(s.Light($"Venom {side}", body + new Vector3(.74f, side * .1f, -.9f), .5f, main, Spark, 1)), .5f);
            // Four legs a side: up and out to a high knee, then down to the ground.
            for (int j = 0; j < 4; j++)
            {
                float a = side * (.6f + .62f * j);
                var radial = new Vector3(Cos(a), Sin(a), 0);
                var hip = body + radial * .42f + new Vector3(.15f, 0, -.1f);
                var knee = body + radial * 1.55f + Up * (.85f + .1f * (j % 2));
                var foot = radial * (2.35f + .12f * (j % 2)) + Up * .05f;
                Ride(s.Limb($"Thigh {side}/{j}", hip, knee, .2f, shell, Plasma));
                Ride(s.Ovoid($"Knee {side}/{j}", knee, Up, .24f, .24f, shell, Plasma));
                var shin = Ride(s.Limb($"Shin {side}/{j}", knee, foot, .15f, shell, Plasma, kind: Cone));
                shin.Shape.Segments = 8;
            }
        }
        // The bite, then silk drawn tight from the ground to the body.
        Brief(s.Light("Bite", new(.7f, 0, 1.7f), 2.4f, main, Starburst, 1), .5f, .3f, .3f);
        for (int i = 0; i < 6; i++)
        {
            float a = Tau * i / 6 + .3f;
            var strand = s.Streak($"Strand {i}", new(2.9f * Cos(a), 2.9f * Sin(a), .06f), new(.5f * Cos(a), .5f * Sin(a), 1.5f),
                .1f, silk, .7f, Spark);
            Sprout(strand, .5f + .04f * i, .16f, .2f);
        }
        Brief(s.Floor("Landing", new(0, 0, .1f), 6.4f, light, Wave, .8f), .33f, .5f, .2f);
        for (int i = 0; i < 4; i++)
        {
            float a = Tau * i / 4 + .5f;
            var dust = s.Light($"Dust {i}", new(2.2f * Cos(a), 2.2f * Sin(a), .4f), 1.8f, new(.5f, .46f, .5f), Smoke, .45f);
            Brief(dust, .32f, .8f, .5f);
        }
        s.Hold(2.1f);
        return s.Doc;
    }

    // ── Kraken ───────────────────────────────────────────────────────────────

    private static SketchDoc Kraken(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var ink = new Vector3(.3f, .16f, .42f);
        var pool = s.Floor("Black water", new(0, 0, .06f), 6.4f, new(.02f, .01f, .05f), Veil, .95f);
        pool.Look.Blend = SketchBlend.Alpha;
        Late(s.Floor("Whirl", new(0, 0, .09f), 6, main, Accretion, .8f), 0).Motion.SwingDegrees = -200;
        Brief(s.Floor("Swell", new(0, 0, .12f), 7.6f, light, Wave, .8f), .05f, .6f, .2f);
        // Each arm rises whole, leans in at the root and curls again halfway up.
        for (int i = 0; i < 5; i++)
        {
            float a = Tau * i / 5 + .2f, start = .04f * i;
            var radial = new Vector3(Cos(a), Sin(a), 0);
            var tangent = new Vector3(-Sin(a), Cos(a), 0);
            var root = radial * 2;
            Vector3 Arm(float t) => root + Up * (3.7f * t) + radial * (.5f * Sin(PI * t)) + tangent * (.35f * Sin(Tau * t));
            var rise = Arrive(s.Hub($"Rise {i}", root), -Up * 4, start, .24f);
            // Leaning toward the centre is a turn about Up x (-radial). Three joints,
            // each bending further than the last, roll the arm in without a corner.
            var inward = Vector3.Cross(Up, -radial);
            SketchPiece carrier = rise;
            var arms = new SketchPiece[3];
            float[] bends = [20, 34, 56];
            for (int k = 0; k < 3; k++)
            {
                var joint = s.Hinge($"Curl {i}/{k}", Arm(k / 3f), inward);
                joint.Mount.Place.Parent = carrier.Name;
                joint.Turn.Motion.StartAt = start + .28f + .08f * k;
                joint.Turn.Motion.Duration = .44f;
                joint.Turn.Motion.SwingDegrees = bends[k];
                carrier = arms[k] = joint.Arm;
            }
            for (int j = 0; j < 6; j++)
            {
                float t = j / 6f;
                var limb = On(s.Limb($"Arm {i}/{j}", Arm(t), Arm(t + 1 / 6f), .56f - .07f * j, ink, Plasma,
                    kind: j == 5 ? Cone : Cylinder), arms[j / 2]);
                limb.Shape.Segments = 10;
                if (j is 1 or 2 or 3)
                    On(s.Ovoid($"Joint {i}/{j}", Arm(t), Up, .56f - .07f * j, .56f - .07f * j, ink, Plasma), arms[j / 2]);
                if (j % 2 == 1)
                    On(s.Light($"Sucker {i}/{j}", Arm(t + .08f) - radial * (.3f - .03f * j), .34f, light, Spark, .95f), arms[j / 2]);
            }
            On(s.Limb($"Glow {i}", Arm(5 / 6f), Arm(1), .26f, main, Plasma, .7f, Cone), arms[2]);
        }
        Brief(s.Light("Crush", new(0, 0, 1.5f), 3.6f, light, Starburst, .9f), .95f, .4f, .3f);
        s.Hold(2.1f);
        return s.Doc;
    }

    // ── Hellgrasp ────────────────────────────────────────────────────────────

    private static SketchDoc Clench(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var rock = new Vector3(1, .46f, .24f);
        var claw = new Vector3(.16f, .1f, .1f);
        var scorch = s.Floor("Scorch", new(0, 0, .06f), 7, new(.04f, .012f, .02f), Veil, .9f);
        scorch.Look.Blend = SketchBlend.Alpha;
        Late(s.Floor("Broken ground", new(0, 0, .1f), 7, main, Fracture, .95f), 0).Motion.FadeIn = .06f;
        Brief(s.Floor("Magma", new(0, 0, .11f), 7, light, Fracture, 1), 0, .6f);
        Brief(s.Floor("Shock", new(0, 0, .16f), 8.6f, main, Wave, .9f), 0, .6f, .1f);
        var palm = Arrive(s.Hub("Palm", default), -Up * 2, 0, .2f);
        On(s.Ovoid("Heel", new(0, 0, -.2f), Up, 3, 1.3f, rock, Plasma), palm).Shape.Segments = 24;
        // Four fingers ahead and a thumb behind, each of three knuckled bones and a claw.
        float[] bearings = [-.9f, -.3f, .3f, .9f, PI];
        for (int i = 0; i < bearings.Length; i++)
        {
            bool thumb = i == 4;
            float a = bearings[i], start = .44f + .012f * i;
            var radial = new Vector3(Cos(a), Sin(a), 0);
            var inward = Vector3.Cross(Up, -radial);
            var root = radial * 1.35f + Up * .15f;
            var grow = Vector3.Normalize(Up + radial * .42f);
            float[] bones = thumb ? new[] { .85f, .7f, .55f } : new[] { 1.1f, .9f, .7f };
            float[] bends = [36, 52, 46];
            var rise = Arrive(s.Hub($"Rise {i}", root), -Up * 3.4f, .02f * i, .2f);
            SketchPiece carrier = rise;
            var at = root;
            for (int j = 0; j < 3; j++)
            {
                var joint = s.Hinge($"Knuckle {i}/{j}", at, inward);
                joint.Mount.Place.Parent = carrier.Name;
                joint.Turn.Motion.StartAt = start + .02f * j;
                joint.Turn.Motion.Duration = .13f;
                joint.Turn.Motion.SwingDegrees = bends[j];
                carrier = joint.Arm;
                float width = (thumb ? .6f : .56f) - .08f * j;
                var next = at + grow * bones[j];
                On(s.Ovoid($"Knob {i}/{j}", at, Up, width + .08f, width + .08f, rock, Plasma), carrier);
                On(s.Limb($"Bone {i}/{j}", at, next, width, rock, Plasma), carrier).Shape.Segments = 10;
                at = next;
            }
            var nail = On(s.Limb($"Claw {i}", at - grow * .1f, at + grow * .62f - radial * .14f, .36f, claw, Runestone, kind: Cone), carrier);
            nail.Shape.Segments = 7;
            On(s.Light($"Ember {i}", at + grow * .5f, .8f, light, Starburst, .9f), carrier);
        }
        Brief(s.Light("Eruption", new(0, 0, .8f), 5.6f, light, Starburst, 1), 0, .34f, .3f);
        Brief(s.Light("Crush", new(0, 0, 1.6f), 5, light, Starburst, 1), .58f, .4f, .3f);
        Brief(s.Floor("Second shock", new(0, 0, .2f), 7.4f, light, Wave, .85f), .58f, .55f, .15f);
        for (int i = 0; i < 9; i++)
        {
            float a = i * 2.4f, reach = 1.7f + .5f * (i % 3);
            var clod = s.Add($"Slag {i}", Cone, default, .24f + .07f * (i % 3), .5f, main * .55f, Plasma, new(i * 17, 30, i * 137));
            clod.Shape.Segments = 6;
            var from = new Vector3(.8f * Cos(a), .8f * Sin(a), .1f);
            Arc(clod, from, from + reach * new Vector3(Cos(a), Sin(a), 0), .8f + .3f * (i % 4), 8);
            Brief(clod, .03f * (i % 4), .55f + .07f * (i % 4));
            clod.Motion.SwingDegrees = 230;
        }
        for (int i = 0; i < 5; i++)
        {
            float a = Tau * i / 5 + .5f;
            var flame = s.Add($"Flame {i}", Rect, new(1.9f * Cos(a), 1.9f * Sin(a), .05f), .9f, 1.7f,
                i % 2 == 0 ? main : light, Flame, new(0, 0, a * 180 / PI + 90), .8f);
            flame.Place.Offset = new(0, 0, .8f);
            Brief(flame, .05f * i, .9f, .2f);
        }
        s.Hold(1.9f);
        return s.Doc;
    }
}
