using System.Numerics;
using MSUIClient.Engine.UI;
using MSUIClient.World.Units;
using static MSUIClient.Creator.Sketch.SketchShapeKind;
using static MSUIClient.Creator.Sketch.SketchSurface;
using static System.MathF;

namespace MSUIClient.Creator.Sketch;

// Card Master (December 20). Every card is a conjured object with two sides: ghostly stock,
// solid print and gilt, a definite front. Never a bare glow.
// A card seen edge on is a line, so cards are banked, ride a slow wheel or stand in rings,
// and whatever a card summons (a tower, a star, a scythe, a jester, chips) is a real solid.
// Sharp is cuts and tempo, Arcana is the picture stepping out, Gambit is a trick with a turn.
public static partial class StudioSketch
{
    private static readonly Vector3 Gilt = new(1, .8f, .36f);
    // A thrown card turns in a banked plane, legible from the side and from behind the thrower.
    private static readonly Vector3 CardSpan = Vector3.Normalize(new Vector3(0, .5f, 1));

    // The magic a card is made of: the spec's own light. Every card and chip is tinted by it and
    // stands in it, and it is what is left when a card ends. Set once per Sketch build.
    [ThreadStatic] private static Vector3 _cardGlow;
    [ThreadStatic] private static bool _plainCards;
    private static void CardMagic(Vector3 main, Vector3 light, bool plain = false)
    {
        _cardGlow = Vector3.Lerp(main, light, .5f);
        _plainCards = plain;
    }

    private static SketchSurface CardFace(StudioPlan plan) => plan.Core switch
    {
        1 => CardDiamond, 2 => CardCourt, 3 => plan.Palette == 6 ? CardTrump : CardJoker, _ => CardSpade
    };
    private static SketchSurface CardBack(StudioPlan plan) =>
        plan.Palette == 6 ? CardBackViolet : plan.Palette == 3 ? CardBackGreen : CardBackRed;

    // One printed card, five wide by seven tall: a face and a back a hair apart. Both are
    // solid, so each side hides the other. The face looks along across x up.
    private static SketchPiece[] Card(Sculpt s, string name, Vector3 at, Vector3 across, Vector3 up, float height,
        SketchSurface face, SketchSurface back)
    {
        across = Vector3.Normalize(across);
        up = Vector3.Normalize(up - Vector3.Dot(up, across) * across);
        var normal = Vector3.Cross(across, up);
        var front = Board(s, name, at + normal * .012f, height * 5 / 7, height, Vector3.One, across, up);
        front.Look.Surface = face;
        var rear = Board(s, name + " back", at - normal * .012f, height * 5 / 7, height, Vector3.One, across, up);
        rear.Look.Surface = back;
        // Conjured, not printed: see-through stock with a definite front, tinted by its magic.
        front.Look.Blend = rear.Look.Blend = SketchBlend.Glass;
        front.Look.Colour = rear.Look.Colour = Vector3.Lerp(Vector3.One, _cardGlow, .24f);
        if (_plainCards) return [front, rear];
        // And the light it stands in. Additive, so it never hides the card behind it.
        var aura = s.Add(name + " aura", Rect, at, height * 5 / 7, height, _cardGlow, CardAura, Pose(across, up), .5f);
        return [front, rear, aura];
    }

    // A loose card printed the same on both sides. One piece, for a flurry.
    private static SketchPiece LooseCard(Sculpt s, string name, Vector3 at, Vector3 across, Vector3 up, float height, SketchSurface art)
    {
        across = Vector3.Normalize(across);
        up = Vector3.Normalize(up - Vector3.Dot(up, across) * across);
        var p = Board(s, name, at, height * 5 / 7, height, Vector3.One, across, up);
        p.Look.Surface = art;
        p.Look.Blend = SketchBlend.Glass;
        p.Look.Colour = Vector3.Lerp(Vector3.One, _cardGlow, .24f);
        return p;
    }

    // A card that drops into place, holds and goes. The carrier makes the move and the two
    // boards keep the time, because a piece has one move of its own.
    private static SketchPiece Dealt(Sculpt s, string name, Vector3 at, Vector3 across, Vector3 up, float height,
        SketchSurface face, SketchSurface back, Vector3 from, float start, float fly, float life)
    {
        var carrier = Arrive(s.Hub(name + " carrier", at), from, start, fly);
        carrier.Motion.Ease = SketchEase.Linear;
        foreach (var p in Card(s, name, at, across, up, height, face, back))
        {
            Brief(On(p, carrier), start, life).Motion.FadeOut = .12f;
            p.Motion.FadeIn = .03f;
        }
        return carrier;
    }

    // A card thrown clear: it tumbles on an arc and settles.
    private static SketchPiece Flutter(Sculpt s, string name, Vector3 from, Vector3 to, float lift, float height,
        SketchSurface art, float start, float life, int seed)
    {
        var p = LooseCard(s, name, from, Polar(seed * 1.7f, 1), Up + Polar(seed * 2.3f, .6f), height, art);
        Arc(p, from, to, lift, 10);
        Brief(p, start, life).Motion.Ease = SketchEase.Linear;
        p.Motion.FadeOut = .16f;
        p.Motion.JitterDegrees = 150;
        p.Motion.JitterRate = 2.6f;
        p.Motion.JitterSmooth = true;
        p.Motion.JitterSeed = seed;
        return p;
    }

    // Budget: a scrap tumbles, so it takes two of the 160 bones a Sketch may use.
    // A card ends by giving up what it is made of. Outward, its scraps fly from where they sat
    // on the card, shrink and burn up. Inward, they are drawn to its heart and go out together.
    // Never more cards: the trick is over and the magic is what is left.
    private static void Shred(Sculpt s, string name, Vector3 centre, Vector3 across, Vector3 up, float height, int count,
        float t, float reach = 1.5f, bool inward = false, float life = .7f, bool release = true)
    {
        across = Vector3.Normalize(across);
        up = Vector3.Normalize(up - Vector3.Dot(up, across) * across);
        var normal = Vector3.Cross(across, up);
        var tint = Vector3.Lerp(Vector3.One, _cardGlow, .42f);
        for (int i = 0; i < count; i++)
        {
            float u = (i * 7 % count + .5f) / count - .5f, v = (i * 3 % count + .5f) / count - .5f;
            var seat = centre + across * (u * height * .57f) + up * (v * height * .8f);
            var fling = Vector3.Normalize(seat - centre + normal * (.4f * (i % 2 * 2 - 1)) + Up * .2f);
            var far = seat + fling * (reach * (.7f + .15f * (i % 3))) + Up * (.22f * reach);
            // A scrap has to read at combat distance: a good third of the card, never less than half a yard.
            float size = MathF.Max(.55f, height * (.36f + .07f * (i % 3)));
            var scrap = Board(s, $"{name} scrap {i}", seat, size, size, tint, across, up);
            scrap.Look.Surface = CardShred;
            scrap.Look.Blend = SketchBlend.Glass;
            if (inward) scrap.Motion.Path.AddRange([seat, Vector3.Lerp(seat, centre, .5f) + normal * (.25f * (i % 2 * 2 - 1)), centre]);
            else scrap.Motion.Path.AddRange([seat, (seat + far) / 2 + Up * (.16f * reach), far]);
            Brief(scrap, t + .006f * i, life * (.8f + .1f * (i % 3))).Motion.GrowTo = inward ? .15f : .5f;
            scrap.Motion.FadeOut = life * .3f;
            scrap.Motion.JitterDegrees = inward ? 70 : 160;
            scrap.Motion.JitterRate = 4;
            scrap.Motion.JitterSmooth = true;
            scrap.Motion.JitterSeed = i + 7;
        }
        if (!release) return;
        // Outward, the light goes with the scraps.
        if (!inward) Rays(s, name + " ray", 6, centre, MathF.Max(1.2f, reach * .9f), .6f, Vector3.Lerp(_cardGlow, Vector3.One, .5f), _cardGlow, t, .3f, .4f);
        // What it was made of: a flash, a ring in the plane of the card and motes of its light.
        Flash(s, name + " release", centre, height * 1.6f, Vector3.Lerp(_cardGlow, Vector3.One, .45f), inward ? t + life * .8f : t, .16f);
        var ring = Brief(s.Add(name + " ring", Torus, centre, height * .7f, height * .7f, _cardGlow, Runestone, Aim(normal), .85f),
            t, inward ? life * .8f : .34f, inward ? 2.4f : .2f);
        ring.Shape.Thickness = .03f;
        ring.Shape.Segments = 28;
        if (inward) ring.Motion.GrowTo = .1f;
        var motes = Brief(s.Light(name + " motes", centre, height * .9f, _cardGlow, Spark, .45f), t, life + .1f, .4f);
        motes.Extras.Sparks.Preset = SketchSparkPreset.Motes;
        motes.Extras.Sparks.Colour = _cardGlow;
        motes.Extras.Sparks.Rate = 60;
        motes.Extras.Sparks.Speed = 2.2f;
    }

    // ── Flight ───────────────────────────────────────────────────────────────

    private static void CardFlight(Sculpt s, StudioPlan plan, Vector3 main, Vector3 light)
    {
        CardMagic(main, light);
        var x = Vector3.UnitX;
        void Wake(Vector3 at, Vector3 tint)
        {
            if (!plan.Trail) return;
            var history = s.Hub("Wake", at);
            history.Extras.Trail.Preset = SketchTrailPreset.SoftWide;
            history.Extras.Trail.Colour = tint;
            history.Extras.Trail.Length = .2f * plan.Wake;
        }
        if (plan.Form == StudioForm.Chip)
        {
            // A chip rolls on its edge, its axle laid across the flight.
            var axle = Vector3.Normalize(new Vector3(0, 1, .35f));
            var (_, roll, wheel) = s.Hinge("Roll", default, axle);
            roll.Motion.SpinDegreesPerSecond = 620;
            var chip = On(s.Add("Chip", Cylinder, default, 1.3f, .2f, Vector3.Lerp(main, Vector3.One, .1f), Chip, Aim(axle)), wheel);
            chip.Shape.Segments = 28;
            var charge = s.Light("Chip charge", default, 2.2f, _cardGlow, Spark, .5f);
            charge.Extras.Sparks.Preset = SketchSparkPreset.Motes;
            charge.Extras.Sparks.Colour = _cardGlow;
            charge.Extras.Sparks.Rate = 30;
            var rim = On(s.Add("Rim light", Torus, default, 1.36f, 1.36f, light, Runestone, Aim(axle), .5f), wheel);
            rim.Shape.Thickness = .03f;
            rim.Shape.Segments = 32;
            s.Streak("Roll wake", new(-2.4f, 0, 0), new(-.4f, 0, 0), .5f, Gilt, .45f);
            Wake(new(-.4f, 0, 0), Gilt);
            return;
        }
        var normal = Vector3.Cross(x, CardSpan);
        var (_, turn, arm) = s.Hinge("Spin", default, normal);
        turn.Motion.SpinDegreesPerSecond = plan.Spin < 0 ? -840 : 840;
        foreach (var p in Card(s, "Card", default, x, CardSpan, 1.5f, CardFace(plan), CardBack(plan))) On(p, arm);
        // Two pale echoes a few degrees behind the turn: the smear a fast card leaves in the eye.
        for (int k = 1; k <= 2; k++)
        {
            float lag = (plan.Spin < 0 ? 1 : -1) * 24 * k * PI / 180;
            var along = Cos(lag) * x + Sin(lag) * CardSpan;
            var upward = -Sin(lag) * x + Cos(lag) * CardSpan;
            On(s.Add($"Echo {k}", Rect, default, 1.5f * 5 / 7, 1.5f, Vector3.Lerp(light, Vector3.One, .4f), CardBackRed,
                Pose(along, upward), .26f / k), arm);
        }
        // A gilt edge that stays level while the card turns under it.
        s.Streak("Gilt edge", new(-2.5f, 0, 0), new(.35f, 0, 0), .26f, Gilt, .6f);
        s.Streak("Slipstream", new(-1.7f, 0, .12f), new(.1f, 0, .12f), .5f, light, .3f);
        Wake(new(-.45f, 0, 0), Gilt);
    }

    // ── Gathers ──────────────────────────────────────────────────────────────

    private static SketchDoc CardGather(StudioPlan plan)
    {
        var s = new Sculpt("precast");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        float seconds = plan.CastMs / 1000f, end = seconds + .1f;
        CardMagic(main, light);
        Vector3 focus = SpellMissileLaw.Raised(plan.Path) && plan.Routed
            ? new(0, 0, SpellMissileLaw.ThrowHeight) : new(.44f, 0, 1.49f);
        var back = CardBack(plan);
        SketchSurface[] suits = [CardSpade, CardDiamond, CardCourt, CardDiamond, CardSpade];
        if (plan.Gather == StudioGather.Arcana)
        {
            // Nine trumps climb a turning stair around the caster, faces outward.
            var stair = Upright(s, "Stair", default);
            stair.Turn.Motion.SpinDegreesPerSecond = 360 / seconds;
            var foot = Sprout(s.Add("Foot ring", Torus, Up * .1f, 3.5f, 3.5f, main, Runestone, default, .7f), 0, .25f, .2f);
            foot.Shape.Thickness = .025f;
            foot.Shape.Segments = 44;
            var crown = Sprout(s.Add("Crown ring", Torus, Up * 3.25f, 2.2f, 2.2f, Gilt, Runestone, default, .7f), .45f * seconds, .25f, .2f);
            crown.Shape.Thickness = .03f;
            crown.Shape.Segments = 40;
            for (int i = 0; i < 9; i++)
            {
                float a = Tau * i / 9 * 1.5f, start = (.04f + .075f * i) * seconds;
                var radial = Polar(a, 1);
                var tangent = new Vector3(-radial.Y, radial.X, 0);
                var at = radial * 1.5f + Up * (.75f + .27f * i);
                var carrier = Arrive(s.Hub($"Trump {i} carrier", at), -Up * 2.6f, start, .28f);
                On(carrier, stair.Arm);
                foreach (var p in Card(s, $"Trump {i}", at, tangent, Up + radial * .12f, 1.2f, CardTrump, back))
                {
                    On(p, carrier);
                    Late(p, start).Motion.FadeIn = .1f;
                }
                var mote = On(s.Light($"Foil {i}", at + Up * .7f, .5f, Gilt, Spark, .85f), carrier);
                Late(mote, start + .2f).Motion.FadeIn = .1f;
            }
            for (int i = 0; i < 3; i++)
            {
                float a = Tau * i / 3;
                var ray = Brief(s.Streak($"Reading {i}", Polar(a, 1.1f, 3.25f), focus, .3f, i == 0 ? Gilt : light, .8f),
                    (.8f + .03f * i) * seconds, .26f * seconds, .2f);
                ray.Motion.FadeIn = .05f * seconds;
            }
        }
        else
        {
            // The deck springs from the left hand to the right in an arc of cards.
            var left = new Vector3(.42f, .5f, 1.18f);
            var right = new Vector3(.5f, -.46f, 1.3f);
            for (int i = 0; i < 12; i++)
            {
                var card = LooseCard(s, $"Spring {i}", left, Vector3.UnitX + Vector3.UnitY * .3f, Up + Vector3.UnitY * (.5f - .09f * i),
                    .8f, i % 2 == 0 ? back : suits[i % 5]);
                Arc(card, left, right, .8f + .09f * (i % 3), 10);
                Brief(card, (.03f + .036f * i) * seconds, .3f * seconds).Motion.Ease = SketchEase.Linear;
                card.Motion.FadeOut = .05f;
                card.Motion.JitterDegrees = 30;
                card.Motion.JitterRate = 4;
                card.Motion.JitterSmooth = true;
                card.Motion.JitterSeed = i;
            }
            // Then five cards open into a fan above the right hand, backs to the enemy.
            var pivot = right - Up * .32f;
            var toward = Vector3.Normalize(new Vector3(1, -.3f, .12f));
            var side = Vector3.Normalize(Vector3.Cross(Up, toward));
            var rise = Vector3.Cross(toward, side);
            for (int k = 0; k < 5; k++)
            {
                float lean = (k - 2) * 19 * PI / 180, start = (.47f + .065f * k) * seconds;
                var up = Sin(lean) * side + Cos(lean) * rise;
                var across = Cos(lean) * side - Sin(lean) * rise;
                var centre = pivot + up * .84f + toward * (.025f * k);
                foreach (var p in Card(s, $"Fan {k}", centre, -across, up, 1.2f, suits[k], back)) Sprout(p, start, .11f, .1f);
                Late(s.Light($"Fan glint {k}", centre + up * .6f, .42f, Gilt, Spark, .85f), start + .1f).Motion.FadeIn = .08f;
            }
            var stroke = Brief(s.Streak("Draw", pivot + rise * .9f, focus, .3f, Gilt, .85f), .84f * seconds, .22f * seconds, .2f);
            stroke.Motion.FadeIn = .04f * seconds;
        }
        var spark = Brief(s.Light("Gathered light", focus, 2.9f, light, Starburst, .86f), .58f * seconds, end - .58f * seconds, .02f);
        spark.Motion.GrowSeconds = .38f * seconds;
        spark.Motion.FadeOut = .1f;
        s.Hold(end);
        ApplyIntensity(s.Doc, plan);
        return s.Doc;
    }

    // ── Ward ─────────────────────────────────────────────────────────────────

    // Five cards turn around the wearer. A state loops: whole turns, no start delay, no fades.
    private static SketchDoc HandWard(StudioPlan plan)
    {
        var s = new Sculpt("state");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        const float period = 5;
        CardMagic(main, light);
        var back = CardBack(plan);
        SketchSurface[] hand = [CardSpade, CardDiamond, CardCourt, CardJoker, CardDiamond];
        var wheel = Upright(s, "Hand turn", default);
        wheel.Turn.Motion.SpinDegreesPerSecond = 360 / period;
        var felt = s.Floor("Felt", Up * .075f, 3.1f, main, Sundial, .62f);
        felt.Motion.SpinDegreesPerSecond = -360 / period;
        for (int i = 0; i < 5; i++)
        {
            float a = Tau * i / 5;
            var radial = Polar(a, 1);
            var tangent = new Vector3(-radial.Y, radial.X, 0);
            var at = radial * 1.22f + Up * (1.02f + .14f * Sin(2 * a));
            foreach (var p in Card(s, $"Hole card {i}", at, tangent + radial * .25f, Up + radial * .16f, 1.3f, hand[i], back))
                On(p, wheel.Arm);
            On(s.Light($"Gilt edge {i}", at + Up * .68f, .46f, Gilt, Spark, .8f), wheel.Arm);
        }
        var counter = Upright(s, "Stake turn", default);
        counter.Turn.Motion.SpinDegreesPerSecond = -720 / period;
        for (int i = 0; i < 10; i++)
            On(s.Light($"Stake {i}", Polar(i * 2.4f, 1.3f, .25f + i * .19f), .2f + .1f * (i % 3), i % 2 == 0 ? Gilt : light, Spark, .7f),
                counter.Arm);
        foreach (var p in s.Doc.Pieces) { p.Motion.Duration = period; p.Motion.FadeOut = 0; }
        s.Hold(period);
        ApplyIntensity(s.Doc, plan);
        return s.Doc;
    }

    // ── Landings ─────────────────────────────────────────────────────────────

    private static SketchDoc CardLanding(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var chest = new Vector3(0, 0, .85f);
        var diag = Vector3.Normalize(new Vector3(1, 1, 0));
        var cross = new Vector3(-diag.Y, diag.X, 0);
        var back = CardBack(plan);
        var white = Vector3.One;
        SketchSurface[] suits = [CardSpade, CardDiamond, CardCourt, CardDiamond, CardSpade];
        float hold = 1.6f;
        // The card house is sixteen cards and their scraps: no room for a glow on each.
        CardMagic(main, light, plan.Burst == 131);
        switch (plan.Burst)
        {
            case 121: // Stuck card: one clean cut, and the card that made it
            {
                var up = Vector3.Normalize(new Vector3(-.45f, .3f, 1));
                var at = chest + new Vector3(.1f, .12f, .25f);
                var quiver = s.Hub("Quiver", at - up * .6f);
                quiver.Motion.JitterDegrees = 5;
                quiver.Motion.JitterRate = 26;
                foreach (var p in Card(s, "Stuck card", at, cross, up, 1.5f, CardSpade, back))
                    Brief(On(p, quiver), 0, 1.02f).Motion.FadeOut = .04f;
                Brief(On(s.Light("Edge glint", at + up * .75f, .6f, Gilt, Starburst, .9f), quiver), .05f, .5f, .3f);
                var line = Vector3.Normalize(diag + Up * .6f);
                var slash = Brief(s.Streak("Cut", chest - line * 2.3f, chest + line * 2.3f, .6f, white, 1), 0, .3f, .1f);
                slash.Motion.GrowSeconds = .05f;
                slash.Motion.FadeOut = .12f;
                Brief(s.Streak("Cut light", chest - line * 2.7f, chest + line * 2.7f, 1.4f, light, .7f), .01f, .4f, .2f);
                var punch = Brief(s.Add("Punch", Torus, chest, 2.6f, 2.6f, Gilt, Runestone, Aim(cross), .9f), .02f, .3f, .15f);
                punch.Shape.Thickness = .03f;
                punch.Shape.Segments = 36;
                Brief(s.Streak("Seam", chest - line * 1.5f, chest + line * 1.5f, .07f, Gilt, .9f, Plain), .12f, .5f);
                Flash(s, "Nick", chest, 1.7f, white, 0, .12f);
                Scatter(s, "Sliver", 7, FacetedBlade, chest, 1.7f, .7f, .07f, .3f, Gilt, Flute, .02f, .45f, .9f);
                Ripple(s, "Thud", 3.2f, main, 0, .4f);
                // Its work done, the card folds in on itself and is gone.
                Shred(s, "Stuck", at, cross, up, 1.5f, 7, 1, 1.2f, true, .4f);
                hold = 1.6f;
                break;
            }
            case 122: // Flush: five planted cards, a gilt star between them
            {
                const float burst = .95f;
                var points = new Vector3[5];
                for (int i = 0; i < 5; i++)
                {
                    float a = Tau * i / 5 + .3f, t = .05f * i;
                    var radial = Polar(a, 1);
                    var tangent = new Vector3(-radial.Y, radial.X, 0);
                    var up = Vector3.Normalize(Up + radial * .3f);
                    var at = radial * 1.8f + up * .62f;
                    points[i] = at + up * .2f;
                    Dealt(s, $"Flush {i}", at, tangent, up, 1.5f, suits[i], back, up * 5.5f + radial * .6f, t, .1f, burst + .08f - t);
                    Flash(s, $"Plant {i}", radial * 1.8f + Up * .1f, 1.2f, white, t + .1f, .09f);
                }
                for (int i = 0; i < 5; i++)
                {
                    var ray = Brief(s.Streak($"Star line {i}", points[i], points[(i + 2) % 5], .11f, Gilt, .95f, Plain),
                        .4f + .07f * i, burst + .1f - (.4f + .07f * i), .1f);
                    ray.Motion.GrowSeconds = .07f;
                    ray.Motion.FadeOut = .08f;
                }
                Flash(s, "Flush", chest, 5, light, burst, .22f);
                Rays(s, "Hand", 10, chest, 2.6f, .8f, Gilt, main, burst, .3f);
                Ripple(s, "Deal", 5, main, 0, .45f);
                Ripple(s, "Call", 6.4f, light, burst);
                for (int i = 0; i < 5; i++)
                {
                    var radial = Polar(Tau * i / 5 + .3f, 1);
                    var up = Vector3.Normalize(Up + radial * .3f);
                    Shred(s, $"Flush {i}", radial * 1.8f + up * .62f, new(-radial.Y, radial.X, 0), up, 1.5f, 5, burst + .03f + .02f * i, 1.5f);
                }
                hold = 1.8f;
                break;
            }
            case 123: // Crosscut: cards hang on the line of the dash, then cut inward in turn
            {
                const float last = .5f;
                for (int i = 0; i < 8; i++)
                {
                    int side = i % 2 == 0 ? 1 : -1, rank = i / 2;
                    var hang = new Vector3(side * (1 + .8f * rank), .3f * (rank % 2 * 2 - 1), 1 + .3f * (rank % 3));
                    float go = .1f + .055f * (3 - rank) + (side > 0 ? 0 : .025f);
                    var art = rank % 2 == 0 ? CardSpade : CardDiamond;
                    var across = new Vector3(1, .4f * side, 0);
                    var held = LooseCard(s, $"Hung {i}", hang, across, Up + Vector3.UnitY * (.2f * side), 1.2f, art);
                    Brief(held, 0, go).Motion.FadeIn = .04f;
                    held.Motion.FadeOut = .01f;
                    var cut = LooseCard(s, $"Cutting {i}", hang, across, Up + Vector3.UnitY * (.2f * side), 1.2f, art);
                    cut.Motion.Path.AddRange([hang, chest, chest - new Vector3(side * 1.3f, 0, .1f)]);
                    Brief(cut, go, .09f).Motion.Ease = SketchEase.Linear;
                    cut.Motion.FadeOut = .03f;
                    var dir = Vector3.Normalize(new Vector3(side, .32f * (rank - 1.5f), .36f * (rank % 3 - 1)));
                    Brief(s.Streak($"Slice {i}", chest - dir * 1.7f, chest + dir * 1.7f, .3f, i % 3 == 0 ? white : light, .95f), go + .03f, .16f, .2f);
                }
                foreach (int side in (int[])[-1, 1])
                {
                    var line = Vector3.Normalize(diag + Up * (.75f * side));
                    var big = Brief(s.Streak($"Cross {side}", chest - line * 2.3f, chest + line * 2.3f, .5f, white, 1), last, .22f, .1f);
                    big.Motion.GrowSeconds = .05f;
                    Brief(s.Streak($"Cross light {side}", chest - line * 2.6f, chest + line * 2.6f, 1.1f, light, .6f), last, .32f, .2f);
                    Brief(s.Streak($"Cross seam {side}", chest - line * 1.8f, chest + line * 1.8f, .07f, Gilt, .9f, Plain), last + .1f, .45f);
                }
                Flash(s, "Parted", chest, 4, white, last, .16f);
                Scatter(s, "Sliver", 8, FacetedBlade, chest, 2, .8f, .07f, .3f, Gilt, Flute, last, .45f, .9f);
                Shred(s, "Parted", chest, new(1, .4f, 0), Up, 1.3f, 10, last + .02f, 1.8f);
                Ripple(s, "Pass", 4.4f, main, 0, .4f);
                Ripple(s, "Part", 5.6f, light, last);
                hold = 1.5f;
                break;
            }
            case 124: // Pickup: four cards strike in a column and a loose deck comes down
            {
                for (int i = 0; i < 4; i++)
                {
                    float t = .05f * i;
                    var at = new Vector3(.12f * (i % 2 * 2 - 1), .22f * (i - 1.5f), .5f + .42f * i);
                    var up = Vector3.Normalize(new Vector3(-.5f, .2f * (i - 1.5f), .85f));
                    var across = Vector3.Normalize(new Vector3(.25f, 1, .1f * (i - 1.5f)));
                    foreach (var p in Card(s, $"Struck {i}", at, across, up, 1.45f, i % 2 == 0 ? CardDiamond : CardSpade, back))
                    {
                        Brief(p, t, .5f + .1f * i - t).Motion.FadeOut = .03f;
                        p.Motion.JitterDegrees = 4;
                        p.Motion.JitterRate = 24;
                        p.Motion.JitterSeed = i;
                    }
                    Flash(s, $"Tak {i}", at, 1.4f, white, t, .1f);
                    // Bottom to top, each card goes off in turn.
                    Shred(s, $"Struck {i}", at, across, up, 1.45f, 6, .5f + .1f * i, 1.4f);
                    Brief(s.Add($"Rattle {i}", Torus, at, 1.1f, 1.1f, i % 2 == 0 ? Gilt : light, Runestone, Aim(Vector3.UnitX), .8f), t, .2f, .2f)
                        .Shape.Thickness = .04f;
                }
                Ripple(s, "Rattle", 4, main, 0, .4f);
                Ripple(s, "Settle", 5, light, .8f);
                hold = 1.6f;
                break;
            }
            case 125: // Guillotine: a court card comes down edge first inside a crown
            {
                const float land = .13f, split = 1.15f;
                var centre = Up * 1.85f;
                Stain(s, "Split", 5.2f, new(.03f, .02f, .03f), land, Fracture);
                Dealt(s, "King", centre, cross, Up + diag * .05f, 4.3f, CardCourt, back, Up * 8, 0, land, split);
                Brief(s.Streak("Fall line", Up * 8, Up * .4f, 1.2f, light, .55f), 0, .24f, .4f);
                Flash(s, "Slam", Up * .3f, 6, white, land, .16f);
                for (int i = 0; i < 9; i++)
                {
                    float a = Tau * i / 9 + .15f, t = land + .014f * i;
                    var foot = Polar(a, 1.75f, .02f);
                    var tip = foot + Up * (i % 2 == 0 ? 1.95f : 1.25f) + Polar(a, .5f);
                    var point = Brief(s.Limb($"Crown {i}", foot, tip, .42f, Gilt, Machined, kind: FacetedBlade), t, .85f, .1f);
                    point.Motion.GrowSeconds = .11f;
                    point.Motion.FadeOut = .18f;
                    var glow = Brief(s.Limb($"Crown light {i}", foot, tip + (tip - foot) * .06f, .46f, light, Flute, .5f, FacetedBlade), t, .85f, .1f);
                    glow.Motion.GrowSeconds = .11f;
                    Brief(s.Light($"Jewel {i}", tip, .7f, i % 3 == 0 ? new(1, .2f, .26f) : white, Spark, .95f), t + .1f, .7f, .3f);
                }
                Puffs(s, "Dust", 5, default, 1.4f, 1.8f, Dust, land, .9f, .6f, .4f, true);
                Ripple(s, "Decree", 8, light, land, .5f);
                Ripple(s, "Reign", 6, Gilt, land + .12f);
                Flash(s, "Break", centre, 4, light, split, .2f);
                Shred(s, "King", centre, cross, Up + diag * .05f, 4.3f, 16, split, 2.8f, false, .7f);
                hold = 2.25f;
                break;
            }
            case 126: // Tower: the picture stands up out of its card and is struck down
            {
                const float land = .14f, rise = .34f, strike = 1.3f, gone = 2.5f;
                var stone = new Vector3(.76f, .74f, .82f);
                var slate = new Vector3(.4f, .28f, .7f);
                Stain(s, "Shadow", 6.6f, new(.02f, .02f, .05f));
                Dealt(s, "Trump", Up * .09f, diag, cross, 5.8f, CardTrump, back, Up * 7, 0, land, gone - .02f);
                Shred(s, "Trump", Up * .12f, diag, cross, 5.8f, 12, gone - .04f, 2, true, .5f);
                Flash(s, "Dealt", Up * .2f, 5, light, land, .16f);
                Ripple(s, "Table", 7, main, land, .5f);
                Puffs(s, "Dust", 5, default, 2, 1.6f, Dust, land, .8f, .5f, .35f, true);
                Late(s.Floor("Picture light", Up * .13f, 3.6f, Gilt, Wave, .7f), rise).Motion.FadeIn = .2f;
                var lift = Arrive(s.Hub("Rise", default), -Up * 4.4f, rise, .52f);
                SketchPiece Stands(SketchPiece p)
                {
                    Brief(On(p, lift), rise, gone - rise).Motion.FadeOut = .22f;
                    return p;
                }
                Stands(s.Add("Shaft", Cylinder, Up * 2, 1.7f, 3.8f, stone, Masonry)).Shape.Segments = 20;
                Stands(s.Add("Plinth", Cylinder, Up * .24f, 2.15f, .42f, stone * .86f, Masonry)).Shape.Segments = 20;
                for (int i = 0; i < 3; i++)
                    Stands(s.Light($"Window {i}", Polar(2.1f * i + .5f, .88f, 1.25f + .9f * i), .5f, Gilt, Spark, .95f));
                // The crown rides a hinge on the rim. The bolt throws it over.
                var crown = s.Hinge("Crown", diag * .85f + Up * 3.9f, Vector3.Cross(Up, diag));
                crown.Mount.Place.Parent = lift.Name;
                crown.Turn.Motion.StartAt = strike + .04f;
                crown.Turn.Motion.Duration = .6f;
                crown.Turn.Motion.SwingDegrees = 82;
                crown.Turn.Motion.Ease = SketchEase.Linear;
                SketchPiece Crowns(SketchPiece p)
                {
                    Brief(On(p, crown.Arm), rise, strike + .7f - rise).Motion.FadeOut = .14f;
                    return p;
                }
                Crowns(s.Add("Parapet", Cylinder, Up * 4.08f, 2.15f, .44f, stone, Masonry)).Shape.Segments = 20;
                for (int i = 0; i < 8; i++)
                    Crowns(s.Add($"Merlon {i}", BevelBlock, Polar(Tau * i / 8, .95f, 4.45f), .34f, .34f, stone * 1.06f, Masonry));
                Crowns(s.Add("Roof", Cone, Up * 5.1f, 1.9f, 1.5f, slate, Masonry)).Shape.Segments = 12;
                Crowns(s.Light("Finial", Up * 5.9f, .8f, Gilt, Starburst, .9f));
                foreach (int fork in (int[])[-1, 1])
                {
                    var bolt = Brief(s.Streak($"Bolt {fork}", Up * 11 + diag * 1.1f + cross * (fork * 1.4f), Up * 5.8f, fork > 0 ? 1.7f : 1.1f,
                        fork > 0 ? white : light, 1, Plain), strike + .02f * (fork + 1), .2f);
                    bolt.Look.Image = @"Spells\Lightning3.blp";
                    bolt.Motion.FadeOut = .08f;
                    // A second stroke down the same channel. A blink track would show it before its time.
                    var again = Brief(s.Streak($"Restrike {fork}", Up * 11 + diag * 1.1f + cross * (fork * 1.4f), Up * 5.8f, fork > 0 ? 1.3f : .9f,
                        white, .9f, Plain), strike + .2f + .03f * (fork + 1), .1f);
                    again.Look.Image = @"Spells\Lightning3.blp";
                }
                Flash(s, "Struck", Up * 5.7f, 7.5f, white, strike, .2f);
                Flash(s, "Shaken", chest, 4, light, strike + .05f, .2f);
                Scatter(s, "Block", 10, BevelBlock, Up * 4.3f, 3.2f, 1.6f, .3f, .3f, stone, Masonry, strike + .06f, .85f);
                for (int i = 0; i < 3; i++)
                {
                    float a = Tau * i / 3 + .4f;
                    var fire = s.Add($"Fire {i}", Rect, Polar(a, .3f, 3.9f), 1.1f, 2.1f, i == 1 ? Gilt : new(1, .45f, .12f), Flame,
                        Pose(new(-Sin(a), Cos(a), 0), Up), .9f);
                    fire.Place.Offset = new(0, 0, .95f);
                    Brief(fire, strike + .1f + .05f * i, .95f, .2f).Motion.GrowSeconds = .2f;
                }
                Puffs(s, "Smoke", 5, Up * 4.4f, .5f, 2.1f, Soot, strike + .15f, 1.2f, 1.5f, .75f, true);
                Ripple(s, "Shock", 8.4f, light, strike, .5f);
                hold = 3.1f;
                break;
            }
            case 127: // Lodestar: a star leaves its card, turns overhead and sheds light
            {
                const float born = .45f;
                var high = Up * 3.3f;
                var turn = Upright(s, "Card turn", default);
                turn.Turn.Motion.SpinDegreesPerSecond = 150;
                var lift = Arrive(s.Hub("Card lift", high), -Up * 3, 0, .4f);
                On(lift, turn.Arm);
                foreach (var p in Card(s, "Star card", high, Vector3.UnitY, Up, 2.3f, CardTrump, back))
                {
                    Brief(On(p, lift), 0, born + .05f).Motion.FadeOut = .05f;
                    p.Motion.FadeIn = .06f;
                }
                // The card folds into the star it carried.
                Shred(s, "Star card", high, Vector3.UnitY, Up, 2.3f, 8, born - .05f, 1, true, .3f, false);
                // Six long rays on the three axes and eight short ones between them: a star from every side.
                var spin = Upright(s, "Star turn", default);
                spin.Turn.Motion.SpinDegreesPerSecond = -64;
                var star = s.Hub("Star lift", high);
                star.Motion.Path.AddRange([high, high + Up * .8f]);
                star.Motion.StartAt = born;
                star.Motion.Duration = .6f;
                On(star, spin.Arm);
                var pale = Vector3.Lerp(Gilt, white, .55f);
                Vector3[] axes = [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Up, -Up];
                for (int k = 0; k < axes.Length; k++)
                {
                    float reach = k >= 4 ? 2.2f : 1.6f;
                    Sprout(On(s.Limb($"Ray {k}", high, high + axes[k] * reach, .62f, pale, HonedSteel, kind: FacetedBlade), star), born + .02f * k, .2f, .05f);
                    Sprout(On(s.Limb($"Ray light {k}", high, high + axes[k] * (reach + .12f), .7f, Gilt, Flute, .5f, FacetedBlade), star),
                        born + .02f * k, .2f, .05f);
                }
                for (int k = 0; k < 8; k++)
                {
                    var dir = Vector3.Normalize(new Vector3(k % 2 * 2 - 1, k / 2 % 2 * 2 - 1, k / 4 * 2 - 1));
                    Sprout(On(s.Limb($"Glint {k}", high, high + dir * .95f, .4f, pale, HonedSteel, kind: FacetedBlade), star), born + .1f, .2f, .05f);
                }
                Late(On(s.Light("Heart", high, 2.4f, white, Starburst, .95f), star), born).Motion.FadeIn = .1f;
                Late(On(s.Light("Halo", high, 4.6f, light, Spark, .4f), star), born).Motion.FadeIn = .3f;
                Flash(s, "Born", high, 4, white, born, .2f);
                Fall(s, "Starlight", 16, 1.5f, 3.7f, .7f, light, Gilt, born + .3f, 1.3f, 0, .14f, .42f);
                var ring = Upright(s, "Lesser turn", default);
                ring.Turn.Motion.SpinDegreesPerSecond = 210;
                for (int i = 0; i < 7; i++)
                    Late(On(s.Light($"Lesser {i}", Polar(Tau * i / 7, 1.5f, .45f + .36f * i), 1.3f, i % 2 == 0 ? Gilt : white, Starburst, .95f), ring.Arm),
                        born + .1f + .07f * i).Motion.FadeIn = .12f;
                for (int i = 0; i < 4; i++)
                    Brief(s.Streak($"Shaft {i}", high + Up * .7f, Polar(Tau * i / 4 + .4f, 1.1f, .1f), .9f, i % 2 == 0 ? light : Gilt, .35f), born + .2f, 1.6f, 1)
                        .Motion.FadeIn = .3f;
                Late(s.Floor("Blessing", Up * .08f, 4.6f, light, Wave, .5f), born + .2f).Motion.FadeIn = .3f;
                Ripple(s, "Wish", 5.4f, Gilt, born + .1f, .8f);
                hold = 2.6f;
                break;
            }
            case 128: // Fortune: twelve cards wheel, slow under a pointer and pay out
            {
                const float stop = 1.25f;
                Late(s.Floor("Table", Up * .07f, 5.2f, main, Sundial, .5f), 0).Motion.SwingDegrees = 90;
                var wheel = Upright(s, "Wheel", default);
                wheel.Turn.Motion.SwingDegrees = 600;
                wheel.Turn.Motion.Duration = stop;
                SketchSurface[] lots = [CardSpade, CardDiamond, CardCourt, CardSpade, CardJoker, CardDiamond];
                for (int i = 0; i < 12; i++)
                {
                    // Six hundred degrees later the fifth card stands under the pointer.
                    bool wins = i == 4;
                    float a = Tau * i / 12, t = .02f * i;
                    var radial = Polar(a, 1);
                    var tangent = new Vector3(-radial.Y, radial.X, 0);
                    foreach (var p in Card(s, $"Lot {i}", radial * 1.95f + Up * 1.12f, tangent, Up + radial * .08f, 1.35f, wins ? CardTrump : lots[i % 6], back))
                    {
                        Brief(On(p, wheel.Arm), t, (wins ? stop + .8f : stop + .16f) - t).Motion.FadeOut = .14f;
                        p.Motion.GrowFrom = .2f;
                        p.Motion.GrowSeconds = .1f;
                    }
                }
                var mark = Polar(0, 1.95f);
                var needle = Brief(s.Limb("Pointer", mark + Up * 3.5f, mark + Up * 2.05f, .8f, Gilt, Machined, kind: Cone), 0, stop + .85f, .2f);
                needle.Motion.GrowSeconds = .12f;
                needle.Motion.FadeOut = .15f;
                Brief(s.Light("Pointer gem", mark + Up * 3.6f, 1.3f, white, Starburst, .9f), .05f, stop + .8f, .3f);
                var prize = Brief(s.Light("Prize", mark + Up * 1.12f, 3.2f, Gilt, Spark, .7f), stop, .8f, .3f);
                prize.Motion.GrowSeconds = .12f;
                for (int k = 1; k < 20; k += 2)
                    Flash(s, $"Tick {k}", mark + Up * 1.95f, .9f, Gilt, stop * (1 - Sqrt(1 - k / 20f)), .07f);
                Flash(s, "Lot", mark + Up * 1.12f, 3.4f, Gilt, stop, .3f);
                Brief(s.Add("Lot frame", Torus, mark + Up * 1.12f, 2.1f, 2.1f, Gilt, Runestone, Aim(mark), .85f), stop, .7f, .4f).Shape.Thickness = .03f;
                Brief(s.Streak("Payout", mark + Up * 1.3f, chest, .8f, Gilt, .9f), stop + .12f, .32f, .2f);
                Flash(s, "Fortune", chest, 5, light, stop + .2f, .22f);
                Rays(s, "Luck", 10, chest, 2.7f, .8f, Gilt, main, stop + .2f, .3f);
                Ripple(s, "Spin", 5.4f, main, 0, .5f);
                Ripple(s, "Paid", 6.6f, Gilt, stop + .2f);
                // The winning card has paid: it goes last, and outward.
                Shred(s, "Winner", mark + Up * 1.12f, Vector3.UnitY, Up, 1.35f, 6, stop + .78f, 1.4f);
                for (int i = 0; i < 12; i++)
                {
                    if (i == 4) continue;
                    // Where the wheel left each losing card.
                    var radial = Polar(Tau * i / 12 + 600 * PI / 180, 1);
                    Shred(s, $"Lost {i}", radial * 1.95f + Up * 1.12f, new(-radial.Y, radial.X, 0), Up, 1.35f, 2, stop + .15f + .012f * i, 1,
                        true, .32f, i % 6 == 0);
                }
                hold = 2.75f;
                break;
            }
            case 129: // Reaper: a scythe swings out of a dark card in one full reap
            {
                const float reap = .3f;
                var steel = new Vector3(.84f, .86f, .96f);
                var hand = Up * 1.2f;
                Stain(s, "Shade", 5, new(.02f, .01f, .05f)).Look.Alpha = .6f;
                var omen = Upright(s, "Omen turn", default);
                omen.Turn.Motion.SpinDegreesPerSecond = 100;
                foreach (var p in Card(s, "Omen", Up * 3, diag, cross + Up * .8f, 2.4f, CardTrump, back))
                {
                    Brief(On(p, omen.Arm), 0, 1.3f).Motion.FadeOut = .1f;
                    p.Motion.GrowFrom = .2f;
                    p.Motion.GrowSeconds = .12f;
                }
                var sweep = Upright(s, "Reap", hand);
                sweep.Turn.Motion.StartAt = reap;
                sweep.Turn.Motion.Duration = .3f;
                sweep.Turn.Motion.SwingDegrees = 320;
                var out0 = Polar(.6f, 1);
                var lead = new Vector3(-out0.Y, out0.X, 0);
                SketchPiece Wields(SketchPiece p)
                {
                    Brief(On(p, sweep.Arm), .05f, 1).Motion.FadeOut = .22f;
                    p.Motion.GrowFrom = .1f;
                    p.Motion.GrowSeconds = .17f;
                    return p;
                }
                Wields(s.Limb("Snath", hand - out0 * .5f, hand + out0 * 2.5f, .14f, new(.34f, .24f, .2f), Bark)).Shape.Segments = 6;
                Wields(s.Limb("Collar", hand + out0 * 2.3f, hand + out0 * 2.56f, .22f, Gilt, Machined)).Shape.Segments = 8;
                // The blade leaves the head of the snath, leads the swing and curls back toward the hand.
                var prev = hand + out0 * 2.5f;
                for (int k = 0; k < 5; k++)
                {
                    float u = (k + 1) / 5f;
                    var next = hand + out0 * (2.5f - 1.05f * u * u) + lead * (1.6f * u) + Up * (.1f * u);
                    Wields(s.Limb($"Blade {k}", prev, next, .56f - .09f * k, steel, Forged, kind: k == 4 ? Cone : Cylinder)).Shape.Segments = 6;
                    Wields(s.Streak($"Edge {k}", prev, next, .42f, white, .9f));
                    prev = next;
                }
                Cut(s, "Reap arc", hand, Vector3.UnitX, Vector3.UnitY, 2.7f, 34, 354, white, main, reap, .3f, .55f, 12, .3f);
                Flash(s, "Reaped", chest, 4.6f, light, reap + .16f, .2f);
                Brief(s.Streak("Thread", chest, chest + Up * 2.8f, .5f, light, .65f), reap + .22f, .8f, .2f);
                var soul = Brief(s.Light("Soul", chest, 1, white, Spark, .9f), reap + .22f, .85f);
                soul.Motion.Direction = SketchDirection.Up;
                soul.Motion.Distance = 2.6f;
                for (int k = 0; k < 3; k++)
                {
                    float a = Tau * k / 3 + .5f;
                    var flame = s.Add($"Burn {k}", Rect, Up * 2.6f + Polar(a, .3f), .7f, 1.5f, k == 1 ? light : main, Flame,
                        Pose(new(-Sin(a), Cos(a), 0), Up), .9f);
                    flame.Place.Offset = new(0, 0, .7f);
                    Brief(flame, 1.05f + .04f * k, .55f, .15f);
                }
                for (int i = 0; i < 8; i++)
                {
                    var ash = s.Add($"Ash {i}", Rect, Up * 3 + Polar(i * 2.4f, .7f), .2f, .36f, new(.16f, .13f, .22f), Feather, new(i * 40, 20, i * 77));
                    ash.Look.Blend = SketchBlend.Alpha;
                    Brief(ash, 1.1f + .04f * i, 1).Motion.Ease = SketchEase.Linear;
                    ash.Motion.Direction = SketchDirection.Custom;
                    ash.Motion.CustomDirection = new(0, 0, -1);
                    ash.Motion.Distance = 2.3f;
                    ash.Motion.JitterYards = .15f;
                    ash.Motion.JitterSmooth = true;
                    ash.Motion.JitterSeed = i;
                }
                Ripple(s, "Hush", 5.4f, main, reap + .16f);
                hold = 2.3f;
                break;
            }
            case 130: // Last trump: one colossal card turns in a column of light and breaks
            {
                const float strike = .95f, shatter = 1.6f;
                var centre = Up * 4.1f;
                Stain(s, "Seal", 6.8f, new(.03f, .02f, .06f), 0, Fracture);
                var sigil = Late(s.Floor("Sigil", Up * .1f, 6.4f, Gilt, Sundial, .7f), .05f);
                sigil.Motion.Duration = shatter;
                sigil.Motion.SwingDegrees = 120;
                var great = Upright(s, "Great turn", default);
                great.Turn.Motion.Duration = shatter;
                great.Turn.Motion.SwingDegrees = 200;
                great.Turn.Motion.Ease = SketchEase.Linear;
                var descent = Arrive(s.Hub("Descent", centre), Up * 9, .05f, .34f);
                On(descent, great.Arm);
                foreach (var p in Card(s, "Last trump", centre, Vector3.UnitY, Up, 6.6f, CardTrump, back))
                {
                    Brief(On(p, descent), .05f, shatter - .05f).Motion.FadeOut = .06f;
                    p.Motion.FadeIn = .08f;
                }
                foreach (int edge in (int[])[-1, 1])
                    Brief(On(s.Streak($"Foil {edge}", centre + new Vector3(0, edge * 2.36f, -3.3f), centre + new Vector3(0, edge * 2.36f, 3.3f), .2f, Gilt, .8f, Plain), descent),
                        .1f, shatter - .1f);
                var whirl = Upright(s, "Whirl", default);
                whirl.Turn.Motion.SpinDegreesPerSecond = 300;
                for (int i = 0; i < 14; i++)
                {
                    float a = Tau * i / 7, t = .12f + .035f * i;
                    var radial = Polar(a, 1);
                    var lesser = LooseCard(s, $"Lesser {i}", radial * (2.9f - .05f * i) + Up * (.5f + .32f * i), new(-radial.Y, radial.X, 0),
                        Up + radial * .2f, 1, i % 3 == 0 ? CardTrump : back);
                    Brief(On(lesser, whirl.Arm), t, shatter - t).Motion.FadeOut = .1f;
                    lesser.Motion.GrowFrom = .2f;
                    lesser.Motion.GrowSeconds = .1f;
                }
                var column = Brief(s.Add("Column", Cylinder, Up * 4.6f, 2.4f, 9.2f, light, Flute, default, .5f), strike, .6f, .15f);
                column.Shape.Segments = 24;
                column.Motion.GrowSeconds = .1f;
                column.Look.UvScroll = new(0, -2.2f);
                var core = Brief(s.Add("Column core", Cylinder, Up * 4.6f, .9f, 9.2f, white, Plain, default, .85f), strike, .42f, .1f);
                core.Motion.GrowSeconds = .08f;
                Flash(s, "Judgement", chest, 7.5f, white, strike, .25f);
                Rays(s, "Verdict", 12, chest, 3.4f, .9f, Gilt, light, strike, .35f, .7f);
                Ripple(s, "Called", 6, main, .05f, .5f);
                Ripple(s, "Answered", 9, light, strike, .5f);
                Ripple(s, "Sealed", 7, Gilt, strike + .15f);
                Flash(s, "Break", centre, 6.5f, light, shatter, .25f);
                for (int i = 0; i < 14; i++)
                {
                    var from = centre + new Vector3(0, (i % 4 - 1.5f) * 1.1f, (i / 4 - 1.3f) * 1.6f);
                    var shard = s.Add($"Shard {i}", FacetedBlade, from, .24f + .08f * (i % 3), .95f, i % 2 == 0 ? Gilt : light, Flute, new(i * 37, 40, i * 71), .9f);
                    Arc(shard, from, Polar(i * 2.4f, 3 + .4f * (i % 4), .1f), 1.5f, 10);
                    Brief(shard, shatter + .008f * i, .75f).Motion.SwingDegrees = 220;
                    shard.Motion.FadeOut = .14f;
                }
                Shred(s, "Last trump", centre, Vector3.UnitY, Up, 6.6f, 12, shatter, 3.4f, false, .8f, false);
                hold = 2.65f;
                break;
            }
            case 131: // Card house: two storeys go up round the target and come down
            {
                const float fall = 1.3f;
                var built = new List<Vector3>();
                void Place(string name, Vector3 at, Vector3 across, Vector3 up, SketchSurface face)
                {
                    float t = .05f * built.Count;
                    Dealt(s, name, at, across, up, 1.9f, face, back, Up * 3.4f, t, .09f, fall - t);
                    if (built.Count % 2 == 0) Flash(s, name + " tap", at - Vector3.Normalize(up) * .9f, .8f, white, t + .09f, .07f);
                    built.Add(at);
                }
                for (int i = 0; i < 4; i++)
                {
                    float a = Tau * i / 4 + PI / 4;
                    var radial = Polar(a, 1);
                    var tangent = new Vector3(-radial.Y, radial.X, 0);
                    foreach (int side in (int[])[-1, 1])
                    {
                        var foot = radial * 1.3f + tangent * (side * .62f);
                        var apex = radial * 1.3f + Up * 1.78f;
                        Place($"Wall {i}/{side}", (foot + apex) / 2, radial * side, apex - foot, suits[(i * 2 + side + 1) % 5]);
                    }
                }
                for (int i = 0; i < 4; i++)
                {
                    float a = Tau * i / 4;
                    var radial = Polar(a, 1);
                    Place($"Floor {i}", radial * .72f + Up * 1.86f, new(-radial.Y, radial.X, 0), radial, suits[i]);
                }
                for (int i = 0; i < 4; i++)
                {
                    float a = Tau * i / 4;
                    var radial = Polar(a, 1);
                    var foot = radial * .8f + Up * 1.92f;
                    var apex = Up * 3.56f;
                    Place($"Roof {i}", (foot + apex) / 2, new(-radial.Y, radial.X, 0), apex - foot, suits[i + 1]);
                }
                Stain(s, "Table", 5, new(.02f, .05f, .03f)).Look.Alpha = .5f;
                Ripple(s, "Deal", 4.6f, main, 0, .5f);
                Flash(s, "Breath", Up * 3.6f, 1.6f, Gilt, fall - .22f, .2f);
                Ripple(s, "Whump", 6.6f, light, fall, .5f);
                Puffs(s, "Dust", 6, default, 1.6f, 1.8f, Dust, fall + .05f, .9f, .6f, .4f, true);
                Flash(s, "Down", chest, 4, light, fall + .05f, .2f);
                for (int k = 0; k < built.Count; k++)
                {
                    // Each card tumbles clear and comes apart where it lands.
                    var landed = Polar(k * 2.4f, 1.5f + .45f * (k % 3), .2f);
                    Flutter(s, $"Fallen {k}", built[k], landed, .45f, 1.9f, k % 2 == 0 ? back : suits[k % 5], fall + .006f * k, .62f, k + 90);
                    Shred(s, $"Fallen {k}", landed + Up * .3f, Polar(k * 2.4f + 1.5f, 1), Up, 1.9f, 1, fall + .56f + .006f * k, 1, false, .5f, false);
                }
                Flash(s, "Spent", Up * .5f, 5, Vector3.Lerp(_cardGlow, white, .4f), fall + .58f, .2f);
                hold = 2.5f;
                break;
            }
            case 132: // Jester: the joker springs a two-faced head on a coil
            {
                const float pop = .16f, gone = 1.5f;
                var box = Up * 1.95f;
                var red = new Vector3(.88f, .1f, .14f);
                var green = new Vector3(.1f, .6f, .32f);
                var ink = new Vector3(.08f, .07f, .1f);
                foreach (var p in Card(s, "Joker", box, diag, cross + Up * .45f, 1.7f, CardJoker, back))
                {
                    Brief(p, 0, gone).Motion.FadeOut = .1f;
                    p.Motion.GrowFrom = .3f;
                    p.Motion.GrowSeconds = .1f;
                }
                for (int k = 0; k < 6; k++)
                {
                    var coil = Brief(s.Add($"Coil {k}", Torus, box + Up * (.14f + .28f * k), .66f, .66f, Gilt, Machined), pop + .012f * k, gone - pop, .1f);
                    coil.Shape.Thickness = .15f;
                    coil.Shape.Segments = 16;
                    coil.Motion.GrowSeconds = .09f;
                    coil.Motion.FadeOut = .08f;
                    coil.Motion.JitterYards = .035f;
                    coil.Motion.JitterRate = 9;
                    coil.Motion.JitterSmooth = true;
                    coil.Motion.JitterSeed = k;
                }
                var crown = box + Up * 2.15f;
                var head = s.Hub("Head", crown);
                head.Motion.Path.AddRange([box + Up * .2f, crown + Up * .42f, crown - Up * .16f, crown + Up * .06f, crown]);
                head.Motion.StartAt = pop;
                head.Motion.Duration = .5f;
                SketchPiece Wears(SketchPiece p)
                {
                    Brief(On(p, head), pop, gone - pop).Motion.FadeOut = .1f;
                    return p;
                }
                Wears(s.Ovoid("Face", crown, Up, 1.1f, 1.22f, new(1, .95f, .86f), SketchSurface.Bone));
                Wears(s.Add("Ruff", Torus, crown - Up * .58f, 1.05f, 1.05f, red, Machined)).Shape.Thickness = .3f;
                foreach (int side in (int[])[-1, 1])
                {
                    // Two faces, back to back, so one of them looks at every camera.
                    var look = diag * side;
                    Wears(s.Ovoid($"Nose {side}", crown + look * .55f - Up * .02f, look, .3f, .3f, red, Machined));
                    foreach (int eye in (int[])[-1, 1])
                        Wears(s.Ovoid($"Eye {side}/{eye}", crown + look * .5f + cross * (eye * .23f) + Up * .2f, look, .16f, .19f, ink, Plain));
                    Wears(s.Limb($"Grin {side}", crown + look * .5f - cross * .27f - Up * .27f, crown + look * .5f + cross * .27f - Up * .27f, .08f, ink, Plain))
                        .Shape.Segments = 5;
                    var tip = crown + Up * 1.35f + cross * (side * 1.05f);
                    Wears(s.Limb($"Horn {side}", crown + Up * .4f + cross * (side * .16f), tip, .7f, side > 0 ? red : green, Machined, kind: Cone))
                        .Shape.Segments = 10;
                    Wears(s.Ovoid($"Bell {side}", tip, Up, .32f, .32f, Gilt, Machined));
                    for (int ring = 0; ring < 2; ring++)
                        Flash(s, $"Jingle {side}/{ring}", tip, 1, Gilt, pop + .28f + .3f * ring + .1f * (side + 1), .1f);
                }
                Vector3[] paper = [red, green, Gilt, new(1, .95f, .86f)];
                for (int i = 0; i < 16; i++)
                {
                    var bit = s.Add($"Confetti {i}", Rect, box, .18f, .26f, paper[i % 4], Plain, new(i * 33, 40, i * 71));
                    Arc(bit, box + Up * .3f, Polar(i * 2.4f, 1.2f + 1.3f * (i % 5) / 5f, .05f), 2.3f + .3f * (i % 3), 10);
                    Brief(bit, pop + .01f * i, 1.1f).Motion.Ease = SketchEase.Linear;
                    bit.Motion.FadeOut = .15f;
                    bit.Motion.JitterDegrees = 140;
                    bit.Motion.JitterRate = 3;
                    bit.Motion.JitterSmooth = true;
                    bit.Motion.JitterSeed = i;
                }
                Flash(s, "Pop", box + Up * .4f, 3.4f, white, pop, .14f);
                Rays(s, "Laugh", 8, crown, 1.9f, .5f, Gilt, light, pop + .25f, .25f, .4f);
                Ripple(s, "Sprung", 4.6f, main, pop, .45f);
                Puffs(s, "Poof", 4, box + Up * .9f, .5f, 1.7f, light * .6f, gone - .05f, .5f, .5f, .4f);
                Shred(s, "Joker", box, diag, cross + Up * .45f, 1.7f, 6, gone - .04f, 1.2f, true, .3f);
                hold = 2.05f;
                break;
            }
            case 133: // All in: a stack of chips slams down and rolls away on its edges
            {
                const float push = .78f;
                Vector3[] stakes = [new(.9f, .12f, .16f), new(.12f, .56f, .32f), new(.2f, .2f, .3f), new(1, .95f, .86f)];
                Stain(s, "Felt", 5.8f, new(.02f, .05f, .03f)).Look.Alpha = .6f;
                var sway = s.Hub("Sway", default);
                sway.Motion.JitterDegrees = 2.5f;
                sway.Motion.JitterRate = 7;
                sway.Motion.JitterSmooth = true;
                for (int k = 0; k < 10; k++)
                {
                    float t = .04f * k;
                    var at = Up * (.14f + .24f * k);
                    var drop = On(Arrive(s.Hub($"Stake {k} drop", at), Up * (5 + .2f * k), t, .1f), sway);
                    drop.Motion.Ease = SketchEase.Linear;
                    var chip = s.Add($"Stake {k}", Cylinder, at, 1.5f, .22f, stakes[k % 4], Chip);
                    chip.Shape.Segments = 28;
                    Brief(On(chip, drop), t, push - t).Motion.FadeOut = .03f;
                    Flash(s, $"Clack {k}", at, .9f, white, t + .1f, .06f);
                }
                Flash(s, "Staked", Up * .3f, 4, Gilt, .1f, .16f);
                var stack = Brief(s.Add("Stack light", Cylinder, Up * 1.3f, 1.8f, 2.7f, _cardGlow, Flute, default, .34f), .1f, push - .1f, .4f);
                stack.Shape.Segments = 24;
                stack.Look.UvScroll = new(.4f, -.9f);
                Ripple(s, "Wager", 5, main, .1f, .45f);
                for (int k = 0; k < 8; k++)
                {
                    // Each chip stands on its edge and rolls away from the stack.
                    float a = k * 2.4f + .3f, t = push + .012f * k;
                    var radial = Polar(a, 1);
                    var axle = new Vector3(-radial.Y, radial.X, 0);
                    var travel = s.Hub($"Roll {k} travel", Up * .75f);
                    travel.Motion.Path.AddRange([Up * .75f, radial * (2.7f + .5f * (k % 3)) + Up * .75f]);
                    travel.Motion.StartAt = t;
                    travel.Motion.Duration = .75f;
                    var roll = s.Hinge($"Roll {k}", Up * .75f, axle);
                    roll.Mount.Place.Parent = travel.Name;
                    roll.Turn.Motion.SpinDegreesPerSecond = 430;
                    var chip = s.Add($"Rolling {k}", Cylinder, Up * .75f, 1.5f, .22f, stakes[k % 4], Chip, Aim(axle));
                    chip.Shape.Segments = 28;
                    Brief(On(chip, roll.Arm), t, .92f).Motion.FadeOut = .05f;
                    var charge = Brief(On(s.Add($"Rolling light {k}", Torus, Up * .75f, 1.58f, 1.58f, _cardGlow, Runestone, Aim(axle), .7f), roll.Arm), t, .92f);
                    charge.Shape.Thickness = .035f;
                    charge.Shape.Segments = 28;
                    // It rolls out its wager and goes up in its own light.
                    Flash(s, $"Cashed {k}", radial * (2.7f + .5f * (k % 3)) + Up * .75f, 2, Vector3.Lerp(_cardGlow, white, .4f), t + .9f, .16f);
                }
                Flash(s, "All in", Up * .8f, 5, Gilt, push, .2f);
                Rays(s, "Glitter", 10, Up * .6f, 2.8f, .9f, Gilt, light, push, .3f, .4f);
                Ripple(s, "Push", 7, light, push, .5f);
                Scatter(s, "Coin", 8, Cylinder, Up * .5f, 2.4f, 1.6f, .3f, .05f, Gilt, Mint, push + .02f, .7f);
                hold = 2.05f;
                break;
            }
            default: // Waterfall: a deck pours down in a ribbon, heaps and bursts back up
            {
                const float burst = 1.5f;
                var top = Up * 6.3f;
                var tilt = cross + Up * .35f;
                for (int k = 0; k < 5; k++)
                {
                    var deck = LooseCard(s, $"Deck {k}", top + Up * (.05f * k), diag, tilt, 1.5f, back);
                    Brief(deck, 0, burst - .04f * (4 - k)).Motion.GrowFrom = .2f;
                    deck.Motion.GrowSeconds = .1f;
                    deck.Motion.FadeOut = .08f;
                }
                Brief(s.Light("Deck light", top, 2.6f, Gilt, Spark, .6f), 0, burst, .3f);
                for (int i = 0; i < 26; i++)
                {
                    float a = i * 2.4f, t = .12f + .045f * i;
                    var land = Polar(a, .25f + 1.15f * Sqrt(i % 9 / 9f), .08f + .03f * (i % 5));
                    var card = LooseCard(s, $"Pour {i}", top, Polar(a, 1), Up + Polar(a + 1.5f, .5f), 1.25f, i % 2 == 0 ? back : suits[i % 5]);
                    for (int j = 0; j <= 10; j++)
                    {
                        float u = j / 10f;
                        card.Motion.Path.Add(Vector3.Lerp(top, land, u) + cross * (.6f * Sin(Tau * u * .9f) * (1 - .3f * u)));
                    }
                    Brief(card, t, .5f).Motion.Ease = SketchEase.Linear;
                    card.Motion.FadeOut = .04f;
                    card.Motion.JitterDegrees = 70;
                    card.Motion.JitterRate = 3;
                    card.Motion.JitterSmooth = true;
                    card.Motion.JitterSeed = i;
                }
                for (int i = 0; i < 10; i++)
                {
                    float a = i * 2.4f, turn = a * 1.7f, t = .62f + .07f * i;
                    var lie = LooseCard(s, $"Heap {i}", Polar(a, .3f + .9f * (i % 4) / 4f, .06f + .025f * i), Polar(turn, 1),
                        new(-Sin(turn), Cos(turn), .14f), 1.25f, i % 2 == 0 ? suits[i % 5] : back);
                    Brief(lie, t, burst - t).Motion.FadeIn = .05f;
                    lie.Motion.FadeOut = .04f;
                }
                Shred(s, "Heap", Up * .35f, diag, cross, 2.6f, 16, burst, 2.6f, false, .75f);
                Stain(s, "Table", 4.6f, new(.02f, .05f, .03f)).Look.Alpha = .5f;
                Ripple(s, "Pour", 4.4f, main, .3f, .6f);
                Flash(s, "Burst", Up * .5f, 4.6f, light, burst, .2f);
                Rays(s, "Spray", 8, Up * .5f, 2.4f, 1.1f, Gilt, light, burst, .3f, .4f);
                Ripple(s, "Splash", 6.4f, light, burst);
                hold = 2.6f;
                break;
            }
        }
        s.Hold(hold);
        return s.Doc;
    }
}
