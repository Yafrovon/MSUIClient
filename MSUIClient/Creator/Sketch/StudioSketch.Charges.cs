using System.Numerics;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using static MSUIClient.Creator.Sketch.SketchShapeKind;
using static MSUIClient.Creator.Sketch.SketchSurface;
using static System.MathF;

namespace MSUIClient.Creator.Sketch;

public static partial class StudioSketch
{
    // The animation is authored in fractions of one wind-up. Keep the final
    // pose past release so a held M2 never wraps just before the cast packet.
    private static SketchDoc Charge(StudioPlan plan)
    {
        var doc = new SketchDoc { Stage = "precast" };
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        Vector3 focus = plan.Focus.Origin;
        float seconds = plan.CastMs / 1000f;
        SketchPiece Part(string name, SketchShapeKind shape, Vector3 point, float w, float h,
            SketchSurface surface, Vector3 tint, float alpha, float start, float end)
        {
            var p = doc.AddPiece(shape);
            p.Name = name;
            p.Shape.Width = w;
            p.Shape.Height = h;
            p.Place.Origin = point;
            p.Place.Facing = SketchShapes.IsSolid(shape) ? SketchFacing.Custom : SketchFacing.FaceCamera;
            p.Look.Surface = surface;
            p.Look.Colour = tint;
            p.Look.Alpha = alpha;
            p.Motion.StartAt = seconds * start;
            p.Motion.Duration = seconds * (end-start);
            p.Motion.EndAtDuration = true;
            p.Motion.FadeIn = Min(.12f*seconds, .36f*p.Motion.Duration);
            p.Motion.FadeOut = Min(.1f*seconds, .3f*p.Motion.Duration);
            return p;
        }

        void Feed(int i, Vector3 start, Vector3 bend, float begin, float end)
        {
            var bead = Part($"Feed {i}", Disc, start,.52f,.52f,Spark,i%3==0 ? light : main,1,begin,end);
            bead.Motion.GrowTo = .49f;
            for (int k=0;k<=24;k++)
            {
                float u=k/24f;
                bead.Motion.Path.Add(Vector3.Lerp(start,focus,u)+4*u*(1-u)*bend);
            }
            bead.Extras.Trail.Preset = SketchTrailPreset.ThinWhite;
            bead.Extras.Trail.Length = .18f*plan.Wake;
            bead.Extras.Trail.Colour = main;
        }

        if (plan.Gather == StudioGather.Furnace)
        {
            var floor = Part("Crucible",Disc,new(0,0,.055f),5,5,Fracture,main,.97f,0,.86f);
            floor.Place.Facing = SketchFacing.Flat;
            floor.Motion.GrowFrom = .75f;
            var heat = Part("Fire circle",Disc,new(0,0,.075f),4.5f,4.5f,Wave,light,.89f,0,.85f);
            heat.Place.Facing = SketchFacing.Flat;
            heat.Motion.SpinDegreesPerSecond = 95;
            var coil=Part("Updraft",Cylinder,new(0,0,1.57f),3.16f,2.92f,Helix,light,.96f,.06f,.94f);
            coil.Shape.Segments=56;
            coil.Look.UvScroll=new(-1.92f/seconds,0);
            coil.Motion.GrowTo=.62f;
            coil.Motion.Path.AddRange([coil.Place.Origin,focus]);
            for (int i=0;i<16;i++)
            {
                float a=Tau*i/16, height=1.14f+.22f*(i*7%5);
                var fire=Part($"Flame {i}",Rect,new(1.24f*Cos(a),1.24f*Sin(a),height*.47f),
                    .82f,height,Flame,i%7==0 ? light : main,.55f,.01f*(i%6),.72f+.038f*(i%5));
                fire.Motion.GrowTo = .58f;
                for(int k=0;k<=32;k++)
                {
                    float u=k/32f, r=1.24f-.85f*Pow(u,4);
                    fire.Motion.Path.Add(new(r*Cos(a+2*u),r*Sin(a+2*u),
                        .47f*height + .12f*Sin(23*u+i)+2.32f*Pow(u,5)));
                }
            }
            // Staggered sparks trace two opposing helices and disappear into the sun.
            for (int i=0;i<36;i++)
            {
                float a=PI*(i%2), start=.022f*(i/2);
                var ember=Part($"Spiral {i}",Disc,default,.34f,.34f,Spark,
                    i%6<2 ? light : main,.77f,start,start+.54f);
                for(int k=0;k<=56;k++)
                {
                    float u=k/56f, angle=a+u*Tau*1.23f, r=1.51f*(1-u*u*u);
                    ember.Motion.Path.Add(new(r*Cos(angle),r*Sin(angle),.23f+(focus.Z-.23f)*u));
                }
                ember.Place.Origin=ember.Motion.Path[0];
                if (i%6<2)
                {
                    ember.Extras.Trail.Preset=SketchTrailPreset.Glow;
                    ember.Extras.Trail.Length=.24f*plan.Wake;
                    ember.Extras.Trail.Colour=main;
                }
            }
            var dial=Part("Sun teeth",Disc,focus,3.2f,3.2f,Sundial,light,.97f,.12f,1.07f);
            dial.Motion.GrowFrom=.72f;
            var sun=Part("Plasma",Sphere,focus,1.62f,1.62f,Plasma,main,1,.13f,1.1f);
            sun.Look.UvScroll=new(.37f,-.18f);
            sun.Motion.GrowFrom=.055f;
            sun.Motion.SpinDegreesPerSecond=133;
            var rim=Part("Solar wind",Disc,focus,2.89f,2.89f,Corona,main,.91f,.23f,1.13f);
            rim.Motion.GrowFrom=.06f;
            for(int i=0;i<2;i++)
            {
                var torus=Part($"Inclined orbit {i}",Torus,focus,1.76f,1.76f,Plasma,light,.88f,.32f,1.05f);
                torus.Shape.Thickness=.025f;
                torus.Shape.Segments=48;
                torus.Place.CustomEuler=new(35+i*80,0,22);
                torus.Motion.SpinDegreesPerSecond=i==0 ? 157 : -118;
                torus.Motion.GrowFrom=.42f;
            }
        }
        else if (plan.Gather == StudioGather.Lattice)
        {
            for(int s=-1;s<=1;s+=2)
            for(int i=0;i<8;i++)
            {
                float a=(i-3.5f)*.31f;
                Vector3 point=new(-.38f, s*(.54f+1.6f*Cos(a)),1.85f+1.58f*Sin(a));
                float start=.033f*i, collapse=.47f+.042f*i;
                var blade=Part($"Ice feather {s} {i}",Cone,point,.38f,1.62f-.062f*i,
                    Runestone,main,.97f,start,collapse+.12f);
                blade.Shape.Segments=5;
                blade.Place.CustomEuler=new(-s*(72-a*48),0,0);
                blade.Motion.GrowFrom=.48f;
                var edge=Part($"Facet {s} {i}",Beam,point,1.67f,.21f,Wake,light,1,start,collapse+.13f);
                edge.Place.CustomEuler=new(0,-a*57,s*90);
                edge.Motion.GrowFrom=.46f;
                Feed((s+1)*4+i,point,new(.27f,s*.37f,.47f),collapse-.04f,collapse+.23f);
            }
            for(int i=0;i<6;i++)
            {
                float a=i*Tau/6;
                var lance=Part($"Spindle {i}",Cone,focus,.23f,2.24f,Plasma,
                    i%2==0 ? main : light,.9f,.35f+.04f*i,1.16f);
                lance.Place.CustomEuler=new(0,90,0);
                lance.Shape.Segments=4;
                lance.Motion.GrowFrom=.09f;
                for(int k=0;k<=24;k++)
                {
                    float u=k/24f,r=.83f*(1-u);
                    lance.Motion.Path.Add(focus+new Vector3(0,r*Cos(a+5*u),r*Sin(a+5*u)));
                }
            }
        }
        else
        {
            for(int i=0;i<18;i++)
            {
                int side=i%2==0 ? -1 : 1;
                float a=Tau*i/18;
                Vector3 basePoint=new(1.73f*Cos(a),1.73f*Sin(a),.13f);
                Vector3 raised=new(.17f*Cos(a),side*(1.13f+.16f*(i%3)),focus.Z+(i/2-4)*.36f);
                var shard=Part($"Obsidian {i}",BevelBlock,basePoint,.29f,.54f,Runestone,
                    new(.15f,.065f,.21f),1,.017f*(i%7),.94f);
                shard.Look.Blend=SketchBlend.Alpha;
                shard.Motion.Path.AddRange([basePoint, raised, focus]);
                shard.Motion.SwingDegrees=310*side;
                shard.Motion.GrowTo=.35f;
                var glint=Part($"Rune {i}",Disc,basePoint,.49f,.49f,ThunderSigil,main,.82f,.017f*(i%7),.94f);
                glint.Motion.Path.AddRange(shard.Motion.Path);
                glint.Motion.GrowTo=.44f;
                Feed(i,raised,new(.4f*Cos(a),.13f*side,Sin(a)*.64f),.44f+.1f*(i%3),.88f+.04f*(i%3));
            }
            for(int i=0;i<2;i++)
            {
                float sign=i*2-1;
                var edge=Part($"Cleft {i}",Beam,focus,3.05f,.37f,Wake,light,.94f,.07f,1.12f);
                edge.Place.CustomEuler=new(0,90*sign,0);
                edge.Motion.Path.AddRange([focus,focus+new Vector3(0,sign*.64f,0),focus]);
            }
            var voidHeart=Part("Void",Sphere,focus,.53f,2.45f,Runestone,new(.065f,.02f,.115f),1,.16f,1.09f);
            voidHeart.Look.Blend=SketchBlend.Alpha;
            voidHeart.Motion.GrowTo=.16f;
        }
        var glow=Part("Ignition",Disc,focus,2.52f,2.52f,Spark,main,.93f,.51f,1.21f);
        glow.Motion.GrowFrom=.02f;
        var flash=Part("Flash",Disc,focus,4.87f,3.87f,Starburst,light,1,.78f,1.14f);
        flash.Motion.GrowFrom=.13f;
        ApplyIntensity(doc,plan);
        return doc;
    }

    public static SketchDoc Recoil(StudioPlan plan)
    {
        var doc=new SketchDoc { Stage="cast" };
        var (_,main,light)=SpellStudioLaw.Colours[plan.Palette];
        for(int i=0;i<4;i++)
        {
            var p=doc.AddPiece(Disc);
            p.Name=i==0 ? "Flash" : $"Recoil {i}";
            p.Place.Origin=plan.Ray.Origin;
            p.Place.Facing=SketchFacing.FaceCamera;
            p.Look.Surface=i==0 ? Starburst : i==1 ? Spark : Wave;
            p.Look.Colour=i%2==0 ? light : main;
            p.Shape.Width=i==0 ? 6 : 4;
            p.Shape.Height=i==0 ? 4 : i==1 ? 3 : 4;
            p.Motion.Duration=.32f+i*.068f;
            p.Motion.StartAt=i==3 ? .046f : 0;
            p.Motion.EndAtDuration=true;
            p.Motion.FadeOut=p.Motion.Duration*.86f;
            p.Motion.GrowFrom=i<2 ? 1 : .17f;
            p.Motion.GrowTo=i<2 ? .18f : 1.28f;
        }
        ApplyIntensity(doc,plan);
        return doc;
    }
}
