namespace MSUIClient.World.Units;

/// <summary>
/// A reflected spell turns back at its caster and ends there with the outcome the server sent along
/// with the reflection: 0 is a hit, anything else is how the caster in turn escaped it.
/// </summary>
public static class SpellReflectLaw
{
    public const byte Reflected = 11;
    /// <summary>The victim states whose clips are Dodge and ShieldBlock.</summary>
    public const uint Dodges = 2, Blocks = 5;

    public static bool TurnsBack(bool missed, byte reason) => missed && reason == Reflected;

    public static bool HitsCaster(byte? outcome) => outcome is 0;

    /// <summary>What the caster does about a returning spell that does not hit; 0 for nothing.</summary>
    public static uint CasterReaction(byte? outcome) => outcome switch
    {
        null or 0 or 1 or 3 or 6 => 0u,
        5 => Blocks,
        _ => Dodges,
    };

    /// <summary>The way back at the spell's own speed. None for a spell that lands at once.</summary>
    public static double FlightSeconds(float distance, float speed) =>
        speed > 0f && float.IsFinite(distance) ? Math.Max(0f, distance) / speed : 0d;
}
