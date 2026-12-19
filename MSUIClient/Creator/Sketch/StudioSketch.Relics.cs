using System.Numerics;
using MSUIClient.Engine.UI;
using static MSUIClient.Creator.Sketch.SketchShapeKind;
using static MSUIClient.Creator.Sketch.SketchSurface;
using static System.MathF;

namespace MSUIClient.Creator.Sketch;

// Sculpted objects (December 19). Visuals only.
//   Jawtrap     an iron trap springs out of the ground and snaps shut
//   Signet      a seal press stamps the ground and leaves its mark
//   Grimoire    a book opens beside the caster, turns its pages and sends its glyphs
//   Evensong    a censer swings once over an ally on its chains
//   Stormhenge  standing stones rise, lightning draws a star between them and strikes
public static partial class StudioSketch
{
    // ── Jawtrap ──────────────────────────────────────────────────────────────

    private static SketchDoc Snare(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var iron = new Vector3(.36f, .37f, .42f);
        var rust = new Vector3(.52f, .33f, .22f);
        var steel = new Vector3(.82f, .84f, .88f);
        const float radius = 1.9f, snap = .44f;
        var hinge = new Vector3(0, 0, .14f);
        var shade = s.Floor("Shadow", new(0, 0, .05f), 5.6f, new(.03f, .025f, .02f), Veil, .7f);
        shade.Look.Blend = SketchBlend.Alpha;
        var trap = Arrive(s.Hub("Trap", hinge), -Up * .9f, 0, .1f);
        SketchPiece Ride(SketchPiece p) => On(p, trap);
        Ride(s.Limb("Cross bar", new(0, -2.15f, .14f), new(0, 2.15f, .14f), .2f, rust, Runestone));
        var pan = Ride(s.Add("Pan", Cylinder, new(0, 0, .13f), 1.05f, .09f, iron, Mint));
        pan.Shape.Segments = 16;
        for (int end = -1; end <= 1; end += 2)
        {
            Ride(s.Add($"Hinge block {end}", BevelBlock, new(0, end * 2, .16f), .44f, .36f, iron, Runestone));
            for (int k = 0; k < 3; k++)
            {
                var coil = Ride(s.Add($"Spring {end}/{k}", Torus, new(0, end * (1.45f + .14f * k), .14f), .5f, .5f,
                    steel * .7f, Runestone, new(90, 0, 0)));
                coil.Shape.Thickness = .2f;
                coil.Shape.Segments = 12;
            }
        }
        for (int k = 0; k < 7; k++)
        {
            var link = Ride(s.Add($"Chain {k}", Torus, new(-.28f * k, -2.3f - .26f * k, .1f), .34f, .34f, iron, Runestone,
                new(k % 2 == 0 ? 0 : 82, 0, 45)));
            link.Shape.Thickness = .22f;
            link.Shape.Segments = 10;
        }
        Ride(s.Limb("Stake", new(-2, -4.15f, .55f), new(-1.96f, -4.1f, -.2f), .22f, rust, Runestone, kind: Cone));
        // Each jaw lies flat on its side of the bar and turns up about it.
        for (int jaw = 0; jaw < 2; jaw++)
        {
            int side = 1 - 2 * jaw;
            var (mount, turn, arm) = s.Hinge($"Jaw {jaw}", hinge, -side * Vector3.UnitY);
            mount.Place.Parent = trap.Name;
            turn.Motion.StartAt = snap;
            turn.Motion.Duration = .07f;
            turn.Motion.SwingDegrees = 84;
            Vector3 Rim(float degrees) =>
                new(side * radius * Cos(degrees * PI / 180), radius * Sin(degrees * PI / 180), .14f);
            for (int k = 0; k < 8; k++)
                On(s.Limb($"Jaw {jaw}/{k}", Rim(-90 + 22.5f * k), Rim(-67.5f + 22.5f * k), .17f, iron, Runestone), arm)
                    .Shape.Segments = 8;
            for (int k = 0; k < 7; k++)
            {
                // The two rows are staggered so the teeth pass between each other.
                var foot = Rim(-75 + 25 * k + 12.5f * jaw - 6);
                var tooth = On(s.Limb($"Tooth {jaw}/{k}", foot, foot + Up * .62f, .24f, steel, Ivory, kind: Cone), arm);
                tooth.Shape.Segments = 6;
                if (k % 3 == 0)
                    On(s.Light($"Hot point {jaw}/{k}", foot + Up * .6f, .5f, light, Spark, .9f), arm);
            }
        }
        Brief(s.Floor("Set", new(0, 0, .1f), 5, main, Wave, .6f), .04f, .4f, .3f);
        var bite = Brief(s.Light("Snap", new(0, 0, 1.5f), 4.6f, light, Starburst, 1), snap + .06f, .3f, .3f);
        bite.Extras.Sparks.Preset = SketchSparkPreset.Flare;
        bite.Extras.Sparks.Colour = light;
        bite.Extras.Sparks.Rate = 44;
        bite.Extras.Sparks.Speed = 2.6f;
        Brief(s.Floor("Clang", new(0, 0, .14f), 7.4f, light, Wave, .9f), snap + .06f, .55f, .15f);
        for (int i = 0; i < 5; i++)
        {
            float a = Tau * i / 5;
            var dust = s.Light($"Dust {i}", new(2.1f * Cos(a), 2.1f * Sin(a), .4f), 2, new(.55f, .5f, .42f), Smoke, .5f);
            Brief(dust, snap + .05f, .9f, .5f);
            dust.Motion.Direction = SketchDirection.Up;
            dust.Motion.Distance = .8f;
        }
        s.Hold(1.7f);
        return s.Doc;
    }

    // ── Signet ───────────────────────────────────────────────────────────────

    private static SketchDoc Signet(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var brass = new Vector3(1, .78f, .3f);
        var wood = new Vector3(.6f, .36f, .2f);
        var wax = Vector3.Lerp(main, new(.85f, .08f, .08f), .7f);
        const float hit = .15f;
        // The press falls as one piece, rests on the mark, then lifts away and fades.
        var press = Arrive(s.Hub("Press", default), Up * 7.5f, 0, hit);
        var lift = On(s.Hub("Lift", default), press);
        lift.Motion.Path.AddRange([default, Up * 2.4f]);
        lift.Motion.StartAt = .55f;
        lift.Motion.Duration = .38f;
        SketchPiece Ride(SketchPiece p) => Brief(On(p, lift), 0, 1.02f);
        Ride(s.Add("Die", Cylinder, new(0, 0, .34f), 2.7f, .5f, brass, Mint)).Shape.Segments = 28;
        var collar = Ride(s.Add("Collar", Torus, new(0, 0, .62f), 2.2f, 2.2f, brass * .8f, Runestone));
        collar.Shape.Thickness = .1f;
        collar.Shape.Segments = 28;
        Ride(s.Add("Shoulder", Cone, new(0, 0, .95f), 2.1f, .7f, brass, Runestone)).Shape.Segments = 20;
        Ride(s.Add("Handle", Cylinder, new(0, 0, 2), .62f, 1.7f, wood, Bark)).Shape.Segments = 14;
        for (int k = 0; k < 2; k++)
        {
            var band = Ride(s.Add($"Band {k}", Torus, new(0, 0, 1.45f + 1.15f * k), .7f, .7f, brass, Runestone));
            band.Shape.Thickness = .17f;
            band.Shape.Segments = 16;
        }
        Ride(s.Ovoid("Knob", new(0, 0, 3.2f), Up, 1, .8f, wood, Bark));
        // What it leaves: a wax seal with the die's star, a turning sigil and two ribbon tails.
        var seal = Late(s.Add("Wax seal", Cylinder, new(0, 0, .09f), 3, .14f, wax, Mint), hit);
        seal.Shape.Segments = 28;
        for (int i = 0; i < 8; i++)
        {
            float a = Tau * i / 8 + .2f, reach = 1.55f + .16f * (i % 3);
            Late(s.Ovoid($"Wax drip {i}", new(reach * Cos(a), reach * Sin(a), .06f), Up, .5f + .12f * (i % 2), .16f, wax, Mint), hit);
        }
        for (int side = -1; side <= 1; side += 2)
        {
            var tail = s.Add($"Ribbon {side}", Rect, new(-1.9f, side * .7f, .07f), 1.5f, .5f, main, SketchSurface.Silk,
                new(90, 0, 180 + side * 24));
            tail.Look.Alpha = .95f;
            Sprout(tail, hit + .04f, .2f, .3f);
        }
        Late(s.Floor("Sigil", new(0, 0, .2f), 5.6f, light, Sundial, .85f), hit + .02f).Motion.SwingDegrees = 70;
        Brief(s.Floor("Shock", new(0, 0, .14f), 8.2f, main, Wave, .9f), hit, .6f, .1f);
        Brief(s.Light("Impact", new(0, 0, .5f), 5, light, Starburst, 1), hit, .32f, .3f);
        for (int i = 0; i < 10; i++)
        {
            float a = Tau * i / 10;
            var foot = new Vector3(1.5f * Cos(a), 1.5f * Sin(a), .2f);
            var ray = s.Streak($"Ray {i}", foot, foot * 1.25f + Up * (2.6f + .5f * (i % 3)), .7f, i % 2 == 0 ? light : main, .8f);
            Brief(ray, .6f + .02f * i, .8f, .3f);
        }
        var halo = s.Add("Rising ring", Torus, new(0, 0, .3f), 3.2f, 3.2f, light, Runestone, default, .9f);
        halo.Shape.Thickness = .03f;
        halo.Shape.Segments = 40;
        Brief(halo, .62f, .9f, .6f);
        halo.Motion.Direction = SketchDirection.Up;
        halo.Motion.Distance = 1.8f;
        for (int i = 0; i < 6; i++)
        {
            float a = Tau * i / 6 + .3f;
            var dust = s.Light($"Dust {i}", new(2 * Cos(a), 2 * Sin(a), .4f), 2.2f, new(.6f, .55f, .45f), Smoke, .5f);
            Brief(dust, hit, .9f, .5f);
            dust.Motion.Direction = SketchDirection.Up;
            dust.Motion.Distance = .8f;
        }
        s.Hold(2.2f);
        return s.Doc;
    }

    // ── Grimoire ─────────────────────────────────────────────────────────────

    // Ahead and to the left at head height, tilted to face the reader, twice the size of a real one.
    private const float BookSize = 1.9f;
    private static readonly Vector3 BookAt = new(1.35f, 1.55f, 2.2f);
    private static readonly Vector3 BookSpine = Vector3.Normalize(new(.35f, 0, 1));
    private static readonly Vector3 BookFace = Vector3.Normalize(Vector3.Cross(BookSpine, Vector3.UnitY));

    // Both halves are modelled shut, pointing at the reader, and turn 70 degrees apart about
    // the spine. A second joint on each half can turn it back. Returns the two inner carriers.
    private static SketchPiece[] Book(Sculpt s, SketchPiece root, float openAt, float openFor, float shutAt, float shutFor)
    {
        var leather = new Vector3(.62f, .16f, .14f);
        var page = new Vector3(1, .95f, .8f);
        On(s.Limb("Spine", BookAt - BookSpine * (.6f * BookSize), BookAt + BookSpine * (.6f * BookSize), .1f * BookSize, leather, Bark), root);
        var arms = new SketchPiece[2];
        for (int half = 0; half < 2; half++)
        {
            int side = 1 - 2 * half;
            var open = s.Hinge($"Cover {half}", BookAt, BookSpine);
            open.Mount.Place.Parent = root.Name;
            open.Turn.Motion.StartAt = openAt;
            open.Turn.Motion.Duration = openFor;
            open.Turn.Motion.SwingDegrees = -70 * side;
            var arm = open.Arm;
            if (shutFor > 0)
            {
                var shut = s.Hinge($"Close {half}", BookAt, BookSpine);
                shut.Mount.Place.Parent = arm.Name;
                shut.Turn.Motion.StartAt = shutAt;
                shut.Turn.Motion.Duration = shutFor;
                shut.Turn.Motion.SwingDegrees = 70 * side;
                arm = shut.Arm;
            }
            arms[half] = arm;
            var pose = Pose(BookFace, BookSpine);
            var cover = On(s.Add($"Board {half}", Rect, BookAt + BookFace * (.45f * BookSize) + Vector3.UnitY * (side * .06f),
                .9f * BookSize, 1.24f * BookSize, leather, Folio, pose), arm);
            cover.Look.Blend = SketchBlend.Solid;
            var leaf = On(s.Add($"Leaves {half}", Rect, BookAt + BookFace * (.43f * BookSize) + Vector3.UnitY * (side * .025f),
                .82f * BookSize, 1.14f * BookSize, page, Folio, pose), arm);
            leaf.Look.Blend = SketchBlend.Solid;
        }
        return arms;
    }

    private static SketchDoc GrimoireGather(StudioPlan plan)
    {
        var s = new Sculpt("precast");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        float seconds = plan.CastMs / 1000f;
        var focus = BookAt + BookFace * (.5f * BookSize) + BookSpine * (1.05f * BookSize);
        // The book hangs in the air and rides a slow bob.
        var hover = s.Hub("Hover", BookAt);
        for (int k = 0; k <= 24; k++)
            hover.Motion.Path.Add(BookAt + Up * (.07f * Sin(Tau * k / 24)));
        hover.Motion.Duration = seconds * 1.19f;
        Book(s, hover, seconds * .1f, seconds * .2f, 0, 0);
        foreach (var p in s.Doc.Pieces)
            if (p.Shape.Kind is Rect or Cylinder) Sprout(p, seconds * .03f, seconds * .08f, .2f);
        // Three loose leaves lie with the right half, then turn over one at a time.
        var paper = new Vector3(1, .97f, .86f);
        for (int k = 0; k < 3; k++)
        {
            var open = s.Hinge($"Leaf rest {k}", BookAt, BookSpine);
            open.Mount.Place.Parent = hover.Name;
            open.Turn.Motion.StartAt = seconds * .1f;
            open.Turn.Motion.Duration = seconds * .2f;
            open.Turn.Motion.SwingDegrees = 68 - 2 * k;
            var flip = s.Hinge($"Leaf turn {k}", BookAt, BookSpine);
            flip.Mount.Place.Parent = open.Arm.Name;
            flip.Turn.Motion.StartAt = seconds * (.38f + .16f * k);
            flip.Turn.Motion.Duration = seconds * .14f;
            flip.Turn.Motion.SwingDegrees = -(134 - 4 * k);
            var leaf = On(s.Add($"Turning leaf {k}", Rect, BookAt + BookFace * (.42f * BookSize), .8f * BookSize, 1.12f * BookSize, paper, Folio,
                Pose(BookFace, BookSpine)), flip.Arm);
            leaf.Look.Blend = SketchBlend.Solid;
            Sprout(leaf, seconds * .03f, seconds * .08f, .2f);
        }
        Brief(s.Light("Arrival", BookAt, 4.5f, light, Starburst, .9f), seconds * .02f, seconds * .2f, .3f);
        // Script lifts off the open pages and gathers above the book.
        for (int i = 0; i < 10; i++)
        {
            int side = i % 2 == 0 ? 1 : -1;
            var from = BookAt + (Vector3.UnitY * (side * (.3f + .06f * (i % 3))) + BookSpine * (-.4f + .09f * i) + BookFace * .14f) * BookSize;
            var glyph = s.Add($"Script {i}", Rect, from, .4f, .4f, i % 3 == 0 ? light : main, ThunderSigil,
                Pose(Vector3.UnitY, BookSpine), .95f);
            for (int k = 0; k <= 14; k++)
            {
                float t = k / 14f;
                glyph.Motion.Path.Add(Vector3.Lerp(from, focus, t * t) + BookFace * (.8f * Sin(PI * t))
                    + Vector3.UnitY * (side * .8f * Sin(PI * t)));
            }
            Brief(glyph, seconds * (.32f + .055f * i), seconds * .4f, .6f);
            glyph.Motion.SwingDegrees = side * 200;
        }
        var star = s.Light("Gathered script", focus, 3, light, Starburst, .9f);
        Sprout(star, seconds * .55f, seconds * .6f, .05f);
        Sprout(s.Light("Reading light", BookAt + BookFace * .8f, 3.6f, main, Smoke, .4f), seconds * .3f, seconds * .3f, .3f);
        s.Hold(seconds * 1.19f);
        ApplyIntensity(s.Doc, plan);
        return s.Doc;
    }

    // The release: the open book lets go of its script, claps shut and fades.
    private static SketchDoc GrimoireRelease(StudioPlan plan)
    {
        var s = new Sculpt("cast");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var focus = BookAt + BookFace * (.5f * BookSize) + BookSpine * (1.05f * BookSize);
        var hover = s.Hub("Hover", BookAt);
        Book(s, hover, 0, .01f, .16f, .2f);
        Brief(s.Light("Released", focus, 4.2f, light, Starburst, 1), 0, .34f, .3f);
        Brief(s.Light("Clap", BookAt + BookFace * .4f, 2.6f, main, Starburst, .9f), .34f, .3f, .3f);
        for (int i = 0; i < 6; i++)
        {
            float a = Tau * i / 6;
            var mote = s.Add($"Loose script {i}", Rect, focus, .22f, .22f, i % 2 == 0 ? light : main, ThunderSigil,
                Pose(Vector3.UnitY, BookSpine), .9f);
            mote.Motion.Path.AddRange([focus, focus + new Vector3(.4f, 1.1f * Cos(a), 1.1f * Sin(a))]);
            Brief(mote, 0, .5f, .7f);
            mote.Motion.SwingDegrees = 240;
        }
        s.Hold(.9f);
        ApplyIntensity(s.Doc, plan);
        return s.Doc;
    }

    // A written mark in flight: a sigil on two crossed leaves inside a ring, shedding pages.
    private static void GlyphFlight(Sculpt s, StudioPlan plan, Vector3 main, Vector3 light)
    {
        s.Add("Sigil", Rect, default, .9f, .9f, light, ThunderSigil, default, .95f);
        s.Add("Counter sigil", Rect, default, .9f, .9f, main, ThunderSigil, new(90, 0, 0), .8f);
        var ring = s.Add("Margin", Torus, default, 1.25f, 1.25f, light, Runestone, new(0, 90, 0), .9f);
        ring.Shape.Thickness = .04f;
        ring.Shape.Segments = 32;
        var core = s.Light("Ink", default, 1.1f, light, Spark, .9f);
        if (plan.Trail)
        {
            core.Extras.Trail.Preset = SketchTrailPreset.SoftWide;
            core.Extras.Trail.Colour = main;
            core.Extras.Trail.Length = .36f * plan.Wake;
        }
        for (int i = 0; i < 3; i++)
        {
            var rest = new Vector3(-.7f - .45f * i, .22f * (i - 1), .1f * (i % 2));
            var leaf = s.Add($"Shed leaf {i}", Rect, rest, .3f, .4f, new(1, .96f, .84f), Folio, new(30 * i, 20, 60 * i));
            leaf.Look.Blend = SketchBlend.Solid;
            for (int k = 0; k <= 16; k++)
            {
                float beat = Tau * k / 16 + i * 2;
                leaf.Motion.Path.Add(rest + new Vector3(0, .16f * Cos(beat), .16f * Sin(beat)));
            }
            leaf.Motion.SpinDegreesPerSecond = 360;
        }
    }

    // ── Evensong ─────────────────────────────────────────────────────────────

    private static SketchDoc Censer(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var brass = new Vector3(1, .78f, .32f);
        var pivot = new Vector3(0, 0, 5.7f);
        const float chain = 3.1f, sweep = 110, start = .12f, swing = 1.3f;
        // Modelled at the top of its swing, half the sweep back from straight down.
        Vector3 Hang(Vector3 below, float degrees)
        {
            float a = degrees * PI / 180;
            var v = below - pivot;
            return pivot + new Vector3(v.X * Cos(a) + v.Z * Sin(a), v.Y, -v.X * Sin(a) + v.Z * Cos(a));
        }
        Vector3 At(Vector3 below) => Hang(below, -sweep / 2);
        var (_, turn, arm) = s.Hinge("Pendulum", pivot, Vector3.UnitY);
        turn.Motion.StartAt = start;
        turn.Motion.Duration = swing;
        turn.Motion.SwingDegrees = sweep;
        var bowl = pivot - Up * chain;
        var down = Vector3.Normalize(At(bowl) - pivot);
        var eye = On(s.Add("Chain ring", Torus, pivot, .3f, .3f, brass, Runestone, new(90, 0, 0)), arm);
        eye.Shape.Thickness = .2f;
        for (int k = 0; k < 3; k++)
        {
            float a = Tau * k / 3;
            On(s.Limb($"Chain {k}", pivot, At(bowl + new Vector3(.46f * Cos(a), .46f * Sin(a), .4f)), .05f, brass, Runestone), arm)
                .Shape.Segments = 6;
        }
        On(s.Ovoid("Bowl", At(bowl), -down, 1.1f, .95f, brass, Ivory), arm);
        var belt = On(s.Add("Belt", Torus, At(bowl + Up * .1f), 1.14f, 1.14f, brass * .7f, Runestone, Aim(-down)), arm);
        belt.Shape.Thickness = .08f;
        belt.Shape.Segments = 20;
        var lid = On(s.Limb("Lid", At(bowl + Up * .25f), At(bowl + Up * 1.05f), 1, brass, Runestone, kind: Cone), arm);
        lid.Shape.Segments = 14;
        On(s.Ovoid("Finial", At(bowl + Up * 1.08f), Up, .22f, .26f, brass, Runestone), arm);
        var foot = On(s.Add("Foot", Torus, At(bowl - Up * .52f), .56f, .56f, brass, Runestone, Aim(-down)), arm);
        foot.Shape.Thickness = .22f;
        On(s.Light("Coal", At(bowl + Up * .1f), 1.5f, light, Spark, .95f), arm);
        for (int k = 0; k < 3; k++)
        {
            float a = Tau * k / 3 + .5f;
            On(s.Light($"Vent {k}", At(bowl + new Vector3(.36f * Cos(a), .36f * Sin(a), .62f)), .4f, light, Spark, 1), arm);
        }
        Brief(s.Light("First note", At(bowl), 3, light, Starburst, .9f), 0, .3f, .3f);
        // Smoke stays where the censer passed. Light falls from it onto the ally.
        for (int k = 0; k < 11; k++)
        {
            float t = (k + .5f) / 11, when = start + swing * t;
            var passed = Hang(bowl, -sweep / 2 + sweep * t);
            var puff = s.Light($"Incense {k}", passed, 1.5f + .1f * (k % 3), Vector3.Lerp(main, Vector3.One, .5f), Smoke, .5f);
            Brief(puff, when, 1, .4f);
            puff.Motion.Direction = SketchDirection.Up;
            puff.Motion.Distance = .6f;
            if (k % 2 != 0) continue;
            var grace = s.Ovoid($"Grace {k}", passed, Up, .14f, .3f, light, Plasma, 1);
            grace.Motion.Path.AddRange([passed, new Vector3(passed.X * .08f, 0, 1.2f)]);
            Brief(grace, when + .05f, .5f);
            grace.Motion.FadeOut = .08f;
            grace.Extras.Trail.Preset = SketchTrailPreset.SoftWide;
            grace.Extras.Trail.Colour = main;
            grace.Extras.Trail.Length = .3f;
        }
        Sprout(s.Floor("Hush", new(0, 0, .07f), 5, main, Wave, .5f), .2f, .6f, .3f);
        Brief(s.Light("Mend", new(0, 0, 1.2f), 3, light, Starburst, .9f), start + swing * .62f, .7f, .3f);
        for (int i = 0; i < 2; i++)
        {
            var ring = s.Add($"Benediction {i}", Torus, new(0, 0, .5f + .9f * i), 2.2f - .3f * i, 2.2f - .3f * i,
                light, Runestone, default, .85f);
            ring.Shape.Thickness = .028f;
            ring.Shape.Segments = 40;
            Brief(ring, start + swing * .6f + .14f * i, .9f, .6f);
            ring.Motion.Direction = SketchDirection.Up;
            ring.Motion.Distance = .7f;
        }
        s.Hold(2.2f);
        return s.Doc;
    }

    // ── Stormhenge ───────────────────────────────────────────────────────────

    private static SketchDoc Henge(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var stone = new Vector3(.62f, .65f, .72f);
        const float ring = 2.45f, strike = 1.1f;
        var tops = new Vector3[5];
        var scorch = s.Floor("Scorch", new(0, 0, .06f), 6.4f, new(.03f, .03f, .05f), Veil, .8f);
        scorch.Look.Blend = SketchBlend.Alpha;
        Late(s.Floor("Circle", new(0, 0, .09f), 6.6f, main, Sundial, .6f), .1f).Motion.SwingDegrees = -50;
        for (int i = 0; i < 5; i++)
        {
            float a = Tau * i / 5 + .31f, height = 3 + .25f * (i % 2), start = .05f * i;
            var foot = new Vector3(ring * Cos(a), ring * Sin(a), 0);
            tops[i] = foot + Up * (height - .1f);
            // A block lies along its own length. Stand it up, a little out of true.
            var euler = new Vector3(0, -90 + 4 * (i % 3 - 1), a * 180 / PI + 8 * (i % 2));
            var menhir = s.Add($"Standing stone {i}", BevelBlock, foot + Up * (height * .5f - .1f), height, .95f,
                stone * (.92f + .05f * (i % 3)), Runestone, euler);
            Arrive(menhir, -Up * (height + .3f), start, .22f);
            var rune = s.Add($"Rune {i}", BevelBlock, menhir.Place.Origin, height + .03f, .98f, light, ThunderSigil, euler, .85f);
            Arrive(rune, -Up * (height + .3f), start, .22f);
            rune.Motion.FlashEvery = .34f;
            rune.Motion.FlashOn = .2f;
            var dust = s.Light($"Dust {i}", foot + Up * .4f, 2.1f, new(.55f, .55f, .6f), Smoke, .5f);
            Brief(dust, start, .8f, .5f);
            dust.Motion.Direction = SketchDirection.Up;
            dust.Motion.Distance = .8f;
            Late(s.Light($"Crown {i}", tops[i], 1.3f, light, Starburst, .9f), .5f + .07f * i);
        }
        for (int i = 0; i < 2; i++)
        {
            // Two lintels survive, each across a neighbouring pair.
            var a = tops[i * 2];
            var b = tops[i * 2 + 1];
            var mid = (a + b) * .5f + Up * .1f;
            var across = b - a;
            var lintel = s.Add($"Lintel {i}", BevelBlock, mid + Up * .28f, across.Length() + .9f, .62f, stone * .88f, Runestone,
                new(0, 0, Atan2(across.Y, across.X) * 180 / PI));
            Arrive(lintel, -Up * 3.8f, .12f * i + .08f, .24f);
        }
        // Lightning walks the stones as a five-pointed star, then the sky answers.
        for (int i = 0; i < 5; i++)
        {
            var a = tops[i];
            var b = tops[(i + 2) % 5];
            for (int k = 0; k < 2; k++)
            {
                var arc = s.Streak($"Star {i}/{k}", a, b, k == 0 ? .9f : .5f, k == 0 ? light : main, .95f, Plain);
                arc.Look.Image = @"Spells\Lightning3.blp";
                Brief(arc, .52f + .08f * i + .03f * k, strike - .45f - .08f * i + .2f);
                arc.Motion.FlashEvery = .11f + .02f * k;
                arc.Motion.FlashOn = .06f;
                arc.Motion.JitterDegrees = 5;
                arc.Motion.JitterSeed = i * 2 + k;
            }
        }
        SkyStrike(s, main, light, strike, 8.2f);
        s.Hold(2.3f);
        return s.Doc;
    }
}
