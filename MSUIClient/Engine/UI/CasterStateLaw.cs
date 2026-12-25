using MSUIClient.Formats;

namespace MSUIClient.Engine.UI;

/// <summary>
/// What the acting body is doing when a spell is pressed. Every field defaults to "nothing in the
/// way": an input the client cannot read must not refuse a cast the server would accept.
/// </summary>
public readonly record struct CasterState(
    bool DeadOrGhost = false,
    uint UnitFlags = 0,
    byte StandState = 0,
    bool Moving = false,
    int CastTimeMs = 0,
    bool NotStealthed = false,
    bool Indoors = false,
    bool HasPet = false,
    bool HasCharm = false,
    bool MissingEquipment = false,
    bool MissingAmmo = false);

/// <summary>
/// The caster-state refusals 1.12 answers before a spell is sent, in the reference's order. The
/// result is a build-5875 SpellCastResult code (<see cref="MSUIClient.Net.SpellCastResultNames"/>).
/// The shapeshift test sits between the two halves, so callers run it there.
/// </summary>
public static class CasterStateLaw
{
    public const uint Silenced = 0x2000, Pacified = 0x2_0000, Stunned = 0x4_0000;
    public const uint InCombat = 0x8_0000, Confused = 0x40_0000, Fleeing = 0x80_0000;

    public const byte AffectingCombat = 0x00, AlreadyHaveCharm = 0x04, AlreadyHaveSummon = 0x05;
    public const byte CasterDead = 0x13, EquippedItemClass = 0x19, MainHand = 0x1A, OffHand = 0x1B;
    public const byte MovingRefusal = 0x2E, NotStanding = 0x3E, NoAmmo = 0x43, NoMountsAllowed = 0x4B;
    public const byte OnlyOutdoors = 0x55, OnlyStealthed = 0x57;

    /// <summary>Health 0, or the ghost flag: a released player has 1 health.</summary>
    public static bool DeadOrGhost(bool isDead, bool isPlayer, uint playerFlags) =>
        isDead || isPlayer && (playerFlags & 0x10) != 0;

    public static bool CastableWhileDead(in SpellInfo spell) => (spell.Attributes & 0x0080_0000) != 0;

    /// <summary>Everything, for a caller with no shapeshift step of its own (the button state).</summary>
    public static byte? Refusal(in SpellInfo spell, in CasterState caster) =>
        BeforeForm(spell, caster) ?? AfterForm(spell, caster);

    public static byte? BeforeForm(in SpellInfo spell, in CasterState caster)
    {
        if (caster.DeadOrGhost && !CastableWhileDead(spell)) return CasterDead;
        if (NeedsNoPet(spell) && (caster.HasPet || caster.HasCharm))
            return caster.HasPet ? AlreadyHaveSummon : AlreadyHaveCharm;
        if (CrowdControl(spell, caster) is { } control) return control;
        // 0 = standing; 7 = the dead pose, which feigning and castable-while-dead spells keep.
        if (caster.StandState is not (0 or 7) && (spell.Attributes & 0x0800_0000) == 0)
            return NotStanding;
        return RefusedWhileMoving(spell, caster) ? MovingRefusal : null;
    }

    public static byte? AfterForm(in SpellInfo spell, in CasterState caster)
    {
        if ((spell.Attributes & 0x0002_0000) != 0 && caster.NotStealthed) return OnlyStealthed;
        if ((spell.Attributes & 0x1000_0000) != 0 && (caster.UnitFlags & InCombat) != 0)
            return AffectingCombat;
        if ((spell.Attributes & 0x8000) != 0 && caster.Indoors)
            return AppliesMount(spell) ? NoMountsAllowed : OnlyOutdoors;
        if (caster.MissingEquipment)
            return (spell.AttributesEx3 & 0x400) != 0 ? MainHand
                : (spell.AttributesEx3 & 0x0100_0000) != 0 ? OffHand : EquippedItemClass;
        return caster.MissingAmmo && NeedsAmmo(spell) ? NoAmmo : null;
    }

    // Stun, confusion, fear, silence, pacify: the live core's order (Spell::CheckCasterAuras),
    // including its rule that a stun only stops an instant or a cast that a stun interrupts.
    private static byte? CrowdControl(in SpellInfo spell, in CasterState caster)
    {
        if ((spell.AttributesEx3 & 0x2000_0000) != 0 || GrantsImmunity(spell)) return null;
        uint flags = caster.UnitFlags;
        if ((flags & Stunned) != 0 && (caster.CastTimeMs == 0 || (spell.InterruptFlags & 0x4) != 0))
            return 0x64;
        if ((flags & Confused) != 0) return 0x16;
        if ((flags & Fleeing) != 0) return 0x1E;
        if ((flags & Silenced) != 0 && spell.PreventionType == 1) return 0x60;
        return (flags & Pacified) != 0 && spell.PreventionType == 2 ? (byte)0x5A : null;
    }

    /// <summary>
    /// Divine Shield, the PvP trinkets, Will of the Forsaken: a spell that purges what it makes the
    /// caster immune to may be cast out of that very state. Which auras hold the caster is the
    /// server's to compare, so any such spell passes here.
    /// </summary>
    public static bool GrantsImmunity(in SpellInfo spell) =>
        (spell.AttributesEx & 0x8000) != 0 &&
        spell.AuraIds?.Any(static aura => aura is 37 or 38 or 39 or 40 or 41 or 42 or 77 or 147) == true;

    private static bool RefusedWhileMoving(in SpellInfo spell, in CasterState caster) =>
        caster.Moving && !spell.AutoRepeat && spell.MovementInterrupts &&
        (caster.CastTimeMs > 0 ||
         (spell.AttributesEx & 0x44) != 0 && spell.MovementInterruptsChannel);

    // Effects 28 and 56 summon a controlled pet, 55 tames one; auras 6 and 2 charm or possess.
    private static bool NeedsNoPet(in SpellInfo spell) => (spell.AttributesEx & 0x1) == 0 &&
        (spell.EffectIds?.Any(static effect => effect is 28 or 55 or 56) == true ||
         spell.AuraIds?.Any(static aura => aura is 2 or 6) == true);

    /// <summary>The shots whose ammunition the core counts before the cast.</summary>
    public static bool NeedsAmmo(in SpellInfo spell) => (spell.Attributes & 0x2) != 0 &&
        spell.EffectIds?.Any(static effect => effect is 17 or 58) == true;

    private static bool AppliesMount(in SpellInfo spell)
    {
        if (spell.EffectIds is null || spell.AuraIds is null) return false;
        for (int i = 0; i < Math.Min(spell.EffectIds.Length, spell.AuraIds.Length); i++)
            if (spell.EffectIds[i] == 6 && spell.AuraIds[i] == 78) return true;
        return false;
    }

    /// <summary>Whether one worn item answers a spell's equipment demand.</summary>
    public static bool FitsEquipment(in SpellInfo spell, uint itemClass, uint itemSubclass) =>
        spell.EquippedItemClass == (int)itemClass &&
        (spell.EquippedItemSubclassMask == 0 ||
         itemSubclass < 32 && (spell.EquippedItemSubclassMask & (1u << (int)itemSubclass)) != 0);

    /// <summary>The demand is on the caster's own gear, not on an item the spell is aimed at.</summary>
    public static bool DemandsEquipment(in SpellInfo spell) =>
        spell.EquippedItemClass is 2 or 4 && (spell.Targets & 0x1010) == 0 && spell.Id != 13419;
}
