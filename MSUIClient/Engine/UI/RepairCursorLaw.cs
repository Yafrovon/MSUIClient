namespace MSUIClient.Engine.UI;

/// <summary>When the merchant's repair cursor is put away without the repair button.</summary>
public static class RepairCursorLaw
{
    /// <summary>
    /// A right press in the world puts it away, and so does another targeting cursor taking the
    /// pointer. Both are edges: a button or a cursor that was already there does not count.
    /// </summary>
    public static bool Dropped(bool worldRightDown, bool worldRightWasDown,
        bool targetingArmed, bool targetingWasArmed) =>
        worldRightDown && !worldRightWasDown || targetingArmed && !targetingWasArmed;
}
