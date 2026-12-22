using System.Text.RegularExpressions;
using System.Text.Json.Nodes;
using MSUIClient.World.Units;

namespace MSUIClient.Engine.UI;

// Search can run on every transcript revision. No editor state, I/O or model.
public static class StudioVoiceLaw
{
    public sealed record Entry(string Name, string Description, string? Book, string? Fe8,
        string? Class, string? Spec, string Delivery, string Cues, StudioPlan Plan);

    private static readonly Dictionary<string,string> Aliases = new()
    {
        ["Dawnbreaker"] = "sword greatsword longsword blade swordplay",
        ["Stormcarver"] = "hammer maul mallet",
        ["Worldsplitter"] = "axe greataxe battleaxe",
        ["Mending rain"] = "rain reverse upward upwelling raindrops droplets ground floor water healing",
        ["Infuse"] = "imbue charge enchant equipped weapon glowing shell exoskeleton unsheathe melee",
        ["Iron resolve"] = "last stand warrior entire whole body contour armor armour shell exoskeleton shield plate",
        ["Rime spindle"] = "swirling vortex wind normal frostbolt missile",
        ["Hollow breath"] = "shadow shroud channel drain life",
        ["Cinder zenith"] = "fire flame flames swirl swirling plasma globe ball overhead sun furnace kiln laser",
        ["Winterglass"] = "ice icy frost crystal shards fan fans lattice lance prism",
        ["Night seam"] = "purple shadow dark rift dimensional tear void obsidian split",
        ["Storm stitch"] = "wisp willow wisps zigzag",
        ["Triune frost"] = "three converging icy shards",
        ["Midnight fan"] = "knives daggers",
        ["Moonstring"] = "bow moonbow arrow",
        ["Starforge"] = "gun rifle cannon",
        ["Gleipnir"] = "chains bind restrain shackles",
        ["Excalibur"] = "tornado twister whirlwind vortex funnel",
        ["Ivaldi"] = "sun gate cathedral holy rays",
        ["Fimbulvetr"] = "ice frost blizzard crown",
        ["Fenrir"] = "wolf teeth jaw bite",
        ["Totality"] = "black sun eclipse",
        ["Snake eyes"] = "dice die gamble gambler roll coins jackpot luck payout",
        ["Bloodhorn"] = "bull ox beast stampede horns gore charge animal rage",
        ["Bastion"] = "castle keep fortress wall walls towers portcullis gate rampart",
        ["Heartwood"] = "tree saplings trunks canopy leaves blossom bower grove growing",
        ["Wellspring"] = "totem pole carved thunderbird wings geyser water fountain",
        ["Hooded asp"] = "cobra snake serpent hood venom poison bite strike",
        ["Pounce"] = "panther cat lion leap paws claws maul rake",
        ["Jawtrap"] = "bear trap iron jaws teeth snap snare",
        ["Great eagle"] = "eagle hawk raptor dive stoop talons feathers",
        ["Widow"] = "spider web silk thread fangs legs",
        ["Kraken"] = "tentacles octopus squid ink black water",
        ["Signet"] = "seal stamp press wax sigil mark",
        ["Grimoire"] = "book tome pages spellbook script glyphs",
        ["Hellgrasp"] = "hand fist claw demon infernal rock grasp clench",
        ["Evensong"] = "censer incense smoke chains swing thurible",
        ["Stormhenge"] = "standing stones menhir circle lightning star thunder"
    };

    public static string Delivery(StudioPlan p) =>
        p.Ray.Active ? "ray" :
        p.Swing ? p.Blade ? "blade" : p.Axe ? "axe" : "hammer" :
        p.Imbue ? "infusion" : p.Ward ? "ward" : p.Ground ? "ground" :
        p.Dash ? "dash" : p.Strands > 0 ? "discharge" : p.Projected ? "projection" :
        p.Projectile ? "projectile" : p.Source == 2050 ? "heal" : "strike";

    public static readonly Entry[] Entries = SpellStudioLaw.Starters.Select(s =>
    {
        var sig = SpellStudioLaw.Signatures.FirstOrDefault(x => x.Name == s.Name);
        var theme = sig?.Class ?? SpellStudioLaw.ByClass.FirstOrDefault(x => x.Value.Any(v => v.Name == s.Name)).Key;
        var book = StudioBooks.Shelves.FirstOrDefault(x => x.Value.Any(v => v.Name == s.Name)).Key;
        var p = s.Plan;
        if (p.Ray.Active) book = "Charged rays";
        book ??= StudioVolleys.Books.FirstOrDefault(x => x.Value.Any(v => v.Name == s.Name)).Key;
        book ??= StudioArsenal.Books.FirstOrDefault(x => x.Value.Any(v => v.Name == s.Name)).Key;
        book ??= StudioCards.Books.FirstOrDefault(x => x.Value.Any(v => v.Name == s.Name)).Key;
        string cues = Aliases.GetValueOrDefault(s.Name, "");
        if (p.Ray.Active) cues += " charge charged charging beam ray laser gather channel focus";
        if (p.AimRadius > 0) cues += $" ground aimed skillshot spot place radius {p.AimRadius} yards";
        if (s.Name == "Sixfold dawn") cues += " six beams hands up outward curve return converge";
        if (s.Name == "Sun bearer") cues += " throw whole charged sun overhead fireball";
        if (p.Melee) cues += " melee weapon attack swing sword blade strike physical close";
        else if (p.Attack != StudioAttack.None) cues += " ranged shot shoot throw physical " + p.Attack.ToString().ToLowerInvariant();
        if (p.Swing) cues += " held hand swing swinging swung extends grows growing reach target enemy";
        if (p.Strands > 0) cues += " lightning electrical bolt bolts arcs chains " +
            (p.Strands == 2 ? "two 2" : p.Strands == 3 ? "three 3" : "four 4");
        if (p.Routed) cues += " " + SpellStudioLaw.Forms[(int)p.Form].Cues;
        return new Entry(s.Name, s.Description, book, StudioBooks.Inspirations.GetValueOrDefault(s.Name),
            theme, sig?.Spec, Delivery(p), cues.Trim(), p);
    }).ToArray();

    public static string Normalize(string text) => Regex.Replace(text.ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ").Trim();
    private static readonly HashSet<string> Ignore = new("a an and as at be by can do for from give i in into is it like make me my of on or please spell that the this to use want with".Split(' '));
    private static HashSet<string> Words(string text) => Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Where(x => !Ignore.Contains(x)).ToHashSet();

    private static readonly (Entry Spell, HashSet<string> Cues, HashSet<string> Other)[] Index = Entries.Select(e =>
    {
        var p = e.Plan;
        var info = $"{e.Description} {e.Class} {e.Spec} {e.Book} {e.Delivery} {SpellStudioLaw.Colours[p.Palette].Name}" +
            (p.Burst > 0 ? " " + SpellStudioLaw.LandingNames[p.Burst] : "") +
            (p.Gather != StudioGather.None ? " " + p.Gather : "") +
            (p.Routed ? $" {p.Form} {p.Path}" : "");
        return (e, Words($"{e.Cues} {e.Name}"), Words(info));
    }).ToArray();

    public static Entry[] Search(string text)
    {
        string query = Normalize(text);
        if (query.Length == 0) return [];
        var words = Words(query);
        int Score(Entry e, HashSet<string> cues, HashSet<string> other)
        {
            var name = Normalize(e.Name);
            if (query == name) return 10000;
            if (query is "lightning" or "lightning bolt" && e.Name == "Live wire") return 900;
            if ((" " + query + " ").Contains(" " + name + " ")) return 500;
            if (e.Fe8 != null && (query == Normalize(e.Fe8) || query == "fe8 " + Normalize(e.Fe8))) return 400;
            int score = name.StartsWith(query, StringComparison.Ordinal) && query.Length >= 3 ? 8 : 0;
            foreach (string w in words)
            {
                if (cues.Contains(w)) score += 5;
                if (other.Contains(w)) score += 2;
                if (e.Fe8 != null && words.Contains("fe8") && Normalize(e.Fe8) == w) score += 200;
                if (w is "sword" or "hammer" or "axe" or "greatsword" && cues.Contains(w)) score += 40;
            }
            return score;
        }
        return Index.Select(x => (x.Spell, Rank: Score(x.Spell, x.Cues, x.Other)))
            .Where(x => x.Rank > 0).OrderByDescending(x => x.Rank).Take(5).Select(x => x.Spell).ToArray();
    }

    // Small, deliberately literal fallback for rehearsals without a model.
    // A future model can issue the same bounded call without this parser.
    public static JsonObject Suggest(string transcript, StudioPlan? current, string? selected = null)
    {
        string q = " " + Normalize(transcript) + " ";
        bool Has(string phrase) => q.Contains(" " + phrase + " ");
        string? Last(params (string Phrase, string Value)[] options) => options
            .Select(o => (o.Value, At: q.LastIndexOf(" " + o.Phrase + " ", StringComparison.Ordinal)))
            .Where(o => o.At >= 0).OrderByDescending(o => o.At).Select(o => o.Value).FirstOrDefault();
        var args = new JsonObject();
        if (q.Trim() is "undo" or "undo that" or "redo" or "redo that" or "replay")
            return new() { ["name"] = q.Trim().Split(' ')[0], ["arguments"] = args };
        var match = Search(transcript).FirstOrDefault();
        bool edit = current != null && (Has("it") || Has("instead") || Has("this") || Has("same") ||
            Has("impact from") || Has("impact of") || Has("effect from") || Has("on impact") ||
            Has("change") || Has("add") || Has("keep") || Has("twice as thick") ||
            Has("thicker") || Has("thinner") || Has("sideways") || Has("horizontally"));
        if (match != null && (Normalize(match.Name) == q.Trim() || Has("sword") || Has("greatsword") ||
            Has("hammer") || Has("axe") || Has("lightning") && Has("bolts"))) edit = false;
        if (selected != null) args["starter"] = selected;
        else if (!edit && match != null) args["starter"] = match.Name;

        void Set(string key, string? value) { if (value != null) args[key] = value; }
        // An unmodified card or FE8 title means its exact recipe.
        var basis = Entries.FirstOrDefault(e => e.Name == args["starter"]?.GetValue<string>());
        if (basis != null && (q.Trim() == Normalize(basis.Name) ||
            basis.Fe8 != null && (q.Trim() == Normalize(basis.Fe8) || q.Trim() == "fe8 " + Normalize(basis.Fe8))))
            return new() { ["name"] = "preview_spell", ["arguments"] = args };

        q = q.Replace(" light blue ", " cyan ");
        Set("colour", Last(("ice","Glacier"),("icy","Glacier"),("frost","Glacier"),("cyan","Glacier"),
            ("blue","Storm"),("fire","Ember"),("orange","Ember"),("purple","Dusk"),("black","Black"),
            ("violet","Dusk"),("green","Venom"),("red","Rose"),("gold","Sun"),("golden","Sun")));
        Set("size", Last(("giant","Huge"),("huge","Huge"),("massive","Huge"),("large","Large"),
            ("small","Small"),("tiny","Small"),("thicker","Thicker"),("thinner","Thinner"),("twice as thick","Double")));
        // Overhead can be the location of a held charge or the direction of a swing.
        var plan = basis?.Plan ?? current;
        if (plan?.Ray.Active == true || plan?.Routed == true && SpellMissileLaw.Raised(plan.Path))
            q = q.Replace(" overhead ", " ");
        Set("motion", Last(("sideways","Sweep"),("side sweep","Sweep"),("horizontal","Sweep"),
            ("horizontally","Sweep"),("overhead","Overhead"),("straight","Straight"),("zigzag","Zigzag"),
            ("converging","Convergence"),("converge","Convergence"),("skyfall","Skyfall")));
        if (plan?.Path == SpellFlightPath.Choir && Has("six")) args["motion"]="Choir";
        Set("impact", Last(("shatter","Shatter"),("shatters","Shatter"),("shattering","Shatter"),
            ("smash","Smash"),("crackle","Crackle"),("reverse rain","Upwell"),("upwell","Upwell"),
            ("halo burst","Halos"),("explode backwards","Rebound"),("no impact layer","None")));
        if (Has("impact from") || Has("impact of") || Has("effect from"))
        {
            var donor = Entries.FirstOrDefault(e => Has(Normalize(e.Name)));
            if (donor != null) args["impact"] = SpellStudioLaw.LandingNames[donor.Plan.Burst];
        }
        if (Has("lightning") || Has("strands") || Has("bolts"))
            Set("strands", Last(("two","2"),("2","2"),("three","3"),("3","3"),("four","4"),("4","4")));
        if (Has("no shake")) args["shake"] = "Off";
        return new() { ["name"] = "preview_spell", ["arguments"] = args };
    }
}
