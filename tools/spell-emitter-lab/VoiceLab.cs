using System.Text.Json;
using System.Text.Json.Serialization;
using MSUIClient.Creator.Sketch;
using MSUIClient.Creator.Voice;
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
