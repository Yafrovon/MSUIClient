namespace MSUIClient.Engine.UI;

/// <summary>
/// Which mouse buttons belong to the world. Stock 1.12 gives a press to whatever was under the
/// pointer when the button went down: the world frame starts steering, an interface frame keeps
/// the click to itself until the button comes up again.
/// </summary>
public static class WorldPointerLaw
{
    /// <summary>
    /// The next owned state of one button. A press that began in the world stays the world's even
    /// when the drag crosses a window; a press that began on a window never reaches the world,
    /// because ImGui keeps claiming the pointer for as long as that press is held.
    /// </summary>
    public static bool Next(bool down, bool owned, bool overInterface) =>
        down && (owned || !overInterface);

    /// <summary>
    /// Whether a wheel tick goes to the world. HUD art that has nothing to scroll is transparent
    /// to the wheel, so the camera still zooms with the pointer over an action bar. The Command
    /// View keeps its own rule: there the wheel never reaches the rig through the interface.
    /// </summary>
    public static bool WheelReachesWorld(bool overInterface, bool hudLetsWheelThrough,
        bool freeSelectMode) =>
        !overInterface || hudLetsWheelThrough && !freeSelectMode;
}
