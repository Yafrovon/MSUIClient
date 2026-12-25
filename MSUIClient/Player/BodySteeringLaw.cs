namespace MSUIClient.Player;

/// <summary>How the keys and the mouse turn into steering of the driven body.</summary>
public static class BodySteeringLaw
{
    /// <summary>A jump is one press. Holding the key neither repeats it nor saves it for the landing.</summary>
    public static bool JumpPressed(bool down, bool wasDown) => down && !wasDown;

    /// <summary>
    /// The right-drag turns a standing body only. One that sits, sleeps or kneels keeps its facing
    /// and the camera swings round it, until it stands up or walks off.
    /// </summary>
    public static bool MouseTurnsBody(byte standState, bool translating) =>
        standState == 0 || translating;
}
