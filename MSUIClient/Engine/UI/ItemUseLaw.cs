namespace MSUIClient.Engine.UI;

/// <summary>
/// What the build-5875 client refuses or asks by itself before CMSG_USE_ITEM goes out, in its
/// order: the item's requirements, the shapeshift form, then the bind-on-use question.
/// </summary>
public static class ItemUseLaw
{
    public const uint BondingOnUse = 3;
    public const string CantUse = "ERR_CANT_USE_ITEM";
    public const string NeedsProficiency = "ERR_PROFICIENCY_NEEDED";
    public const string Shapeshifted = "ERR_NO_ITEMS_WHILE_SHAPESHIFTED";

    // SpellShapeshiftForm.dbc flags1.
    private const uint FormIsStance = 0x1, FormUsesItems = 0x8, FormUsesEquipment = 0x40;

    /// <summary>What the acting body has. A null value is not known yet and refuses nothing.</summary>
    public readonly record struct Actor(uint Level, byte Race, byte Class, bool Proficient,
        uint? SkillValue, bool? KnowsRequiredSpell, byte? HonorRank, byte? ReputationRank);

    public readonly record struct Needs(uint Level, int Races, int Classes, uint SkillRank,
        bool Spell, uint HonorRank, uint ReputationRank);

    public static string? RequirementRefusal(in Needs item, in Actor actor)
    {
        if (actor.Level == 0) return null;
        if (item.Level > actor.Level) return CantUse;
        if (!InMask(item.Classes, actor.Class) || !InMask(item.Races, actor.Race)) return CantUse;
        if (!actor.Proficient) return NeedsProficiency;
        if (actor.SkillValue is { } skill && skill < item.SkillRank) return CantUse;
        if (item.Spell && actor.KnowsRequiredSpell == false) return CantUse;
        if (item.HonorRank != 0 && actor.HonorRank is { } honor && honor < item.HonorRank) return CantUse;
        if (item.ReputationRank != 0 && actor.ReputationRank is { } standing &&
            standing < item.ReputationRank) return CantUse;
        return null;
    }

    private static bool InMask(int mask, byte id) =>
        mask == -1 || id is > 0 and <= 32 && (unchecked((uint)mask) & (1u << (id - 1))) != 0;

    /// <summary>Stances are forms that do not count. A form row can allow every item, or worn ones.</summary>
    public static bool FormRefusesItems(byte form, uint? formFlags, bool equippable) =>
        form != 0 && formFlags is { } flags && (flags & (FormIsStance | FormUsesItems)) == 0 &&
        !((flags & FormUsesEquipment) != 0 && equippable);

    public static bool AsksToBind(uint bonding, bool bound) => bonding == BondingOnUse && !bound;
}
