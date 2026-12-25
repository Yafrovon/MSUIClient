using MSUIClient.Formats;

namespace MSUIClient.Engine.UI;

/// <summary>One named thing a requirement row lists, red while the caster lacks it.</summary>
public readonly record struct SpellTooltipPart(string Text, bool Met);

/// <summary>One row between the cast line and the description: a white head, then its parts.</summary>
public readonly record struct SpellTooltipRequirement(string Head, IReadOnlyList<SpellTooltipPart> Parts)
{
    public string Text => Head + string.Join(", ", Parts.Select(part => part.Text));
    public bool Met => Parts.All(part => part.Met);
}

/// <summary>The caster's side of the requirement rows. All of it belongs to the body being driven.</summary>
public sealed record SpellTooltipCaster
{
    /// <summary>A pet's own tooltip lists no tools or reagents, and its equipment is never checked.</summary>
    public bool Pet { get; init; }
    public byte Form { get; init; }
    /// <summary>The name of an item, null while its template is still on the way.</summary>
    public Func<uint, string?> ItemName { get; init; } = static _ => null;
    public Func<uint, bool> Carries { get; init; } = static _ => true;
    public Func<uint, string> FormName { get; init; } = static _ => "";
    /// <summary>What the spell's equipped-item mask is called ("Shields"), null for none.</summary>
    public string? EquippedItemName { get; init; }
    public bool EquippedItemMet { get; init; } = true;
    public double CooldownRemaining { get; init; }
    /// <summary>The caster's dodge, parry, block or critical chance, by the spell's first effect.</summary>
    public Func<uint, float?> Chance { get; init; } = static _ => null;
    public Func<string, string, string>? Strings { get; init; }
}

/// <summary>
/// The rows a spell tooltip carries between its cast line and its description, in stock order:
/// tools, equipped item, stance or form, reagents, running cooldown, chance, drain-all.
/// </summary>
public static class SpellTooltipRequirementLaw
{
    private const uint EffectDodge = 20, EffectParry = 22, EffectBlock = 23, EffectAttack = 78;
    /// <summary>Only a spell whose own recovery is a minute or more says what is left of it.</summary>
    public const uint CooldownLineFloorMs = 60_000;

    public static List<SpellTooltipRequirement> Rows(in SpellInfo spell, SpellCatalog catalog,
        SpellTooltipCaster caster)
    {
        var rows = new List<SpellTooltipRequirement>();
        string Text(string key, string fallback) => caster.Strings?.Invoke(key, fallback) ?? fallback;
        void Line(string text, bool met = true) => rows.Add(new("", [new(text, met)]));
        void Items(string head, IEnumerable<(uint Item, uint Count)> items)
        {
            // An item whose template has not arrived is left out; the next frame has it.
            SpellTooltipPart[] parts = [.. items
                .Select(row => (row.Item, row.Count, Name: caster.ItemName(row.Item)))
                .Where(row => !string.IsNullOrEmpty(row.Name))
                .Select(row => new SpellTooltipPart(
                    row.Count > 1 ? $"{row.Name} ({row.Count})" : row.Name!, caster.Carries(row.Item)))];
            if (parts.Length > 0) rows.Add(new(head, parts));
        }

        if (!caster.Pet)
            Items(Text("SPELL_TOTEMS", "Tools: "), catalog.Tools(spell.Id).Select(item => (item, 1u)));
        // A spell aimed at an item names what the item must be in its description instead.
        if (caster.EquippedItemName is { Length: > 0 } equipped && (spell.Targets & 0x10) == 0)
            Line(SpellTooltipLaw.Format(Text("SPELL_EQUIPPED_ITEM", "Requires %s"), equipped),
                caster.Pet || caster.EquippedItemMet);
        // AttributesEx2 bit 19 turns the mask into a permission ("also castable in Shadowform").
        if (spell.Stances != 0 && (spell.AttributesEx2 & 0x80000) == 0)
        {
            uint stances = spell.Stances;
            string forms = string.Join(", ", Enumerable.Range(1, 32)
                .Where(form => (stances & (1u << (form - 1))) != 0)
                .Select(form => caster.FormName((uint)form)).Where(name => name.Length > 0));
            if (forms.Length > 0)
                Line(SpellTooltipLaw.Format(Text("SPELL_REQUIRED_FORM", "Requires %s"), forms),
                    caster.Form is > 0 and <= 32 && (stances & (1u << (caster.Form - 1))) != 0);
        }
        if (!caster.Pet)
            Items(Text("SPELL_REAGENTS", "Reagents: "),
                catalog.Reagents(spell.Id).Select(row => (row.ItemId, row.Count)));
        if (caster.CooldownRemaining > 0 &&
            Math.Max(spell.RecoveryMs, spell.CategoryRecoveryMs) >= CooldownLineFloorMs)
            Line(SpellTooltipLaw.CooldownRemaining(caster.CooldownRemaining, caster.Strings));
        uint effect = spell.EffectIds?.FirstOrDefault() ?? 0;
        (string key, string word) = effect switch
        {
            EffectAttack => ("CHANCE_TO_CRIT", "critical strike"),
            EffectDodge when spell.Passive => ("CHANCE_TO_DODGE", "dodge"),
            EffectParry when spell.Passive => ("CHANCE_TO_PARRY", "parry"),
            EffectBlock when spell.Passive => ("CHANCE_TO_BLOCK", "block"),
            _ => ("", ""),
        };
        if (key.Length > 0 && caster.Chance(effect) is { } chance)
            Line(SpellTooltipLaw.Format(Text(key, "%.2f%% chance to " + word), chance));
        if (spell.UsesAllPower)
        {
            (string suffix, string power) = spell.PowerType switch
            {
                0 => ("MANA", "mana"), 1 => ("RAGE", "rage"), 2 => ("FOCUS", "focus"),
                3 => ("ENERGY", "energy"), 4 => ("HAPPINESS", "happiness"), _ => ("HEALTH", "health"),
            };
            Line(SpellTooltipLaw.Format(Text("SPELL_USE_ALL_" + suffix, "Uses 100%% " + power)));
        }
        return rows;
    }

    /// <summary>
    /// Break a row to the tooltip's width without losing which characters are red. Each result line
    /// is a list of runs that paint one after another.
    /// </summary>
    public static List<List<SpellTooltipPart>> Wrap(in SpellTooltipRequirement row,
        Func<string, float> measure, float maxWidth)
    {
        string text = row.Text;
        var met = new bool[text.Length];
        Array.Fill(met, true);
        int cursor = row.Head.Length;
        foreach (SpellTooltipPart part in row.Parts)
        {
            Array.Fill(met, part.Met, cursor, part.Text.Length);
            cursor += part.Text.Length + 2;
        }

        var lines = new List<List<SpellTooltipPart>>();
        int start = 0;
        while (start < text.Length)
        {
            int end = start;
            for (int next = start; next < text.Length;)
            {
                int space = text.IndexOf(' ', next + 1);
                int stop = space < 0 ? text.Length : space;
                if (end > start && measure(text[start..stop]) > maxWidth) break;
                end = next = stop;
            }
            var runs = new List<SpellTooltipPart>();
            for (int from = start; from < end;)
            {
                int to = from + 1;
                while (to < end && met[to] == met[from]) to++;
                runs.Add(new(text[from..to], met[from]));
                from = to;
            }
            lines.Add(runs);
            start = end;
            while (start < text.Length && text[start] == ' ') start++;
        }
        return lines;
    }
}
