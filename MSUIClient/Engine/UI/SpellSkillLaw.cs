using MSUIClient.Formats;

namespace MSUIClient.Engine.UI;

/// <summary>
/// Whose skill a spell scales by in 1.12's tooltips. A spell that needs a weapon follows the skill
/// of the weapon in hand (Swords, Bows), found through the proficiency spell of that weapon kind;
/// everything else follows its own line.
/// </summary>
public static class SpellSkillLaw
{
    /// <summary>Main hand, off hand, ranged: the order the hands are searched in.</summary>
    public static readonly int[] HandSlots = [15, 16, 17];

    private const uint TargetsItem = 0x10;
    private const uint IgnoreWeaponSkill = 0x0800_0000;
    private const uint WeaponEffect = 25;

    public static bool FollowsWeapon(in SpellInfo spell) =>
        spell.EquippedItemClass == 2 && spell.EquippedItemSubclassMask != 0 &&
        (spell.Targets & TargetsItem) == 0 && (spell.AttributesEx2 & IgnoreWeaponSkill) == 0 &&
        spell.EffectIds?.FirstOrDefault() != WeaponEffect;

    /// <summary>
    /// The spell whose skill line and level cap apply. <paramref name="weaponInHand"/> gives the
    /// weapon subclass at a hand slot, or null for an empty hand, a shield or an unknown item.
    /// </summary>
    public static SpellInfo SkillSpell(in SpellInfo spell, SpellCatalog spells, Func<int, uint?> weaponInHand)
    {
        if (!FollowsWeapon(spell)) return spell;
        foreach (int slot in HandSlots)
            if (weaponInHand(slot) is { } subclass and < 32 &&
                (spell.EquippedItemSubclassMask & (1u << (int)subclass)) != 0 &&
                spells.TryGet(spells.WeaponSkillSpell(subclass), out SpellInfo proficiency))
                return proficiency;
        return spell;
    }

    /// <summary>
    /// Which hands a disarmed player is left with: the main hand is hidden while it holds a weapon,
    /// the off hand while only that one does. The ranged slot stays.
    /// </summary>
    public static uint? HandWhileDisarmed(int slot, Func<int, uint?> weaponInHand) => slot switch
    {
        15 => null,
        16 when weaponInHand(15) is null => null,
        _ => weaponInHand(slot),
    };
}
