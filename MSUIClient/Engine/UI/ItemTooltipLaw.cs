using System.Globalization;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient.Engine.UI;

/// <summary>The item tooltip's own arithmetic and lookups; the lines are painted by the shared builder.</summary>
public static class ItemTooltipLaw
{
    public const uint WeaponClass = 2, ProjectileClass = 6;
    private const uint EffectCreateItem = 24, EffectLearnSpell = 36, TargetPet = 5;

    /// <summary>A pattern's product and what it takes. The taught spell carries the reagents.</summary>
    public readonly record struct Recipe(uint SpellId, uint Product);

    public readonly record struct Taught(uint SpellId, bool Pet);

    /// <summary>Resistance slots (Holy 0 to Arcane 5) in printed order: Arcane leads, Holy never prints.</summary>
    public static readonly int[] ResistanceOrder = [5, 1, 2, 3, 4];

    /// <summary>"8 Slot Quiver": the container's own subclass name, no line without one.</summary>
    public static string? ContainerLine(uint slots, string? subclass, Func<string, string, string> strings) =>
        string.IsNullOrEmpty(subclass) ? null
            : SpellTooltipLaw.Format(strings("CONTAINER_SLOTS", "%d Slot %s"), slots, subclass);

    /// <summary>
    /// The damage lines, a weapon's speed beside the first and its damage per second last. The
    /// bounds are floored and ceiled. Ammunition states the mean of its printed bounds.
    /// </summary>
    public static List<(string Left, string? Right)> DamageLines(ItemTemplate item,
        Func<string, string, string> strings)
    {
        var lines = new List<(string, string?)>();
        bool ammo = item.Class == ProjectileClass, weapon = item.Class == WeaponClass;
        double sum = 0, seconds = item.DelayMs / 1000d;
        foreach (ItemDamage damage in item.Damages)
        {
            long low = (long)Math.Floor(damage.Min), high = (long)Math.Ceiling(damage.Max);
            if (low == 0 && high == 0) continue;
            string plus = lines.Count > 0 ? "PLUS_" : "", sign = lines.Count > 0 ? "+ " : "";
            string school = damage.School is >= 1 and <= 6
                ? strings($"SPELL_SCHOOL{damage.School}_CAP",
                    new[] { "Holy", "Fire", "Nature", "Frost", "Shadow", "Arcane" }[damage.School - 1])
                : "";
            string lead = ammo && lines.Count == 0 ? "Adds " : sign;
            double mean = (low + high) * .5;
            string text = (ammo, damage.School != 0) switch
            {
                (true, true) => SpellTooltipLaw.Format(strings(plus + "AMMO_SCHOOL_DAMAGE_TEMPLATE",
                    lead + "%g %s damage per second"), mean, school),
                (true, false) => SpellTooltipLaw.Format(strings(plus + "AMMO_DAMAGE_TEMPLATE",
                    lead + "%g damage per second"), mean),
                (false, true) => SpellTooltipLaw.Format(strings(plus + "DAMAGE_TEMPLATE_WITH_SCHOOL",
                    lead + "%d - %d %s Damage"), low, high, school),
                _ when low == high => SpellTooltipLaw.Format(strings(plus + "SINGLE_DAMAGE_TEMPLATE",
                    lead + "%d Damage"), low),
                _ => SpellTooltipLaw.Format(strings(plus + "DAMAGE_TEMPLATE", lead + "%d - %d Damage"), low, high),
            };
            string? speed = weapon && lines.Count == 0 && seconds > 0
                ? $"{strings("SPEED", "Speed")} {seconds.ToString("0.00", CultureInfo.InvariantCulture)}" : null;
            lines.Add((text, speed));
            sum += ((double)damage.Min + damage.Max) * .5;
        }
        if (weapon && lines.Count > 0 && seconds > 0)
            lines.Add((SpellTooltipLaw.Format(strings("DPS_TEMPLATE", "(%.1f damage per second)"),
                sum / seconds), null));
        return lines;
    }

    /// <summary>
    /// What the merchant pays: the price scaled by the charges left of a charged item, less what
    /// its repair would cost, times the stack.
    /// </summary>
    public static uint SellAmount(ItemTemplate item, int? chargesLeft, uint repairCost, uint count)
    {
        long amount = item.SellPrice;
        int full = item.Spells.Length > 0 ? item.Spells[0].Charges : 0;
        if (full < -1 && chargesLeft is { } left) amount = amount * left / full;
        amount = repairCost >= amount ? 1 : amount - repairCost;
        return (uint)Math.Clamp(amount * Math.Max(1u, count), 0, uint.MaxValue);
    }

    /// <summary>The spell an item teaches through its first spell slot.</summary>
    public static Taught? Teaches(ItemTemplate item, Func<uint, SpellInfo?> spell) =>
        item.Spells.Length > 0 && item.Spells[0].SpellId != 0 && spell(item.Spells[0].SpellId) is { } learn &&
        First(learn.EffectIds) == EffectLearnSpell && First(learn.EffectTriggerSpells) is var taught and not 0
            ? new(taught, First(learn.ImplicitTargetsA) == TargetPet || First(learn.ImplicitTargetsB) == TargetPet)
            : null;

    /// <summary>The recipe behind one item spell: it teaches a spell whose first effect makes an item.</summary>
    public static Recipe? RecipeOf(uint spellId, Func<uint, SpellInfo?> spell) =>
        spell(spellId) is { } learn && First(learn.EffectIds) == EffectLearnSpell &&
        spell(First(learn.EffectTriggerSpells)) is { } made && First(made.EffectIds) == EffectCreateItem &&
        First(made.EffectItemTypes) is var product and not 0
            ? new(made.Id, product) : null;

    /// <summary>A recipe is known when its spell, or a higher rank of the same one, is.</summary>
    public static bool Known(uint taught, IEnumerable<uint> known, SkillLineCatalog? skills) =>
        known.Any(id => id == taught || skills is not null &&
            skills.AbilityChainRoot(id) == skills.AbilityChainRoot(taught) &&
            skills.AbilityRank(id) > skills.AbilityRank(taught));

    /// <summary>Global strings that carry their own green; the caller paints the colour.</summary>
    public static string StripColor(string text)
    {
        if (text.StartsWith("|c", StringComparison.Ordinal) && text.Length >= 10) text = text[10..];
        return text.EndsWith("|r", StringComparison.Ordinal) ? text[..^2] : text;
    }

    private static uint First(uint[]? values) => values is { Length: > 0 } ? values[0] : 0;
}
