using System.Numerics;
using MSUIClient.Engine.UI;
using static MSUIClient.Creator.Sketch.SketchShapeKind;
using static MSUIClient.Creator.Sketch.SketchSurface;
using static System.MathF;

namespace MSUIClient.Creator.Sketch;

// Shots (Arsenal, December 19): missiles loosed from a bow, a gun or the hand, and what
// each leaves where it lands. A flight's +X is its heading. Visuals only.
public static partial class StudioSketch
{
    private static readonly Vector3 Wood = new(.62f, .44f, .26f), Steel = new(.86f, .88f, .93f), Iron = new(.3f, .31f, .36f),
        Hemp = new(.74f, .62f, .4f), Dust = new(.62f, .55f, .46f), Soot = new(.09f, .08f, .08f);

    private static SketchPiece Board(Sculpt s, string name, Vector3 at, float w, float h, Vector3 tint, Vector3 along, Vector3 across)
    {
        var p = s.Add(name, Rect, at, w, h, tint, Plank, Pose(along, across));
        p.Look.Blend = SketchBlend.Solid;
        return p;
    }

    // An arrow from nock to point. Returns its parts so a landing can move them together.
    private static List<SketchPiece> ArrowParts(Sculpt s, string name, Vector3 point, Vector3 heading, float length, Vector3 fletch,
        bool head = true)
    {
        var d = Vector3.Normalize(heading);
        var nock = point - d * length;
        var side = Vector3.Normalize(Vector3.Cross(d, Abs(d.Z) > .9f ? Vector3.UnitX : Up));
        var over = Vector3.Cross(side, d);
        var parts = new List<SketchPiece> { s.Limb(name + " shaft", nock, point - d * .3f, .075f, Wood, Bark) };
        parts[0].Shape.Segments = 6;
        if (head)
        {
            parts.Add(s.Limb(name + " head", point - d * .36f, point, .2f, Steel, Ivory, kind: Cone));
            parts[1].Shape.Segments = 4;
        }
        // Slender vanes. A board near square reads as a disc.
        parts.Add(Board(s, name + " vane", nock + d * .34f, .5f, .12f, fletch, d, side));
        parts.Add(Board(s, name + " cross vane", nock + d * .34f, .5f, .12f, fletch, d, over));
        return parts;
    }

    // Bank the knife so the cutting plane stays legible
    // from both the side and a camera looking over the caster's shoulder.
    private static readonly Vector3 KunaiSpan = Vector3.Normalize(new Vector3(0,.43f,1));

    private static void KunaiParts(Sculpt s, StudioPlan plan, Vector3 main, Vector3 light, bool flight)
    {
        var x = Vector3.UnitX;
        var across = KunaiSpan;
        var blade = Pose(across,x);
        var silver = Vector3.Lerp(light,Vector3.One,.42f);
        var brass = new Vector3(.94f,.66f,.31f);
        s.Add("Kite blade",FacetedBlade,.54f*x,.81f,1.44f,silver,HonedSteel,blade);
        s.Add("Wrapped grip",Cylinder,-.46f*x,.148f,.68f,new(.12f,.16f,.23f),Ivory,Aim(x));
        for (int i=0; i<6; i++)
            s.Add($"Binding {i}",Cylinder,(-.695f+.09f*i)*x,.158f,.057f,
                new(.34f,.41f,.51f),Ivory,Aim(x+.29f*across));
        foreach (int side in new[] {-1,1})
        {
            s.Add($"Ferrule {side}",Cylinder,(-.46f+side*.306f)*x,.197f,.079f,brass,Bronze,Aim(x));
            var shoulder = .137f*x + side*.405f*across;
            s.Streak($"Edge {side}",shoulder,1.26f*x,.057f,light,.72f);
            s.Streak($"Heel {side}",-.18f*x,shoulder,.055f,main,.58f);
        }
        var ring = s.Add("Pommel ring",Torus,-.985f*x,.39f,.39f,Steel,Ivory,
            EulerOf(x,across,Vector3.Cross(x,across)));
        ring.Shape.Thickness = .22f;
        ring.Shape.Segments = 32;
        if (!plan.Trail) return;
        // The air touches down behind the ring. Its outer layer runs more
        // slowly than the compressed skin, with their tips at the same point.
        var skin = s.Add("Pressure skin",Cylinder,-.235f*x,1.14f,3.37f,light,AirSheath,blade,.57f);
        skin.Shape.Segments = 40;
        skin.Look.UvScroll = new(0,-plan.Speed/3.37f);
        var veil = s.Add("Shear layer",Cylinder,-.275f*x,1.28f,3.45f,
            Vector3.Lerp(main,light,.55f),AirSheath,blade,.24f);
        veil.Shape.Segments = 36;
        veil.Look.UvScroll = new(0,-plan.Speed/5.6f);
        if (!flight) return;
        // Start a little ahead of the point. Keep enough history for the two
        // sides to meet beyond the ring, even on a shorter trail setting.
        var air = s.Hub("Air history",1.45f*x);
        air.Extras.Trail.Preset = SketchTrailPreset.SoftWide;
        air.Extras.Trail.Colour = Vector3.Lerp(light,Vector3.One,.35f);
        air.Extras.Trail.Length = Max(.25f,(3.9f+4.4f*plan.Wake)*plan.Size/plan.Speed);
        air.Extras.Trail.AirWake = true;
    }

    private static SketchPiece Curl(Sculpt s, string name, Vector3 at, Vector3 along, Vector3 outwards,
        float width, Vector3 tint, float alpha, float start, float duration, float scroll)
    {
        var p = Brief(s.Add(name,Cylinder,at,width,along.Length(),tint,AirCurl,
            Pose(outwards,along),alpha),start,duration);
        p.Shape.Segments = 24;
        p.Look.UvScroll = new(0,scroll);
        p.Motion.FadeIn = .18f*duration;
        p.Motion.FadeOut = .56f*duration;
        return p;
    }

    private static SketchDoc HoneGather(StudioPlan plan, float seconds, Vector3 origin)
    {
        var s = new Sculpt("precast");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var x = Vector3.UnitX;
        var normal = Vector3.Cross(KunaiSpan,x);
        float size = plan.Size;
        float end = seconds + (plan.HandThrownKunai ? StudioPlan.ThrowLeadSeconds : 0) + .08f;
        // Grow the same metal and pressure surfaces about the grip. The ring
        // appears first, then the facets resolve between the converging sheets.
        if (plan.HeldKunai)
        {
            KunaiParts(s,plan,main,light,false);
            var grip = Brief(s.Hub("Throwing grip",origin),.15f*seconds,end-.15f*seconds,.12f);
            grip.Motion.GrowSeconds = .76f*seconds;
            grip.Place.Scale = size;
            foreach (var p in s.Doc.Pieces)
            {
                if (p==grip) continue;
                p.Place.Origin += origin+StudioPlan.KunaiGripOffset*x;
                bool air = p.Look.Surface==AirSheath;
                float start = seconds*(air ? .21f : p.Shape.Kind==FacetedBlade ? .49f : .32f);
                On(Brief(p,start,end-start),grip);
                if (p.Look.Blend==SketchBlend.Solid) p.Look.Blend=SketchBlend.Alpha;
                p.Motion.FadeIn = seconds*(air ? .39f : .26f);
                p.Motion.FadeOut = .035f;
                if (air) p.Look.UvScroll *= .45f;
            }
        }
        // The outer folds draw in at different times and meet just above
        // the ferrule. A second pair skims the bevel all the way to the tip.
        for (int i=0; i<6; i++)
        {
            float a = i*Tau/6;
            var radial = Cos(a)*KunaiSpan + Sin(a)*normal;
            var tangent = Vector3.Cross(x,radial);
            float start = (.013f+.053f*i)*seconds;
            var at = origin + size*(.15f*x+1.28f*radial-.51f*tangent);
            var p = Curl(s,$"Intake {i}",at,size*(2.45f*x+1.17f*tangent-.61f*radial),radial,
                1.75f*size,i%2==0?light:main,.96f,start,.63f*seconds,-1.1f);
            p.Motion.GrowTo=.27f;
            for (int k=0; k<=18; k++)
            {
                float t=k/18f;
                p.Motion.Path.Add(Vector3.Lerp(at,origin+size*(.52f*x+.09f*radial),t)
                    +size*Sin(PI*t)*(.74f*tangent-.23f*radial));
            }
        }
        foreach (int side in new[] {-1,1})
        {
            // A thin second fold stays behind the edge and tightens during the backswing.
            var root=origin+size*(.34f*x+side*.07f*KunaiSpan);
            var draw=Curl(s,$"Slipstream {side}",root,2.77f*size*x,side*KunaiSpan,
                1.55f*size,light,.58f,.42f*seconds,end-.42f*seconds,-1.7f);
            draw.Motion.GrowFrom=1.32f;
            draw.Motion.GrowTo=.76f;
            draw.Motion.FadeOut=.16f*seconds;
            var at=origin+size*(.55f*x+side*.44f*KunaiSpan);
            var p=Curl(s,$"Honing edge {side}",at,1.52f*size*x,side*KunaiSpan,
                .46f*size,light,.98f,.54f*seconds,.45f*seconds,-2.1f);
            p.Motion.Path.AddRange([at,origin+size*1.72f*x]);
            p.Motion.GrowTo=.09f;
            var polish=Brief(s.Light($"Bevel glint {side}",at,.39f*size,light,Spark,.85f),
                .59f*seconds,.33f*seconds,.4f);
            polish.Motion.FadeIn=.12f*seconds;
            polish.Motion.Path.AddRange([origin+size*(.32f*x+side*.22f*KunaiSpan),at,origin+size*1.72f*x]);
        }
        var gleam = Brief(s.Light("Point glint",origin+1.72f*size*x,1.01f*size,light,Starburst,.95f),
            .82f*seconds,.21f*seconds,.3f);
        gleam.Motion.FadeIn=.065f*seconds;
        s.Hold(end);
        ApplyIntensity(s.Doc,plan);
        return s.Doc;
    }

    private static SketchDoc ShearLanding(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var centre = Up;
        var x = Vector3.UnitX;
        var line = KunaiSpan;
        var normal = Vector3.Cross(line,x);
        // Keep the trailing half of the bow wave visible as the nose stalls.
        var cap = Brief(s.Add("Crush",Cylinder,centre-.32f*x,1.31f,2.96f,light,AirSheath,
            Pose(line,x),.79f),0,.145f);
        cap.Motion.GrowTo=.12f;
        cap.Motion.Path.AddRange([cap.Place.Origin,centre]);
        cap.Look.UvScroll=new(0,-3.8f);
        cap.Shape.Segments=36;
        Flash(s,"Contact",centre,1.72f,light,.024f,.14f);
        var incision=Brief(s.Streak("Incision",centre-line*1.57f,centre+line*1.57f,.36f,light,1),
            .028f,.208f,.08f);
        incision.Motion.GrowSeconds=.074f*plan.Afterglow;
        for (int side=-1; side<=1; side+=2)
        {
            var lip = Curl(s,$"Lip {side}",centre,3.05f*line,side*normal+.35f*x,
                1.32f,light,1,.048f,.29f,-1.6f);
            lip.Motion.GrowFrom=.14f;
            lip.Motion.GrowSeconds=.079f*plan.Afterglow;
            lip.Motion.Path.AddRange([centre,centre+.24f*x+side*.13f*normal,centre+.98f*x+side*.27f*normal]);
            foreach (int end in new[] {-1,1})
            {
                // Air peels off the two faces, curls beyond the cut, then
                // rolls back toward the line of travel as it loses definition.
                for (int layer=0;layer<2;layer++)
                {
                    var radial=Vector3.Normalize(side*normal+end*(.98f+.28f*layer)*line);
                    var at=centre-.34f*x+.07f*radial;
                    var p=Curl(s,$"Break {side}/{end}/{layer}",at,(2.78f-.46f*layer)*x+end*1.19f*line,
                        radial,1.45f+.49f*layer,layer==0?light:main,layer==0?.91f:.63f,
                        .044f+.057f*layer+.011f*(side+end),.4f+.19f*layer,-2.7f+layer);
                    p.Motion.GrowFrom=.24f;
                    p.Motion.GrowSeconds=.14f*plan.Afterglow;
                    for (int k=0;k<=16;k++)
                    {
                        float t=k/16f;
                        p.Motion.Path.Add(Vector3.Lerp(at,centre+(2.64f+.31f*side)*x+.08f*radial,t)
                            + .61f*Sin(PI*t)*radial);
                    }
                }
            }
        }
        s.Hold(.8f);
        return s.Doc;
    }

    private static void ShotFlight(Sculpt s, StudioPlan plan, Vector3 main, Vector3 light)
    {
        Vector3 x = Vector3.UnitX, y = Vector3.UnitY;
        void Wake(Vector3 at, float length, SketchTrailPreset preset = SketchTrailPreset.SoftWide)
        {
            var p = s.Light("Wake", at, .5f, main, Spark, .5f);
            if (!plan.Trail) return;
            p.Extras.Trail.Preset = preset;
            p.Extras.Trail.Colour = main;
            p.Extras.Trail.Length = length * plan.Wake;
        }
        switch (plan.Form)
        {
            case StudioForm.Kunai:
                KunaiParts(s,plan,main,light,true);
                break;
            case StudioForm.Arrow:
                ArrowParts(s, "Arrow", new(1.4f, 0, 0), x, 2.7f, Vector3.Lerp(light, Vector3.One, .5f));
                s.Light("Glint", new(1.4f, 0, 0), .7f, light, Starburst, .8f);
                s.Streak("Draught", new(-3.2f, 0, 0), new(-.4f, 0, 0), .3f, main, .5f);
                Wake(new(-1.2f, 0, 0), .26f, SketchTrailPreset.ThinWhite);
                break;
            case StudioForm.Quarrel:
                s.Limb("Stock", new(-.8f, 0, 0), new(.45f, 0, 0), .15f, Wood * .7f, Bark).Shape.Segments = 6;
                s.Limb("Head", new(.4f, 0, 0), new(1.05f, 0, 0), .38f, Iron * 1.6f, Ivory, kind: Cone).Shape.Segments = 4;
                Board(s, "Leather", new(-.6f, 0, 0), .5f, .14f, Hemp * .7f, x, Up);
                Board(s, "Leather across", new(-.6f, 0, 0), .5f, .14f, Hemp * .7f, x, y);
                s.Light("Glint", new(1.05f, 0, 0), .8f, light, Starburst, .9f);
                s.Streak("Draught", new(-3.6f, 0, 0), new(-.2f, 0, 0), .5f, main, .6f);
                s.Streak("Hard line", new(-2, 0, 0), new(.4f, 0, 0), .18f, Vector3.One, .7f);
                Wake(new(-.8f, 0, 0), .22f);
                break;
            case StudioForm.Slug:
            {
                s.Ovoid("Slug", default, x, .24f, .56f, new(.92f, .7f, .32f), Bronze);
                s.Streak("Tracer", new(plan.RapidFire ? -4.25f : -3.6f, 0, 0), new(.25f, 0, 0),
                    plan.RapidFire ? .42f : .5f, light, .9f);
                s.Streak("Tracer core", new(plan.RapidFire ? -2.3f : -1.8f, 0, 0), new(.25f, 0, 0),
                    plan.RapidFire ? .16f : .2f, Vector3.One, .95f);
                var smoke = s.Light("Powder", new(-.4f, 0, 0), .6f, new(.5f, .5f, .5f), Smoke, .4f);
                smoke.Extras.Sparks.Preset = SketchSparkPreset.Smoke;
                smoke.Extras.Sparks.Rate = plan.RapidFire ? 4 : 30;
                s.Light("Heat", new(.2f, 0, 0), 1.1f, main, plan.RapidFire ? Spark : Corona, .6f);
                break;
            }
            case StudioForm.Pellets:
                for (int i = 0; i < 9; i++)
                {
                    float a = i * 2.4f, r = .12f + .5f * Sqrt(i / 9f), back = .35f * (i % 3);
                    var at = new Vector3(-back, r * Cos(a), r * Sin(a));
                    s.Ovoid($"Pellet {i}", at, x, .15f, .2f, Iron * 1.5f, Ivory).Shape.Segments = 10;
                    s.Streak($"Trace {i}", at - x * 1.3f, at, .16f, i % 2 == 0 ? light : main, .7f);
                }
                s.Light("Powder", new(-.6f, 0, 0), 1.6f, new(.5f, .5f, .5f), Smoke, .3f);
                break;
            case StudioForm.Tomahawk:
            {
                var (_, turn, arm) = s.Hinge("Tumble", default, y);
                turn.Motion.SpinDegreesPerSecond = -560;
                On(s.Limb("Haft", new(0, 0, -1.05f), new(0, 0, .7f), .15f, new(.92f, .68f, .4f), Bark), arm).Shape.Segments = 8;
                // The bit is a wedge: wide at the edge, narrow at the eye.
                On(s.Limb("Bit", new(.74f, 0, .46f), new(0, 0, .46f), .7f, new(.74f, .78f, .88f), Forged, kind: Cone), arm).Shape.Segments = 4;
                On(s.Limb("Poll", new(0, 0, .46f), new(-.24f, 0, .46f), .24f, new(.5f, .52f, .6f), Forged), arm).Shape.Segments = 6;
                On(s.Streak("Edge", new(.76f, 0, .14f), new(.76f, 0, .78f), .2f, light, .95f), arm);
                On(s.Light("Edge glint", new(.76f, 0, .46f), .7f, light, Starburst, .8f), arm);
                On(s.Limb("Wrap", new(0, 0, -.7f), new(0, 0, -.3f), .19f, Hemp * .55f, Bark), arm).Shape.Segments = 8;
                On(s.Limb("Lashing", new(0, 0, .28f), new(0, 0, .62f), .2f, Hemp * 1.1f, Bark), arm).Shape.Segments = 8;
                Wake(default, .28f);
                break;
            }
            case StudioForm.Javelin:
            {
                s.Limb("Shaft", new(-2, 0, 0), new(1.2f, 0, 0), .09f, Wood, Bark).Shape.Segments = 6;
                s.Limb("Head", new(1.15f, 0, 0), new(2, 0, 0), .26f, Steel, Ivory, kind: FacetedBlade);
                s.Limb("Collar", new(1.05f, 0, 0), new(1.2f, 0, 0), .16f, main * .8f, Runestone).Shape.Segments = 8;
                var pennant = s.Streak("Pennant", new(-1.9f, 0, .2f), new(-.9f, 0, .12f), .34f, main, .9f);
                pennant.Motion.JitterDegrees = 9;
                pennant.Motion.JitterSmooth = true;
                s.Light("Glint", new(2, 0, 0), .8f, light, Starburst, .8f);
                s.Streak("Draught", new(-4, 0, 0), new(-1, 0, 0), .34f, main, .5f);
                Wake(new(-2, 0, 0), .3f);
                break;
            }
            case StudioForm.Bola:
            {
                var (_, turn, arm) = s.Hinge("Whirl", default, new(.25f, .5f, .83f));
                turn.Motion.SpinDegreesPerSecond = 640;
                On(s.Limb("Cord", new(-.8f, 0, 0), new(.8f, 0, 0), .05f, Hemp, Bark), arm).Shape.Segments = 6;
                for (int k = -1; k <= 1; k += 2)
                {
                    On(s.Ovoid($"Weight {k}", new(.85f * k, 0, 0), x, .34f, .4f, Iron * 2, Forged), arm);
                    On(s.Light($"Shine {k}", new(.85f * k, 0, 0), .8f, light, Spark, .6f), arm);
                }
                On(s.Ovoid("Knot", default, x, .14f, .14f, Hemp * .8f, Bark), arm);
                s.Floor("Blur", default, 1.9f, main, Slipstream, .3f).Place.Facing = SketchFacing.FaceCamera;
                Wake(default, .2f);
                break;
            }
            case StudioForm.Bomb:
            {
                var hub = s.Hub("Tumble", default);
                hub.Motion.SpinDegreesPerSecond = 200;
                On(s.Ovoid("Shell", default, Up, .82f, .82f, new(.5f, .53f, .62f), Forged), hub);
                On(s.Limb("Neck", new(0, 0, .34f), new(0, 0, .52f), .28f, new(1, .76f, .34f), Machined), hub).Shape.Segments = 8;
                On(s.Limb("Fuse", new(0, 0, .4f), new(-.14f, 0, .62f), .05f, Hemp, Bark), hub).Shape.Segments = 5;
                var spark = s.Light("Fuse spark", new(-.14f, 0, .66f), .7f, light, Starburst, 1);
                spark.Motion.FlashEvery = .1f;
                spark.Motion.FlashOn = .07f;
                spark.Extras.Sparks.Preset = SketchSparkPreset.Sparkle;
                spark.Extras.Sparks.Colour = light;
                spark.Extras.Sparks.Rate = 40;
                var smoke = s.Light("Fuse smoke", new(-.3f, 0, .5f), .5f, new(.5f, .5f, .5f), Smoke, .35f);
                smoke.Extras.Sparks.Preset = SketchSparkPreset.Smoke;
                smoke.Extras.Sparks.Rate = 22;
                break;
            }
            default: // Net
            {
                var axis = Vector3.Normalize(new Vector3(.75f, .25f, .6f));
                var u = Vector3.Normalize(Vector3.Cross(axis, Up));
                var v = Vector3.Cross(axis, u);
                var (_, turn, arm) = s.Hinge("Spin", default, axis);
                turn.Motion.SpinDegreesPerSecond = 300;
                var net = On(s.Add("Net", Disc, default, 2.3f, 2.3f, Hemp, Web, Pose(u, v)), arm);
                net.Look.Blend = SketchBlend.Alpha;
                On(s.Add("Net sheen", Disc, default, 2.3f, 2.3f, light, Web, Pose(u, v), .35f), arm);
                for (int i = 0; i < 6; i++)
                {
                    var at = 1.15f * (Cos(Tau * i / 6) * u + Sin(Tau * i / 6) * v);
                    On(s.Ovoid($"Weight {i}", at, Up, .22f, .22f, Iron * 2, Forged), arm).Shape.Segments = 10;
                }
                Wake(default, .2f);
                break;
            }
        }
    }

    private static SketchDoc ShotLanding(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var chest = new Vector3(0, 0, .85f);
        var fletch = Vector3.Lerp(light, Vector3.One, .5f);
        float hold = 1.4f;
        switch (plan.Burst)
        {
            case 64: // Quiver: the arrow stands in the ground and shakes
            {
                var point = new Vector3(.25f, .15f, -.25f);
                var hub = s.Hub("Shake", point);
                hub.Motion.JitterDegrees = 5;
                hub.Motion.JitterRate = 26;
                foreach (var p in ArrowParts(s, "Arrow", point, new(.35f, .2f, -1), 2.6f, fletch, false)) On(p, hub);
                Flash(s, "Strike", chest, 2.6f, light, 0);
                Flash(s, "Bite", new(.25f, .15f, .1f), 1.4f, light, .02f, .2f);
                Scatter(s, "Clod", 6, Cone, new(.25f, .15f, .1f), .9f, .7f, .14f, .2f, Dust * .7f, Masonry, .02f, .5f);
                Puffs(s, "Dust", 4, new(.25f, .15f, .1f), .4f, 1, Dust, 0, .7f, .5f, .45f, true);
                Rays(s, "Sting", 6, chest, 1.6f, .4f, light, main, 0);
                Ripple(s, "Thud", 3.6f, main, 0);
                hold = 1.5f;
                break;
            }
            case 65: // Arrowfall: arrows come down in turn and stand in a ring
            {
                var shade = Stain(s, "Shadow", 5.6f, new(.02f, .02f, .03f));
                shade.Look.Alpha = .5f;
                for (int i = 0; i < 18; i++)
                {
                    float a = i * 2.4f, r = i == 0 ? 0 : .5f + 1.75f * Sqrt(i / 18f), start = .05f * i, lean = .12f + .05f * (i % 4);
                    var point = Polar(a, r, -.3f);
                    var heading = Vector3.Normalize(new Vector3(lean * Cos(a * 1.7f), lean * Sin(a * 1.7f), -1));
                    var fall = Arrive(s.Hub($"Fall {i}", point), -heading * 9, start, .12f);
                    float length = 2.43f + .23f * (i % 3);
                    foreach (var p in ArrowParts(s, $"Arrow {i}", point, heading, length, i % 3 == 0 ? main : fletch, false))
                        Late(On(p, fall), start);
                    // The nock draws the descent. Kill its trail just after the
                    // shaft plants so the field resolves to ordinary arrows.
                    var nock=point-heading*length;
                    var flight=On(s.Streak($"Fletching light {i}",nock-heading*2.9f,nock,.29f,light,.87f),fall);
                    Brief(flight,start,.23f);
                    Brief(s.Light($"Dust {i}", Polar(a, r, .15f), .9f, Dust, Smoke, .5f), start + .11f, .4f, .4f).Look.Blend = SketchBlend.Alpha;
                    if (i % 3 == 0) Flash(s, $"Hit {i}", Polar(a, r, .2f), 1.3f, light, start + .11f, .16f);
                }
                Ripple(s, "First", 4, main, .1f);
                Ripple(s, "Last", 6.4f, light, .9f);
                hold = 2.2f;
                break;
            }
            case 66: // Impale: straight through, with sparks either side
                // Give the exit its own beat and carry the metal beyond the flash.
                for(int i=0;i<7;i++)
                {
                    var exit=chest+new Vector3(.38f,0,0);
                    var end=exit+new Vector3(1.71f+.26f*i,.41f*Sin(3*i),.57f*Cos(2*i));
                    var streak=Brief(s.Streak($"Exit {i}",exit,end,.29f,i%2==0?light:Steel,.97f),.058f+.013f*i,.35f,.32f);
                    Arc(streak,exit,(end+exit)*.5f,.13f);
                }
                Brief(s.Streak("Through", new(-3, 0, .9f), new(3, 0, .9f), .5f, light, .95f), 0, .22f, .3f);
                Brief(s.Streak("Through core", new(-3, 0, .9f), new(3, 0, .9f), .18f, Vector3.One, 1), 0, .16f, .3f);
                for (int k = -1; k <= 1; k += 2)
                {
                    var ring = s.Add($"Punch {k}", Torus, new(.35f * k, 0, .9f), 1.5f, 1.5f, k < 0 ? main : light, Runestone, Pose(Vector3.UnitY, Up), .85f);
                    ring.Shape.Thickness = .04f;
                    ring.Shape.Segments = 28;
                    Brief(ring, .03f, .3f, .15f);
                    ring.Motion.Direction = SketchDirection.Custom;
                    ring.Motion.CustomDirection = new(k, 0, 0);
                    ring.Motion.Distance = .9f;
                    for (int i = 0; i < 5; i++)
                    {
                        var spark = s.Streak($"Spark {k}/{i}", new(.2f * k, 0, .9f), new(1.7f * k, .5f * (i - 2), .9f + .35f * (i % 3 - 1)), .26f,
                            Steel, .9f);
                        Brief(spark, .02f * i, .26f, .3f);
                    }
                }
                Flash(s, "Punch", chest, 3, light, 0);
                Scatter(s, "Filing", 7, Cone, chest, 1.9f, .6f, .07f, .26f, Steel, Plain, .02f, .4f, .95f);
                Ripple(s, "Stagger", 4.4f, main, 0);
                hold = 1;
                break;
            case 67 when plan.RapidFire:
            {
                // Light the incoming face of the target. Each pulse clears before
                // the next round, leaving only detached chips and soot in flight.
                Vector3 x=Vector3.UnitX;
                var contact=(chest-.49f*x)/plan.HitSize;
                float pulse=Min(1,6/plan.Gun.Rate);
                Brief(s.Light("Contact",contact,4.6f,fletch,Starburst,1),0,.136f*pulse,.94f);
                Brief(s.Light("Powder",contact,3.8f,main,Spark,.95f),0,.163f*pulse,.57f);
                Brief(s.Ovoid("Fire",contact,x,1.48f,1.24f,main,Plasma,.82f),0,.142f*pulse,.51f);
                Puffs(s,"Smoke",3,contact,.52f,1.72f,Soot,.027f,.54f,.95f,.48f,true);
                for (int i=0;i<14;i++)
                {
                    float a=Tau*i/14+.17f, t=.009f*(i%3);
                    var side=Cos(a)*Vector3.UnitY+Sin(a)*Up;
                    var ray=Vector3.Normalize(side+(i%3==0?1.4f:-.38f-.58f*Cos(3*a))*x);
                    var tip=contact+ray*(1.54f+.38f*(i%4));
                    var streak=Brief(s.Streak($"Shrapnel {i}",contact,tip,.27f,
                        i%3==0?fletch:light,1),t,.152f*pulse,.38f);
                    streak.Motion.GrowSeconds=.048f*plan.Afterglow;
                    if (i%2!=0) continue;
                    var spark=Brief(s.Light($"Chip {i}",contact,.42f,light,Spark,1),t,.29f);
                    Arc(spark,contact,tip*1.14f-.14f*contact-.45f*Up,.23f);
                    spark.Motion.GrowTo=.31f;
                }
                hold=.75f;
                s.Hold(hold);
                return s.Doc; // SetPieceLanding applies Reach and Afterglow once.
            }
            case 67: // Flak: a black burst with a hot core
                Flash(s, "Core", chest, 3.4f, light, 0, .22f);
                Brief(s.Ovoid("Fire", chest, Up, 1.3f, 1.3f, main, Plasma, .8f), 0, .22f, .2f);
                Puffs(s, "Smoke", 8, chest, .7f, 1.9f, Soot, .03f, 1, .5f, .8f, true);
                Puffs(s, "Smoke heart", 3, chest, .2f, 1.7f, Soot * 2, .02f, 1.1f, .7f, .8f, true);
                for (int i = 0; i < 12; i++)
                {
                    float a = i * 2.4f, e = .9f * Sin(i * 1.3f);
                    var line = s.Streak($"Shrapnel {i}", chest, chest + new Vector3(Cos(a) * Cos(e), Sin(a) * Cos(e), Sin(e)) * (1.8f + .4f * (i % 3)),
                        .16f, i % 3 == 0 ? light : Steel, .9f);
                    Brief(line, .01f * (i % 4), .22f, .2f);
                }
                Ripple(s, "Report", 5, main, 0, .4f);
                hold = 1.4f;
                break;
            case 68: // Pepper: spurts of dust where the shot lands
                for (int i = 0; i < 13; i++)
                {
                    float a = i * 2.4f, r = i == 0 ? 0 : .3f + 1.6f * Sqrt(i / 13f), start = .02f * i;
                    var at = Polar(a, r, .1f);
                    var mark=Stain(s, $"Pock {i}", .78f, Soot, start);
                    mark.Place.Origin=at;
                    mark.Motion.FadeIn=.03f;
                    Flash(s, $"Hit {i}", at, 1.53f, i % 3 == 0 ? light : Steel, start, .18f);
                    var chip=Brief(s.Add($"Ricochet {i}",Cone,at,.09f,.47f,light,Plain,Aim(Polar(a,1,1)),.97f),
                        start+.03f,.32f);
                    Arc(chip,at,at+Polar(a,.96f,.12f),.62f+.19f*(i%4));
                    chip.Motion.SwingDegrees=126;
                    var spurt = s.Streak($"Spurt {i}", at, at + new Vector3(.2f * Cos(a), .2f * Sin(a), .9f + .3f * (i % 3)), .34f, Dust, .7f);
                    Brief(spurt, start, .3f, .3f).Look.Blend = SketchBlend.Alpha;
                }
                Flash(s, "Sting", chest, 2.4f, light, .04f);
                Puffs(s, "Dust", 5, default, 1.5f, 1.5f, Dust, .1f, .8f, .5f, .4f, true);
                Ripple(s, "Scatter", 5.4f, main, 0, .4f);
                hold = 1.1f;
                break;
            case 69: // Hatchet: it bites in beside the target and the haft shakes
            {
                var bit = new Vector3(.3f, .2f, .05f);
                var up = Vector3.Normalize(new Vector3(-.5f, -.1f, 1));
                var side = Vector3.Normalize(Vector3.Cross(up, Vector3.UnitY));
                var hub = s.Hub("Shake", bit);
                hub.Motion.JitterDegrees = 4;
                hub.Motion.JitterRate = 24;
                On(s.Limb("Haft", bit + up * .1f, bit + up * 1.95f, .15f, new(.92f, .68f, .4f), Bark), hub).Shape.Segments = 8;
                On(s.Limb("Bit", bit - up * .3f, bit + up * .4f, .7f, new(.74f, .78f, .88f), Forged, kind: Cone), hub).Shape.Segments = 4;
                On(s.Limb("Poll", bit + up * .36f - side * .12f, bit + up * .36f + side * .12f, .24f, new(.5f, .52f, .6f), Forged), hub).Shape.Segments = 6;
                On(s.Limb("Wrap", bit + up * 1.25f, bit + up * 1.65f, .19f, Hemp * .55f, Bark), hub).Shape.Segments = 8;
                Brief(s.Streak("Cleft", bit - side * .7f + Up * .08f, bit + side * .7f + Up * .08f, .3f, light, .9f), 0, .3f, .2f);
                Flash(s, "Chop", chest, 2.8f, light, 0);
                Scatter(s, "Chip", 8, Cone, bit + Up * .2f, 1.3f, .9f, .1f, .3f, Wood, Bark, .02f, .55f);
                Rays(s, "Bite", 5, bit + Up * .3f, 1.4f, .5f, Steel, main, 0);
                Puffs(s, "Dust", 3, bit, .4f, 1, Dust, 0, .6f, .4f, .45f, true);
                Ripple(s, "Thud", 3.8f, main, 0);
                hold = 1.5f;
                break;
            }
            case 70: // Planted: the javelin stands and its pennant flies
            {
                var foot = new Vector3(.2f, 0, -.4f);
                var up = Vector3.Normalize(new Vector3(-.22f, .08f, 1));
                var hub = s.Hub("Shake", foot);
                hub.Motion.JitterDegrees = 3;
                hub.Motion.JitterRate = 20;
                On(s.Limb("Shaft", foot, foot + up * 3.5f, .13f, Wood, Bark), hub).Shape.Segments = 6;
                On(s.Limb("Butt", foot + up * 3.45f, foot + up * 3.7f, .13f, Iron * 2, Forged), hub).Shape.Segments = 6;
                var pennant = On(s.Streak("Pennant", foot + up * 3.1f + new Vector3(-1.1f, 0, .1f), foot + up * 3.2f, .4f, main, .9f), hub);
                pennant.Motion.JitterDegrees = 10;
                pennant.Motion.JitterSmooth = true;
                for(int i=0;i<16;i++)
                {
                    // Each strip lags its neighbour, so wind travels from the pole
                    // to the narrow end. Close the gaps with overlapping hems.
                    float f=i/15f;
                    var at=foot+up*3.23f+new Vector3(-1.31f,-.5f,.14f)*f;
                    var shade=Vector3.Lerp(main,light,.12f+.09f*Sin(11*f));
                    var strip=On(s.Add($"Silk {i}",Rect,at,.143f,.68f-.59f*f,
                        i==0||i==12?light:shade,Plain,Pose(new(-1,-.38f,0),Up)),hub);
                    strip.Look.Blend=SketchBlend.Alpha;
                    strip.Look.Alpha=.94f;
                    for(int j=0;j<=28;j++)
                    {
                        float a=j*Tau/7-5*f;
                        strip.Motion.Path.Add(at+new Vector3(0,.09f*Cos(a),.13f*Sin(a))*f);
                    }
                    strip.Motion.Ease=SketchEase.Linear;
                    strip.Motion.Duration=1.7f;
                }
                Stain(s, "Crack", 3.2f, Soot * .6f, 0, Fracture);
                Flash(s, "Drive", new(.2f, 0, .2f), 3, light, 0);
                Scatter(s, "Clod", 7, Cone, new(.2f, 0, .15f), 1.4f, 1, .16f, .22f, Dust * .7f, Masonry, .02f, .55f);
                Puffs(s, "Dust", 5, default, .8f, 1.4f, Dust, 0, .8f, .6f, .45f, true);
                Ripple(s, "Shock", 5.4f, main, 0);
                Ripple(s, "Tremor", 4, light, .12f);
                hold = 1.7f;
                break;
            }
            case 71: // Entangle: cords draw tight and the weights swing home
            {
                for (int i = 0; i < 3; i++)
                {
                    var cord = s.Add($"Cord {i}", Torus, new(0, 0, .35f + .4f * i), 1.05f, 1.05f, Hemp, Bark, new(8 * (i - 1), 6 * i, 0));
                    cord.Shape.Thickness = .077f;
                    cord.Shape.Segments = 24;
                    Sprout(cord, .05f * i, .22f, 2.6f).Motion.SwingDegrees = 220;
                    var glint=s.Add($"Tension {i}",Torus,cord.Place.Origin,1.1f,1.1f,
                        light,Runestone,cord.Place.CustomEuler,.92f);
                    glint.Shape.Thickness=.052f;
                    glint.Shape.Segments=24;
                    Brief(glint,.05f*i,.38f,2.6f).Motion.SwingDegrees=220;
                }
                var winding = Upright(s,"Swing",chest);
                var hub = winding.Arm;
                winding.Turn.Motion.SwingDegrees=326;
                winding.Turn.Motion.Duration=.5f;
                winding.Turn.Motion.Ease=SketchEase.Linear;
                for (int k = -1; k <= 1; k += 2)
                {
                    var weight = On(s.Ovoid($"Weight {k}", chest, Up, .34f, .4f, Iron * 2, Forged), hub);
                    weight.Motion.Path.AddRange([chest + new Vector3(1.6f * k, 0, .2f), chest + new Vector3(.5f * k, 0, 0)]);
                    Brief(weight, 0, .5f).Motion.FadeOut = .02f;
                    weight.Extras.Trail.Preset=SketchTrailPreset.ThinWhite;
                    weight.Extras.Trail.Length=.17f;
                    weight.Extras.Trail.Colour=light;
                    Late(s.Ovoid($"Hung weight {k}", new(.3f * k, .42f, .5f), Up, .34f, .4f, Iron * 2, Forged), .5f);
                }
                Flash(s, "Clack", chest + Vector3.UnitY * .42f, 1.8f, light, .5f, .2f);
                Flash(s, "Snag", chest, 2.4f, light, 0);
                Ripple(s, "Bound", 4, main, .22f);
                hold = 1.7f;
                break;
            }
            case 72: // Detonate: fire, a black mushroom and shrapnel
            {
                Stain(s, "Scorch", 5.4f, Soot * .5f);
                Flash(s, "Blast", new(0, 0, .8f), 6, light, 0, .26f);
                // The fire rolls upward for half a second before the smoke closes over it.
                var fireball = Brief(s.Ovoid("Fireball", new(0, 0, .8f), Up, 3, 2.8f, main, Plasma, .9f), 0, .5f, .15f);
                fireball.Motion.GrowSeconds = .12f;
                fireball.Motion.Direction = SketchDirection.Up;
                fireball.Motion.Distance = 1.3f;
                fireball.Look.UvScroll = new(.3f, -.8f);
                var heat = Brief(s.Ovoid("White heat", new(0, 0, .8f), Up, 1.8f, 1.8f, light, Plasma, .95f), 0, .32f, .15f);
                heat.Motion.GrowSeconds = .09f;
                heat.Motion.Direction = SketchDirection.Up;
                heat.Motion.Distance = .8f;
                for (int i = 0; i < 6; i++)
                {
                    // Tongues face six ways, so some of them are broadside to any camera.
                    float a = Tau * i / 6 + .3f;
                    var across = new Vector3(-Sin(a), Cos(a), 0);
                    var tongue = s.Add($"Tongue {i}", Rect, Polar(a, .5f, .2f), 1.3f, 2.4f + .5f * (i % 2), i % 2 == 0 ? light : main, Flame,
                        Pose(across, Up + Polar(a, .22f)), .92f);
                    tongue.Place.Offset = new(0, 0, 1.1f);
                    Brief(tongue, .02f * i, .46f, .2f).Motion.GrowSeconds = .16f;
                }
                Puffs(s, "Stem", 5, new(0, 0, .8f), .35f, 2, Soot, .16f, 1.4f, 1.6f, .9f, true);
                Puffs(s, "Cap", 8, new(0, 0, 2.7f), 1.15f, 2.6f, Soot * 1.4f, .28f, 1.4f, 1, .9f, true);
                Puffs(s, "Ember glow", 3, new(0, 0, 2.5f), .5f, 2, main, .3f, .6f, .9f, .45f);
                Brief(s.Light("Cap glow", new(0, 0, 2.6f), 3, main, Spark, .6f), .26f, .7f, .5f);
                Scatter(s, "Shrapnel", 10, Cone, new(0, 0, .5f), 3, 1.5f, .12f, .32f, Iron * 1.6f, Ivory, .01f, .7f);
                Scatter(s, "Cinder", 8, Sphere, new(0, 0, .5f), 2.4f, 2.2f, .14f, .14f, light, Plasma, .02f, .8f, .9f);
                Rays(s, "Flare", 10, new(0, 0, .6f), 3, .8f, light, main, 0, .26f, .7f);
                Ripple(s, "Blast wave", 8.4f, light, 0, .45f);
                Ripple(s, "Fire ring", 6, main, .08f);
                hold = 1.9f;
                break;
            }
            default: // Enmesh: the net settles in a dome and is pegged down
            {
                var dome = s.Add("Net", Sphere, default, 2.9f, 2.9f, Hemp, Web);
                dome.Look.Blend = SketchBlend.Alpha;
                dome.Shape.Segments = 20;
                Sprout(dome, 0, .22f, 1.9f);
                Sprout(s.Add("Net sheen", Sphere, default, 2.94f, 2.94f, light, Web, default, .3f), 0, .22f, 1.9f).Shape.Segments = 20;
                for (int i = 0; i < 6; i++)
                {
                    float a = Tau * i / 6 + .2f;
                    var peg = s.Limb($"Peg {i}", Polar(a, 1.55f, .5f), Polar(a, 1.4f, -.1f), .16f, Wood, Bark, kind: Cone);
                    peg.Shape.Segments = 6;
                    Arrive(peg, new(0, 0, 1.6f), .18f + .05f * i, .08f);
                    Late(s.Ovoid($"Weight {i}", Polar(a, 1.45f, .12f), Up, .24f, .24f, Iron * 2, Forged), .2f).Shape.Segments = 10;
                    Flash(s, $"Knock {i}", Polar(a, 1.45f, .15f), 1, light, .26f + .05f * i, .14f);
                }
                Flash(s, "Catch", chest, 2.6f, light, .05f);
                Puffs(s, "Dust", 5, default, 1.5f, 1.3f, Dust, .2f, .7f, .4f, .4f, true);
                Ripple(s, "Settle", 5, main, .2f);
                hold = 1.9f;
                break;
            }
        }
        s.Hold(hold);
        return Finish(s.Doc, plan);
    }
}
