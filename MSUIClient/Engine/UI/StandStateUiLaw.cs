namespace MSUIClient.Engine.UI;

/// <summary>
/// Benilla/1.12 posture law. These are the only client-volunteered stand states accepted by
/// VMaNGOS, and posture emotes must route through CMSG_STANDSTATECHANGE rather than the ordinary
/// CMSG_TEXT_EMOTE path (the server deliberately does not apply those state emotes for us).
/// </summary>
public static class StandStateUiLaw
{
    public const byte Stand = 0;
    public const byte Sit = 1;
    public const byte Sleep = 3;
    public const byte Kneel = 8;

    public static byte? ResolveCommand(string command) => command.ToLowerInvariant() switch
    {
        "/stand" => Stand,
        "/sit" => Sit,
        "/sleep" or "/lay" => Sleep,
        "/kneel" => Kneel,
        _ => null,
    };

    public static bool IsClientState(uint state) => state is Stand or Sit or Sleep or Kneel;

    /// <summary>What the body is doing when a change of posture is asked for.</summary>
    public readonly record struct Gate(bool Mounted, bool OnTaxi, bool ReadsDead, bool Channelling,
        bool Casting, bool Translating, bool Turning, bool Swimming);

    /// <summary>
    /// 1.12's one posture gate (0x5ed430): the X key, the posture emotes and the AFK sit all pass it,
    /// and a refusal is silent. Mounted, flying, dead, channelling or casting refuses even standing up;
    /// otherwise standing is always allowed, the rest not while moving or swimming, sleep not while turning.
    /// </summary>
    public static bool Refused(Gate body, byte state)
    {
        if (body.Mounted || body.OnTaxi || body.ReadsDead || body.Channelling || body.Casting) return true;
        if (state == Stand) return false;
        return body.Translating || body.Swimming || (state == Sleep && body.Turning);
    }

    /// <summary>The looping pose AnimationData id for a descriptor stand-state.</summary>
    public static int LoopAnimation(byte state) => state switch
    {
        Sit => 97,
        Sleep => 100,
        4 => 102, // chair low
        5 => 103, // chair medium
        6 => 104, // chair high
        Kneel => 115,
        _ => 0,
    };
}
