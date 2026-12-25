namespace MSUIClient.Engine.UI;

/// <summary>How long the last step of a login load may wait before it stops waiting.</summary>
public static class WorldLoadLimitLaw
{
    /// <summary>Slow collision builds may still finish well after the phase watchdog, so an arrival
    /// spot with nothing under it is given this long before the login is called off.</summary>
    public const double SupportSeconds = 90;
    public const double AppearanceSeconds = 30;

    public static bool GiveUpOnSupport(bool networked, bool worldportPending, double seconds) =>
        networked && !worldportPending && seconds > SupportSeconds;

    /// <summary>A body whose look never arrives is shown as far as it got rather than never.</summary>
    public static bool WaitForAppearance(bool ready, double seconds) =>
        !ready && seconds <= AppearanceSeconds;
}
