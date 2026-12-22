using System.Numerics;
using MSUIClient.Engine.UI;
using MSUIClient.World.Units;
using static MSUIClient.Creator.Sketch.SketchShapeKind;
using static MSUIClient.Creator.Sketch.SketchSurface;
using static System.MathF;

namespace MSUIClient.Creator.Sketch;

public static partial class StudioSketch
{
    // Build a held copy from the same silhouette as the projectile. Bake its size
    // and rest pose, excluding the travel and particle tracks the missile owns.
    private static void RaiseMissile(SketchDoc doc, StudioPlan plan)
    {
        var body = Flight(plan);
        if (body.Pieces.Count + doc.Pieces.Count + 1 > SketchWriter.MaxPieces)
            throw new InvalidOperationException("Choose a simpler gather to leave room for the thrown shape.");
        float seconds = plan.CastMs / 1000f;
        Vector3 centre = Vector3.UnitZ * SpellMissileLaw.ThrowHeight;
        foreach (var part in body.Pieces)
        {
            var p = part.Clone();
            p.Name = "Held " + p.Name;
            p.Place.Parent = null;
            p.Place.Scale *= plan.Size;
            var offset = p.Place.Origin * plan.Size;
            p.Place.Origin = centre + offset*.09f;
            p.Extras = new();
            p.Motion = new()
            {
                StartAt=seconds*.21f, Duration=seconds*.75f, EndAtDuration=false,
                FadeIn=seconds*.24f, FadeOut=0, GrowFrom=.09f, GrowTo=1,
                SpinDegreesPerSecond=part.Motion.SpinDegreesPerSecond,
                SpinAboutForward=part.Motion.SpinAboutForward
            };
            p.Motion.Path.AddRange([p.Place.Origin,centre+offset]);
            doc.Pieces.Add(p);
        }
        // Hold past the cast edge, even for short looping gathers.
        var spark=doc.AddPiece(Disc);
        spark.Name="Suspension";
        spark.Place.Origin=centre;
        spark.Place.Facing=SketchFacing.FaceCamera;
        spark.Shape.Width=spark.Shape.Height=3.4f*plan.Size;
        spark.Look.Surface=Spark;
        spark.Look.Colour=SpellStudioLaw.Colours[plan.Palette].Main;
        spark.Look.Alpha=plan.Form == StudioForm.Umbra ? 0 : .56f;
        spark.Motion.Duration=seconds*1.19f;
        spark.Motion.GrowFrom=.01f;
        spark.Motion.FadeOut=0;
    }

    // A clock built in depth behind the caster. The face leans and turns away from
    // the line of sight, the hands ride in front of it at two depths, an escape wheel
    // turns behind it and a gimbal ring swings around all of it, so a side view shows
    // an ellipse, a ring and moving teeth where the flat dial showed a line.
    private static SketchDoc ClockGather(StudioPlan plan, float seconds, Vector3 focus)
    {
        var s = new Sculpt("precast");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var gilt = Vector3.Lerp(main,light,.45f);
        var pale = Vector3.Lerp(light,Vector3.One,.5f);
        var centre = new Vector3(-.62f,0,2.05f);
        var normal = Vector3.Normalize(new Vector3(.86f,.42f,.28f));
        var right = Vector3.Normalize(Vector3.Cross(Up,normal));
        var up = Vector3.Cross(normal,right);
        Vector3 Face(float angle, float radius, float depth=0) =>
            centre + radius*(Cos(angle)*right + Sin(angle)*up) + depth*normal;
        float end = seconds + .1f;
        SketchPiece Stay(SketchPiece p, float start, float grow=.16f)
        {
            Sprout(p,start*seconds,grow,.12f).Motion.FadeIn = .08f;
            return p;
        }

        var bezel = Stay(s.Add("Bezel",Torus,centre,3.5f,3.5f,gilt,Machined,Aim(normal)),0,.22f);
        bezel.Shape.Thickness = .05f;
        bezel.Shape.Segments = 44;
        var glow = Stay(s.Add("Bezel light",Torus,centre,3.6f,3.6f,light,Runestone,Aim(normal),.7f),.02f,.22f);
        glow.Shape.Thickness = .022f;
        glow.Shape.Segments = 44;
        var chapter = Stay(s.Add("Chapter ring",Torus,centre-.26f*normal,2.5f,2.5f,main,Runestone,Aim(normal),.62f),.06f,.22f);
        chapter.Shape.Thickness = .03f;
        chapter.Shape.Segments = 40;
        // Twelve hours stand out from the bezel one after another. The quarters are longer.
        for (int i=0;i<12;i++)
        {
            float a = PI/2 - Tau*i/12, reach = i%3==0 ? .5f : .3f;
            var hour = Stay(s.Limb($"Hour {i}",Face(a,1.72f),Face(a,1.76f+reach),i%3==0?.3f:.2f,
                i%3==0?pale:gilt,Machined,kind:Cone),.03f+.028f*i,.12f);
            hour.Shape.Segments = 6;
        }
        // Two solid hands at different depths in front of the face. The long one makes
        // one full turn over the cast and both come to rest at twelve.
        for (int i=0;i<2;i++)
        {
            float depth = .2f+.16f*i, length = 1.52f-.5f*i;
            var (_,turn,arm) = s.Hinge($"Hand {i}",centre+depth*normal,normal);
            turn.Motion.StartAt = .08f*seconds;
            turn.Motion.Duration = .84f*seconds;
            turn.Motion.SwingDegrees = i==0 ? 360 : -150;
            if (i==0) turn.Motion.Ease = SketchEase.Linear;
            // Drawn at rest on twelve, laid back by the swing it is about to make.
            float from = PI/2 - turn.Motion.SwingDegrees*PI/180;
            var pivot = centre+depth*normal;
            Vector3 Reach(float r) => pivot + r*(Cos(from)*right + Sin(from)*up);
            var hand = Stay(On(s.Limb($"Hand {i} blade",Reach(-.3f),Reach(length),.34f-.07f*i,pale,HonedSteel,kind:FacetedBlade),arm),.08f);
            hand.Look.Blend = SketchBlend.Alpha;
            Stay(On(s.Limb($"Hand {i} edge",Reach(-.3f),Reach(length+.08f),.38f-.07f*i,light,Flute,.55f,FacetedBlade),arm),.08f);
            Stay(On(s.Light($"Hand {i} point",Reach(length),.5f,pale,Spark,.9f),arm),.1f);
        }
        Stay(s.Ovoid("Arbor",centre+.4f*normal,normal,.36f,.3f,gilt,Machined),.06f);
        // An escape wheel turns behind the face, low on the off side.
        {
            var at = Face(-2.2f,1.05f,-.5f);
            var (_,turn,arm) = s.Hinge("Escape wheel",at,normal);
            turn.Motion.SpinDegreesPerSecond = -135;
            var rim = Stay(On(s.Add("Escape rim",Torus,at,1.2f,1.2f,gilt*.82f,Machined,Aim(normal)),arm),.12f);
            rim.Shape.Thickness = .16f;
            rim.Shape.Segments = 24;
            for (int i=0;i<8;i++)
            {
                float a = Tau*i/8;
                var dir = Cos(a)*right + Sin(a)*up;
                Stay(On(s.Limb($"Escape tooth {i}",at+.56f*dir,at+.82f*dir,.2f,gilt,Machined,kind:Cone),arm),.12f+.01f*i)
                    .Shape.Segments = 4;
            }
        }
        // A gimbal ring swings once around the whole clock, edge on to the face.
        {
            var gimbal = Upright(s,"Gimbal",centre);
            gimbal.Turn.Motion.SpinDegreesPerSecond = 360/seconds;
            var ring = Stay(On(s.Add("Gimbal ring",Torus,centre,3.96f,3.96f,light,Runestone,Aim(right),.66f),gimbal.Arm),.1f,.26f);
            ring.Shape.Thickness = .02f;
            ring.Shape.Segments = 44;
            for (int i=0;i<4;i++)
            {
                float a = Tau*i/4 + PI/4;
                var at = centre + 1.98f*(Cos(a)*normal + Sin(a)*up);
                Stay(On(s.Ovoid($"Gimbal bead {i}",at,up,.2f,.2f,pale,Machined),gimbal.Arm),.14f);
            }
        }
        // The stroke. Light leaves the quarter hours for the hands as the long hand lands on twelve.
        for (int i=0;i<4;i++)
        {
            float a = PI/2 - Tau*i/4;
            var ray = Brief(s.Streak($"Stroke {i}",Face(a,2.2f),focus,.26f,i%2==0?light:main,.85f),(.82f+.02f*i)*seconds,.24f*seconds,.2f);
            ray.Motion.FadeIn = .05f*seconds;
        }
        Flash(s,"Twelve",Face(PI/2,1.9f,.2f),1.8f,pale,.9f*seconds,.2f*seconds);
        var spark = Brief(s.Light("Gathered light",focus,3.3f,light,Starburst,.86f),.56f*seconds,end-.56f*seconds,.02f);
        spark.Motion.GrowSeconds = .4f*seconds;
        spark.Motion.FadeOut = .1f;
        s.Hold(end);
        ApplyIntensity(s.Doc,plan);
        return s.Doc;
    }

    private static SketchDoc VolleyGather(StudioPlan plan)
    {
        var doc = new SketchDoc { Stage="precast" };
        var (_,main,light)=SpellStudioLaw.Colours[plan.Palette];
        float seconds=plan.CastMs/1000f;
        Vector3 focus = SpellMissileLaw.Raised(plan.Path) && plan.Routed
            ? new(0,0,SpellMissileLaw.ThrowHeight) : new(.44f,0,1.49f);
        SketchPiece Add(string name, SketchShapeKind kind, Vector3 at, float w, float h,
            SketchSurface mask, Vector3 tint, float start, float stop)
        {
            var p=doc.AddPiece(kind);
            p.Name=name;
            p.Place.Origin=at;
            p.Place.Facing=SketchShapes.IsSolid(kind) ? SketchFacing.Custom : SketchFacing.FaceCamera;
            p.Look.Colour=tint;
            p.Look.Surface=mask;
            p.Look.Alpha=.86f;
            p.Shape.Width=w;
            p.Shape.Height=h;
            p.Motion.StartAt=seconds*start;
            p.Motion.Duration=seconds*(stop-start);
            p.Motion.FadeIn=Min(.14f*seconds,p.Motion.Duration*.34f);
            p.Motion.FadeOut=Min(.13f*seconds,p.Motion.Duration*.38f);
            p.Motion.EndAtDuration=true;
            p.Motion.GrowFrom=.14f;
            return p;
        }
        void Curve(SketchPiece p, Func<float,Vector3> sample)
        {
            for (int k=0;k<=28;k++) p.Motion.Path.Add(sample(k/28f));
            p.Place.Origin=p.Motion.Path[0];
        }
        if (plan.Gather == StudioGather.Hone)
        {
            return HoneGather(plan,seconds,plan.HandThrownKunai ? Vector3.Zero : focus);
        }
        if (plan.Gather == StudioGather.Clock) return ClockGather(plan,seconds,focus);
        var spark=Add("Gathered light",Disc,focus,2.7f,2.7f,Starburst,light,.56f,1.18f);
        spark.Motion.GrowFrom=.02f;
        if (plan.Gather == StudioGather.Vortex)
        {
            for (int k=0;k<2;k++)
            {
                var wrap=Add($"Current {k}",Cylinder,new(0,0,1.22f),
                    3.36f-k*.63f,2.62f-k*.33f,Slipstream,k==0 ? main:light,.02f+.13f*k,1.02f);
                wrap.Shape.Segments=SketchSolids.MaxSegments;
                wrap.Look.UvScroll=new((-1.55f-k*.42f)/seconds,0);
                wrap.Motion.GrowFrom=1;
                wrap.Motion.GrowTo=.25f;
                Curve(wrap,t=>Vector3.Lerp(new(0,0,1.21f),focus,Pot(t)));
            }
        }
        for (int i=0;i<24;i++)
        {
            float a=i*Tau/24, side=i%2==0 ? -1 : 1, n=(i/2)/11f;
            Vector3 radial=new(Cos(a),Sin(a),0);
            Vector3 hand=new(.4f,.49f*side,1.33f);
            Vector3 up=Vector3.UnitZ;
            Vector3 tint=i%3==0?light:main;
            float delay=.02f*(i%9);
            switch (plan.Gather)
            {
                case StudioGather.Vortex:
                {
                    // Travel on tilted, eccentric spirals. Each flake gradually
                    // trades its orbit for a direct line to the palm.
                    var p=Add($"Spindrift {i}",FacetedBlade,default,.115f,.45f,Flute,tint,
                        .22f*n,.81f+.19f*n);
                    p.Place.CustomEuler=new(28,i*34,21*i);
                    p.Motion.SwingDegrees=355;
                    p.Motion.GrowFrom=.92f;
                    p.Motion.GrowTo=.25f;
                    Curve(p,t=>{
                        float angle=a+Tau*t*1.28f;
                        return Vector3.Lerp(new Vector3(1.38f*Cos(angle),1.75f*Sin(angle),
                            .36f+1.49f*t+.38f*Sin(2*angle+a)),focus,t*t*t);
                    });
                    p.Extras.Trail.Preset=SketchTrailPreset.ThinWhite;
                    p.Extras.Trail.Colour=tint;
                    p.Extras.Trail.Length=.16f;
                    break;
                }
                case StudioGather.Shroud:
                {
                    float height=1.81f+n*1.61f;
                    var veil=Add($"Veil {i}",Rect,default,.71f,height,SketchSurface.Silk,main,delay,.82f+.17f*n);
                    if(i%3!=0)
                    {
                        veil.Look.Blend=SketchBlend.Alpha;
                        veil.Look.Colour=main*.14f;
                        veil.Look.Alpha=1;
                    }
                    else veil.Look.Alpha=.66f;
                    veil.Motion.GrowFrom=.61f;
                    veil.Motion.GrowTo=.18f;
                    veil.Place.Facing=SketchFacing.Custom;
                    veil.Place.CustomEuler=new(0,-side*16,90+32*Cos(a));
                    veil.Motion.SwingDegrees=side*43;
                    Curve(veil,t=>Vector3.Lerp(new Vector3(1.45f*Cos(a+t*2),1.45f*Sin(a+t*2),
                        .11f+height*.5f*Sin(PI*t)),focus,Pot(t)));
                    var coal=Add($"Coal {i}",Disc,default,.41f,.41f,Spark,light,delay,.89f+.11f*n);
                    Curve(coal,t=>Vector3.Lerp(radial*1.63f,focus,t)+up*Sin(PI*t)*(.65f+n));
                    break;
                }
                case StudioGather.Pinions:
                {
                    var quill=Add($"Feather {i}",Rect,default,.58f,1.92f-.62f*n,Feather,tint,.29f*n,.84f+.16f*n);
                    quill.Place.Facing=SketchFacing.Custom;
                    quill.Place.CustomEuler=new(12*side,side*(101-87*n),90+side*(32-51*n));
                    quill.Motion.SwingDegrees=-side*(53+22*n);
                    quill.Look.Alpha=.7f;
                    quill.Motion.GrowFrom=.58f;
                    Curve(quill,t=>Vector3.Lerp(new Vector3(-.44f-.77f*n,side*(.56f+1.62f*Cos(1.61f*n)),.67f+2.18f*n),
                        focus,t*t*t) + new Vector3(.41f,side*.39f,.47f*n)*Sin(PI*t));
                    if (i%3==0) quill.Extras.Trail.Preset=SketchTrailPreset.ThinWhite;
                    break;
                }
                case StudioGather.Palms:
                {
                    if (i<2)
                    {
                        Add($"Palm {i}",Disc,hand,1.48f,1.48f,Spark,main,0,.95f);
                        Add($"Pulse {i}",Disc,hand,1.13f,1.13f,Wave,light,.16f,.86f);
                    }
                    var p=Add($"Finger {i}",Disc,hand,.42f,.42f,Spark,tint,.04f+.4f*n,.81f+.18f*n);
                    Curve(p,t=>Vector3.Lerp(hand,focus,t)+
                        new Vector3(.23f*Sin(Tau*t+a),side*(.51f+.44f*n),.81f*Cos(a+Tau*t))*Sin(PI*t));
                    p.Extras.Trail.Preset=SketchTrailPreset.ThinWhite;
                    p.Extras.Trail.Length=.21f;
                    break;
                }
                case StudioGather.Wings:
                {
                    float angle=.24f+n*1.47f;
                    Vector3 spread=new(-.35f,side*(.46f+1.01f*Cos(angle)),1.12f+1.12f*Sin(angle));
                    var p=Add($"Pinion {i}",Beam,spread,1.3f+1.47f*n,.32f,Wake,tint,.31f*n,.97f);
                    p.Place.CustomEuler=new(0,-angle*180/PI,side*104);
                    Curve(p,t=>Vector3.Lerp(spread,focus,Pot(t)) + up*.31f*Sin(t*PI));
                    break;
                }
                case StudioGather.Undertow:
                {
                    if (i<3)
                    {
                        var pool=Add($"Whirlpool {i}",Disc,new(0,0,.09f),5-i,5-i,Wave,tint,.12f*i,.95f);
                        pool.Place.Facing=SketchFacing.Flat;
                        pool.Motion.GrowFrom=1;
                        pool.Motion.GrowTo=.18f;
                    }
                    var p=Add($"Droplet {i}",Sphere,default,.17f,.31f,Plasma,tint,delay,.79f+.19f*n);
                    Curve(p,t=>Vector3.Lerp(new(2*Cos(a+t*5),2*Sin(a+t*5),.12f),focus,t*t)
                        +up*Sin(t*PI)*n);
                    p.Extras.Trail.Preset=SketchTrailPreset.SoftWide;
                    p.Extras.Trail.Length=.31f;
                    break;
                }
                case StudioGather.Blossom:
                {
                    // Offset the two ranks. Even at full closure there is a dark
                    // side and a sunlit lip, with air between the opening petals.
                    bool inner=i%2==0;
                    var p=Add($"Bract {i}",Rect,default,inner?.34f:.52f,inner?.79f:1.16f,
                        Leaf,inner?light:main,delay,.88f+.12f*n);
                    p.Place.Facing=SketchFacing.Custom;
                    p.Place.CustomEuler=new(0,inner?24:48,a*180/PI+90);
                    p.Look.Blend=inner?SketchBlend.Additive:SketchBlend.Alpha;
                    p.Look.Alpha=inner?.47f:.94f;
                    p.Motion.GrowTo=.48f;
                    p.Motion.SwingDegrees=side*32;
                    Curve(p,t=>Vector3.Lerp(radial*1.41f+up*.23f,focus+radial*.16f,t*t)+
                        up*Sin(t*PI)*(inner?1.44f:.89f));
                    break;
                }
                case StudioGather.Forge:
                {
                    if(i==0) Add("Fault",Disc,new(0,0,.066f),5,5,Fracture,main,0,.86f).Place.Facing=SketchFacing.Flat;
                    var p=Add($"Ore {i}",BevelBlock,default,.29f+.23f*n,.48f,Runestone,tint,delay,.77f+.2f*n);
                    p.Place.CustomEuler=new(30*i,40*i,21*i);
                    p.Motion.SwingDegrees=220;
                    p.Motion.GrowFrom=.51f;
                    p.Motion.GrowTo=.22f;
                    if(i%3!=0) { p.Look.Blend=SketchBlend.Alpha; p.Look.Colour=main*.29f; }
                    Curve(p,t=>Vector3.Lerp(radial*1.65f,focus,Pot(t))+up*Sin(PI*t)*(1.12f+n));
                    break;
                }
                case StudioGather.Clock:
                {
                    var centre=new Vector3(-.39f,0,1.69f);
                    if(i==0)
                    {
                        var dial=Add("Dial",Disc,centre,3.55f,3.55f,Sundial,main,0,.99f);
                        dial.Place.Facing=SketchFacing.Custom;
                        dial.Place.CustomEuler=new(0,0,90);
                        dial.Motion.GrowFrom=.72f;
                    }
                    var mark=Add($"Tick {i}",Beam,centre+new Vector3(0,1.57f*Cos(a),1.57f*Sin(a)),
                        i%3==0?.64f:.29f,.16f,Wake,tint,.014f*i,.96f);
                    mark.Place.CustomEuler=new(0,-15*i,90);
                    if(i<2)
                    {
                        var handBeam=Add($"Hand {i}",Beam,centre,2.9f-i*.63f,.17f,Wake,light,.1f,.97f);
                        handBeam.Place.CustomEuler=new(0,0,90);
                        handBeam.Motion.SwingDegrees=i==0?360:-155;
                    }
                    break;
                }
                case StudioGather.Swarm:
                {
                    var p=Add($"Wisp {i}",Disc,default,.63f,.63f,Spark,tint,delay,.72f+.28f*n);
                    p.Motion.GrowFrom=.91f;
                    Curve(p,t=>Vector3.Lerp(new(1.63f*Cos(a+6*t),1.63f*Sin(a+6*t),
                        .39f+n*2.64f+.37f*Sin(a+t*11)),focus,t*t));
                    p.Extras.Trail.Preset=SketchTrailPreset.ThinWhite;
                    break;
                }
                case StudioGather.Mantle:
                {
                    var p=Add($"Thread {i}",Beam,default,1.88f,.19f,Wake,tint,.44f*n,.76f+.24f*n);
                    p.Place.CustomEuler=new(0,90,0);
                    Curve(p,t=>Vector3.Lerp(.98f*radial+up*(3.89f-2.81f*t),focus,Pot(t)));
                    break;
                }
            }
        }
        ApplyIntensity(doc,plan);
        return doc;

        static float Pot(float t) => t*t*t*t;
    }
}
