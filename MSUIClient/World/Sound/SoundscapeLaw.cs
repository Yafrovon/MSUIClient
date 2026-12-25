namespace MSUIClient.World.Sound;

/// <summary>
/// Which ambience bed plays, when the next piece of zone music is due, and how loud the finished
/// mix is while the window is in the background.
/// </summary>
public static class SoundscapeLaw
{
    public const string GhostBedName = "Ghost (DONOTRENAME)";
    public const string UnderwaterBedName = "Underwater (DONOTRENAME)";

    /// <summary>
    /// The one ambience kit for this moment: a ghost hears the spirit world wherever it is, a head
    /// under water hears water, outdoor weather replaces the zone's bed. Zero is silence.
    /// </summary>
    public static uint AmbienceKit(bool ghost, uint ghostKit, bool submerged, uint underwaterKit,
        bool interior, uint weatherKit, uint zoneKit)
    {
        if (ghost) return ghostKit;
        if (submerged) return underwaterKit;
        return !interior && weatherKit != 0 ? weatherKit : zoneKit;
    }

    /// <summary>Going under and coming up is a cut; every other change is a crossfade.</summary>
    public static bool SwapsAtOnce(uint desiredKit, uint playingKit, uint underwaterKit) =>
        underwaterKit != 0 && (desiredKit == underwaterKit || playingKit == underwaterKit);

    public enum MusicEnd
    {
        /// <summary>The track played to its end.</summary>
        Finished,
        /// <summary>Its file is missing or unreadable; another variant of the set may exist.</summary>
        BadFile,
        /// <summary>The device or the mix had no room for it just now.</summary>
        Refused,
        /// <summary>The set has nothing playable for this time of day.</summary>
        NothingToPlay,
    }

    public const double RefusedRetrySeconds = .25;
    public const double NothingToPlayRetrySeconds = 1;

    /// <summary>
    /// When the next track of the zone starts. Only a track that was really heard earns the
    /// authored silence; a pick that never sounded is replaced at once, and a set that is empty by
    /// night keeps being asked so it comes back by day.
    /// </summary>
    public static double NextTrackAt(MusicEnd end, double now, double silenceSeconds) => end switch
    {
        MusicEnd.Finished => now + silenceSeconds,
        MusicEnd.BadFile => now,
        MusicEnd.Refused => now + RefusedRetrySeconds,
        _ => now + NothingToPlayRetrySeconds,
    };

    /// <summary>1.12 falls silent when its window loses focus; the option keeps it sounding.</summary>
    public static float OutputGain(bool focused, bool soundInBackground) =>
        focused || soundInBackground ? 1f : 0f;
}
