using MSUIClient.World.Units;

namespace MSUIClient.Engine.UI;

// The books are themes. The underlying rule template remains visible in Sequence.
// Keep this initializer independent of SpellStudioLaw (it collects these recipes).
public static class StudioBooks
{
    // Attribution stays separate from the starter name used by saves and the probe.
    public static readonly IReadOnlyDictionary<string, string> Inspirations = new Dictionary<string, string>
    {
        ["Daybreak"] = "Lightning", ["Gleam"] = "Shine", ["Benediction"] = "Divine",
        ["High noon"] = "Purge", ["Vesper choir"] = "Aura", ["Ivaldi"] = "Ivaldi",
        ["Kindle"] = "Fire", ["Thunderclap"] = "Thunder", ["Kiln heart"] = "Elfire",
        ["Gale feather"] = "Alacalibur", ["Stormfront"] = "Bolting", ["Fimbulvetr"] = "Fimbulvetr",
        ["Excalibur"] = "Excalibur", ["Undertow"] = "Flux", ["Black crescent"] = "Luna",
        ["Blood tithe"] = "Nosferatu", ["Totality"] = "Eclipse", ["Fenrir"] = "Fenrir",
        ["Gleipnir"] = "Gleipnir", ["Naglfar"] = "Naglfar"
    };

    public static readonly Dictionary<string, (string Name, string Description, StudioPlan Plan)[]> Shelves = new()
    {
        ["Light"] =
        [
            ("Daybreak", "Shards of light fall, ring and break", new(585,0,585,0,585,Palette:5,Burst:45)),
            ("Gleam", "A gilt disc opens a spinning star that sheds glints", new(403,0,635,0,635,Speed:14,Palette:5,Form:StudioForm.Seal,Lightning:false,Size:.7f,Burst:46)),
            ("Benediction", "Seven candles rise, light and send their light inward", new(585,635,2812,0,2812,CastMs:1000,Palette:5,Gather:StudioGather.Palms,Burst:50)),
            ("High noon", "Light descends on a distant circle", new(13900,585,585,0,14914,CastMs:1500,Place:true,Palette:5,Gather:StudioGather.Shafts,Burst:10,Reach:1.6f)),
            ("Vesper choir", "A trinity of suns returns in coloured arcs", new(403,2812,2812,0,2060,CastMs:1000,Palette:5,Gather:StudioGather.Petals,Form:StudioForm.Seal,Lightning:false,Path:SpellFlightPath.Convergence,Size:1,Burst:8,Reach:1.76f,Intensity:1.23f,Afterglow:1.23f)),
            ("Ivaldi", "A cathedral opens into a moving sun gate", new(585,2812,2812,0,585,CastMs:1500,Palette:5,Gather:StudioGather.Cathedral,Burst:13,Shake:true,Reach:1.54f,Afterglow:1.23f))
        ],
        ["Anima"] =
        [
            ("Kindle", "A spark catches a small fire of crossed logs", new(403,0,133,133,2136,Palette:2,Speed:14,Size:.7f,Burst:47)),
            ("Thunderclap", "Three parallel bolts leave a crackling charge", new(585,0,421,0,8042,Palette:1,Strands:3,Burst:110,Shake:true)),
            ("Kiln heart", "A molten core climbs and erupts", new(403,133,133,0,8050,CastMs:1000,Palette:2,Core:2,Fins:0,Lightning:false,Path:SpellFlightPath.Lob,Pace:SpellFlightPace.Accelerate,Burst:99,Gather:StudioGather.Forge)),
            ("Gale feather", "A white plume curves in and raises a funnel", new(403,0,5176,0,120,Palette:3,Form:StudioForm.Plume,Path:SpellFlightPath.HookLeft,Lightning:false,Burst:20,Reach:.8f)),
            ("Stormfront", "Four strands discharge, then a thunderhead strikes down", new(585,421,421,0,403,CastMs:1500,Palette:1,Gather:StudioGather.Shafts,Strands:4,Burst:51,Shake:true)),
            ("Fimbulvetr", "A crown of ice fractures into a blizzard", new(13900,116,116,0,116,10,CastMs:1000,Palette:4,Gather:StudioGather.Infall,Form:StudioForm.Prism,Path:SpellFlightPath.Skyfall,Lightning:false,Size:1.4f,Burst:19,Reach:1.28f,Shake:true)),
            ("Excalibur", "Three wind spirits fold into a cyclone", new(403,5176,5176,0,120,CastMs:1500,Palette:3,Gather:StudioGather.Petals,Form:StudioForm.Wyrm,Path:SpellFlightPath.Convergence,Lightning:false,Size:1.4f,Burst:20,Reach:1.28f,Shake:true))
        ],
        ["Dark"] =
        [
            ("Undertow", "Dark bubbles boil up out of a whirl and burst", new(585,0,686,0,172,Palette:6,Burst:48)),
            ("Black crescent", "A horned moon turns in flight and closes into an eclipse", new(403,686,8092,0,8092,CastMs:1000,Palette:6,Form:StudioForm.Moon,Lightning:false,Path:SpellFlightPath.HookLeft,Spin:-1,Burst:16,Reach:1.1f)),
            ("Blood tithe", "Blood is drawn up into an orb that feeds the drain", new(585,172,686,0,2944,689,CastMs:1000,Palette:7,Gather:StudioGather.Infall,Burst:49,Coil:true)),
            ("Totality", "A black sun closes over the chosen spot", new(13900,686,8092,0,8092,CastMs:1500,Palette:6,Gather:StudioGather.Halos,Place:true,Burst:16,Reach:1.47f,Afterglow:1.3f)),
            ("Fenrir", "Three red fangs close in for a crushing bite", new(403,686,686,0,8676,CastMs:1000,Palette:7,Form:StudioForm.Thorn,Lightning:false,Path:SpellFlightPath.Convergence,Pace:SpellFlightPace.Pounce,Size:1.4f,Burst:21,Reach:1.31f,Shake:true)),
            ("Gleipnir", "Six chains cinch around the mark", new(585,172,8092,0,2944,CastMs:1500,Palette:6,Gather:StudioGather.Infall,Burst:15,Reach:1.47f,Shake:true,Afterglow:1.22f)),
            ("Naglfar", "Obsidian spires rise from a scarlet rift", new(13900,686,686,0,686,CastMs:1500,Palette:7,Gather:StudioGather.Shafts,Place:true,Burst:17,Reach:1.38f,Shake:true,Afterglow:1.22f))
        ],
        ["Basics"] =
        [
            ("Live wire", "Two fast arcs and a brief aftershock", new(585,0,421,0,403,Palette:1,Strands:2,Burst:110,Reach:1.16f) { SoloLanding = true }),
            ("Ice needle", "A small straight shard chips on contact", new(403,0,116,0,116,Speed:24,Palette:4,Form:StudioForm.Prism,Lightning:false,Size:.7f,Burst:104,Reach:.8f,Afterglow:.72f,Scatter:.3f) { SoloLanding = true }),
            ("Hot coal", "A small ember with a short warm tail", new(403,0,133,0,2136,Speed:14,Palette:2,Core:2,Fins:0,Size:.7f,Lightning:false,Halo:.43f,Wake:.48f,Scatter:.25f,Burst:118,Reach:1.06f,HitSize:1.4f) { SoloLanding = true }),
            ("Mending rain", "Cyan raindrops rise from ripples at your ally's feet", new(2050,0,774,0,774,Palette:4,Burst:18,Reach:1.24f,Intensity:.9f,Scatter:.4f) { SoloLanding = true }),
            ("Infuse", "Draw your equipped item and charge one hit", new(324,0,20271,0,78,Infusion:40,Burst:9,Reach:.89f))
        ]
    };
    public static readonly string[] Names = Shelves.Keys.ToArray();
}
