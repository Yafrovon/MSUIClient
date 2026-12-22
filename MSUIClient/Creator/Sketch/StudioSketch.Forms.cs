using System.Numerics;
using MSUIClient.Engine.UI;
using static MSUIClient.Creator.Sketch.SketchShapeKind;
using static MSUIClient.Creator.Sketch.SketchSurface;
using static System.MathF;

namespace MSUIClient.Creator.Sketch;

public static partial class StudioSketch
{
    // A held precast loops. Close each path and use whole turns over the
    // cast time so the last pose joins the first without a pop.
    public static SketchDoc Gather(StudioPlan plan)
    {
        if (plan.Sculpture is { } sculpt && plan.Motion.Fan != null) return SculptCharge(plan, sculpt);
        var doc = plan.Gather == StudioGather.None && plan.Motion.Fan != null
            ? new SketchDoc { Stage = "precast" } : GatherBase(plan);
        if (plan.Motion.Fan != null) AddFocus(doc, plan, plan.Formation!);
        if (plan.Routed && World.Units.SpellMissileLaw.Raised(plan.Path))
            RaiseMissile(doc, plan);
        return doc;
    }

    private static SketchDoc GatherBase(StudioPlan plan)
    {
        if (plan.Gather == StudioGather.None || plan.CastMs <= 0) throw new ArgumentException("Choose a wind-up and a gather.");
        if (plan.Gather == StudioGather.Totem) return TotemGather(plan);
        if (plan.Gather == StudioGather.Grimoire) return GrimoireGather(plan);
        if (plan.Gather == StudioGather.Cannon) return CannonGather(plan);
        if (plan.Gather is StudioGather.Deal or StudioGather.Arcana) return CardGather(plan);
        if (plan.Gather >= StudioGather.Palms) return VolleyGather(plan);
        if (plan.Focus.Active) return Charge(plan);
        var doc = new SketchDoc { Stage = "precast" };
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        float period = plan.CastMs / 1000f;
        SketchPiece Part(string name, SketchShapeKind shape, Vector3 at, float w, float h,
            Vector3 colour, SketchSurface surface, float alpha)
        {
            var p = doc.AddPiece(shape);
            p.Name = name;
            p.Place.Origin = at;
            p.Place.Facing = SketchFacing.Custom;
            p.Shape.Width = w;
            p.Shape.Height = h;
            p.Look.Colour = colour;
            p.Look.Surface = surface;
            p.Look.Alpha = alpha;
            p.Motion.Duration = period;
            p.Motion.FadeOut = 0;
            return p;
        }
        if (plan.Gather is StudioGather.Halos or StudioGather.Cathedral)
        {
            for (int i=0; i<3; i++)
            {
                float diameter = i==0 ? 3.4f : i==1 ? 2.47f : 1.76f;
                var at = new Vector3(0,0,.23f+1.14f*i);
                var ring = Part($"Halo {i}",Torus,at,diameter,diameter,light,Runestone,.93f);
                ring.Shape.Thickness = .026f;
                ring.Shape.Segments = 48;
                var haze = Part($"Penumbra {i}",Disc,at,diameter*1.73f,diameter*1.73f,main,Wave,.52f);
                haze.Place.Facing = SketchFacing.Flat;
                haze.Motion.SpinDegreesPerSecond = (i==1 ? -360 : 360) / period;
                for (int k=0; k<=16; k++)
                {
                    var pos = at + Vector3.UnitZ*(.13f*Sin(Tau*k/16+i));
                    ring.Motion.Path.Add(pos);
                    haze.Motion.Path.Add(pos);
                }
            }
        }
        if (plan.Gather is StudioGather.Shafts or StudioGather.Cathedral)
        {
            for (int i=0; i<8; i++)
            {
                float a = Tau*i/8, height = i%2==0 ? 4.3f : 2.74f;
                var basePoint = new Vector3(1.49f*Cos(a),1.49f*Sin(a),.13f);
                var shaft = Part($"Column {i}",Beam,basePoint+Vector3.UnitZ*(height*.5f),height,.29f,
                    i%2==0 ? main : light,Wake,.7f);
                shaft.Place.CustomEuler = new(0,90,0);
                var spark = Part($"Foot {i}",Disc,basePoint,.94f,.94f,light,Starburst,.85f);
                spark.Place.Facing = SketchFacing.FaceCamera;
                for (int k=0; k<=24; k++)
                    shaft.Motion.Path.Add(shaft.Place.Origin+Vector3.UnitZ*(.51f*(1-Cos(Tau*k/24+a))));
            }
        }
        if (plan.Gather is StudioGather.Infall or StudioGather.Petals)
        {
            bool petals = plan.Gather == StudioGather.Petals;
            for (int i=0; i<12; i++)
            {
                float a = Tau*i/12;
                var p = Part($"Offering {i}",petals ? Rect : Beam,default,petals ? .36f : 1.09f,
                    petals ? .78f : .16f,i%3==0 ? light : main,petals ? Leaf : Wake,.82f);
                p.Place.CustomEuler = petals ? new(24,0,30*i) : new(0,-26,180+i*30);
                p.Motion.SpinDegreesPerSecond = petals ? 360/period : 0;
                for (int k=0; k<=32; k++)
                {
                    float t = Tau*k/32, wave = .5f+.5f*Cos(t+a*3);
                    float radius = petals ? 1.3f : .56f+1.9f*wave;
                    float theta = petals ? a+t : a;
                    p.Motion.Path.Add(new(radius*Cos(theta),radius*Sin(theta),.16f+(petals ? 2.15f : 1.02f)*(1-wave)));
                }
                p.Place.Origin = p.Motion.Path[0];
            }
        }
        ApplyIntensity(doc,plan);
        return doc;
    }

    private static SketchDoc ShapedLanding(StudioPlan plan)
    {
        var doc = new SketchDoc { Stage = "impact" };
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        SketchPiece Part(string name, SketchShapeKind kind, Vector3 at, float w, float h,
            Vector3 tint, SketchSurface art, float start, float duration)
        {
            var p = doc.AddPiece(kind);
            p.Name = name;
            p.Shape.Width = w;
            p.Shape.Height = h;
            p.Place.Origin = at * plan.Reach;
            p.Place.Scale = plan.Reach;
            p.Place.Facing = SketchFacing.Custom;
            p.Look.Surface = art;
            p.Look.Colour = tint;
            p.Look.Alpha = .85f;
            p.Motion.StartAt = start * plan.Afterglow;
            p.Motion.Duration = duration * plan.Afterglow;
            p.Motion.EndAtDuration = true;
            p.Motion.GrowFrom = .14f;
            p.Motion.FadeOut = p.Motion.Duration * .55f;
            return p;
        }
        // A widening pool, then staggered drops. Each streak and bead share
        // a translation track so the bead stays at the upper end of the streak.
        if (plan.Burst == 18)
        {
            for (int i = 0; i < 3; i++)
            {
                var pool = Part($"Spring {i}", Disc, new(0,0,.07f), 5.1f, 5.1f, main, Wave, i*.38f, 1.09f);
                pool.Place.Facing = SketchFacing.Flat;
                pool.Motion.SwingDegrees = i % 2 == 0 ? 82 : -82;
                pool.Look.Alpha = .54f;
            }
            for (int i = 0; i < 54; i++)
            {
                float a = 2.399963f*i, radius = .27f + 1.14f*Sqrt((i*23%54)/54f);
                // Feed in three banks. The next front breaks through the last
                // remaining high droplets just as the next pool ring opens.
                float start = .44f*(i/18)+.017f*(i%18), duration = .57f + .043f*(i*7%8);
                float height = 1.9f + .29f*(i*3%7), length = .38f + .075f*(i%5);
                var at = new Vector3(radius*Cos(a), radius*Sin(a), .09f);
                var streak = Part($"Rain {i}", Beam, at, length, .15f, main, Wake, start, duration);
                streak.Place.CustomEuler = new(0,-90,0);
                streak.Place.Offset = new(-length*.46f,0,0);
                streak.Motion.Direction = SketchDirection.Up;
                streak.Motion.Distance = height * plan.Reach;
                streak.Motion.GrowFrom = 1;
                streak.Motion.FadeIn = .064f*plan.Afterglow;
                streak.Motion.FadeOut = .19f*plan.Afterglow;
                var drop = Part($"Drop {i}", Sphere, at, i%4==0?.13f:.084f, .175f, i%3 == 0 ? main : light, Plain, start, duration);
                drop.Shape.Segments = 6;
                drop.Motion = streak.Motion.Clone();
                if (i%4 != 0) continue;
                var ripple = Part($"Source {i}", Disc, at, 1.14f, 1.14f, light, Wave, start, .45f);
                ripple.Place.Facing = SketchFacing.Flat;
            }
            ApplyIntensity(doc,plan);
            return doc;
        }

        void Shockwave(string name, float start, float size, Vector3 colour)
        {
            var wave = Part(name, Disc, new(0,0,.12f), size, size, colour, Wave, start, .74f);
            wave.Place.Facing = SketchFacing.Flat;
            wave.Motion.SwingDegrees = 75;
            wave.Motion.FadeOut = .46f * plan.Afterglow;
        }

        var contact = Part("Contact",Disc,new(0,0,.62f),2.21f,2.21f,light,Starburst,0,.32f);
        contact.Place.Facing = SketchFacing.FaceCamera;
        contact.Motion.GrowFrom = 1;
        contact.Extras.Sparks.Preset = SketchSparkPreset.Motes;
        contact.Extras.Sparks.Rate = 23;
        contact.Extras.Sparks.Colour = main;
        contact.Extras.Sparks.Speed = 1.4f;
        switch (plan.Burst)
        {
            case 28:
            {
                var pressure=Part("Sound front",Sphere,new(0,0,.15f),6.7f,3.6f,main,Flute,0,.59f);
                pressure.Shape.Segments=32;
                pressure.Look.Alpha=.52f;
                for(int i=0;i<28;i++)
                {
                    float a=i*2.4f;
                    var grit=Part($"Debris {i}",BevelBlock,default,.14f+.034f*(i%3),.22f,
                        i%4==0?light:main,Runestone,(i%4)*.024f,.55f+.09f*(i%5));
                    grit.Motion.SwingDegrees=i*53;
                    grit.Motion.GrowFrom=1;
                    grit.Motion.GrowTo=.17f;
                    for (int j=0;j<=20;j++)
                    {
                        float t=j/20f, radius=t*(2.1f+.46f*(i%5));
                        grit.Motion.Path.Add(plan.Reach*new Vector3(radius*Cos(a),radius*Sin(a),
                            .14f+4*t*(1-t)*(.42f+.26f*(i%4))));
                    }
                    grit.Place.Origin=grit.Motion.Path[0];
                }
                break;
            }
            case 29:
            {
                var pool=Part("Sink",Disc,new(0,0,.07f),5.72f,5.72f,main*.16f,Veil,0,1.23f);
                pool.Place.Facing=SketchFacing.Flat;
                pool.Look.Blend=SketchBlend.Alpha;
                pool.Motion.GrowFrom=1;
                pool.Motion.GrowTo=.08f;
                pool.Motion.SwingDegrees=223;
                var spiral=Part("Undercurrent",Disc,new(0,0,.11f),5.14f,5.14f,main,Accretion,0,1.16f);
                spiral.Place.Facing=SketchFacing.Flat;
                spiral.Motion.SwingDegrees=-302;
                spiral.Motion.GrowFrom=1;
                spiral.Motion.GrowTo=.12f;
                for(int i=0;i<27;i++)
                {
                    float a=Tau*i/27;
                    var drop=Part($"Spray {i}",Sphere,default,.19f,.42f,i%3==0 ? light:main,Plasma,
                        .059f*(i%6),.76f);
                    drop.Motion.GrowFrom=1;
                    drop.Motion.GrowTo=.35f;
                    drop.Extras.Trail.Preset=SketchTrailPreset.SoftWide;
                    drop.Extras.Trail.Length=.23f;
                    for(int j=0;j<=24;j++)
                    {
                        float t=j/24f, r=(1-t*t)*2.48f;
                        drop.Motion.Path.Add(plan.Reach*new Vector3(r*Cos(a+3*t),r*Sin(a+3*t),
                            .16f+(1-t)*(1.2f+.45f*(i%5))));
                    }
                    drop.Place.Origin=drop.Motion.Path[0];
                }
                break;
            }
            case 30:
            {
                for(int i=0;i<27;i++)
                {
                    float a=i*2.4f;
                    var plume=Part($"Plume {i}",Rect,new(0,0,1.04f),.46f,.92f,
                        i%3==0?light:main,Feather,(i%5)*.031f,1.09f+.12f*(i%4));
                    plume.Place.Facing=SketchFacing.Custom;
                    plume.Place.CustomEuler=new(17*Sin(a),i*53,60+37*Cos(a));
                    plume.Motion.SwingDegrees=i%2==0?142:-152;
                    plume.Motion.GrowFrom=.61f;
                    for(int j=0;j<=24;j++)
                    {
                        float t=j/24f, r=(1-(1-t)*(1-t))*(1.43f+.52f*(i%4));
                        plume.Motion.Path.Add(plan.Reach*new Vector3(r*Cos(a)+.24f*Sin(13*t),r*Sin(a),
                            .11f+.93f*(1-t)+4*t*(1-t)*(1.23f+.37f*(i%5))));
                    }
                    plume.Place.Origin=plume.Motion.Path[0];
                }
                break;
            }
            case 22: // A spray arcs up, hangs and falls.
            case 26: // Two concentric shells burst in succession.
                bool willow=plan.Burst==22;
                for(int i=0;i<42;i++)
                {
                    float a=2.399963f*i, delay=willow?.013f*(i%6):i%2==0?0:.23f;
                    Vector3 colour=i%3==0 ? light : main;
                    var p=Part($"Star {i}",Disc,default,.88f,.88f,colour,Spark,delay,willow?1.28f:.89f);
                    p.Place.Facing=SketchFacing.FaceCamera;
                    p.Motion.GrowFrom=1;
                    p.Motion.GrowTo=.31f;
                    p.Extras.Trail.Preset=SketchTrailPreset.SoftWide;
                    p.Extras.Trail.Length=willow?.52f:.28f;
                    p.Extras.Trail.Colour=colour;
                    for(int j=0;j<=24;j++)
                    {
                        float t=j/24f, phi=(i%7-2)*.32f;
                        float r=willow ? (1.7f+.39f*(i%5))*Sin(t*PI*.5f) :
                            (i%2==0?3.52f:2.37f)*Cos(phi)*t;
                        float z=willow ? .99f*(1-t)+4*t*(1-t)*(1.39f+.53f*(i%4)) :
                            1.65f+t*2.5f*Sin(phi)-t*t*.43f;
                        p.Motion.Path.Add(plan.Reach*new Vector3(r*Cos(a),r*Sin(a),z));
                    }
                    p.Place.Origin=p.Motion.Path[0];
                    if (!willow)
                    {
                        // Draw the expanding spokes as well as the tiny tips. Ribbon edges
                        // alone disappear when the camera looks along the plane of the burst.
                        var d = (p.Motion.Path[^1]-p.Place.Origin)/plan.Reach;
                        var ray=Part($"Spoke {i}",Beam,p.Place.Origin/plan.Reach+d*.5f,
                            d.Length()*1.42f,.32f,colour,Wake,delay+.055f,.58f);
                        ray.Place.CustomEuler=new Vector3(0,-Asin(d.Z/d.Length()),Atan2(d.Y,d.X))*(180/PI);
                        ray.Motion.Path.AddRange([p.Place.Origin,ray.Place.Origin]);
                        ray.Place.Origin=p.Place.Origin;
                        ray.Motion.FadeOut=.35f*plan.Afterglow;
                    }
                }
                Part("Detonation",Disc,new(0,0,1.4f),5,5,light,Starburst,0,.41f).Place.Facing=SketchFacing.FaceCamera;
                break;
            case 23:
                for (int i=0;i<3;i++)
                {
                    var ripple=Part($"Echo {i}",Disc,new(0,0,.11f+.14f*i),7.7f-i,7.7f-i,i==1?light:main,Wave,i*.18f,.81f);
                    ripple.Place.Facing=SketchFacing.Flat;
                    var rim=Part($"Pressure {i}",Torus,new(0,0,.17f+.17f*i),5.9f-i,5.9f-i,light,Plain,i*.18f,.74f);
                    rim.Shape.Thickness=.018f;
                    rim.Shape.Segments=52;
                }
                break;
            case 24:
                for(int i=0;i<16;i++)
                {
                    float a=i*2.4f, height=1.16f+.56f*(i%5), r=.83f+i*.11f;
                    Vector3 at=new(r*Cos(a),r*Sin(a),0);
                    var stalk=Part($"Stem {i}",Cone,at,.28f,height,main,Runestone,.02f*i,1.06f);
                    stalk.Motion.Path.AddRange([at*plan.Reach,(at+Vector3.UnitZ*height*.51f)*plan.Reach]);
                    for (int j=0;j<2;j++)
                    {
                        var leaf=Part($"Canopy {i}/{j}",Rect,at,.77f,1.47f,j==0?light:main,Leaf,.11f+.02f*i,.98f);
                        leaf.Place.Facing=SketchFacing.FaceCamera;
                        leaf.Motion.SwingDegrees=j==0?-58:58;
                        leaf.Motion.Path.AddRange([plan.Reach*(at+Vector3.UnitZ*.17f),
                            plan.Reach*(at+new Vector3(0,j-.5f,height))]);
                    }
                }
                break;
            case 25:
                var crack=Part("Epicentre",Disc,new(0,0,.11f),6,6,main,Fracture,0,1.3f);
                crack.Place.Facing=SketchFacing.Flat;
                crack.Motion.GrowFrom=.81f;
                for(int i=0;i<11;i++)
                {
                    Vector3 last=new(0,0,.17f);
                    for(int j=0;j<5;j++)
                    {
                        float a=i*Tau/11+.17f*Sin(i+4*j);
                        var next=new Vector3(Cos(a),Sin(a),0)*(.69f*(j+1)) + Vector3.UnitZ*(.17f+.15f*Max(0,j-2));
                        var d=next-last;
                        var fissure=Part($"Fork {i}/{j}",Beam,(last+next)*.5f,1.54f*d.Length(),.39f-.051f*j,
                            j%2==0 ? main:light,Wake,j*.053f,.62f);
                        fissure.Place.CustomEuler=new Vector3(0,-Asin(d.Z/d.Length()),Atan2(d.Y,d.X))*(180/PI);
                        fissure.Motion.GrowFrom=.81f;
                        last=next;
                    }
                }
                break;
            case 27:
                for(int i=0;i<6;i++)
                {
                    float a=Tau*i/6;
                    Vector3 centre=new(0,0,1.66f);
                    Vector3 node=new(1.68f*Cos(a),1.68f*Sin(a),0);
                    foreach(int sign in new[]{-1,1})
                    {
                        Vector3 tip=new(0,0,1.66f*sign), d=tip-node;
                        var edge=Part($"Lock {i}/{sign}",Beam,centre+node*2,3.1f,.22f,sign>0?light:main,Wake,.04f,.91f);
                        edge.Place.CustomEuler=new Vector3(0,-Asin(d.Z/d.Length()),Atan2(d.Y,d.X))*(180/PI);
                        edge.Motion.GrowFrom=1;
                        edge.Motion.Path.AddRange([edge.Place.Origin,plan.Reach*(centre+(tip+node)*.5f)]);
                    }
                }
                Part("Lock flash",Disc,new(0,0,1.51f),4.45f,4.45f,light,Starburst,.51f,.64f).Place.Facing=SketchFacing.FaceCamera;
                break;
            case 4: // Two whorls, staggered so the inner petals open last.
                for (int i=0; i<14; i++)
                {
                    bool inside = i>=7;
                    float len = inside ? 1.42f : 1.85f;
                    var petal = Part($"Petal {i}",Rect,new(0,0,.14f),inside ? .61f : .85f,len,
                        inside ? light : main,Leaf,.034f*i,1.28f);
                    petal.Motion.GrowFrom = .42f;
                    petal.Place.CustomEuler = new(inside ? 29 : 64,0,i*360f/7+(inside ? 25 : 0));
                    petal.Place.Offset = new(0,0,len*.52f);
                    petal.Motion.Direction = SketchDirection.Up;
                    petal.Motion.Distance = inside ? .6f : .22f;
                }
                break;
            case 5:
                var seal = Part("Inscription",Rect,new(0,0,.17f),3.64f,3.64f,main,ThunderSigil,0,1.35f);
                seal.Place.Facing = SketchFacing.Flat;
                seal.Motion.SwingDegrees = 45;
                for (int i=0; i<8; i++)
                {
                    float a = i*Tau/8;
                    var pane = Part($"Ward {i}",Rect,new(1.31f*Cos(a),1.31f*Sin(a),.34f),1,1.37f,
                        i%2==0 ? light : main,ThunderSigil,.045f*i,1.06f);
                    pane.Place.CustomEuler = new(0,0,90+i*45);
                    pane.Motion.GrowFrom = .52f;
                    pane.Motion.Direction = SketchDirection.Up;
                    pane.Motion.Distance = 1.22f*plan.Reach;
                }
                break;
            case 6:
                for (int i=0; i<13; i++)
                {
                    float a = i*2.4f;
                    var shard = Part($"Splinter {i}",Cone,new(0,0,.6f),.14f+.04f*(i%3),.6f+.14f*(i%4),
                        i%3==0 ? light : main,Runestone,.013f*(i%4),.59f+.08f*(i%4));
                    shard.Shape.Segments = 5;
                    shard.Place.CustomEuler = new(0,42,i*137.5f);
                    shard.Motion.SwingDegrees = 147+i*13;
                    shard.Motion.GrowFrom = .8f;
                    for (int k=0; k<=12; k++)
                    {
                        float t = k/12f, r = t*(1.32f+.33f*(i%4));
                        shard.Motion.Path.Add(plan.Reach * new Vector3(r*Cos(a),r*Sin(a),
                            .61f*(1-t)+4*t*(1-t)*(.76f+.43f*(i%4))));
                    }
                }
                break;
            case 7:
                for (int i=0; i<3; i++)
                {
                    var slash = Part($"Claw {i}",Beam,new(0,(i-1)*.42f,1.13f),3.2f,.5f,
                        i==1 ? light : main,Wake,i*.068f,.46f);
                    slash.Place.CustomEuler = new(0,48+i*7,54);
                    slash.Motion.GrowFrom = .58f;
                    slash.Motion.Direction = SketchDirection.Up;
                    slash.Motion.Distance = .38f;
                }
                break;
            case 8: // Branches race out low, turn up and curl back overhead.
            case 11:
                bool collapse = plan.Burst == 11;
                for (int i=0; i<12; i++)
                {
                    float a = i*Tau/12;
                    var tint = i%3==0 ? light : i%3==1 ? main : Vector3.Lerp(main,new(main.Z,main.X,main.Y),.49f);
                    var comet = Part($"Arc {i}",Disc,default,1.32f,1.32f,tint,Starburst,
                        .023f*(i%4),.91f+.083f*(i%3));
                    comet.Place.Facing = SketchFacing.FaceCamera;
                    comet.Motion.GrowFrom = 1;
                    comet.Motion.FadeOut = .21f*plan.Afterglow;
                    comet.Extras.Trail.Preset = SketchTrailPreset.SoftWide;
                    comet.Extras.Trail.Length = .35f*plan.Afterglow;
                    comet.Extras.Trail.Colour = tint;
                    for (int k=0; k<=32; k++)
                    {
                        float t = k/32f;
                        float angle = a + (collapse ? 2.77f : .46f)*t;
                        float r = (2.5f+.41f*(i%3)) * (collapse ? 1-t : Sin(PI*t));
                        float z = collapse ? .88f+(1-t)*(1+Sin(a)) : .63f+(1.2f+.39f*(i%4))*Sin(PI*t*t);
                        comet.Motion.Path.Add(plan.Reach*new Vector3(r*Cos(angle),r*Sin(angle),z));
                    }
                    comet.Place.Origin = comet.Motion.Path[0];
                    // Ribbon width is view-dependent. Light the curve behind alternate
                    // tips in short overlapping strokes, timed by the writer's arc length.
                    if (i%2 != 0) continue;
                    var path = comet.Motion.Path;
                    float total = 0;
                    for (int j=1; j<path.Count; j++) total += Vector3.Distance(path[j-1],path[j]);
                    float walked = 0;
                    for (int k=0; k<32; k+=4)
                    {
                        var d = path[k+4]-path[k];
                        var stroke = Part($"Stream {i}/{k}",Beam,(path[k]+path[k+4])*.5f,
                            d.Length()*1.41f/plan.Reach,.27f,tint,Wake,
                            (comet.Motion.StartAt+comet.Motion.Duration*walked/total)/plan.Afterglow,.39f);
                        stroke.Place.CustomEuler = new Vector3(0,-Asin(d.Z/d.Length()),Atan2(d.Y,d.X))*(180/PI);
                        stroke.Motion.GrowFrom = 1;
                        stroke.Motion.FadeIn = .07f*plan.Afterglow;
                        stroke.Motion.FadeOut = .3f*plan.Afterglow;
                        for (int j=k; j<k+4; j++) walked += Vector3.Distance(path[j],path[j+1]);
                    }
                }
                var echo = Part("Afterimage",Disc,new(0,0,.87f),4.1f,4.1f,light,Starburst,.86f,.46f);
                echo.Place.Facing = SketchFacing.FaceCamera;
                echo.Motion.GrowFrom = 1;
                break;
            case 9:
                for (int i=0; i<5; i++)
                {
                    float diameter = 5.6f-.59f*i;
                    var at = new Vector3(0,0,.16f+.58f*i);
                    var ring = Part($"Ripple {i}",Torus,at,diameter,diameter,i%2==0 ? light : main,Runestone,.093f*i,.91f);
                    ring.Shape.Thickness = .032f;
                    ring.Shape.Segments = 48;
                    ring.Motion.Direction = SketchDirection.Up;
                    ring.Motion.Distance = .48f*plan.Reach;
                    var echoRing = Part($"Lace {i}",Disc,at,diameter*1.7f,diameter*1.7f,main,Wave,.093f*i,.91f);
                    echoRing.Place.Facing = SketchFacing.Flat;
                    echoRing.Motion = ring.Motion.Clone();
                    echoRing.Motion.SwingDegrees = i%2==0 ? 120 : -120;
                }
                break;
            case 10:
                for (int i=0; i<18; i++)
                {
                    float a = Tau*i/18, elevation = (i%3)*.41f;
                    float length = i%2==0 ? 4.3f : 2.7f;
                    var ray = Part($"Sunbeam {i}",Beam,new(0,0,.54f),length,.6f,
                        i%2==0 ? light : main,Wake,.031f*(i%3),.7f);
                    ray.Place.CustomEuler = new(0,-elevation*180/PI,i*20);
                    ray.Place.Offset = new(length*.51f,0,0);
                    ray.Motion.Direction = SketchDirection.Custom;
                    ray.Motion.CustomDirection = new(Cos(a),Sin(a),Sin(elevation));
                    ray.Motion.Distance = 1.36f*plan.Reach;
                }
                break;
            case 12:
                for (int i=0; i<15; i++)
                {
                    float a = Tau*i/15, r = .4f+.15f*(i%3);
                    var arc = Part($"Discharge {i}",Beam,new(r*Cos(a),r*Sin(a),.48f+.27f*(i%5)),
                        1.7f,.57f,i%3==0 ? light : main,Plain,i%5*.042f,.42f+.12f*(i%4));
                    arc.Look.Image = @"Spells\Lightning3.blp";
                    arc.Place.CustomEuler = new(0,i%2==0 ? 68 : -43,90+i*24);
                    arc.Motion.GrowFrom = 1;
                    arc.Motion.GrowTo = .46f;
                    arc.Motion.JitterDegrees = 34;
                    arc.Motion.JitterSeed = 17+i;
                    arc.Motion.JitterRate = 22;
                    arc.Motion.FlashEvery = .13f;
                    arc.Motion.FlashOn = .075f;
                }
                break;
            case 13:
                // Rising sun gate. Two concentric toothed rims turn in opposite directions.
                for (int tier=0; tier<2; tier++)
                {
                    var centre = new Vector3(0,0,1.77f);
                    float radius = tier==0 ? 2.05f : 1.44f;
                    var dial = Part($"Dial {tier}",Disc,centre,.01f,.01f,main,Plain,.13f*tier,1.58f);
                    dial.Look.Alpha = 0;
                    dial.Motion.GrowFrom = .79f;
                    dial.Motion.SwingDegrees = tier==0 ? 92 : -134;
                    dial.Place.CustomEuler = new(0,0,58);
                    var rim = Part($"Sun gate {tier}",Torus,centre,2*radius,2*radius,light,Runestone,.13f*tier,1.58f);
                    rim.Place.CustomEuler = new(90,0,0);
                    rim.Place.Parent = dial.Name;
                    rim.Motion.GrowFrom = 1;
                    rim.Shape.Thickness = .05f;
                    rim.Shape.Segments = 36;
                    for (int i=0; i<12; i++)
                    {
                        float a = Tau*i/12;
                        var ray = Part($"Hour {tier}/{i}",Rect,centre+new Vector3(Cos(a),0,Sin(a))*radius,
                            .48f,i%3==0 ? 1.45f : .72f,i%3==0 ? light : main,ThunderSigil,.018f*i+.13f*tier,1.36f);
                        ray.Place.Parent = dial.Name;
                        ray.Place.CustomEuler = new(0,90-i*30,0);
                        ray.Motion.GrowFrom = .86f;
                    }
                }
                var dawn = Part("Dawn",Disc,new(0,0,1.77f),7.2f,7.2f,light,Starburst,.46f,.83f);
                dawn.Place.Facing = SketchFacing.FaceCamera;
                var sundial = Part("Sundial",Disc,new(0,0,.16f),6.8f,6.8f,main,ThunderSigil,.22f,1.34f);
                sundial.Place.Facing = SketchFacing.Flat;
                sundial.Motion.SwingDegrees = -60;
                Shockwave("Solar wave", .54f, 10, light);
                for (int i = 0; i < 12; i++)
                {
                    float a = i * Tau/12;
                    var ray = Part($"Radiance {i}", Beam, new(0,0,1.77f), 3.72f, .4f,
                        i%2 == 0 ? light : main, Wake, .46f + .019f*(i%3), .77f);
                    ray.Place.CustomEuler = new(0, -12 - 22*(i%3), i*30);
                    ray.Place.Offset = new(1.92f,0,0);
                    ray.Motion.Direction = SketchDirection.Custom;
                    ray.Motion.CustomDirection = new(Cos(a),Sin(a),.49f);
                    ray.Motion.Distance = 1.12f*plan.Reach;
                }
                for (int i=-3; i<=3; i++)
                {
                    var shaft = Part($"Choir {i}",Beam,new(.43f*i,.64f*i,2.38f),5.5f-Abs(i)*.52f,.51f,
                        i==0 ? light : main,Wake,.39f+.08f*Abs(i),.91f);
                    shaft.Place.CustomEuler = new(0,90,0);
                    shaft.Motion.GrowFrom = .56f;
                }
                break;
            case 14:
                for (int i=0; i<16; i++)
                {
                    var gust = Part($"Gust {i}",Rect,default,2.65f,.72f,i%3==0 ? light : main,Wake,.041f*i,1.06f);
                    gust.Motion.SwingDegrees = 450;
                    gust.Motion.GrowFrom = .79f;
                    for (int k=0; k<=30; k++)
                    {
                        float t=k/30f, a=Tau*(i/8f+t*1.25f), r=2.2f-1.59f*t;
                        gust.Motion.Path.Add(new Vector3(r*Cos(a),r*Sin(a),.23f+t*(2.45f+.4f*(i%3)))*plan.Reach);
                    }
                    gust.Place.Origin = gust.Motion.Path[0];
                    gust.Place.CustomEuler = new(44,0,i*45+90);
                    gust.Place.Facing = SketchFacing.Custom;
                    if (i%2==0)
                    {
                        gust.Extras.Trail.Preset = SketchTrailPreset.SoftWide;
                        gust.Extras.Trail.Colour = main;
                        gust.Extras.Trail.Length = .21f;
                    }
                }
                break;
            case 15:
                for (int i=0; i<6; i++)
                {
                    float a=Tau*i/6;
                    var radial = new Vector3(Cos(a),Sin(a),0);
                    for (int k=0; k<10; k++)
                    {
                        float t=k/9f;
                        var start = radial*(3.36f-2.8f*t)+Vector3.UnitZ*(.18f+t*(i%2==0 ? 1.95f : .85f));
                        var link = Part($"Link {i}/{k}",Torus,start,.5f,.5f,k%2==0 ? main : light,
                            Runestone,.042f*k,1.28f);
                        link.Shape.Segments = 12;
                        link.Shape.Thickness = .25f;
                        link.Place.CustomEuler = new(k%2==0 ? 83 : 16,i%2==0 ? 35 : 17,i*60);
                        link.Motion.GrowFrom = .94f;
                        link.Motion.Direction = SketchDirection.Custom;
                        link.Motion.CustomDirection = -radial;
                        link.Motion.Distance = .49f*plan.Reach;
                    }
                }
                // The six bonds snap taut together, then lock at three heights.
                for (int i = 0; i < 3; i++)
                {
                    var bind = Part($"Shackle {i}", Torus, new(0,0,.55f+i*.73f),
                        4.8f,4.8f,i == 1 ? light : main, Runestone,.33f+.07f*i,.92f);
                    bind.Shape.Thickness = .072f;
                    bind.Shape.Segments = 40;
                    bind.Motion.GrowFrom = 1;
                    bind.Motion.GrowTo = .19f;
                    bind.Motion.FadeOut = .17f*plan.Afterglow;
                    bind.Place.CustomEuler = new(i*17-17,0,60*i);
                }
                Shockwave("Lock", 1.03f, 8, main);
                var lockFlash = Part("Clasp",Disc,new(0,0,1.21f),6,6,light,Starburst,1.04f,.54f);
                lockFlash.Place.Facing = SketchFacing.FaceCamera;
                lockFlash.Motion.GrowFrom = 1;
                break;
            case 16:
            case 17:
                bool rift = plan.Burst == 17;
                var centrePoint = new Vector3(0,0,rift ? .19f : 1.59f);
                var voidCore = Part("Umbra",rift ? Disc : Sphere,centrePoint,rift ? 5.7f : 2.92f,rift ? 5.7f : 2.92f,
                    new(.024f,.006f,.051f),rift ? Veil : Plasma,0,1.46f);
                if (rift) voidCore.Place.Facing = SketchFacing.Flat;
                voidCore.Look.Blend = SketchBlend.Alpha;
                voidCore.Look.Alpha = .99f;
                voidCore.Motion.GrowFrom = .68f;
                voidCore.Motion.FadeOut = .28f*plan.Afterglow;
                for (int i=0; i<3; i++)
                {
                    float width = (rift ? 7.8f : 4.86f)+i*.66f;
                    var corona = Part($"Event horizon {i}",Disc,centrePoint,width,width,main,Corona,.06f*i,1.52f);
                    corona.Place.Facing = rift ? SketchFacing.Flat : SketchFacing.FaceCamera;
                    corona.Motion.GrowFrom = .6f;
                    if (rift) corona.Motion.SwingDegrees = 170;
                }
                if (!rift)
                {
                    var flare = Part("Last light",Disc,centrePoint,7,7,light,Starburst,1.22f,.48f);
                    flare.Place.Facing = SketchFacing.FaceCamera;
                    flare.Motion.GrowFrom = 1;
                    break;
                }
                for (int i=0; i<13; i++)
                {
                    float a=Tau*i/13;
                    float h = 2.1f+.89f*(i%4);
                    var root = new Vector3(1.68f*Cos(a),1.68f*Sin(a),.05f);
                    var spire = Part($"Spire {i}",Cone,root,.86f,h,main,Plasma,.028f*i,1.19f);
                    spire.Shape.Segments = 6;
                    spire.Place.Offset = new(0,0,h*.5f);
                    spire.Place.CustomEuler = new(0,19,360f*i/13);
                    spire.Motion.GrowFrom = .52f;
                    var obsidian = Part($"Obsidian {i}",Cone,root,.63f,h*.96f,new(.034f,.006f,.046f),Plain,.028f*i,1.19f);
                    obsidian.Look.Blend = SketchBlend.Alpha;
                    obsidian.Shape.Segments = 6;
                    obsidian.Place.Offset = new(0,0,h*.48f);
                    obsidian.Place.CustomEuler = spire.Place.CustomEuler;
                    obsidian.Motion = spire.Motion.Clone();
                    var ember = Part($"Ejecta {i}", Disc, root, 1.24f, 1.24f, light, Starburst, .44f+.031f*i,.94f);
                    ember.Place.Facing = SketchFacing.FaceCamera;
                    ember.Motion.GrowFrom = 1;
                    ember.Extras.Trail.Preset = SketchTrailPreset.Glow;
                    ember.Extras.Trail.Colour = main;
                    ember.Extras.Trail.Length = .33f;
                    for (int j = 0; j <= 20; j++)
                    {
                        float t = j/20f;
                        ember.Motion.Path.Add((root*(1+1.38f*t) + Vector3.UnitZ*(4*t*(1-t)*h))*plan.Reach);
                    }
                }
                Shockwave("Fault",.53f,10,main);
                break;
            case 19:
                // A solid ice crown rises in a ripple. At the break the splinters
                // fly on separate parabolas, leaving the incoming blizzard visible.
                Shockwave("Freeze",0,8,main);
                for (int i = 0; i < 12; i++)
                {
                    float a = Tau*i/12, h = 2.05f + .73f*(i%4);
                    var root = new Vector3(1.31f*Cos(a),1.31f*Sin(a),.08f);
                    var ice = Part($"Glacier {i}",FacetedBlade,root,.93f,h,i%3 == 0 ? light : main,
                        Runestone,.021f*i,.82f);
                    ice.Place.Offset = new(0,0,h*.49f);
                    ice.Place.CustomEuler = new(0,23,30*i);
                    ice.Motion.GrowFrom = .36f;
                    ice.Motion.FadeOut = .16f*plan.Afterglow;
                    for (int j = 0; j < 2; j++)
                    {
                        var shard = Part($"Sleet {i}/{j}", Cone, default,.21f,.88f,j == 0 ? main : light,
                            Plasma,.62f+.02f*i,.67f+.21f*j);
                        shard.Shape.Segments = 5;
                        shard.Place.CustomEuler = new(56,32,i*30);
                        shard.Motion.SwingDegrees = 280;
                        shard.Motion.GrowFrom = 1;
                        shard.Motion.GrowTo = .37f;
                        for (int k = 0; k <= 16; k++)
                        {
                            float t = k/16f, r = 1.7f+t*(1.24f+1.64f*j);
                            shard.Motion.Path.Add(new Vector3(r*Cos(a+j*.21f),r*Sin(a+j*.21f),
                                (1-t)*(.62f*h+5.4f*t))*plan.Reach);
                        }
                        shard.Place.Origin = shard.Motion.Path[0];
                    }
                }
                Shockwave("Fracture",.68f,11,light);
                break;
            case 20:
                // Six sweeping ribbons widen with altitude. Stagger neighbouring
                // heads along each helix to make the funnel legible from the side.
                Shockwave("Squall",0,9,main);
                for (int i = 0; i < 6; i++)
                for (int j = 0; j < 6; j++)
                {
                    var gust = Part($"Gale {i}/{j}",Disc,default,1.56f,1.56f,j == 0 ? light : main,
                        Starburst,.055f*j+.041f*i,1.33f);
                    gust.Place.Facing = SketchFacing.FaceCamera;
                    gust.Motion.GrowFrom = .82f;
                    gust.Motion.FadeOut = .36f*plan.Afterglow;
                    gust.Extras.Trail.Preset = SketchTrailPreset.SoftWide;
                    gust.Extras.Trail.Colour = j == 0 ? light : main;
                    gust.Extras.Trail.Length = .24f;
                    for (int k = 0; k <= 64; k++)
                    {
                        float t = k/64f, a = Tau*(i/6f+1.76f*t), r = .6f+2.92f*t*t;
                        gust.Motion.Path.Add(plan.Reach*new Vector3(r*Cos(a),r*Sin(a),.21f+5.43f*t));
                    }
                    gust.Place.Origin = gust.Motion.Path[0];
                }
                for (int i = 0; i < 5; i++)
                {
                    float d = 2.4f+i*1.1f;
                    var wind = Part($"Wind shear {i}",Disc,new(0,0,.16f+i*.86f),d,d,light,Wave,.16f*i,.84f);
                    wind.Place.Facing = SketchFacing.Flat;
                    wind.Motion.Direction = SketchDirection.Up;
                    wind.Motion.Distance = 1.45f*plan.Reach;
                    wind.Motion.GrowFrom = .77f;
                    wind.Motion.SwingDegrees = 230;
                }
                break;
            case 21:
                for (int jaw = 0; jaw < 2; jaw++)
                for (int i = 0; i < 13; i++)
                {
                    float a = i*Tau/13 + jaw*PI/13, z = jaw == 0 ? .04f : 3.95f;
                    float size = i%3 == 0 ? 1.95f : 1.13f;
                    var fang = Part($"Fang {jaw}/{i}",Cone,new(1.73f*Cos(a),1.73f*Sin(a),z),
                        .65f,size,i%3 == 0 ? light : main,Plasma,.012f*i,.73f);
                    fang.Shape.Segments = 7;
                    fang.Place.CustomEuler = new(0,jaw == 0 ? -24 : 204,i*360f/13+jaw*180f/13);
                    fang.Place.Offset = new(0,0,size*.5f);
                    fang.Motion.Direction = SketchDirection.Custom;
                    fang.Motion.CustomDirection = new(0,0,jaw == 0 ? 1 : -1);
                    fang.Motion.Distance = 1.43f*plan.Reach;
                    fang.Motion.FadeOut = .14f*plan.Afterglow;
                    fang.Motion.GrowFrom = .74f;
                }
                for (int i = 0; i < 3; i++)
                {
                    var claw = Part($"Tear {i}",Beam,new(0,.64f*(i-1),1.47f),6.6f,.86f,
                        i == 1 ? light : main,Wake,.51f+i*.054f,.55f);
                    claw.Place.CustomEuler = new(0,46,51);
                    claw.Motion.GrowFrom = .74f;
                }
                Shockwave("Bite",.51f,8,main);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(plan.Burst));
        }
        ApplyIntensity(doc,plan);
        return doc;
    }

    // Model space +X follows the route tangent. All secondary motion is local
    // to that frame, so the same silhouette works on all twelve paths.
    private static SketchDoc ShapedFlight(StudioPlan plan)
    {
        var doc = new SketchDoc { Stage = "cast", FlightPath = plan.Path, FlightTuning = plan.Motion };
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var dark = .27f * main + new Vector3(.035f, .016f, .07f);
        SketchPiece Part(string name, SketchShapeKind kind, Vector3 at, float w, float h,
            Vector3 tint, SketchSurface surface, float alpha, Vector3 rotation = default)
        {
            var p = doc.AddPiece(kind);
            p.Name = name;
            p.Shape.Width = w;
            p.Shape.Height = h;
            p.Place.Origin = at;
            p.Place.Facing = SketchFacing.Custom;
            p.Place.CustomEuler = rotation;
            p.Look.Colour = tint;
            p.Look.Surface = surface;
            p.Look.Alpha = alpha;
            p.Motion.Mode = SketchTravelMode.ToTarget;
            p.Motion.Speed = plan.Speed;
            p.Motion.Duration = 1;
            p.Motion.FadeOut = 0;
            return p;
        }
        void Trail(SketchPiece p, float length, Vector3 colour)
        {
            if (!plan.Trail) return;
            p.Extras.Trail.Preset = SketchTrailPreset.SoftWide;
            p.Extras.Trail.Length = length * plan.Wake;
            p.Extras.Trail.Colour = colour;
        }
        SketchPiece Line(string name, Vector3 a, Vector3 b, float width, Vector3 colour)
        {
            var d = b - a;
            var angle = new Vector3(0, -Asin(d.Z / d.Length()), Atan2(d.Y, d.X)) * (180 / PI);
            return Part(name, Beam, (a+b)/2, d.Length()*1.28f, width, colour, Wake, .86f, angle);
        }
        void Rim(string name, Vector3 pos, float diameter, float tube, Vector3 colour)
        {
            var rim = Part(name,Torus,pos,diameter,diameter,colour,Runestone,.98f);
            rim.Shape.Thickness = tube;
            rim.Shape.Segments = 36;
        }
        switch (plan.Form)
        {
            case StudioForm.Dice:
                DiceFlight(new Sculpt(doc, plan.Speed), plan, main, light);
                break;
            case StudioForm.Aurochs:
                AurochsFlight(new Sculpt(doc, plan.Speed), plan, main, light);
                break;
            case StudioForm.Panther:
                PantherFlight(new Sculpt(doc, plan.Speed), plan, main, light);
                break;
            case StudioForm.Eagle:
                EagleFlight(new Sculpt(doc, plan.Speed), plan, main, light);
                break;
            case StudioForm.Glyph:
                GlyphFlight(new Sculpt(doc, plan.Speed), plan, main, light);
                break;
            case StudioForm.Plume:
                PlumeFlight(new Sculpt(doc, plan.Speed), plan, main, light);
                break;
            case >= StudioForm.Arrow and <= StudioForm.Net:
            case StudioForm.Kunai:
                ShotFlight(new Sculpt(doc, plan.Speed), plan, main, light);
                break;
            case StudioForm.Card:
            case StudioForm.Chip:
                CardFlight(new Sculpt(doc, plan.Speed), plan, main, light);
                break;
            case StudioForm.Moon:
                MoonFlight(new Sculpt(doc, plan.Speed), plan, main, light);
                break;
            case StudioForm.Umbra:
            {
                var amber = new Vector3(1,.48f,.12f);
                Part("Outer haze",Disc,default,4.45f,4.45f,main,Smoke,.54f).Place.Facing=SketchFacing.FaceCamera;
                var shadow=Part("Singularity",Sphere,default,1.53f,1.53f,new(.036f,.011f,.085f),Plasma,1);
                shadow.Look.Blend=SketchBlend.Alpha;
                shadow.Shape.Segments=32;
                Part("Photon edge",Disc,default,3.07f,3.07f,amber,Corona,1).Place.Facing=SketchFacing.FaceCamera;
                var disk=Part("Infall",Disc,default,4.51f,4.51f,main,Accretion,1,new(74,0,18));
                disk.Motion.SpinDegreesPerSecond=126;
                var jet=Part("Shear",Disc,default,3.75f,3.75f,amber,Accretion,.93f,new(64,0,16));
                jet.Motion.SpinDegreesPerSecond=-197;
                // Scattered fragments spiral in the inclined plane. Their
                // offset from the pivot keeps the orbit through release.
                for (int i=0;i<13;i++)
                {
                    float a=Tau*i/13, distance=1.29f+.22f*(i%4);
                    var fragment=Part($"Infalling stone {i}",BevelBlock,default,
                        .16f+.065f*(i%3),.11f,i%3==0 ? amber:light,Bronze,1,new(74,0,18));
                    fragment.Place.Offset=distance*new Vector3(Cos(a),0,Sin(a));
                    fragment.Motion.SpinDegreesPerSecond=126;
                    fragment.Look.Blend=SketchBlend.Alpha;
                }
                Trail(Part("Escape",Disc,new(0,0,.77f),.71f,.71f,light,Starburst,1),.38f,main);
                break;
            }
            case StudioForm.Sun:
                var sun = Part("Photosphere",Sphere,default,1.47f,1.47f,main,Plasma,1);
                sun.Look.UvScroll = new(.31f,.14f);
                sun.Shape.Segments=32;
                Part("Corona",Disc,default,2.76f,2.76f,light,Corona,.89f).Place.Facing=SketchFacing.FaceCamera;
                for (int i=0; i<9; i++)
                {
                    float a=Tau*i/9;
                    var flare=Part($"Spicule {i}",Beam,new(-.23f,.59f*Cos(a),.59f*Sin(a)),
                        1.51f,.52f,i%3==0?light:main,Flame,.78f,new(i*40,0,0));
                    if (i%3==0) Trail(flare,.39f,main);
                }
                break;
            case StudioForm.Needle:
                var point = Part("Glowing tip",Sphere,new(.39f,0,0),.23f,.23f,light,Plain,1);
                Trail(point,.48f,main);
                var dart=Part("Glass shaft",Cylinder,new(-.18f,0,0),.19f,1.54f,main,Flute,
                    .88f,new(0,90,0));
                dart.Shape.Segments=14;
                dart.Look.UvScroll=new(.7f,0);
                Part("White heart",Cylinder,new(-.12f,0,0),.058f,1.53f,Vector3.One,Plain,.8f,new(0,90,0));
                Line("Light lance",new(-1.8f,0,0),new(.82f,0,0),.19f,light);
                Line("Prismatic fringe",new(-2.28f,0,0),new(.66f,0,0),.41f,main);
                break;
            case StudioForm.Chakram:
                Rim("Cutting edge",default,1.85f,.054f,light);
                Rim("Grip",default,1.05f,.15f,main);
                var disc=Part("Damask",Disc,default,1.9f,1.9f,main,Sundial,1);
                disc.Place.Facing=SketchFacing.Flat;
                disc.Motion.SpinDegreesPerSecond=435;
                for (int i=0;i<10;i++)
                {
                    float a=Tau*i/10;
                    var tine=Part($"Tooth {i}",Cone,new(.83f*Cos(a),.83f*Sin(a),0),.29f,.76f,
                        i%2==0?light:main,Runestone,.94f,new(0,90,i*36+45));
                    tine.Shape.Segments=4;
                    if (i%5==0) Trail(tine,.24f,main);
                }
                break;
            case StudioForm.Lotus:
                Part("Pollen",Sphere,new(0,0,.16f),.49f,.49f,light,Plasma,.74f);
                for (int i=0;i<14;i++)
                {
                    float a=Tau*i/7+(i<7?0:.44f), r=i<7?.54f:.29f;
                    var petal=Part($"Sepal {i}",FacetedBlade,new(r*Cos(a),r*Sin(a),i<7?.05f:.3f),.5f,1.23f,
                        i<7?main:Vector3.Lerp(main,light,.54f),Runestone,.94f,new(0,i<7?64:27,a*180/PI));
                    petal.Look.Blend=SketchBlend.Alpha;
                    var rim=Part($"Sunlit rim {i}",FacetedBlade,petal.Place.Origin,.53f,1.29f,
                        i<7?main:light,Flute,.43f,petal.Place.CustomEuler);
                    rim.Look.UvScroll=new(.13f,-.41f);
                    if (i%4==0) Trail(petal,.27f,main);
                }
                break;
            case StudioForm.Meteor:
                var stone=Part("Basalt",Sphere,default,1.24f,1.37f,dark,Runestone,1);
                stone.Shape.Segments=7;
                stone.Look.Blend=SketchBlend.Alpha;
                stone.Motion.SpinAboutForward=true;
                stone.Motion.SpinDegreesPerSecond=220;
                for(int i=0;i<10;i++)
                {
                    float a=Tau*i/10;
                    var rock=Part($"Crust {i}",BevelBlock,new(.34f*Sin(3*a),.54f*Cos(a),.54f*Sin(a)),
                        .54f,.71f,i%3==0?main:dark,Runestone,1,new(i*36,19,i*23));
                    rock.Place.Parent=stone.Name;
                    rock.Look.Blend=SketchBlend.Alpha;
                    var seam=Line($"Melt {i}",new(-1.24f,.39f*Cos(a),.39f*Sin(a)),
                        new(.44f,.76f*Cos(a),.76f*Sin(a)),.34f,i%3==1?light:main);
                    seam.Place.Parent=stone.Name;
                    if(i%3==0) Trail(seam,.33f,main);
                }
                break;
            case StudioForm.Lantern:
                var paper=Part("Paper",Cylinder,default,.98f,1.1f,main,Plasma,.85f);
                paper.Shape.Segments=8;
                Part("Wick",Sphere,default,.53f,.8f,light,Flame,1);
                for (int i=-1;i<=1;i++)
                {
                    Rim($"Band {i}",new(0,0,i*.52f),1.06f,.069f,light);
                    if (i!=0) Part($"Cap {i}",Cone,new(0,0,i*.71f),1.09f,.33f,main,Runestone,1,
                        new(0,i<0?180:0,0)).Shape.Segments=8;
                    Trail(Line($"Tassel {i}",new(0,i*.29f,-.54f),new(-.84f,i*.4f,-1.21f+.19f*Abs(i)),.15f,light),.25f,main);
                }
                break;
            case StudioForm.Bell:
                // A flared wall under a rounded shoulder, with a thick lip at the mouth.
                // A straight cylinder read as a drum, whatever it was made of.
                var metal=Vector3.Lerp(main,light,.5f);
                var brass=Part("Bell metal",Cone,new(0,0,.12f),1.72f,1.5f,metal,Machined,1);
                brass.Look.Blend=SketchBlend.Solid;
                brass.Shape.Segments=40;
                brass.Look.UvScroll=new(.27f,0);
                var shoulder=Part("Shoulder",Sphere,new(0,0,.38f),.98f,.8f,Vector3.Lerp(metal,Vector3.One,.14f),Machined,1);
                shoulder.Look.Blend=SketchBlend.Solid;
                shoulder.Shape.Segments=28;
                var lip=Part("Lip",Torus,new(0,0,-.59f),1.72f,1.72f,metal*.86f,Machined,1);
                lip.Look.Blend=SketchBlend.Solid;
                lip.Shape.Thickness=.1f;
                lip.Shape.Segments=40;
                Rim("Sound bow",new(0,0,-.66f),1.84f,.03f,main);
                for(int i=0;i<8;i++)
                {
                    float a=Tau*i/8;
                    var rib=new Vector3(Cos(a),Sin(a),0);
                    var stud=Part($"Stud {i}",BevelBlock,.67f*rib-Vector3.UnitZ*.24f,.12f,.13f,light,Runestone,.86f,new(45,0,i*45));
                    if (i%2==0)
                        Part($"Chime {i}",Disc,stud.Place.Origin,.54f,.54f,light,Starburst,.7f).Place.Facing=SketchFacing.FaceCamera;
                }
                Trail(Part("Clapper",Sphere,new(0,0,-.78f),.46f,.46f,light,Plain,1),.31f,light);
                Part("Crown",Torus,new(0,0,.9f),.45f,.45f,light,Runestone,1,new(90,0,0));
                break;
            case StudioForm.Scythe:
                for(int i=0;i<14;i++)
                {
                    Vector3 Edge(float t) => new(.48f-1.44f*t*t,1.68f*t,.48f*t);
                    var blade=Line($"Sickle {i}", Edge((i-7)/7f),Edge((i-6)/7f),.18f+.42f*Sin(PI*i/14),main);
                    Line($"Honed edge {i}", Edge((i-7)/7f)+new Vector3(.08f,0,0),
                        Edge((i-6)/7f)+new Vector3(.08f,0,0),.17f,light);
                    if (i is 0 or 13) Trail(blade,.47f,main);
                }
                break;
            case StudioForm.Quill:
                Trail(Line("Shaft",new(-1.3f,0,0),new(1.11f,0,0),.18f,light),.39f,light);
                for(int i=0;i<18;i++)
                {
                    float x=.64f-i/9f, w=(i%2==0?1:-1)*(.13f+.4f*Sin(i*PI/18));
                    Line($"Vane {i}",new(x,0,0),new(x-.51f,.49f*w,w),.23f,i%3==0?light:main);
                }
                break;
            case StudioForm.Cage:
                Vector3 Corner(int i) => new(.72f*Cos(i*PI/2),.72f*Sin(i*PI/2),0);
                for(int i=0;i<4;i++)
                {
                    Line($"Girdle {i}",Corner(i),Corner(i+1),.18f,main);
                    foreach (int sign in new[]{-1,1})
                        Line($"Strut {sign}/{i}",Corner(i),new(0,0,sign*1.04f),.17f,light);
                }
                Trail(Part("Captive star",Sphere,default,.54f,.54f,main,Plasma,1),.42f,main);
                break;
            case StudioForm.Tide:
                for(int i=0;i<11;i++)
                {
                    float y=(i-5)*.24f, height=1.42f-.57f*y*y;
                    var foam=Part($"Foam {i}",Sphere,new(.38f,y,height-.51f),.38f,.29f,light,Plasma,.9f);
                    Line($"Swell {i}",new(-.8f,y,-.49f),new(0,y,height-.55f),.6f,main);
                    Line($"Lip {i}",new(-.16f,y,height-.61f),new(.62f,y,height-.54f),.32f,light);
                    if(i%3==0) Trail(foam,.33f,main);
                }
                break;
            case StudioForm.Comet:
                Part("Nucleus",Sphere,default,.71f,.71f,light,Plasma,1);
                for(int i=-1;i<=1;i++)
                    Trail(Line($"Tail {i}",new(-2.74f+.65f*Abs(i),i*.41f,i*.28f),new(.16f,0,0),
                        i==0?.71f:.33f,i==0?light:main),.48f,main);
                break;
            case StudioForm.Fork:
                Vector3[] knots = [new(-1.55f,0,-.24f), new(-.59f,.1f,.29f), new(-.78f,0,-.17f),
                    new(.23f,0,.21f), new(.09f,-.06f,-.17f), new(1.02f,0,.04f)];
                for (int i=1; i<knots.Length; i++)
                {
                    Line($"Bolt {i}", knots[i-1], knots[i], .38f, main);
                    Line($"Filament {i}", knots[i-1], knots[i], .12f, light);
                    if (i is 2 or 4)
                    {
                        int side = i-3;
                        var tip = knots[i] + new Vector3(-.68f, side*.6f, side*.41f);
                        Trail(Line($"Fork {i}", tip, knots[i], .17f, main), .34f, main);
                    }
                }
                break;
            case StudioForm.Firebird:
            case StudioForm.Moth:
                bool bird = plan.Form == StudioForm.Firebird;
                Part("Breast", Sphere, default, .34f, bird ? 1.26f : .76f, dark, Plasma, 1, new(0,90,0))
                    .Look.Blend = SketchBlend.Alpha;
                Part("Crest", Cone, new(.43f,0,.09f), .26f,.64f, light, Plasma,.88f, new(0,78,0));
                for (int side=-1; side<=1; side+=2)
                {
                    // Two staggered rows. The outer tips lag the shoulder on each beat.
                    int count = bird ? 8 : 4;
                    for (int i=0; i<count; i++)
                    {
                        float t = i/(count-1f);
                        float span = bird ? 1.75f-.99f*t : i < 2 ? 1.07f : .78f;
                        var root = new Vector3(.29f-.69f*t,side*.06f,.04f);
                        var rot = new Vector3(-side*(bird ? 70 : 52), 0, side*((bird ? 19 : -32)+61*t));
                        var wing = Part($"Pinion {side}/{i}", Rect, root, bird ? .34f : .69f, span,
                            i == 0 || i == count-1 ? light : main, bird ? Feather : Leaf, .8f, rot);
                        wing.Place.Offset = new(0,0,span*.48f);
                        // Offset is in the bone's local frame. A short looping translation
                        // gives even the edge-on view a visible downstroke.
                        for (int k=0; k<=32; k++)
                        {
                            float beat = (bird ? 2 : 4)*Tau*k/32 - t*1.2f;
                            wing.Motion.Path.Add(root + new Vector3(0,side*.08f*Cos(beat),.16f*span*Sin(beat)));
                        }
                        if (!bird && i is 0 or 2)
                        {
                            var spot = Part($"Eyespot {side}/{i}", Disc, root,.42f,.42f, light,Corona,.95f,rot);
                            spot.Place.Offset = new(0,0,span*.67f);
                            spot.Motion.Path.AddRange(wing.Motion.Path);
                        }
                    }
                    var plume = Line($"Train {side}", new(bird ? -1.75f : -.9f,side*.38f,-.16f),
                        new(-.08f,0,0), bird ? .41f : .13f, main);
                    Trail(plume, bird ? .53f : .29f, main);
                }
                break;
            case StudioForm.Seal:
                var hub = Part("Wheel axis", Disc, default,.02f,.02f,main,Plain,0);
                hub.Motion.SpinAboutForward = true;
                hub.Motion.SpinDegreesPerSecond = 180;
                for (int i=0; i<2; i++)
                {
                    var rim = Part($"Gilt rim {i}", Torus, new(-.16f*i,0,0),1.55f-i*.35f,1.55f-i*.35f,
                        i == 0 ? main : light, Runestone,.94f,new(0,90,0));
                    rim.Shape.Segments = 40;
                    rim.Shape.Thickness = .055f;
                    // The wake leaves the rim. A ribbon on a tooth of the turning carrier drew stray lines.
                    if (i == 0) Trail(rim,.37f,main);
                }
                Part("Sun stamp", Rect, default,1.3f,1.3f,light,ThunderSigil,.91f,new(0,0,90)).Place.Parent = hub.Name;
                for (int i=0; i<8; i++)
                {
                    float a = i*Tau/8;
                    var tooth = Part($"Sun ray {i}", Cone, new(0,-.88f*Sin(a),.88f*Cos(a)),
                        .18f,i%2==0 ? .49f : .26f, light, Runestone,1,new(45*i,0,0));
                    tooth.Place.Parent = hub.Name;
                }
                break;
            case StudioForm.Prism:
            case StudioForm.Thorn:
                bool thorn = plan.Form == StudioForm.Thorn;
                var spine = Part("Spine", FacetedBlade, default,.58f,2.13f,dark,Runestone,1,new(0,90,0));
                spine.Look.Blend = SketchBlend.Alpha;
                Line("Bright edge",new(-1.37f,0,.02f),new(1.1f,0,0),.28f,light);
                for (int i=0; i<5; i++)
                {
                    float a = i*Tau/5;
                    var at = new Vector3(-.19f-.09f*i,-.24f*Sin(a),.24f*Cos(a));
                    var barb = Part($"Barb {i}", thorn ? Rect : Cone, at, thorn ? .39f : .19f,
                        thorn ? 1.04f : 1.51f, i%2==0 ? light : main, thorn ? Leaf : Plasma,
                        .87f,new(i*72,thorn ? -51 : 74,0));
                    if (i is 0 or 2) Trail(barb,thorn ? .28f : .45f,main);
                }
                break;
            case StudioForm.Wyrm:
                for (int i=0; i<15; i++)
                {
                    float t = i/14f, width = .46f-.36f*t;
                    var at = new Vector3(.64f-2.49f*t,0,0);
                    var scale = Part($"Scale {i}", Sphere, at,width,width*1.48f, i%3==0 ? light : main,
                        Plasma,.93f,new(0,90,0));
                    for (int k=0; k<=32; k++)
                    {
                        float phase = k*Tau/16-7*t;
                        scale.Motion.Path.Add(at + new Vector3(0,.24f*Cos(phase),.35f*Sin(phase)));
                    }
                }
                // The wake leaves a still point at the tail, not a scale riding its looped wave.
                // On a tight path the donor ribbon still draws in straight pieces: shorten Wake there.
                Trail(Part("Tail light",Disc,new(-1.85f,0,0),.3f,.3f,main,Spark,.5f),.49f,main);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(plan.Form));
        }
        // On the bull the glint sits between the horns, clear of the opaque body.
        bool kunai = plan.Form is StudioForm.Kunai or StudioForm.Card or StudioForm.Chip;
        var glint = Part("Catchlight",Disc,plan.Form switch
            {
                StudioForm.Kunai => new(1.25f,0,0),
                StudioForm.Aurochs => new(2.05f,0,.95f),
                StudioForm.Panther or StudioForm.Eagle => new(1.5f,0,.4f),
                _ => new(.16f,0,0)
            },
            1.57f,1.57f,light,Starburst,.55f*plan.Halo);
        glint.Place.Facing = SketchFacing.FaceCamera;
        if (kunai) glint.Shape.Width = glint.Shape.Height = .54f;
        glint.Extras.Sparks.Preset = kunai ? SketchSparkPreset.None :
            plan.Form == StudioForm.Firebird ? SketchSparkPreset.Embers : SketchSparkPreset.Motes;
        glint.Extras.Sparks.Colour = main;
        glint.Extras.Sparks.Rate = 14;
        glint.Extras.Sparks.Speed = .72f;
        if (plan.Lightning)
            for (int i=0; i<3; i++)
            {
                var arc = Part($"Static {i}",Beam,new(-.35f,0,0),2.14f,.58f,main,Plain,.72f,new(i*60,0,0));
                arc.Look.Image = @"Spells\Lightning3.blp";
                arc.Motion.FlashEvery = .19f;
                arc.Motion.FlashOn = .093f;
                arc.Motion.JitterDegrees = 17;
                arc.Motion.JitterSeed = i+1;
            }
        ApplyIntensity(doc,plan);
        return doc;
    }
}
