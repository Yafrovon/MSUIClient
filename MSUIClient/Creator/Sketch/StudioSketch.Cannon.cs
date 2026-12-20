using System.Numerics;
using MSUIClient.Engine.UI;
using static MSUIClient.Creator.Sketch.SketchShapeKind;
using static MSUIClient.Creator.Sketch.SketchSurface;
using static System.MathF;

namespace MSUIClient.Creator.Sketch;

public static partial class StudioSketch
{
    // The animation and Studio's projectiles share one clock. The uppermost
    // bore always fires, then the next barrel indexes into its place.
    private const float BoreRadius = .286f, Nose = 2.67f;
    // The fists straddle the bearing, with the feed behind the rear hand
    // and the rotor in front. Hang the assembly below and outside the arm.
    private static Vector3 Receiver(StudioCannon gun) => new(gun.Forward,gun.Side,gun.Height);
    public static Vector3 CannonMuzzle(StudioCannon gun) => (Receiver(gun)+new Vector3(Nose,0,BoreRadius))*gun.Scale;
    // As with the M2 vertices, convert authored Z-up to parsed Y-up before FlightTransform.
    public static Vector3 CannonLaunchOffset(StudioCannon gun)
    {
        var m=CannonMuzzle(gun);
        return new(m.X,m.Z,-m.Y);
    }
    public static float CannonShot(StudioPlan plan,int shot) => plan.CastMs*.001f + shot/plan.Gun.Rate;

    // Measured in the target plane, in fractions of the spread radius. Start
    // centred, climb for a few rounds, correct, then settle. Stable on replay.
    private static readonly Vector2[] CannonPattern =
    [
        new(0,0), new(-.34f,.45f), new(-.45f,.86f), new(.21f,.54f),
        new(.48f,-.12f), new(.07f,-.46f), new(-.51f,.18f), new(.18f,.76f),
        new(.57f,.32f), new(-.16f,-.12f), new(-.39f,.39f), new(.08f,.13f)
    ];

    public static Vector3 CannonContact(StudioCannon gun, int shot, Vector3 feet, Vector3 heading)
    {
        var aim = CannonPattern[shot];
        var axis = heading with { Z=0 };
        axis = axis.LengthSquared() > .001f ? Vector3.Normalize(axis) : Vector3.UnitX;
        var side = Vector3.Cross(Up,axis);
        return feet+.85f*Up-.43f*axis+gun.Spread*(aim.X*side+aim.Y*Up);
    }

    // Roll the spark fan about the incoming tracer, not about the target's
    // feet. Its bright core must stay exactly on the tracer endpoint at any size.
    public static Matrix4x4 CannonImpactFrame(StudioCannon gun, int shot, Vector3 at, Vector3 direction,
        Vector3 localContact, float size)
    {
        float scale = size*(1+gun.Variation*Sin(shot*2.39f+.24f));
        float roll = 5*gun.Variation*Sin(shot*3.79f);
        var pivot = new Vector3(localContact.X,localContact.Z,-localContact.Y);
        return Matrix4x4.CreateTranslation(-pivot)*Matrix4x4.CreateScale(scale)*
            Matrix4x4.CreateRotationX(roll)*World.Units.SpellMissileLaw.FlightTransform(at,direction);
    }

    private static SketchDoc CannonGather(StudioPlan plan)
    {
        var s = new Sculpt("precast");
        var (_,fire,amber) = SpellStudioLaw.Colours[plan.Palette];
        var x = Vector3.UnitX;
        var y = Vector3.UnitY;
        var brass = new Vector3(1,.66f,.28f);
        var blue = new Vector3(.52f,.42f,.39f);
        var dark = new Vector3(.24f,.18f,.22f);
        var white = new Vector3(1,.95f,.71f);
        var gun=plan.Gun;
        var receiver=Receiver(gun);
        float charge = CannonShot(plan,0), stop = CannonShot(plan,gun.Rounds);
        float end = stop+.72f;
        var root = s.Hub("Recall",default);
        Brief(root,stop+.33f,.34f).Motion.GrowTo=.02f;
        var slide = s.Hub("Recoil",default);
        slide.Place.Parent = root.Name;
        slide.Motion.StartAt = charge;
        slide.Motion.Duration = stop-charge;
        slide.Motion.Path.Add(default);
        for (int i=0;i<gun.Rounds;i++)
            slide.Motion.Path.AddRange([-.071f*x+gun.Kick*Up,Vector3.Zero]);
        var drum = s.Hub("Cylinder index",default);
        drum.Place.Parent = slide.Name;
        drum.Motion.StartAt = charge;
        drum.Motion.Duration = stop-charge;
        drum.Motion.SpinAboutForward = true;
        drum.Motion.SwingSteps = gun.Rounds;
        drum.Motion.SwingDegrees = 60*gun.Rounds;

        // A part travels in from outside its final silhouette and seats
        // before firing. Parent motion starts later than the assembly.
        SketchPiece Fit(SketchPiece part, Vector3 offset, float start, float seat, bool turns=false, float alpha=.33f)
        {
            if (part.Look.Blend==SketchBlend.Solid)
            {
                part.Look.Blend=SketchBlend.Alpha;
                part.Look.Alpha=alpha;
            }
            part.Place.Parent = turns ? drum.Name : slide.Name;
            part.Motion.StartAt=start*charge;
            part.Motion.Duration=(seat-start)*charge;
            part.Motion.GrowFrom=.08f;
            part.Motion.FadeIn=.06f*charge;
            part.Motion.Path.AddRange([part.Place.Origin+offset,part.Place.Origin+offset*.16f,part.Place.Origin]);
            return part;
        }
        SketchPiece Tube(string name,float centre,float diameter,float length,Vector3 colour,
            Vector3 from,float start,float seat,bool turns=false)
            => Fit(s.Add(name,Cylinder,centre*x,diameter,length,colour,Machined,Aim(x)),from,start,seat,turns);

        // The two hands are fore and aft in the Kunai pose. Cross-grips
        // carry a fixed saddle above the sliding breech and spinning cage.
        drum.Place.Origin=receiver;
        var saddle=receiver+.82f*x+.564f*Up;
        Fit(s.Limb("Saddle",saddle-.63f*x,saddle+.42f*x,.145f,brass,Machined),
            -.23f*y,.04f,.25f,alpha:.71f).Place.Parent=root.Name;
        foreach (int side in new[]{-1,1})
        {
            var hand=.5f*gun.GripSpacing*side*x;
            var inside=hand+.14f*y;
            var outside=hand-.27f*y;
            var grip=Fit(s.Limb($"Grip {side}",inside,outside,.141f,dark,Machined),-.12f*y,0,.16f,alpha:.86f);
            grip.Place.Parent=root.Name;
            var join=saddle+side*.37f*x;
            Fit(s.Limb($"Yoke {side}",outside,join,.132f,brass,Machined),-.12f*y,.05f,.24f,alpha:.78f)
                .Place.Parent=root.Name;
            Fit(s.Limb($"Mount {side}",join,join-.19f*Up,.15f,dark,Machined),-.13f*y,.09f,.29f,alpha:.83f)
                .Place.Parent=root.Name;
            foreach (var (name,point) in new[]{("Inner",inside),("Outer",outside)})
                Fit(s.Add($"{name} pin {side}",Cylinder,point,.18f,.077f,brass,Machined,Aim(y)),
                    -.1f*y,.04f,.21f,alpha:.82f).Place.Parent=root.Name;
        }
        var kindle=Brief(s.Light("Ignition",default,.94f,amber,Starburst,.86f),0,.28f*charge,.11f);
        kindle.Motion.Path.AddRange([Vector3.Zero,receiver]);
        int firstBody=s.Doc.Pieces.Count;
        // A spark in the palms draws in the breech, two cheek plates and
        // a transverse ammunition drum. A pin of light runs down the axle.
        Brief(s.Light("Forge",.2f*x,1.66f,amber,Starburst,.9f),0,.46f*charge,.09f);
        Brief(s.Streak("Spindle",-.27f*x,2.77f*x,.25f,white,.95f),.1f*charge,.79f*charge,.02f);
        Tube("Breech",.21f,.89f,1.09f,blue,.58f*Up,.105f,.38f);
        Tube("Back cap",-.34f,.78f,.15f,brass,.58f*Up,.15f,.42f);
        Tube("Breech rim",.63f,1.01f,.19f,brass,.84f*x,.14f,.5f);
        Tube("Bearing",.81f,.94f,.24f,dark,.72f*x,.27f,.58f);
        Tube("Axle",1.56f,.29f,1.64f,brass,.96f*x,.18f,.6f,true);
        Fit(s.Add("Furnace",Cylinder,.2f*x,.77f,1.06f,fire,Plasma,Aim(x),.46f),
            .59f*Up,.12f,.4f).Look.UvScroll=new(.18f,-.91f);
        Fit(s.Add("Molten spindle",Cylinder,1.58f*x,.208f,1.76f,fire,Plasma,Aim(x),.56f),
            .97f*x,.19f,.6f,true).Look.UvScroll=new(.16f,-1.3f);
        Fit(s.Add("Ember band",Cylinder,.749f*x,1.017f,.045f,amber,Runestone,Aim(x),.83f),
            .84f*x,.14f,.5f);
        var feed=-.044f*x-.21f*Up;
        Fit(s.Add("Magazine",Cylinder,feed,1.02f,1.08f,dark,Machined,Aim(y)),
            -1.22f*y-.43f*Up,.13f,.46f);
        foreach (int side in new[]{-1,1})
        {
            var outward=side*y;
            var face=feed+.54f*outward;
            var from=side<0 ? outward : -.93f*x;
            Fit(s.Add($"Feed wheel {side}",Cylinder,face,.96f,.076f,brass,Machined,Aim(y)),from,.18f,.53f);
            Fit(s.Add($"Wheel recess {side}",Cylinder,face+.043f*outward,.76f,.054f,dark,Machined,Aim(y)),from,.22f,.54f);
            Fit(s.Add($"Wheel bolt {side}",Cylinder,face+.08f*outward,.28f,.11f,brass,Machined,Aim(y)),from,.25f,.56f)
                .Shape.Segments=6;
            Fit(s.Add($"Wheel seal {side}",Cylinder,face+.081f*outward,.74f,.022f,amber,ThunderSigil,Aim(y),.59f),
                from,.26f,.58f);
            Fit(s.Add($"Rail {side}",BevelBlock,.23f*x+.31f*outward+.32f*Up,.16f,.89f,brass,Machined,Aim(x)),
                from+.55f*Up,.19f,.56f);
        }
        for (int i=0;i<6;i++)
        {
            float a=Tau*i/6, start=.17f+i*.052f;
            var radial=Cos(a)*Up+Sin(a)*y;
            var bore=BoreRadius*radial;
            var from=radial*1.14f+1.06f*x;
            var streak=Curl(s,$"Foundry arc {i}",1.59f*x+radial,2.97f*x,radial,
                1.05f,i%2==0?amber:fire,.85f,start*charge,.44f*charge,-1.7f);
            streak.Motion.Path.AddRange([streak.Place.Origin,1.61f*x+bore]);
            streak.Motion.GrowTo=.45f;
            Fit(s.Add($"Barrel {i}",Cylinder,1.72f*x+bore,.211f,1.85f,blue,Machined,Aim(x)),from,start,start+.35f,true,.42f);
            Fit(s.Add($"Heat seam {i}",Cylinder,1.72f*x+bore+.103f*radial,.03f,1.79f,
                i==0?white:fire,Runestone,Aim(x),i==0?.97f:.54f),from,start,start+.35f,true);
            Fit(s.Add($"Jacket {i}",Cylinder,1.19f*x+bore,.247f,.55f,i%2==0?brass:dark,Machined,Aim(x)),
                from,start+.055f,start+.38f,true);
            Fit(s.Add($"Muzzle {i}",Cylinder,2.56f*x+bore,.26f,.22f,i==0?brass:Steel,Machined,Aim(x)),
                from,start+.08f,start+.42f,true,.55f);
            Fit(s.Add($"Bore {i}",Cylinder,(Nose+.002f)*x+bore,.178f,.009f,Soot,Plain,Aim(x)),
                from,start+.08f,start+.42f,true,.64f);
            Fit(s.Add($"Key {i}",BevelBlock,2.24f*x+.435f*radial,.088f,.155f,i==0?amber:brass,Machined,Aim(x)),
                radial*.94f,.68f,.91f,true);
        }
        Tube("Rear clamp",1.05f,.91f,.16f,brass,-.64f*x,.52f,.8f,true);
        Tube("Front clamp",2.24f,.89f,.18f,brass,1.17f*x,.6f,.88f,true);
        Tube("Front inlay",2.24f,.898f,.064f,dark,1.17f*x,.61f,.88f,true);
        Tube("Front rim",2.37f,.87f,.047f,Steel,1.2f*x,.67f,.92f,true);
        var lockRing = Brief(s.Add("Lock",Torus,2.26f*x,1.1f,1.1f,amber,Plasma,Aim(x),.78f),
            .72f*charge,.26f*charge,1.86f);
        lockRing.Shape.Thickness=.067f;
        lockRing.Shape.Segments=40;
        lockRing.Motion.GrowTo=.75f;

        void FlashTrain(SketchPiece p,float on)
        {
            Brief(p,charge,stop-charge);
            p.Motion.FlashHard=true;
            p.Motion.FlashEvery=1/gun.Rate;
            p.Motion.FlashOn=on;
            p.Motion.FadeOut=.002f;
        }
        var muzzle=new Vector3(Nose,0,BoreRadius);
        FlashTrain(s.Light("Muzzle star",muzzle+.07f*x,1.78f,white,Starburst,1),.053f);
        FlashTrain(s.Light("Burn",muzzle+.2f*x,1.82f,fire,Spark,.95f),.079f);
        FlashTrain(s.Limb("Jet",muzzle,muzzle+1.07f*x,.32f,amber,Flame,.95f,Cone),.049f);
        FlashTrain(s.Streak("Jet core",muzzle,muzzle+.69f*x,.32f,white,1),.046f);
        FlashTrain(s.Light("Breech flare",.3f*x+.43f*Up,.62f,amber,Spark,.66f),.046f);
        for (int i=0;i<gun.Rounds;i++)
        {
            float shot=CannonShot(plan,i), angle=i*2.4f;
            // This rim belongs to the fired tube. The next tube arrives
            // cold in the upper position while the spent one cools in orbit.
            float phase=i*Tau/6;
            var socket=(Nose+.008f)*x+BoreRadius*(Cos(phase)*Up+Sin(phase)*y);
            var hot=Brief(s.Add($"Hot bore {i}",Torus,socket,.223f,.223f,amber,Plain,Aim(x),.88f),
                shot+.019f,.32f);
            hot.Place.Parent=drum.Name;
            hot.Shape.Thickness=.19f;
            hot.Motion.FadeOut=.3f;
            var smoke=Brief(s.Light($"Exhaust {i}",muzzle+.13f*x,1.58f+.25f*Cos(angle),
                new(.76f,.72f,.66f),Smoke,.74f),shot+.019f,.63f+.12f*Sin(angle),.19f);
            smoke.Look.Blend=SketchBlend.Alpha;
            smoke.Motion.FadeOut=smoke.Motion.Duration*.89f;
            smoke.Motion.Path.AddRange([smoke.Place.Origin,muzzle+.51f*x+.18f*Up,
                muzzle+(.56f+.26f*Cos(angle))*x+.48f*Sin(angle)*y+1.28f*Up]);
            var eject=.29f*x-.32f*y+.28f*Up;
            var shell=Brief(s.Add($"Spent case {i}",Cylinder,eject,.088f,.24f,brass,Machined,Aim(y)),
                shot+.03f,.52f);
            shell.Motion.SpinDegreesPerSecond=830+150*Cos(angle);
            shell.Shape.Segments=8;
            Arc(shell,eject,eject-(.83f+.21f*Sin(angle))*x-(1.14f+.23f*Cos(angle))*y-1.42f*Up,.9f+.18f*Sin(angle));
        }
        foreach (var p in s.Doc.Pieces.Skip(firstBody))
        {
            p.Place.Origin+=receiver;
            for (int k=0;k<p.Motion.Path.Count;k++) p.Motion.Path[k]+=receiver;
        }
        Brief(s.Light("Recall glint",default,1.15f,amber,Starburst,.85f),stop+.42f,.29f,.19f);
        s.Hold(end+.25f);
        ApplyIntensity(s.Doc,plan);
        return s.Doc;
    }
}
