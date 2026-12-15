using System.Numerics;
using MSUIClient.Engine.UI;
using MSUIClient.World.Units;
using static MSUIClient.Creator.Sketch.SketchShapeKind;
using static MSUIClient.Creator.Sketch.SketchSurface;

namespace MSUIClient.Creator.Sketch;

public static partial class StudioSketch
{
    // All parts are ordinary, individually editable Sketch pieces. Only the light
    // pulse changes size on a projection. Its silhouette is full size on frame one.
    private sealed class Conjuration(StudioPlan plan)
    {
        public readonly SketchDoc Doc = new() { Stage = "cast", FlightPath = plan.Path };

        public SketchPiece Part(string name, SketchShapeKind kind, Vector3 at, float w, float h,
            Vector3 tint, SketchSurface surface = Runestone, float? glow = null, float pitch = 0)
        {
            var p = Doc.AddPiece(kind);
            p.Name = name;
            p.Shape.Width = w;
            p.Shape.Height = h;
            p.Place.Origin = at;
            p.Place.Facing = SketchFacing.Custom;
            p.Place.CustomEuler = new(0, pitch, 0);
            p.Look.Surface = surface;
            p.Look.Colour = tint;
            p.Look.Blend = glow.HasValue ? SketchBlend.Additive : SketchBlend.Alpha;
            p.Look.Alpha = glow ?? 1;
            if (plan.CustomFlight)
            {
                p.Motion.Mode = SketchTravelMode.ToTarget;
                p.Motion.Speed = plan.Speed;
                p.Motion.Duration = 1;
                p.Motion.FadeOut = 0;
            }
            else
            {
                p.Motion.EndAtDuration = true;
                p.Motion.Duration = 1.25f + (Doc.RifleTiming ? SpellMissileLaw.RifleBeat - SpellMissileLaw.ProjectionBeat : 0);
                p.Motion.FadeIn = .12f;
                p.Motion.FadeOut = .4f;
            }
            return p;
        }

        public SketchPiece Stroke(string name, Vector3 a, Vector3 b, float width, Vector3 tint,
            float? glow = null, SketchShapeKind kind = Cylinder)
        {
            var d = b - a;
            var p = Part(name, kind, (a+b)/2, width, d.Length(), tint, Runestone, glow,
                MathF.Atan2(d.X, d.Z) * 180 / MathF.PI);
            p.Place.CustomEuler.X = -MathF.Atan2(d.Y, MathF.Sqrt(d.X*d.X + d.Z*d.Z)) * 180 / MathF.PI;
            return p;
        }

        public SketchPiece Light(string name, Vector3 at, float diameter, Vector3 tint, SketchSurface surface, float opacity)
        {
            var p = Part(name, Disc, at, diameter, diameter, tint, surface, opacity * plan.Halo);
            p.Place.Facing = SketchFacing.FaceCamera;
            return p;
        }

        public void Dust(SketchPiece p, Vector3 tint)
        {
            var sparks = p.Extras.Sparks;
            sparks.Preset = plan.Bow ? SketchSparkPreset.Sparkle : SketchSparkPreset.Embers;
            sparks.Colour = tint;
            sparks.Size = 1.6f;
            sparks.Rate = 36;
            sparks.Speed = 2;
        }
    }

    public static SketchDoc Projection(StudioPlan plan)
    {
        var c = new Conjuration(plan);
        c.Doc.RifleTiming = plan.Path == SpellFlightPath.ForgeAbove;
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var gold = new Vector3(1, .63f, .23f);
        var tip = Vector3.UnitX * SpellMissileLaw.ProjectionTip(plan.Path);
        if (!SpellMissileLaw.IsHunter(plan.Path))
            Crown(c, plan, main, light);
        else if (plan.Bow)
        {
            var moon = Vector3.Lerp(light, new(.28f, 1, .63f), .55f);
            Vector3[] curve = [new(.36f,0,0), new(.54f,0,.62f), new(.37f,0,1.26f),
                new(-.15f,0,1.89f), new(-.98f,0,2.41f), new(-.81f,0,2.85f)];
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 Flip(Vector3 v) => v with { Z = s*v.Z };
                for (int j = 1; j < curve.Length; j++)
                {
                    var a = Flip(curve[j-1]);
                    var b = Flip(curve[j]);
                    float width = .32f - .042f*j;
                    c.Stroke($"Moonwood {s}/{j}", a, b, width, moon);
                    c.Stroke($"Silver thread {s}/{j}", a, b, width+.022f, main, .69f);
                    c.Part($"Knot {s}/{j}", Sphere, b, width+.07f, width+.07f, gold);
                    if (j < 4)
                    {
                        var end = b + new Vector3(.38f,0,.54f*s);
                        c.Stroke($"Wing {s}/{j}", a, end, width, moon, .88f, Cone);
                        c.Light($"Starlight {s}/{j}", end, .82f, light, Starburst, .98f);
                    }
                }
                var silk = c.Stroke($"Silk {s}", new(-1.85f,0,0), Flip(curve[4]), .038f, light, 1);
                silk.Motion.Duration = SpellMissileLaw.ProjectionBeat;
                silk.Motion.FadeOut = .044f;
                c.Light($"Pole star {s}", Flip(curve[5]), 1.3f, light, Starburst, 1);
            }
            var released = c.Stroke("Released silk", curve[4], curve[4] with { Z = -curve[4].Z }, .036f, light, 1);
            released.Motion.StartAt = SpellMissileLaw.ProjectionBeat;
            released.Motion.Duration -= released.Motion.StartAt;
            released.Motion.FadeIn = .03f;
            var ray = c.Stroke("Moonbeam", new(-1.85f,0,0), tip, .11f, moon, 1);
            var point = c.Stroke("Star point", tip-Vector3.UnitX*.55f, tip, .48f, light, 1, Cone);
            ray.Motion.Duration = point.Motion.Duration = SpellMissileLaw.ProjectionBeat;
            ray.Motion.FadeOut = point.Motion.FadeOut = .028f;
            c.Light("Lunar heart", curve[0], 2.4f, main, Corona, .82f);
            c.Part("Heartstone", Sphere, curve[0], .56f, .66f, moon, Plasma, 1);
        }
        else
        {
            var basalt = new Vector3(.47f, .35f, .33f);
            c.Part("Mountain crest", BevelBlock, new(-1.58f,0,-.33f), 1.88f, .72f, basalt, pitch: -20);
            c.Part("Gilded heel", BevelBlock, new(-2.4f,0,-.62f), .24f, 1.09f, gold, pitch: -20);
            c.Part("Forge", BevelBlock, new(-.45f,0,0), 1.54f, 1.03f, basalt);
            c.Part("Maker's seal", BevelBlock, new(-.45f,0,0), 1.56f, 1.06f, light, ThunderSigil, 1);
            c.Part("Chimney", BevelBlock, new(-.75f,0,.63f), .42f, .45f, gold, pitch: 22);
            c.Part("Sunstone", Sphere, new(-.75f,0,.88f), .36f, .4f, main, Plasma, 1);
            c.Stroke("Bronze spine", new(-.23f,0,-.23f), new(-.57f,0,-1.04f), .39f, gold);
            c.Part("Obsidian", Cylinder, new(1.8f,0,0), .66f, 3.53f, basalt, pitch: 90);
            c.Part("Molten seam", Cylinder, new(1.8f,0,0), .68f, 3.56f, main, Plasma, .97f, 90)
                .Look.UvScroll = new(.18f, -.91f);
            foreach (float x in new[] { -1.16f, .27f, .66f, 2.49f, 2.92f, 3.46f })
            {
                float w = x < .3f ? 1.22f : x > 2.8f ? 1.06f : .89f;
                c.Part($"Gilt {x}", Cylinder, new(x,0,0), w, .22f, gold, pitch: 90);
                c.Part($"Ember {x}", Cylinder, new(x+.13f,0,0), w*.94f, .06f, light, Runestone, 1, 90);
            }
            c.Part("Crown", Cylinder, new(3.18f,0,0), .93f, .54f, basalt, pitch: 90);
            for (int s = -1; s <= 1; s += 2)
                c.Part($"Sun rail {s}", BevelBlock, new(1.59f,0,s*.36f), 2.2f, .086f, light, Runestone, 1);
            c.Light("Furnace", new(-.45f,0,0), 2.65f, main, Smoke, .5f);
            c.Part("Ring of fire", Torus, tip, 1.4f, 1.4f, main, Plasma, 1, 90).Shape.Thickness = .065f;
        }
        c.Dust(c.Light("Gather", tip, 2.25f, main, Smoke,
            SpellMissileLaw.IsHunter(plan.Path) ? .77f : .16f), light);
        var flash = c.Light("Release", tip, 3.9f, light, Starburst, 1);
        flash.Motion.StartAt = (c.Doc.RifleTiming ? SpellMissileLaw.RifleBeat : SpellMissileLaw.ProjectionBeat) - .085f;
        flash.Motion.Duration = .31f;
        flash.Motion.GrowFrom = .18f;
        flash.Motion.FadeIn = .065f;
        flash.Motion.FadeOut = .22f;
        ApplyIntensity(c.Doc, plan);
        return c.Doc;
    }

    public static SketchDoc Blade(StudioPlan plan)
    {
        var c = new Conjuration(plan);
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        const float grip = SpellMissileLaw.SwingGrip;
        var gold = new Vector3(1,.69f,.23f);
        var basePoint = new Vector3(0,0,-2.49f);
        c.Part("Hilt", Cylinder, new(0,0,-3), .15f, 1.11f, gold);
        c.Part("Pommel", Sphere, new(0,0,-grip-.29f), .31f, .35f, light, Plasma, 1);
        c.Stroke("Sun blade", basePoint, Vector3.Zero, .52f, new(.49f,.67f,.88f), kind: FacetedBlade);
        c.Stroke("Daylight", basePoint, Vector3.Zero, .54f, light, .58f, FacetedBlade).Look.Surface = Plasma;
        c.Part("Guard", BevelBlock, basePoint, 1.54f, .2f, gold);
        c.Part("Inlay", BevelBlock, basePoint, 1.56f, .21f, light, ThunderSigil, .96f);
        for (int s = -1; s <= 1; s += 2)
        {
            c.Stroke($"Feather {s}", basePoint + new Vector3(s*.4f,0,0), new(s*.79f,0,-1.96f), .26f, gold, kind: Cone);
            var shoulder = new Vector3(s*.21f,0,-.47f);
            c.Stroke($"Edge {s}", basePoint + new Vector3(s*.26f,0,0), shoulder, .049f, light, 1);
            c.Stroke($"Tip {s}", shoulder, Vector3.Zero, .05f, light, 1);
            c.Light($"Wing {s}", new(s*.7f,0,-2.09f), .7f, main, Starburst, 1);
            if (plan.Lightning)
            {
                var arc = c.Part($"Fire {s}", Beam, new(.29f*s,0,-1.25f), 2.36f, .5f, main, Plain, .56f, 90);
                arc.Look.Image = @"Spells\Lightning3.blp";
                arc.Motion.JitterDegrees = 7;
                arc.Motion.FlashEvery = .15f;
                arc.Motion.FlashOn = .09f;
            }
        }
        c.Light("Sun", basePoint, 1.07f, main, Corona, .86f);
        c.Part("Sapphire", Sphere, basePoint, .39f, .5f, new(.17f,.55f,1), Plasma, 1);
        var point = c.Light("Dawn", Vector3.Zero, 1.57f, light, Starburst, .96f);
        c.Dust(point, main);
        if (plan.Trail)
        {
            point.Extras.Trail.Preset = SketchTrailPreset.Glow;
            point.Extras.Trail.Colour = main;
            point.Extras.Trail.Length = .38f * plan.Wake;
        }
        ApplyIntensity(c.Doc, plan);
        return c.Doc;
    }
}
