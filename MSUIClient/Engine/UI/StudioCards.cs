using MSUIClient.World.Units;

namespace MSUIClient.Engine.UI;

// Card Master (December 20): an invented class in three specs. Sharp throws cards, Arcana turns
// fate cards whose pictures step out into the world, Gambit plays tricks and wagers.
// Visuals on ordinary rules: one hit, one heal or a ward. Keep this initializer independent of
// SpellStudioLaw (it collects these recipes).
public static class StudioCards
{
    private const StudioForm Card = StudioForm.Card;
    private const StudioGather Deal = StudioGather.Deal, Arcana = StudioGather.Arcana;
    private const StudioAttack Throw = StudioAttack.Throw;

    // Core picks the face of a thrown card: 0 spade, 1 diamond, 2 court card, 3 joker.
    public static readonly Dictionary<string, (string Name, string Description, StudioPlan Plan)[]> Books = new()
    {
        ["Sharp"] =
        [
            ("Ace of blades", "One flicked card cuts clean through, stands quivering and folds in on itself",
                new(403,0,8676,0,2098,Speed:24,Palette:7,Form:Card,Burst:121,Attack:Throw,Lightning:false) { SoloLanding = true }),
            ("Five of a kind", "Fan the deck, then five cards arc in and plant a gilt star",
                new(403,1449,8676,0,2098,CastMs:1000,Speed:14,Palette:7,Gather:Deal,Form:Card,Core:1,Path:SpellFlightPath.Cascade,
                    Burst:122,Lightning:false) { SoloLanding = true }),
            ("Cut the deck", "Dash through, leaving cards hanging on the line that cut inward in turn",
                new(1906,0,8676,0,8676,Palette:7,Burst:123,Shake:true) { SoloLanding = true }),
            ("Riffle shot", "Four cards leave the hand in a rattle, strike in a column and burst one after another",
                new(403,0,8676,0,2098,Speed:14,Palette:7,Form:Card,Core:1,Path:SpellFlightPath.Salvo,Burst:124,Attack:Throw,
                    Lightning:false) { SoloLanding = true }),
            ("Kingmaker", "Raise a giant court card overhead and drop it edge first",
                new(403,1449,8676,0,6343,CastMs:1500,Speed:8,Palette:7,Gather:Deal,Form:Card,Core:2,Path:SpellFlightPath.Vault,
                    Burst:125,Lightning:false,Size:1.4f,Shake:true) { SoloLanding = true })
        ],
        ["Arcana"] =
        [
            ("The Tower", "A trump lands face up and a tower climbs out of its picture to be struck down",
                new(13900,1449,1449,0,8092,CastMs:1500,Palette:6,Gather:Arcana,Place:true,Burst:126,Shake:true) { SoloLanding = true }),
            ("The Star", "A star lifts out of its card over an ally and sheds light",
                new(2050,2060,2060,0,2060,CastMs:1500,Palette:6,Gather:Arcana,Burst:127) { SoloLanding = true }),
            ("Wheel of fortune", "Twelve cards wheel round the target, slow under a pointer and pay out",
                new(585,1449,1449,0,1449,CastMs:1000,Palette:6,Gather:Deal,Burst:128) { SoloLanding = true }),
            ("The Reaper", "A scythe swings out of a dark card in one full reap",
                new(585,0,8092,0,8092,Palette:6,Burst:129,Shake:true) { SoloLanding = true }),
            ("Last trump", "Every trump climbs around you, then one colossal card turns in a column of light",
                new(585,1449,1449,0,2812,CastMs:2500,Palette:6,Gather:Arcana,Burst:130,Shake:true) { SoloLanding = true })
        ],
        ["Gambit"] =
        [
            ("House of cards", "A two-storey house of cards builds round the target, comes down and burns away",
                new(13900,0,3600,0,2643,Palette:3,Place:true,Burst:131) { SoloLanding = true }),
            ("Joker's wild", "A joker zigzags in and springs a two-faced jester on a coil",
                new(403,0,8676,0,1449,Speed:8,Palette:3,Form:Card,Core:3,Path:SpellFlightPath.Zigzag,Burst:132,Lightning:false)
                    { SoloLanding = true }),
            ("Hole cards", "Five cards turn around you as a ward",
                new(324,0,17,0,17,Palette:3) { WardArt = StudioWard.Hand }),
            ("All in", "Lob a chip and a whole stack slams down, then rolls away on its edges",
                new(13900,1449,1449,0,2643,CastMs:1500,Speed:8,Palette:3,Gather:Deal,Form:StudioForm.Chip,Path:SpellFlightPath.Lob,
                    AimRadius:5,Burst:133,Lightning:false,Shake:true) { SoloLanding = true }),
            ("Waterfall", "A deck pours down in a ribbon, heaps at the feet and bursts into burning scraps",
                new(585,0,1449,0,1449,Palette:3,Burst:134) { SoloLanding = true })
        ]
    };
    public static readonly string[] Names = Books.Keys.ToArray();
    public static readonly (string Name, string Description, StudioPlan Plan)[] All = Books.Values.SelectMany(b => b).ToArray();
}
