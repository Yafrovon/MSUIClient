using MSUIClient.World.Units;

namespace MSUIClient.Engine.UI;

// Arsenal (December 19): weapon attacks, shots and casts with a subject of their own.
// Keep this initializer independent of SpellStudioLaw (it collects these recipes).
public static class StudioArsenal
{
    private const StudioAttack Slash = StudioAttack.Slash, Heavy = StudioAttack.Heavy, Special = StudioAttack.Special,
        Bow = StudioAttack.Bow, Gun = StudioAttack.Gun, Throw = StudioAttack.Throw;

    public static readonly Dictionary<string, (string Name, string Description, StudioPlan Plan)[]> Books = new()
    {
        ["Melee"] =
        [
            ("Reaver's arc", "One wide level cut parts a ring of steel", new(585,0,1680,0,78,Palette:0,Burst:52,Attack:Heavy,Shake:true)),
            ("Skyward cut", "A rising cut lifts dust and stones in a column", new(585,0,2098,0,78,Palette:1,Burst:53,Attack:Slash)),
            ("Thousand cuts", "Seven thrusts leave marks that flash together", new(585,0,2098,0,2098,Palette:0,Burst:54,Attack:Special)),
            ("Saltire", "Two cuts cross, hold and split", new(585,0,8676,0,8676,Palette:7,Burst:55,Attack:Slash)),
            ("Earthshaker", "An overhead chop tilts slabs out of the ground", new(585,0,6343,0,6343,Palette:2,Burst:56,Attack:Heavy,Shake:true)),
            ("Bulwark blow", "A plate of force lands and stars circle the head", new(585,0,20271,0,853,Palette:5,Burst:57,Attack:Special)),
            ("Steel tempest", "Full turns ring the target with cuts", new(585,0,1680,0,1680,Palette:0,Burst:58,Attack:Heavy)),
            ("Frostbrand", "A frozen cut sprouts icicles that break", new(585,0,2098,0,120,Palette:4,Burst:59,Attack:Slash)),
            ("Emberbrand", "A burning cut leaves a line that smoulders", new(585,0,2098,0,2136,Palette:2,Burst:60,Attack:Slash)),
            ("Stormbrand", "A chop wreathed in arcs closes a ring of sparks", new(585,0,6343,0,8042,Palette:1,Burst:61,Attack:Heavy,Shake:true)),
            ("Viper strike", "Two stabs drip into a bubbling pool", new(585,0,8676,0,2098,Palette:3,Burst:62,Attack:Special)),
            ("Sunder", "A heavy cut breaks plates of armour away", new(585,0,100,0,78,Palette:5,Burst:63,Attack:Heavy))
        ],
        ["Ranged"] =
        [
            ("Pinning shot", "A fast arrow stands quivering where it lands", new(403,0,8676,0,2098,Speed:24,Palette:0,Form:StudioForm.Arrow,Burst:64,Attack:Bow,Lightning:false,Size:1.4f,HitSize:1.4f)),
            ("Arrowstorm", "An arrow dives and eighteen more fall in a ring", new(403,0,8676,0,2643,Speed:14,Palette:5,Form:StudioForm.Arrow,Path:SpellFlightPath.Skyfall,Reach:1.36f,Burst:65,Attack:Bow,Lightning:false,Shake:true,Size:1.4f)),
            ("Ironbolt", "A heavy quarrel goes straight through", new(403,0,8676,0,78,Speed:24,Palette:1,Form:StudioForm.Quarrel,Reach:1.27f,Burst:66,Attack:Gun,Lightning:false,Size:1.4f)),
            ("Tracer round", "A tracer ends in a black burst of smoke", new(403,0,8676,0,2098,Speed:24,Palette:2,Form:StudioForm.Slug,Burst:67,Attack:Gun,Lightning:false,Size:1.4f)),
            ("Scattershot", "A cluster of shot peppers the ground", new(403,0,8676,0,2643,Speed:24,Palette:5,Form:StudioForm.Pellets,Reach:1.45f,Burst:68,Attack:Gun,Lightning:false,Size:1.4f)),
            ("Tomahawk", "A hatchet turns end over end and bites in", new(403,0,8676,0,78,Speed:14,Palette:2,Form:StudioForm.Tomahawk,Path:SpellFlightPath.Lob,Bend:60,Burst:69,Attack:Throw,Lightning:false,Size:1.4f,HitSize:1.4f)),
            ("Skewer", "A javelin vaults in and stands with its pennant flying", new(403,0,8676,0,6343,Speed:14,Palette:7,Form:StudioForm.Javelin,Path:SpellFlightPath.Vault,Reach:1.44f,Burst:70,Attack:Throw,Lightning:false,Shake:true)),
            ("Bola", "Whirling weights hook in and wind the target", new(403,0,8676,0,408,Speed:14,Palette:5,Form:StudioForm.Bola,Path:SpellFlightPath.HookRight,Reach:1.48f,Burst:71,Attack:Throw,Lightning:false,Size:1.4f)),
            ("Grenadier", "A fused bomb lobs in and goes up in a black mushroom", new(403,0,8676,0,2136,Speed:8,Palette:2,Form:StudioForm.Bomb,Path:SpellFlightPath.Lob,Burst:72,Attack:Throw,Lightning:false,Shake:true,Size:1.4f)),
            ("Retiarius", "A weighted net spins open and is pegged down", new(403,0,8676,0,408,Speed:14,Palette:5,Form:StudioForm.Net,Path:SpellFlightPath.Lob,Burst:73,Attack:Throw,Lightning:false,Size:1.4f)),
            ("Windcut Kunai", "Throw a kunai through a bow wave that closes into a fading seam",
                new(403,116,8676,0,2098,CastMs:1000,Speed:14,Palette:4,Form:StudioForm.Kunai,Gather:StudioGather.Hone,
                    Burst:92,Attack:Throw,Lightning:false)
                    { SoloLanding = true })
        ],
        ["Casts"] =
        [
            ("Snowbound", "A snow cloud, drifting flakes, creeping frost and icicles", new(585,116,116,0,120,CastMs:1500,Palette:4,Gather:StudioGather.Vortex,Burst:74)),
            ("Rainmaker", "Healing rain, then the cloud parts and a rainbow stands", new(2050,1064,331,0,1064,CastMs:1500,Palette:4,Burst:75)),
            ("Sirocco", "A wall of dust, whipping sand and a dust devil", new(585,0,5176,0,1680,Palette:5,Burst:76)),
            ("Starfall", "A patch of night sky sends down seven meteors", new(13900,0,8921,0,8921,Palette:6,Place:true,Burst:77,Shake:true)),
            ("Twister", "A swaying funnel carries planks and clods around the target", new(585,421,421,0,8042,CastMs:1000,Palette:1,Gather:StudioGather.Vortex,Burst:78,Shake:true)),
            ("Eruption", "A cone of rock rises and throws lava under an ash cloud", new(13900,6353,6353,0,348,CastMs:1500,Palette:2,Gather:StudioGather.Shafts,Place:true,Burst:79,Shake:true)),
            ("Borealis", "Curtains of light ripple over an ally", new(2050,2060,2060,0,2060,CastMs:1500,Palette:3,Gather:StudioGather.Mantle,Burst:80)),
            ("Breaker", "A wave rears, rolls over the target and washes out", new(585,116,116,0,120,CastMs:1000,Palette:4,Gather:StudioGather.Undertow,Burst:81,Shake:true)),
            ("Locust years", "A swarm darts in a cloud around the target", new(585,0,2818,0,1978,Palette:3,Burst:82)),
            ("Last grain", "Sand runs through a great hourglass and the moment holds", new(585,1449,1449,0,1449,CastMs:1500,Palette:5,Gather:StudioGather.Clock,Burst:83)),
            ("Constellation", "Stars kindle, lines join them and the figure strikes", new(585,0,1449,0,1449,Palette:6,Burst:84)),
            ("Ossuary", "Ribs of bone rise from the ground and close", new(13900,686,686,0,686,CastMs:1500,Palette:3,Gather:StudioGather.Shroud,Place:true,Burst:85,Shake:true)),
            ("Three fates", "Three cards fall, turn face up and burn", new(585,0,8092,0,8092,Palette:6,Burst:86)),
            ("Crescendo", "Notes climb the staves and burst higher each time", new(585,0,2812,0,2812,Palette:7,Burst:87)),
            ("Grindworks", "Three bronze gears mesh around a chosen spot", new(13900,0,3600,0,2643,Palette:5,Place:true,Burst:88)),
            ("Fairy ring", "Mushrooms spring up around an ally and shed spores", new(2050,5185,774,0,774,CastMs:1500,Palette:3,Gather:StudioGather.Blossom,Burst:89)),
            ("Dead weight", "An anchor falls on its chain and throws water", new(585,0,116,0,6343,Palette:4,Burst:90,Shake:true)),
            ("Murder of crows", "Crows wheel down, strike and scatter feathers", new(585,0,686,0,686,Palette:6,Burst:91))
        ]
    };
    public static readonly string[] Names = Books.Keys.ToArray();
    public static readonly (string Name, string Description, StudioPlan Plan)[] All = Books.Values.SelectMany(b => b).ToArray();
}
