using System.Globalization;
using System.Numerics;
using System.Text;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient.Engine.UI;

public delegate SpellModifierTotals SpellTooltipModifierResolver(SpellInfo spell, byte operation);

/// <summary>
/// What a spell's numbers depend on beyond Spell.dbc: who casts it and the installed string table.
/// Everything here is a property of the body being driven (or of its pet), never of the session.
/// </summary>
public sealed record SpellTooltipFacts
{
    /// <summary>GlobalStrings.lua by key, with the word to use when the table lacks it.</summary>
    public Func<string, string, string>? Strings { get; init; }
    /// <summary>The level a spell scales by: the caster's skill in the spell's line over five.</summary>
    public Func<SpellInfo, uint>? Level { get; init; }
    /// <summary>What the caster pays for a spell, in raw power units ($c).</summary>
    public Func<SpellInfo, uint>? PowerCost { get; init; }
    public bool Female { get; init; }
    /// <summary>Applied stacks of an aura: its points are per stack, its text shows the total.</summary>
    public int Stacks { get; init; } = 1;
    /// <summary>The reach the melee range row resolves to, in yards.</summary>
    public float MeleeReach { get; init; } = SpellTooltipLaw.MinimumMeleeReach;
}

/// <summary>Resolved spell tooltip content. Rendering owns fonts/colours/geometry, not DBC math.</summary>
/// <param name="Requirements">Rows between the cast line and the description, in stock order.</param>
public readonly record struct SpellTooltipView(string Name, string Rank, string? Cost,
    string? Range, string? CastTime, string? Cooldown, string Description,
    IReadOnlyList<SpellTooltipRequirement>? Requirements = null);

/// <summary>
/// Build-5875 spell-description token and core tooltip-line law. Unknown tokens remain visible so
/// missing coverage is diagnosable instead of silently corrupting player-facing text.
/// </summary>
public static class SpellTooltipLaw
{
    // The GameTooltip line-stack law reconstructed from build 5875: header/text font objects,
    // the engine-created line inset/gap, double-line separation, and wrapped-line ceiling.
    // Width is still content-measured; WrapWidth is a ceiling, never an unconditional frame width.
    public const float HeaderFontHeight = 14f;
    public const float TextFontHeight = 12f;
    public const float Pad = 10f;
    public const float LineGap = 2f;
    public const float DoubleGap = 40f;
    public const float WrapWidth = 260f;
    public const uint RankColor = 0xff808080; // byte-verified RGB(128,128,128), ImGui ABGR.
    public const uint UnmetColor = 0xff2020ff; // RGB(255,32,32), a requirement the caster misses.
    /// <summary>The floor of the melee row; most bodies' own reach stays under it.</summary>
    public const float MinimumMeleeReach = 5f;

    /// <summary>The yards the melee range row prints: both reaches plus 4/3, at least five.</summary>
    public static float MeleeReach(float casterReach, float? targetReach = null) =>
        MathF.Max(casterReach + (targetReach ?? casterReach) + 4f / 3f, MinimumMeleeReach);

    /// <summary>C printf as the string table uses it: %d, %s, %.Nf and %.Ng, positional or not.</summary>
    public static string Format(string template, params object[] values)
    {
        var result = new StringBuilder(template.Length + 16);
        int next = 0;
        for (int i = 0; i < template.Length; i++)
        {
            if (template[i] != '%' || i + 1 == template.Length) { result.Append(template[i]); continue; }
            if (template[i + 1] == '%') { result.Append('%'); i++; continue; }
            int at = i + 1, number = 0, precision = -1, index = next;
            while (at < template.Length && char.IsAsciiDigit(template[at]))
                number = number * 10 + template[at++] - '0';
            if (at < template.Length && template[at] == '$' && number > 0) { index = number - 1; at++; }
            if (at < template.Length && template[at] == '.')
                for (at++, precision = 0; at < template.Length && char.IsAsciiDigit(template[at]); at++)
                    precision = precision * 10 + template[at] - '0';
            if (at >= template.Length || template[at] is not ('s' or 'd' or 'f' or 'g') ||
                index >= values.Length) { result.Append('%'); continue; }
            double Real() => Convert.ToDouble(values[index], CultureInfo.InvariantCulture);
            result.Append(template[at] switch
            {
                'f' => Real().ToString("F" + (precision < 0 ? 6 : precision), CultureInfo.InvariantCulture),
                'g' => Significant(Real(), precision < 0 ? 6 : precision),
                _ => Convert.ToString(values[index], CultureInfo.InvariantCulture),
            });
            next = index + 1;
            i = at;
        }
        return result.ToString();
    }

    private static string Significant(double value, int digits)
    {
        if (value == 0) return "0";
        int decimals = Math.Clamp(digits - 1 - (int)Math.Floor(Math.Log10(Math.Abs(value))), 0, 15);
        return Math.Round(value, decimals, MidpointRounding.ToEven)
            .ToString("0.###############", CultureInfo.InvariantCulture);
    }

    private static string Text(SpellTooltipFacts? facts, string key, string fallback) =>
        facts?.Strings?.Invoke(key, fallback) ?? fallback;

    /// <summary>
    /// A whole-unit time in its largest unit ("3 min", "2 hours remaining"). The table keeps a
    /// separate _P1 form for the units whose word changes with the count.
    /// </summary>
    public static string UnitTime(string prefix, long milliseconds, bool roundUp,
        Func<string, string, string>? strings, Func<string, bool, string> fallback)
    {
        (string unit, long size) = milliseconds >= 86_400_000 ? ("DAYS", 86_400_000L) :
            milliseconds >= 3_600_000 ? ("HOURS", 3_600_000L) :
            milliseconds >= 60_000 ? ("MIN", 60_000L) : ("SEC", 1_000L);
        long count = roundUp && size != 1_000L
            ? (milliseconds + size - 1) / size : milliseconds / size;
        string key = prefix + "_" + unit, template = "";
        if (count != 1) template = strings?.Invoke(key + "_P1", "") ?? "";
        if (template.Length == 0) template = strings?.Invoke(key, "") ?? "";
        if (template.Length == 0) template = fallback(unit, count != 1);
        return Format(template, count);
    }

    /// <summary>"12 minutes remaining": the last line of a buff with a running timer.</summary>
    public static string TimeRemaining(double seconds, Func<string, string, string>? strings = null) =>
        UnitTime("SPELL_TIME_REMAINING", (long)(Math.Max(0, seconds) * 1000), roundUp: true, strings,
            (unit, plural) => "%d " + unit switch
            {
                "DAYS" => "day", "HOURS" => "hour", "MIN" => "minute", _ => "second",
            } + (plural ? "s" : "") + " remaining");

    /// <summary>"Cooldown remaining: 4 min", on spells with a long cooldown and on items.</summary>
    public static string CooldownRemaining(double seconds, Func<string, string, string>? strings = null) =>
        UnitTime("ITEM_COOLDOWN_TIME", (long)(Math.Max(0, seconds) * 1000), roundUp: true, strings,
            (unit, plural) => "Cooldown remaining: %d " + unit switch
            {
                "DAYS" => plural ? "days" : "day", "HOURS" => plural ? "hrs" : "hour",
                "MIN" => "min", _ => "sec",
            });

    public static Vector2 FrameSize(float contentWidth, float rowStackHeight, float scale) => new(
        MathF.Round(contentWidth + Pad * 2f * scale),
        MathF.Round(rowStackHeight + Pad * 2f * scale));

    public static Vector2 DefaultBottomRightOrigin(Vector2 displaySize, Vector2 frameSize,
        float scale) => new(
            displaySize.X - 13f * scale - frameSize.X,
            displaySize.Y - 70f * scale - frameSize.Y);

    public static Vector2 OwnerRightOrigin(Vector2 ownerMin, Vector2 ownerMax,
        Vector2 frameSize, Vector2 displaySize, float scale)
    {
        Vector2 position = new(ownerMax.X + 4f * scale, ownerMin.Y);
        if (position.X + frameSize.X > displaySize.X - 4f)
            position.X = ownerMin.X - frameSize.X - 4f * scale;
        return ClampOrigin(position, frameSize, displaySize);
    }

    /// <summary>BuffFrame's ANCHOR_BOTTOMLEFT: the tooltip hangs from the button's lower left corner.</summary>
    public static Vector2 OwnerBottomLeftOrigin(Vector2 ownerMin, Vector2 ownerMax,
        Vector2 frameSize, Vector2 displaySize) =>
        ClampOrigin(new(ownerMin.X - frameSize.X, ownerMax.Y), frameSize, displaySize);

    public static Vector2 ClampOrigin(Vector2 position, Vector2 frameSize, Vector2 displaySize)
    {
        position.X = Math.Clamp(position.X, 4f, Math.Max(4f, displaySize.X - frameSize.X - 4f));
        position.Y = Math.Clamp(position.Y, 4f, Math.Max(4f, displaySize.Y - frameSize.Y - 4f));
        return position;
    }

    public static Vector2 LeftTextPosition(Vector2 origin, float y, float scale) =>
        new(origin.X + Pad * scale, y);

    public static Vector2 RightTextPosition(Vector2 origin, Vector2 frameSize, float y,
        float scale) => new(origin.X + frameSize.X - Pad * scale, y);

    public static SpellTooltipView Build(in SpellInfo spell, SpellCatalog catalog, uint casterLevel = 0,
        float castSpeedMultiplier = 1f, SpellRangeRow? rangeOverride = null, SpellTooltipModifierResolver? modifiers = null,
        string? homeAreaName = null, SpellTooltipFacts? facts = null)
    {
        uint level = facts?.Level?.Invoke(spell) ?? casterLevel;
        string? cost = Cost(spell, level, facts);
        string? range = Range(spell, catalog, rangeOverride, facts);
        bool omitCast = spell.Passive || spell.EffectIds?.FirstOrDefault() is 47 or 78;
        string? cast = omitCast ? null : CastTime(spell, level, castSpeedMultiplier, cost is not null, facts);
        uint recovery = Math.Max(spell.RecoveryMs, spell.CategoryRecoveryMs);
        string? cooldown = recovery == 0 ? null : recovery >= 60_000
            ? Format(Text(facts, "SPELL_RECAST_TIME_MIN", "%.3g min cooldown"), recovery / 60_000d)
            : Format(Text(facts, "SPELL_RECAST_TIME_SEC", "%.3g sec cooldown"), recovery / 1000d);
        return new SpellTooltipView(spell.Name, spell.Rank, cost, range, cast, cooldown,
            Substitute(spell.Description, spell, catalog, casterLevel, modifiers, homeAreaName, facts));
    }

    /// <summary>
    /// The cast cell. A spell with no cast time says how it is released instead: with the next swing,
    /// with the ranged weapon's own timer, as a channel, or at once ("cast" only for a mana spell).
    /// </summary>
    private static string CastTime(in SpellInfo spell, uint level, float castSpeed, bool hasCost,
        SpellTooltipFacts? facts)
    {
        int milliseconds = SpellTimingLaw.CastTimeMilliseconds(
            spell with { CastTimeMs = SpellTimingLaw.AuthoredCastTime(spell, level) }, castSpeed);
        if (milliseconds >= 60_000)
            return Format(Text(facts, "SPELL_CAST_TIME_MIN", "%.3g min cast"), milliseconds / 60_000d);
        if (milliseconds > 0)
            return Format(Text(facts, "SPELL_CAST_TIME_SEC", "%.3g sec cast"), milliseconds / 1000d);
        if (!spell.CastTimeNegative)
        {
            if (spell.OnNextSwing) return Text(facts, "SPELL_ON_NEXT_SWING", "Next melee");
            if ((spell.Attributes & 0x2) != 0) return Text(facts, "SPELL_ON_NEXT_RANGED", "Attack speed");
            if ((spell.AttributesEx & 0x44) != 0) return Text(facts, "SPELL_CAST_CHANNELED", "Channeled");
            if (spell.PowerType != 0 || !hasCost)
                return Text(facts, "SPELL_CAST_TIME_INSTANT_NO_MANA", "Instant");
        }
        return Text(facts, "SPELL_CAST_TIME_INSTANT", "Instant cast");
    }

    public static string Substitute(string text, in SpellInfo spell, SpellCatalog catalog,
        uint casterLevel = 0, SpellTooltipModifierResolver? modifiers = null, string? homeAreaName = null,
        SpellTooltipFacts? facts = null)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains('$')) return text;
        var output = new StringBuilder(text.Length + 24);
        double lastValue = 0;
        int i = 0;
        while (i < text.Length)
        {
            if (text[i] != '$') { output.Append(text[i++]); continue; }
            int start = i++;
            // The home token names the actor's saved bind area, not a Spell.dbc value.
            // An unavailable home (including an unreported companion bind) must not
            // display a raw token or invent a destination from the current zone.
            if (i < text.Length && text[i] == 'z')
            {
                output.Append(string.IsNullOrWhiteSpace(homeAreaName) ? "your home" : homeAreaName.Trim());
                i++;
                continue;
            }
            double scale = ReadScale(text, ref i);

            int idStart = i;
            while (i < text.Length && char.IsDigit(text[i])) i++;
            uint reference = 0;
            if (i > idStart) uint.TryParse(text[idStart..i], out reference);
            // Both $/5;123s1 and $123/5;s1 occur in authored 5875 strings.
            if (reference != 0) scale *= ReadScale(text, ref i);

            if (i < text.Length && char.ToLowerInvariant(text[i]) is 'l' or 'g')
            {
                char selector = char.ToLowerInvariant(text[i]);
                int end = text.IndexOf(';', i + 1);
                int split = end < 0 ? -1 : text.IndexOf(':', i + 1, end - i - 1);
                if (split >= 0)
                {
                    string first = text[(i + 1)..split], second = text[(split + 1)..end];
                    output.Append(selector == 'l'
                        ? Math.Abs(lastValue - 1) >= 1e-9 ? second : first
                        : facts is { Female: true } ? second : first);
                    i = end + 1;
                    continue;
                }
            }

            if (i >= text.Length || !char.IsLetter(text[i]))
            { output.Append(text[start..i]); continue; }
            char token = text[i++];
            int slot = 0;
            if (i < text.Length && text[i] is >= '1' and <= '3') slot = text[i++] - '1';

            SpellInfo target = spell;
            if (reference != 0 && !catalog.TryGet(reference, out target))
            { output.Append(text[start..i]); continue; }
            if (TryValue(token, slot, target, catalog, casterLevel, scale, modifiers, facts,
                    out string value, out double numeric))
            { output.Append(value); lastValue = numeric; }
            else output.Append(text[start..i]);
        }
        return output.ToString();
    }

    private static double ReadScale(string text, ref int index)
    {
        if (index >= text.Length || text[index] is not ('/' or '*')) return 1;
        int start = index, cursor = index + 1;
        while (cursor < text.Length && (char.IsDigit(text[cursor]) || text[cursor] == '.')) cursor++;
        if (cursor >= text.Length || text[cursor] != ';' ||
            !double.TryParse(text[(start + 1)..cursor], NumberStyles.Float,
                CultureInfo.InvariantCulture, out double factor) || !double.IsFinite(factor) ||
            (text[start] == '/' && factor == 0)) return 1;
        index = cursor + 1;
        return text[start] == '/' ? 1 / factor : factor;
    }

    /// <summary>
    /// The bounds of an effect's points: base points plus its dice, plus the per-level term counted
    /// from BaseLevel. A rounding effect floors the low bound and ceils the high one; the caster's
    /// talents apply to both before that.
    /// </summary>
    private static (double Min, double Max) Points(in SpellInfo spell, int slot, uint level,
        SpellTooltipModifierResolver? modifiers)
    {
        long delta = Math.Max(0L, (spell.MaxLevel != 0 ? Math.Min(level, spell.MaxLevel) : level) - (long)spell.BaseLevel);
        double real = (double)At(spell.EffectRealPointsPerLevel, slot) * delta;
        long points = At(spell.EffectBasePoints, slot), dice = At(spell.EffectBaseDice, slot);
        double sides = At(spell.EffectDieSides, slot) + Math.Truncate((double)At(spell.EffectDicePerLevel, slot) * delta);
        double min = points + dice + real, max = points + sides * dice + real;
        uint effect = At(spell.EffectIds, slot), aura = At(spell.AuraIds, slot);
        bool areaAura = effect is 6 or 27 or 35 or 119 or 128 or 129;
        bool damage = effect is 2 or 9 or 17 or 31 or 58 or 121 || areaAura && aura is 3 or 15 or 43 or 53 or 89;
        bool rounds = damage || effect is 8 or 10 or 30 or 62 or 67 or 75 ||
            areaAura && aura is 8 or 20 or 21 or 24 or 62 or 63 or 64 or 162;
        if (modifiers is not null)
        {
            void Apply(byte operation, in SpellInfo source)
            {
                SpellModifierTotals totals = modifiers(source, operation);
                min = totals.ApplyFloat((float)min);
                max = totals.ApplyFloat((float)max);
            }
            Apply(8, spell);
            if (damage) Apply((byte)(aura == 3 ? 22 : 0), spell);
            switch (aura)
            {
                case 10 or 103 or 183: Apply(2, spell); break;
                case 31 or 32 or 33 or 58 or 129 or 130 or 171 or 172: Apply(12, spell); break;
                case 138: Apply(23, spell); break;
                case 65: Apply(24, spell); break;
                case 99: Apply(3, spell); break;
            }
        }
        // The client settles both on 1/128 steps, so 1000 at -10% is 900 and not 899.99.
        min = Math.Floor(min * 128 + .5) / 128;
        max = Math.Floor(max * 128 + .5) / 128;
        return rounds ? (Math.Floor(min), Math.Ceiling(max)) : (min, max);
    }

    private static (int Value, bool Whole) Whole(double value)
    {
        double floor = Math.Floor(value), ceiling = Math.Ceiling(value);
        return ceiling - value < .001 ? ((int)ceiling, true) : ((int)floor, value - floor < .001);
    }

    private static string Tenths(double value) => value.ToString("F1", CultureInfo.InvariantCulture);

    private static bool TryValue(char token, int slot, SpellInfo spell, SpellCatalog catalog,
        uint casterLevel, double scale, SpellTooltipModifierResolver? modifiers, SpellTooltipFacts? facts,
        out string value, out double numeric)
    {
        value = ""; numeric = 0;
        SpellModifierTotals Mod(byte operation) => modifiers?.Invoke(spell, operation) ?? default;
        uint level = facts?.Level?.Invoke(spell) ?? casterLevel;
        int ModifiedDuration()
        {
            int authored = SpellTimingLaw.AuthoredDuration(spell, level);
            return authored < 0 ? authored : (int)Math.Clamp(Mod(1).ApplyInteger(authored), 0, int.MaxValue);
        }
        switch (token)
        {
            case 's': case 'S': case 'm': case 'M': case 'o': case 'O':
            {
                (double min, double max) = Points(spell, slot, level, modifiers);
                int stacks = Math.Max(1, facts?.Stacks ?? 1);
                double factor = stacks;
                if (token is 'o' or 'O')
                {
                    uint period = At(spell.EffectAmplitudes, slot);
                    factor *= Math.Max(0, ModifiedDuration()) / (double)(period == 0 ? 5000 : period);
                }
                double lo = Math.Abs(min * factor) * scale, hi = Math.Abs(max * factor) * scale;
                (int loInt, bool loWhole) = Whole(lo);
                (int hiInt, bool hiWhole) = Whole(hi);
                numeric = token == 'm' ? loWhole ? loInt : 2 : hiWhole ? hiInt : 2;
                value = token switch
                {
                    'm' => loWhole ? loInt.ToString() : Tenths(lo),
                    'M' => hiWhole ? hiInt.ToString() : Tenths(hi),
                    _ when min == max => loWhole || token != 'S' ? loInt.ToString() : Tenths(lo),
                    // A fractional spread prints whole numbers around it; $S alone keeps the tenths.
                    'S' when !loWhole || !hiWhole => Format(Text(facts,
                        "SPELL_POINTS_SPREAD_TEMPLATE", "%.1f to %.1f"), lo, hi),
                    _ => Format(Text(facts, "INT_SPELL_POINTS_SPREAD_TEMPLATE", "%d to %d"),
                        loInt, hiWhole ? hiInt : hiInt + 1),
                };
                return true;
            }
            case 'd': case 'D':
                value = Duration(ModifiedDuration(), facts); numeric = Math.Max(0, ModifiedDuration() / 1000d); return true;
            case 't': case 'T':
            {
                // A spell that procs on the server's own tick (ProcFlags bit 0) always reads five seconds.
                long period = (spell.ProcFlags & 1) != 0 ? 5000
                    : Mod(19).ApplyInteger(At(spell.EffectAmplitudes, slot));
                numeric = period / 1000; value = numeric.ToString("0", CultureInfo.InvariantCulture); return true;
            }
            case 'a': case 'A':
            {
                uint index = At(spell.EffectRadiusIndices, slot);
                // The 1.12 formatter emits a numeric zero for an empty/missing radius row. Keeping
                // "$a1" visible is a useful authoring diagnostic, but it is not player-facing law.
                if (!catalog.TryGetRadius(index, out SpellRadiusRow radius))
                { numeric = 0; value = "0"; return true; }
                numeric = Math.Max(0, Mod(SpellModifierStore.Radius).ApplyInteger((long)radius.Radius));
                value = Trim(numeric); return true;
            }
            case 'h': case 'H':
                numeric = Mod(18).ApplyInteger(spell.ProcChance); value = Trim(numeric); return true;
            case 'x': case 'X':
                numeric = Math.Clamp(Mod(17).ApplyInteger(At(spell.EffectChainTargets, slot)), 0, uint.MaxValue); value = numeric.ToString("0", CultureInfo.InvariantCulture); return true;
            case 'e': case 'E':
                numeric = Mod(27).ApplyFloat(At(spell.EffectMultipleValues, slot)); value = Tenths(numeric); return true;
            // The spell's power cost and its cost per second, in raw units as the client prints them.
            case 'c': case 'C':
                numeric = facts?.PowerCost?.Invoke(spell) ?? spell.ManaCost; value = Trim(numeric); return true;
            case 'p': case 'P':
                numeric = CostPerSecond(spell, level); value = Trim(numeric); return true;
            // Build-5875 authored descriptions use these independent fields: charges are not
            // aura stacks, target count is not chain count, and damage multiplier is not the
            // effect's multiple-value field. Cross-spell references share the same decoder.
            case 'n': case 'N':
                numeric = Math.Clamp(Mod(4).ApplyInteger(spell.ProcCharges), 0, uint.MaxValue) * scale; value = Trim(numeric); return true;
            case 'u': case 'U':
                numeric = spell.StackAmount * scale; value = Trim(numeric); return true;
            case 'v': case 'V':
                numeric = spell.MaxTargetLevel * scale; value = Trim(numeric); return true;
            case 'i': case 'I':
                numeric = spell.MaxAffectedTargets * scale; value = Trim(numeric); return true;
            case 'q': case 'Q':
                numeric = At(spell.EffectMiscValues, slot) * scale; value = Trim(numeric); return true;
            case 'b': case 'B':
                numeric = Math.Truncate(At(spell.EffectPointsPerComboPoint, slot) * scale); value = Trim(numeric); return true;
            case 'f':
                numeric = At(spell.EffectDamageMultipliers, slot) * scale; value = Tenths(numeric); return true;
            case 'F':
                numeric = Math.Round(At(spell.EffectDamageMultipliers, slot) * scale, MidpointRounding.AwayFromZero);
                value = Trim(numeric); return true;
            case 'r': case 'R':
                if (!catalog.TryGetRange(spell.RangeIndex, out SpellRangeRow range)) return false;
                numeric = (range.Melee || range.Max <= 0 ? range.Max : Math.Max(0, Mod(SpellModifierStore.Range).ApplyFloat(range.Max))) * scale; value = Trim(numeric); return true;
            default: return false;
        }
    }

    private static long CostPerSecond(in SpellInfo spell, uint level) => spell.ManaPerSecond +
        spell.ManaPerSecondPerLevel * Math.Max(0L, (long)level - spell.BaseLevel);

    private static string? Cost(in SpellInfo spell, uint level, SpellTooltipFacts? facts)
    {
        // Rage is stored in tenths, happiness in thousandths; an unlisted power is health.
        (string key, string word, uint divisor) = spell.PowerType switch
        {
            0 => ("MANA_COST", "Mana", 1u), 1 => ("RAGE_COST", "Rage", 10u),
            2 => ("FOCUS_COST", "Focus", 1u), 3 => ("ENERGY_COST", "Energy", 1u),
            4 => ("HAPPINESS_COST", "Happiness", 1000u), _ => ("HEALTH_COST", "Health", 1u),
        };
        long cost = spell.ManaCost / divisor, perSecond = CostPerSecond(spell, level) / divisor;
        if (perSecond > 0) return Format(Text(facts, key + "_PER_TIME",
            "%d " + word + ", plus %d per sec"), cost, perSecond);
        if (cost > 0) return Format(Text(facts, key, "%d " + word), cost);
        return spell.ManaCostPercent > 0
            ? $"{spell.ManaCostPercent}% of base {(spell.PowerType == SpellResourceLaw.HealthPower ? "health" : "mana")}"
            : null;
    }

    private static string? Range(in SpellInfo spell, SpellCatalog catalog, SpellRangeRow? rangeOverride,
        SpellTooltipFacts? facts)
    {
        // A next-swing attack has no reach of its own; AttributesEx3 bit 30 withholds the cell by hand.
        if (spell.OnNextSwing || (spell.AttributesEx3 & 0x4000_0000) != 0) return null;
        SpellRangeRow range;
        if (rangeOverride is { } overridden) range = overridden;
        else if (!catalog.TryGetRange(spell.RangeIndex, out range)) return null;
        if (range.Melee) range = range with { Min = 0, Max = facts?.MeleeReach ?? MinimumMeleeReach };
        if (range.Max <= 0) return null;
        static string Yards(float value) => Math.Round((double)value, MidpointRounding.ToEven)
            .ToString("0", CultureInfo.InvariantCulture);
        return Format(Text(facts, "SPELL_RANGE", "%s yd range"),
            range.Min > 0 ? $"{Yards(range.Min)}-{Yards(range.Max)}" : Yards(range.Max));
    }

    private static string Duration(int milliseconds, SpellTooltipFacts? facts)
    {
        if (milliseconds <= 0) return Text(facts, "SPELL_DURATION_UNTIL_CANCELLED", "until cancelled");
        (string unit, double size, string word) = milliseconds < 60_000 ? ("SEC", 1_000d, "sec") :
            milliseconds < 3_600_000 ? ("MIN", 60_000d, "min") :
            milliseconds < 86_400_000 ? ("HOURS", 3_600_000d, "hrs") : ("DAYS", 86_400_000d, "days");
        double amount = milliseconds / size;
        if (amount - Math.Truncate(amount) >= .01)
            return Format(Text(facts, "SPELL_DURATION_" + unit, "%.2f " + word), amount);
        return UnitTime("INT_SPELL_DURATION", milliseconds, roundUp: false, facts?.Strings,
            (_, plural) => "%d " + (word == "hrs" && !plural ? "hour" : word));
    }

    private static string Trim(double value) => Math.Abs(value - Math.Round(value)) < 1e-7
        ? Math.Round(value).ToString(CultureInfo.InvariantCulture)
        : value.ToString("0.#", CultureInfo.InvariantCulture);
    private static int At(int[]? values, int index) => values is not null && index < values.Length ? values[index] : 0;
    private static uint At(uint[]? values, int index) => values is not null && index < values.Length ? values[index] : 0;
    private static float At(float[]? values, int index) => values is not null && index < values.Length ? values[index] : 0;
}
