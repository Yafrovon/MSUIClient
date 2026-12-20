using System.Numerics;
using MSUIClient.Engine.UI;
using MSUIClient.World.Units;
using static System.MathF;
using static MSUIClient.Creator.Sketch.SketchShapeKind;
using static MSUIClient.Creator.Sketch.SketchSurface;

namespace MSUIClient.Creator.Sketch;

public static partial class StudioSketch
{
    // All layers are editable geometry. The parameter set travels with the plan, while
    // tracks and generated surfaces travel in the same M2/BLP payload as hand-built art.
    private sealed class SculptureBuilder(StudioSculpture s, string stage)
    {
        public readonly SketchDoc Doc = new() { Stage = stage };
        public readonly Vector3 Dark = StudioSculpture.Colour(s.Shadow), Main = StudioSculpture.Colour(s.Mid),
            Hot = StudioSculpture.Colour(s.Light), Edge = StudioSculpture.Colour(s.Edge);

        public SketchDoc Finish(StudioPlan plan, string phase)
        {
            foreach (var layer in new[] { s.Layer1, s.Layer2, s.Layer3, s.Detail(Enum.Parse<StudioPhase>(phase)) })
            {
                if (layer == null || layer.Phase != phase) continue;
                bool flight = phase == "Flight";
                for (int i=0; i<layer.Repeat; i++)
                {
                    float angle = 360f*i/layer.Repeat;
                    var q = Quaternion.CreateFromAxisAngle(flight ? Vector3.UnitX : Vector3.UnitZ,angle*PI/180);
                    var offset = Vector3.Transform(new Vector3(layer.Forward,layer.Left,layer.Up),q);
                    var part = Part("Carving",layer.Shape,offset,layer.Width,layer.Height,
                        StudioSculpture.Colour(layer.Colour), Plain,.91f);
                    part.Place.CustomEuler = new(layer.Roll + (flight ? angle : 0),layer.Pitch,flight ? 0 : angle);
                    part.Motion.SpinDegreesPerSecond = layer.Spin;
                    part.Motion.SpinAboutForward = flight;
                    part.Motion.Duration = phase == "Charge" ? plan.CastMs/1000f : layer.Duration;
                    if (flight)
                    {
                        part.Motion.Mode = SketchTravelMode.ToTarget;
                        part.Motion.Speed = plan.Speed;
                        part.Motion.FadeOut = 0;
                    }
                    else
                    {
                        part.Motion.EndAtDuration = true;
                        part.Motion.GrowFrom = .08f;
                        part.Motion.GrowTo = layer.Grow;
                        part.Motion.FadeIn = .1f;
                        part.Motion.FadeOut = part.Motion.Duration*.36f;
                        part.Motion.Path.AddRange([offset,offset+layer.Rise*Vector3.UnitZ]);
                    }
                }
            }
            FitGeometry(Doc);
            return Doc;
        }

        // Vanilla submesh starts are 16-bit INDEX offsets. A collection of
        // small tori can overflow those offsets long before the vertex limit.
        // Reduce tessellation on the smallest parts first, keeping all layers.
        private static void FitGeometry(SketchDoc doc)
        {
            static int Cost(SketchPiece part)
            {
                int n = part.Shape.Segments;
                if (part.Look.Surface is PlasmaCrawl or PlasmaStream) return 12*SketchSolids.StrandCount*n;
                return part.Shape.Kind switch
                {
                    Sphere => 6*n*Math.Max(3,n/2), Torus => 6*n*Math.Max(4,n/2),
                    Cone => 9*n, Beam => 12, FacetedBlade => 120, _ => 6
                };
            }
            int total = doc.Pieces.Sum(Cost);
            while (total > ushort.MaxValue)
            {
                var part = doc.Pieces.Where(p => p.Shape.Kind is Sphere or Torus or Cylinder && p.Shape.Segments > 8)
                    .MaxBy(p => p.Shape.Segments/MathF.Sqrt(MathF.Max(.1f,p.Shape.Width)));
                if (part == null) throw new InvalidOperationException("Too much geometry in one phase.");
                total -= Cost(part);
                part.Shape.Segments -= 2;
                total += Cost(part);
            }
        }

        public SketchPiece Part(string label, string shape, Vector3 at, float width, float height, Vector3 tint,
            SketchSurface skin, float alpha, bool useSurfaceMask = false)
        {
            var kind = shape switch
            {
                "Blade" => FacetedBlade, "Crystal" => Sphere, _ => Enum.Parse<SketchShapeKind>(shape)
            };
            var p = Doc.AddPiece(kind);
            p.Name = label + " " + Doc.Pieces.Count;
            p.Shape.Width = width;
            p.Shape.Height = height;
            p.Shape.Segments = shape == "Crystal" ? 6 : kind == Torus ? 44 : 24;
            if (kind == Torus) p.Shape.Thickness = .135f;
            p.Place.Origin = at;
            bool cutout = kind is Disc or Crescent or SketchShapeKind.Star;
            p.Place.Facing = cutout ? SketchFacing.FaceCamera : SketchFacing.Custom;
            // A named surface replaces the texture mask and turns a flat cutout into a rectangle.
            p.Look.Surface = cutout && !useSurfaceMask ? Plain : kind == Beam ? Wake : skin;
            p.Look.Colour = tint;
            p.Look.Alpha = alpha;
            return p;
        }

        // A shaded volume, two independently flowing skins, a rim and a soft falloff.
        // Tori, cut-outs and edges keep their negative space.
        public IEnumerable<SketchPiece> Volume(Vector3 centre, float d, bool flying)
        {
            foreach(var p in BaseVolume(centre,d,flying)) yield return p;
            // The broad additive sunlight washes out shadows drawn earlier.
            // Let only the white pulse and crawling plasma cross the patches.
            if (s.Marks!="None" && stage!="impact")
            {
                if (s.Marks=="Spots" && s.SpotVariation>0)
                {
                    yield return CoolPatches(centre,d,SunspotsA,1.67f,2.4f);
                    yield return CoolPatches(centre,d,SunspotsB,2.31f,4.8f);
                    yield return CoolPatches(centre,d,SunspotsC,3.07f,3*2.4f);
                }
                else yield return CoolPatches(centre,d,s.Marks=="Crust" ? Crust : Sunspots,0);
            }
            if (s.WhitePulse>0 && stage!="impact")
            {
                // Broken white currents give the centre texture. A soft falloff
                // expands the visible hot area without a second solid contour.
                var heart = Part("White pulse","Sphere",centre,.48f*d,.48f*d*s.Aspect,Vector3.One,Granulation,.86f*s.PulseStrength);
                heart.Motion.PulseSeconds = s.WhitePulse;
                heart.Motion.PulseVariation = s.PulseVariation;
                heart.Motion.SpinDegreesPerSecond = -.8f*s.Spin;
                heart.Look.UvScroll = new(.13f,0);
                yield return heart;
                // Pull the broad spill back faster than the white heart.
                var bloom = Part("Pulse glow","Disc",centre,1.26f*d,1.26f*d,Vector3.One,Spark,
                    s.PulseStrength*s.PulseStrength,useSurfaceMask:true);
                bloom.Motion.PulseSeconds = s.WhitePulse;
                bloom.Motion.PulseVariation = s.PulseVariation;
                yield return bloom;
            }
            if (s.PlasmaFlow=="None" || stage=="impact") yield break;
            bool reach = s.PlasmaFlow=="Stream";
            var currents = Part("Surface plasma","Cylinder",centre,d,d*s.Aspect,new(1,.959f,.893f),
                reach ? PlasmaStream : PlasmaCrawl,.97f);
            currents.Shape.Segments = 40;
            currents.Motion.SpinDegreesPerSecond = s.Spin*.64f;
            currents.Look.UvScroll = new(0,reach ? -.62f : -.39f);
            yield return currents;
        }

        private SketchPiece CoolPatches(Vector3 centre,float d,SketchSurface surface,float seconds,float offset=0)
        {
            var layer = Part("Cool patches","Sphere",centre,.965f*d,.965f*d*s.Aspect,
                Vector3.Lerp(Dark,Main,.64f),surface,s.MarkOpacity);
            layer.Motion.PulseSeconds = seconds;
            layer.Motion.PulseVariation = s.SpotVariation;
            layer.Motion.PulseOffset = offset;
            layer.Motion.PulseDepth = .54f;
            layer.Shape.Segments = 48;
            layer.Look.Blend = SketchBlend.Alpha;
            layer.Motion.SpinDegreesPerSecond = s.Spin*.78f;
            layer.Place.CustomEuler = new(27,0,18);
            return layer;
        }

        private IEnumerable<SketchPiece> BaseVolume(Vector3 centre, float d, bool flying)
        {
            void Emit(SketchPiece origin)
            {
                if (s.CoreSparks==0 || stage=="impact") return;
                var sparks = origin.Extras.Sparks;
                sparks.Preset = SketchSparkPreset.Radial;
                sparks.Colour = new(1,.985f,.935f);
                sparks.Rate = s.CoreSparks;
                sparks.Speed = 1.31f*d;
                sparks.Size = Math.Clamp(.46f*d,.55f,1.7f);
            }
            if (s.Inside == "Solar")
            {
                var sun = Solar(centre,d).ToArray();
                Emit(sun[0]);
                foreach (var piece in sun) yield return piece;
                if (flying) foreach (var piece in Satellites(centre,d,sun[0])) yield return piece;
                yield break;
            }
            bool depth = s.Inside != "Plain";
            var body = Part("Mass",s.Body,centre,d,d*s.Aspect,Vector3.Lerp(Dark,Main,depth ? .21f : .46f),Plasma,s.Shell);
            Emit(body);
            body.Look.Blend = SketchBlend.Alpha;
            body.Look.UvScroll = new(.11f,-.08f);
            body.Motion.SpinDegreesPerSecond = s.Spin;
            yield return body;
            // Separate clocks for the interior, the surface and anything orbiting it.
            // Hollow forms keep a clear centre. Small orbiters ride the actual path.
            if (depth && s.Body is "Sphere" or "Crystal")
            {
                var heart = Part("Heart","Sphere",centre,d*.47f,d*.47f*s.Aspect,Hot,
                    s.Inside switch { "Veins" => Fracture, "Vortex" => Helix, "Sparks" => Veil, _ => Plasma }, .84f);
                heart.Motion.SpinDegreesPerSecond = -s.Spin*1.3f;
                heart.Look.UvScroll = new(.31f,.53f);
                yield return heart;
                for (int i=0; i<3; i++)
                {
                    bool band = s.Inside is "Vortex" or "Heart";
                    float width = d*(band ? .55f+i*.21f : .11f+i*.035f);
                    var part = Part("Undercurrent",band ? "Torus" : "Crystal",centre,width,
                        band ? width : width*1.45f,i==0 ? Edge : i==1 ? Main : Hot,band ? SketchSurface.Silk : Plasma,.76f);
                    part.Place.CustomEuler = new(25+i*56, s.Tilt+i*30, i*67);
                    part.Motion.SpinDegreesPerSecond = (i%2==0 ? 1 : -1)*(65+Abs(s.Spin)*(.42f+i*.12f));
                    part.Motion.OrbitRadius = d*(band ? .045f : .31f);
                    part.Motion.OrbitAxis = (SketchDirection)i;
                    part.Motion.OrbitTurnsPerSecond = (i==1 ? -1 : 1)*(.31f+i*.14f);
                    part.Look.UvScroll = new(.12f,-.41f);
                    yield return part;
                }
            }
            var flow = Part("Current",s.Body,centre,d*1.013f,d*s.Aspect*1.013f,Main,
                s.Inside=="Veins" ? Fracture : Plasma,depth ? .46f : .96f);
            flow.Look.UvScroll = new(-.23f,.27f);
            flow.Motion.SpinDegreesPerSecond = -s.Spin*.54f;
            yield return flow;
            var crest = Part("Crest",s.Body,centre,d*1.048f,d*s.Aspect*1.048f,Hot,
                s.School == "Fire" ? Flame : Slipstream,depth ? .34f : .74f);
            crest.Look.UvScroll = new(.25f,.54f);
            crest.Motion.SpinDegreesPerSecond = s.Spin*.71f;
            yield return crest;
            var rim = Part("Edge",s.Body,centre,d*1.09f,d*s.Aspect*1.09f,Edge,Corona,depth ? .32f : .53f);
            rim.Look.UvScroll = new(-.4f,.12f);
            yield return rim;
            yield return Part("Radiance","Disc",centre,d*2.15f,d*2.15f,Main,Spark,depth ? .24f : .49f,useSurfaceMask:true);
            if (flying) foreach (var piece in Satellites(centre,d,body)) yield return piece;
        }

        private IEnumerable<SketchPiece> Solar(Vector3 centre, float d)
        {
            // Each surface has its own UV clock. Centre, spin pivot and growth track
            // are shared even when the component is attached to a moving seed.
            SketchPiece Globe(string label,float size,Vector3 colour,SketchSurface skin,float alpha,float rate)
            {
                var p = Part(label,"Sphere",centre,size*d,size*d*s.Aspect,colour,skin,alpha);
                p.Shape.Segments = 36;
                p.Motion.SpinDegreesPerSecond = s.Spin*rate;
                p.Look.UvScroll = new(.066f*rate,0);
                return p;
            }
            var shell = Globe("Sunspots",.92f,Dark,Photosphere,s.Shell,1);
            shell.Look.Blend = SketchBlend.Alpha;
            yield return shell;
            yield return Globe("Fusion",.58f,Hot,Photosphere,.42f*s.Radiance,-.61f);
            yield return Globe("Upwelling",.79f,Hot,Granulation,.53f*s.Radiance,.48f);
            yield return Globe("Convection",.94f,Main,Photosphere,.56f,1);
            yield return Globe("Hot seams",1.02f,Edge,Granulation,.39f*s.Radiance,1.17f);
            // Stagger the two rotating orange skins and the local arches.
            // Leave the steady gold underneath and the white plasma untouched.
            SketchPiece Outer(SketchPiece part,float period,float offset)
            {
                if (s.OuterFlow>0 && stage!="impact")
                {
                    part.Motion.FlowStrength=s.OuterFlow;
                    part.Motion.FlowPhase=offset;
                }
                if (s.OuterVariation>0 && stage!="impact")
                {
                    part.Motion.PulseSeconds=period;
                    part.Motion.PulseOffset=offset;
                    part.Motion.PulseVariation=s.OuterVariation;
                    part.Motion.PulseDepth=.85f;
                }
                return part;
            }
            float radius = stage=="impact" ? 1 : s.OuterRadius;
            yield return Outer(Globe("Corona",1.13f*radius,Main,Granulation,.33f,-.37f),2.13f,.72f);
            yield return Outer(Globe("Outer curls",1.28f*radius,Main,Granulation,.17f,.71f),1.49f,3.85f);
            for (int i=0;i<s.Prominences;i++)
            {
                // Bury the base of each loop in the shell. Its two legs cross
                // the surface and its apex stands proud, all in world space.
                float span = d*(.32f+.065f*(i%3));
                var loop = Part("Prominence","Torus",centre,span,span,
                    i%2==0 ? Hot : Vector3.Lerp(Main,Hot,.46f),Prominence,.82f);
                loop.Shape.Segments = 28;
                loop.Shape.Thickness = .19f;
                loop.Place.Offset = new(d*.417f*radius,0,0);
                loop.Place.CustomEuler = new(24+47*i,-45+23*(i%5),i*137.5f);
                loop.Motion.SpinDegreesPerSecond = s.Spin*(.36f+.09f*i);
                loop.Look.UvScroll = new(.22f+.035f*i,.055f);
                yield return Outer(loop,1.34f+.23f*((i*3)%8),1.67f+i*2.4f);
            }
            // A soft glow under the broken currents, with no solid interior disk.
            yield return Part("Core light","Disc",centre,1.48f*d,1.48f*d,Hot,Spark,.56f*s.Radiance,useSurfaceMask:true);
            yield return Part("Sunlight","Disc",centre,3.25f*d,3.25f*d,Main,Spark,.35f*s.Radiance,useSurfaceMask:true);
        }

        private IEnumerable<SketchPiece> Satellites(Vector3 centre,float d,SketchPiece body)
        {
            for (int i=0; i<s.Copies; i++)
            {
                float a = Tau*i/s.Copies;
                var p = Part("Satellite",s.Accent,centre,d*.23f,d*(.45f+.16f*(i%2)),
                    i%2 == 0 ? Hot : Edge,Runestone,.89f);
                p.Place.CustomEuler = new(a*180/PI,s.Tilt,0);
                p.Place.Offset = new(-d*.15f,d*.68f*Cos(a),d*.68f*Sin(a));
                p.Place.Parent = body.Name;
                yield return p;
            }
        }
    }

    private static SketchDoc SculptCharge(StudioPlan plan, StudioSculpture s)
    {
        var look = s.Look(StudioPhase.Charge);
        s = s.Painted(look);
        var b = new SculptureBuilder(s,"precast");
        var seeds = s.Points();
        float seconds = plan.CastMs*.001f;
        float d = plan.Formation!.Diameter*look.Scale;
        var end = FlightTuning.Origin(plan.Formation.Fan);
        if (s.MoveAfter == 1)
        {
            // One stationary source. No translation, crossfade to a second object
            // or lateral drift. Surface and interior clocks remain independent.
            foreach (var piece in b.Volume(end,d*s.Merge,true))
            {
                piece.Motion.Duration = seconds*1.01f;
                piece.Motion.EndAtDuration = true;
                piece.Motion.GrowFrom = .045f;
                piece.Motion.GrowSeconds = seconds*.87f;
                piece.Motion.FadeIn = seconds*.045f;
                piece.Motion.FadeOut = .002f;
            }
            if (s.Feed)
            {
                b.Doc.FeedCount = 1;
                b.Doc.FeedRgb = Convert.ToInt32(s.Mid.TrimStart('#'),16);
            }
            return b.Finish(plan,"Charge");
        }
        var centres = new List<SketchPiece>();
        foreach (var seed in seeds)
        {
            // Centre bones carry the hand stream endpoints. Use the actual baked
            // translation track at render time so curved paths never drift apart.
            Vector3 At(float t)
            {
                t = Math.Clamp((t-s.MoveAfter)/(1-s.MoveAfter),0,1);
                var offset = Vector3.Transform(seed-end,Matrix4x4.CreateRotationZ(s.Twist*Tau*t));
                return end+(1-t)*offset+Vector3.UnitZ*(s.Arc*Sin(PI*t));
            }
            var layers = b.Volume(seed,d,false).ToArray();
            centres.Add(layers[0]);
            foreach (var p in layers)
            {
                p.Motion.Duration = seconds*.79f;
                p.Motion.GrowSeconds = p.Motion.Duration*s.MoveAfter;
                p.Motion.EndAtDuration = true;
                p.Motion.GrowFrom = .045f;
                p.Motion.FadeIn = seconds*.045f;
                p.Motion.FadeOut = seconds*.06f;
                for (int k=0;k<=48;k++) p.Motion.Path.Add(At(k/48f));
            }
        }
        // Keep the anchors contiguous and stable for the authored feed metadata.
        b.Doc.Pieces.RemoveAll(centres.Contains);
        b.Doc.Pieces.InsertRange(0,centres);
        if (s.Feed)
        {
            b.Doc.FeedCount = centres.Count;
            b.Doc.FeedRgb = Convert.ToInt32(s.Mid.TrimStart('#'),16);
        }
        foreach (var p in b.Volume(end,d*s.Merge,true))
        {
            p.Motion.StartAt = seconds*.72f;
            p.Motion.Duration = seconds*.29f;
            p.Motion.EndAtDuration = true;
            p.Motion.GrowFrom = .7f/s.Merge;
            p.Motion.FadeIn = seconds*.065f;
            p.Motion.FadeOut = .002f;
        }
        return b.Finish(plan,"Charge");
    }

    private static SketchDoc SculptFlight(StudioPlan plan, StudioSculpture s)
    {
        var look = s.Look(StudioPhase.Flight);
        s = s.Painted(look);
        var b = new SculptureBuilder(s,"cast");
        b.Doc.FlightPath = plan.Path;
        b.Doc.FlightTuning = plan.Motion;
        float d = plan.Formation!.Diameter*s.Merge*look.Scale;
        foreach (var p in b.Volume(Vector3.Zero,d,true))
        {
            p.Motion.SpinAboutForward = true;
            p.Motion.Mode = SketchTravelMode.ToTarget;
            p.Motion.Speed = plan.Speed;
            p.Motion.Duration = 1;
            p.Motion.FadeOut = 0;
        }
        for (int i=0; i<s.Trails; i++)
        {
            float a = i*Tau/s.Trails;
            float length = (.85f+i*.21f)*plan.Wake*d;
            var p = b.Part("Turning wake","Beam",Vector3.Zero,length,d*(.19f+.08f*(i%2)),
                i==0 ? b.Edge : i%2==0 ? b.Main : b.Hot,Wake,.76f);
            p.Place.Offset = new(-length*.48f,d*Cos(a)*.32f,d*Sin(a)*.32f);
            p.Place.CustomEuler = new(a*180/PI,0,0);
            p.Motion.SpinAboutForward = true;
            p.Motion.SpinDegreesPerSecond = s.Spin;
            p.Motion.Mode = SketchTravelMode.ToTarget;
            p.Motion.Speed = plan.Speed;
            p.Motion.FadeOut = 0;
            if (i%2 == 0)
            {
                p.Extras.Trail.Preset = SketchTrailPreset.SoftWide;
                p.Extras.Trail.Length = .52f*plan.Wake;
                p.Extras.Trail.Colour = i==0 ? b.Hot : b.Main;
            }
        }
        return b.Finish(plan,"Flight");
    }

    // Let the shrinking shell feed a stationary light. Its peak overlaps the
    // last frame of the shell, then the first wave leaves after a short hold.
    private static void RadiantRelease(SculptureBuilder b, Vector3 contact, StudioSculpture s, float tempo)
    {
        float focus = s.FocusTime(tempo);
        float rise = Min(focus*.52f,.18f);
        float release = s.WaveTime(0,tempo);
        float tail = s.WaveTime(s.Pulses-1,tempo)-release;
        SketchPiece Light(string name, SketchSurface surface, Vector3 colour, float width, float alpha,
            float start, float duration, float fadeIn, float fadeOut)
        {
            var p = b.Part(name,"Disc",contact,width,width,colour,surface,alpha,useSurfaceMask:true);
            p.Motion.StartAt = start;
            p.Motion.Duration = duration;
            p.Motion.EndAtDuration = true;
            p.Motion.FadeIn = fadeIn;
            p.Motion.FadeOut = fadeOut;
            return p;
        }

        var hot = Vector3.Lerp(b.Hot,Vector3.One,.55f);
        float sustain = release-(focus-rise)+tail;
        Light("Radiance",Spark,b.Main,6.6f,.87f,focus-rise,sustain+.42f,rise,tail+.40f);
        Light("Core",Spark,hot,2.1f,1,focus-rise,sustain+.21f,rise,tail+.2f);
        Light("Flare",Starburst,b.Hot,4.7f,1,focus-rise,sustain+.24f,rise,tail+.23f)
            .Motion.SpinDegreesPerSecond = 52;
        Light("Break",Starburst,b.Edge,8.5f,.94f,release-.04f,.32f,.06f,.26f);
        for (int i=0; i<s.Pulses; i++)
        {
            float start = s.WaveTime(i,tempo), span = .78f*tempo;
            float width = 12f-i*.85f;
            var front = b.Part("Light wave","Sphere",contact,width,width,
                Vector3.Lerp(b.Hot,b.Main,.23f+i*.17f),Pressure,.9f-i*.11f);
            front.Shape.Segments = 44;
            front.Motion.StartAt = start;
            front.Motion.Duration = span;
            front.Motion.FadeIn = .045f;
            front.Motion.FadeOut = span*.72f;
            front.Motion.EndAtDuration = true;
            front.Motion.GrowFrom = .07f;
            front.Look.UvScroll = new(i%2==0 ? .14f : -.19f,0);
        }
    }

    private static SketchDoc SculptImpact(StudioPlan plan, StudioSculpture s)
    {
        var arriving = s.EchoLook ?? s.Look(StudioPhase.Flight);
        var look = s.Look(StudioPhase.Impact);
        s = s.Painted(look);
        var b = new SculptureBuilder(s,"impact");
        var centre = new Vector3(0,0,.12f);
        float snap = s.FocusTime(plan.Afterglow);
        bool inward = snap > 0;
        var contact = centre+Vector3.UnitZ*(plan.Ground ? .1f : .65f);
        // A continuation carries the actual arriving material to the point of contact.
        // Fragment colours remain separately editable, as does a deliberate contrast.
        if (s.Echo != "None")
        {
            bool outward = s.Echo == "Expand";
            var shell = new SculptureBuilder(s.Painted(arriving),"impact");
            float diameter = plan.Formation!.Diameter*s.Merge*arriving.Scale / plan.HitSize;
            foreach (var piece in shell.Volume(outward ? centre+Vector3.UnitZ*.42f : contact,diameter,false))
            {
                piece.Motion.Duration = outward ? .64f*plan.Afterglow : snap;
                piece.Motion.GrowFrom = 1;
                piece.Motion.GrowTo = outward ? 1.48f : .018f;
                piece.Motion.EndAtDuration = true;
                piece.Motion.FadeOut = piece.Motion.Duration*(outward ? .91f : .15f);
                b.Doc.Pieces.Add(piece);
            }
        }
        if (s.Pulses > 0) RadiantRelease(b,contact,s,plan.Afterglow);
        if (inward)
        {
            // Pull fragments in to meet the shell. A quiet ending uses just a glint.
            for (int i=0; i<s.Count; i++)
            {
                float a = Tau*i/s.Count;
                var part = b.Part("Infall",s.Debris,contact,.065f*look.Scale,.17f*look.Scale,
                    i%2==0 ? b.Hot : b.Main,Veil,.8f);
                part.Motion.Duration = snap;
                part.Motion.EndAtDuration = true;
                part.Motion.GrowTo = .05f;
                part.Motion.FadeIn = snap*.14f;
                part.Motion.FadeOut = snap*.18f;
                part.Motion.SpinDegreesPerSecond = s.Spin;
                for (int k=0;k<=16;k++)
                {
                    float t = k/16f, theta = a+t*s.Twist*PI;
                    part.Motion.Path.Add(contact+(1-t)*(1-t)*new Vector3(
                        s.Radius*Cos(theta),s.Radius*Sin(theta),s.Lift*(i%7)/7f));
                }
            }
            if (s.Pulses > 0) return b.Finish(plan,"Impact");
            var glint = b.Part("Convergence","Disc",contact,.95f,.95f,b.Hot,Spark,1,useSurfaceMask:true);
            glint.Motion.StartAt = snap*.76f;
            glint.Motion.FadeIn = snap*.21f;
            glint.Motion.Duration = glint.Motion.FadeIn+.12f;
            glint.Motion.GrowTo = .08f;
            glint.Motion.FadeOut = .12f;
            glint.Motion.EndAtDuration = true;
            return b.Finish(plan,"Impact");
        }
        var flash = b.Part("Contact","Disc",centre+Vector3.UnitZ*.55f,3.8f,3.8f,b.Edge,Starburst,.94f,useSurfaceMask:true);
        flash.Motion.Duration = .29f;
        flash.Motion.GrowFrom = .22f;
        flash.Motion.FadeOut = .25f;
        flash.Motion.EndAtDuration = true;
        for (int i=0; i<3; i++)
        {
            var pool = b.Part("Ground echo","Disc",centre,2*s.Radius,2*s.Radius,
                i==0 ? b.Dark : i==1 ? b.Main : b.Hot,i==0 ? Smoke : i==1 ? Corona : Wave,.76f,useSurfaceMask:true);
            pool.Place.Facing = SketchFacing.Flat;
            if (i==0) pool.Look.Blend = SketchBlend.Alpha;
            pool.Motion.Duration = (1.45f-.37f*i)*plan.Afterglow;
            pool.Motion.EndAtDuration = true;
            pool.Motion.FadeOut = pool.Motion.Duration*.8f;
            pool.Motion.GrowFrom = .13f;
            pool.Motion.SpinDegreesPerSecond = s.Spin*.17f;
        }
        for (int i=0;i<s.Count;i++)
        {
            float a = Tau*i/s.Count;
            var p = b.Part("Afterimage",s.Debris,centre,look.Scale*(.14f+.065f*(i%3)),look.Scale*(.25f+.16f*(i%4)),
                i%3==0 ? b.Edge : i%3==1 ? b.Hot : b.Main,s.School=="Fire"? Flame : Runestone,.94f);
            p.Place.CustomEuler = new(s.Tilt,0,a*180/PI);
            p.Motion.StartAt = .033f*(i%4);
            p.Motion.Duration = (.58f+.14f*(i%6))*plan.Afterglow;
            p.Motion.EndAtDuration = true;
            p.Motion.GrowTo = .14f;
            p.Motion.FadeOut = .43f;
            p.Motion.SpinDegreesPerSecond = s.Spin;
            for (int k=0;k<=18;k++)
            {
                float t = k/18f, theta = a+t*s.Twist*PI;
                var radial = new Vector3(Cos(theta),Sin(theta),0);
                float r = s.Radius*(.53f+.2f*(i%4));
                float z = s.Lift*(.46f+.13f*(i%5));
                p.Motion.Path.Add(centre+(s.Scatter switch
                {
                    "Ring" => radial*s.Radius*(.85f+.15f*t)+Vector3.UnitZ*z*Sin(PI*t),
                    "Rise" => radial*r*(.45f+.55f*t)+Vector3.UnitZ*z*t,
                    "Fall" => radial*r*Sqrt(t)+Vector3.UnitZ*z*(1-t*t),
                    _ => radial*r*t+Vector3.UnitZ*z*4*t*(1-t)
                }));
            }
        }
        return b.Finish(plan,"Impact");
    }
}
