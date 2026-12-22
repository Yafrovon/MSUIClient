using System.Numerics;
using MSUIClient.Engine.UI;
using static MSUIClient.Creator.Sketch.SketchShapeKind;
using static MSUIClient.Creator.Sketch.SketchSurface;
using static System.MathF;

namespace MSUIClient.Creator.Sketch;

public static partial class StudioSketch
{
    // At exactly +Z the general hinge's inverse has a 90 degree pitch and
    // loses its yaw. Use opposite rolls so the carrier returns to identity.
    private static (SketchPiece Turn, SketchPiece Arm) Upright(Sculpt s, string name, Vector3 at)
    {
        var (mount, turn, arm) = s.Hinge(name,at,Up);
        mount.Place.CustomEuler = new(90,0,0);
        arm.Place.CustomEuler = new(-90,0,0);
        return (turn, arm);
    }

    // The state loops independently of cast time. Use integral revolutions,
    // no start delay, and no seam through the wearer's face.
    public static SketchDoc Ward(StudioPlan plan)
    {
        if (!plan.Ward || plan.WardArt == StudioWard.None) throw new ArgumentException("Choose a sculpted ward.");
        if (plan.WardArt == StudioWard.Hand) return HandWard(plan);
        var s = new Sculpt("state");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        bool ice = plan.WardArt == StudioWard.Rime, rose = plan.WardArt == StudioWard.Rosette;
        const float period = 5;
        int count = ice ? 9 : rose ? 8 : 6;
        var outer = Upright(s,"Outer turn",default);
        var spin = outer.Arm;
        outer.Turn.Motion.SpinDegreesPerSecond = (ice?-360:360)/period;
        var hem=s.Floor("Hem",Up*.075f,2.96f,main,ice?Fracture:rose?Wave:Sundial,.68f);
        hem.Motion.SpinDegreesPerSecond = -outer.Turn.Motion.SpinDegreesPerSecond;
        for(int i=0;i<count;i++)
        {
            float a=Tau*i/count;
            Vector3 foot=Polar(a,1.04f,.18f);
            if(ice)
            {
                var tip=Polar(a+.19f,1.13f,i%3==0?2.36f:1.55f);
                var facet=On(s.Limb($"Plate {i}",foot,tip,.46f,main,HonedSteel,kind:FacetedBlade),spin);
                facet.Look.Blend=SketchBlend.Alpha;
                facet.Look.Alpha=.49f;
                On(s.Limb($"Rime {i}",foot,tip,.51f,light,Flute,.57f,FacetedBlade),spin);
                On(s.Light($"Point {i}",tip,.46f,light,Spark,.76f),spin);
            }
            else if(rose)
            {
                var tip=Polar(a+.49f,1.14f,i%2==0?2.09f:1.54f);
                var pose=Pose(Polar(a+PI/2,1),tip-foot);
                var glass=On(s.Add($"Pane {i}",Rect,(foot+tip)*.5f,.78f,(tip-foot).Length(),main,Leaf,pose),spin);
                glass.Look.Blend=SketchBlend.Alpha;
                glass.Look.Alpha=.44f;
                On(s.Add($"Heart {i}",Rect,glass.Place.Origin,.27f,1.39f,light,Leaf,pose,.36f),spin);
                On(s.Light($"Dew {i}",tip,.58f,light,Starburst,.81f),spin);
            }
            else
            {
                var apex=Polar(a+PI/count,1.06f,2.39f);
                On(s.Limb($"Pillar {i}",foot,foot+Up*1.24f,.038f,main,Plain,.87f),spin);
                foreach(int side in new[]{-1,1})
                {
                    var spring=Polar(a+(side+1)*PI/count,1.04f,1.42f);
                    var bend=Polar(a+(1+side*.78f)*PI/count,1.13f,2.03f);
                    On(s.Limb($"Arch {i}/{side}",spring,bend,.046f,main,Plain,.81f),spin);
                    On(s.Limb($"Rib {i}/{side}",bend,apex,.038f,light,Plain,.88f),spin);
                }
                On(s.Light($"Keystone {i}",apex,.79f,light,Spark,.97f),spin);
                On(s.Add($"Pendant {i}",FacetedBlade,apex-Up*.24f,.19f,.45f,light,Flute,default,.77f),spin);
            }
        }
        // A counter-rotating rank of lights. Never fade a state between repeats.
        var inner=Upright(s,"Inner turn",default);
        inner.Turn.Motion.SpinDegreesPerSecond=-720/period;
        for(int i=0;i<15;i++)
            On(s.Light($"Wisp {i}",Polar(i*2.4f,1.2f,.21f+i*.14f),.21f+.13f*(i%3),i%2==0?light:main,Spark,.69f),inner.Arm);
        foreach(var p in s.Doc.Pieces) { p.Motion.Duration=period; p.Motion.FadeOut=0; }
        s.Hold(period);
        ApplyIntensity(s.Doc,plan);
        return s.Doc;
    }

    // One contact, followed by a material response. Paths live in the target frame.
    // Keep the first flash small so the change of silhouette survives at combat zoom.
    private static SketchDoc Reaction(StudioPlan plan)
    {
        var s = new Sculpt("impact");
        var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
        var white = Vector3.Lerp(light, Vector3.One, .67f);
        var ink = new Vector3(.026f,.018f,.051f) + main * .11f;
        var centre = Up * .92f;
        var foot = Up * .08f;
        int id = plan.Burst;
        float hold = 1.14f;

        void Glint(string name, Vector3 at, float width, float time, Vector3 colour)
        {
            Brief(s.Light(name,at,width*1.22f,colour,Starburst,.94f),time,.23f,.23f);
            Brief(s.Light(name+" glow",at,width*1.35f,main,Smoke,.36f*plan.Halo),time,.33f,.46f);
        }
        void Ripple(string name, Vector3 at, float width, float start, float length, SketchSurface mask = Wave)
        {
            var p = Brief(s.Floor(name,at,width,main,mask,.85f),start,length,.09f);
            p.Motion.FadeIn = .04f;
        }
        // A shaded face and a separate, thinner illuminated ridge on the same axis.
        void Shard(string name, Vector3 root, Vector3 tip, float width, float t, float open, Vector3 tint)
        {
            var face = Sprout(s.Limb(name,root,tip,width,tint,HonedSteel,kind:FacetedBlade),t,open);
            face.Look.Blend = SketchBlend.Alpha;
            face.Look.Alpha = .84f;
            Sprout(s.Limb(name+" edge",root,tip+(tip-root)*.06f,width*1.08f,light,Flute,.57f,FacetedBlade),t+.02f,open);
            Brief(s.Light(name+" point",tip,width*1.6f,white,Spark,.95f),t+open*.55f,.26f,.13f);
        }
        // A head with a tapered, time-local trail. Deceleration is in the path itself.
        void Curl(string name, float a, float turns, float from, float to, float low, float high,
            float bow, float delay, float life, float width, Vector3 tint)
        {
            var p = Brief(s.Light(name,default,width*1.35f,tint,Spark,.99f),delay,life,.52f);
            p.Motion.Ease = SketchEase.Linear;
            p.Motion.FadeOut = life*.24f;
            for (int j=0;j<=20;j++)
            {
                float u=j/20f, v=u*(2-u);
                p.Motion.Path.Add(Polar(a+turns*Tau*v,from+(to-from)*v,low+(high-low)*u+4*bow*u*(1-u)));
            }
            p.Place.Origin = p.Motion.Path[0];
            p.Extras.Trail.Preset = width>=.5f ? SketchTrailPreset.SoftWide : SketchTrailPreset.ThinWhite;
            p.Extras.Trail.Length = Min(.25f,life*.32f);
            p.Extras.Trail.Colour = tint;
        }
        void Chips(int n, Vector3 origin, float distance, float height, float start, bool hot = false)
        {
            for (int i=0;i<n;i++)
            {
                float v = (i*37%17)/17f, t=start+.014f*(i%6), life=.32f+.27f*v;
                var end = Polar(i*2.4f,distance*(.58f+.48f*v),.07f);
                var p = hot
                    ? s.Ovoid($"Spatter {i}",origin,end-origin,.09f+.07f*v,.18f+.13f*v,main,Crust)
                    : s.Add($"Chip {i}",FacetedBlade,origin,.06f+.09f*v,.22f+.36f*v,i%2==0?light:main,Flute,Aim(end-origin),.86f);
                Brief(p,t,life,.52f);
                Arc(p,origin,end,height*(.45f+.55f*Sin(i)*Sin(i)));
                p.Motion.SwingDegrees=185+130*v;
                p.Motion.Ease=SketchEase.Linear;
                p.Motion.FadeOut=.1f;
                if (hot)
                {
                    var lava = Brief(s.Light($"Hot skin {i}",origin,.53f,light,Spark,.95f),t,life);
                    lava.Motion.Path.AddRange(p.Motion.Path);
                    lava.Motion.Ease=SketchEase.Linear;
                    Brief(s.Floor($"Ember {i}",end,.47f,main,Plasma,.93f),t+life-.04f,.46f,.34f);
                }
            }
        }
        void Leaves(int n, float radius, float height, float t, bool night)
        {
            for (int i=0;i<n;i++)
            {
                float a=i*Tau/n, delay=t+.018f*i, h=height*(i%2==0?1:.72f);
                var dir=Polar(a,1);
                var hinge=s.Hinge($"Stem {i}",dir*.2f+foot,Vector3.Cross(Up,dir));
                hinge.Turn.Motion.StartAt=delay;
                hinge.Turn.Motion.Duration=.39f;
                hinge.Turn.Motion.SwingDegrees=night?62:46;
                Vector3 tip=Polar(a,radius*.33f,h), axis=tip-foot;
                var euler=Pose(Vector3.Cross(Up,dir),axis);
                var b=On(s.Add($"Petal {i}",Rect,foot+dir*.2f+axis*.5f,radius*.79f,axis.Length(),
                    night?ink:main,Leaf,euler),hinge.Arm);
                b.Look.Blend=SketchBlend.Alpha;
                Sprout(b,delay,.21f);
                var rib=On(s.Add($"Vein {i}",Rect,b.Place.Origin,.48f*radius,axis.Length()*1.08f,
                    i%2==0?light:main,Leaf,euler,.68f),hinge.Arm);
                Sprout(rib,delay+.04f,.24f);
            }
        }

        switch (id)
        {
            case 93: // Moonwake
            case 103: // Razorwind
            {
                bool steel=id==103;
                Glint("First edge",centre,1.58f,0,white);
                for (int i=0;i<3;i++)
                {
                    float a=Tau*i/3;
                    var plane=Vector3.Normalize(Polar(a+PI/2,1,steel?.16f:.73f));
                    Cut(s,$"Edge {i}",centre+Up*(i-1)*.32f,Polar(a,1),plane,
                        steel?1.86f:1.46f,0,steel?254:-174,white,main,i*.078f,.25f,.31f,10,.23f);
                    Curl($"Trace {i}",a,steel?.74f:-.5f,steel?.41f:1.83f,steel?1.88f:.14f,
                        .54f+i*.29f,.19f+i*.4f,.24f,i*.078f,.46f,.62f,light);
                }
                Chips(13,centre,steel?2.36f:1.52f,.47f,steel?.08f:.31f);
                Ripple("Scuff",foot,3.8f,.17f,.56f,steel?AirCurl:ThunderSigil);
                break;
            }
            case 94: // Fault
            case 117: // Ice shelf
            {
                bool frost=id==117;
                Glint("Break",foot,2.38f,0,white);
                Ripple("Fissure",foot,7.3f,.01f,1.11f,Fracture);
                if(!frost)
                {
                    Puffs(s,"Rock flour",7,foot,1.93f,1.84f,new(.49f,.31f,.23f),.17f,.81f,.79f,.54f,true);
                    Rays(s,"Shock",11,Up*.28f,2.77f,1.28f,light,main,0,.35f);
                }
                for(int i=0;i<7;i++)
                {
                    var at=new Vector3((i-3)*.81f,.18f*Sin(i*3),.13f);
                    float delay=.039f*Abs(i-3);
                    Brief(s.Light($"Seam {i}",at,1.42f,main,Smoke,.73f),delay,.59f,.24f);
                    foreach(int side in new[]{-1,1})
                    {
                        var root=at+new Vector3(0,side*(.74f+.21f*Cos(i)),0);
                        var tip=root+new Vector3(.16f*Sin(i),side*.67f,(frost?1.54f:.76f)*(.75f+.29f*Cos(4*i+side)));
                        if(frost) Shard($"Serac {i}/{side}",root,tip,.65f,delay,.3f,main);
                        else
                        {
                            var rock=s.Add($"Slab {i}/{side}",BevelBlock,root,.43f,.91f+.32f*Sin(7*i+side),
                                new(.51f,.42f,.39f),Masonry,new(-side*34,9*i,8*i));
                            Arrive(rock,-Up*.75f,delay,.2f);
                            rock.Motion.SwingDegrees=side*27;
                            Brief(s.Streak($"Lip {i}/{side}",at,tip,.45f,light,.92f),delay,.54f,.11f);
                            var seam=at+Up*.39f;
                            Brief(s.Limb($"Hot fault {i}/{side}",seam,seam+new Vector3(.42f*side,.17f,.04f),
                                .14f,light,Plain,.95f),delay,.92f,.1f);
                            Brief(s.Light($"Melt {i}/{side}",seam+Polar(side*1.57f,.36f),1.29f,main,Plasma,.62f),delay,.87f,.1f);
                        }
                    }
                }
                Chips(15,foot,2.41f,1.62f,.1f);
                break;
            }
            case 95: // Extraction
            {
                bool eclipse=plan.After==15407;
                var core=Up*(eclipse?2.36f:1.87f);
                if(eclipse)
                {
                    var disk=Brief(s.Light("Occlusion",core,2.4f,ink,Veil,.96f),.2f,.99f,.09f);
                    disk.Look.Blend=SketchBlend.Alpha;
                    Brief(s.Light("Eclipse",core,2.76f,main,Accretion,.94f),.24f,.94f,.03f)
                        .Motion.SpinDegreesPerSecond=120;
                }
                var hollow=Brief(s.Light("Hollow",core,2.27f,ink,Smoke,.86f),.16f,.93f,.27f);
                hollow.Look.Blend=SketchBlend.Alpha;
                Ripple("Undertow",foot,3.65f,0,.8f,Accretion);
                for(int i=0;i<9;i++)
                {
                    float a=i*2.4f;
                    var shadow=s.Add($"Stripped veil {i}",Rect,Polar(a,1.15f,.46f),.49f,1.78f,ink,SketchSurface.Silk,new(0,-29,a*180/PI));
                    shadow.Look.Blend=SketchBlend.Alpha;
                    Brief(shadow,i*.028f,.53f,.31f);
                    Arc(shadow,shadow.Place.Origin,core,.33f);
                    Curl($"Thread {i}",a,.37f,2.14f,.06f,.12f,core.Z,.35f,i*.028f,.59f,.81f,i%2==0?light:main);
                    var filament=Brief(s.Streak($"Tether {i}",Polar(a,1.84f,.12f),core,.26f,main,.81f),i*.033f,.51f,.11f);
                    filament.Motion.SwingDegrees=18;
                }
                var ball=Brief(s.Add("Vacancy",Sphere,core,.78f,.78f,ink,Plain),.26f,.81f,.08f);
                ball.Look.Blend=SketchBlend.Alpha;
                Brief(s.Light("Limb",core,2.39f,main,Corona,.97f),.26f,.94f,.03f);
                Glint("Draw",core,.83f,.78f,white);
                break;
            }
            case 96: // Ice clasp
            {
                Ripple("Freeze",foot,3.63f,0,.88f,Fracture);
                for(int i=0;i<8;i++)
                {
                    float a=i*Tau/8, t=i%4*.058f;
                    var joint=Polar(a,1.15f,.55f+.19f*(i%2));
                    Shard($"Hook {i}",Polar(a,1.54f),joint,.39f,t,.16f,main);
                    Shard($"Tooth {i}",joint,Polar(a+.44f,.56f,1.17f),.32f,t+.13f,.19f,light);
                    Curl($"Lock {i}",a,.21f,1.39f,.49f,.07f,.67f,0,t,.44f,.39f,light);
                }
                Glint("Latch",centre,1.55f,.37f,white);
                break;
            }
            case 97: // Wellsun
            case 120: // Daybreak
            {
                bool wings=id==120;
                hold=1.48f;
                var sun=Up*2.38f;
                Ripple("Consecration",foot,3.83f,0,1.1f,Sundial);
                for(int i=0;i<12;i++)
                {
                    float a=i*Tau/12;
                    if(!wings) Curl($"Votive {i}",a,.66f,1.43f,.27f,.14f,2.4f,.12f,.034f*i,.78f,.55f,i%2==0?light:main);
                    else
                    {
                        int side=i%2==0?1:-1;
                        float f=(i/2)/5f;
                        var end=new Vector3(-.36f-.23f*f,side*(1.24f+1.41f*f),3.12f-2.37f*f);
                        var root=new Vector3(0,side*(.35f+.29f*f),1.37f-.57f*f);
                        var axis=end-root;
                        var pose=Pose(new(0,-side*axis.Z,Abs(axis.Y)),axis);
                        var plume=s.Add($"Flight feather {i}",Rect,(root+end)/2,.68f,axis.Length(),
                            Vector3.Lerp(main,white,.39f*f),Feather,pose);
                        plume.Look.Blend=SketchBlend.Alpha;
                        Sprout(plume,.05f*(i/2),.38f);
                        Sprout(s.Add($"Lit vane {i}",Rect,plume.Place.Origin,.71f,axis.Length()*1.04f,
                            light,Feather,pose,.58f),.05f*(i/2)+.04f,.37f);
                        Sprout(s.Limb($"Quill {i}",root,end,.041f,white,Plain,.87f,Cone),.05f*(i/2),.37f);
                        Brief(s.Light($"Tip {i}",end,.72f,light,Starburst,.86f),.05f*(i/2)+.26f,.31f);
                    }
                }
                float dawn=wings?.18f:.52f;
                if (!wings && plan.Gather!=StudioGather.Halos)
                {
                    for(int i=0;i<3;i++)
                    {
                        var ring=Brief(s.Floor($"Lift {i}",foot,3.8f-.42f*i,i==1?light:main,Wave,.89f),
                            i*.12f,.71f,.67f);
                        Arc(ring,foot,sun,.18f);
                        ring.Motion.GrowTo=.42f;
                        ring.Motion.Ease=SketchEase.Linear;
                    }
                }
                var halo=s.Floor("Aureole",sun,2.45f,light,Wave,.94f);
                Sprout(halo,dawn,.42f).Motion.SpinDegreesPerSecond=38;
                for(int i=0;i<12;i++)
                {
                    float a=Tau*i/12;
                    Sprout(s.Streak($"Ray {i}",sun+Polar(a,.6f),sun+Polar(a,i%2==0?1.27f:.98f,.15f),
                        .15f,light,.97f),dawn+.022f*i,.25f);
                }
                Glint("Sun",sun,1.69f,dawn+.17f,white);
                break;
            }
            case 98: // Nightflower
            case 106: // Pollen
            case 119: // Thicket
            {
                bool night=id==98, thorn=id==119;
                Leaves(9,1.35f,night?1.69f:1.32f,.03f,night);
                Ripple("Root",foot,3.9f,.01f,.87f,night?Accretion:Wave);
                Glint("Bud",centre,1.32f,0,light);
                if(night) Glint("Reflower",Up*.63f,2.31f,.49f,white);
                for(int i=0;i<15;i++)
                {
                    float a=i*2.4f;
                    if(thorn && i<9)
                    {
                        var root=Polar(a,.97f);
                        var b=Polar(a+.3f,1.28f,1.21f+.53f*Sin(i));
                        Sprout(s.Limb($"Briar {i}",root,b,.15f,main*.51f,Bark),i*.02f,.27f);
                        Shard($"Barb {i}",b,Polar(a+.58f,.78f,b.Z+.44f),.23f,i*.02f+.19f,.15f,main);
                    }
                    Curl($"Seed {i}",a,night?-.22f:.41f,.39f,1.45f,.68f,night?.25f:1.6f+.56f*Cos(i),
                        .81f,(night?.42f:.13f)+i*.019f,.67f,.33f+.13f*(i%3),i%3==0?white:light);
                }
                break;
            }
            case 99: // Slag
            case 118: // Cinder
            {
                bool coal=id==118;
                float r=coal?.65f:1;
                if(!coal)
                {
                    Rays(s,"Jet",12,Up*.21f,2.43f,1.95f,light,main,.035f,.46f,.68f);
                    Brief(s.Ovoid("Vent",Up*.73f,Up,1.94f,2.67f,main,Flame,.89f),0,.41f,.19f);
                }
                Glint("Ignition",Up*.39f,r*2.52f,0,light);
                Ripple("Bed",foot,3.54f*r,0,.91f,Crust);
                for(int i=0;i<8;i++)
                {
                    float a=Tau*i/8;
                    var at=Polar(a,.75f*r,.13f);
                    var clast=s.Ovoid($"Clinker {i}",at,Polar(a,1,.42f),.51f*r,.73f*r,ink,Crust);
                    Arrive(clast,-Up*.5f,0,.16f);
                    Brief(s.Streak($"Hot edge {i}",foot,at+Up*.2f,.25f*r,light,.98f),i*.016f,.74f,.43f);
                    var smoke=Brief(s.Light($"Soot {i}",at,r*(1.15f+.22f*(i%3)),new(.19f,.14f,.17f),Smoke,.55f),.22f+.055f*i,.78f,.23f);
                    smoke.Look.Blend=SketchBlend.Alpha;
                    Arc(smoke,at,at+new Vector3(.69f,0,1.87f)*r,.1f);
                }
                Chips(coal?7:17,Up*.28f,2.18f*r,2.19f*r,.09f,true);
                break;
            }
            case 100: // Wind trap
            {
                Ripple("Eye",foot,4.78f,0,1.02f,AirCurl);
                for(int i=0;i<3;i++)
                {
                    float a=i*Tau/3;
                    Shard($"Peg {i}",Polar(a,1.6f),Polar(a,1.19f,1.15f),.43f,i*.035f,.17f,main);
                    for(int j=0;j<3;j++)
                        Curl($"Knot {i}/{j}",a,1.31f,1.63f,.73f+.22f*j,.15f,1.45f+.53f*j,.2f,
                            .035f*i+j*.052f,.84f,.53f,j==1?light:main);
                }
                for(int i=0;i<4;i++)
                {
                    var band=Brief(s.Floor($"Gust {i}",foot,4.41f-i*.52f,light,AirCurl,.75f),.06f*i,.81f,.5f);
                    band.Motion.SpinDegreesPerSecond=390;
                    Arc(band,foot,Up*(.82f+.5f*i),0);
                }
                break;
            }
            case 101: // Surge
            case 107: // Moon basin
            case 111: // Rain beads
            {
                bool stars=id==107, rain=id==111;
                float radius=stars?2.16f:1.55f;
                hold=stars?1.72f:1.24f;
                var pool=Brief(s.Floor("Basin",foot,2.1f*radius,ink,Accretion,.79f),0,hold,.42f);
                pool.Look.Blend=SketchBlend.Alpha;
                pool.Motion.SpinDegreesPerSecond=-45;
                Ripple("Tide",foot+Up*.03f,2.43f*radius,0,hold);
                for(int i=0;i<15;i++)
                {
                    float a=i*2.4f, r=radius*Sqrt((i+.5f)/15), t=i*(stars?.062f:.025f);
                    var water=Polar(a,r,.13f);
                    var top=Polar(a+.22f,stars?r+.71f:.42f,stars?3.9f:2.28f+.24f*Sin(i));
                    if(stars||rain)
                    {
                        var drop=Brief(s.Light($"Pearl {i}",water,stars?1.12f:.86f,i%2==0?white:light,stars?Starburst:Spark,.97f),t,stars?.37f:.68f);
                        Arc(drop,stars?top:water,stars?water:top,stars?.62f:.44f);
                        drop.Motion.Ease=SketchEase.Linear;
                        drop.Motion.FadeOut=.11f;
                        drop.Extras.Trail.Preset=SketchTrailPreset.ThinWhite;
                        drop.Extras.Trail.Colour=main;
                        drop.Extras.Trail.Length=stars?.14f:.08f;
                        Ripple($"Ripple {i}",water,1.19f,t+(stars?.31f:0),.48f);
                    }
                    else
                    {
                        var end=Polar(a,1.94f,.14f);
                        var crest=Brief(s.Ovoid($"Foam {i}",water,Polar(a,1,1.39f),.32f,.92f,light,Plasma,.79f),t,.71f,.15f);
                        Arc(crest,foot,end,1.01f+.48f*Sin(a));
                        crest.Motion.SwingDegrees=149;
                        crest.Motion.Ease=SketchEase.Linear;
                        Curl($"Spray {i}",a,.22f,.33f,2.27f,.15f,.12f,1.42f+.66f*Sin(a),t,.67f,.42f,white);
                    }
                }
                if(rain) Glint("Join",Up*2.26f,1.56f,.71f,light);
                break;
            }
            case 102: // Corona seal
            case 115: // Clock strike
            {
                bool clock=id==115;
                Ripple("Dial",foot,4.22f,0,1.12f,Sundial);
                Glint("Stamp",centre,2.31f,clock?.48f:0,white);
                if(clock)
                {
                    // The clock stands around the target: a bezel at the waist, the long
                    // hand sweeping at chest height and the short one at the knee. Both
                    // are solid blades with a shaded face, so no view sees a flat drawing.
                    var gilt=Vector3.Lerp(main,light,.5f);
                    var bezel=Brief(s.Add("Bezel",Torus,foot+Up*.87f,3.96f,3.96f,gilt,Machined),0,.9f,.3f);
                    bezel.Shape.Thickness=.04f;
                    bezel.Shape.Segments=40;
                    bezel.Motion.GrowSeconds=.12f;
                    bezel.Motion.FadeOut=.2f;
                    var halo=Brief(s.Add("Bezel light",Torus,foot+Up*.87f,4.05f,4.05f,light,Runestone,default,.72f),0,.9f,.3f);
                    halo.Shape.Thickness=.02f;
                    halo.Shape.Segments=40;
                    halo.Motion.GrowSeconds=.12f;
                    for(int i=0;i<2;i++)
                    {
                        float height=i==0?1.17f:.5f, reach=1.92f-.56f*i;
                        var spindle=Upright(s,$"Spindle {i}",foot+Up*height);
                        var hub=spindle.Arm;
                        spindle.Turn.Motion.SwingDegrees=i==0?278:-82;
                        spindle.Turn.Motion.Duration=.48f;
                        var pivot=hub.Place.Origin;
                        var tip=pivot+Polar(1.43f,reach);
                        var hand=On(s.Limb($"Hand {i}",pivot-Polar(1.43f,.34f),tip,.42f-.08f*i,white,HonedSteel,kind:FacetedBlade),hub);
                        Brief(hand,0,.83f).Look.Blend=SketchBlend.Alpha;
                        hand.Motion.FadeOut=.16f;
                        Brief(On(s.Limb($"Hand {i} edge",pivot-Polar(1.43f,.34f),tip+Polar(1.43f,.1f),.46f-.08f*i,light,Flute,.6f,FacetedBlade),hub),0,.83f);
                        Brief(On(s.Light($"Hand {i} point",tip,.6f,white,Spark,.95f),hub),0,.83f);
                        Brief(s.Ovoid($"Arbor {i}",pivot,Up,.34f,.2f,gilt,Machined),0,.83f);
                    }
                }
                for(int i=0;i<12;i++)
                {
                    float a=Tau*i/12,t=clock?.49f+i*.009f:.024f*i;
                    var root=Polar(a,1.32f,.11f);
                    if(clock)
                    {
                        // Each hour is a standing stud. The quarters stand taller.
                        float tall=i%3==0?1.05f:.6f;
                        var stud=Brief(s.Limb($"Hour {i}",Polar(a,1.96f,.06f),Polar(a,1.96f,.06f+tall),i%3==0?.3f:.2f,
                            Vector3.Lerp(main,light,.5f),Machined,kind:Cone),.012f*i,.86f,.12f);
                        stud.Shape.Segments=6;
                        stud.Motion.GrowSeconds=.1f;
                        stud.Motion.FadeOut=.16f;
                    }
                    var ray=Brief(s.Streak($"Mark {i}",root,Polar(a,1.94f,.11f),.22f,light,clock?.6f:.99f),.03f,.74f,.1f);
                    ray.Motion.FadeOut=.17f;
                    Curl($"Chime {i}",a,clock?.13f:0,1.5f,clock?2.18f:1.26f,.13f,i%3==0?2.3f:1.44f,
                        clock?.92f:.12f,t,.51f,.64f,light);
                    if(!clock) Shard($"Flame {i}",root,Polar(a,1.67f,i%3==0?1.67f:.86f),.29f,t,.27f,main);
                }
                break;
            }
            case 104: // Spall
            case 113: // Mirrors
            {
                bool mirror=id==113;
                float time=mirror?.32f:.065f;
                for(int i=0;i<(mirror?8:4);i++)
                {
                    float a=Tau*i/(mirror?8:4);
                    var at=Polar(a,.45f,.86f);
                    var axis=Polar(a,.38f,1);
                    var slide=Polar(a,mirror?1.29f:.49f);
                    foreach(bool edge in new[]{false,true})
                    {
                        var p=s.Add($"Facet {i} {(edge?"rim":"face")}",FacetedBlade,at,edge?.67f:.56f,
                            mirror?1.73f:.94f,edge?light:main,edge?Flute:HonedSteel,Aim(axis),edge?.59f:null);
                        if(!edge){p.Look.Blend=SketchBlend.Alpha;p.Look.Alpha=.7f;}
                        Arrive(p,slide,0,time);
                        p.Motion.FadeOut=.13f;
                    }
                }
                Glint("Break",centre,1.91f,time,white);
                Chips(mirror?22:14,centre,mirror?2.67f:2.08f,mirror?1.22f:.75f,time);
                if (mirror && plan.Gather==StudioGather.Infall)
                {
                    var rune=Brief(s.Light("Inscription",centre+Up*.75f,3.83f,light,ThunderSigil,.85f),time,.78f,.1f);
                    rune.Motion.SwingDegrees=69;
                }
                if (!mirror)
                {
                    Rays(s,"Splinter",8,centre,2.11f,1.05f,white,main,time,.37f,.38f);
                    for(int i=0;i<5;i++)
                    {
                        var at=Polar(i*2.4f,1.28f,.09f);
                        Brief(s.Limb($"Sliver {i}",at,at+Polar(2.4f*i,.37f,.69f),.2f,light,Flute,.89f,FacetedBlade),
                            time+.24f+i*.022f,.47f,.11f);
                    }
                }
                Ripple("Dust",foot,3.42f,time,.58f,Fracture);
                hold=time+.32f;
                break;
            }
            case 105: // Star map
            {
                // A shallow disc can project to one white stroke at combat zoom.
                // Tip the top away and stagger the stars out of plane.
                Vector3 Node(int i)
                {
                    float a=Tau*i/7;
                    return Polar(a,1.54f,1.61f-1.28f*Sin(a)+.21f*Cos(3*a));
                }
                for(int i=0;i<7;i++)
                {
                    Vector3 a=Node(i*3), b=Node((i+1)*3);
                    float t=i*.061f;
                    Brief(s.Light($"Star {i}",a,1.11f,light,Starburst,.93f),t,.67f,.13f);
                    Sprout(s.Limb($"Line {i}",a,b,.041f,main,Plain,.74f),t,.14f);
                    Curl($"Dust {i}",Tau*i/7,.18f,1.45f,.14f,Node(i).Z,.76f,.64f,.43f+i*.021f,.43f,.49f,light);
                }
                Glint("Conjunction",centre,1.78f,.78f,white);
                break;
            }
            case 108: // Ambush
            case 112: // Three strokes
            case 114: // Moult
            {
                bool ambush=id==108, bird=id==114;
                if(ambush)
                {
                    var fog=Brief(s.Light("Silhouette",centre,3.73f,ink,Smoke,.87f),0,.64f);
                    fog.Look.Blend=SketchBlend.Alpha;
                    fog.Motion.GrowTo=.16f;
                }
                if(plan.Dash)
                {
                    for(int i=0;i<2;i++)
                        Cut(s,$"Rush {i}",centre,Vector3.UnitX,
                            Vector3.Normalize(new Vector3(0,1,i==0?1:-1)),1.71f,33,229,white,main,.1f*i,.18f,.31f,8);
                }
                int count=ambush?(plan.Knives?5:2):3;
                for(int i=0;i<count;i++)
                {
                    float delay=.085f*i, angle=bird?1.24f+.19f*i:i*PI/count+.53f;
                    var d=Vector3.Normalize(new Vector3(Cos(angle)*.68f,Cos(angle),Sin(angle)));
                    var mid=centre+(bird?new Vector3(0,(i-1)*.43f,.18f):Up*(i-1)*.09f);
                    var a=mid+d*1.35f;
                    var b=mid-d*1.35f;
                    var cut=s.Streak($"Incision {i}",a,b,.51f,light,.96f);
                    Brief(cut,delay,.34f,.23f);
                    Arc(cut,mid+d*.63f,mid-d*.31f,.09f);
                    Brief(s.Streak($"Afterimage {i}",a,b,.28f,main,.89f),delay+.06f,.46f);
                    Brief(s.Limb($"Scar {i}",a,b,.069f,white,Plain,.95f,Cone),delay+.04f,.32f,.11f);
                    Glint($"Bite {i}",mid,.97f,delay+.09f,white);
                    if(ambush) Curl($"Fold {i}",PI*2*i/count,.41f,1.78f,.11f,.19f,.88f,.78f,delay,.32f,.62f,main);
                }
                if(bird)
                {
                    for(int i=0;i<11;i++)
                    {
                        var p=Brief(s.Add($"Down {i}",Rect,centre,.29f,.86f,i%3==0?white:main,Feather,
                            new(0,i*35,i*73),.88f),i*.019f,.88f,.42f);
                        Arc(p,centre,Polar(i*2.4f,1.76f,.1f),.91f+.47f*Sin(i));
                        p.Motion.SwingDegrees=173+i*7;
                        p.Motion.Ease=SketchEase.Linear;
                    }
                }
                else Chips(11,centre,1.59f,.42f,.19f);
                break;
            }
            case 109: // Bite
            {
                foreach(int side in new[]{-1,1})
                {
                    var start=new Vector3(0,side*.73f,2.19f);
                    var end=new Vector3(0,side*.34f,.76f);
                    var tooth=s.Limb($"Fang {side}",start,end,.41f,light,Ivory,kind:Cone);
                    Arrive(tooth,Up*.87f,0,.18f);
                    tooth.Look.Blend=SketchBlend.Alpha;
                    var groove=s.Streak($"Groove {side}",start,end,.31f,main,.86f);
                    Arrive(groove,Up*.87f,0,.18f);
                    Glint($"Puncture {side}",end,.91f,.14f,light);
                    for(int i=0;i<5;i++)
                    {
                        var drop=Brief(s.Ovoid($"Venom {side}/{i}",end,Up,.14f,.26f,main,Plasma,.93f),.17f+i*.051f,.38f);
                        var at=Polar(side*(.8f+.41f*i),.92f,.1f);
                        Arc(drop,end,at,.28f);
                        Ripple($"Stain {side}/{i}",at,.87f,.49f+i*.051f,.36f);
                    }
                }
                hold=.57f;
                break;
            }
            case 110: // Conductor
            {
                bool paired=plan.Strands==2;
                int n=paired?4:6;
                // Let the two incoming beams go dark before the ground lights up.
                if (paired) Glint("Charge",centre,1.56f,0,white);
                if (plan.Dash || plan.Ground || plan.Strands>2)
                {
                    Ripple("Thunder",foot,6.45f,.13f,.61f,ThunderSigil);
                    var strike=Brief(s.Streak("Return stroke",Up*4.86f,foot,1.24f,white,.97f),.15f,.34f);
                    strike.Look.Image=@"Spells\Lightning3.blp";
                    strike.Motion.FlashEvery=.11f;
                    strike.Motion.FlashOn=.074f;
                    Glint("Arc flash",Up*.32f,3.2f,.15f,light);
                }
                for(int i=0;i<n;i++)
                {
                    float a=i*Tau/n,t=paired?.22f+.043f*i:.033f*i;
                    var p=Polar(a,1.32f,1.28f+.45f*Sin(i*4));
                    var q=Polar(a,1.92f,.1f);
                    Glint($"Pole {i}",p,.96f,t,light);
                    for(int j=0;j<2;j++)
                    {
                        var v=j==0?centre:q;
                        var bolt=Brief(s.Streak($"Jump {i}/{j}",p,v,.73f,light,.96f),t+.086f*j,.34f);
                        bolt.Look.Image=@"Spells\Lightning3.blp";
                        bolt.Motion.FlashEvery=.115f;
                        bolt.Motion.FlashOn=.074f;
                        bolt.Motion.JitterDegrees=9;
                        bolt.Motion.JitterSeed=i*3+j;
                    }
                    Ripple($"Ground {i}",q,.94f,t+.15f,.42f,ThunderSigil);
                    if (paired) Glint($"Discharge {i}",q,1.42f,t+.17f,light);
                }
                break;
            }
            case 116: // Resonance
            {
                for(int i=0;i<4;i++)
                {
                    float t=i*.154f;
                    var at=Up*(.18f+.36f*i);
                    var rim=Brief(s.Floor($"Overtone {i}",at,4.86f-.67f*i,i%2==0?main:light,Wave,.94f),t,.63f,.1f);
                    Arc(rim,at,at+Up*.65f,.14f);
                    Glint($"Beat {i}",at,1.28f,t,white);
                    for(int j=0;j<6;j++)
                        Curl($"Echo {i}/{j}",j*Tau/6+i,.11f,.27f,2.1f-.24f*i,at.Z,at.Z+.51f,.54f,t,.59f,.46f,light);
                }
                break;
            }
            default: throw new ArgumentOutOfRangeException(nameof(plan.Burst));
        }
        s.Hold(hold);
        return s.Doc;
    }
}
