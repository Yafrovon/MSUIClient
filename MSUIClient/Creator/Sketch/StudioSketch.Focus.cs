using System.Numerics;
using MSUIClient.Engine.UI;
using MSUIClient.World.Units;
using static MSUIClient.Creator.Sketch.SketchShapeKind;
using static MSUIClient.Creator.Sketch.SketchSurface;
using static System.MathF;

namespace MSUIClient.Creator.Sketch;

public static partial class StudioSketch
{
    // Same local origin as frame zero of the flight. The held model is
    // removed by the release event, so keep its last pose past the edge.
    private static void AddFocus(SketchDoc doc, StudioPlan plan, StudioFormation focus)
    {
        var centre = FlightTuning.Origin(focus.Fan);
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        float diameter = focus.Diameter, period = plan.CastMs / 1000f;
        SketchPiece Layer(string name, SketchShapeKind shape, SketchSurface skin,
            Vector3 tint, float width, float alpha)
        {
            var p = doc.AddPiece(shape);
            p.Name = name;
            p.Place.Origin = centre;
            p.Place.Facing = shape == Disc ? SketchFacing.FaceCamera : SketchFacing.Custom;
            p.Shape.Width = p.Shape.Height = diameter * width;
            p.Look.Surface = skin;
            p.Look.Colour = tint;
            p.Look.Alpha = alpha;
            p.Motion.Duration = period * 1.04f;
            p.Motion.GrowFrom = .07f;
            p.Motion.FadeIn = period * .24f;
            p.Motion.FadeOut = 0;
            return p;
        }
        bool crystal = focus.Shape == "Crystal";
        if (focus.Shape != "Halo")
        {
            var heart = Layer("Charging core", Sphere, crystal ? Runestone : Plasma, main, 1, .98f);
            heart.Shape.Segments = crystal ? 5 : 32;
            if (crystal) heart.Shape.Height *= 1.6f;
            heart.Look.UvScroll = new(.35f,-.28f);
            heart.Motion.SpinDegreesPerSecond = 135;
            Layer("Inner flare", Disc, Starburst, light, 1.65f, .8f);
        }
        var shell = Layer("Coronal flow", Sphere, Corona, light, 1.13f, .66f);
        shell.Look.UvScroll = new(-.46f,.23f);
        Layer("Radiance", Disc, Spark, main, 2.8f, .58f);
        for (int i = 0; i < focus.Rings; i++)
        {
            var band = Layer($"Orbit {i+1}", Torus, i%2 == 0 ? Runestone : Flute,
                i%2 == 0 ? light : main, 1.32f + i*.19f, .94f);
            band.Shape.Thickness = .036f;
            band.Shape.Segments = 44;
            band.Place.CustomEuler = new(28+i*37, 16, i*51);
            band.Motion.SpinDegreesPerSecond = (i%2 == 0 ? 1 : -1)*(118+i*27);
            band.Look.UvScroll = new(.82f,0);
        }
        for (int i = 0; i < focus.Sparks; i++)
        {
            var p = Layer($"Infall {i+1}", Disc, Spark, i%3 == 0 ? main : light, .18f, .93f);
            p.Motion.StartAt = period * .54f * (i%11)/11;
            p.Motion.Duration = period * (.4f + .055f*(i%4));
            p.Motion.FadeIn = p.Motion.FadeOut = .08f;
            p.Motion.EndAtDuration = true;
            p.Motion.GrowFrom = 1;
            p.Motion.GrowTo = .3f;
            for (int j = 0; j <= 18; j++)
            {
                float t = j / 18f, a = i * 2.4f + t * 4.3f;
                var v = new Vector3(Cos(a), Sin(a), .68f*Sin(a*1.6f + i));
                p.Motion.Path.Add(centre + v * (1.55f-t*1.29f)*diameter);
            }
            p.Place.Origin = p.Motion.Path[0];
        }
    }
}
