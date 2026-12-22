using System.Numerics;
using MSUIClient.Engine.UI;
using MSUIClient.World.Units;
using static MSUIClient.Creator.Sketch.SketchShapeKind;
using static MSUIClient.Creator.Sketch.SketchSurface;
using static System.MathF;

namespace MSUIClient.Creator.Sketch;

// Five sculpted signatures (December 18). None is a held or floating weapon:
//   Snake eyes  two bone dice skip over the ground, settle on ones and pay out in coins
//   Bloodhorn   a burning bull runs the terrain and a horned crown gores up under the target
//   Bastion     a ring wall, four towers and a portcullis close around the target
//   Heartwood   three saplings twine around an ally into a blossoming canopy
//   Wellspring  a carved totem pole rises beside the caster and sends a geyser to an ally
// Every part is an ordinary named Sketch piece. Visuals only: one hit or one heal each.
public static partial class StudioSketch
{
    private static readonly Vector3 Up = Vector3.UnitZ;

    // Rotate a solid's own up axis (raw +Z) onto a direction.
    private static Vector3 Aim(Vector3 d) => new(
        -Atan2(d.Y, Sqrt(d.X*d.X + d.Z*d.Z)) * 180 / PI, Atan2(d.X, d.Z) * 180 / PI, 0);

    // Euler degrees (roll, pitch, yaw) of the rotation whose columns are x, y and z.
    private static Vector3 EulerOf(Vector3 x, Vector3 y, Vector3 z) => new Vector3(
        Atan2(y.Z, z.Z), -Asin(Math.Clamp(x.Z, -1, 1)), Atan2(x.Y, x.X)) * (180 / PI);

    // Turn a flat piece so its width runs along one direction and its height along another.
    private static Vector3 Pose(Vector3 width, Vector3 height)
    {
        var x = Vector3.Normalize(width);
        var z = Vector3.Normalize(height - Vector3.Dot(height, x) * x);
        return EulerOf(x, Vector3.Cross(z, x), z);
    }

    // Modelled parts are solid. Lights are additive. A missile's
    // pieces loop for the flight. Everything else plays once and fades at the end.
    private sealed class Sculpt
    {
        public readonly SketchDoc Doc;
        private readonly int _speed;

        public Sculpt(string stage) => Doc = new SketchDoc { Stage = stage };
        public Sculpt(SketchDoc flight, int speed) { Doc = flight; _speed = speed; }

        public SketchPiece Add(string name, SketchShapeKind kind, Vector3 at, float w, float h,
            Vector3 tint, SketchSurface surface, Vector3 euler = default, float? glow = null)
        {
            var p = Doc.AddPiece(kind);
            p.Name = name;
            p.Shape.Width = w;
            p.Shape.Height = h;
            p.Place.Origin = at;
            p.Place.Facing = SketchFacing.Custom;
            p.Place.CustomEuler = euler;
            p.Look.Surface = surface;
            p.Look.Colour = tint;
            // Modelled parts are solid and write depth. Masks and decals blend.
            p.Look.Blend = glow.HasValue ? SketchBlend.Additive
                : SketchShapes.IsSolid(kind) && (surface == Plain || StudioSurfaces.Opaque(surface)) ? SketchBlend.Solid
                : SketchBlend.Alpha;
            p.Look.Alpha = glow ?? 1;
            if (_speed > 0)
            {
                p.Motion.Mode = SketchTravelMode.ToTarget;
                p.Motion.Speed = _speed;
                p.Motion.Duration = 1;
                p.Motion.FadeOut = 0;
            }
            else p.Motion.FadeOut = .3f;
            return p;
        }

        // A cylinder or cone from a to b that pivots, grows and swings about a.
        public SketchPiece Limb(string name, Vector3 a, Vector3 b, float width, Vector3 tint,
            SketchSurface surface, float? glow = null, SketchShapeKind kind = Cylinder)
        {
            var d = b - a;
            var p = Add(name, kind, a, width, d.Length(), tint, surface, Aim(d), glow);
            p.Place.Offset = new(0, 0, d.Length() * .5f);
            return p;
        }

        // An ellipsoid whose long axis follows a direction.
        public SketchPiece Ovoid(string name, Vector3 centre, Vector3 axis, float width, float length,
            Vector3 tint, SketchSurface surface, float? glow = null)
        {
            var p = Add(name, Sphere, centre, width, length, tint, surface, Aim(axis), glow);
            p.Shape.Segments = 20;
            return p;
        }

        // Crossed planes. The Wake mask has its bright head at the second point.
        public SketchPiece Streak(string name, Vector3 tail, Vector3 head, float width, Vector3 tint,
            float alpha, SketchSurface surface = Wake)
        {
            var d = head - tail;
            var euler = new Vector3(0, -Asin(d.Z / d.Length()), Atan2(d.Y, d.X)) * (180 / PI);
            return Add(name, Beam, (tail + head) * .5f, d.Length(), width, tint, surface, euler, alpha);
        }

        public SketchPiece Light(string name, Vector3 at, float diameter, Vector3 tint, SketchSurface surface, float alpha)
        {
            var p = Add(name, Disc, at, diameter, diameter, tint, surface, default, alpha);
            p.Place.Facing = SketchFacing.FaceCamera;
            return p;
        }

        public SketchPiece Floor(string name, Vector3 at, float diameter, Vector3 tint, SketchSurface surface, float alpha)
        {
            var p = Add(name, Disc, at, diameter, diameter, tint, surface, default, alpha);
            p.Place.Facing = SketchFacing.Flat;
            return p;
        }

        // An unseen carrier. Keep its facing unturned so riders keep their own pose.
        public SketchPiece Hub(string name, Vector3 at)
        {
            var p = Add(name, Disc, at, .02f, .02f, Vector3.One, Plain);
            p.Place.Facing = SketchFacing.VerticalForward;
            p.Look.Alpha = p.Look.Glow = 0;
            return p;
        }

        // A joint. Whatever rides Arm turns right-handed about the axis through the pivot
        // when Turn swings: a level axis of Up x d leans it toward d. A carrier turns about
        // its own normal only, so Mount aims that normal and Arm undoes the aim. At rest
        // the three cancel and riders keep the pose they were given.
        public (SketchPiece Mount, SketchPiece Turn, SketchPiece Arm) Hinge(string name, Vector3 pivot, Vector3 axis)
        {
            var y = Vector3.Normalize(axis);
            var x = Vector3.Normalize(Vector3.Cross(Abs(y.Z) > .9f ? Vector3.UnitX : Up, y));
            var z = Vector3.Cross(x, y);
            var mount = Hub(name + " mount", pivot);
            mount.Place.Facing = SketchFacing.Custom;
            mount.Place.CustomEuler = EulerOf(x, y, z);
            var turn = Hub(name, pivot);
            turn.Place.Parent = mount.Name;
            var arm = Hub(name + " arm", pivot);
            arm.Place.Facing = SketchFacing.Custom;
            arm.Place.CustomEuler = EulerOf(new(x.X, y.X, z.X), new(x.Y, y.Y, z.Y), new(x.Z, y.Z, z.Z));
            arm.Place.Parent = turn.Name;
            return (mount, turn, arm);
        }

        // The stage lasts at least this long, whatever its pieces do.
        public void Hold(float seconds)
        {
            var p = Hub("Clock", default);
            p.Motion.EndAtDuration = true;
            p.Motion.Duration = seconds;
        }
    }

    private static SketchPiece On(SketchPiece p, SketchPiece hub)
    {
        p.Place.Parent = hub.Name;
        p.Motion.StartAt = Max(p.Motion.StartAt, hub.Motion.StartAt);
        return p;
    }

    private static SketchPiece Late(SketchPiece p, float start)
    {
        p.Motion.StartAt = start;
        return p;
    }

    // Visible for a window of its own inside a longer stage.
    private static SketchPiece Brief(SketchPiece p, float start, float duration, float growFrom = 1)
    {
        p.Motion.StartAt = start;
        p.Motion.Duration = duration;
        p.Motion.EndAtDuration = true;
        p.Motion.FadeOut = duration * .55f;
        p.Motion.GrowFrom = growFrom;
        return p;
    }

    private static SketchPiece Sprout(SketchPiece p, float start, float duration, float from = .08f)
    {
        p.Motion.StartAt = start;
        p.Motion.Duration = duration;
        p.Motion.GrowFrom = from;
        return p;
    }

    // Arrive along a straight line from an offset. Terrain hides a start below ground.
    private static SketchPiece Arrive(SketchPiece p, Vector3 from, float start, float duration)
    {
        p.Motion.Path.Clear();
        p.Motion.Path.AddRange([p.Place.Origin + from, p.Place.Origin]);
        p.Motion.StartAt = start;
        p.Motion.Duration = duration;
        return p;
    }

    private static void Arc(SketchPiece p, Vector3 a, Vector3 b, float height, int steps = 12)
    {
        for (int k = 0; k <= steps; k++)
        {
            float t = k / (float)steps;
            p.Motion.Path.Add(Vector3.Lerp(a, b, t) + Up * (4 * t * (1 - t) * height));
        }
        p.Place.Origin = p.Motion.Path[0];
    }

    // Burst width and fade time for a landing. Carriers keep unit scale, or
    // their riders would be scaled twice.
    private static SketchDoc Finish(SketchDoc doc, StudioPlan plan)
    {
        var carriers = doc.Pieces.Select(p => p.Place.Parent).Where(n => n != null).ToHashSet();
        foreach (var p in doc.Pieces)
        {
            p.Place.Origin *= plan.Reach;
            for (int i = 0; i < p.Motion.Path.Count; i++) p.Motion.Path[i] *= plan.Reach;
            p.Motion.Distance *= plan.Reach;
            if (!carriers.Contains(p.Name)) p.Place.Scale *= plan.Reach;
            p.Motion.StartAt *= plan.Afterglow;
            p.Motion.Duration *= plan.Afterglow;
            p.Motion.FadeIn *= plan.Afterglow;
            p.Motion.FadeOut *= plan.Afterglow;
        }
        ApplyIntensity(doc, plan);
        return doc;
    }

    private static SketchDoc SetPieceLanding(StudioPlan plan) => Finish(plan.Burst switch
    {
        31 => Jackpot(plan),
        32 => Gore(plan),
        33 => Rampart(plan),
        34 => Bower(plan),
        35 => Geyser(plan),
        36 => Cobra(plan),
        37 => Maul(plan),
        38 => Snare(plan),
        39 => Widow(plan),
        40 => Kraken(plan),
        41 => Signet(plan),
        42 => Clench(plan),
        43 => Censer(plan),
        44 => Henge(plan),
        45 => Lance(plan),
        46 => Star(plan),
        47 => Bonfire(plan),
        48 => Mire(plan),
        49 => Tithe(plan),
        50 => Votive(plan),
        51 => Thunderhead(plan),
        >= 52 and <= 63 => MeleeLanding(plan),
        >= 64 and <= 73 => ShotLanding(plan),
        >= 74 and <= 91 => WonderLanding(plan),
        92 => ShearLanding(plan),
        >= 93 and <= 120 => Reaction(plan),
        >= 121 and <= 134 => CardLanding(plan),
        _ => throw new ArgumentOutOfRangeException(nameof(plan.Burst))
    }, plan);

    // ── Snake eyes ───────────────────────────────────────────────────────────

    private static readonly Vector3 Bone = new(.97f, .91f, .77f), Ace = new(1, .12f, .07f);

    // A cube and its 21 pips on one carrier. Opposite faces add to seven and the
    // single red pip is on top at rest.
    private static SketchPiece Die(Sculpt s, string id, Vector3 at, float size, float yaw)
    {
        var hub = s.Hub($"Die {id}", at);
        hub.Place.Facing = SketchFacing.Custom;
        hub.Place.CustomEuler = new(0, 0, yaw);
        s.Add($"Bone {id}", BevelBlock, at, size, size, Bone, Ivory).Place.Parent = hub.Name;
        float half = size * .5f, step = size * .24f;
        void Face(int value, Vector3 normal, Vector3 u, Vector3 v, Vector3 euler)
        {
            (int U, int V)[] spots = value switch
            {
                1 => [(0, 0)],
                2 => [(-1, -1), (1, 1)],
                3 => [(-1, -1), (0, 0), (1, 1)],
                4 => [(-1, -1), (1, -1), (-1, 1), (1, 1)],
                5 => [(-1, -1), (1, -1), (0, 0), (-1, 1), (1, 1)],
                _ => [(-1, -1), (-1, 0), (-1, 1), (1, -1), (1, 0), (1, 1)]
            };
            for (int i = 0; i < spots.Length; i++)
            {
                var pos = at + normal * (half + .02f) + u * (spots[i].U * step) + v * (spots[i].V * step);
                // A masked quad draws 1.67 times its nominal size.
                float d = size * (value == 1 ? .3f : .15f);
                s.Add($"Pip {id}/{value}/{i}", Disc, pos, d, d, value == 1 ? Ace : new(.09f, .05f, .06f), Stud, euler)
                    .Place.Parent = hub.Name;
            }
        }
        Face(1, Up, Vector3.UnitX, Vector3.UnitY, new(90, 0, 0));
        Face(6, -Up, Vector3.UnitX, Vector3.UnitY, new(-90, 0, 0));
        Face(2, Vector3.UnitX, Vector3.UnitY, Up, new(0, 0, -90));
        Face(5, -Vector3.UnitX, Vector3.UnitY, Up, new(0, 0, 90));
        Face(3, Vector3.UnitY, Vector3.UnitX, Up, default);
        Face(4, -Vector3.UnitY, Vector3.UnitX, Up, new(0, 0, 180));
        return hub;
    }

    private static void DiceFlight(Sculpt s, StudioPlan plan, Vector3 main, Vector3 light)
    {
        for (int i = 0; i < 2; i++)
        {
            int side = i * 2 - 1;
            var hub = Die(s, i == 0 ? "A" : "B", new(-.22f * side, .56f * side, .12f * side), .78f, 0);
            // Each die tumbles about its own tilted axis and at its own rate.
            hub.Place.CustomEuler = new(26 * side, 14, 35 + 62 * i);
            hub.Motion.SpinDegreesPerSecond = side * (610 + 130 * i);
            if (plan.Trail)
            {
                hub.Extras.Trail.Preset = SketchTrailPreset.SoftWide;
                hub.Extras.Trail.Length = .3f * plan.Wake;
                hub.Extras.Trail.Colour = i == 0 ? main : light;
            }
            s.Light($"Luck {i}", hub.Place.Origin, 2.1f, main, Spark, .34f * plan.Halo);
        }
    }

    private static SketchDoc Jackpot(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var gold = new Vector3(1, .8f, .27f);
        const float size = .92f, rest = size * .5f + .03f, pay = .74f;
        var felt = s.Floor("Felt", new(0, 0, .06f), 5.2f, new(.03f, .02f, .05f), Veil, .62f);
        felt.Look.Blend = SketchBlend.Alpha;
        for (int i = 0; i < 2; i++)
        {
            int side = i * 2 - 1;
            var end = new Vector3(.14f * side, .86f * side, rest);
            var hub = Die(s, i == 0 ? "A" : "B", end, size, 24 + 104 * i);
            // Drop in over the target, skip once and come to rest on the one.
            var start = new Vector3(0, .12f * side, 1.7f);
            var skip = Vector3.Lerp(start, end, .58f) with { Z = rest };
            for (int k = 0; k <= 8; k++)
            {
                float t = k / 8f;
                hub.Motion.Path.Add(Vector3.Lerp(start, skip, t) with { Z = rest + (start.Z - rest) * (1 - t * t) });
            }
            for (int k = 1; k <= 8; k++)
            {
                float t = k / 8f;
                hub.Motion.Path.Add(Vector3.Lerp(skip, end, t) + Up * (4 * t * (1 - t) * .4f));
            }
            hub.Motion.StartAt = .03f * i;
            hub.Motion.Duration = .5f;
            hub.Motion.SwingDegrees = side * 720;
            var top = end + Up * (size * .5f + .14f);
            Brief(s.Light($"Ace flare {i}", top, 2.3f, Ace, Starburst, 1), .52f + .05f * i, .5f, .3f);
            Late(s.Light($"Ace {i}", top, .9f, Ace, Spark, .9f), .52f + .05f * i);
        }
        Brief(s.Floor("Table ring", new(0, 0, .1f), 6.2f, main, Wave, .9f), pay, .62f, .12f);
        var burst = Brief(s.Light("Payout", new(0, 0, .5f), 4.6f, light, Starburst, 1), pay - .03f, .42f, .25f);
        burst.Extras.Sparks.Preset = SketchSparkPreset.Sparkle;
        burst.Extras.Sparks.Colour = gold;
        burst.Extras.Sparks.Rate = 46;
        burst.Extras.Sparks.Speed = 2.6f;
        burst.Extras.Sparks.Size = 1.6f;
        Brief(s.Streak("Windfall", new(0, 0, .1f), new(0, 0, 4.6f), 1.5f, gold, .8f), pay - .02f, .5f, .4f);
        for (int i = 0; i < 26; i++)
        {
            float a = 2.399963f * i, reach = 1.3f + .5f * (i % 4), height = 1.7f + .5f * (i % 5);
            var coin = s.Add($"Coin {i}", Cylinder, default, .5f, .07f, gold, Mint, new(0, 0, i * 47));
            coin.Shape.Segments = 14;
            Arc(coin, new(0, 0, .35f), new(reach * Cos(a), reach * Sin(a), .07f), height);
            Brief(coin, pay + .017f * (i % 9), .62f + .06f * (i % 4));
            coin.Motion.FadeOut = .07f;
            coin.Motion.SwingDegrees = (i % 2 == 0 ? 1 : -1) * (760 + 90 * (i % 3));
            if (i % 3 != 0) continue;
            var glint = s.Light($"Glint {i}", default, .75f, light, Starburst, .95f);
            glint.Motion = coin.Motion.Clone();
            glint.Place.Origin = coin.Place.Origin;
            glint.Motion.SwingDegrees = 0;
            glint.Motion.FlashEvery = .11f;
            glint.Motion.FlashOn = .05f;
        }
        s.Hold(2.05f);
        return s.Doc;
    }

    // ── Bloodhorn ────────────────────────────────────────────────────────────

    // Modelled with the hooves 0.38 yd under the flight line, where Surf and Gallop run.
    private static void AurochsFlight(Sculpt s, StudioPlan plan, Vector3 main, Vector3 light)
    {
        static Vector3 P(float x, float y, float z) => new(x, y, z - .38f);
        var hide = new Vector3(.4f, .15f, .11f);
        var soot = new Vector3(.1f, .07f, .07f);
        var brass = new Vector3(1, .76f, .28f);
        var stride = s.Hub("Stride", P(0, 0, 1));
        for (int k = 0; k <= 32; k++)
        {
            float beat = 2 * Tau * k / 32;
            stride.Motion.Path.Add(stride.Place.Origin + new Vector3(.05f * Cos(beat), 0, .1f * Sin(beat)));
        }
        SketchPiece Ride(SketchPiece p) => On(p, stride);

        Ride(s.Ovoid("Barrel", P(-.35f, 0, 1.05f), Vector3.UnitX, 1.25f, 2.3f, hide, Plasma));
        Ride(s.Ovoid("Hump", P(.45f, 0, 1.44f), new(.3f, 0, 1), 1.12f, 1.2f, hide, Plasma));
        Ride(s.Ovoid("Brisket", P(.58f, 0, .95f), Up, 1.08f, 1.14f, hide, Plasma));
        Ride(s.Ovoid("Haunch", P(-1.25f, 0, 1.1f), Up, 1.04f, 1.12f, hide, Plasma));
        Ride(s.Ovoid("Furnace", P(-.35f, 0, 1.05f), Vector3.UnitX, 1.31f, 2.37f, main, Plasma, .44f))
            .Look.UvScroll = new(.34f, .12f);
        Ride(s.Ovoid("Banked coals", P(.45f, 0, 1.44f), new(.3f, 0, 1), 1.18f, 1.26f, light, Plasma, .3f))
            .Look.UvScroll = new(-.21f, .16f);
        Ride(s.Limb("Neck", P(.72f, 0, 1.32f), P(1.3f, 0, 1.03f), .74f, hide, Plasma));
        Ride(s.Ovoid("Skull", P(1.47f, 0, .99f), new(.8f, 0, -.6f), .64f, .92f, hide, Plasma));
        Ride(s.Limb("Muzzle", P(1.62f, 0, .87f), P(2.02f, 0, .56f), .45f, hide, Plasma));
        Ride(s.Ovoid("Nose", P(2.03f, 0, .54f), Up, .42f, .4f, soot, Runestone));
        var ring = Ride(s.Add("Nose ring", Torus, P(2.1f, 0, .4f), .3f, .3f, brass, Runestone, new(0, 90, 0)));
        ring.Shape.Thickness = .19f;
        ring.Shape.Segments = 14;
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3[] horn = [P(1.4f, side * .27f, 1.22f), P(1.5f, side * .72f, 1.39f),
                P(1.82f, side * .98f, 1.63f), P(2.34f, side * .9f, 1.8f)];
            for (int j = 1; j < horn.Length; j++)
                Ride(s.Limb($"Horn {side}/{j}", horn[j - 1], horn[j], .3f - .055f * j, Bone, Ivory,
                    kind: j == 3 ? Cone : Cylinder));
            Ride(s.Limb($"Hot tip {side}", horn[2], horn[3], .2f, light, Plasma, .72f, Cone));
            Ride(s.Light($"Horn light {side}", horn[3], .7f, light, Starburst, .95f));
            var eye = P(1.7f, side * .31f, 1.1f);
            Ride(s.Light($"Eye {side}", eye, .5f, light, Spark, 1));
            // Painted wakes. A ribbon on a rider inherits every loop of its carriers.
            if (plan.Trail)
            {
                Ride(s.Streak($"Horn wake {side}", horn[3] - new Vector3(1.9f * plan.Wake, 0, -.06f), horn[3], .36f, main, .8f));
                Ride(s.Streak($"Eye fire {side}", eye - new Vector3(.95f * plan.Wake, 0, -.14f), eye, .24f, light, .85f));
            }
            Ride(s.Light($"Nostril {side}", P(2.14f, side * .12f, .53f), .36f, light, Spark, .9f));
            Ride(s.Streak($"Flank fire {side}", P(-1.9f, side * .34f, 1.45f), P(.8f, side * .3f, 1.72f), .56f,
                side < 0 ? main : light, .7f));
            // The legs keep their pose and ride two out-of-phase loops, lifting on the reach.
            for (int pair = 0; pair < 2; pair++)
            {
                var hip = P(pair == 0 ? .78f : -1.22f, side * .4f, pair == 0 ? 1 : 1.05f);
                var leg = On(s.Hub($"Gait {side}/{pair}", hip), stride);
                float phase = pair * PI + (side > 0 ? .7f : 0);
                for (int k = 0; k <= 32; k++)
                {
                    float beat = 2 * Tau * k / 32 + phase;
                    leg.Motion.Path.Add(hip + new Vector3(.42f * Cos(beat), 0, .24f * Max(0, -Sin(beat))));
                }
                var knee = hip + new Vector3(.1f, 0, -.52f);
                On(s.Limb($"Thigh {side}/{pair}", hip, knee, .4f, hide, Plasma), leg);
                On(s.Limb($"Shank {side}/{pair}", knee, hip + new Vector3(0, 0, -.9f), .2f, hide, Plasma), leg);
                On(s.Add($"Hoof {side}/{pair}", BevelBlock, hip + new Vector3(.05f, 0, -.96f), .3f, .17f,
                    soot, Runestone), leg);
            }
        }
        Ride(s.Streak("Mane", P(-2.3f, 0, 1.78f), P(1.05f, 0, 2), .74f, main, .86f));
        Ride(s.Limb("Tail", P(-1.72f, 0, 1.32f), P(-2.2f, 0, 1.76f), .13f, hide, Plasma));
        Ride(s.Limb("Tail end", P(-2.2f, 0, 1.76f), P(-2.58f, 0, 1.6f), .1f, hide, Plasma));
        Ride(s.Streak("Tuft", P(-3.5f, 0, 1.46f), P(-2.5f, 0, 1.62f), .5f, light, .82f));
        if (plan.Path is not (SpellFlightPath.Surf or SpellFlightPath.Gallop)) return;
        // Ground dressing belongs to a run along the floor.
        var shadow = s.Floor("Shadow", P(-.2f, 0, .04f), 3.5f, new(.03f, .012f, .02f), Veil, .58f);
        shadow.Look.Blend = SketchBlend.Alpha;
        var heat = s.Floor("Scorched track", P(-.6f, 0, .06f), 3.3f, main, Wave, .46f);
        heat.Extras.Sparks.Preset = SketchSparkPreset.Embers;
        heat.Extras.Sparks.Colour = light;
        heat.Extras.Sparks.Rate = 30;
        heat.Extras.Sparks.Speed = 1.4f;
        heat.Extras.Sparks.Size = 1.5f;
        for (int i = 0; i < 3; i++)
        {
            var dust = s.Light($"Hoof dust {i}", P(-1.3f - .75f * i, i == 1 ? .3f : -.26f, .3f + .12f * i),
                1.3f + .4f * i, Vector3.Lerp(main, new(.6f, .5f, .42f), .7f), Smoke, .5f);
            dust.Motion.FlashEvery = .25f;
            dust.Motion.FlashOn = .15f;
            dust.Motion.StartAt = .08f * i;
            dust.Motion.Duration = 1 - dust.Motion.StartAt;
        }
    }

    private static SketchDoc Gore(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var ridge = new Vector3(.42f, .31f, .22f);
        var scorch = s.Floor("Scorch", new(0, 0, .06f), 6.4f, new(.035f, .012f, .03f), Veil, .9f);
        scorch.Look.Blend = SketchBlend.Alpha;
        Late(s.Floor("Broken ground", new(0, 0, .1f), 6.3f, main, Fracture, .95f), 0).Motion.FadeIn = .06f;
        Brief(s.Floor("Magma", new(0, 0, .11f), 6.3f, light, Fracture, 1), 0, .6f);
        Brief(s.Floor("Shock", new(0, 0, .16f), 8.2f, main, Wave, .95f), 0, .62f, .1f);
        Brief(s.Floor("Aftershock", new(0, 0, .2f), 6.6f, light, Wave, .8f), .12f, .6f, .1f);
        Brief(s.Light("Impact", new(0, 0, .7f), 5.2f, light, Starburst, 1), 0, .34f, .3f);
        for (int side = -1; side <= 1; side += 2)
        {
            var root = new Vector3(0, side * 1.12f, 0);
            var hub = s.Hub($"Horn {side}", root);
            Vector3[] horn = [new(0, side * 1.12f, -.25f), new(.08f, side * 1.58f, 1.05f),
                new(.25f, side * 1.5f, 2.2f), new(.55f, side * 1.02f, 3.1f), new(.98f, side * .4f, 3.62f)];
            // Thrust up from below while the pair rocks forward. The riders share one carrier.
            hub.Motion.Path.AddRange([root - Up * 3.9f - Vector3.UnitX * .5f, root]);
            hub.Motion.Duration = .17f;
            hub.Motion.SwingDegrees = 16;
            for (int j = 1; j < horn.Length; j++)
            {
                float width = .7f - .11f * j;
                On(s.Limb($"Horn {side}/{j}", horn[j - 1], horn[j], width, Bone, Ivory,
                    kind: j == 4 ? Cone : Cylinder), hub);
                if (j == 4) continue;
                On(s.Ovoid($"Knuckle {side}/{j}", horn[j], Up, width - .06f, width - .06f, Bone, Ivory), hub);
                // Growth rings across the horn.
                var band = On(s.Add($"Ridge {side}/{j}", Torus, Vector3.Lerp(horn[j - 1], horn[j], .55f), width + .06f,
                    width + .06f, ridge, Runestone, Aim(horn[j] - horn[j - 1])), hub);
                band.Shape.Thickness = .2f;
                band.Shape.Segments = 14;
            }
            var mound = s.Add($"Mound {side}", Cone, new(0, side * 1.2f, .22f), 1.7f, .7f, main * .45f, Plasma);
            mound.Shape.Segments = 7;
            Sprout(mound, 0, .14f, .3f);
            On(s.Limb($"Hot tip {side}", horn[3], horn[4], .31f, light, Plasma, .75f, Cone), hub);
            On(s.Light($"Point {side}", horn[4], 1.5f, light, Starburst, 1), hub);
            Brief(s.Streak($"Rip {side}", new(.2f, side * 1.3f, .1f), new(.8f, side * .7f, 4.4f), 1.3f,
                side < 0 ? main : light, .9f), .02f, .4f, .5f);
        }
        for (int i = 0; i < 10; i++)
        {
            float a = i * 2.4f, reach = 1.5f + .5f * (i % 3);
            var rock = s.Add($"Clod {i}", Cone, default, .22f + .07f * (i % 4), .5f + .2f * (i % 3),
                main * .55f, Plasma, new(i * 15, 30, i * 137));
            rock.Shape.Segments = 6;
            var start = new Vector3(.6f * Cos(a), .6f * Sin(a), .1f);
            Arc(rock, start, start + reach * new Vector3(Cos(a), Sin(a), 0), .7f + .3f * (i % 4), 8);
            Brief(rock, .03f * (i % 4), .52f + .08f * (i % 4));
            rock.Motion.SwingDegrees = 230;
        }
        for (int i = 0; i < 6; i++)
        {
            float a = Tau * i / 6 + .4f;
            var dust = s.Light($"Dust {i}", new(1.9f * Cos(a), 1.9f * Sin(a), .5f), 2.5f,
                Vector3.Lerp(main, new(.62f, .52f, .45f), .72f), Smoke, .55f);
            Brief(dust, .04f * i, 1.1f, .5f);
            dust.Motion.Direction = SketchDirection.Up;
            dust.Motion.Distance = 1.3f;
        }
        s.Hold(1.75f);
        return s.Doc;
    }

    // ── Bastion ──────────────────────────────────────────────────────────────

    private static SketchDoc Rampart(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var stone = Vector3.Lerp(new(.66f, .64f, .6f), main, .1f);
        var slate = Vector3.Lerp(main, new(.1f, .12f, .2f), .5f);
        var iron = new Vector3(.24f, .26f, .32f);
        var dustTint = Vector3.Lerp(main, new(.62f, .58f, .52f), .8f);
        const float ring = 2.4f, drop = .66f;
        Late(s.Floor("Ward seal", new(0, 0, .08f), 7, main, Sundial, .8f), 0).Motion.SwingDegrees = 40;
        Brief(s.Floor("Footing", new(0, 0, .1f), 7, main, Fracture, .9f), 0, 1, .6f);
        for (int i = 0; i < 8; i++)
        {
            float a = Tau * i / 8, b = a + Tau / 16;
            var low = s.Add($"Footing stone {i}", BevelBlock, new(ring * Cos(a), ring * Sin(a), .43f),
                1.9f, .86f, stone, Runestone, new(0, 0, a * 180 / PI + 90));
            Arrive(low, -Up * 1.5f, .02f * i, .2f);
            var high = s.Add($"Wall stone {i}", BevelBlock, new(ring * Cos(b), ring * Sin(b), 1.26f),
                1.9f, .82f, stone * .93f, Runestone, new(0, 0, b * 180 / PI + 90));
            Arrive(high, -Up * 2.3f, .1f + .02f * i, .2f);
            var dust = s.Light($"Dust {i}", new((ring + .4f) * Cos(a), (ring + .4f) * Sin(a), .4f), 2, dustTint, Smoke, .5f);
            Brief(dust, .02f * i, .9f, .5f);
            dust.Motion.Direction = SketchDirection.Up;
            dust.Motion.Distance = .9f;
        }
        for (int i = 0; i < 16; i++)
        {
            float a = Tau * (i + .5f) / 16;
            var merlon = s.Add($"Merlon {i}", BevelBlock, new(ring * Cos(a), ring * Sin(a), 1.9f),
                .5f, .5f, stone, Runestone, new(0, 0, a * 180 / PI + 90));
            Arrive(merlon, -Up * 2.9f, .2f + .012f * i, .19f);
        }
        for (int k = 0; k < 4; k++)
        {
            float a = Tau * (k + .5f) / 4, start = .3f + .05f * k;
            var radial = new Vector3(Cos(a), Sin(a), 0);
            var foot = radial * (ring + .18f);
            var hub = s.Hub($"Tower {k}", foot);
            Arrive(hub, -Up * 3.6f, start, .26f);
            var shaft = On(s.Add($"Tower shaft {k}", Cylinder, foot + Up * 1.6f, 1.3f, 3.2f, stone * 1.04f, Masonry,
                new(0, 0, a * 180 / PI)), hub);
            shaft.Shape.Segments = 18;
            var crown = On(s.Add($"Parapet {k}", Torus, foot + Up * 3.2f, 1.48f, 1.48f, stone, Runestone), hub);
            crown.Shape.Thickness = .13f;
            crown.Shape.Segments = 18;
            var roof = On(s.Add($"Roof {k}", Cone, foot + Up * 3.84f, 1.66f, 1.28f, slate, Runestone), hub);
            roof.Shape.Segments = 8;
            On(s.Ovoid($"Finial {k}", foot + Up * 4.52f, Up, .22f, .3f, light, Runestone), hub);
            var pole = foot + Up * 4.5f;
            On(s.Limb($"Staff {k}", pole, pole + Up * .95f, .045f, iron, Runestone), hub);
            var pennant = On(s.Add($"Pennant {k}", Rect, pole + Up * .68f, .78f, .46f, main, SketchSurface.Silk,
                new(0, 0, a * 180 / PI + 90)), hub);
            pennant.Place.Offset = new(.4f, 0, 0);
            pennant.Look.Alpha = .95f;
            pennant.Motion.JitterDegrees = 9;
            pennant.Motion.JitterRate = 5;
            pennant.Motion.JitterSmooth = true;
            pennant.Motion.JitterSeed = k;
            // Lit once the tower stands: one window out, one in, and a beacon.
            Late(s.Light($"Window {k}", foot + radial * .68f + Up * 2.25f, .62f, light, Spark, 1), start + .34f);
            Late(s.Light($"Loophole {k}", foot - radial * .68f + Up * 1.5f, .52f, light, Spark, .95f), start + .4f);
            Sprout(s.Light($"Beacon {k}", foot + Up * 4.56f, 1.7f, light, Starburst, .9f), .98f + .05f * k, .2f, .2f);
        }
        // The portcullis falls as one piece and bites the ground.
        var gate = s.Hub("Portcullis", default);
        gate.Motion.Path.AddRange([Up * 5.6f, default]);
        gate.Motion.StartAt = drop;
        gate.Motion.Duration = .19f;
        for (int j = 0; j < 12; j++)
        {
            float a = Tau * j / 12;
            var bar = On(s.Add($"Bar {j}", Cylinder, new(1.3f * Cos(a), 1.3f * Sin(a), 1.55f), .11f, 3.1f, iron, Runestone), gate);
            bar.Shape.Segments = 8;
            On(s.Add($"Spike {j}", Cone, new(1.3f * Cos(a), 1.3f * Sin(a), 3.24f), .2f, .34f, light, Runestone), gate)
                .Shape.Segments = 6;
        }
        for (int j = 0; j < 3; j++)
        {
            var band = On(s.Add($"Band {j}", Torus, new(0, 0, .75f + j * .95f), 2.6f, 2.6f,
                j == 1 ? light : iron, Runestone, glow: j == 1 ? .9f : null), gate);
            band.Shape.Thickness = j == 1 ? .02f : .034f;
            band.Shape.Segments = 36;
        }
        float clang = drop + .19f;
        Brief(s.Floor("Clang", new(0, 0, .14f), 7.4f, light, Wave, .95f), clang, .55f, .15f);
        var sparks = Brief(s.Light("Strike", new(0, 0, .3f), 3.8f, light, Starburst, 1), clang, .3f, .4f);
        sparks.Extras.Sparks.Preset = SketchSparkPreset.Flare;
        sparks.Extras.Sparks.Colour = light;
        sparks.Extras.Sparks.Rate = 40;
        sparks.Extras.Sparks.Speed = 2.4f;
        s.Hold(2.35f);
        return s.Doc;
    }

    // ── Heartwood ────────────────────────────────────────────────────────────

    private static SketchDoc Bower(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var bark = new Vector3(1, .82f, .56f);
        var leafA = Vector3.Lerp(main, new(.1f, .5f, .14f), .45f);
        var leafB = Vector3.Lerp(light, new(.45f, .8f, .2f), .4f);
        var petal = new Vector3(1, .7f, .84f);
        var crown = new Vector3(0, 0, 3.5f);
        Sprout(s.Floor("Moss", new(0, 0, .06f), 5, main, Wave, .55f), 0, .5f, .2f);
        static Vector3 Trunk(int k, float t)
        {
            float theta = k * Tau / 3 + 1.7f * t;
            float r = 1.32f * Pow(Max(0, Cos(t * PI / 2)), .6f);
            return new(r * Cos(theta), r * Sin(theta), 3.5f * Sin(t * PI / 2));
        }
        // Each sapling grows a joint at a time from its own base. A lit vine
        // winds up it a beat behind, so the trunks read against any ground.
        for (int k = 0; k < 3; k++)
        {
            for (int j = 0; j < 8; j++)
            {
                float t = j / 8f, start = .06f * j + .03f * k;
                var a = Trunk(k, t) - Up * (j == 0 ? .2f : 0);
                var limb = s.Limb($"Sapling {k}/{j}", a, Trunk(k, t + .125f), .64f - .4f * t, bark, Bark);
                limb.Shape.Segments = 10;
                Sprout(limb, start, .17f);
                if (j % 2 != 0) continue;
                var vine = s.Limb($"Vine {k}/{j}", a, Trunk(k, t + .25f), .78f - .42f * t, light, Helix, .85f);
                vine.Shape.Segments = 12;
                vine.Look.UvScroll = new(.5f, 0);
                Sprout(vine, start + .1f, .26f);
            }
            var foot = Trunk(k, 0);
            var radial = Vector3.Normalize(foot);
            for (int side = -1; side <= 1; side += 2)
            {
                var toe = foot + (radial + side * .7f * new Vector3(-radial.Y, radial.X, 0)) * .85f;
                Sprout(s.Limb($"Root {k}/{side}", foot + Up * .12f, toe with { Z = -.04f }, .26f, bark, Bark,
                    kind: Cone), .02f * k, .2f);
            }
        }
        var heart = Sprout(s.Light("Canopy light", crown, 3.4f, main, Smoke, .34f), .62f, .4f, .2f);
        heart.Extras.Sparks.Preset = SketchSparkPreset.Motes;
        heart.Extras.Sparks.Colour = light;
        heart.Extras.Sparks.Rate = 26;
        heart.Extras.Sparks.Speed = .9f;
        for (int i = 0; i < 7; i++)
        {
            float a = i * Tau / 7 + .2f, grow = .56f + .025f * i;
            var end = new Vector3(1.8f * Cos(a), 1.8f * Sin(a), 3.55f + .5f * Sin(i * 2.1f));
            Sprout(s.Limb($"Bough {i}", crown, end, .17f, bark, Bark, kind: Cone), grow, .2f);
            // Four leaves a bough, the last one lit, in two greens.
            for (int j = 0; j < 4; j++)
            {
                var at = Vector3.Lerp(crown, end, .4f + .2f * j) + Up * (.08f * j);
                var leaf = s.Add($"Leaf {i}/{j}", Rect, at, .5f, .82f, (i + j) % 2 == 0 ? leafA : leafB, Leaf,
                    new(30 + 24 * j, i * 37 + j * 80, a * 180 / PI + 70 * j - 90), j == 3 ? .85f : null);
                leaf.Place.Offset = new(0, 0, .36f);
                Sprout(leaf, grow + .14f + .045f * j, .28f, .12f);
                leaf.Motion.SwingDegrees = (j % 2 == 0 ? 1 : -1) * 38;
            }
            Sprout(s.Light($"Blossom {i}", end + Up * .16f, 1.05f, petal, Starburst, .95f), 1.02f + .045f * i, .2f, .15f);
        }
        // A tuft over the meeting point closes the dome.
        for (int i = 0; i < 8; i++)
        {
            float a = i * 2.4f;
            var at = crown + new Vector3(.55f * Cos(a), .55f * Sin(a), .22f + .08f * (i % 3));
            var leaf = s.Add($"Crown leaf {i}", Rect, at, .46f, .76f, i % 2 == 0 ? leafB : leafA, Leaf,
                new(52 - 9 * (i % 3), i * 51, a * 180 / PI));
            leaf.Place.Offset = new(0, 0, .3f);
            Sprout(leaf, .7f + .03f * i, .26f, .12f);
        }
        for (int i = 0; i < 10; i++)
        {
            float a = i * 2.4f, fall = 1.1f + .07f * (i % 5);
            var flake = s.Add($"Petal {i}", Rect, default, .3f, .44f, petal, Leaf, new(40, i * 31, i * 47));
            for (int k = 0; k <= 14; k++)
            {
                float t = k / 14f, r = 1.5f + .5f * t + .25f * Sin(6 * t + i);
                flake.Motion.Path.Add(new(r * Cos(a + 1.3f * t), r * Sin(a + 1.3f * t), 3.6f - 3.5f * t));
            }
            flake.Place.Origin = flake.Motion.Path[0];
            Brief(flake, 1.2f + .055f * i, fall);
            flake.Motion.FadeOut = .2f;
            flake.Motion.SwingDegrees = (i % 2 == 0 ? 1 : -1) * 520;
        }
        // Dew falls from the canopy onto the ally. One soft flash where it lands.
        for (int i = 0; i < 5; i++)
        {
            float a = i * Tau / 5;
            var drop = s.Ovoid($"Dew {i}", new(.5f * Cos(a), .5f * Sin(a), 3.2f), Up, .17f, .32f, light, Plasma, 1);
            drop.Motion.Path.AddRange([drop.Place.Origin, new(.12f * Cos(a), .12f * Sin(a), 1.15f)]);
            Brief(drop, 1.12f + .11f * i, .42f);
            drop.Motion.FadeOut = .08f;
            drop.Extras.Trail.Preset = SketchTrailPreset.SoftWide;
            drop.Extras.Trail.Colour = main;
            drop.Extras.Trail.Length = .24f;
        }
        Brief(s.Light("Mend", new(0, 0, 1.15f), 2.9f, light, Starburst, .9f), 1.5f, .7f, .3f);
        for (int i = 0; i < 8; i++)
        {
            float a = Tau * (i + .5f) / 8;
            var fern = s.Add($"Fern {i}", Rect, new(1.9f * Cos(a), 1.9f * Sin(a), .02f), .5f, .9f,
                i % 2 == 0 ? leafA : leafB, Leaf, new(24, 0, a * 180 / PI + 90));
            fern.Place.Offset = new(0, 0, .42f);
            Sprout(fern, .1f + .03f * i, .3f, .1f);
        }
        s.Hold(2.75f);
        return s.Doc;
    }

    // ── Wellspring ───────────────────────────────────────────────────────────

    // Front right of the caster: clear of the body and of the line to the target.
    private static readonly Vector3 TotemFoot = new(1.3f, -1.4f, 0);
    private const float TotemDepth = 4.7f, WingFold = 78;

    // Three carved logs on a stump, bound with rope, under a thunderbird's beak and crest.
    // The wings are carved boards on their own carriers. All of it is timber: the palette
    // only lights the eyes. Everything rides one carrier, so the pole moves as a whole.
    private static (SketchPiece Pole, SketchPiece[] Fold, SketchPiece[] Wing) TotemPole(Sculpt s, StudioPlan plan, float litAt)
    {
        var (_, _, light) = SpellStudioLaw.Colours[plan.Palette];
        var pine = new Vector3(1, .76f, .46f);
        var cedar = new Vector3(.86f, .44f, .24f);
        var walnut = new Vector3(.52f, .33f, .2f);
        var hemp = new Vector3(.86f, .74f, .5f);
        var ochre = new Vector3(1, .7f, .24f);
        var foot = TotemFoot;
        var pole = s.Hub("Pole", foot);
        SketchPiece Ride(SketchPiece p) => On(p, pole);
        var stump = Ride(s.Add("Stump", Cylinder, foot + Up * .17f, 1.5f, .34f, walnut, Bark));
        stump.Shape.Segments = 16;
        for (int i = 0; i < 5; i++)
        {
            float a = Tau * i / 5 + .3f;
            var root = Ride(s.Limb($"Root {i}", foot + new Vector3(.55f * Cos(a), .55f * Sin(a), .22f),
                foot + new Vector3(1.15f * Cos(a), 1.15f * Sin(a), .02f), .34f, walnut, Bark, kind: Cone));
            root.Shape.Segments = 7;
        }
        (float Diameter, float Height, float Base, Vector3 Tint)[] logs =
        [
            (1.14f, 1.16f, .32f, cedar),
            (1.02f, 1.06f, 1.54f, pine),
            (.92f, 1.02f, 2.66f, cedar)
        ];
        for (int i = 0; i < logs.Length; i++)
        {
            var (diameter, height, bottom, tint) = logs[i];
            var centre = foot + Up * (bottom + height * .5f);
            var log = Ride(s.Add($"Carved log {i}", Cylinder, centre, diameter, height, tint, Carving));
            log.Shape.Segments = 24;
            // Two turns of rope where one log sits on the next.
            for (int k = 0; k < 2; k++)
            {
                var rope = Ride(s.Add($"Binding {i}/{k}", Torus, foot + Up * (bottom + height - .03f + .09f * k),
                    diameter + .04f, diameter + .04f, hemp, Bark));
                rope.Shape.Thickness = .075f;
                rope.Shape.Segments = 20;
            }
            // The carving puts its eyes 39 degrees either side of both faces.
            for (int face = -1; face <= 1; face += 2)
            for (int side = -1; side <= 1; side += 2)
            {
                float a = side * .68f;
                var at = centre + new Vector3(face * Cos(a), Sin(a), 0) * (diameter * .5f + .09f) + Up * (height * .13f);
                var eye = Ride(s.Light($"Eye {i}/{face}/{side}", at, .3f, light, Spark, 1));
                eye.Motion.StartAt = litAt + .08f * i * (litAt > 0 ? 1 : 0);
            }
            for (int face = -1; face <= 1; face += 2)
            {
                // A bear's muzzle, a wolf's snout and the thunderbird's hooked beak.
                var from = centre + new Vector3(face * diameter * .4f, 0, -.04f);
                if (i == 0)
                {
                    Ride(s.Ovoid($"Muzzle {face}", from + new Vector3(face * .1f, 0, -.08f), Vector3.UnitX, .46f, .5f, walnut, Bark));
                    continue;
                }
                var tip = centre + new Vector3(face * (diameter * .5f + (i == 2 ? .66f : .42f)), 0, i == 2 ? -.26f : -.08f);
                var beak = Ride(s.Limb(i == 2 ? $"Beak {face}" : $"Snout {face}", from, tip, i == 2 ? .38f : .44f,
                    i == 2 ? ochre : walnut, Bark, kind: Cone));
                beak.Shape.Segments = 8;
            }
        }
        var top = foot + Up * 3.72f;
        for (int i = -1; i <= 1; i++)
        {
            var plume = Ride(s.Limb($"Crest {i}", top + new Vector3(0, i * .2f, 0), top + new Vector3(0, i * .5f, .78f - .14f * Abs(i)),
                .26f, i == 0 ? ochre : cedar, Bark, kind: Cone));
            plume.Shape.Segments = 6;
        }
        var folds = new SketchPiece[2];
        var wings = new SketchPiece[2];
        for (int w = 0; w < 2; w++)
        {
            int side = w * 2 - 1;
            var shoulder = foot + new Vector3(0, side * .4f, 3.34f);
            // The outer carrier holds the fold. The inner one turns about the same
            // point, so a full turn of it lands exactly on the spread pose below.
            var fold = folds[w] = Ride(s.Hub($"Wing fold {side}", shoulder));
            var wing = wings[w] = On(s.Hub($"Wing {side}", shoulder), fold);
            wing.Motion.SpinAboutForward = true;
            var tip = shoulder + new Vector3(-.06f, side * 1.8f, .46f);
            On(s.Limb($"Wing spar {side}", shoulder, tip, .26f, walnut, Bark, kind: Cone), wing).Shape.Segments = 8;
            // Carved boards hang from the spar, shorter toward the tip. A masked quad
            // draws 1.67 times its nominal size, and each board hangs from its upper end.
            for (int j = 0; j < 5; j++)
            {
                float t = (j + .55f) / 5.2f, length = .98f - .1f * j;
                var board = On(s.Add($"Wing board {side}/{j}", Rect, Vector3.Lerp(shoulder, tip, t) - Up * .04f, .36f, length,
                    j % 2 == 0 ? pine : cedar, Plank, new(0, 0, 90)), wing);
                board.Place.Offset = new(0, 0, -length * .78f);
                board.Look.Blend = SketchBlend.Solid;
            }
        }
        return (pole, folds, wings);
    }

    private static SketchDoc TotemGather(StudioPlan plan)
    {
        var s = new Sculpt("precast");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        float seconds = plan.CastMs / 1000f;
        var foot = TotemFoot;
        var pool = s.Floor("Spring", foot + Up * .07f, 3.8f, main, Wave, .7f);
        pool.Motion.SpinDegreesPerSecond = 110;
        pool.Extras.Sparks.Preset = SketchSparkPreset.Sparkle;
        pool.Extras.Sparks.Colour = light;
        pool.Extras.Sparks.Rate = 22;
        pool.Extras.Sparks.Speed = 1.2f;
        Brief(s.Floor("Broken earth", foot + Up * .09f, 3.9f, Vector3.Lerp(main, new(.5f, .4f, .3f), .6f), Fracture, .9f),
            0, seconds * .75f, .5f);
        for (int i = 0; i < 4; i++)
        {
            float a = Tau * i / 4 + .5f;
            var dust = s.Light($"Dust {i}", foot + new Vector3(.9f * Cos(a), .9f * Sin(a), .4f), 1.9f,
                new(.6f, .54f, .46f), Smoke, .5f);
            Brief(dust, seconds * (.04f + .05f * i), seconds * .6f, .5f);
            dust.Motion.Direction = SketchDirection.Up;
            dust.Motion.Distance = 1;
        }
        var (pole, folds, wings) = TotemPole(s, plan, seconds * .7f);
        // The whole pole climbs out of the ground with its wings folded, then opens them.
        pole.Motion.Path.AddRange([foot - Up * TotemDepth, foot]);
        pole.Motion.StartAt = seconds * .05f;
        pole.Motion.Duration = seconds * .58f;
        foreach (var p in s.Doc.Pieces)
            if (p.Place.Parent != null && p.Motion.StartAt < pole.Motion.StartAt) p.Motion.StartAt = pole.Motion.StartAt;
        for (int w = 0; w < 2; w++)
        {
            int side = w * 2 - 1;
            folds[w].Place.Facing = SketchFacing.Custom;
            folds[w].Place.CustomEuler = new(-side * WingFold, 0, 0);
            wings[w].Motion.SwingDegrees = side * WingFold;
            wings[w].Motion.StartAt = seconds * .68f;
            wings[w].Motion.Duration = seconds * .2f;
        }
        TotemWater(s, main, light, seconds * .62f, seconds * .25f);
        s.Hold(seconds * 1.19f);
        ApplyIntensity(s.Doc, plan);
        return s.Doc;
    }

    // A low swirl around the stump. A coil up the whole pole read as machinery.
    private static void TotemWater(Sculpt s, Vector3 main, Vector3 light, float start, float grow)
    {
        for (int i = 0; i < 2; i++)
        {
            var water = s.Add($"Rising water {i}", Cylinder, TotemFoot + Up * .08f, 2.3f - .5f * i, 1.25f - .3f * i,
                i == 0 ? main : light, i == 0 ? Helix : Slipstream, default, i == 0 ? .6f : .45f);
            water.Shape.Segments = SketchSolids.MaxSegments;
            water.Place.Offset = new(0, 0, water.Shape.Height * .5f);
            water.Look.UvScroll = new(i == 0 ? -1.15f : .8f, 0);
            Sprout(water, start + .06f * i, grow, .3f);
        }
    }

    // The cast-stage half of a gather that builds something: it starts on the pose the
    // gather ends on. Null for every other gather, and when a shaped projectile already
    // owns the cast stage's one Sketch.
    public static SketchDoc? Release(StudioPlan plan) => plan.Melee ? MeleeSwing(plan)
        : plan.CastMs <= 0 || plan.CustomFlight ? null : plan.Gather switch
    {
        StudioGather.Totem => TotemRelease(plan),
        StudioGather.Grimoire => GrimoireRelease(plan),
        _ => null
    };

    // The release. It starts on the pose the gather ends on, answers the cast and sinks.
    private static SketchDoc TotemRelease(StudioPlan plan)
    {
        var s = new Sculpt("cast");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var foot = TotemFoot;
        var pool = s.Floor("Spring", foot + Up * .07f, 3.8f, main, Wave, .7f);
        pool.Motion.SpinDegreesPerSecond = 160;
        Brief(s.Floor("Tide ring", foot + Up * .1f, 7, light, Wave, .9f), 0, .6f, .2f);
        var (pole, _, wings) = TotemPole(s, plan, 0);
        pole.Motion.Path.AddRange([foot, foot - Up * TotemDepth]);
        pole.Motion.StartAt = 1.02f;
        pole.Motion.Duration = .44f;
        for (int w = 0; w < 2; w++)
        {
            // A single beat upward as the cast leaves.
            wings[w].Motion.SwingDegrees = (w * 2 - 1) * -17;
            wings[w].Motion.Duration = .16f;
        }
        TotemWater(s, main, light, 0, .12f);
        foreach (var p in s.Doc.Pieces)
            if (p.Name.StartsWith("Rising water", StringComparison.Ordinal))
            {
                p.Motion.GrowFrom = 1;
                Brief(p, 0, 1.1f);
                p.Motion.FadeOut = .3f;
            }
        var beak = foot + new Vector3(1.1f, 0, 2.95f);
        for (int i = 0; i < 3; i++)
            Brief(s.Light($"Gaze {i}", foot + new Vector3(.72f, 0, .95f + 1.13f * i), 1.9f, light, Starburst, 1),
                .04f * i, .42f, .3f);
        // The answer leaves the beak toward the line of the cast.
        for (int i = 0; i < 2; i++)
            Brief(s.Streak($"Tide {i}", beak, beak + new Vector3(7.2f, 1.1f, -.9f), i == 0 ? 1.5f : .7f,
                i == 0 ? main : light, .9f), .03f + .05f * i, .46f, .3f);
        s.Hold(1.5f);
        ApplyIntensity(s.Doc, plan);
        return s.Doc;
    }

    private static SketchDoc Geyser(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        Sprout(s.Floor("Pool", new(0, 0, .07f), 4.8f, main, Wave, .7f), 0, .4f, .25f).Motion.SwingDegrees = 130;
        Brief(s.Floor("Ripple", new(0, 0, .1f), 6.6f, light, Wave, .85f), .05f, .6f, .15f);
        Brief(s.Floor("Second ripple", new(0, 0, .12f), 7.6f, main, Wave, .7f), .3f, .7f, .2f);
        // The carrier grows from the base, so the column climbs past the ally.
        var fountain = Sprout(s.Hub("Fountain", new(0, 0, .1f)), 0, .3f, .12f);
        for (int i = 0; i < 2; i++)
        {
            var column = s.Add($"Column {i}", Cylinder, new(0, 0, .1f), 1.9f - .6f * i, 3.7f + .6f * i,
                i == 0 ? main : light, i == 0 ? Slipstream : Helix, default, i == 0 ? 1 : .85f);
            column.Shape.Segments = SketchSolids.MaxSegments;
            column.Place.Offset = new(0, 0, column.Shape.Height * .5f);
            column.Look.UvScroll = new(i == 0 ? -1.3f : 1.1f, 0);
            Brief(column, 0, 1.05f + .1f * i).Place.Parent = fountain.Name;
            column.Motion.FadeOut = .4f;
        }
        // Six jets inside the column give it a bright body from any side.
        for (int i = 0; i < 6; i++)
        {
            float a = Tau * i / 6;
            var foot = new Vector3(.42f * Cos(a), .42f * Sin(a), .1f);
            var jet = s.Streak($"Jet {i}", foot, foot * .6f + Up * (3.6f + .4f * (i % 3)), 1.3f, i % 2 == 0 ? main : light, .8f);
            Brief(jet, .02f * i, .92f).Place.Parent = fountain.Name;
            jet.Motion.FadeOut = .4f;
        }
        Brief(s.Streak("White water", new(0, 0, .1f), new(0, 0, 4.4f), .9f, Vector3.One, .5f), 0, .8f)
            .Place.Parent = fountain.Name;
        for (int i = 0; i < 9; i++)
        {
            float a = Tau * i / 9;
            var tongue = s.Add($"Splash {i}", Rect, new(1.05f * Cos(a), 1.05f * Sin(a), .05f), 1.1f, 2,
                i % 2 == 0 ? main : light, Flame, new(-24, 0, a * 180 / PI + 90), .8f);
            tongue.Place.Offset = new(0, 0, .92f);
            Brief(tongue, .02f * (i % 3), .58f, .2f);
        }
        for (int i = 0; i < 14; i++)
        {
            float a = 2.399963f * i, reach = 1.7f + .3f * (i % 4);
            var drop = s.Ovoid($"Spray {i}", default, Up, .26f, .5f, i % 3 == 0 ? light : main, Plasma, 1);
            Arc(drop, new(.2f * Cos(a), .2f * Sin(a), 3.3f), new(reach * Cos(a), reach * Sin(a), .08f), .8f + .2f * (i % 3));
            Brief(drop, .3f + .022f * i, .72f + .05f * (i % 4));
            drop.Motion.FadeOut = .08f;
            drop.Extras.Trail.Preset = SketchTrailPreset.SoftWide;
            drop.Extras.Trail.Colour = main;
            drop.Extras.Trail.Length = .34f;
            if (i % 4 != 0) continue;
            Brief(s.Floor($"Landing {i}", drop.Motion.Path[^1], 1.5f, light, Wave, .8f),
                drop.Motion.StartAt + drop.Motion.Duration - .05f, .4f, .2f);
        }
        for (int i = 0; i < 3; i++)
        {
            var halo = s.Add($"Rising ring {i}", Torus, new(0, 0, .4f + .9f * i), 2.3f - .3f * i, 2.3f - .3f * i,
                light, Runestone, default, .9f);
            halo.Shape.Thickness = .03f;
            halo.Shape.Segments = 40;
            Brief(halo, .12f * i, .85f, .5f);
            halo.Motion.Direction = SketchDirection.Up;
            halo.Motion.Distance = .6f;
        }
        for (int i = 0; i < 4; i++)
        {
            float a = Tau * i / 4 + .3f;
            var mist = s.Light($"Mist {i}", new(1.5f * Cos(a), 1.5f * Sin(a), .6f), 2.6f, main * .7f, Smoke, .5f);
            Brief(mist, .1f + .05f * i, 1.2f, .5f);
            mist.Motion.Direction = SketchDirection.Up;
            mist.Motion.Distance = .7f;
        }
        var mend = Brief(s.Light("Mend", new(0, 0, 1.2f), 3, light, Starburst, .9f), .9f, .55f, .3f);
        mend.Extras.Sparks.Preset = SketchSparkPreset.Sparkle;
        mend.Extras.Sparks.Colour = light;
        mend.Extras.Sparks.Rate = 30;
        mend.Extras.Sparks.Speed = 1.5f;
        s.Hold(1.8f);
        return s.Doc;
    }
}
