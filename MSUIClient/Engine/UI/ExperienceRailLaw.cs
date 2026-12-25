namespace MSUIClient.Engine.UI;

/// <summary>What the strip along the top of the main action bar shows.</summary>
public enum ExperienceRail
{
    Experience,
    /// <summary>Below the level cap with a watched faction: its bar rides on top of the XP bar.</summary>
    ExperienceUnderReputation,
    /// <summary>At the cap with a watched faction: its bar takes the XP bar's place.</summary>
    Reputation,
    /// <summary>At the cap with nothing watched: plain dwarf trim, no bar at all.</summary>
    MaxLevel,
}

/// <summary>ReputationWatchBar_Update's choice between the XP bar, the watched reputation and the
/// level-cap trim, and the numbers the reputation bar shows.</summary>
public static class ExperienceRailLaw
{
    /// <summary>How far the bars above the main bar rise to clear a reputation bar riding on the XP bar.</summary>
    public const float StackedRise = 9f;
    public const float StackedHeight = 8f;
    public const float SlotHeight = 13f;

    public static ExperienceRail Choose(uint level, bool watching) =>
        level >= UnitFrameUiLaw.MaxPlayerLevel
            ? watching ? ExperienceRail.Reputation : ExperienceRail.MaxLevel
            : watching ? ExperienceRail.ExperienceUnderReputation : ExperienceRail.Experience;

    public static bool ShowsExperience(ExperienceRail rail) =>
        rail is ExperienceRail.Experience or ExperienceRail.ExperienceUnderReputation;

    /// <summary>Progress inside the current rank, the way the bar and its text count it.</summary>
    public static (int Value, int Maximum, float Fraction) Progress(int standing, int floor, int ceiling)
    {
        int maximum = Math.Max(1, ceiling - floor), value = Math.Clamp(standing - floor, 0, maximum);
        return (value, maximum, (float)value / maximum);
    }

    /// <summary>TextStatusBar's own wording, shared by every bar that can carry its numbers.</summary>
    public static string BarText(string prefix, long value, long maximum) =>
        prefix.Length == 0 ? $"{value} / {maximum}" : $"{prefix} {value} / {maximum}";
}
