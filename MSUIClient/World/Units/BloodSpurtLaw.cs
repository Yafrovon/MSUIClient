using System.Numerics;
using MSUIClient.Net;

namespace MSUIClient.World.Units;

/// <summary>When a melee hit draws blood, from which side of the body, and how much of it at once.</summary>
public static class BloodSpurtLaw
{
    public const string Stage = "BLOOD";
    /// <summary>Violence levels: 0 none, 1 green for everybody, 2 the creature's own colour.</summary>
    public const int DefaultViolence = 2;
    /// <summary>Spurts alive at once, and the camera distance past which none are made.</summary>
    public const int MaximumLive = 24;
    public const float MaximumDistance = 60f;

    private const uint HitConnected = 0x2, HitCrushing = 0x2000;
    private const uint VictimWounded = 1, VictimInterrupted = 4;

    public static int Violence(int stored) => stored is >= 0 and <= 2 ? stored : DefaultViolence;

    public static bool Bleeds(CombatMeleeSwing swing) =>
        (swing.HitInfo & HitConnected) != 0 && swing.Damage > 0 &&
        swing.VictimState is VictimWounded or VictimInterrupted;

    /// <summary>Only a crushing blow throws the large spurt; a critical hit does not.</summary>
    public static bool Large(CombatMeleeSwing swing) => (swing.HitInfo & HitCrushing) != 0;

    /// <summary>True when the attacker stands in the half circle the victim faces, or is not known.</summary>
    public static bool FromFront(Vector3 victim, float victimYaw, Vector3? attacker) =>
        attacker is not { } from ||
        MathF.Cos(victimYaw) * (from.X - victim.X) + MathF.Sin(victimYaw) * (from.Y - victim.Y) >= 0f;

    public static ushort Attachment(bool front) => (ushort)(front ? 15 : 16);

    /// <summary>The unit the player drives or has selected always shows; the rest share the limit.</summary>
    public static bool Allowed(bool watched, int live, float cameraDistance) =>
        cameraDistance <= MaximumDistance && (watched || live < MaximumLive);
}
