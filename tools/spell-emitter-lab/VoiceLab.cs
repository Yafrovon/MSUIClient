using System.Text.Json;
using System.Text.Json.Serialization;
using System.Numerics;
using MSUIClient.Creator;
using MSUIClient.Creator.Sketch;
using MSUIClient.Creator.Voice;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.World.Units;

internal static class VoiceLab
{
    // A small, read-only code reference for an author working with limited context.
    // Reuse Studio search and builders. No archives, model, GPU or saved drafts.
    public static int Reference(string query)
    {
        var matches = StudioVoiceLaw.Search(query);
        bool exact = matches.Length > 0 &&
            StudioVoiceLaw.Normalize(matches[0].Name) == StudioVoiceLaw.Normalize(query);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            starterCount = StudioVoiceLaw.Entries.Length,
            nextBurst = SpellStudioLaw.LandingNames.Length,
            pieceLimitPerSketch = SketchWriter.MaxPieces,
            exact,
            examples = matches.Take(exact ? 1 : 3).Select(Describe)
        }, new JsonSerializerOptions
        {
            Converters = { new JsonStringEnumConverter() }
        }));
        return matches.Length == 0 ? 1 : 0;
    }

    private static Dictionary<string, int> PieceCounts(StudioPlan p)
    {
        var pieces = new Dictionary<string, int>();
        if (p.CastMs > 0 && p.Gather != StudioGather.None)
            pieces["gather"] = StudioSketch.Gather(p).Pieces.Count;
        if (p.Ray.Active) pieces["recoil"] = StudioSketch.Recoil(p).Pieces.Count;
        if (StudioSketch.Release(p) is { } release) pieces["release"] = release.Pieces.Count;
        if (p.Projected) pieces["projection"] = StudioSketch.Projection(p).Pieces.Count;
        if (p.CustomFlight) pieces["flight"] = StudioSketch.Flight(p).Pieces.Count;
        if (p.Burst > 0 && !p.Ward) pieces["landing"] = StudioSketch.Landing(p).Pieces.Count;
        return pieces;
    }

    private static object Describe(StudioVoiceLaw.Entry entry)
    {
        var p = entry.Plan;
        // The record's init properties are the constructor fields. Exclude derived
        // flags like Melee, which cannot be supplied to a new StudioPlan.
        var recipe = typeof(StudioPlan).GetProperties().Where(field => field.CanWrite)
            .ToDictionary(field => field.Name, field => field.GetValue(p));
        return new
        {
            entry.Name, entry.Description, entry.Book, entry.Class, entry.Spec, entry.Delivery,
            landing = SpellStudioLaw.LandingNames[p.Burst], pieces = PieceCounts(p), recipe
        };
    }

    // JSON lines or plain transcripts. Preview advances an in-memory recipe only.
    public static int Run()
    {
        StudioPlan? current = null;
        var past = new Stack<StudioPlan>();
        var future = new Stack<StudioPlan>();
        while (Console.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var call = line.TrimStart().StartsWith('{') ? line :
                StudioVoiceLaw.Suggest(line,current).ToJsonString();
            var result = SpellVoiceTools.Invoke(call,current);
            if (result.Proposal is { } next && next != current)
            {
                if (current != null) past.Push(current);
                current = next;
                future.Clear();
            }
            if (result.Name is "undo" or "redo" && current != null)
            {
                bool undo = result.Name == "undo";
                if ((undo ? past : future).TryPop(out var restored))
                {
                    (undo ? future : past).Push(current);
                    current = restored;
                }
                else result = new("error","No history in this direction.",Ok:false);
            }
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                result.Ok, result.Name, result.Message, result.Data,
                current = current == null ? null : SpellVoiceTools.Summary(current)
            }, JsonSerializerOptions.Default));
        }
        return 0;
    }

    public static int Check()
    {
        int count = 0;
        void Test(bool ok,string detail)
        {
            if (!ok) throw new InvalidOperationException(detail);
            count++;
        }
        static SpellVoiceTools.Result Call(string name,object arguments,StudioPlan? current = null) =>
            SpellVoiceTools.Invoke(JsonSerializer.Serialize(new { name, arguments }),current);
        static SpellVoiceTools.Result Say(string text,StudioPlan? current = null) =>
            SpellVoiceTools.Invoke(StudioVoiceLaw.Suggest(text,current).ToJsonString(),current);

        var home = LocalModel.HomeAiVision();
        home.Validate();
        Test(home.Vision && home.DisableThinking && home.KeyVariable == "" && home.KeyFile == "",
            "HomeAI starts in vision mode without a key");
        foreach (var invalid in new[] {
            home with { KeyVariable = "TOKEN" }, home with { KeyFile = "token.txt" },
            home with { Endpoint = home.Endpoint + "/other" },
            home with { Endpoint = "http://192.168.0.202:5300/v1" },
            home with { Endpoint = "http://192.168.0.201:5301/v1" }
        })
        {
            try { invalid.Validate(); Test(false, "Only the exact keyless HomeAI LAN route is allowed"); }
            catch (ArgumentException) { count++; }
        }

        var recipe = new ModelSpell { Name="Test", Intent="Check asymmetric arcs", Delivery="Ground",
            Palette="Sun", CastMs=1000, Impact="Sparks", Origin=[-2,4], Paths=[[2,1],[-3,4]] };
        var plan = ModelSpell.Parse(recipe.Recipe()).Plan();
        Test(plan.Ground && plan.AimRadius == 5 && plan.Motion.Fan == "246114", "Formation encoding");
        Test((recipe with { Delivery="Unit" }).Plan().Source == 403,"Unit delivery");
        var flight = StudioSketch.Flight(plan);
        Test(SketchJson.Deserialize(SketchJson.Serialize(flight))?.FlightTuning == plan.Motion,"Save flight");
        Test(StudioSketch.Gather(plan).Pieces[0].Place.Origin == new Vector3(-1,0,2),"Charge position");
        var route = SpellMissileLaw.AuthoredPath("sketch_cast_Straight_v1_Steady_100_100_246114",out var style);
        Test(style == plan.Motion && SpellMissileLaw.Branches(route,style) == 2, "Read branches");
        Vector3 Pos(float t,int i) => SpellMissileLaw.CurvedFrame(route,new(10*t,0,1.5f),
            Vector3.UnitX,new(10,0,0),t,style,i).Translation;
        Test(Pos(0,0) == new Vector3(-1,0,2) && Pos(0,1) == Pos(0,0), "Common release");
        Test(Pos(.4f,0).Y > 0 && Pos(.4f,1).Y < 0 && Pos(.4f,1).Z > Pos(.4f,0).Z, "Independent arcs");
        Test(Pos(1,0) == new Vector3(10,0,1.5f) && Pos(1,1) == Pos(1,0), "One arrival");
        foreach (var bad in new [] { recipe with { Origin=[-5,6] }, recipe with { Paths=[] },
            recipe with { Paths=[[0,0],[0,0]] }, recipe with { Sparks=1000 }, recipe with { Delivery="Other" } })
        {
            try { bad.Plan(); Test(false,"Rejected invalid recipe"); }
            catch (ArgumentException) { count++; }
        }
        SpellMissileLaw.AuthoredPath("sketch_cast_Straight_v1_Accelerate_100_100_111",out var broken);
        Test(broken == FlightTuning.Default,"Malformed formation");
        var shape = new StudioSculpture {
            Seeds="0,-1,1;1,1,1.5", Body="Cone", Accent="Crescent", Debris="Crystal",
            Shadow="112233", Mid="224466", Light="3388ff", Edge="aaccff", School="Frost",
            Arc=.5f, Merge=1.5f, Feed=true, Copies=5, Twist=-.5f, Spin=230
        };
        var sculpt = (recipe with { CastMs=10000, Sculpture=shape, SoloLanding=true }).Plan();
        Test(JsonSerializer.Deserialize<StudioPlan>(JsonSerializer.Serialize(sculpt)) == sculpt, "Save sculpture");
        var sourceSpell = recipe with { CastMs=10000, Sculpture=shape with { Feed=false }, SoloLanding=true };
        Test(ModelSpell.ComponentHint("A bright solar orb").Contains("prominences") &&
            ModelSpell.ComponentHint("A purple thundercloud")=="","Offer the solar reference selectively");
        using (var component = JsonDocument.Parse(typeof(ModelSpell).Assembly.GetManifestResourceStream("MSUIClient.Spells.CapturedSun")!))
        {
            string values = component.RootElement.GetProperty("values").GetRawText();
            var living = sourceSpell.EditPhase(StudioPhase.Charge,values);
            var animated = StudioSketch.Gather(living.Plan());
            var compiled = SketchWriter.Build(animated,403,"Sun rhythm",new BlpWriterService())!;
            var flowing = MSUIClient.Formats.M2Reader.Parse(compiled.Model)!;
            var colours = flowing.Colors;
            var wide = living.EditPhase(StudioPhase.Charge,"""{"outerRadius":1}""",["solar"]);
            var widePieces = StudioSketch.Gather(wide.Plan()).Pieces;
            Test(animated.Pieces.Count==widePieces.Count && animated.Pieces.Select((part,i)=>
            {
                var before=widePieces[i];
                float ratio=part.Name.StartsWith("Corona") || part.Name.StartsWith("Outer curls") ? .86f : 1;
                var offset=part.Name.StartsWith("Prominence") ? before.Place.Offset*.86f : before.Place.Offset;
                return MathF.Abs(part.Shape.Width-before.Shape.Width*ratio)<.0001f &&
                    Vector3.Distance(part.Place.Offset,offset)<.0001f &&
                    part.Motion.FlowStrength==before.Motion.FlowStrength && part.Motion.FlowPhase==before.Motion.FlowPhase;
            }).All(ok=>ok) && living.Sculpture!.Look(StudioPhase.Charge).OuterFlow>0,
                "The orange rim moves inward without reducing flow or changing arch sizes");
            var rigid = living.EditPhase(StudioPhase.Charge,"""{"outerFlow":0}""",["solar"]);
            var rigidMesh = SketchWriter.Build(StudioSketch.Gather(rigid.Plan()),403,"Rigid rim",new BlpWriterService())!;
            var rigidModel = MSUIClient.Formats.M2Reader.Parse(rigidMesh.Model)!;
            Test(compiled.BoneCount<=160 && compiled.BoneCount>rigidMesh.BoneCount &&
                flowing.Vertices.Any(v=>v.BoneWeight1>0 && v.BoneWeight0>0) &&
                flowing.Vertices.All(v=>v.BoneWeight0+v.BoneWeight1+v.BoneWeight2+v.BoneWeight3==255 &&
                    new[]{v.BoneIndex0,v.BoneIndex1,v.BoneIndex2,v.BoneIndex3}.All(i=>i<compiled.BoneCount)) &&
                rigidModel.Vertices.All(v=>v.BoneWeight0==255),"Fluid skin weights and bone indices survive M2 export");
            Test(colours.Count==rigidModel.Colors.Count && colours.Select((c,i)=>
                 c.Alpha.Keys.SequenceEqual(rigidModel.Colors[i].Alpha.Keys) &&
                 c.Alpha.Timestamps.SequenceEqual(rigidModel.Colors[i].Alpha.Timestamps)).All(ok=>ok),
                 "Changing flow preserves every opacity track");
            var flowBones = flowing.Bones.Skip(rigidMesh.BoneCount).ToArray();
            Test(flowBones.Any(b=>b.Translation.Keys.Distinct().Count()>10) &&
                 flowBones.Any(b=>b.Scale.Keys.Distinct().Count()>10 && b.Rotation.Keys.Distinct().Count()>10) &&
                 flowBones.All(b=>b.ParentBone>0 && animated.Pieces[b.ParentBone-1].Motion.FlowStrength>0 &&
                    b.Translation.Keys.FirstOrDefault()==b.Translation.Keys.LastOrDefault() &&
                    b.Scale.Keys.FirstOrDefault()==b.Scale.Keys.LastOrDefault() &&
                    b.Rotation.Keys.FirstOrDefault()==b.Rotation.Keys.LastOrDefault()),
                 "Arches bend and shells roll on looping tracks local to the orange layers");
            short[] Alpha(string label,int offset=0) =>
                colours[animated.Pieces.FindIndex(p=>p.Name.StartsWith(label))+offset].Alpha.Keys.ToArray();
            var shadows = Enumerable.Range(0,3).Select(i=>Alpha("Cool patches",i)).ToArray();
            Test(shadows.All(keys=>keys.Distinct().Count()>24) &&
                 shadows.Select(keys=>keys.Length).Distinct().Count()==3 && compiled.IndexCount<=ushort.MaxValue,
                 "Recessed groups use three independent alpha tracks on each sun");
            var light = Alpha("White pulse");
            var peaks = Enumerable.Range(1,light.Length-2).Where(i=>light[i]>light[i-1] && light[i]>=light[i+1]).ToArray();
            Test(peaks.Select(i=>light[i]).Distinct().Count()>3 &&
                 peaks.Zip(peaks.Skip(1),(a,b)=>b-a).Distinct().Count()>1 &&
                 light.Max()<short.MaxValue*.41f && Alpha("Pulse glow").Max()<short.MaxValue*.22f,
                 "White core varies peak and interval while limiting spill");
            var steady = living.EditPhase(StudioPhase.Charge,"""{"outerVariation":0}""",["solar"]);
            var fixedRim = StudioSketch.Gather(steady.Plan());
            var steadyMesh = SketchWriter.Build(fixedRim,403,"Steady rim",new BlpWriterService())!;
            var oldColours = MSUIClient.Formats.M2Reader.Parse(steadyMesh.Model)!.Colors;
            var rimParts = animated.Pieces.Select((p,i)=>(p,i)).Where(x=>x.p.Name.StartsWith("Corona") ||
                x.p.Name.StartsWith("Outer curls") || x.p.Name.StartsWith("Prominence")).Select(x=>x.i).ToArray();
            Test(rimParts.Length==21 && rimParts.Select(i=>animated.Pieces[i].Motion.PulseSeconds).Distinct().Count()==7 &&
                rimParts.All(i=>colours[i].Alpha.Keys.Distinct().Count()>16 && fixedRim.Pieces[i].Motion.PulseSeconds==0) &&
                ModelAction.Changed(steady,living,StudioPhase.Charge)=="Solar light and loops","Independent orange currents and arches");
            Test(Enumerable.Range(0,colours.Count).Except(rimParts).All(i=>
                colours[i].Alpha.Keys.SequenceEqual(oldColours[i].Alpha.Keys) &&
                colours[i].Alpha.Timestamps.SequenceEqual(oldColours[i].Alpha.Timestamps)),
                "The orange rim edit leaves the other compiled alpha tracks intact");
            var pulsing = steady.EditPhase(StudioPhase.Charge,"""{"marks":"None","spotVariation":0}""",["marks"]);
            Test(ModelAction.Changed(steady,pulsing,StudioPhase.Charge)=="Dark patches" &&
                 ModelSpell.Parse(living.Recipe()).Plan()==living.Plan(),"Independent shadow rhythm survives save and reload");
            foreach(var marks in new[]{"Crust","Spots"})
            {
                var patched = pulsing.EditPhase(StudioPhase.Charge,JsonSerializer.Serialize(new{marks}),["marks"]);
                var marked = StudioSketch.Gather(patched.Plan());
                int firstPatch = Array.FindIndex(marked.Pieces.ToArray(),p=>p.Name.StartsWith("Cool patches"));
                Test(firstPatch>0 && marked.Pieces[firstPatch-1].Name.StartsWith("Sunlight") &&
                     marked.Pieces[firstPatch+1].Name.StartsWith("White pulse") &&
                     marked.Pieces.Take(firstPatch).All(p=>p.Motion.PulseSeconds==0) &&
                     marked.Pieces[firstPatch].Look.Surface==(marks=="Crust" ? SketchSurface.Crust : SketchSurface.Sunspots),
                     "Patches shade the sunlight before the white pulse: "+marks);
                Test(marked.Pieces.Count(p=>p.Name.StartsWith("Cool patches") && p.Look.Blend==SketchBlend.Alpha &&
                     p.Shape.Kind==SketchShapeKind.Sphere && p.Place.Facing!=SketchFacing.FaceCamera)==3 &&
                     ModelAction.Changed(pulsing,patched,StudioPhase.Charge)=="Dark patches" &&
                     SketchWriter.Build(marked,403,"Sun patches",new BlpWriterService()) is { IndexCount: <= ushort.MaxValue },
                     "Independent surface treatment "+marks);
                Test(patched.EditPhase(StudioPhase.Charge,"""{"marks":"None"}""",["marks"]).Plan()==pulsing.Plan(),
                    "Removing the patches restores Crawl and the white pulse");
            }
            var crawl = pulsing.EditPhase(StudioPhase.Charge,"""{"whitePulse":0}""",["pulse"]);
            var beating = StudioSketch.Gather(pulsing.Plan());
            Test(beating.Pieces.Count(p=>p.Motion.PulseSeconds==1.2f)==6 &&
                 ModelAction.Changed(crawl,pulsing,StudioPhase.Charge)=="White core" &&
                 SketchWriter.Build(beating,403,"Pulse",new BlpWriterService()) is { IndexCount: <= ushort.MaxValue },
                 "Textured pulse plus soft light for each solar core");
            beating.Pieces.RemoveAll(p=>p.Motion.PulseSeconds>0);
            Test(beating.Pieces.Count==StudioSketch.Gather(crawl.Plan()).Pieces.Count &&
                 pulsing.Sculpture!.Look(StudioPhase.Charge).PlasmaFlow=="Crawl","Pulse preserves the surface plasma");
            var baseSun = crawl.EditPhase(StudioPhase.Charge,"""{"plasmaFlow":"None"}""",["plasma"]);
            foreach(var plasmaFlow in new[]{"Crawl","Stream"})
            {
                var plasma = baseSun.EditPhase(StudioPhase.Charge,JsonSerializer.Serialize(new{plasmaFlow}),["plasma"]);
                var flow = StudioSketch.Gather(plasma.Plan());
                Test(ModelAction.Changed(baseSun,plasma,StudioPhase.Charge)=="Surface plasma" &&
                     flow.Pieces.Count(p=>p.Name.StartsWith("Surface plasma") && p.Look.UvScroll.Y<0)==3 &&
                     SketchWriter.Build(flow,403,"Plasma",new BlpWriterService()) is { IndexCount: <= ushort.MaxValue },
                     "Only add travelling plasma to each sphere: "+plasmaFlow);
                Test(plasma.EditPhase(StudioPhase.Charge,"""{"plasmaFlow":"None"}""",["plasma"]).Plan()==baseSun.Plan(),
                     "Switching off plasma restores the component");
            }
            var sun = baseSun.EditPhase(StudioPhase.Charge,"""{"coreSparks":96}""",["particles"]);
            var sunPlan = sun.Plan();
            var volume = StudioSketch.Gather(sunPlan);
            Test(volume.Pieces.Count(p=>p.Name.StartsWith("Prominence"))==15 &&
                volume.Pieces.Where(p=>p.Place.Facing==SketchFacing.FaceCamera).All(p=>p.Look.Surface==SketchSurface.Spark),
                "Two seeds and merged sun each have five three-dimensional loops");
            Test(ModelSpell.Parse(sun.Recipe()).Plan()==sunPlan,"Solar component round trip");
            var quiet = sun.EditPhase(StudioPhase.Charge,"""{"prominences":0,"radiance":0.45}""",["solar"]);
            Test(!StudioSketch.Gather(quiet.Plan()).Pieces.Any(p=>p.Name.StartsWith("Prominence")) &&
                SketchJson.Serialize(StudioSketch.Flight(quiet.Plan()))==SketchJson.Serialize(StudioSketch.Flight(sunPlan)),
                "A solar edit stays within the selected phase");
            var sunMesh = SketchWriter.Build(volume,403,"Captured Sun",new BlpWriterService());
            Test(sunMesh is { IndexCount: <= ushort.MaxValue, BoneCount: <= 160 },"Solar geometry fits the client");
            var noPoints = sun.EditPhase(StudioPhase.Charge,"""{"coreSparks":0}""",["particles"]);
            var plain = StudioSketch.Gather(noPoints.Plan());
            var points = MSUIClient.Formats.M2Reader.Parse(sunMesh!.Model)!.ParticleEmitters;
            Test(points.Count == 3 && points.All(e=>e.Shape==MSUIClient.Formats.ParticleShape.Sphere &&
                 e.EmissionAreaLength==0 && e.EmissionAreaWidth==0 && e.ZSource==0 &&
                 e.SpeedVariation>0 && e.SpeedVariation<1 && e.EmissionSpeed>0 &&
                 e.HorizontalRange>=MathF.PI && e.VerticalRange>=MathF.PI/2 &&
                 e.BlendingType==4 && e.ScalarTracks[6].Keys.Max()==96 &&
                 e.ScalarTracks[6].Keys.Distinct().Count()>3 && e.ColorKeys[2]>>24==0),
                "Each seed and the merged sun emit additive points from zero radius in all directions");
            foreach(var p in volume.Pieces) p.Extras.Sparks=new SketchSparks();
            Test(SketchJson.Serialize(plain)==SketchJson.Serialize(volume) &&
                 SketchJson.Serialize(StudioSketch.Flight(noPoints.Plan()))==SketchJson.Serialize(StudioSketch.Flight(sunPlan)),
                 "Particle-only edit preserves the full sphere, its timing and other phases");
            foreach(var bad in new[]{"""{"radiance":2}""","""{"prominences":-1}""","""{"prominences":9}""","""{"spin":20}""","""{"outerFlow":1.1}""","""{"outerRadius":0.5}"""})
            {
                try { sun.EditPhase(StudioPhase.Charge,bad,["solar"]); Test(false,"Reject invalid solar control"); }
                catch (Exception ex) when (ex is JsonException or ArgumentException) { count++; }
            }
        }
        var scoped = sourceSpell;
        foreach (var (phase, phaseEdit) in new[]
        {
            (StudioPhase.Charge, """{"body":"Sphere","inside":"Vortex","shell":0.44,"mid":"#992222","twist":1}"""),
            (StudioPhase.Flight, """{"body":"Crystal","inside":"Sparks","trails":2,"scale":0.75,"spin":110}"""),
            (StudioPhase.Impact, """{"scatter":"Ring","debris":"Crescent","twist":-1,"edge":"aaff99","count":18}""")
        })
        {
            var before = scoped.Plan();
            scoped = scoped.EditPhase(phase,phaseEdit);
            var after = scoped.Plan();
            Test(ModelSpell.Parse(scoped.Recipe()).Plan() == after, "Reopen phase edit");
            Test(StudioSketch.Gather(after).FeedCount == 0, "No automatic hand streams");
            foreach (var moment in new[] {StudioPhase.Charge, StudioPhase.Flight, StudioPhase.Impact})
            {
                string Data(StudioPlan p) => SketchJson.Serialize(moment switch {
                    StudioPhase.Charge => StudioSketch.Gather(p), StudioPhase.Flight => StudioSketch.Flight(p),
                    _ => StudioSketch.Landing(p) });
                Test((Data(before) != Data(after)) == (phase == moment), $"Isolate {phase} edit from {moment}");
            }
        }
        Test(StudioSketch.Gather(scoped.Plan()).Pieces.Any(p => p.Motion.OrbitRadius>0),"Moving interior");
        var single = sourceSpell with { Sculpture = shape with { Body="Sphere", Feed=false, Seeds="-1,0,2" } };
        var stationary = single.EditPhase(StudioPhase.Charge,"""{"moveAfter":1}""",["movement"]);
        var anchored = StudioSketch.Gather(stationary.Plan());
        Test(anchored.Pieces[0].Place.Origin == new Vector3(-1,0,2) && anchored.Pieces[0].Motion.Path.Count == 0 &&
            anchored.Pieces[0].Motion.GrowSeconds > 8, "Growth at a fixed launch point");
        var richer = stationary.EditPhase(StudioPhase.Charge,"""{"inside":"Veins","shell":0.4}""",["interior"]);
        Test(ModelAction.Changed(stationary,richer,StudioPhase.Charge) == "Inside" &&
            richer.Sculpture!.MoveAfter == 1, "Interior motion preserves the stationary source");
        try { single.EditPhase(StudioPhase.Charge,"""{"arc":2}""",["interior"]); Test(false,"Locked movement"); }
        catch (JsonException) { count++; }
        var wait = sourceSpell.EditPhase(StudioPhase.Charge,"""{"moveAfter":0.5}""",["movement"]);
        var motion = StudioSketch.Gather(wait.Plan()).Pieces[0].Motion;
        Test(motion.GrowSeconds == motion.Duration*.5f && motion.Path[0] == motion.Path[24] &&
            motion.Path[24] != motion.Path[36], "Grow before travelling");
        var mismatch = single with { Sculpture = single.Sculpture! with {
            Layer1 = new StudioDetail { Phase="Impact", Shape="Cone", Colour="#23832b" } } };
        mismatch.Continuity(StudioPhase.Impact,out bool flagged);
        Test(flagged,"Unexplained extra colour at impact");
        var matched = mismatch.EditPhase(StudioPhase.Impact,"""{"echo":"Expand","detail":"None"}""");
        matched.Continuity(StudioPhase.Impact,out bool stillFlagged);
        Test(!stillFlagged && matched.Sculpture!.Layer1 == null && StudioSketch.Landing(matched.Plan())
            .Pieces.Any(p=>p.Name.StartsWith("Mass")), "Incoming material replaces mismatched ornament");
        var changedFlight = matched.EditPhase(StudioPhase.Flight,"""{"mid":"#ffd500","scale":0.8}""");
        Test(SketchJson.Serialize(StudioSketch.Landing(changedFlight.Plan())) ==
            SketchJson.Serialize(StudioSketch.Landing(matched.Plan())), "Lock arriving material during a flight-only change");
        var inward = matched.EditPhase(StudioPhase.Impact,"""{"echo":"Collapse","scatter":"Implode"}""");
        var hit = StudioSketch.Landing(inward.Plan());
        Test(hit.Pieces.All(p => !p.Name.StartsWith("Ground echo") && p.Motion.GrowTo < p.Motion.GrowFrom) &&
            hit.Pieces.Where(p => p.Name.StartsWith("Infall")).All(p=>p.Motion.Path[^1] == p.Place.Origin),
            "Collapse ends inward without a floor wave");
        var radiant = inward.EditPhase(StudioPhase.Impact,"""{"pulses":3}""",["release"]);
        var landing = StudioSketch.Landing(radiant.Plan());
        var core = landing.Pieces.Single(p => p.Name.StartsWith("Core")).Motion;
        var waves = landing.Pieces.Where(p => p.Name.StartsWith("Light wave")).ToArray();
        float snap = landing.Pieces.First(p=>p.Name.StartsWith("Mass")).Motion.Duration;
        Test(core.StartAt < snap && Math.Abs(core.StartAt+core.FadeIn-snap)<.001f &&
            waves.Length == 3 && waves[0].Motion.StartAt > snap &&
            waves[^1].Motion.StartAt < core.StartAt+core.Duration &&
            waves.Zip(waves.Skip(1)).All(pair=>pair.First.Motion.StartAt<pair.Second.Motion.StartAt) &&
            waves.All(p=>p.Motion.GrowFrom<p.Motion.GrowTo && p.Look.Alpha<1 && p.Motion.EndAtDuration),
            "Core peaks at collapse and feeds successive translucent waves");
        Test(waves.All(p=>p.Shape.Kind==SketchShapeKind.Sphere && p.Shape.Height==p.Shape.Width &&
            p.Place.Facing!=SketchFacing.FaceCamera && p.Look.Surface==SketchSurface.Pressure),
            "Shock fronts enclose the impact in world space at every camera angle");
        Test(ModelAction.Changed(inward,radiant,StudioPhase.Impact)=="Light waves" &&
            !((radiant.Sculpture!) with { Pulses=5 }).Valid() &&
            !((radiant.Sculpture!) with { Pulses=-1 }).Valid(), "Bounded independent release control");
        foreach (var invalid in new[]{"""{"pulses":3,"echo":"None"}""","""{"count":0}"""})
        {
            try { inward.EditPhase(StudioPhase.Impact,invalid,["release"]); Test(false,"Protect the incoming shape and fragments"); }
            catch (Exception ex) when (ex is JsonException or ArgumentException) { count++; }
        }
        var explained = mismatch with { ContrastReason="The curse ignites on contact." };
        explained.Continuity(StudioPhase.Impact,out bool repeatedWarning);
        Test(!repeatedWarning,"Allow an intentional colour transformation");
        var dense = StudioSketch.Gather(sculpt with { Sculpture = shape with {
            Body="Sphere", Inside="Vortex", Accent="Torus", Copies=16,
            Seeds="1,0,2;0,2,1;0,-2,1;-2,0,2;1,1,1;1,-1,1" } });
        var mesh = SketchWriter.Build(dense,403,"Layered charge",new BlpWriterService());
        Test(mesh is { IndexCount: <= ushort.MaxValue, BoneCount: <= 160 },"Dense sphere indices and bones fit vanilla");
        foreach (var invalid in new[]{"""{"paths":[[0,2]]}""","""{"name":"new"}""","""{"chargeLook":{}}""",
            """{"feed":true}""","""{"shell":2}""","""{"twist":0,"twist":1}""","""{"body":null}""", "{}" })
        {
            try { scoped.EditPhase(StudioPhase.Charge,invalid); Test(false,"Reject locked or invalid edit"); }
            catch (Exception ex) when (ex is JsonException or ArgumentException) { count++; }
        }
        var held = StudioSketch.Gather(sculpt);
        Test(held.Length>=10 && held.FeedCount==2 && held.FeedRgb==0x224466, "Long charge with two moving endpoints");
        var restored = SketchJson.Deserialize(SketchJson.Serialize(held));
        Test(restored?.FeedCount==2 && restored.FeedRgb==held.FeedRgb, "Feed marker round trip");
        Test(held.Pieces[0].Motion.Path[0]==new Vector3(0,-1,1) &&
            Vector3.Distance(held.Pieces[1].Motion.Path[^1],new Vector3(-1,0,2))<.001f, "Converging paths");
        Test(!(shape with { Seeds="NaN,0,1" }).Valid() && !(shape with { Count=200 }).Valid() &&
            !(shape with { Edge="not a color" }).Valid(), "Reject unsafe geometry");
        foreach (var kind in new[]{"Sphere","Torus","Cone","Crescent","Crystal","Blade","Star","Disc","Beam"})
        {
            var sample = sculpt with { Sculpture = shape with { Body=kind,Accent=kind,Debris=kind } };
            foreach (var sketch in new[]{ StudioSketch.Gather(sample), StudioSketch.Flight(sample), StudioSketch.Landing(sample) })
            {
                Test(sketch.Pieces.Count is >0 and <= SketchWriter.MaxPieces && sketch.Pieces.All(p => p.Name.Length>0),
                    $"Valid sculpted {kind} {sketch.Stage}");
                if (kind is "Crescent" or "Star" or "Disc")
                {
                    var masks = sketch.Pieces.Where(p => p.Shape.Kind.ToString() == kind &&
                        !p.Name.StartsWith("Radiance") && !p.Name.StartsWith("Contact") && !p.Name.StartsWith("Ground echo"));
                    Test(masks.Any() && masks.All(p => p.Look.Surface == SketchSurface.Plain &&
                        p.Place.Facing == SketchFacing.FaceCamera), $"Preserve {kind} silhouette in {sketch.Stage}");
                }
            }
        }
        try { ModelSpell.Parse(recipe.Recipe().Insert(1,"\"shell\":true,")); Test(false,"Reject unrecognized fields"); }
        catch (JsonException) { count++; }

        var definitions = SpellVoiceTools.Definitions().Select(d => d!["function"]!).ToDictionary(
            f => f["name"]!.GetValue<string>(), f => f["parameters"]!);
        Test(definitions.Count == 9 && definitions.Values.All(p => !p["additionalProperties"]!.GetValue<bool>()),
            "Closed tool schemas");
        Test(definitions["search_spells"]["required"]![0]!.GetValue<string>() == "query" &&
            definitions["preview_spell"].ToJsonString() == definitions["validate_spell"].ToJsonString(),
            "Tool arguments");
        var draft = new VoiceDraft();
        long first = draft.Id;
        Test(!draft.Replace(first,"off") && draft.Submit() == null,"Inactive input");
        draft.Start();
        Test(draft.Replace(first,"a giant sort") && draft.Replace(first,"a giant sword") &&
            draft.Text == "a giant sword" && draft.Id == first,"Corrections replace partials");
        Test(!draft.Replace(first,1,"stale") && !draft.Replace(first,2,"duplicate") &&
            draft.Text == "a giant sword","Out-of-order revisions");
        var turn = draft.Submit();
        Test(turn?.Text == "a giant sword" && draft.Text == "" && draft.Submit() == null &&
            !draft.Replace(first,"late"),"Explicit submit exactly once");
        Test(draft.Replace(draft.Id,"next") && draft.Text == "next","Continuous second turn");
        draft.Stop();
        Test(draft.Submit() == null && draft.Text == "next","No implicit send on stop");
        draft.Start();
        long previous = draft.Id;
        draft.Clear();
        Test(!draft.Replace(previous,"late") && !draft.Replace(draft.Id,new string('x',VoiceDraft.Limit+1)),
            "Cancel and length bounds");
        foreach (var entry in StudioVoiceLaw.Entries)
        {
            Test(StudioVoiceLaw.Search(entry.Name).FirstOrDefault()?.Name == entry.Name,entry.Name+" lookup");
            Test(PieceCounts(entry.Plan).Values.All(n => n is > 0 and <= SketchWriter.MaxPieces),
                entry.Name + " reference piece budget");
            Test(Say(entry.Name).Proposal == entry.Plan,entry.Name+" exact recipe");
            if (entry.Fe8 != null)
                Test(Say("FE8 "+entry.Fe8).Proposal == entry.Plan,entry.Name+" reference");
            var query = new { starter = entry.Name };
            Test(Call("inspect_spell",query).Ok && Call("get_capabilities",query).Ok,entry.Name+" inspection");
            Test(Call("preview_spell",query).Proposal == entry.Plan,entry.Name+" tool round trip");
            foreach (var (field,options) in SpellVoiceTools.Choices(entry.Plan))
            foreach (var value in options)
                Test(Call("preview_spell",new Dictionary<string,string>{{field,value}},entry.Plan).Proposal != null,
                    $"{entry.Name} advertised {field}={value}");
        }
        var sword = Say("I want a giant sword that grows as it extends towards the enemy being swung by my character");
        Test(sword.Starter == "Dawnbreaker" && sword.Proposal is { Blade:true, Swing:true, Size:1.9f },"Growing sword");
        var edit = Say("Make it fire actually make it ice, swing horizontally and shatter on impact",sword.Proposal);
        Test(edit.Proposal == sword.Proposal! with { Path=SpellFlightPath.Sweep, Palette=4, Burst=6 },
            "Corrected multi-part edit preserves other fields");
        Test(Say("Use the impact from Fimbulvetr",edit.Proposal).Proposal == edit.Proposal! with { Burst=19 },
            "Borrow only impact");
        Test(Say("Four bolts of lightning with crackle on impact").Proposal is {Strands:4, Burst:12},"Four bolts");
        Test(Say("Four bolts of lightning with crackle on impact",sword.Proposal).Proposal is {Strands:4, Burst:12},
            "New lightning after sword");
        Test(Say("lightning").Starter == "Live wire" && Say("FE8 Lightning").Starter == "Daybreak",
            "Basic lightning and named tome");
        Test(Say("A giant sword that grows as my character swings it towards the enemy",Say("lightning").Proposal)
            .Proposal == sword.Proposal,"New sword after lightning");
        Test(!Say("Make it black",sword.Proposal).Ok,"Unsupported colour");
        Test(Say("Cyan rain rising from the ground to heal an ally").Proposal is {Source:2050,Palette:4,Burst:18},"Reverse rain");
        Test(Say("Swirling flames charge an overhead plasma globe then fire a laser").Starter == "Cinder zenith" &&
             Say("icy crystal fans charging a lance").Starter == "Winterglass" &&
             Say("a purple rift with a split shadow beam").Starter == "Night seam","Ray descriptions");
        Test(Say("six beams curve up from my hands and converge").Proposal?.Path == MSUIClient.World.Units.SpellFlightPath.Choir &&
             Say("throw the whole sun overhead").Proposal is { AimRadius:3, Path:MSUIClient.World.Units.SpellFlightPath.Hurl },
             "Volley fan and thrown charge");
        Test(Say("warrior last stand exoskeleton around the entire body").Proposal?.Armour == true &&
             Say("swirling wind then a normal frostbolt").Proposal?.Flight==116,
             "Body contour and stock missile searches");
        Test(Say("make it light blue",sword.Proposal).Proposal?.Palette == 4,"Cyan before blue");
        Test(Say("undo that",edit.Proposal).Name == "undo","Undo intent");
        Test(Call("validate_spell",new { colour="Storm" },edit.Proposal) is {Ok:true,Proposal:null},"Read-only validation");
        Test(Call("search_spells",new {query="growing sword"}).Data != null,"Search tool");
        Test(Call("get_context",new {},edit.Proposal).Data != null,"Context tool");
        Test(!Call("preview_spell",new { colour="Dusk", strands="4" },edit.Proposal).Ok,
            "Reject the whole patch when a field is incompatible");
        Test(!Call("preview_spell",new {starter="Infuse",colour="Rose"}).Ok,"Only supported palettes");
        Test(!Call("preview_spell",new {starter="Mending rain",damage="9001"}).Ok,"No raw rules");
        Test(!Call("preview_spell",new {starter="Made up"}).Ok,"No unknown starters");
        Test(!Call("publish",new {}).Ok && !Call("preview_spell",new {colour="Sun"}).Ok,"No publish or context-free edit");
        Test(!SpellVoiceTools.Invoke("{",null).Ok && !SpellVoiceTools.Invoke(
            "{\"name\":\"preview_spell\",\"arguments\":{\"starter\":\"Ivaldi\",\"starter\":\"Infuse\"}}",null).Ok,
            "Malformed or duplicate keys");
        Console.WriteLine($"[voice] PASS {count} checks across {StudioVoiceLaw.Entries.Length} starters");
        return 0;
    }
}
