using System.Numerics;
using MSUIClient.Engine.UI;
using MSUIClient.World.Units;
using static MSUIClient.Creator.Sketch.SketchShapeKind;
using static MSUIClient.Creator.Sketch.SketchSurface;

namespace MSUIClient.Creator.Sketch;

public static partial class StudioSketch
{
    public static SketchDoc Flight(StudioPlan plan) => plan switch
    {
        { Sculpture: { } sculpt } => SculptFlight(plan, sculpt),
        { Orb: true } => Orb(plan),
        { Routed: true } => ShapedFlight(plan),
        { Knives: true } => MidnightFan(plan),
        { Axe: true } => Worldsplitter(plan),
        { Blade: true } => Blade(plan),
        _ => Hammer(plan)
    };

    // Crown pieces sit in the plane across the shoulders (local YZ). Layers
    // offset along X keep their depth when the player orbits the camera.
    private static void Crown(Conjuration c, StudioPlan plan, Vector3 main, Vector3 light)
    {
        var gold = new Vector3(1,.66f,.2f);
        var centre = Vector3.Zero;
        SketchPiece RingOf(string name, Vector3 at, float diameter, float thickness, Vector3 tint, float glow)
        {
            var ring = c.Part(name, Torus, at, diameter, diameter, tint, Runestone, glow, 90);
            ring.Shape.Segments = 36;
            ring.Shape.Thickness = thickness;
            return ring;
        }
        SketchPiece Petal(string name, Vector3 at, float w, float h, float tilt, Vector3 tint, SketchSurface art, float glow)
        {
            var p = c.Part(name, Rect, at, w, h, tint, art, glow);
            p.Place.CustomEuler = new(0,tilt,90);
            return p;
        }
        void Delay(SketchPiece p, float time)
        {
            p.Motion.StartAt = time;
            p.Motion.Duration -= time;
        }
        switch (plan.Path)
        {
            case SpellFlightPath.Orrery:
            {
                c.Part("Frozen star", Sphere, centre, 1.45f, 1.45f, new(.09f,.29f,.68f), Plasma);
                c.Part("Glacial current", Sphere, centre, 1.5f, 1.5f, main, Plasma, .58f)
                    .Look.UvScroll = new(-.67f,.23f);
                c.Light("Ice fog", centre, 4.7f, main, Smoke, .23f);
                RingOf("Celestial equator", centre, 3.34f,.024f, main, .67f);
                RingOf("Meridian", centre, 3.13f,.022f, light, .39f);
                for (int s = -1; s <= 1; s += 2)
                {
                    var hub = c.Part($"Axis {s}", Disc, centre, .01f,.01f, main, Plain, 0);
                    hub.Motion.SpinAboutForward = true;
                    hub.Motion.SpinDegreesPerSecond = s * 133;
                    var ring = RingOf($"Orbit {s}", centre, 3.84f,.021f, s<0 ? gold : main, .56f);
                    ring.Place.CustomEuler = new(0, s*32, 0);
                    ring.Place.Parent = hub.Name;
                    for (int j = 0; j < 3; j++)
                    {
                        float a = j*MathF.Tau/3;
                        var pos = 1.92f*new Vector3(.848f*MathF.Cos(a),MathF.Sin(a),-s*.53f*MathF.Cos(a));
                        var moon = c.Part($"Moon {s}/{j}", Sphere, pos, .34f,.34f, s<0 ? gold : light, Plasma, .72f);
                        moon.Place.Parent = hub.Name;
                        var glow = c.Light($"Moonlight {s}/{j}", pos, 1.17f, light, Starburst, .52f);
                        glow.Place.Parent = hub.Name;
                    }
                }
                for (int j = 0; j < 12; j++)
                {
                    float a = MathF.Tau*j/12;
                    var dir = new Vector3(0,MathF.Sin(a),MathF.Cos(a));
                    var shard = c.Stroke($"Crystal {j}", dir*1.4f,dir*(j%2==0 ? 2.26f : 1.91f),
                        .24f, j%2==0 ? light : main, 1, Cone);
                    Delay(shard, j*.021f);
                }
                break;
            }
            case SpellFlightPath.Watcher:
            {
                var dark = new Vector3(.19f,.055f,.28f);
                c.Part("Void", Disc, centre, 2.64f,2.64f, new(.035f,.005f,.06f), Veil)
                    .Place.Facing = SketchFacing.FaceCamera;
                var iris = c.Part("Iris", Disc, centre, 1.65f,1.56f, new(1,.33f,.035f), Iris, 1);
                iris.Place.Facing = SketchFacing.FaceCamera;
                iris.Motion.FadeIn = .26f;
                c.Light("Blood mist", centre, 4.7f, main, Smoke, .23f);
                c.Light("Eclipse", centre, 3.19f, gold, Corona, .94f);
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3[] horn = [new(0,s*1.17f,-.66f),new(0,s*2.03f,.26f),
                        new(.13f,s*2.38f,1.16f),new(.28f,s*1.91f,2.38f)];
                    for (int j = 1; j < horn.Length; j++)
                    {
                        var a = horn[j-1];
                        var b = horn[j];
                        c.Stroke($"Horn {s}/{j}",a,b,.81f-j*.13f,dark,kind:j==3 ? Cone : Cylinder);
                        c.Part($"Junction {s}/{j}",Sphere,a,.84f-j*.12f,.83f-j*.12f,dark);
                        c.Stroke($"Lava {s}/{j}",a,Vector3.Lerp(a,b,.09f),.88f-j*.12f,main,.8f);
                        c.Light($"Coal {s}/{j}",b,1.36f,main,Smoke,.72f);
                    }
                    for (int j = 0; j < 4; j++)
                    {
                        var a = new Vector3(0, s*(.27f+.35f*j), -.91f+.13f*j);
                        var thorn = c.Stroke($"Thorn {s}/{j}", a,a+new Vector3(0,s*.46f,-1.02f+.09f*j),
                            .41f,main,.83f,Cone);
                        Delay(thorn,.035f*j);
                    }
                }
                break;
            }
            case SpellFlightPath.Antlers:
            {
                var amber = new Vector3(1,.54f,.095f);
                c.Part("Sun seed", Sphere, centre, .96f,.96f, amber, Plasma, 1);
                c.Light("Solstice", centre, 2.9f, gold, Corona, 1);
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3[] branch = [new(-.05f,0,-.73f), new(0,s*.95f,-.53f),
                        new(0,s*1.72f,.1f), new(.19f,s*2.21f,1.04f), new(.36f,s*2.31f,2.09f)];
                    for (int j = 1; j < branch.Length; j++)
                    {
                        var a = branch[j-1];
                        var b = branch[j];
                        var wood = c.Stroke($"Bough {s}/{j}",a,b,.42f-.063f*j,gold,.63f,j==4 ? Cone : Cylinder);
                        Delay(wood,.04f*j);
                        var end = b + new Vector3(-.36f, s*(j%2==0 ? .94f : -.36f), j==4 ? .32f : 1.22f);
                        var twig = c.Stroke($"Tine {s}/{j}",b,end,.22f,light,.95f,Cone);
                        Delay(twig,.05f*j);
                        for (int k = -1; k <= 1; k+=2)
                        {
                            var at = Vector3.Lerp(b,end,.67f)+new Vector3(-.05f,k*.23f,.06f);
                            var leaf = Petal($"Leaf {s}/{j}/{k}",at,.44f,.85f,k*51,main,Leaf,.79f);
                            Delay(leaf,.1f+.055f*j);
                            leaf.Motion.SwingDegrees = k*19;
                        }
                        c.Light($"Bud {s}/{j}",end,.93f,light,Starburst,1);
                    }
                }
                break;
            }
            case SpellFlightPath.Wings:
            {
                c.Light("Radiance", centre,3.08f,main,Corona,.7f);
                RingOf("Halo",centre,1.41f,.065f,light,1);
                RingOf("Outer halo",centre,1.68f,.032f,gold,.97f);
                c.Light("Blessing", centre,2.28f,light,Starburst,1);
                for (int s = -1; s <= 1; s += 2)
                {
                    var shoulder = new Vector3(-.17f,s*.71f,-.35f);
                    var elbow = new Vector3(0,s*1.84f,.94f);
                    c.Stroke($"Arch {s}",shoulder,elbow,.19f,light,1);
                    for (int j = 0; j < 11; j++)
                    {
                        float t = j / 10f;
                        var root = Vector3.Lerp(shoulder,elbow,t);
                        float length = 1.12f + t*1.47f;
                        float angle = 136 - 88*t;
                        var feather = Petal($"Flight feather {s}/{j}",root,.67f,length,
                            s*angle,Vector3.Lerp(main,Vector3.One,.64f*t),Feather,.71f);
                        feather.Place.Offset = new(0,0,length*.46f);
                        feather.Motion.SwingDegrees = -s*24;
                        Delay(feather,.021f*j);
                        var down = Petal($"Down {s}/{j}",root-new Vector3(.07f,0,0),.53f,length*.61f,
                            s*(angle-23), light, Feather,.52f);
                        down.Place.Offset = new(0,0,length*.22f);
                        down.Motion.SwingDegrees = -s*15;
                        Delay(down,.035f+.017f*j);
                    }
                    c.Light($"Gleam {s}",elbow,1.22f,light,Starburst,1);
                }
                break;
            }
        }
    }

    private static SketchDoc MidnightFan(StudioPlan plan)
    {
        var c = new Conjuration(plan);
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        for (int i = 0; i < 5; i++)
        {
            float angle = MathF.Tau*i/5;
            var dir = new Vector3(0,MathF.Cos(angle),MathF.Sin(angle));
            var mid = dir*1.47f;
            c.Part($"Nightglass {i}",FacetedBlade,mid,.54f,2.05f,light,Runestone,pitch:90);
            var edge = c.Part($"Venom {i}",FacetedBlade,mid,.57f,2.09f,main,Plasma,.61f,90);
            c.Part($"Pommel {i}",Sphere,mid-Vector3.UnitX*1.15f,.29f,.31f,light,Plasma,1);
            c.Part($"Guard {i}",Cylinder,mid-Vector3.UnitX*.92f,.11f,.88f,light,Runestone,.92f);
            c.Part($"Wisp {i}",Beam,mid-Vector3.UnitX*1.61f,1.8f,.56f,main,Wake,.89f);
            c.Light($"Glint {i}",mid+Vector3.UnitX,1.09f,light,Starburst,.92f);
            if (plan.Trail)
            {
                edge.Extras.Trail.Preset = SketchTrailPreset.Glow;
                edge.Extras.Trail.Colour = main;
                edge.Extras.Trail.Length = .3f*plan.Wake;
            }
            if (plan.Lightning)
            {
                var arc = c.Stroke($"Filament {i}",Vector3.Zero,mid,.065f,light,.7f);
                arc.Motion.FlashEvery = .18f;
                arc.Motion.FlashOn = .055f;
            }
        }
        c.Dust(c.Light("Shadow",Vector3.Zero,2.52f,main,Smoke,.6f),light);
        ApplyIntensity(c.Doc,plan);
        return c.Doc;
    }

    private static SketchDoc Worldsplitter(StudioPlan plan)
    {
        var c = new Conjuration(plan);
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var iron = new Vector3(.35f,.38f,.48f);
        const float grip = SpellMissileLaw.SwingGrip;
        c.Part("Ironwood",Cylinder,new(0,0,-grip*.5f),.17f,grip+.31f,iron);
        c.Part("Heartfire",Cylinder,new(0,0,-grip*.5f),.19f,grip,main,Plasma,.91f).Look.UvScroll = new(0,.7f);
        for (int j = 0; j < 6; j++)
            c.Part($"Binding {j}",Cylinder,new(0,0,-.43f-.49f*j),.26f,.14f,light);
        c.Part("Keystone",BevelBlock,Vector3.Zero,.6f,.71f,iron);
        c.Part("Rune",BevelBlock,Vector3.Zero,.62f,.73f,light,ThunderSigil,1);
        c.Part("Spike",Cone,new(0,0,.67f),.42f,.83f,light,Runestone,.91f);
        for (int s = -1; s <= 1; s+=2)
        {
            var centre = new Vector3(s*.77f,0,0);
            c.Part($"Socket {s}",BevelBlock,centre*.64f,1,.38f,iron);
            for (int k = -1; k <= 1; k++)
            {
                var bit = c.Part($"Crescent {s}/{k}",Rect,centre+new Vector3(0,.087f*k,0),1.13f,1.34f,
                    k==0 ? iron : main,Cleaver,k==0 ? null : .72f);
                bit.Place.MirrorX = s>0;
            }
            var rim = c.Part($"Flame {s}",Rect,new(s*1.06f,0,0),1.16f,1.63f,light,Edge,.98f);
            rim.Place.MirrorX = s>0;
            if (plan.Trail)
            {
                rim.Extras.Trail.Preset = SketchTrailPreset.Glow;
                rim.Extras.Trail.Length = .38f*plan.Wake;
                rim.Extras.Trail.Colour = main;
            }
            if (plan.Lightning)
            {
                var flash = c.Part($"Fork {s}",Beam,centre,1.84f,.44f,light,Plain,.94f,90);
                flash.Look.Image = @"Spells\Lightning3.blp";
                flash.Motion.FlashEvery = .12f;
                flash.Motion.FlashOn = .061f;
                flash.Motion.JitterDegrees = 24;
            }
        }
        c.Dust(c.Light("Fury",Vector3.Zero,3.7f,main,Smoke,.5f),light);
        ApplyIntensity(c.Doc,plan);
        return c.Doc;
    }
}
