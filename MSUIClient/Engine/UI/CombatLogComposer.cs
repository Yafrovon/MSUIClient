using System.Text;
using MsgType = MSUIClient.Engine.UI.ChatFrameLaw.MsgType;

namespace MSUIClient.Engine.UI;

/// <summary>What a line says besides its two units.</summary>
public record struct CombatLogFills()
{
    public string Spell = "";
    /// <summary>A school with no name leaves the line out; -1 is a line without one.</summary>
    public int School = -1;
    public long Amount;
    public uint Power = uint.MaxValue;
    public long SecondAmount;
    public string Text = "";
    public uint Item;
    public uint Absorbed;
    public int Resisted;
    public uint Blocked;
    public bool Glancing, Crushing;
}

/// <summary>One line, decided but not yet worded.</summary>
public readonly record struct CombatLogLine(MsgType Type, CombatLogFamily Family, int Variant,
    ulong Subject, ulong Object, CombatLogFills Fills);

/// <summary>The names a line needs. An unknown one answers false until <c>force</c>.</summary>
public interface ICombatLogNames
{
    bool TryUnit(ulong guid, bool force, out string name);
    bool TryItem(uint entry, bool force, out string name);
}

/// <summary>
/// Words combat-log lines from the player's own GlobalStrings. Each template is looked up and cut
/// into its pieces once, so a line costs one string and no parsing.
/// </summary>
public sealed class CombatLogComposer(Func<string, string?> globalString)
{
    private sealed record Template(string[] Text, int[] Arguments, CombatLogSlot[] Slots);

    private readonly Dictionary<int, Template?> _templates = [];
    private readonly Dictionary<string, string?> _words = new(StringComparer.Ordinal);
    private readonly string?[] _schools = new string?[7];
    private readonly StringBuilder _line = new(256);

    /// <summary>Words one line. False means a name is still missing; true with no text means 1.12
    /// has no such sentence.</summary>
    public bool TryCompose(in CombatLogLine line, ICombatLogNames names, bool force, out string? text)
    {
        text = null;
        Template? template = Lookup(line.Family, line.Variant);
        if (template is null) return true;
        CombatLogFills fills = line.Fills;
        string? school = fills.School < 0 ? "" : School(fills.School);
        if (school is null) return true;
        string? power = "";
        if (Array.IndexOf(template.Slots, CombatLogSlot.Power) >= 0)
        {
            power = CombatLogLaw.PowerKey(fills.Power) is { } key ? Word(key) : null;
            if (power is null) return true;
        }

        // Every name first: a line that has to wait has built nothing yet.
        string subject = "", target = "", item = "";
        bool ready = true;
        foreach (CombatLogSlot slot in template.Slots)
            switch (slot)
            {
                case CombatLogSlot.Subject when subject.Length == 0:
                    ready &= names.TryUnit(line.Subject, force, out subject);
                    break;
                case CombatLogSlot.Object when target.Length == 0:
                    ready &= names.TryUnit(line.Object, force, out target);
                    break;
                case CombatLogSlot.Item:
                    ready &= names.TryItem(fills.Item, force, out item);
                    break;
            }
        if (!ready) return false;

        _line.Clear();
        for (int piece = 0; piece < template.Text.Length; piece++)
        {
            _line.Append(template.Text[piece]);
            if (piece >= template.Arguments.Length || template.Arguments[piece] >= template.Slots.Length)
                continue;
            switch (template.Slots[template.Arguments[piece]])
            {
                case CombatLogSlot.Subject: _line.Append(subject); break;
                case CombatLogSlot.Object: _line.Append(target); break;
                case CombatLogSlot.Spell: _line.Append(fills.Spell); break;
                case CombatLogSlot.Amount: _line.Append(fills.Amount); break;
                case CombatLogSlot.School: _line.Append(school); break;
                case CombatLogSlot.Power or CombatLogSlot.SecondPower: _line.Append(power); break;
                case CombatLogSlot.SecondAmount: _line.Append(fills.SecondAmount); break;
                case CombatLogSlot.Text: _line.Append(fills.Text); break;
                case CombatLogSlot.Item: _line.Append(item); break;
            }
        }
        if (fills.Glancing) _line.Append(Word("GLANCING_TRAILER"));
        if (fills.Crushing) _line.Append(Word("CRUSHING_TRAILER"));
        if (fills.Resisted > 0) Trailer("RESIST_TRAILER", fills.Resisted);
        else if (fills.Resisted < 0) Trailer("VULNERABLE_TRAILER", -(long)fills.Resisted);
        if (fills.Blocked != 0) Trailer("BLOCK_TRAILER", fills.Blocked);
        if (fills.Absorbed != 0) Trailer("ABSORB_TRAILER", fills.Absorbed);
        text = _line.ToString();
        return true;
    }

    private void Trailer(string key, long amount)
    {
        if (Word(key) is not { } template) return;
        int at = template.IndexOf("%d", StringComparison.Ordinal);
        if (at < 0) { _line.Append(template); return; }
        _line.Append(template, 0, at).Append(amount).Append(template, at + 2, template.Length - at - 2);
    }

    private string? School(int school) => school >= _schools.Length ? null :
        _schools[school] ??= Word($"SPELL_SCHOOL{school}_NAME");

    private string? Word(string key)
    {
        if (!_words.TryGetValue(key, out string? word)) _words[key] = word = globalString(key);
        return word;
    }

    private Template? Lookup(CombatLogFamily family, int variant)
    {
        int key = family.Index * CombatLogFamily.Variants + variant;
        if (_templates.TryGetValue(key, out Template? template)) return template;
        return _templates[key] = globalString(family.Key(variant)) is { } source
            ? Parse(source, family.Arguments(variant)) : null;
    }

    /// <summary>Cuts a Lua format into its literal text and the argument after each piece.</summary>
    private static Template Parse(string source, CombatLogSlot[] slots)
    {
        var text = new List<string>();
        var arguments = new List<int>();
        var piece = new StringBuilder();
        int next = 0;
        for (int i = 0; i < source.Length; i++)
        {
            if (source[i] != '%' || i + 1 == source.Length) { piece.Append(source[i]); continue; }
            if (source[i + 1] == '%') { piece.Append('%'); i++; continue; }
            int at = i + 1, number = 0;
            while (at < source.Length && char.IsAsciiDigit(source[at]))
                number = number * 10 + source[at++] - '0';
            bool placed = at < source.Length && source[at] == '$' && number > 0;
            if (placed) at++;
            if (at >= source.Length || source[at] is not ('s' or 'd')) { piece.Append('%'); continue; }
            int argument = placed ? number - 1 : next;
            next = argument + 1;
            text.Add(piece.ToString());
            piece.Clear();
            arguments.Add(argument);
            i = at;
        }
        text.Add(piece.ToString());
        return new([.. text], [.. arguments], slots);
    }
}
