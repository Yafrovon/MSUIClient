using System.Numerics;
using MSUIClient.Creator.Spells;
using MSUIClient.Formats;
using MSUIClient.World.Units;

namespace MSUIClient.Engine.UI;

// A short recipe for the guided editor. The normal workshop design is always the export authority.
public sealed record StudioPlan(
    uint Source, uint Charge, uint Release, uint Flight, uint Hit, uint After = 0,
    int CastMs = 0, int Speed = 8, int Palette = 0, int Fins = 4, int Spin = 1,
    bool Lightning = true, bool Trail = true, int Burst = 0, float Size = 1,
    float HitSize = 1, bool Shake = false, bool Linger = false, int Core = 0, int Satellite = 0,
    float Intensity = 1, float Halo = 1, float Reach = 1, float Wake = 1, float Orbit = 1,
    float Afterglow = 1, float Scatter = 1, SpellFlightPath Path = 0, bool Place = false, bool Blade = false,
    bool Axe = false, SpellFlightPace Pace = SpellFlightPace.Auto, int Bend = 100, int Strength = 100)
{
    public FlightTuning Motion => new(Pace, Bend, Strength);
    public bool Projectile => Source == 403 || Ground && !Place;
    public bool CustomFlight => Projectile && Flight == 0;
    public bool Swing => CustomFlight && SpellMissileLaw.IsSwing(Path);
    public bool Knives => CustomFlight && Path == SpellFlightPath.Knives;
    public bool Orb => CustomFlight && !Swing && !Knives;
    public bool Projected => Projectile && Flight != 0 && SpellMissileLaw.IsProjection(Path);
    public bool Bow => Projected && SpellMissileLaw.IsBow(Path);
    public bool Ground => Source == 13900;
    public bool Dash => Source == 1906;
    public bool Ward => Source == 324;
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
        (SpellFlightPath.Ricochet, "Ricochet", "Skip twice over the ground. Only the last contact hits.")
    ];

    public static readonly (string Name, string Description, StudioPlan Plan)[] Flights =
    [
        ("Storm stitch", "Zigzag through four lightning turns", new(403, 0, 403, 0, 8042, Speed: 5, Palette: 1, Fins: 2, Burst: 2, Path: SpellFlightPath.Zigzag, Size: .7f)),
        ("Skyfall", "A molten comet climbs and dives", new(403, 0, 133, 0, 14914, Speed: 5, Palette: 2, Fins: 6, Core: 2, Satellite: 2, Lightning: false, Burst: 1, Shake: true, Path: SpellFlightPath.Skyfall)),
        ("Sun sling", "Whip a ring of stars around yourself", new(403, 0, 2812, 0, 2812, Speed: 5, Palette: 5, Fins: 4, Satellite: 1, Spin: 2, Lightning: false, Burst: 3, Path: SpellFlightPath.Slingshot, Size: .7f)),
        ("Night stalker", "Glide wide, hang in the air and strike", new(403, 0, 686, 0, 8092, Speed: 5, Palette: 7, Core: 3, Fins: 2, Spin: -1, Burst: 2, Path: SpellFlightPath.Predator)),
        ("Triune frost", "Three icy stars twist into a single hit", new(403, 0, 116, 0, 116, Speed: 5, Palette: 4, Core: 1, Fins: 2, Satellite: 2, Lightning: false, Burst: 3, Path: SpellFlightPath.Convergence)),
        ("Skipping spark", "Bounce twice and crack the floor", new(403, 0, 421, 0, 8042, Speed: 5, Palette: 3, Core: 2, Fins: 0, Burst: 1, Path: SpellFlightPath.Ricochet, Size: .7f))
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
            ("Winter orrery", "Orbit a frozen star and release a frostbolt", new(403, 0, 116, 116, 120, Palette: 4, Burst: 2, Size: 1.9f, Path: SpellFlightPath.Orrery)),
            ("Frozen caldera", "Place a blast, then channel Blizzard", new(13900, 0, 122, 0, 10, 10, Palette: 4, Place: true, Burst: 1)),
            ("Star slalom", "Six stars weave into a Fire Blast", new(403, 585, 1449, 0, 1449, 2136, CastMs: 1000, Palette: 6, Fins: 6, Satellite: 1, Burst: 2, Path: SpellFlightPath.Weave)),
            ("Polar orbit", "Ice shards hook in from the right", new(403, 116, 116, 0, 120, 8056, CastMs: 1500, Palette: 4, Core: 1, Satellite: 2, Spin: -1, Path: SpellFlightPath.HookRight)),
        ],
        ["Warlock"] =
        [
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
    public static readonly (string Name, string Description, StudioPlan Plan)[] Starters =
        [.. Highlights, .. ByClass.Values.SelectMany(s => s), .. Flights];
    // Reference the class recipes directly so edits also reach the quick picker.
    public static readonly (string Name, string Description, StudioPlan Plan)[] Signatures =
        Themes.Select(theme => ByClass[theme].First(s =>
            s.Plan.Projected && !s.Plan.Bow || s.Plan.Swing || s.Plan.Knives)).ToArray();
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
        Starters.Any(s => s.Plan.Source == p.Source) &&
        (uint)p.Palette < Colours.Length && p.Core is >= 0 and <= 3 &&
        p.Satellite is >= 0 and <= 2 && p.Burst is >= 0 and <= 3 &&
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
