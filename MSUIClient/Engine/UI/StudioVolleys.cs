using MSUIClient.World.Units;
using static MSUIClient.Engine.UI.StudioGather;
using static MSUIClient.Engine.UI.StudioForm;
using static MSUIClient.World.Units.SpellFlightPath;

namespace MSUIClient.Engine.UI;

// Each row describes one cast. Radius zero follows a unit, positive radii use
// the deferred ground template and share a single damage event across all trails.
public static class StudioVolleys
{
    private static (string Name, string Description, StudioPlan Plan) Cast(string name, string story,
        StudioGather gather, StudioForm form, SpellFlightPath route, int palette, int impact,
        int radius, int wind, int speed)
    {
        uint art = palette switch { 2 => 133, 3 => 5176, 4 => 116, 5 => 585, 6 => 686, 7 => 133, _ => 403 };
        uint hit = palette switch { 2 or 7 => 8050, 3 => 5176, 4 => 116, 5 => 585, 6 => 8092, _ => 8042 };
        bool heavy = SpellMissileLaw.Raised(route);
        string aim = radius == 0 ? "Unit" : $"Ground · {radius} yd";
        return (name, $"{aim} · {story}", new StudioPlan(radius == 0 ? 403u : 13900u, art, art, 0, hit,
            CastMs: wind, Speed: speed, Palette: palette, Lightning: false, Burst: impact,
            Size: heavy ? 1.4f : 1, HitSize: radius == 8 ? 1.4f : 1, Shake: heavy && wind == 2500,
            Wake: route == Choir ? 1.65f : 1, Reach: radius == 8 ? 1.31f :
                impact is 101 or 105 or 111 or 115 or 116 ? 1.49f :
                impact is 94 or 103 or 106 or 110 or 112 or 113 or 114 ? 1.28f : 1, Gather: gather,
            Form: form, Path: route, AimRadius: radius)
            { SoloLanding = impact is 101 or 105 or 107 or 110 or 111 or 115 or 116 });
    }

    public static readonly Dictionary<string,(string Name, string Description, StudioPlan Plan)[]> Books = new()
    {
        ["The radiant host"] =
        [
            Cast("Sixfold dawn", "Six beams unfurl above the hands and dive together", Palms, Needle, Choir, 5, 26, 0, 1500, 8),
            Cast("Sun bearer", "Lift a whole sun and pitch it down", Furnace, Sun, Hurl, 5, 8, 3, 2500, 8),
            Cast("Choir invisible", "A high peal of falling bells", Shafts, Bell, Cascade, 5, 28, 0, 1500, 8),
            Cast("Winged writ", "Twin quills cross in a shower of plumes", Pinions, Quill, Scissors, 5, 30, 0, 1000, 8),
            Cast("Crown of noon", "Toss a burning crown of petals", Blossom, Lotus, Vault, 2, 98, 5, 1500, 8),
            Cast("Pilgrim stars", "Four lights race each other to the mark", Mantle, Comet, Salvo, 5, 22, 8, 1500, 8),
            Cast("Heliograph", "A sun seal banks across the sky", Clock, Seal, Wheel, 5, 10, 0, 1000, 14),
        ],
        ["Heart of the kiln"] =
        [
            Cast("Crucible", "Assemble a molten boulder and throw it", Forge, Meteor, Vault, 2, 25, 5, 2500, 8),
            Cast("Coal dragon", "Send a serpent along the floor", Furnace, Wyrm, Surf, 2, 21, 0, 1500, 8),
            Cast("Iron rainfall", "Drop five white hot splinters", Shafts, Prism, Cascade, 2, 1, 8, 1500, 8),
            Cast("Firewheel", "Throw a saw through a tight rising loop", Clock, Chakram, Wheel, 2, 103, 0, 1000, 8),
            Cast("Blasting cap", "Tuck a live charge inside a crystal cage", Palms, Cage, Slingshot, 2, 26, 3, 1500, 8),
            Cast("Twin pyres", "Two firebirds swoop around the flanks", StudioGather.Wings, Firebird, Pincer, 2, 14, 0, 2500, 8),
            Cast("Ash orchard", "A fiery swarm splits into bright buds", Swarm, Lotus, Braid, 2, 24, 0, 1500, 8),
        ],
        ["The frozen sea"] =
        [
            Cast("Shelf break", "Hurl a whole curling breaker", Undertow, Tide, Hurl, 4, 19, 0, 2500, 8),
            Cast("Whiteout", "Ice needles flare wide and slam into the floor", Mantle, Needle, Choir, 4, 117, 5, 1500, 8),
            Cast("Diamond dust", "Orbit once before driving a jewel home", Lattice, Cage, Slingshot, 4, 113, 0, 1000, 8),
            Cast("Glacial erratic", "A frost boulder skips along the ground", Forge, Meteor, Ricochet, 4, 25, 3, 1500, 8),
            Cast("Mirror skates", "Scythes crisscross the ice", Palms, Scythe, Scissors, 4, 112, 0, 1000, 8),
            Cast("Snow geese", "A flock turns and sheds its feathers", Pinions, Firebird, Cascade, 4, 30, 8, 2500, 8),
            Cast("Last thaw", "A lonely comet melts into rising rain", Infall, Comet, Predator, 4, 111, 0, 1500, 14),
        ],
        ["Thunderheads"] =
        [
            Cast("Forked canopy", "Storm branches unfold like a fan", Palms, Fork, Choir, 1, 12, 0, 1500, 8),
            Cast("Cloud hammer", "Drop a thunderhead from directly above", Forge, Meteor, Skyfall, 1, 110, 5, 1500, 8),
            Cast("Storm sirens", "Two bells close in and call down lightning", Vortex, Bell, Pincer, 1, 12, 0, 1000, 8),
            Cast("Arc welder", "A charge trapped in a thrown cage", Lattice, Cage, Hurl, 1, 25, 3, 2500, 14),
            Cast("Copper coil", "Three serpents entwine", StudioGather.Wings, Wyrm, Braid, 1, 20, 0, 1500, 8),
            Cast("Downburst", "Four storm fronts meet at ground level", Undertow, Tide, Salvo, 1, 14, 8, 1500, 8),
            Cast("Storm kite", "A single feather turns on a gust", Vortex, Quill, Wheel, 1, 114, 0, 1000, 14),
        ],
        ["Garden of teeth"] =
        [
            Cast("Briar vault", "Throw a closed bud that sprouts a grove", Blossom, Lotus, Vault, 3, 24, 5, 2500, 8),
            Cast("Leafcutter", "A spinning saw snakes through the grass", Petals, Chakram, Surf, 3, 103, 0, 1000, 14),
            Cast("Wild pollinators", "Six moths emerge from a constellation", Swarm, Moth, Choir, 3, 106, 0, 1500, 8),
            Cast("Needle hedge", "Whip thorns sideways into a closing trap", Palms, Thorn, Pincer, 3, 119, 3, 1000, 8),
            Cast("Sap lantern", "A suspended seedpod swings into bloom", Infall, Lantern, Slingshot, 3, 22, 0, 1500, 8),
            Cast("Root torrent", "Green spines rain down on the mark", Mantle, Thorn, Cascade, 3, 25, 8, 1500, 8),
            Cast("Adder nest", "A staggered brood of striking snakes", Rift, Wyrm, Salvo, 3, 15, 0, 1500, 8),
        ],
        ["The moon court"] =
        [
            Cast("Waning crescent", "Pitch a pale sickle from overhead", Clock, Scythe, Hurl, 4, 16, 0, 1500, 8),
            Cast("Night migration", "A lunar flock spirals into the ground", StudioGather.Wings, Moth, Braid, 6, 22, 8, 1500, 8),
            Cast("Foxfire lamps", "Two lamps cross and sink beneath the surface", Swarm, Lantern, Scissors, 4, 29, 0, 1500, 8),
            Cast("Blue hour", "A crystal moon falls into ripples", Lattice, Sun, Vault, 1, 23, 5, 2500, 8),
            Cast("Silver script", "Write an arc with a moonlit quill", Mantle, Quill, HookLeft, 4, 105, 0, 1000, 14),
            Cast("Occultation", "Drop a midnight seal onto a tiny mark", Rift, Seal, Skyfall, 6, 27, 3, 1500, 8),
            Cast("Lunar tide", "A wave rises and curls over itself", Undertow, Tide, Wheel, 4, 101, 0, 1500, 8),
        ],
        ["The clockmaker"] =
        [
            Cast("Escapement", "A spinning gear skips three spans", Clock, Chakram, Ricochet, 5, 25, 0, 1000, 8),
            Cast("Strike twelve", "Hurl a massive bronze bell", Forge, Bell, Hurl, 5, 115, 5, 2500, 8),
            Cast("Minute hands", "Opposing needles sweep past one another", Clock, Needle, Scissors, 5, 115, 0, 1000, 14),
            Cast("The escapist", "A gilded cage vaults into a lock", Shafts, Cage, Vault, 5, 27, 3, 1500, 8),
            Cast("Counterweight", "Two suspended stones swing out and crush", Infall, Meteor, Pincer, 5, 94, 0, 1500, 8),
            Cast("Sundial", "Throw a fan of small golden clocks", Clock, Seal, Choir, 5, 10, 8, 2500, 8),
            Cast("Timekeeper", "A lamp hesitates and snaps shut", Palms, Lantern, Predator, 5, 27, 0, 1000, 8),
        ],
        ["Red procession"] =
        [
            Cast("Festival night", "Release six lanterns into a firework", Mantle, Lantern, Choir, 7, 26, 8, 2500, 8),
            Cast("Silk dancer", "A red moth winds around the caster", Petals, Moth, Slingshot, 7, 106, 0, 1000, 8),
            Cast("Rose window", "A stained glass flower hangs then dives", Cathedral, Lotus, Vault, 7, 113, 0, 1500, 8),
            Cast("Drum roll", "Four beats meet in a single shockwave", Palms, Bell, Salvo, 7, 116, 5, 1500, 8),
            Cast("Scarlet flock", "Three birds braid their glowing tails", StudioGather.Wings, Firebird, Braid, 7, 22, 0, 1500, 8),
            Cast("Pinwheel", "A saw launches high and drives into the mark", Furnace, Chakram, Hurl, 7, 8, 3, 1500, 14),
            Cast("Ribbon dance", "Twin comets trade places twice", Swarm, Comet, Scissors, 7, 14, 0, 1000, 8),
        ],
        ["Abyssal glass"] =
        [
            Cast("Event horizon", "Throw a captive black sun", Rift, Umbra, Vault, 6, 16, 3, 2500, 8),
            Cast("Mirror trap", "Glass needles close from both sides", Lattice, Prism, Pincer, 6, 27, 0, 1000, 14),
            Cast("Deep current", "A low wave drags shadow across the floor", Shroud, Tide, Surf, 6, 29, 5, 1500, 8),
            Cast("Grave lights", "Four small lanterns race into a void", Swarm, Lantern, Salvo, 6, 11, 0, 1500, 8),
            Cast("Shattered oath", "A rain of broken seals", Shroud, Seal, Cascade, 6, 15, 8, 2500, 8),
            Cast("Hollow fang", "A sickle hooks round the far side", Rift, Scythe, HookRight, 6, 21, 0, 1000, 8),
            Cast("Ink feather", "A black quill coils forward", Pinions, Quill, Corkscrew, 6, 25, 0, 1500, 8),
        ],
        ["River spirits"] =
        [
            Cast("Kingfisher", "A blue bird dives from a high crest", Undertow, Firebird, Skyfall, 1, 101, 0, 1500, 8),
            Cast("White rapids", "Twin waves close over a whirlpool", Vortex, Tide, Pincer, 4, 29, 8, 1500, 8),
            Cast("Drifting shrine", "A floating lamp is lifted and tossed", Mantle, Lantern, Vault, 4, 107, 0, 2500, 8),
            Cast("Pearl diver", "A glint skips across the surface", Infall, Cage, Ricochet, 4, 26, 3, 1000, 8),
            Cast("Spindrift", "Six feathers peel off above the water", StudioGather.Wings, Quill, Choir, 4, 14, 0, 1500, 8),
            Cast("Water lilies", "A volley of lotus blossoms hits the pool", Blossom, Lotus, Salvo, 4, 24, 5, 1500, 8),
            Cast("Rain snake", "One twisting serpent hooks upstream", Swarm, Wyrm, HookLeft, 1, 8, 0, 1000, 14),
        ],
        ["Sky hunters"] =
        [
            Cast("Falcon stoop", "A great bird springs from overhead", StudioGather.Wings, Firebird, Hurl, 5, 114, 3, 1500, 14),
            Cast("Hornet cloud", "A staggered volley of thorns", Swarm, Thorn, Salvo, 5, 21, 0, 1000, 8),
            Cast("Kestrel", "A feather hangs in the air before diving", Pinions, Quill, Predator, 7, 114, 0, 1500, 8),
            Cast("Glass talons", "A fan of hooked blades crashes down", Lattice, Scythe, Choir, 4, 19, 5, 1500, 8),
            Cast("Star net", "Three cages spiral together and close", Clock, Cage, Braid, 1, 15, 0, 1500, 8),
            Cast("Falling pennants", "A flight of flaming feathers rains down", Furnace, Quill, Cascade, 2, 22, 8, 2500, 8),
            Cast("Crossbow wind", "Barbs trade sides and snap together", Shafts, Thorn, Scissors, 3, 119, 0, 1000, 14),
        ],
        ["Last light"] =
        [
            Cast("Red giant", "A scarlet sun pauses at the top of its arc", Blossom, Sun, Vault, 7, 26, 5, 2500, 8),
            Cast("Cindersong", "A bell rides a sideways loop", Furnace, Bell, Wheel, 2, 116, 0, 1500, 8),
            Cast("Ghost orchard", "Violet flowers fall into a grove", Petals, Lotus, Cascade, 6, 24, 8, 1500, 8),
            Cast("Hunting stars", "A pair of falling stars close in low", Mantle, Comet, Pincer, 1, 105, 0, 1000, 8),
            Cast("Fault crystal", "A great shard drops like a guillotine", Forge, Prism, Hurl, 7, 25, 3, 1500, 14),
            Cast("Sunset fleet", "Four spinning discs cut a low procession", Clock, Chakram, Salvo, 2, 10, 0, 1500, 8),
            Cast("Celestial return", "Six stars rise into a crown and burst", Vortex, Comet, Choir, 5, 26, 0, 2500, 8),
        ],
    };
    public static readonly string[] Names = Books.Keys.ToArray();
    public static readonly (string Name, string Description, StudioPlan Plan)[] All = Books.Values.SelectMany(b => b).ToArray();
}
