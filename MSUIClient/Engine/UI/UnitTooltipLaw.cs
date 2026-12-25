using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient.Engine.UI;

/// <summary>The facts behind the unit tooltip's extra lines. Words come from the player's GlobalStrings.</summary>
public static class UnitTooltipLaw
{
    public const uint TypeFlagTameable = 0x1, TypeFlagNoFactionLine = 0x10;
    public const uint DynamicFlagStudied = 0x10, PlayerFlagContestedPvp = 0x100;
    public const uint SkinningSkill = 393;
    private const uint BeastType = 1, SummonGuardian = 42;

    public delegate string Strings(string key, string fallback);

    /// <summary>
    /// Whose unit this is: "Bob's Pet" for a beast, "'s Minion" for the rest, unless the spell that
    /// made it summons a guardian or an object. A charmer outranks a creator.
    /// </summary>
    public static string OwnerKey(bool charmed, uint creatureType, uint creatingEffect)
    {
        if (!charmed)
            switch (creatingEffect)
            {
                case SummonGuardian: return "UNITNAME_TITLE_GUARDIAN";
                case 50 or 74 or (>= 87 and <= 90) or (>= 104 and <= 107): return "UNITNAME_TITLE_CREATION";
            }
        return creatureType == BeastType ? "UNITNAME_TITLE_PET" : "UNITNAME_TITLE_MINION";
    }

    public static string OwnerLine(string key, string owner, Strings strings) =>
        SpellTooltipLaw.Format(strings(key, key switch
        {
            "UNITNAME_TITLE_PET" => "%s's Pet",
            "UNITNAME_TITLE_GUARDIAN" => "%s's Guardian",
            "UNITNAME_TITLE_CREATION" => "%s's Creation",
            _ => "%s's Minion",
        }), owner);

    /// <summary>"Private Bob": a rank of 0 or one without a title leaves the plain name.</summary>
    public static string RankedName(string name, string? title, Strings strings) =>
        string.IsNullOrEmpty(title) ? name
            : SpellTooltipLaw.Format(strings("UNIT_PVP_NAME", "%s %s"), title, name);

    /// <summary>
    /// The reaction whose colour the name takes; 0 is plain white. A player's name (or a
    /// player's pet) is coloured by who may attack whom, a creature's by its reaction.
    /// </summary>
    public static int NameReaction(bool playerControlled, int reaction, bool attacksUs, bool weAttack, bool pvp) =>
        !playerControlled ? reaction
        : attacksUs ? weAttack ? 2 : 0
        : weAttack ? 4
        : pvp ? 6 : 0;

    /// <summary>What skinning a creature of this level asks for.</summary>
    public static uint SkinningRequired(int level) => level switch
    {
        <= 10 => 1,
        < 20 => (uint)((5 * level - 50) * 2),
        _ => (uint)(5 * level),
    };

    /// <summary>"Skinnable" in the difficulty colours, red for a body that cannot skin.</summary>
    public static GameTooltipTextTone SkinnableTone(int level, uint skill) =>
        skill == 0 ? GameTooltipTextTone.Red : LockTooltipLaw.SkillTone(SkinningRequired(level), (int)skill);

    /// <summary>
    /// A creature under Beast Lore: what the server shows of it only then. <paramref name="abilities"/>
    /// is null for a creature that cannot be tamed.
    /// </summary>
    public static string[] StudiedLines(ObjectFields fields, string diet,
        IReadOnlyList<string>? abilities, Strings strings)
    {
        string Line(string key, string fallback, params object[] values) =>
            SpellTooltipLaw.Format(strings(key, fallback), values);
        int low = (int)fields.MinDamage, high = (int)MathF.Ceiling(fields.MaxDamage);
        var lines = new List<string>
        {
            low == high ? Line("SINGLE_DAMAGE_TEMPLATE", "%d Damage", low)
                : Line("DAMAGE_TEMPLATE", "%d - %d Damage", low, high),
            Line("ARMOR_TEMPLATE", "%d Armor", Math.Max(0, fields.Resistance(0))),
            Line("HP_TEMPLATE", "%d Health", fields.Health),
        };
        for (int school = 1; school < 7; school++)
            if (fields.Resistance(school) is > 0 and var resistance)
                lines.Add(Line("RESISTANCE_TEMPLATE", "%d %s", resistance,
                    strings($"RESISTANCE{school}_NAME", "Resistance")));
        if (diet.Length > 0) lines.Add(Line("PET_DIET_TEMPLATE", "Diet: %s", diet));
        lines.Add(abilities is null ? strings("NOT_TAMEABLE", "Cannot be Tamed") : strings("TAMEABLE", "Tameable"));
        if (abilities is { Count: > 0 })
            lines.Add(Line("PET_SPELLS_TEMPLATE", "Tamed Abilities: %s", string.Join(", ", abilities)));
        return [.. lines];
    }
}

/// <summary>
/// Players whose name the server would not give. Each new sighting (a new world object for the same
/// player) may ask once more; the same sighting never does.
/// </summary>
public sealed class PlayerNameRefusals
{
    private readonly Dictionary<ulong, object?> _sightings = [];

    public void Refuse(ulong guid, object? sighting) => _sightings[guid] = sighting;

    public bool AskAgain(ulong guid, object sighting)
    {
        if (!_sightings.TryGetValue(guid, out object? refusedAt) || ReferenceEquals(refusedAt, sighting)) return false;
        _sightings.Remove(guid);
        return true;
    }
}
