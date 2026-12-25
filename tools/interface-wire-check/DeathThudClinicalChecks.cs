using MSUIClient;
using MSUIClient.Formats;
using MSUIClient.World.Units;

/// <summary>A body hitting the ground: the mark in the death clip, the kit by size and ground, and
/// the jolt of the big ones.</summary>
internal static class DeathThudClinicalChecks
{
    public static void Run()
    {
        var model = new M2Model();
        model.Sequences.Add(new M2Sequence { AnimationId = 1, StartTimestamp = 1000, EndTimestamp = 3000, Flags = 1 });
        model.Events.Add(new M2EventMarker { Identifier = "$DTH", Times = [1900] });
        var death = new M2Animator.Clip { SequenceIndex = 0, AnimationId = 1, DurationSeconds = 2f, Looping = false };
        Check(CreatureAnimationSoundLaw.CrossedVocalEvents(model, death, .8, 1).SequenceEqual(["$DTH"]) &&
              CreatureAnimationSoundLaw.CrossedVocalEvents(model, death, 1, 60).Count == 0,
            "the death clip's body-fall mark must be heard once");

        string root = ClientConfig.FindRepoRoot();
        string voices = SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop", "Scene", "GameLoop.CreatureVoices.cs"));
        string thuds = SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop", "Scene", "GameLoop.DeathThuds.cs"));
        int at = voices.IndexOf("PlayDeathThud(rootGuid", StringComparison.Ordinal);
        Check(at > 0 && at < voices.IndexOf("_creatureVoices.TryGet((uint)displayId", StringComparison.Ordinal) &&
              thuds.Contains("CameraShakeLaw.Falloff", StringComparison.Ordinal) &&
              CameraShakeLaw.Falloff(5f) == 1f && CameraShakeLaw.Falloff(30f) is > 0f and < 1f &&
              CameraShakeLaw.Falloff(70f) == 0f,
            "the thud is unwired, needs a creature voice row, or shakes across the zone");

        if (ScenerySoundClinicalChecks.OpenArchives() is not { } mpq) return;
        DeathThudCatalog catalog = DeathThudCatalog.Load(mpq)
            ?? throw new InvalidDataException("DeathThudLookups.dbc missing");
        FootstepCatalog footsteps = FootstepCatalog.Load(mpq)!;
        SoundEntriesCatalog kits = SoundEntriesCatalog.Load(mpq)!;
        SpellVisualCatalog visuals = SpellVisualCatalog.Load(mpq)!;
        DbcFile displays = DbcFile.Parse(mpq.ReadFile(CreatureDisplayInfoTable.MpqPath)!)!;
        uint[] ids = Enumerable.Range(0, displays.RecordCount).Select(row => displays.GetUInt(row, 0)).ToArray();
        uint OfSize(int size) => ids.First(id => catalog.TrySizeClass(id, out int own) && own == size);
        uint small = OfSize(0), large = OfSize(3), huge = OfSize(4);
        Check(catalog.Count == 45 && catalog.Kit(small, 1, 0f) == 907 && catalog.Kit(small, 1, 1f) == 1266 &&
              catalog.Kit(huge, 6, 0f) == 928 && catalog.Kit(huge, 6, 1f) == 1269 &&
              catalog.Kit(large, 5, 0f) == 926 && catalog.Kit(large, 4, 0f) == 924,
            "thud by size, ground and water drifted");
        Check(catalog.Kit(small, 1, 2.5f) == 0 && catalog.Kit(small, 99, 0f) == 0 &&
              catalog.Kit(small, 2, 1f) == 0 && catalog.Kit(uint.MaxValue, 1, 0f) == 0,
            "a sunk body, unknown ground or unknown display must be silent, with no substitute");
        Check(footsteps.TryTerrainSound(0, out uint ground) && catalog.Kit(small, ground, 0f) != 0 &&
              kits.TryGet(catalog.Kit(small, ground, 0f), out SoundEntry thud) && !thud.Looping &&
              thud.Variants.Any(variant => mpq.ReadFile(variant.Path) is not null),
            "a small body on open ground makes no sound");
        uint[] shakes = ids.Select(catalog.ShakeFor).Where(id => id != 0).Distinct().ToArray();
        Check(shakes.Length > 0 && shakes.All(id => visuals.TryGetCameraShakeRow(id, out CameraShakeInfo wave) &&
                  wave.Duration > 0 && wave.Amplitude > 0) && ids.Count(id => catalog.ShakeFor(id) == 0) > ids.Length / 2,
            "big bodies must jolt the camera and ordinary ones must not");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
