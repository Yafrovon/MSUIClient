using MSUIClient.Formats;

namespace MSUIClient.Net;

/// <summary>Pure build-5875 melee outcome-to-sound-slot decisions.</summary>
public static class MeleeSoundLaw
{
    public static bool NoContact(CombatMeleeSwing swing) =>
        (swing.HitInfo & 0x10u) != 0 || swing.VictimState is 2 or 6 or 7 or 8;

    public static bool Defended(uint victimState) => victimState is 3 or 5;

    public static uint MissKit(uint weaponSubclass) =>
        weaponSubclass is 1 or 5 or 6 or 8 or 10 or 17 ? 7081u : 7080u;

    public static int TargetSlot(uint impactType) => impactType switch
    {
        1 => 8, 2 => 7, 3 => 9, _ => 0,
    };

    public static int DefenseSlot(uint victimState, bool victimWooden) =>
        victimState == 3 ? (victimWooden ? 6 : 5) : 3;

    /// <summary>The victim's hurt sound for this kind of hit. An empty column is silence: nothing else
    /// stands in for it.</summary>
    public static uint InjuryKit(in CreatureVoice voice, uint hitInfo) =>
        (hitInfo & 0x8000u) != 0 ? voice.InjuryCrushingSound
            : (hitInfo & 0x80u) != 0 ? voice.InjuryCriticalSound : voice.InjurySound;

    /// <summary>
    /// Does the victim cry out? Always at a critical or crushing blow; at an ordinary hit 60 % of the
    /// time for a creature and 30 % for a player. <paramref name="roll"/> is a full 32-bit draw, scaled
    /// to 0..100 inclusive.
    /// </summary>
    public static bool InjurySounds(uint hitInfo, bool victimIsPlayer, uint roll) =>
        (hitInfo & 0x8080u) != 0 || (victimIsPlayer ? 30u : 60u) >= (101ul * roll >> 32);
}
