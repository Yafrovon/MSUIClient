using System.Numerics;
using MSUIClient.Creator.Spells;
using MSUIClient.Formats;
using MSUIClient.World.Units;

namespace MSUIClient.Engine.UI;

// Saved as numbers. Keep the legacy orb at zero and append new forms.
public enum StudioForm { Orb, Fork, Firebird, Seal, Moth, Prism, Thorn, Wyrm,
    Sun, Needle, Chakram, Lotus, Meteor, Lantern, Bell, Scythe, Quill, Cage, Tide, Comet, Umbra,
    Dice, Aurochs, Panther, Eagle, Glyph, Plume, Moon,
    Arrow, Quarrel, Slug, Pellets, Tomahawk, Javelin, Bola, Bomb, Net }
public enum StudioGather { None, Halos, Shafts, Cathedral, Infall, Petals, Furnace, Lattice, Rift,
    Palms, Wings, Undertow, Blossom, Forge, Clock, Swarm, Mantle, Vortex, Shroud, Pinions, Totem, Grimoire }
// A weapon attack. The first three stand in reach and swing. The others loose a shaped shot.
public enum StudioAttack { None, Slash, Heavy, Special, Bow, Gun, Throw }

// A short recipe for the guided editor. The normal workshop design is always the export authority.
public sealed record StudioPlan(
    uint Source, uint Charge, uint Release, uint Flight, uint Hit, uint After = 0,
    int CastMs = 0, int Speed = 8, int Palette = 0, int Fins = 4, int Spin = 1,
    bool Lightning = true, bool Trail = true, int Burst = 0, float Size = 1,
    float HitSize = 1, bool Shake = false, bool Linger = false, int Core = 0, int Satellite = 0,
    float Intensity = 1, float Halo = 1, float Reach = 1, float Wake = 1, float Orbit = 1,
    float Afterglow = 1, float Scatter = 1, SpellFlightPath Path = 0, bool Place = false, bool Blade = false,
    bool Axe = false, SpellFlightPace Pace = SpellFlightPace.Auto, int Bend = 100, int Strength = 100,
    StudioForm Form = StudioForm.Orb, StudioGather Gather = StudioGather.None,
    int Strands = 0, int Infusion = 0, int AimRadius = 0, bool Armour = false, bool Coil = false,
    StudioAttack Attack = StudioAttack.None)
{
    public bool Melee => Source == 585 && Attack is StudioAttack.Slash or StudioAttack.Heavy or StudioAttack.Special;
    public ushort AttackAnimation => Attack switch
    {
        StudioAttack.Slash => 17, StudioAttack.Heavy => 18, StudioAttack.Special => 57,
        StudioAttack.Bow => 46, StudioAttack.Gun => 49, _ => 107
    };
    public int AimDamage => AimRadius switch { 3 => 72, 5 => 48, 8 => 32, _ => 0 };
    public FlightTuning Motion => new(Pace, Bend, Strength);
    public SpellRay Focus => new(Gather switch
    {
        StudioGather.Furnace => RayFocus.Furnace,
        StudioGather.Lattice => RayFocus.Lattice,
        StudioGather.Rift => RayFocus.Rift,
        _ => RayFocus.None
    }, Palette);
    public SpellRay Ray => Source == 585 && CastMs > 0 && Strands == 0 && Focus.Active ? Focus : default;
    public bool Projectile => Source == 403 || Ground && !Place;
    public bool CustomFlight => Projectile && Flight == 0;
    public bool Swing => CustomFlight && SpellMissileLaw.IsSwing(Path);
    public bool Knives => CustomFlight && Path == SpellFlightPath.Knives;
    public bool Routed => CustomFlight && !Swing && !Knives;
    public bool Orb => Routed && Form == StudioForm.Orb;
    public bool Projected => Projectile && Flight != 0 && SpellMissileLaw.IsProjection(Path);
    public bool Bow => Projected && SpellMissileLaw.IsBow(Path);
    public bool Ground => Source == 13900;
    public bool Dash => Source == 1906;
    public bool Imbue => Source == 324 && Infusion != 0;
    public bool Ward => Source == 324 && !Imbue;
    public bool CanFollow => Source is 403 or 585 or 1906;
    public bool Channel => After is 689 or 15407 || Ground && After != 0;
    public StudioPlan ResetDials() => this with
    {
        Intensity = 1, Halo = 1, Reach = 1, Wake = 1, Orbit = 1, Afterglow = 1, Scatter = 1,
        Bend = 100, Strength = 100
    };
}

public static class SpellStudioLaw
{
    // Cue words are about appearance. Bind them to a recipe field, never to spell rules.
    public static readonly (StudioForm Form, string Hint, string Cues)[] Forms =
    [
        (StudioForm.Orb, "A round core with optional orbiting pieces.", "ball sphere globe moons"),
        (StudioForm.Fork, "A jagged fork with two trailing branches.", "lightning branching electric bolt"),
        (StudioForm.Firebird, "Long pinions beat above twin streamers.", "phoenix hawk bird feathers wings"),
        (StudioForm.Seal, "A turning wheel with a mark at its centre.", "glyph rune disc wheel sun stamp"),
        (StudioForm.Moth, "Four short wings flutter around a dark body.", "butterfly insect flutter eyespots"),
        (StudioForm.Prism, "A long facet with a bright cutting edge.", "crystal ice glass shard splinter"),
        (StudioForm.Thorn, "A narrow spine of swept leaves.", "briar seed barb vine leaf"),
        (StudioForm.Wyrm, "A wave runs down a tapering spine.", "snake serpent ripple dragon eel"),
        (StudioForm.Sun, "A molten sphere with a ragged solar rim.", "plasma sun globe star corona"),
        (StudioForm.Needle, "A white point with a long ribbon of light.", "beam filament arrow streak dart"),
        (StudioForm.Chakram, "A toothed disc spins edge first.", "saw blade disc razor wheel"),
        (StudioForm.Lotus, "A jewel wrapped in two layers of petals.", "flower lotus petals bud bloom"),
        (StudioForm.Meteor, "Tumbling stone studded with hot seams.", "boulder rock meteor lava"),
        (StudioForm.Lantern, "A lamp with hanging threads and pointed caps.", "paper lantern lamp tassel"),
        (StudioForm.Bell, "A hollow bell with a glowing clapper.", "chime toll bell sound"),
        (StudioForm.Scythe, "An open crescent with swept tips.", "crescent sickle curved slash moon"),
        (StudioForm.Quill, "A feather with a bright shaft and split vanes.", "quill feather plume"),
        (StudioForm.Cage, "A spark trapped in an open octahedron.", "diamond cage gem shell"),
        (StudioForm.Tide, "A breaking wave with a curled crest.", "water wave breaker foam"),
        (StudioForm.Comet, "A dense head with three streaming tails.", "shooting star fireball comet"),
        (StudioForm.Umbra, "A dying star swallows two tilted streams of light.", "eclipse black hole accretion disk gravity singularity"),
        (StudioForm.Dice, "Two bone dice tumble end over end.", "dice die gamble roll luck bones cubes"),
        (StudioForm.Aurochs, "A burning bull charges with its horns lowered.", "bull ox beast stampede horns charge animal"),
        (StudioForm.Panther, "A great cat stretched out in a leap.", "cat panther lion tiger pounce leap claws feral"),
        (StudioForm.Eagle, "An eagle with beating wings and open talons.", "eagle hawk raptor bird talons dive stoop"),
        (StudioForm.Glyph, "A written sigil in a ring, shedding loose pages.", "glyph rune sigil script letter page writing"),
        (StudioForm.Plume, "A solid white plume turning about its quill.", "feather plume quill wind gale vane"),
        (StudioForm.Moon, "A horned moon of dark glass turning like a coin.", "moon crescent luna lunar horned night"),
        (StudioForm.Arrow, "A fletched arrow with a steel head.", "arrow bow shaft fletching archer"),
        (StudioForm.Quarrel, "A short heavy crossbow bolt.", "bolt quarrel crossbow arbalest"),
        (StudioForm.Slug, "A tracer round trailing a twist of smoke.", "bullet slug round tracer gun rifle shot"),
        (StudioForm.Pellets, "A spreading cluster of shot.", "pellets buckshot scatter shotgun blunderbuss"),
        (StudioForm.Tomahawk, "A hatchet turning end over end.", "axe hatchet tomahawk thrown"),
        (StudioForm.Javelin, "A long javelin with a pennant.", "javelin spear pilum lance thrown"),
        (StudioForm.Bola, "Two weights whirling on a cord.", "bola cord weights sling whirl"),
        (StudioForm.Bomb, "An iron bomb with a burning fuse.", "bomb grenade fuse mortar powder"),
        (StudioForm.Net, "A weighted net spinning open.", "net web mesh snare gladiator")
    ];
    public static readonly string[] FormNames = Forms.Select(f => f.Form.ToString()).ToArray();
    public static readonly string[] GatherNames = Enum.GetNames<StudioGather>();
    public static readonly string[] GatherHints =
    [
        "Use the borrowed gather on its own.", "Three rings float at your feet, waist and head.",
        "Vertical beams circle your body.", "Combine three halos with a cage of light.",
        "Streaks of light draw inward.", "Leaves spiral around you.",
        "Flames spiral up into a sun above your head.",
        "Crystal fans fold into a lance in front of you.",
        "Floating fragments collapse into a narrow tear.",
        "Light pulses in both hands and meets at the chest.",
        "Two wings of light open behind your shoulders.",
        "Droplets climb from a whirlpool at your feet.",
        "A cup of petals closes around you.",
        "Blocks rise from a cracked floor and assemble in midair.",
        "Two hands sweep around a dial behind you.",
        "A cloud of fireflies winds inward.",
        "A curtain of falling light gathers around your shoulders.",
        "A gust spirals around you and pours into the casting hand.",
        "A ragged veil draws shadow out of the ground and folds inward.",
        "Feathers lift off your back one by one and sweep forward.",
        "A carved totem pole rises beside you, opens its wings and answers the cast.",
        "A book opens in the air beside you, turns its pages and gives up its script."
    ];
    public static readonly string[] LandingNames = ["None", "Smash", "Sparks", "Spiral", "Bloom", "Ward", "Shatter", "Rake",
        "Rebound", "Halos", "Sunburst", "Collapse", "Crackle", "Sanctum", "Cyclone", "Bindings", "Eclipse", "Rift",
        "Upwell", "Glacier", "Tempest", "Fangs", "Willow", "Ripples", "Canopy", "Splits", "Peony", "Prison",
        "Toll", "Sink", "Plumes", "Jackpot", "Gore", "Rampart", "Bower", "Geyser",
        "Cobra", "Maul", "Snare", "Widow", "Kraken", "Signet", "Clench", "Censer", "Henge",
        "Lance", "Star", "Bonfire", "Mire", "Tithe", "Votive", "Thunderhead",
        "Hew", "Updraft", "Punctures", "Saltire", "Upheaval", "Daze", "Gyre", "Rime", "Sear", "Galvanize", "Envenom", "Sunder",
        "Quiver", "Arrowfall", "Impale", "Flak", "Pepper", "Hatchet", "Planted", "Entangle", "Detonate", "Enmesh",
        "Whiteout", "Rainbow", "Sirocco", "Starfall", "Twister", "Eruption", "Borealis", "Breaker", "Locusts", "Hourglass", "Constellation", "Ossuary", "Fates", "Crescendo", "Grindworks", "Fairyring", "Anchor", "Crows"];
    public static readonly string[] LandingHints =
    [
        "Use the borrowed hit on its own.", "Crack the ground and throw up rock.", "Forks of lightning flash out.",
        "Stars spiral upward.", "Two layers of petals unfold.", "A ring of glyphs rises around the target.",
        "Glass splinters fly out and fall.", "Three quick claw marks cross the target.",
        "Streams explode outward and arc back in.", "Waves of light rise in expanding rings.",
        "Rays of light fan out in all directions.", "Streams spiral inward and meet in a flash.",
        "Short arcs cling to the target after the strike.", "A sun gate opens between two choirs of light.",
        "Blades of wind climb in a tightening vortex.", "Linked chains close around the target.",
        "A black sun swallows its own light.", "A dark rift opens beneath a crown of spires.",
        "Rain rises from a pool of light at the target's feet.", "A crown of ice breaks into flying shards.",
        "Ribbons of wind spiral into a towering funnel.", "Two rows of fangs snap shut.",
        "Long threads spill down like a weeping willow.", "Three low shock waves race apart.",
        "A forest of stems unfolds into leaves.", "Light tears outward in branching cracks.",
        "A shell of stars bursts twice.", "A polyhedron locks shut and breaks apart.",
        "A single compression wave scatters fragments across the floor.",
        "A dark pool pulls falling droplets into its centre.",
        "A burst of split feathers rises and flutters down.",
        "Two dice settle on snake eyes and the pot bursts into coins.",
        "Two great horns toss up through the broken ground.",
        "A ring wall and four towers rise, then a portcullis drops inside.",
        "Three saplings twine into a blossoming canopy that sheds petals and dew.",
        "A column of water bursts upward and falls back in arcs.",
        "A hooded snake rears out of its coil and strikes.",
        "Two great paws rake across the target and leave their prints.",
        "An iron trap springs out of the ground and snaps shut.",
        "A spider drops on a thread, lands astride the target and bites.",
        "Tentacles rise from black water and curl in.",
        "A seal press stamps the ground and leaves a wax seal.",
        "A hand of burning rock breaks the ground and closes.",
        "A censer swings once overhead and light falls from its smoke.",
        "Standing stones rise, lightning draws a star between them and strikes.",
        "Shards of light fall point first, ring and break.",
        "A spinning star opens overhead and sheds glints.",
        "A small fire of crossed logs catches and burns.",
        "Dark bubbles boil up out of a whirl and burst.",
        "Drops are drawn up into a red orb overhead.",
        "A ring of candles rises, lights and sends its light inward.",
        "A thunderhead gathers overhead and strikes down.",
        "A wide level cut throws sparks and parts a ring in two.",
        "A rising cut lifts dust and stones in a column.",
        "Quick thrusts leave punctures that flash together.",
        "Two cuts cross, hold as a saltire and split.",
        "Stone slabs tilt up in a ring around a cracked floor.",
        "A plate of force lands and stars circle the head.",
        "Level cuts ring the target at three heights.",
        "A frozen cut sprouts icicles behind the target.",
        "A burning cut line smoulders and sheds embers.",
        "Sparks leap around the target in a closed ring.",
        "Two fang marks drip into a bubbling pool.",
        "Plates of armour break away and fall.",
        "An arrow stands quivering in the ground.",
        "Arrows fall in a ring and stand in the earth.",
        "A bolt passes through and leaves a line of sparks.",
        "A black burst of smoke and shrapnel.",
        "Pellets pepper the ground in spurts of dust.",
        "A hatchet bites and shakes loose chips.",
        "A javelin plants upright with its pennant flying.",
        "Cords wind the target and the weights swing home.",
        "A fireball, a black mushroom of smoke and shrapnel.",
        "A weighted net settles in a dome and is pegged down.",
        "A snow cloud, drifting flakes, creeping frost and icicles.",
        "Rain falls, the cloud parts and a rainbow stands.",
        "A wall of dust, whipping sand and a dust devil.",
        "A patch of night sky sends down meteors.",
        "A swaying funnel carries debris around the target.",
        "A cone of rock rises and throws lava.",
        "Curtains of light ripple overhead.",
        "A wave rears behind the target and breaks over it.",
        "A swarm darts in a cloud around the target.",
        "Sand runs through a great hourglass and stops.",
        "Stars appear, lines join them and the figure strikes.",
        "Ribs of bone rise and close over the target.",
        "Three cards fall, turn face up and burn.",
        "Staves of sound carry rising notes that burst.",
        "Three bronze gears mesh and grind sparks.",
        "Mushrooms spring up in a ring and shed spores.",
        "An anchor falls on its chain and throws water.",
        "Crows wheel down, strike and scatter feathers."
    ];

    // The picker order is independent of the persisted enum (which also includes conjurations).
    public static readonly (SpellFlightPath Path, string Label, string Hint)[] Routes =
    [
        (SpellFlightPath.Straight, "Straight", "Fly directly to the target."),
        (SpellFlightPath.HookLeft, "Hook left", "Sweep left and cut back in."),
        (SpellFlightPath.HookRight, "Hook right", "Sweep right and cut back in."),
        (SpellFlightPath.Lob, "High arc", "Lob the shot over the ground."),
        (SpellFlightPath.Weave, "Weave", "Sweep gently from side to side."),
        (SpellFlightPath.Corkscrew, "Spiral", "Turn a full circle around the flight line."),
        (SpellFlightPath.Zigzag, "Zigzag", "Snap through four sharp turns."),
        (SpellFlightPath.Skyfall, "Skyfall", "Rise almost vertically, crest and plunge."),
        (SpellFlightPath.Slingshot, "Slingshot", "Circle the caster before shooting forward."),
        (SpellFlightPath.Predator, "Predator", "Flank the target, hesitate and pounce with Auto timing."),
        (SpellFlightPath.Convergence, "Converge", "Three bolts spiral together for one hit."),
        (SpellFlightPath.Ricochet, "Ricochet", "Skip twice over the ground. Only the last contact hits."),
        (SpellFlightPath.Choir, "Choir", "Six streams climb wide of the shoulders, then dive together."),
        (SpellFlightPath.Scissors, "Scissors", "Cross twice in a mirrored figure eight."),
        (SpellFlightPath.Cascade, "Cascade", "Five high arcs rain down together."),
        (SpellFlightPath.Pincer, "Pincer", "Two low shots close from opposite sides."),
        (SpellFlightPath.Braid, "Braid", "Three strands twist along the shot."),
        (SpellFlightPath.Hurl, "Hurl", "Throw the whole charge from overhead."),
        (SpellFlightPath.Vault, "Vault", "Rise overhead, hang back and pitch forward."),
        (SpellFlightPath.Wheel, "Wheel", "Bank up and across like a breaking wave."),
        (SpellFlightPath.Surf, "Surf", "Skim the terrain before rising to strike."),
        (SpellFlightPath.Salvo, "Salvo", "Four shots leave in sequence and arrive together."),
        (SpellFlightPath.Gallop, "Gallop", "Run along the ground and stay level.")
    ];

    public static readonly (string Name, string Description, StudioPlan Plan)[] Flights =
    [
        ("Storm stitch", "A will-o'-wisp darts through four turns", new(403, 0, 403, 0, 8042, Speed: 5, Palette: 1, Burst: 8, Path: SpellFlightPath.Zigzag, Fins: 0, Size: .7f, Lightning: false, Halo: .65f, Scatter: .45f)),
        ("Skyfall", "A firebird dives and scatters rays", new(403, 0, 133, 0, 8050, Speed: 5, Palette: 2, Lightning: false, Burst: 10, Shake: true, Path: SpellFlightPath.Skyfall, Form: StudioForm.Firebird)),
        ("Sun sling", "A sun wheel circles you and leaves rising rings", new(403, 0, 2812, 0, 2812, Speed: 5, Palette: 5, Lightning: false, Burst: 9, Path: SpellFlightPath.Slingshot, Form: StudioForm.Seal)),
        ("Night stalker", "A moth hangs back, then rakes the target", new(403, 0, 686, 0, 8092, Speed: 5, Palette: 7, Lightning: false, Burst: 7, Path: SpellFlightPath.Predator, Form: StudioForm.Moth)),
        ("Triune frost", "Three prisms meet and splinter", new(403, 0, 116, 0, 116, Speed: 5, Palette: 4, Lightning: false, Burst: 6, Path: SpellFlightPath.Convergence, Form: StudioForm.Prism)),
        ("Skipping spark", "A thorn skips twice before blooming", new(403, 0, 421, 0, 8042, Speed: 5, Palette: 3, Lightning: false, Burst: 4, Path: SpellFlightPath.Ricochet, Form: StudioForm.Thorn))
    ];

    public static readonly (string Name, string Description, StudioPlan Plan)[] Highlights =
    [
        ("Moonstorm", "Spinning crescents and a lightning core", new(403, 11426, 403, 0, 403, CastMs: 1500, Palette: 1, Burst: 2)),
        ("Fault line", "Dash, slam and cast Fire Blast", new(1906, 0, 1906, 0, 8042, 2136, Palette: 2, Burst: 1, Shake: true)),
        ("Soul thread", "Fire instantly, then channel Drain Life", new(403, 0, 8092, 9081, 8092, 689, Palette: 3, Burst: 2)),
        ("Comet fall", "Leave a storm at the landing spot", new(13900, 116, 116, 0, 116, CastMs: 1500, Palette: 4, Fins: 2, Burst: 1, Linger: true, Core: 1, Satellite: 1)),
        ("Sunwell", "Heal an ally in a rising spiral of light", new(2050, 2812, 635, 0, 2060, CastMs: 1500, Palette: 5, Burst: 3)),
        ("Night bloom", "An instant strike with a second pulse", new(585, 0, 8921, 0, 8921, 2136, Palette: 6, Burst: 3)),
        ("Winter veil", "Wrap yourself in an ice barrier", new(324, 0, 116, 0, 11426, Palette: 4)),
        ("Wildfire", "Throw a blazing comet that bursts on hit", new(403, 133, 133, 6353, 14914, CastMs: 1000, Speed: 14, Burst: 1)),
    ];

    public static readonly Dictionary<string, (string Name, string Description, StudioPlan Plan)[]> ByClass = new()
    {
        ["Hunter"] =
        [
            ("Falcon's return", "A hooked flight into a frost snare", new(403, 0, 8056, 0, 5116, 8056, Palette: 4, Fins: 2, Lightning: false, Burst: 2, Core: 1, Path: SpellFlightPath.HookLeft)),
            ("Viper's crossing", "Venom weaves in, then drains life", new(403, 0, 2818, 0, 1978, 689, Palette: 3, Fins: 2, Satellite: 2, Core: 3, Lightning: false, Path: SpellFlightPath.Weave)),
            ("Sky snare", "Mark the ground, burst into Hurricane", new(13900, 0, 3600, 0, 2643, 16914, Palette: 3, Place: true, Burst: 3)),
            ("Starforge", "Fire a molten shot from above your shoulders", new(403, 0, 133, 133, 14914, Palette: 2, Burst: 1, Shake: true, Path: SpellFlightPath.ForgeAbove, Size: 1.9f)),
            ("Moonstring", "A giant bow draws back behind you", new(403, 0, 5176, 3044, 8921, Palette: 4, Burst: 3, Path: SpellFlightPath.BowAbove, Size: 1.9f)),
        ],
        ["Shaman"] =
        [
            ("Stormcarver", "Conjure a growing hammer and slam down", new(403, 0, 421, 0, 8042, Palette: 1, Burst: 1, Shake: true, Path: SpellFlightPath.Overhead)),
            ("Thunderhead", "Lob a storm, channel Hurricane", new(13900, 421, 421, 0, 8042, 16914, CastMs: 1000, Palette: 1, Fins: 6, Satellite: 2, Burst: 1, Path: SpellFlightPath.Lob)),
            ("Lava coil", "Spiral in, then unleash Fire Blast", new(403, 0, 8050, 0, 8050, 2136, Palette: 2, Core: 2, Fins: 2, Burst: 1, Path: SpellFlightPath.Corkscrew)),
            ("Spring tide", "A quick heal with a rising tide", new(2050, 1064, 331, 0, 1064, CastMs: 1000, Palette: 4, Burst: 3)),
        ],
        ["Warrior"] =
        [
            ("Iron resolve", "A Last Stand-style shell follows your armour", new(324,0,1680,0,17,Palette:2,Armour:true)),
            ("Worldsplitter", "Split the ground with a molten double axe", new(403, 0, 1680, 0, 6343, Palette: 2, Burst: 1, Shake: true, Path: SpellFlightPath.Overhead, Axe: true)),
            ("Thunder rush", "Charge into Thunder Clap and shock", new(1906, 0, 100, 0, 6343, 8042, Palette: 1, Burst: 1, Shake: true)),
            ("Iron cyclone", "Whirl through a charge, keep the slow", new(1906, 0, 1680, 0, 1680, Palette: 0, Burst: 3, HitSize: 1.4f)),
            ("Rift stomp", "Pick a spot to crack the ground", new(13900, 0, 6343, 0, 78, Palette: 2, Place: true, Burst: 1, HitSize: 1.4f, Shake: true)),
        ],
        ["Paladin"] =
        [
            ("Vow of dawn", "A golden hammer followed by shock", new(403, 24275, 24275, 24275, 853, 8042, CastMs: 1000, Palette: 5, Burst: 2)),
            ("Sunbreak", "Charge into a radiant floor smash", new(1906, 0, 20271, 0, 26573, Palette: 5, Burst: 1, Shake: true)),
            ("Sanctuary", "Wrap yourself in a golden ward", new(324, 0, 1022, 0, 1022, Palette: 5, HitSize: 1.4f)),
            ("Dawnbreaker", "Bring down a two-handed blade of light", new(403, 0, 20271, 0, 26573, Palette: 5, Burst: 1, Shake: true, Path: SpellFlightPath.Overhead, Blade: true)),
        ],
        ["Mage"] =
        [
            ("Rime spindle", "Wind gathers around you, then a single Frostbolt", new(403,116,116,116,116,CastMs:2500,Speed:14,Palette:4,Gather:StudioGather.Vortex)),
            ("Winter orrery", "Orbit a frozen star and release a frostbolt", new(403, 0, 116, 116, 120, Palette: 4, Burst: 2, Size: 1.9f, Path: SpellFlightPath.Orrery)),
            ("Frozen caldera", "Place a blast, then channel Blizzard", new(13900, 0, 122, 0, 10, 10, Palette: 4, Place: true, Burst: 1)),
            ("Star slalom", "Six stars weave into a Fire Blast", new(403, 585, 1449, 0, 1449, 2136, CastMs: 1000, Palette: 6, Fins: 6, Satellite: 1, Burst: 2, Path: SpellFlightPath.Weave)),
            ("Polar orbit", "Ice shards hook in from the right", new(403, 116, 116, 0, 120, 8056, CastMs: 1500, Palette: 4, Core: 1, Satellite: 2, Spin: -1, Path: SpellFlightPath.HookRight)),
        ],
        ["Warlock"] =
        [
            ("Hollow breath", "Pull shadows out of the ground, then channel Drain Life", new(585,686,686,0,8092,689,CastMs:1500,Palette:6,Gather:StudioGather.Shroud)),
            ("Eye of ruin", "Open a horned eye and cast a shadow bolt", new(403, 0, 686, 686, 8092, Palette: 7, Burst: 1, Size: 1.9f, Shake: true, Path: SpellFlightPath.Watcher)),
            ("Infernal breach", "Blast a spot and channel Rain of Fire", new(13900, 0, 348, 0, 6353, 5740, Palette: 2, Place: true, Burst: 1, Shake: true)),
            ("Soul auger", "A dark spiral feeds a draining beam", new(403, 0, 686, 0, 686, 689, Palette: 6, Core: 3, Burst: 3, Fins: 2, Path: SpellFlightPath.Corkscrew)),
            ("Falling cinder", "A high arc leaves a burning field", new(13900, 6353, 6353, 0, 348, CastMs: 1500, Palette: 2, Core: 2, Satellite: 2, Linger: true, Burst: 1, Path: SpellFlightPath.Lob)),
        ],
        ["Druid"] =
        [
            ("Wildheart", "Bloom a sun between branching antlers", new(403, 0, 5176, 5176, 8921, Palette: 3, Burst: 3, Size: 1.9f, Path: SpellFlightPath.Antlers)),
            ("Briar moon", "Crescents curl into an earth shock", new(403, 5176, 5176, 0, 8921, 8042, Palette: 3, Fins: 2, Lightning: false, Burst: 3, Path: SpellFlightPath.HookRight)),
            ("Pollen burst", "Instant healing in a swirl of sparks", new(2050, 0, 774, 0, 774, Palette: 3, Burst: 2)),
            ("Moonwell", "Place a circle of falling stars", new(13900, 0, 8921, 0, 8921, Palette: 6, Place: true, Linger: true, Burst: 3)),
        ],
        ["Priest"] =
        [
            ("Ascension", "Unfurl wings of light around a golden halo", new(403, 0, 585, 2812, 2060, Palette: 5, Burst: 3, Size: 1.4f, Path: SpellFlightPath.Wings)),
            ("Mind eclipse", "A shadow strike opens Mind Flay", new(585, 0, 8092, 0, 2944, 15407, Palette: 6, Burst: 2)),
            ("Halo", "A slow heal with a broad spiral", new(2050, 2060, 2060, 0, 2060, CastMs: 2500, Palette: 5, Burst: 3, HitSize: 1.4f)),
            ("Rose glass", "A rose-coloured personal shield", new(324, 0, 17, 0, 17, Palette: 7)),
        ],
        ["Rogue"] =
        [
            ("Midnight fan", "Spiral five shadow blades into a single hit", new(403, 0, 8676, 0, 2098, Palette: 6, Burst: 2, Path: SpellFlightPath.Knives)),
            ("Shadowstep", "Rush in with a dark ambush and slow", new(1906, 0, 8676, 0, 8676, Palette: 6, Burst: 2)),
            ("Serpent fang", "A green shard curves in from the left", new(403, 0, 2818, 0, 2818, Palette: 3, Core: 3, Satellite: 2, Fins: 2, Size: .7f, Lightning: false, Path: SpellFlightPath.HookLeft)),
            ("Cold snap", "Strike instantly, then Frost Shock", new(585, 0, 2098, 0, 408, 8056, Palette: 4, Burst: 2))
        ],
    };

    public static readonly string[] Themes = ByClass.Keys.ToArray();
    // One primary per tree. The bow is an alternate Marksmanship presentation. The five
    // sculpted set pieces (December 18) lead their trees and keep the earlier cast as an alternate.
    public sealed record Signature(string Class, string Spec, string Name, string Description, StudioPlan Plan, bool Alternate = false);
    private static Signature Reference(string theme, string spec, string name, bool alternate = false)
    {
        var s = ByClass[theme].Single(item => item.Name == name);
        return new(theme, spec, name, s.Description, s.Plan, alternate);
    }
    public static readonly Signature[] Signatures =
    [
        new("Hunter", "Beast Mastery", "Great eagle", "An eagle climbs, stoops and leaves a burst of feathers",
            new(403,0,5176,0,5116, Speed:5, Palette:5, Form:StudioForm.Eagle, Path:SpellFlightPath.Skyfall, Lightning:false, Burst:30, Size:1.4f, Reach:1.4f)),
        new("Hunter", "Beast Mastery", "Wind caller", "A hawk banks right and strikes with talons",
            new(403,0,5176,0,5116, Palette:5, Form:StudioForm.Firebird, Path:SpellFlightPath.HookRight, Pace:SpellFlightPace.Bell, Lightning:false, Burst:7, Scatter:.46f), true),
        Reference("Hunter", "Marksmanship", "Starforge"),
        Reference("Hunter", "Marksmanship", "Moonstring", true),
        new("Hunter", "Survival", "Jawtrap", "An iron trap springs from the ground and snaps shut",
            new(13900,0,3600,0,2643, Palette:2, Place:true, Burst:38, Shake:true)),
        new("Hunter", "Survival", "Briar trap", "A low skipping barb bursts into splinters",
            new(13900,0,3600,0,2643, Palette:3, Form:StudioForm.Thorn, Path:SpellFlightPath.Ricochet, Bend:65, Lightning:false, Burst:6, Size:.7f), true),
        new("Shaman", "Elemental", "Stormhenge", "Standing stones rise and lightning draws a star between them",
            new(585,421,421,0,8042, CastMs:1000, Palette:1, Gather:StudioGather.Shafts, Burst:44, Shake:true)),
        new("Shaman", "Elemental", "Cloud serpent", "A coiling serpent breaks into static",
            new(403,421,421,0,8042, CastMs:1000, Palette:1, Gather:StudioGather.Shafts, Form:StudioForm.Wyrm, Path:SpellFlightPath.Weave, Pace:SpellFlightPace.Accelerate, Burst:8, Wake:1.4f), true),
        Reference("Shaman", "Enhancement", "Stormcarver"),
        new("Shaman", "Restoration", "Wellspring", "Raise a carved totem that sends a geyser to an ally",
            new(2050,1064,331,0,1064, CastMs:1500, Palette:4, Gather:StudioGather.Totem, Burst:35, HitSize:1.4f)),
        new("Shaman", "Restoration", "Tide pool", "Blue petals lift through a quiet heal",
            new(2050,1064,331,0,1064, CastMs:1500, Palette:4, Gather:StudioGather.Halos, Burst:4, Intensity:.73f, Scatter:.4f, Reach:1.26f, Afterglow:1.3f), true),
        Reference("Warrior", "Arms", "Worldsplitter"),
        new("Warrior", "Fury", "Bloodhorn", "A burning bull charges the ground and gores upward",
            new(403,0,6673,0,78, Speed:5, Palette:2, Form:StudioForm.Aurochs, Path:SpellFlightPath.Gallop, Lightning:false, Burst:32, Shake:true)),
        new("Warrior", "Fury", "Red wake", "A rushing whirlwind ends in three red cuts",
            new(1906,0,1680,0,78, Palette:7, Burst:7, Reach:1.42f, Afterglow:.83f), true),
        new("Warrior", "Protection", "Bastion", "Charge in as a keep rises and a portcullis drops",
            new(1906,0,100,0,6343, Palette:1, Burst:33, Shake:true)),
        new("Warrior", "Protection", "Iron keep", "Charge into a rising ring of steel marks",
            new(1906,0,100,0,6343, Palette:0, Burst:5, Reach:1.18f, Scatter:.5f), true),
        new("Paladin", "Holy", "First light", "A cathedral of light opens into gold rings",
            new(2050,2812,635,0,2060, CastMs:1000, Palette:5, Gather:StudioGather.Cathedral, Burst:9, Scatter:.6f, Afterglow:1.1f)),
        new("Paladin", "Protection", "Signet", "A seal press stamps the ground and leaves its mark in wax",
            new(13900,0,20271,0,26573, Palette:5, Place:true, Burst:41, Shake:true)),
        new("Paladin", "Protection", "Oathwheel", "A spinning seal stamps the ground",
            new(13900,0,20271,0,26573, Palette:5, Form:StudioForm.Seal, Path:SpellFlightPath.Lob, Lightning:false, Burst:5, Bend:70, Reach:1.3f), true),
        Reference("Paladin", "Retribution", "Dawnbreaker"),
        new("Mage", "Arcane", "Grimoire", "A book opens beside you and sends three written sigils",
            new(403,585,1449,0,1449, CastMs:1500, Palette:6, Gather:StudioGather.Grimoire, Form:StudioForm.Glyph, Path:SpellFlightPath.Convergence, Lightning:false, Burst:5)),
        new("Mage", "Arcane", "Mirror script", "Three violet prisms write a single glyph",
            new(403,585,1449,0,1449, CastMs:1000, Palette:6, Gather:StudioGather.Infall, Form:StudioForm.Prism, Path:SpellFlightPath.Convergence, Size:.7f, Lightning:false, Burst:5, Halo:.56f), true),
        new("Mage", "Fire", "Ashwing", "A firebird circles back and scatters cinders",
            new(403,133,133,0,8050, CastMs:1000, Speed:5, Palette:2, Gather:StudioGather.Petals, Form:StudioForm.Firebird, Path:SpellFlightPath.Slingshot, Lightning:false, Burst:6, Afterglow:1.24f)),
        Reference("Mage", "Frost", "Winter orrery"),
        new("Warlock", "Affliction", "Widow", "A spider drops on its thread, bites and feeds Drain Life",
            new(585,0,686,0,686,689, Palette:6, Burst:39, Coil:true)),
        new("Warlock", "Affliction", "Silk hunger", "A green moth settles into Drain Life",
            new(403,0,686,0,686,689, Palette:3, Form:StudioForm.Moth, Path:SpellFlightPath.Weave, Pace:SpellFlightPace.Brake, Lightning:false, Trail:false, Intensity:.8f), true),
        Reference("Warlock", "Demonology", "Eye of ruin"),
        new("Warlock", "Destruction", "Hellgrasp", "A hand of burning rock breaks the ground and closes",
            new(13900,6353,6353,0,348, CastMs:1000, Palette:2, Gather:StudioGather.Shafts, Place:true, Burst:42, Shake:true)),
        new("Warlock", "Destruction", "Hell fissure", "A fork of fire dives and cracks the floor",
            new(13900,6353,6353,0,348, CastMs:1000, Speed:5, Palette:2, Gather:StudioGather.Shafts, Form:StudioForm.Fork, Path:SpellFlightPath.Skyfall, Burst:1, Shake:true), true),
        Reference("Druid", "Balance", "Wildheart"),
        new("Druid", "Feral Combat", "Pounce", "A great cat leaps the distance and two paws rake the target",
            new(403,0,5176,0,78, Palette:3, Form:StudioForm.Panther, Path:SpellFlightPath.Lob, Bend:60, Lightning:false, Burst:37, Shake:true)),
        new("Druid", "Feral Combat", "Briar claw", "A hidden thorn darts in with three cuts",
            new(403,0,5176,0,78, Palette:3, Form:StudioForm.Thorn, Path:SpellFlightPath.Predator, Burst:7, Lightning:false, Trail:false, Scatter:.35f), true),
        new("Druid", "Restoration", "Heartwood", "Saplings twine around an ally and bloom overhead",
            new(2050,5185,774,0,774, CastMs:1500, Palette:3, Gather:StudioGather.Blossom, Burst:34)),
        new("Druid", "Restoration", "Second spring", "A slow green bloom after an instant heal",
            new(2050,0,774,0,774, Palette:3, Burst:4, Reach:1.38f, Afterglow:1.5f, Intensity:.83f), true),
        new("Priest", "Discipline", "Evensong", "A censer swings once over an ally and light falls from its smoke",
            new(2050,2060,2060,0,2060, CastMs:1500, Palette:5, Gather:StudioGather.Mantle, Burst:43)),
        new("Priest", "Discipline", "Quiet vow", "A circle of inscriptions rises around an ally",
            new(2050,2060,2060,0,2060, CastMs:1500, Palette:5, Gather:StudioGather.Halos, Burst:5, Intensity:.68f, Scatter:.25f, Afterglow:1.33f), true),
        Reference("Priest", "Holy", "Ascension"),
        new("Priest", "Shadow", "Kraken", "Tentacles rise from black water, curl in and hold for Mind Flay",
            new(585,0,8092,0,2944,15407, Palette:6, Burst:40, Coil:true)),
        new("Priest", "Shadow", "Ink tide", "A dark serpent curls into Mind Flay",
            new(403,0,8092,0,2944,15407, Palette:6, Burst:11, Form:StudioForm.Wyrm, Path:SpellFlightPath.HookLeft, Pace:SpellFlightPace.Pounce, Lightning:false, Scatter:.4f), true),
        new("Rogue", "Assassination", "Hooded asp", "A cobra rears out of its coil and strikes",
            new(585,0,2818,0,1978, Palette:3, Burst:36, HitSize:1.4f)),
        new("Rogue", "Assassination", "Glass venom", "A fine green sliver breaks on contact",
            new(403,0,2818,0,1978, Speed:14, Palette:3, Form:StudioForm.Prism, Lightning:false, Size:.7f, Burst:6, Reach:.74f, Afterglow:.7f, Wake:.6f), true),
        new("Rogue", "Combat", "Snake eyes", "Two bone dice skip in, land on ones and pay out",
            new(403,0,8676,0,2098, Palette:5, Form:StudioForm.Dice, Path:SpellFlightPath.Ricochet, Lightning:false, Burst:31, Size:1.4f)),
        new("Rogue", "Combat", "Crosscut", "Three quick strokes at close range",
            new(585,0,2098,0,408, Palette:0, Burst:7, Scatter:.28f, Afterglow:.85f), true),
        Reference("Rogue", "Subtlety", "Midnight fan")
    ];
    public static readonly (string Name, string Description, StudioPlan Plan)[] Charges =
    [
        ("Cinder zenith", "Feed a plasma sun, then fire a white-hot ray", new(585,133,133,0,8050,
            CastMs:2500, Palette:2, Gather:StudioGather.Furnace, Burst:8, Shake:true, Reach:1.27f)),
        ("Winterglass", "Fold two crystal fans into a piercing lance", new(585,116,116,0,116,
            CastMs:2500, Palette:4, Gather:StudioGather.Lattice, Burst:6, Reach:1.26f, Afterglow:1.17f)),
        ("Night seam", "Close a violet rift and split its shadow", new(585,686,686,0,8092,
            CastMs:2500, Palette:6, Gather:StudioGather.Rift, Burst:11, Reach:1.42f, Afterglow:1.19f))
    ];
    public static readonly (string Name, string Description, StudioPlan Plan)[] Starters =
        [.. Highlights, .. ByClass.Values.SelectMany(s => s), .. Flights,
         .. Signatures.Where(s => !ByClass[s.Class].Any(b => b.Name == s.Name)).Select(s => (s.Name, s.Description, s.Plan)),
         .. StudioBooks.Shelves.Values.SelectMany(s => s), .. Charges, .. StudioVolleys.All, .. StudioArsenal.All];
    public static readonly uint[] GroundChannels = [10, 5740, 16914];

    public static readonly (string Name, Vector3 Main, Vector3 Light)[] Colours =
    [
        ("Original", new(.27f,.54f,1), new(.78f,.92f,1)),
        ("Storm", new(.16f,.41f,1), new(.37f,.94f,1)),
        ("Ember", new(1,.18f,.035f), new(1,.74f,.21f)),
        ("Venom", new(.1f,.88f,.35f), new(.79f,1,.29f)),
        ("Glacier", new(.04f,.67f,1), new(.74f,.97f,1)),
        ("Sun", new(1,.59f,.08f), new(1,.93f,.54f)),
        ("Dusk", new(.57f,.13f,1), new(1,.36f,.76f)),
        ("Rose", new(1,.07f,.21f), new(1,.65f,.57f))
    ];

    public static readonly uint[] FollowUps = [0, 8042, 2136, 8056, 689, 15407];
    // A session may come from a newer editor. Keep its full design editable even
    // when the guided controls cannot represent its choices.
    public static bool Supported(StudioPlan p) =>
        (!p.Armour || p.Ward) &&
        (!p.Coil || p.CanFollow && p.Channel) &&
        (p.Attack == StudioAttack.None || (p.Attack <= StudioAttack.Special
            ? p.Source == 585 && p.CastMs == 0 && p.After == 0 && p.Strands == 0 : p.Routed)) &&
        (p.AimRadius == 0 || p.Ground && !p.Place && p.AimDamage > 0) &&
        (p.Strands == 0 || p.Source == 585 && p.Strands is >= 2 and <= 4) &&
        (p.Infusion == 0 || p.Imbue && p.Infusion is 20 or 40 or 80 && p.CastMs == 0 && p.Palette <= 6) &&
        Starters.Any(s => s.Plan.Source == p.Source) &&
        (uint)p.Palette < Colours.Length && p.Core is >= 0 and <= 3 &&
        p.Satellite is >= 0 and <= 2 && (uint)p.Burst < LandingNames.Length && Enum.IsDefined(p.Form) && Enum.IsDefined(p.Gather) &&
        p.Fins is 0 or 2 or 4 or 6 && p.Spin is >= -1 and <= 2 &&
        p.CastMs is 0 or 1000 or 1500 or 2500 && (!(p.Dash || p.Ward) || p.CastMs == 0) &&
        p.Speed is 5 or 8 or 14 or 24 && Enum.IsDefined(p.Path) && p.Motion.Valid && (!p.Place || p.Ground) &&
        (!SpellMissileLaw.IsProjection(p.Path) || p.Flight != 0) &&
        !(p.Axe && p.Blade) &&
        (p.After == 0 || p.CanFollow && FollowUps.Contains(p.After) || p.Ground && !p.Linger && GroundChannels.Contains(p.After)) &&
        p.Size is .7f or 1 or 1.4f or 1.9f && p.HitSize is .7f or 1 or 1.4f or 1.9f &&
        p.Intensity is >= .25f and <= 1.75f && p.Halo is >= 0 and <= 2 &&
        p.Scatter is >= .1f and <= 2 && p.Orbit is >= .6f and <= 1.75f &&
        p.Wake is >= .4f and <= 1.8f && p.Reach is >= .5f and <= 1.9f &&
        p.Afterglow is >= .5f and <= 1.75f;

    public static readonly uint[] Featured = [403, 116, 133, 5176, 6353, 9081, 11426, 2812, 14914,
        8921, 8092, 8042, 16740, 122, 774, 2050, 2060, 635, 324, 17, 139, 348, 1906, 7269];

    // Match only art in the requested phase. A sound-only entry isn't a visual choice.
    public static bool HasArt(SpellVisualCatalog catalog, SpellInfo info, SpellStage? stage, out string key)
    {
        key = "";
        if (!catalog.TryGetStages(info.VisualId, out var stages)) return false;
        if (stage is null)
        {
            key = catalog.MissilePath(stages) ?? "";
            return key.Length > 0 && !key.EndsWith(@"\noname_area.m2", StringComparison.OrdinalIgnoreCase)
                && !key.Equals(SpellVisualCatalog.ErrorCube, StringComparison.OrdinalIgnoreCase);
        }
        var id = SpellVisualCatalog.KitFor(stages, stage.Value);
        if (!catalog.TryGetKit(id, out var kit) || kit.Effects.Count == 0 ||
            kit.Effects.Any(e => e.ModelPath.Length == 0 || e.ModelPath.Equals(SpellVisualCatalog.ErrorCube, StringComparison.OrdinalIgnoreCase)))
            return false;
        key = string.Join('|', kit.Effects.Select(e => $"{e.AttachmentId}/{e.ModelPath}"));
        return true;
    }

    public static IEnumerable<SpellInfo> Browse(SpellCatalog spells, SpellVisualCatalog visuals,
        SpellStage? stage, string query)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IEnumerable<SpellInfo> list = Featured.Where(id => spells.TryGet(id, out _))
            .Select(id => { spells.TryGet(id, out var s); return s; }).Concat(spells.Spells);
        foreach (var s in list)
        {
            if (string.IsNullOrWhiteSpace(s.Name) || s.VisualId == 0 ||
                !(s.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || s.Id.ToString() == query)) continue;
            if (HasArt(visuals, s, stage, out var key) && seen.Add(key)) yield return s;
        }
    }

    // Start on the real template so its targeting, movement and class restrictions survive.
    public static void ApplyRules(StudioPlan p, SpellRules rules, SpellRuleTables tables)
    {
        if (p.Source != rules.BaselineSpell || !Starters.Any(s => s.Plan.Source == p.Source))
            throw new ArgumentException("Unknown spell foundation.");
        if (p.Imbue)
        {
            if (!Supported(p)) throw new ArgumentException("Invalid infusion.");
            uint duration = tables.ExactRow("SpellDuration", 20000);
            if (duration == 0) throw new ArgumentException("20 second duration unavailable.");
            // Replace Lightning Shield's reactive trigger with one outgoing melee proc.
            // VMaNGOS HandleProcTriggerDamageAuraProc uses the aura amount as base damage.
            rules.Set("durationIndex", duration);
            rules.Set("castingTimeIndex", 1);
            rules.Set("procFlags", 0x04 | 0x10);
            rules.Set("procChance", 100);
            rules.Set("procCharges", 1);
            rules.Set("stackAmount", 1);
            rules.Set("effect1", 6);
            rules.Set("effectImplicitTargetA1", 1);
            rules.Set("effectImplicitTargetB1", 0);
            rules.Set("effectApplyAuraName1", 43);
            rules.Set("effectTriggerSpell1", 0);
            rules.Set("effectRealPointsPerLevel1", 0);
            rules.Set("effectItemType1", 0);
            rules.Set("spellFamilyName", 0);
            rules.Set("spellFamilyFlags", 0);
            rules.Set("manaCost", 0);
            rules.Set("manaCostPercentage", 0);
            rules.SetPoints(1, p.Infusion, p.Infusion);
            return;
        }
        if (!p.Dash && !p.Ward)
        {
            var cast = p.CastMs == 0 ? 1u : tables.ExactRow("SpellCastTimes", p.CastMs);
            if (cast == 0) throw new ArgumentException("Cast time unavailable.");
            rules.Set("castingTimeIndex", cast);
        }
        if (p.Projectile) rules.Set("speed", p.Speed);
        if (p.CanFollow && p.After != 0)
        {
            if (!FollowUps.Contains(p.After)) throw new ArgumentException("Unknown follow-up.");
            // Charge's third effect is a slow. Replace it, keeping the movement and hit.
            int e = p.Dash ? 3 : 2;
            rules.Set($"effect{e}", 64);
            rules.Set($"effectApplyAuraName{e}", 0);
            rules.Set($"effectImplicitTargetA{e}", 6);
            rules.Set($"effectImplicitTargetB{e}", 0);
            rules.Set($"effectTriggerSpell{e}", p.After);
        }
        if (!p.Ground) return;
        if (p.Place) rules.Set("speed", 0);
        rules.SetDeferred(!p.Place);
        rules.Set("rangeIndex", 4);
        if (p.AimRadius != 0)
        {
            uint row = tables.ExactRow("SpellRadius", p.AimRadius);
            if (row == 0 || p.AimDamage == 0 || p.Place) throw new ArgumentException("Unavailable aimed blast.");
            rules.Set("effectRadiusIndex1", row);
            rules.Set("effectRealPointsPerLevel1", 0);
            rules.SetPoints(1, p.AimDamage, p.AimDamage);
        }
        if (p.After != 0)
        {
            if (!GroundChannels.Contains(p.After) || p.Linger) throw new ArgumentException("Unknown ground channel.");
            // TRIGGER_MISSILE runs once on the caster and carries the picked destination.
            rules.Set("effect2", 32);
            rules.Set("effectImplicitTargetA2", 1);
            rules.Set("effectImplicitTargetB2", 0);
            rules.Set("effectTriggerSpell2", p.After);
            return;
        }
        if (!p.Linger) return;
        rules.Set("effect2", 27);
        rules.Set("effectApplyAuraName2", 3);
        rules.Set("effectImplicitTargetA2", 28);
        rules.Set("effectImplicitTargetB2", 0);
        rules.Set("effectRadiusIndex2", rules.GetInt("effectRadiusIndex1"));
        rules.Set("durationIndex", tables.ExactRow("SpellDuration", 6000));
        rules.Set("effectAmplitude2", 1000);
        rules.SetPoints(2, 5, 5);
    }
}
