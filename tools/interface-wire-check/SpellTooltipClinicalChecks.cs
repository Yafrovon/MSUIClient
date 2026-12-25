using System.Text.RegularExpressions;
using MSUIClient;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

/// <summary>
/// Spell and aura tooltips against the installed 1.12.1 tables: a table of real spells with the
/// text pieces the original prints, then the parts that depend on who is casting.
/// </summary>
internal static class SpellTooltipClinicalChecks
{
    private static SpellCatalog _spells = null!;
    private static readonly HashSet<string> MissingKeys = [];

    public static void Run()
    {
        using var mpq = new MpqMount(Path.Combine(ClientConfig.FindRepoRoot(), "GameData", "Data"));
        _spells = SpellCatalog.Load(mpq) ?? throw new InvalidDataException("Spell.dbc unavailable");
        Dictionary<string, string> strings = GlobalStrings(mpq);
        string Strings(string key, string fallback)
        {
            if (strings.TryGetValue(key, out string? value)) return value;
            if (!key.EndsWith("_P1", StringComparison.Ordinal)) MissingKeys.Add(key);
            return fallback;
        }
        CheckTable(Strings);
        CheckRequirementRows(Strings);
        CheckAuras(Strings);
        CheckFacts();
        CheckWeaponSkill(mpq);
        CheckWrap();
        Check(MissingKeys.Count == 0, "strings the original has under another name: " + string.Join(", ", MissingKeys));
    }

    // Everything the tooltip of a level 60 prints for real spells, one text per cell; a leading "!"
    // is a text that must not be there. The aura part is the buff's own tooltip.
    private static readonly (uint Id, string Has, string Aura)[] Table =
    [
        (78, "15 Rage;Next melee;increases melee damage by 11;!yd range", ""),
        (845, "20 Rage", ""),
        (2973, "15 Mana;Next melee;6 sec cooldown", ""),
        (5143, "85 Mana;30 yd range;Channeled;25 to 26 Arcane damage each second for 3 sec", ""),
        (1752, "45 Energy;5 yd range;Instant;!Instant cast", ""),
        (116, "25 Mana;1.5 sec cast;20 to 22", "Movement slowed by 40%."),
        (25304, "290 Mana;3 sec cast;515 to 555", ""),
        (133, "30 Mana;16 to 25", ""),
        (172, "35 Mana;2 sec cast;40 Shadow damage over 12 sec", "10 Shadow damage every 3 seconds."),
        (774, "25 Mana;Instant cast;32 over 12 sec", "Heals 8 damage every 3 seconds."),
        (139, "", "Healing 9 damage every 3 seconds."),
        (168, "60 Mana;Lasts 30 min", ""),
        (603, "300 Mana;1 min cooldown;3200", ""),
        (1978, "15 Mana;Instant cast;20 Nature damage over 15 sec", ""),
        (19434, "75 Mana;3 sec cast", ""),
        (75, "8-35 yd range;Attack speed", ""),
        (2764, "8-30 yd range", ""),
        (5171, "25 Energy;!yd range", ""),
        (6358, "24% of base mana", ""),
        (2006, "75% of base mana;10 sec cast", ""),
        (768, "55% of base mana", ""),
        (2687, "20% of base health", ""),
        (755, "11 Health, plus 5 per sec;20 yd range;Channeled", ""),
        (17767, "85 Mana;Channeled", ""),
        (633, "Uses 100% mana;60 min cooldown", ""),
        (1784, "Instant;10 sec cooldown;Lasts until cancelled", ""),
        (1804, "5 sec cast", ""),
        (20608, "60 min cooldown", ""),
        (72, "10 Rage;12 sec cooldown", ""),
    ];

    private static void CheckTable(Func<string, string, string> strings)
    {
        foreach ((uint id, string has, string aura) in Table)
        {
            SpellInfo spell = Spell(id);
            SpellTooltipView view = View(id, 60, strings);
            string all = string.Join("\n", [view.Cost, view.Range, view.CastTime, view.Cooldown, view.Description,
                .. SpellTooltipRequirementLaw.Rows(spell, _spells, new() { Strings = strings }).Select(row => row.Text)]);
            foreach (string piece in has.Split(';', StringSplitOptions.RemoveEmptyEntries))
                Check(piece[0] == '!' ? !all.Contains(piece[1..], StringComparison.Ordinal)
                        : all.Contains(piece, StringComparison.Ordinal),
                    $"{spell.Name} ({id}) at 60 wants \"{piece}\", has:\n{all}");
            Check(!all.Contains('$') && !all.Contains("%d") && !all.Contains("%s"),
                $"{spell.Name} ({id}) left a token unreplaced:\n{all}");
            string buff = TargetAuraUiLaw.Tooltip(id, spell, _spells, 60, strings: strings).Description ?? "";
            Check(buff.Contains(aura, StringComparison.Ordinal), $"{spell.Name} ({id}) buff wants \"{aura}\", has \"{buff}\"");
        }
        // The level is the caster's: a rank-one bolt grows until its maximum level and no further.
        Check(View(116, 1, strings).Description!.Contains("18 to 20", StringComparison.Ordinal) &&
              View(116, 60, strings).Description == View(116, 40, strings).Description,
            "Frostbolt rank 1 ignores the caster's level or grows past its cap");
    }

    private static void CheckRequirementRows(Func<string, string, string> strings)
    {
        SpellTooltipCaster caster = new()
        {
            Strings = strings, ItemName = id => "item" + id, FormName = form => "form" + form,
            Carries = _ => false, EquippedItemMet = false,
        };
        SpellTooltipRequirement Row(uint id, SpellTooltipCaster who, string text) =>
            SpellTooltipRequirementLaw.Rows(Spell(id), _spells, who)
                .FirstOrDefault(row => row.Text.Contains(text, StringComparison.Ordinal));
        bool None(uint id, SpellTooltipCaster who, string text) => Row(id, who, text).Parts is null;

        SpellTooltipRequirement slowFall = Row(130, caster, "item17056"), tools = Row(1804, caster, "item5060");
        Check(slowFall.Text == "Reagents: item17056" && !slowFall.Met && slowFall.Head == "Reagents: ",
            "a missing reagent is not listed in red behind a white head");
        Check(Row(130, caster with { Carries = _ => true }, "item17056").Met, "a carried reagent is red");
        Check(tools.Text == "Tools: item5060" && !tools.Met, "Pick Lock lost its tool row");
        Check(None(130, caster with { Pet = true }, "item") && None(1804, caster with { Pet = true }, "item"),
            "a pet's tooltip lists tools or reagents");
        Check(None(130, caster with { ItemName = _ => null }, "Reagents"), "an unnamed reagent leaves a bare row");

        // Execute: Battle and Berserker Stance (17 and 19).
        SpellTooltipRequirement Execute(byte form) => Row(5308, caster with { Form = form }, "form17");
        Check(Execute(17).Met && Execute(19).Met && !Execute(18).Met && !Execute(0).Met &&
              Execute(18).Text.Contains("form19", StringComparison.Ordinal),
            "Execute's stances are not judged by the caster's form");
        Check(Row(6770, caster with { Form = 30 }, "form30").Met, "Sap does not accept stealth");

        SpellTooltipCaster armed = caster with { EquippedItemName = "Shields" };
        Check(!Row(72, armed, "Shields").Met && Row(72, armed with { EquippedItemMet = true }, "Shields").Met &&
              Row(72, armed with { Pet = true }, "Shields").Met,
            "Shield Bash's equipment row ignores what is worn");

        Check(Row(633, caster with { CooldownRemaining = 61 }, "Cooldown remaining").Text == "Cooldown remaining: 2 min" &&
              None(633, caster, "Cooldown remaining") &&
              None(72, caster with { CooldownRemaining = 5 }, "Cooldown remaining"),
            "the running cooldown is missing, misread, or shown for a short one");
        SpellTooltipCaster lucky = caster with { Chance = _ => 5f };
        Check(Row(6603, lucky, "%").Text == "5.00% chance to crit" && Row(81, lucky, "%").Text == "5.00% chance to dodge",
            "Attack or Dodge lost its chance");
    }

    private static void CheckAuras(Func<string, string, string> strings)
    {
        string Sunder(int stacks) => TargetAuraUiLaw.Tooltip(7386, Spell(7386), _spells, 60, stacks, strings: strings).Description!;
        Check(Sunder(1) == "Armor decreased by 90." && Sunder(5) == "Armor decreased by 450.",
            $"Sunder Armor does not total its stacks: {Sunder(1)} / {Sunder(5)}");
        SpellTooltipView bolt = TargetAuraUiLaw.Tooltip(116, Spell(116), _spells, 60, strings: strings);
        Check(bolt.Rank == "Magic" && bolt.Cost is null && bolt.Range is null && bolt.CastTime is null,
            "an aura tooltip lost its dispel type or shows what the cast costs");
        Check(SpellTooltipLaw.TimeRemaining(61, strings) == "2 minutes remaining" &&
              SpellTooltipLaw.TimeRemaining(5, strings) == "5 seconds remaining",
            $"remaining time: {SpellTooltipLaw.TimeRemaining(61, strings)} / {SpellTooltipLaw.TimeRemaining(5, strings)}");
    }

    private static void CheckFacts()
    {
        SpellInfo spell = Spell(78);
        string Say(string text, SpellTooltipFacts facts) => SpellTooltipLaw.Substitute(text, spell, _spells, 60, facts: facts);
        Check(Say("$ghis:her;", new() { Female = false }) == "his" && Say("$ghis:her;", new() { Female = true }) == "her",
            "$g does not follow the caster's sex");
    }

    // Which skill a weapon spell scales by, on the installed tables: the proficiency spells by weapon
    // kind, then Disengage and Distracting Shot with the weapon in hand below the hunter's own line.
    private static void CheckWeaponSkill(MpqMount mpq)
    {
        SkillLineCatalog lines = SkillLineCatalog.Load(mpq) ?? throw new InvalidDataException("SkillLine.dbc unavailable");
        foreach ((uint subclass, uint spell, uint line) in new (uint, uint, uint)[]
                 { (0, 196, 44), (2, 264, 45), (7, 201, 43), (15, 1180, 173), (19, 5009, 228), (20, 7738, 356) })
            Check(_spells.WeaponSkillSpell(subclass) == spell && lines.SpellRankLine(spell) == line,
                $"weapon kind {subclass} is {_spells.WeaponSkillSpell(subclass)} on line {lines.SpellRankLine(spell)}");
        Check(_spells.WeaponSkillSpell(9) == 0, "the unused weapon kind names a skill");

        uint Line(uint spell, params (int Slot, uint Subclass)[] hands) => lines.SpellRankLine(
            SpellSkillLaw.SkillSpell(Spell(spell), _spells, slot => Hand(hands, slot)).Id);
        static uint? Hand((int Slot, uint Subclass)[] hands, int slot) =>
            hands.Where(hand => hand.Slot == slot).Select(hand => (uint?)hand.Subclass).FirstOrDefault();

        const uint Survival = 51, Marksmanship = 163, Swords = 43, Bows = 45, Daggers = 173;
        Check(Line(781) == Survival && Line(781, (15, 7)) == Swords && Line(781, (15, 15), (16, 7)) == Daggers &&
              Line(781, (15, 20)) == Survival && Line(781, (15, 20), (16, 7)) == Swords,
            "Disengage does not follow the melee weapon in hand");
        Check(Line(20736, (15, 7), (17, 2)) == Bows && Line(20736, (15, 7)) == Marksmanship,
            "Distracting Shot does not follow the ranged weapon");
        Check(Line(172, (15, 7)) == lines.SpellRankLine(172), "a spell that needs no weapon follows one");
        Func<int, uint?> both = slot => slot switch { 15 => 7u, 16 => 15u, _ => null };
        Check(SpellSkillLaw.HandWhileDisarmed(15, both) is null && SpellSkillLaw.HandWhileDisarmed(16, both) == 15u &&
              SpellSkillLaw.HandWhileDisarmed(16, slot => slot == 16 ? 15u : null) is null &&
              SpellSkillLaw.HandWhileDisarmed(17, slot => slot == 17 ? 2u : null) == 2u,
            "a disarm hides the wrong hand");

        // The numbers: rank 1 Disengage is 140 less 3 a level past 20. Swords 100 give level 20 and
        // 140, where Survival 300 gave the capped level 30 and 170. The spell's own cap stays, as the
        // server keeps it.
        SpellInfo skill = SpellSkillLaw.SkillSpell(Spell(781), _spells, slot => slot == 15 ? 7u : null);
        string Points(uint rank) => SpellTooltipLaw.Substitute("$s1", Spell(781), _spells,
            Math.Min(rank, skill.MaxLevel == 0 ? rank : skill.MaxLevel * 5) / 5);
        Check(skill.Id == 201 && skill.MaxLevel == 0 && Points(100) == "140" && Points(150) == "170" && Points(300) == "170",
            $"Disengage's points: {skill.Id} cap {skill.MaxLevel}: {Points(100)}, {Points(150)}, {Points(300)}");
    }

    private static void CheckWrap()
    {
        var row = new SpellTooltipRequirement("Reagents: ", [new("Light Feather", true), new("Rune of Teleportation", false)]);
        var lines = SpellTooltipRequirementLaw.Wrap(row, text => text.Length, 26);
        Check(lines.Count == 2 &&
              string.Join(" ", lines.Select(line => string.Concat(line.Select(run => run.Text)))) == row.Text &&
              lines[0].All(run => run.Met == !run.Text.Contains("Rune", StringComparison.Ordinal)) &&
              lines[1].All(run => !run.Met) && !row.Met,
            "a wrapped row lost text or painted the wrong part red");
    }

    private static SpellInfo Spell(uint id) => _spells.TryGet(id, out SpellInfo spell)
        ? spell : throw new InvalidDataException($"spell {id} is not in Spell.dbc");

    private static SpellTooltipView View(uint id, uint level, Func<string, string, string>? strings) =>
        SpellTooltipLaw.Build(Spell(id), _spells, level, facts: new() { Strings = strings, Level = _ => level });

    private static Dictionary<string, string> GlobalStrings(MpqMount mpq)
    {
        string lua = System.Text.Encoding.UTF8.GetString(
            mpq.ReadFile(@"Interface\FrameXML\GlobalStrings.lua") ??
            throw new InvalidDataException("GlobalStrings.lua unavailable"));
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match row in Regex.Matches(lua, "^([A-Z0-9_]+) = \"((?:[^\"\\\\]|\\\\.)*)\";", RegexOptions.Multiline))
            result[row.Groups[1].Value] = row.Groups[2].Value.Replace("\\n", "\n").Replace("\\\"", "\"");
        return result;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException("SpellTooltip: " + message);
    }
}
