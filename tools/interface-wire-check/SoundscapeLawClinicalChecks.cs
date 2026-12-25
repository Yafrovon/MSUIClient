using System.Reflection;
using MSUIClient;
using MSUIClient.Engine;
using MSUIClient.Formats;
using MSUIClient.World.Sound;
using End = MSUIClient.World.Sound.SoundscapeLaw.MusicEnd;

/// <summary>The ghost's and the diver's beds, zone music with missing files, and the mix while the
/// window is in the background.</summary>
internal static class SoundscapeLawClinicalChecks
{
    public static void Run()
    {
        const uint ghost = 4160, water = 4209, rain = 8533, zone = 3100;
        uint Bed(bool isGhost = false, bool under = false, bool indoors = false, uint weather = 0) =>
            SoundscapeLaw.AmbienceKit(isGhost, ghost, under, water, indoors, weather, zone);
        Check(Bed() == zone && Bed(isGhost: true) == ghost && Bed(isGhost: true, under: true) == ghost &&
              Bed(isGhost: true, indoors: true, weather: rain) == ghost,
            "a released spirit must hear the spirit world, not the zone");
        Check(Bed(under: true, weather: rain) == water && Bed(weather: rain) == rain &&
              Bed(indoors: true, weather: rain) == zone,
            "underwater, outdoor weather or the zone bed lost its place");
        Check(SoundscapeLaw.SwapsAtOnce(water, zone, water) && SoundscapeLaw.SwapsAtOnce(zone, water, water) &&
              !SoundscapeLaw.SwapsAtOnce(ghost, zone, water) && !SoundscapeLaw.SwapsAtOnce(zone, 0, 0),
            "only the water surface cuts; the spirit world fades in");

        Check(SoundscapeLaw.NextTrackAt(End.Finished, 100, 300) == 400 &&
              SoundscapeLaw.NextTrackAt(End.BadFile, 100, 300) == 100 &&
              SoundscapeLaw.NextTrackAt(End.Refused, 100, 300) is > 100 and < 101 &&
              SoundscapeLaw.NextTrackAt(End.NothingToPlay, 100, 300) is > 100 and <= 105,
            "only a track that was heard may be followed by the zone's silence");

        Check(SoundscapeLaw.OutputGain(true, false) == 1f && SoundscapeLaw.OutputGain(true, true) == 1f &&
              SoundscapeLaw.OutputGain(false, true) == 1f && SoundscapeLaw.OutputGain(false, false) == 0f &&
              new GameSettings.AudioSettings().SoundInBackground,
            "Sound in Background must be on by default and mute only an unfocused window");
        var levels = ((int On, int Muted, int Restored))typeof(SpatialAudioLaw).Assembly
            .GetType("MSUIClient.World.Sound.SharedWaveOutMixer", throwOnError: true)!
            .GetMethod("OutputGainFixture", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null)!;
        Check(levels.On > 5000 && levels.Muted == 0 && Math.Abs(levels.Restored - levels.On) < 300,
            $"muting the output must silence it and keep the voices running: {levels}");

        string root = ClientConfig.FindRepoRoot();
        string soundscape = SourceText.Read(Path.Combine(root, "MSUIClient", "World", "Sound", "WorldSoundscape.cs"));
        string runtime = SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop", "Scene", "GameLoop.Sound.cs"));
        Check(soundscape.Contains("SoundscapeLaw.AmbienceKit(Ghost,", StringComparison.Ordinal) &&
              soundscape.Contains("SoundscapeLaw.NextTrackAt(end, now, silence)", StringComparison.Ordinal) &&
              soundscape.Contains("_mixer.TakeStartFailure(voice)", StringComparison.Ordinal) &&
              runtime.Contains("_entities.TryGet(ControlledGuid, out WorldEntity listenerBody)", StringComparison.Ordinal) &&
              runtime.Contains("SoundscapeLaw.OutputGain(_window.IsFocused", StringComparison.Ordinal),
            "the soundscape does not follow its law, or the ghost is not the driven body");

        if (ScenerySoundClinicalChecks.OpenArchives() is not { } mpq) return;
        var library = new SoundKitLibrary(mpq);
        foreach (string name in new[] { SoundscapeLaw.GhostBedName, SoundscapeLaw.UnderwaterBedName })
            Check(library.TryGet(name, out SoundEntry bed) && bed.Variants.Count > 0 &&
                  mpq.ReadFile(bed.Variants[0].Path) is not null, $"'{name}' does not play");
        // The Crossroads: one file of four exists. The old rule spent a full silence on each miss.
        Check(library.TryGet(7097u, out SoundEntry crossroads), "the Crossroads music kit is gone");
        bool[] exists = crossroads.Variants.Select(variant => mpq.ReadFile(variant.Path) is not null).ToArray();
        Check(exists.Count(there => there) is > 0 and < 4, "the Crossroads kit no longer misses files");
        double clock = 0;
        var left = exists.ToList();
        while (left.Remove(false)) clock = SoundscapeLaw.NextTrackAt(End.BadFile, clock, 300);
        Check(left.Count > 0 && clock < 1, $"the Crossroads wait {clock:F0} s for music that exists");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
