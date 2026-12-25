namespace MSUIClient.World.Sound;

/// <summary>
/// Whose /laugh is heard. The text line reaches everyone nearby; the voice belongs to you and the
/// people in your own party. A raid member of another group, a stranger, a creature and an ignored
/// player stay silent.
/// </summary>
public static class EmoteVoiceLaw
{
    public static bool Audible(ulong emoter, ulong sessionPlayer, ulong drivenBody,
        bool inOwnParty, bool ignored) =>
        emoter != 0 && !ignored &&
        (emoter == sessionPlayer || emoter == drivenBody || inOwnParty);

    /// <summary>Emotes.dbc EmoteSpecProc of a state held in UNIT_NPC_EMOTESTATE; only those rows
    /// use their event sound, on the model's own $ESD mark.</summary>
    public const uint HeldState = 2;

    public static uint StateSound(uint specProc, uint eventSoundId) =>
        specProc == HeldState ? eventSoundId : 0;
}
