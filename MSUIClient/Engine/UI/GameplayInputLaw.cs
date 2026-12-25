namespace MSUIClient.Engine.UI;

/// <summary>Separates text/modal input ownership from ordinary focused UI controls.</summary>
public static class GameplayInputLaw
{
    public static bool BlocksMovement(bool wantsKeyboard, bool wantsTextInput,
        bool settingsModalOpen, bool bindingCaptureActive)
    {
        // ImGui sets wantsKeyboard for focused buttons as well as editors.  Buttons must not
        // interrupt locomotion; text entry and explicit modal capture still must.
        _ = wantsKeyboard;
        return wantsTextInput || settingsModalOpen || bindingCaptureActive;
    }

    /// <summary>
    /// Whether the movement keys held before the interface took the keyboard stay held. Stock 1.12
    /// lets a text box take new key presses only, so a running character keeps running while its
    /// player types. The settings window and a key capture own the keyboard outright.
    /// </summary>
    public static bool KeepsHeldMovement(bool wantsTextInput, bool settingsModalOpen,
        bool bindingCaptureActive) =>
        wantsTextInput && !settingsModalOpen && !bindingCaptureActive;
}
