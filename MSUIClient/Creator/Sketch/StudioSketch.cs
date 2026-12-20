using System.Numerics;
using MSUIClient.Engine.UI;

namespace MSUIClient.Creator.Sketch;

// Parametric groups of normal, named Sketch pieces. Both the preview and export use SketchWriter.
public static partial class StudioSketch
{
    public static SketchDoc Hammer(StudioPlan plan)
    {
        var doc = new SketchDoc { Stage = "cast", FlightPath = plan.Path };
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var metal = new Vector3(.93f, .60f, .24f);
        var stone = Vector3.Lerp(main, new Vector3(.34f, .48f, .62f), .53f);
        SketchPiece Part(string name, SketchShapeKind kind, Vector3 at, float width, float height,
            Vector3 tint, SketchSurface surface = SketchSurface.Runestone, float? glow = null)
        {
            var p = doc.AddPiece(kind);
            p.Name = name;
            p.Shape.Width = width;
            p.Shape.Height = height;
            p.Place.Facing = SketchFacing.VerticalForward;
            p.Place.Origin = at;
            p.Look.Surface = surface;
            p.Look.Colour = tint;
            p.Look.Blend = glow.HasValue ? SketchBlend.Additive : SketchBlend.Alpha;
            p.Look.Alpha = glow ?? 1;
            p.Motion.Mode = SketchTravelMode.ToTarget;
            p.Motion.Speed = plan.Speed;
            p.Motion.Duration = 1;
            p.Motion.FadeOut = 0;
            return p;
        }
        const SketchShapeKind block = SketchShapeKind.BevelBlock, round = SketchShapeKind.Cylinder;
        const float grip = World.Units.SpellMissileLaw.SwingGrip;
        Part("Totem", round, new(0,0,-grip/2), .18f, grip + .22f, metal);
        Part("Spirit column", round, new(0,0,-grip/2), .194f, grip, main, SketchSurface.Plasma, .81f)
            .Look.UvScroll = new(.2f,-.87f);
        for (int i = 0; i < 8; i++)
        {
            float z = -.52f - .37f*i;
            Part($"Binding {i}", round, new(0,0,z), .29f, .109f, metal);
            Part($"Seal {i}", round, new(0,0,z+.07f), .255f, .034f, light, SketchSurface.Runestone, 1);
        }
        Part("Spirit gem", SketchShapeKind.Sphere, new(0,0,-grip-.11f), .28f, .36f, light, SketchSurface.Plasma, 1);
        Part("Storm stone", block, Vector3.Zero, 1.52f, .84f, stone);
        Part("Runic inlay", block, Vector3.Zero, 1.54f, .86f, light, SketchSurface.ThunderSigil, .97f);
        for (int s = -1; s <= 1; s += 2)
        {
            Part($"Gilt {s}", block, new(s*.63f,0,0), .13f, .95f, metal);
            Part($"Core seam {s}", block, new(s*.745f,0,0), .098f, .9f, light, SketchSurface.Runestone, 1);
            Part($"Cap {s}", block, new(s*.91f,0,0), .26f, 1.02f, stone);
            var rim = Part($"Storm rim {s}", block, new(s*1.04f,0,0), .049f, .85f, main, SketchSurface.Plasma, .98f);
            rim.Look.UvScroll = new(.35f, .24f);
            if (plan.Trail)
            {
                rim.Extras.Trail.Preset = SketchTrailPreset.Glow;
                rim.Extras.Trail.Length = .29f * plan.Wake;
                rim.Extras.Trail.Colour = main;
            }
            var aura = Part($"Spirit light {s}", SketchShapeKind.Disc, new(.89f*s,0,0), 2.16f, 2.16f,
                main, SketchSurface.Smoke, .38f * plan.Halo);
            aura.Place.Facing = SketchFacing.FaceCamera;
            if (plan.Lightning)
            {
                var arc = Part($"Fork {s}", SketchShapeKind.Beam, new(s*.44f,0,-.69f), 1.84f, .6f, light,
                    SketchSurface.Plain, .87f);
                arc.Place.Facing = SketchFacing.Custom;
                arc.Place.CustomEuler = new(0, -53*s, 0);
                arc.Look.Image = @"Spells\Lightning3.blp";
                arc.Motion.FlashEvery = .14f;
                arc.Motion.FlashOn = .065f;
                arc.Motion.JitterDegrees = 14;
                arc.Motion.JitterSeed = 8+s;
            }
        }
        var sparks = Part("Static", SketchShapeKind.Disc, Vector3.Zero, 3, 3, main, SketchSurface.Smoke, .27f * plan.Halo);
        sparks.Place.Facing = SketchFacing.FaceCamera;
        sparks.Extras.Sparks.Preset = SketchSparkPreset.Crackle;
        sparks.Extras.Sparks.Colour = light;
        sparks.Extras.Sparks.Rate = 31;
        sparks.Extras.Sparks.Size = 1.8f;
        sparks.Extras.Sparks.Speed = 2;
        ApplyIntensity(doc, plan);
        return doc;
    }

    public static SketchDoc Orb(StudioPlan plan)
    {
        var doc = new SketchDoc { Stage = "cast", FlightPath = plan.Path, FlightTuning = plan.Motion };
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        SketchPiece Piece(string name, SketchShapeKind kind, float width, float height, Vector3 colour)
        {
            var p = doc.AddPiece(kind);
            p.Name = name;
            p.Shape.Width = width;
            p.Shape.Height = height;
            p.Place.Origin = Vector3.Zero;
            p.Look.Colour = colour;
            p.Motion.Mode = SketchTravelMode.ToTarget;
            p.Motion.Speed = plan.Speed;
            p.Motion.Duration = 1;
            p.Motion.FadeOut = 0;
            return p;
        }

        SketchPiece Aura(string name, float size, SketchSurface surface, Vector3 colour, float alpha)
        {
            var p = Piece(name, SketchShapeKind.Disc, size, size, colour);
            p.Place.Facing = SketchFacing.FaceCamera;
            p.Look.Surface = surface;
            p.Look.Alpha = alpha;
            return p;
        }

        var ink = Vector3.Lerp(main * .13f, new Vector3(.025f,.008f,.09f), .48f);
        bool curved = plan.Path != 0;
        bool sharp = plan.Path >= World.Units.SpellFlightPath.Zigzag;
        float streakLength = plan.Wake * (sharp ? .23f : curved ? .46f : 1);
        var shadow = Aura("Penumbra", 1.34f, SketchSurface.Veil, ink, .88f);
        shadow.Look.Blend = SketchBlend.Alpha;
        if (plan.Trail)
        {
            for (int i = 0; i < 3; i++)
            {
                var tail = Piece($"Wake {i}", SketchShapeKind.Beam, (5.5f - i*.4f) * streakLength, 2.1f - i*.32f,
                    i == 0 ? ink : i == 1 ? main : light);
                tail.Place.Facing = SketchFacing.VerticalForward;
                tail.Place.Offset = new(-tail.Shape.Width*.46f, 0, 0);
                tail.Look.Surface = SketchSurface.Wake;
                tail.Look.Alpha = i == 2 ? .78f : .96f;
                if (i == 0) tail.Look.Blend = SketchBlend.Alpha;
                tail.Motion.SpinDegreesPerSecond = i == 1 ? -360 : 360;
                tail.Motion.SpinAboutForward = true;
            }
            // Free streaks ride a turning hub. Vary the lengths and radii so they pass
            // behind one another during the flight rather than reading as parallel rails.
            var swirl = Piece("Vortex", SketchShapeKind.Disc, .03f, .03f, main);
            swirl.Place.Facing = SketchFacing.VerticalForward;
            swirl.Look.Alpha = 0;
            swirl.Motion.SpinDegreesPerSecond = 360;
            swirl.Motion.SpinAboutForward = true;
            for (int i = 0; i < 7; i++)
            {
                var streak = Piece($"Wisp {i}", SketchShapeKind.Beam, (2.2f + .35f*i)*streakLength,
                    .1f + .09f*(i%3), i%3 == 0 ? light : main);
                streak.Place.Parent = swirl.Name;
                streak.Look.Surface = SketchSurface.Spark;
                streak.Place.Facing = SketchFacing.Custom;
                streak.Place.CustomEuler = new(i*137.5f, 3 + i%4, 7 - i%4);
                streak.Place.Offset = new(-streak.Shape.Width*.61f, 0, .25f + .11f*(i%4));
                streak.Look.Alpha = .84f;
                if (curved && i is 0 or 3)
                {
                    streak.Extras.Trail.Preset = SketchTrailPreset.ThinWhite;
                    streak.Extras.Trail.Length = .44f * plan.Wake;
                    streak.Extras.Trail.Colour = main;
                }
            }
        }
        var body = Piece("Molten heart", SketchShapeKind.Sphere, .92f, .92f, main);
        body.Shape.Segments = 32;
        body.Look.Surface = SketchSurface.Plasma;
        body.Look.Blend = SketchBlend.Alpha;
        body.Look.UvScroll = new(-.61f, 0);
        var core = Piece("Heart", SketchShapeKind.Sphere, .94f, .94f, light);
        core.Look.Image = plan.Core switch
        {
            1 => @"Spells\Frost3.blp", 2 => @"Spells\LavaLump.blp",
            3 => @"Spells\CrystalBall.blp", _ => @"Spells\LightningBall.blp"
        };
        core.Look.UvScroll = new(.65f, .26f);
        core.Look.Alpha = .22f;
        if (plan.Trail)
        {
            core.Extras.Trail.Preset = SketchTrailPreset.Glow;
            core.Extras.Trail.Length = (sharp ? .29f : curved ? .56f : .34f)*plan.Wake;
            core.Extras.Trail.Colour = main;
        }
        var shell = Piece("Veil", SketchShapeKind.Sphere, 1.04f, 1.04f, main);
        shell.Look.Image = plan.Core switch
        {
            1 => @"Spells\Shockwave_Ice1.blp", 2 => @"Spells\Fire1.blp",
            3 => @"Spells\ShadowRing.blp", _ => @"Spells\Lightning4.blp"
        };
        shell.Look.UvScroll = new(-.8f, .6f);
        shell.Look.Alpha = .32f;
        shell.Extras.Sparks.Preset = plan.Core switch
        {
            1 => SketchSparkPreset.Sparkle, 2 => SketchSparkPreset.Embers,
            3 => SketchSparkPreset.Motes, _ => SketchSparkPreset.Crackle
        };
        shell.Extras.Sparks.Colour = light;
        shell.Extras.Sparks.Rate = 42;
        shell.Extras.Sparks.Size = 2.5f;
        shell.Extras.Sparks.Speed = 1.8f;

        Aura("Crown", 1.18f, SketchSurface.Corona, main, .92f);
        Aura("Rim", 1.09f, SketchSurface.Corona, light, .83f);
        Aura("Glint", 2.5f, SketchSurface.Starburst, light, .6f * plan.Halo);
        Aura("Haze", 2.7f, SketchSurface.Smoke, main, .21f * plan.Halo);
        if (plan.Fins > 0)
        {
            var hub = Piece("Orbit", SketchShapeKind.Disc, .04f, .04f, main);
            hub.Look.Alpha = hub.Look.Glow = 0;
            hub.Place.Facing = SketchFacing.VerticalForward;
            hub.Motion.SpinAboutForward = true;
            hub.Motion.SpinDegreesPerSecond = 360 * plan.Spin;
            for (int i = 0; i < plan.Fins; i++)
            {
                var fin = plan.Satellite switch
                {
                    1 => Piece($"Star {i + 1}", SketchShapeKind.Star, .56f, .56f, light),
                    2 => Piece($"Shard {i + 1}", SketchShapeKind.Cone, .22f, .8f, main),
                    _ => Piece($"Moon {i + 1}", SketchShapeKind.Crescent, .84f, 1.13f, light)
                };
                fin.Place.Parent = hub.Name;
                fin.Place.Facing = SketchFacing.Custom;
                fin.Place.CustomEuler = new(45 + 360f * i / plan.Fins, -12, 21);
                fin.Place.Offset = new(-.24f, 0, .89f * plan.Orbit);
                fin.Place.MirrorX = true;
                fin.Shape.Thickness = .29f;
                fin.Shape.Softness = .32f;
                fin.Look.Glow = .78f;
                if (plan.Satellite == 2) fin.Look.Image = core.Look.Image;
                if (plan.Satellite != 0) continue;
                fin.Look.Surface = SketchSurface.Edge;
                for (int j = 1; j <= 2; j++)
                {
                    var echo = Piece($"Slipstream {i}-{j}", SketchShapeKind.Crescent, .86f, 1.12f, main);
                    echo.Look.Surface = SketchSurface.Edge;
                    echo.Look.Alpha = .56f / j;
                    echo.Place = fin.Place.Clone();
                    echo.Place.CustomEuler.X -= Math.Sign(plan.Spin)*j*12;
                    echo.Place.Offset.X -= j*.13f;
                }
            }
        }
        if (plan.Lightning)
            for (int i = 0; i < 6; i++)
            {
                float reach = 1.36f + .19f * (i % 4);
                var arc = Piece($"Arc {i + 1}", SketchShapeKind.Beam, reach, .5f, i%2 == 0 ? light : main);
                arc.Look.Image = @"Spells\Lightning3.blp";
                arc.Place.Facing = SketchFacing.Custom;
                arc.Place.CustomEuler = new(0, -60 + 20 * i, 51 * i);
                arc.Place.Offset = new(reach * .5f, 0, 0);
                arc.Motion.FlashEvery = .11f + .009f * i;
                arc.Motion.FlashOn = .039f;
                arc.Motion.StartAt = i*.011f;
                arc.Motion.Duration = 1 - arc.Motion.StartAt;
                arc.Motion.JitterDegrees = 180;
                arc.Motion.JitterRate = 1 / arc.Motion.FlashEvery;
                arc.Motion.JitterSeed = 60 + i;
            }
        ApplyIntensity(doc, plan);
        return doc;
    }

    public static SketchDoc Landing(StudioPlan plan)
    {
        if (plan.Sculpture is { } sculpt) return SculptImpact(plan, sculpt);
        if (plan.Burst >= 31) return SetPieceLanding(plan);
        if (plan.Burst >= 4) return ShapedLanding(plan);
        var doc = new SketchDoc { Stage = "impact" };
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        bool smash = plan.Burst == 1, rise = plan.Burst == 3;
        SketchPiece Floor(string name, SketchSurface surface, float size, float z, Vector3 colour, float duration)
        {
            var p = doc.AddPiece(SketchShapeKind.Disc);
            p.Name = name;
            p.Shape.Width = p.Shape.Height = size;
            p.Place.Facing = SketchFacing.Flat;
            p.Place.Origin = new(0, 0, z);
            p.Look.Surface = surface;
            p.Look.Colour = colour;
            p.Motion.Duration = duration;
            p.Motion.EndAtDuration = true;
            p.Motion.FadeOut = duration*.66f;
            return p;
        }
        var burn = Floor("Scorch", SketchSurface.Veil, smash ? 6.3f : 3.8f, .13f,
            new Vector3(.035f,.015f,.055f), 1.17f);
        burn.Look.Blend = SketchBlend.Alpha;
        burn.Look.Alpha = rise ? .5f : .98f;
        if (smash)
        {
            var cracks = Floor("Rift", SketchSurface.Fracture, 5.9f, .18f, main, 1.12f);
            cracks.Motion.FadeIn = .09f;
            Floor("Magma", SketchSurface.Fracture, 5.9f, .19f, light, .54f);
            for (int i = 0; i < 10; i++)
            {
                float a = i*2.4f;
                var rock = doc.AddPiece(SketchShapeKind.Cone);
                rock.Name = $"Obsidian {i}";
                rock.Shape.Segments = 6;
                rock.Shape.Width = .19f + .06f*(i%4);
                rock.Shape.Height = .51f + .18f*(i%3);
                rock.Look.Surface = SketchSurface.Plasma;
                rock.Look.Blend = SketchBlend.Alpha;
                rock.Look.Colour = main * .6f;
                rock.Place.Facing = SketchFacing.Custom;
                rock.Place.CustomEuler = new(i*15, 30, i*137);
                var dir = new Vector3(MathF.Cos(a), MathF.Sin(a), 0);
                rock.Place.Origin = dir*.54f;
                rock.Motion.StartAt = .02f*(i%4);
                rock.Motion.Duration = .49f + .08f*(i%4);
                rock.Motion.EndAtDuration = true;
                rock.Motion.SwingDegrees = 227;
                for (int k = 0; k <= 8; k++)
                {
                    float t = k/8f;
                    rock.Motion.Path.Add(rock.Place.Origin + dir*(t*(1.45f + i%3*.46f))
                        + Vector3.UnitZ*(4*t*(1-t)*(.59f + .27f*(i%4))));
                }
            }
        }
        for (int i = 0; i < 2; i++)
        {
            var ring = doc.AddPiece(SketchShapeKind.Ring);
            ring.Name = i == 0 ? "Wave" : "Echo";
            ring.Shape.Width = ring.Shape.Height = smash ? 7.7f : 4.3f;
            ring.Look.Surface = SketchSurface.Wave;
            ring.Shape.Thickness = i == 0 ? .085f : .035f;
            ring.Shape.Softness = .65f;
            ring.Look.Colour = i == 0 ? main : light;
            ring.Place.Facing = SketchFacing.Flat;
            ring.Place.Origin = new(0, 0, .26f + .045f * i);
            ring.Motion.StartAt = .12f * i;
            ring.Motion.GrowFrom = .08f;
            ring.Motion.Duration = rise ? 1.1f : .63f;
            ring.Motion.FadeOut = .47f;
            ring.Motion.EndAtDuration = true;
            if (rise) { ring.Motion.Direction = SketchDirection.Up; ring.Motion.Distance = 2.3f; }
        }
        var flash = doc.AddPiece(SketchShapeKind.Disc);
        flash.Name = "Flare";
        flash.Place.Facing = SketchFacing.FaceCamera;
        flash.Place.Origin = new(0, 0, smash ? .3f : 1.1f);
        flash.Look.Colour = light;
        flash.Shape.Width = flash.Shape.Height = 3.8f;
        flash.Look.Surface = SketchSurface.Starburst;
        flash.Motion.EndAtDuration = true;
        flash.Shape.Softness = 1;
        flash.Extras.Glow.Radius = .75f;
        flash.Motion.Duration = flash.Motion.FadeOut = .33f;
        flash.Extras.Sparks.Preset = rise ? SketchSparkPreset.Motes : SketchSparkPreset.Embers;
        flash.Extras.Sparks.Colour = main;
        flash.Extras.Sparks.Rate = 55;
        flash.Extras.Sparks.Speed = 3;

        for (int i = 0; i < 12; i++)
        {
            float a = i * 137.508f, r = a * MathF.PI / 180;
            var ray = doc.AddPiece(rise ? SketchShapeKind.Star : SketchShapeKind.Beam);
            ray.Name = $"Ray {i + 1}";
            ray.Look.Colour = i % 3 == 0 ? light : main;
            ray.Motion.StartAt = .032f * (i % 5);
            ray.Motion.Duration = (rise ? .95f : .39f) + .04f * (i % 4);
            ray.Motion.EndAtDuration = true;
            ray.Motion.FadeOut = ray.Motion.Duration * .75f;
            ray.Motion.GrowFrom = .14f;
            if (rise)
            {
                ray.Shape.Width = ray.Shape.Height = .26f;
                ray.Place.Facing = SketchFacing.FaceCamera;
                ray.Place.Origin = new(MathF.Cos(r), MathF.Sin(r), .12f);
                ray.Motion.Direction = SketchDirection.Up;
                ray.Motion.Distance = 1.8f + .11f * i;
                ray.Motion.OrbitRadius = .4f;
                ray.Motion.OrbitTurnsPerSecond = .7f;
                continue;
            }
            ray.Shape.Width = 1.7f + .34f * (i % 4);
            ray.Shape.Height = .44f;
            ray.Look.Image = @"Spells\Lightning3.blp";
            ray.Place.Origin = new(0, 0, smash ? .32f : 1.05f);
            ray.Place.Facing = SketchFacing.Custom;
            ray.Place.CustomEuler = new(0, smash ? -3 : -62 + i * 10, a);
            ray.Place.Offset = new(ray.Shape.Width * .5f, 0, 0);
            if (smash)
            {
                ray.Look.Image = null;
                ray.Look.Surface = SketchSurface.Wake;
                ray.Place.CustomEuler = new(0, 8 + i%4*9, a);
                ray.Place.Offset.X *= -1;
                ray.Shape.Height = .75f;
            }
            if (!smash)
            {
                ray.Motion.FlashEvery = .14f;
                ray.Motion.FlashOn = .085f;
                ray.Motion.JitterDegrees = 22;
                ray.Motion.JitterSeed = i;
            }
        }
        foreach (var piece in doc.Pieces)
        {
            piece.Place.Scale *= plan.Reach;
            piece.Motion.Duration *= plan.Afterglow;
            piece.Motion.FadeOut *= plan.Afterglow;
        }
        ApplyIntensity(doc, plan);
        return doc;
    }

    private static void ApplyIntensity(SketchDoc doc, StudioPlan plan)
    {
        foreach (var piece in doc.Pieces)
        {
            if (piece.Look.Blend == SketchBlend.Additive)
            {
                piece.Look.Alpha = Math.Min(1, piece.Look.Alpha * plan.Intensity);
                piece.Look.Colour = Vector3.Min(Vector3.One, piece.Look.Colour * MathF.Sqrt(plan.Intensity));
            }
            if (piece.Extras.Sparks.Rate is float rate)
                piece.Extras.Sparks.Rate = rate * plan.Intensity * plan.Scatter;
        }
    }
}
