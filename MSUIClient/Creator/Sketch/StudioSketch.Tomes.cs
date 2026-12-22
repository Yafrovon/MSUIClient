using System.Numerics;
using MSUIClient.Engine.UI;
using static MSUIClient.Creator.Sketch.SketchShapeKind;
using static MSUIClient.Creator.Sketch.SketchSurface;
using static System.MathF;

namespace MSUIClient.Creator.Sketch;

// Modelled pieces for the tomes that had little to look at (December 19). They stay
// smaller and shorter than the signatures: a tome is an everyday cast. Visuals only.
//   Daybreak        shards of light fall point first, ring and break
//   Gleam           a spinning star opens above the target and sheds glints
//   Benediction     a ring of candles rises, lights and sends its light inward
//   Kindle          a small fire of crossed logs catches under the target
//   Gale feather    a solid plume turns in flight
//   Stormfront      a thunderhead gathers overhead and strikes down
//   Undertow        dark bubbles boil up out of a whirl and burst
//   Black crescent  a horned moon turns as it flies
//   Blood tithe     drops are drawn up into a red orb that feeds the drain
public static partial class StudioSketch
{
    // A dark cloud, three forks from the sky, a white core and arcs along the ground.
    private static void SkyStrike(Sculpt s, Vector3 main, Vector3 light, float strike, float height)
    {
        for (int i = 0; i < 6; i++)
        {
            float a = Tau * i / 6;
            var cloud = s.Light($"Thunderhead {i}", new(1.5f * Cos(a), 1.5f * Sin(a), height + .3f * (i % 2)), 5.4f,
                new(.3f, .36f, .52f), Smoke, .5f);
            Sprout(cloud, .2f + .04f * i, .4f, .3f);
        }
        for (int k = 0; k < 3; k++)
        {
            var bolt = s.Streak($"Sky bolt {k}", new(.3f * (k - 1), .2f * (1 - k), height + .2f), new(0, 0, .2f),
                k == 0 ? 2.2f : 1.3f, k == 1 ? main : light, 1, Plain);
            bolt.Look.Image = @"Spells\Lightning3.blp";
            Brief(bolt, strike + .03f * k, .4f);
            bolt.Motion.FlashEvery = .09f;
            bolt.Motion.FlashOn = .06f;
            bolt.Motion.JitterDegrees = 3;
            bolt.Motion.JitterSeed = 20 + k;
        }
        Brief(s.Streak("White bolt", new(0, 0, height + .2f), new(0, 0, .2f), .8f, Vector3.One, .9f), strike, .22f);
        Brief(s.Light("Thunderclap", new(0, 0, 1), 7, light, Starburst, 1), strike, .34f, .3f);
        Brief(s.Light("Sheet lightning", new(0, 0, height - .2f), 9, light, Spark, .8f), strike, .25f);
        Brief(s.Floor("Shock", new(0, 0, .14f), 8.6f, light, Wave, .95f), strike, .6f, .1f);
        Brief(s.Floor("Aftershock", new(0, 0, .18f), 7, main, Wave, .8f), strike + .14f, .6f, .1f);
        for (int i = 0; i < 8; i++)
        {
            float a = Tau * i / 8 + .2f;
            var arc = s.Streak($"Ground arc {i}", new(.3f * Cos(a), .3f * Sin(a), .4f),
                new(2.1f * Cos(a), 2.1f * Sin(a), .5f + .5f * (i % 3)), .6f, i % 2 == 0 ? light : main, .9f, Plain);
            arc.Look.Image = @"Spells\Lightning3.blp";
            Brief(arc, strike + .04f * (i % 4), .5f);
            arc.Motion.FlashEvery = .12f;
            arc.Motion.FlashOn = .07f;
            arc.Motion.JitterDegrees = 20;
            arc.Motion.JitterSeed = 40 + i;
        }
    }

    // ── Daybreak ─────────────────────────────────────────────────────────────

    private static SketchDoc Lance(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var glass = Vector3.Lerp(light, Vector3.One, .5f);
        const float shatter = .72f;
        Brief(s.Floor("Daylight", new(0, 0, .08f), 4.4f, main, Sundial, .8f), .1f, 1, .4f).Motion.SwingDegrees = 50;
        // One tall shard and two lesser ones, point down. A faceted blade is pointed at its top.
        (Vector3 Foot, float Length, float Width, float Lean, float Start)[] shards =
        [
            (new(0, 0, .1f), 3.3f, .56f, 0, 0),
            (new(.5f, .45f, .1f), 2, .34f, 14, .06f),
            (new(-.35f, -.6f, .1f), 1.7f, .3f, -17, .1f)
        ];
        for (int i = 0; i < shards.Length; i++)
        {
            var (foot, length, width, lean, start) = shards[i];
            var up = Vector3.Normalize(new Vector3(Sin(lean * PI / 180), .3f * Sin(lean * PI / 90), Cos(lean * PI / 180)));
            var centre = foot + up * (length * .5f);
            // A carrier drops it fast. The shard itself only says how long it stays.
            var fall = Arrive(s.Hub($"Fall {i}", centre), up * 8, start, .11f);
            var shard = On(s.Add($"Shard {i}", FacetedBlade, centre, width, length, glass, Ivory, Aim(-up)), fall);
            Brief(shard, start, shatter - start + .06f).Motion.FadeOut = .08f;
            var shine = On(s.Add($"Shard light {i}", FacetedBlade, centre, width + .08f, length + .06f, main, Plasma, Aim(-up), .55f), fall);
            Brief(shine, start, shatter - start + .06f).Motion.FadeOut = .08f;
            Brief(s.Light($"Strike {i}", foot + Up * .2f, 2.6f - .5f * i, light, Starburst, 1), start + .1f, .3f, .3f);
            for (int k = 0; k < 3 - i; k++)
            {
                // Rings slide down the standing shard.
                var ring = s.Add($"Ring {i}/{k}", Torus, foot + up * (length * .9f), width * 2.4f, width * 2.4f, light,
                    Runestone, Aim(up), .9f);
                ring.Shape.Thickness = .05f;
                ring.Shape.Segments = 24;
                Brief(ring, start + .14f + .12f * k, .4f, .6f);
                ring.Motion.Direction = SketchDirection.Custom;
                ring.Motion.CustomDirection = -up;
                ring.Motion.Distance = length * .8f;
            }
        }
        Brief(s.Floor("Ripple", new(0, 0, .12f), 5.4f, light, Wave, .85f), .1f, .5f, .15f);
        // They break together and the splinters fly.
        Brief(s.Light("Break", new(0, 0, 1.6f), 4.4f, light, Starburst, 1), shatter, .3f, .3f);
        for (int i = 0; i < 12; i++)
        {
            float a = i * 2.4f, reach = 1.3f + .4f * (i % 3);
            var chip = s.Add($"Splinter {i}", FacetedBlade, default, .14f, .5f + .14f * (i % 3), glass, Ivory,
                new(i * 31, 40, i * 137));
            Arc(chip, new(0, 0, .6f + .2f * (i % 5)), new(reach * Cos(a), reach * Sin(a), .08f), .8f + .2f * (i % 3), 8);
            Brief(chip, shatter + .01f * (i % 4), .46f);
            chip.Motion.SwingDegrees = 260;
            chip.Motion.FadeOut = .1f;
        }
        for (int i = 0; i < 8; i++)
        {
            float a = Tau * i / 8;
            Brief(s.Streak($"Ray {i}", new(.2f * Cos(a), .2f * Sin(a), .4f), new(2.3f * Cos(a), 2.3f * Sin(a), .9f), .6f,
                i % 2 == 0 ? light : main, .85f), shatter, .32f, .4f);
        }
        s.Hold(1.3f);
        return s.Doc;
    }

    // ── Gleam ────────────────────────────────────────────────────────────────

    private static SketchDoc Star(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var gilt = Vector3.Lerp(light, Vector3.One, .35f);
        var heart = new Vector3(0, 0, 2.5f);
        const float burst = .62f;
        // Six long points and eight short ones on one turning carrier, which also opens it.
        var hub = s.Hub("Star", heart);
        hub.Motion.SpinDegreesPerSecond = 250;
        Sprout(hub, 0, .28f, .05f);
        On(s.Ovoid("Core", heart, Up, .5f, .5f, gilt, Ivory), hub);
        Vector3[] axes = [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Up, -Up];
        for (int i = 0; i < axes.Length; i++)
        {
            var point = On(s.Limb($"Point {i}", heart + axes[i] * .12f, heart + axes[i] * 1.05f, .3f, gilt, Ivory, kind: Cone), hub);
            point.Shape.Segments = 6;
        }
        for (int i = 0; i < 8; i++)
        {
            var axis = Vector3.Normalize(new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2) * 2 - 1));
            var point = On(s.Limb($"Lesser point {i}", heart + axis * .12f, heart + axis * .62f, .24f, main, Ivory, kind: Cone), hub);
            point.Shape.Segments = 5;
        }
        foreach (var p in s.Doc.Pieces)
            if (p.Place.Parent == hub.Name) Brief(p, 0, burst + .12f).Motion.FadeOut = .1f;
        Brief(s.Light("Radiance", heart, 3.4f, light, Corona, .7f), .05f, burst + .2f, .3f);
        Brief(s.Light("Shine", heart, 5.2f, light, Starburst, 1), burst, .36f, .3f);
        Brief(s.Streak("Falling light", heart, new(0, 0, .3f), 1.2f, light, .8f), burst, .4f, .4f);
        for (int i = 0; i < 12; i++)
        {
            float a = i * 2.4f, reach = 1.4f + .5f * (i % 3);
            var glint = s.Light($"Glint {i}", default, .8f, i % 3 == 0 ? main : light, Starburst, .95f);
            Arc(glint, heart, new(reach * Cos(a), reach * Sin(a), .2f + .4f * (i % 4)), .5f + .2f * (i % 3), 10);
            Brief(glint, burst + .015f * (i % 5), .7f);
            glint.Motion.FlashEvery = .12f;
            glint.Motion.FlashOn = .07f;
        }
        for (int i = 0; i < 3; i++)
        {
            var ring = s.Add($"Ripple {i}", Torus, new(0, 0, .3f + .7f * i), 3 - .5f * i, 3 - .5f * i, i == 1 ? main : light,
                Runestone, default, .9f);
            ring.Shape.Thickness = .03f;
            ring.Shape.Segments = 40;
            Brief(ring, burst + .08f * i, .7f, .4f);
            ring.Motion.Direction = SketchDirection.Up;
            ring.Motion.Distance = .5f;
        }
        s.Hold(1.45f);
        return s.Doc;
    }

    // ── Benediction ──────────────────────────────────────────────────────────

    private static SketchDoc Votive(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var wax = new Vector3(1, .95f, .82f);
        var crown = new Vector3(0, 0, 2.9f);
        const float join = .78f;
        Late(s.Floor("Sanctuary", new(0, 0, .08f), 5.4f, main, Sundial, .7f), .05f).Motion.SwingDegrees = 60;
        // Seven candles rise in turn and light a moment after they stand.
        for (int i = 0; i < 7; i++)
        {
            float a = Tau * i / 7 + .2f, height = 1.3f + .22f * (i % 3), start = .045f * i;
            var foot = new Vector3(1.75f * Cos(a), 1.75f * Sin(a), 0);
            var candle = s.Add($"Candle {i}", Cylinder, foot + Up * (height * .5f), .3f, height, wax, SketchSurface.Bone);
            candle.Shape.Segments = 10;
            Arrive(candle, -Up * (height + .2f), start, .16f);
            var dish = s.Add($"Dish {i}", Cone, foot + Up * .08f, .6f, .16f, main * .7f, Runestone, new(180, 0, 0));
            dish.Shape.Segments = 10;
            Sprout(dish, start, .12f, .3f);
            var wick = foot + Up * (height + .06f);
            var flame = s.Add($"Flame {i}", Rect, wick, .28f, .52f, light, Flame, new(0, 0, a * 180 / PI + 90), .95f);
            flame.Place.Offset = new(0, 0, .3f);
            Sprout(flame, start + .2f, .12f, .2f);
            flame.Motion.JitterDegrees = 7;
            flame.Motion.JitterRate = 7;
            flame.Motion.JitterSmooth = true;
            flame.Motion.JitterSeed = i;
            Late(s.Light($"Candlelight {i}", wick + Up * .3f, .9f, light, Spark, .85f), start + .2f);
            // Then every flame sends a thread to one point above the target.
            Brief(s.Streak($"Thread {i}", wick + Up * .3f, crown, .34f, i % 2 == 0 ? light : main, .8f), join + .02f * i, .5f, .4f);
        }
        var halo = s.Add("Halo", Torus, crown, 1.5f, 1.5f, light, Runestone, default, .95f);
        halo.Shape.Thickness = .05f;
        halo.Shape.Segments = 36;
        Sprout(halo, join + .1f, .2f, .1f).Motion.SwingDegrees = 90;
        Brief(s.Light("Blessing", crown, 3.6f, light, Starburst, 1), join + .16f, .4f, .3f);
        Brief(s.Streak("Descending light", crown, new(0, 0, .3f), 1.5f, light, .8f), join + .2f, .7f, .4f);
        Brief(s.Floor("Answer", new(0, 0, .12f), 6, light, Wave, .8f), join + .26f, .6f, .2f);
        for (int i = 0; i < 6; i++)
        {
            float a = Tau * i / 6;
            var mote = s.Light($"Mote {i}", new(.7f * Cos(a), .7f * Sin(a), .3f), .5f, light, Spark, .9f);
            Brief(mote, join + .3f + .04f * i, .8f);
            mote.Motion.Direction = SketchDirection.Up;
            mote.Motion.Distance = 2.2f;
        }
        s.Hold(1.95f);
        return s.Doc;
    }

    // ── Kindle ───────────────────────────────────────────────────────────────

    private static SketchDoc Bonfire(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var charred = new Vector3(.34f, .2f, .13f);
        var scorch = s.Floor("Scorch", new(0, 0, .06f), 3.8f, new(.04f, .02f, .02f), Veil, .85f);
        scorch.Look.Blend = SketchBlend.Alpha;
        Late(s.Floor("Coals", new(0, 0, .09f), 3, light, Fracture, .95f), 0).Motion.FadeIn = .08f;
        // Four logs leaning into one another, each with a seam of embers.
        var apex = new Vector3(0, 0, 1.15f);
        for (int i = 0; i < 4; i++)
        {
            float a = Tau * i / 4 + .4f;
            var foot = new Vector3(.85f * Cos(a), .85f * Sin(a), .05f);
            var past = apex + (apex - foot) * .28f;
            var log = s.Limb($"Log {i}", foot, past, .26f, charred, Bark);
            log.Shape.Segments = 8;
            Sprout(log, .02f * i, .14f, .2f);
            Sprout(s.Limb($"Ember seam {i}", foot, past, .3f, main, Plasma, .55f), .08f + .02f * i, .14f, .2f)
                .Look.UvScroll = new(0, .5f);
        }
        // Tongues in three heights, swaying, tallest in the middle.
        for (int i = 0; i < 10; i++)
        {
            float a = i * 2.4f, r = i < 3 ? .1f : .45f + .14f * (i % 3), height = i < 3 ? 2.6f - .3f * i : 1.3f + .3f * (i % 3);
            var tongue = s.Add($"Tongue {i}", Rect, new(r * Cos(a), r * Sin(a), .25f), height * .52f, height,
                i % 3 == 0 ? light : main, Flame, new(0, 0, i * 53), .85f);
            tongue.Place.Offset = new(0, 0, height * .78f);
            Sprout(tongue, .1f + .03f * i, .2f, .15f);
            tongue.Motion.JitterDegrees = 6;
            tongue.Motion.JitterRate = 6;
            tongue.Motion.JitterSmooth = true;
            tongue.Motion.JitterSeed = i;
        }
        var heart = Sprout(s.Light("Fire heart", new(0, 0, .9f), 3, light, Corona, .7f), .1f, .25f, .2f);
        heart.Extras.Sparks.Preset = SketchSparkPreset.Embers;
        heart.Extras.Sparks.Colour = light;
        heart.Extras.Sparks.Rate = 40;
        heart.Extras.Sparks.Speed = 2.2f;
        heart.Extras.Sparks.Size = 1.5f;
        Brief(s.Light("Catch", new(0, 0, .8f), 4.2f, light, Starburst, 1), .06f, .3f, .3f);
        Brief(s.Floor("Heat", new(0, 0, .13f), 5.4f, main, Wave, .85f), .08f, .55f, .15f);
        for (int i = 0; i < 6; i++)
        {
            float a = i * 2.4f, reach = 1.2f + .4f * (i % 3);
            var coal = s.Add($"Coal {i}", Cone, default, .18f, .34f, main * .7f, Plasma, new(i * 23, 30, i * 137));
            coal.Shape.Segments = 6;
            Arc(coal, new(0, 0, .3f), new(reach * Cos(a), reach * Sin(a), .06f), .7f + .2f * (i % 3), 8);
            Brief(coal, .08f + .03f * i, .5f);
            coal.Motion.SwingDegrees = 220;
        }
        for (int i = 0; i < 3; i++)
        {
            var smoke = s.Light($"Smoke {i}", new(.2f * (i - 1), 0, 2.4f + .4f * i), 2.2f, new(.4f, .36f, .34f), Smoke, .4f);
            Brief(smoke, .3f + .15f * i, 1, .5f);
            smoke.Motion.Direction = SketchDirection.Up;
            smoke.Motion.Distance = 1.2f;
        }
        s.Hold(1.55f);
        return s.Doc;
    }

    // ── Undertow ─────────────────────────────────────────────────────────────

    private static SketchDoc Mire(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var tar = new Vector3(.62f, .3f, .86f);
        var pool = s.Floor("Mire", new(0, 0, .06f), 4.4f, new(.02f, .01f, .05f), Veil, .95f);
        pool.Look.Blend = SketchBlend.Alpha;
        Late(s.Floor("Whirl", new(0, 0, .09f), 4.2f, main, Accretion, .8f), 0).Motion.SwingDegrees = -220;
        // Bubbles swell out of the pool, rise a little and burst in turn.
        for (int i = 0; i < 11; i++)
        {
            float a = i * 2.4f, r = .25f + .95f * Sqrt(i / 11f), size = .7f + .16f * (i % 4), start = .04f + .07f * i;
            var from = new Vector3(r * Cos(a), r * Sin(a), .1f);
            var to = from + Up * (1.3f + .4f * (i % 4));
            var bubble = s.Ovoid($"Bubble {i}", from, Up, size, size, tar, Plasma);
            bubble.Motion.Path.AddRange([from, to]);
            Brief(bubble, start, .56f, .12f).Motion.FadeOut = .04f;
            var sheen = s.Ovoid($"Sheen {i}", from, Up, size + .06f, size + .06f, light, Plasma, .55f);
            sheen.Motion = bubble.Motion.Clone();
            Brief(s.Light($"Burst {i}", to, size * 2.8f, light, Starburst, .95f), start + .54f, .22f, .4f);
        }
        for (int i = 0; i < 8; i++)
        {
            float a = Tau * i / 8;
            var thread = s.Streak($"Thread {i}", new(2.3f * Cos(a), 2.3f * Sin(a), .5f + .5f * (i % 2)),
                new(.2f * Cos(a), .2f * Sin(a), .8f), .4f, i % 2 == 0 ? light : main, .8f);
            Brief(thread, .5f + .03f * i, .42f, .5f);
        }
        Brief(s.Light("Pull", new(0, 0, .9f), 3.6f, light, Starburst, .9f), .96f, .34f, .3f);
        Brief(s.Floor("Drawn in", new(0, 0, .12f), 5.4f, main, Wave, .8f), .6f, .5f, 1).Motion.GrowTo = .15f;
        s.Hold(1.45f);
        return s.Doc;
    }

    // ── Blood tithe ──────────────────────────────────────────────────────────

    private static SketchDoc Tithe(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var blood = new Vector3(.82f, .06f, .09f);
        var orb = new Vector3(0, 0, 2.05f);
        var wound = new Vector3(0, 0, .9f);
        Brief(s.Floor("Taken", new(0, 0, .1f), 5, main, Wave, .8f), 0, .7f, 1).Motion.GrowTo = .15f;
        Flash(s, "Wound", wound, 2.2f, light, 0, .25f);
        // Blood leaves the body in a rising spiral and gathers just overhead.
        for (int i = 0; i < 14; i++)
        {
            float a = i * 2.4f, start = .04f * i;
            var from = wound + Polar(a, .25f, .1f * (i % 5 - 2));
            var drop = s.Ovoid($"Drop {i}", from, Up, .16f, .34f, blood, Plasma);
            for (int k = 0; k <= 12; k++)
            {
                float t = k / 12f;
                drop.Motion.Path.Add(Vector3.Lerp(from, orb, t) + Polar(a + 3.2f * t, .75f * Sin(PI * t)));
            }
            Brief(drop, start, .5f).Motion.FadeOut = .05f;
        }
        // The orb swells as they arrive and stays joined to the wound while the drain runs.
        var heart = Sprout(s.Hub("Orb", orb), .2f, .6f, .06f);
        On(s.Ovoid("Blood orb", orb, Up, .85f, .85f, blood, Plasma), heart).Shape.Segments = 24;
        On(s.Ovoid("Pulse", orb, Up, .93f, .93f, main, Plasma, .45f), heart).Look.UvScroll = new(.3f, .2f);
        var band = On(s.Add("Band", Torus, orb, 1.45f, 1.45f, light, Runestone, new(24, 18, 0), .9f), heart);
        band.Shape.Thickness = .03f;
        band.Shape.Segments = 36;
        band.Motion.SpinDegreesPerSecond = 140;
        for (int i = 0; i < 3; i++)
        {
            var vein = s.Streak($"Vein {i}", wound + Polar(Tau * i / 3, .18f), orb + Polar(Tau * i / 3 + .6f, .2f, -.3f), .3f,
                i == 0 ? light : main, .8f);
            Late(vein, .3f + .08f * i).Motion.FadeIn = .15f;
            vein.Motion.FlashEvery = .5f;
            vein.Motion.FlashOn = .38f;
        }
        Sprout(s.Light("Glow", orb, 2.8f, main, Corona, .6f), .3f, .6f, .2f);
        for (int i = 0; i < 3; i++) Flash(s, $"Beat {i}", orb, 3.6f - .4f * i, light, .8f + .5f * i, .32f);
        s.Hold(2.1f);
        return s.Doc;
    }

    // ── Stormfront ───────────────────────────────────────────────────────────

    private static SketchDoc Thunderhead(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var scorch = s.Floor("Scorch", new(0, 0, .06f), 5.6f, new(.03f, .03f, .05f), Veil, .8f);
        scorch.Look.Blend = SketchBlend.Alpha;
        // Small flickers in the cloud before it lets go.
        for (int i = 0; i < 4; i++)
        {
            float a = Tau * i / 4 + .6f;
            var flicker = s.Light($"Flicker {i}", new(1.2f * Cos(a), 1.2f * Sin(a), 6.6f), 2.4f, light, Spark, .8f);
            Brief(flicker, .28f + .09f * i, .12f);
        }
        SkyStrike(s, main, light, .7f, 6.6f);
        s.Hold(1.6f);
        return s.Doc;
    }

    // ── Gale feather and Black crescent ──────────────────────────────────────

    // A solid plume: a quill with cut vanes either side, turning about its own length.
    private static void PlumeFlight(Sculpt s, StudioPlan plan, Vector3 main, Vector3 light)
    {
        var white = new Vector3(.97f, .98f, .95f);
        var hub = s.Hub("Turn", default);
        hub.Motion.SpinAboutForward = true;
        hub.Motion.SpinDegreesPerSecond = 200;
        On(s.Limb("Quill", new(-1.5f, 0, 0), new(1.25f, 0, 0), .1f, white, Ivory), hub).Shape.Segments = 8;
        On(s.Limb("Quill point", new(1.2f, 0, 0), new(1.6f, 0, 0), .1f, white, Ivory, kind: Cone), hub);
        for (int side = -1; side <= 1; side += 2)
        for (int j = 0; j < 8; j++)
        {
            float t = j / 7f, x = 1 - 1.75f * t, length = .42f + .26f * Sin(PI * (.15f + .8f * t));
            var along = new Vector3(-.62f, side * .78f, 0);
            var vane = On(s.Add($"Vane {side}/{j}", Rect, new Vector3(x, 0, 0) + Vector3.Normalize(along) * (length * .8f),
                .3f, length, t > .75f ? Vector3.Lerp(white, light, .7f) : white, Plank,
                Pose(new(.78f, side * .62f, 0), along)), hub);
            vane.Look.Blend = SketchBlend.Solid;
        }
        var tip = s.Light("Wind", new(1.4f, 0, 0), 1, light, Spark, .7f);
        if (plan.Trail)
        {
            tip.Extras.Trail.Preset = SketchTrailPreset.SoftWide;
            tip.Extras.Trail.Colour = main;
            tip.Extras.Trail.Length = .4f * plan.Wake;
        }
        for (int i = 0; i < 2; i++)
            s.Streak($"Draught {i}", new(-2.6f, (i * 2 - 1) * .45f, .1f), new(.4f, (i * 2 - 1) * .3f, 0), .4f, main, .5f);
    }

    // A horned moon cut from dark glass with a lit inner edge, turning like a coin.
    private static void MoonFlight(Sculpt s, StudioPlan plan, Vector3 main, Vector3 light)
    {
        var glass = new Vector3(.3f, .16f, .44f);
        var (_, turn, arm) = s.Hinge("Moon", default, Up);
        turn.Motion.SpinDegreesPerSecond = 150 * (plan.Spin < 0 ? -1 : 1);
        static Vector3 Rim(float degrees, float radius) =>
            new(0, radius * Sin(degrees * PI / 180), radius * Cos(degrees * PI / 180));
        const int steps = 12;
        for (int j = 0; j < steps; j++)
        {
            float a = -128 + 256f * j / steps, b = -128 + 256f * (j + 1) / steps;
            float width = .08f + .32f * Sin(PI * (j + .5f) / steps);
            var limb = On(s.Limb($"Crescent {j}", Rim(a, 1), Rim(b, 1), width, glass, Plasma,
                kind: j == steps - 1 ? Cone : Cylinder), arm);
            limb.Shape.Segments = 10;
            if (j > 0) On(s.Ovoid($"Curve {j}", Rim(a, 1), Up, width, width, glass, Plasma), arm);
            On(s.Limb($"Lit edge {j}", Rim(a, .86f), Rim(b, .86f), width * .45f, light, Plasma, .8f), arm);
        }
        On(s.Limb("Horn", Rim(-128, 1), Rim(-150, 1.02f), .1f, glass, Plasma, kind: Cone), arm);
        for (int i = 0; i < 3; i++)
            On(s.Light($"Star {i}", new(0, .25f - .3f * i, .3f * (i - 1)), .5f - .08f * i, light, Starburst, .9f), arm);
        s.Light("Moonshade", default, 3, main, Smoke, .35f * plan.Halo);
        var wake = s.Light("Wake", new(-.3f, 0, 0), .8f, main, Spark, .6f);
        if (!plan.Trail) return;
        wake.Extras.Trail.Preset = SketchTrailPreset.Glow;
        wake.Extras.Trail.Colour = main;
        wake.Extras.Trail.Length = .4f * plan.Wake;
    }
}
