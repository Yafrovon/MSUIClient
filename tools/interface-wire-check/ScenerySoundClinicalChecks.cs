using System.Numerics;
using System.Reflection;
using MSUIClient;
using MSUIClient.Formats;
using MSUIClient.World.Doodads;
using MSUIClient.World.Sound;
using Law = MSUIClient.World.Sound.AudioVoicePriorityLaw;

/// <summary>Campfires, lamps, waterfalls and engines: what the models ask for, which few of them
/// sound, and that a fight never pays for it.</summary>
internal static class ScenerySoundClinicalChecks
{
    public static void Run()
    {
        TimelineReadsTheMarks();
        StockModelsSpeak();
        PoolKeepsAFewSteadyLoops();
        CombatIsNeverStarved();
        Wiring();
    }

    private static void TimelineReadsTheMarks()
    {
        var model = new M2Model();
        model.Sequences.Add(new M2Sequence { AnimationId = 0, StartTimestamp = 1000, EndTimestamp = 3000 });
        model.Sequences.Add(new M2Sequence { AnimationId = 1, StartTimestamp = 4000, EndTimestamp = 5000, Flags = 1 });
        Mark("$DSL", 10, 1500); Mark("$DSL", 11, 2500); Mark("$DSE", 0, 4500);
        Mark("$DSO", 20, 1000, 2000); Mark("$SND", 21, 4000);
        DoodadSoundTimeline timeline = DoodadSoundTimeline.Build(model)
            ?? throw new InvalidDataException("a model with sound marks has no timeline");
        uint At(int clip, double clock, uint held = 0) => timeline.LoopAt(clip, clock, new(0, held, default)).Kit;
        Check(At(0, .4) == 0 && At(0, .4, held: 7) == 7 && At(0, .6) == 10 && At(0, 1.6) == 11,
            "a loop must start at its mark, not before, and hold until the next");
        Check(At(0, 2.1) == 11 && At(0, 2.6) == 10,
            "a looping clip must carry its last loop over the seam");
        Check(At(1, .4, held: 11) == 11 && At(1, .6, held: 11) == 0 && At(1, 99, held: 11) == 0,
            "only the end mark may end a loop");

        int Cues(int clip, double from, double to)
        {
            var into = new List<DoodadSoundTimeline.Cue>();
            timeline.Crossed(clip, from, to, into);
            return into.Count;
        }
        Check(Cues(0, -1e-9, .1) == 1 && Cues(0, 0, .9) == 0 && Cues(0, .9, 1.1) == 1 &&
              Cues(0, 1.9, 2.1) == 1 && Cues(0, 0, 1000) == 2 && Cues(1, -1e-9, 5) == 1 && Cues(1, 5, 90) == 0,
            "a one-shot must play once per pass, and a stall must not replay the backlog");
        Check(DoodadSoundTimeline.Build(new M2Model()) is null, "a silent model must cost nothing");

        void Mark(string id, uint kit, params uint[] times) =>
            model.Events.Add(new M2EventMarker { Identifier = id, Data = kit, Times = [.. times] });
    }

    private static void StockModelsSpeak()
    {
        if (OpenArchives() is not { } mpq) return;
        SoundEntriesCatalog kits = SoundEntriesCatalog.Load(mpq)
            ?? throw new InvalidDataException("SoundEntries.dbc missing");
        MethodInfo parse = typeof(M2Model).Assembly.GetType("MSUIClient.Formats.M2Reader", true)!
            .GetMethod("Parse", [typeof(byte[])])!;
        int loops = 0;
        var named = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        M2Model? zeppelin = null;
        foreach (string file in mpq.ListedFiles().Where(file =>
                     file.StartsWith("world", StringComparison.OrdinalIgnoreCase) &&
                     (file.EndsWith(".m2", StringComparison.OrdinalIgnoreCase) ||
                      file.EndsWith(".mdx", StringComparison.OrdinalIgnoreCase))))
        {
            M2Model? model;
            try { model = mpq.ReadFile(file) is { } bytes ? (M2Model?)parse.Invoke(null, [bytes]) : null; }
            catch (TargetInvocationException) { continue; }
            if (model is null || DoodadSoundTimeline.Build(model) is not { } timeline) continue;
            string name = Path.GetFileNameWithoutExtension(file.Replace('\\', '/'));
            if (name.Equals("zepanimation", StringComparison.OrdinalIgnoreCase)) zeppelin = model;
            uint kit = timeline.LoopAt(Math.Max(0, model.TryFindSequenceIndexByAnimationId(0)), 1e4, default).Kit;
            if (kit == 0) continue;
            loops++;
            named[name] = kit;
        }
        Check(loops > 150, $"only {loops} stock world models hum in their idle clip");
        Check(named.Values.Contains(3347u) && named.Values.Contains(3378u) &&
              named.Values.Any(kit => kit is 3791 or 3792),
            "campfire, street lamp or waterfall is silent again");
        Check(named.Values.Distinct().Count(kit => kits.TryGet(kit, out SoundEntry entry) &&
                  entry.CutoffDistance > 0) > 40,
            "the loops the models name must be real kits with a reach");

        // 08-34: the engine is authored in the flying clip and ends when the ship has stopped.
        Check(zeppelin is not null, "the zeppelin's engine model is missing");
        DoodadSoundTimeline engine = DoodadSoundTimeline.Build(zeppelin!)!;
        int Clip(int animation) => zeppelin!.Sequences.FindIndex(sequence => sequence.AnimationId == animation);
        DoodadSoundTimeline.Loop flying = engine.LoopAt(Clip(ShipPropLaw.Moving), 1000, default);
        DoodadSoundTimeline.Loop stopping = engine.LoopAt(Clip(ShipPropLaw.Stop), .001, flying);
        Check(flying.Kit == 5457 && engine.LoopAt(Clip(ShipPropLaw.Start), 1.5, default).Kit == 5457 &&
              stopping.Kit is 0 or 5457 &&
              engine.LoopAt(Clip(ShipPropLaw.Stop), 1000, flying).Kit == 0 &&
              engine.LoopAt(Clip(ShipPropLaw.Stand), .1, flying).Kit == 0,
            "the zeppelin engine must run from cast-off to the end of the docking clip");
    }

    private sealed class FakeVoices : ISceneryVoices
    {
        public readonly Dictionary<long, (uint Kit, float Gain)> Live = [];
        public readonly HashSet<uint> Broken = [];
        public readonly HashSet<long> Bad = [];
        public int Starts, Pushes;
        public long Start(uint kit)
        {
            Starts++;
            if (Broken.Contains(kit)) Bad.Add(Starts); else Live[Starts] = (kit, 0f);
            return Starts;
        }
        public void SetMix(long voice, float gain, float pan) { Pushes++; Live[voice] = (Live[voice].Kit, gain); }
        public void Stop(long voice) => Live.Remove(voice);
        public bool IsLive(long voice) => Live.ContainsKey(voice);
        public bool FailedForGood(long voice) => Bad.Contains(voice);
    }

    private static void PoolKeepsAFewSteadyLoops()
    {
        var voices = new FakeVoices();
        var pool = new SceneryLoopPool(voices, id => id == 999 ? null : new(1f, 5f, 40f));
        double now = 0;
        Vector3 ear = Vector3.Zero;
        (uint, Vector3)[] sources = [];
        void Pass(double seconds)
        {
            for (double end = now + seconds; now < end - 1e-9; now += .05)
            {
                if ((int)Math.Round(now / .05) % 5 == 0) pool.Choose(now, ear, sources);
                pool.Update(now, ear, 0f, 1f);
            }
        }

        // Ten kits in range: four sound, the four nearest.
        sources = Enumerable.Range(1, 10).Select(i => ((uint)i, new Vector3(4f + i * 2f, 0, 0))).ToArray();
        Pass(5);
        Check(pool.VoiceCount == SceneryLoopPool.MaxSounding &&
              pool.Sounding.Order().SequenceEqual([1u, 2u, 3u, 4u]),
            "the loudest four kits must sound and no more");

        // Pacing between two almost equally loud sources: nothing restarts.
        int starts = voices.Starts;
        for (int step = 0; step < 40; step++)
        {
            ear = new Vector3(step % 2 == 0 ? .4f : -.4f, 0, 0);
            Pass(.25);
        }
        Check(voices.Starts == starts, $"pacing on the spot restarted {voices.Starts - starts} loop(s)");
        ear = Vector3.Zero;

        // On the edge of hearing: it starts inside its reach, stays to the very end of it.
        voices = new(); pool = new(voices, _ => new(1f, 5f, 40f)); now = 0;
        sources = [(5, new Vector3(38f, 0, 0))];
        Pass(1);
        Check(voices.Starts == 0, "a loop must not start on the outermost edge, where it would flap");
        sources = [(5, new Vector3(34f, 0, 0))];
        Pass(1);
        for (int step = 0; step < 20; step++) { sources = [(5, new Vector3(step % 2 == 0 ? 35f : 39f, 0, 0))]; Pass(.25); }
        Check(voices.Starts == 1, "walking along the edge restarted the loop");

        // Leaving fades for three seconds; coming back in time keeps the same voice.
        sources = [];
        Pass(1.5);
        Check(pool.VoiceCount == 1, "a loop must fade, not stop dead");
        sources = [(5, new Vector3(20f, 0, 0))];
        Pass(1);
        Check(voices.Starts == 1 && pool.VoiceCount == 1, "a returning loop must pick up its old voice");
        sources = [];
        Pass(4);
        Check(pool.VoiceCount == 0 && voices.Live.Count == 0, "a loop out of range must release its voice");

        // Stolen by a fight: it waits before it asks again. A missing file is asked for once.
        sources = [(5, new Vector3(5f, 0, 0))];
        Pass(1);
        starts = voices.Starts;
        voices.Live.Clear();
        Pass(1.5);
        Check(voices.Starts == starts, "a loop that lost its voice must not fight for it");
        Pass(1.5);
        Check(voices.Starts == starts + 1, "a loop that lost its voice must come back");
        voices.Broken.Add(6);
        sources = [(6, new Vector3(5f, 0, 0))];
        starts = voices.Starts;
        Pass(10);
        Check(voices.Starts == starts + 1, "a kit with a missing file must not be retried for ever");

        // Standing still costs nothing.
        sources = [(5, new Vector3(20f, 0, 0))];
        Pass(5);
        int pushes = voices.Pushes;
        Pass(5);
        Check(voices.Pushes == pushes, "a steady loop must not be pushed to the mixer every frame");
    }

    private enum Scenery { None, Ours, AsWorldSound, AsUnitSound }

    /// <summary>
    /// Forty units fighting for a minute beside twenty campfires, through the mixer's own admission
    /// rule. Every combat cue that is heard without the scenery must be heard with it.
    /// </summary>
    private static void CombatIsNeverStarved()
    {
        HashSet<int> quiet = Fight(Scenery.None, out _);
        HashSet<int> ours = Fight(Scenery.Ours, out int scenery);
        Check(quiet.Count > 500 && quiet.IsSubsetOf(ours) && scenery > 0,
            $"scenery cost the fight {quiet.Except(ours).Count()} of {quiet.Count} sounds");
        // The fixture bites: scenery classed as anything the mixer knew before does cost sounds.
        Check(quiet.Except(Fight(Scenery.AsWorldSound, out _)).Any() &&
              quiet.Except(Fight(Scenery.AsUnitSound, out _)).Any(),
            "the synthetic fight is too quiet to prove anything");
        // Scenery alone may use its own slots only.
        var full = Enumerable.Range(1, Law.SceneryVoices)
            .Select(id => new Law.LiveVoice(id, Law.Rank.Scenery, .5f, id)).ToArray();
        Check(!Law.Admit(full, Law.Rank.Scenery, .6f, out _) &&
              Law.Admit(full, Law.Rank.OtherLoop, .01f, out long none) && none == 0,
            "scenery has no cap of its own");
        Check(Law.Classify(Law.SceneryCategory, 0, 787, true) == Law.Rank.Scenery &&
              Law.Classify(Law.SceneryCategory, 787, 787, false) == Law.Rank.Scenery &&
              !Law.MayReplace(Law.Rank.OtherLoop, 0f, Law.Rank.Scenery, 1f),
            "scenery must never outrank anything, whoever owns it");
    }

    private static HashSet<int> Fight(Scenery kind, out int sceneryHeard)
    {
        const ulong me = 787;
        var random = new Random(20261224);
        var voices = new Dictionary<long, (Law.LiveVoice Voice, long EndsAt)>();
        var heard = new HashSet<int>();
        long nextId = 1;
        int cue = 0;
        sceneryHeard = 0;
        var fires = new long[20];
        Start(Law.Rank.Bed, .4f, 0, long.MaxValue);
        Start(Law.Rank.Bed, .6f, 0, long.MaxValue);
        for (long ms = 0; ms < 60_000; ms += 50)
        {
            foreach (long id in voices.Where(pair => pair.Value.EndsAt <= ms).Select(pair => pair.Key).ToArray())
                voices.Remove(id);
            if (kind != Scenery.None)
                for (int fire = 0; fire < fires.Length; fire++)
                {
                    if (fires[fire] != 0 && voices.ContainsKey(fires[fire])) continue;
                    Law.Rank rank = kind switch
                    {
                        Scenery.Ours => Law.Classify(Law.SceneryCategory, 0, me, true),
                        Scenery.AsWorldSound => Law.Classify("sfx", 0, me, true),
                        _ => Law.Classify("sfx", (ulong)(9000 + fire), me, true),
                    };
                    fires[fire] = Start(rank, .8f, ms, long.MaxValue);
                    if (fires[fire] != 0) sceneryHeard++;
                }
            for (int unit = 0; unit < 40; unit++)
            {
                ulong owner = unit == 0 ? me : (ulong)(100 + unit);
                // The random stream must not depend on what was admitted.
                bool acts = random.NextDouble() < .05, loops = random.NextDouble() < .4;
                float gain = .05f + (float)random.NextDouble() * .75f;
                long lasts = 400 + random.Next(1600);
                if (!acts) continue;
                cue++;
                if (Start(Law.Classify("spell", owner, me, loops), gain, ms, ms + lasts) != 0) heard.Add(cue);
            }
        }
        return heard;

        long Start(Law.Rank rank, float gain, long at, long endsAt)
        {
            if (!Law.Admit(voices.Values.Select(entry => entry.Voice), rank, gain, out long victim)) return 0;
            if (victim != 0) voices.Remove(victim);
            long id = nextId++;
            voices[id] = (new(id, rank, gain, at), endsAt);
            return id;
        }
    }

    private static void Wiring()
    {
        string root = ClientConfig.FindRepoRoot();
        string runtime = Source("GameLoop", "Scene", "GameLoop.ScenerySounds.cs");
        string sound = Source("GameLoop", "Scene", "GameLoop.Sound.cs");
        string renderer = Source("World", "Doodads", "DoodadRenderer.cs");
        Check(sound.Contains("UpdateScenerySounds(now, listenerPosition, listenerYaw);", StringComparison.Ordinal) &&
              sound.Contains("ResetScenerySounds();", StringComparison.Ordinal) &&
              renderer.Contains("model.SoundTimeline = DoodadSoundTimeline.Build(m2);", StringComparison.Ordinal) &&
              runtime.Contains("CreatorInWorld", StringComparison.Ordinal) &&
              runtime.Contains("SceneryGatherSeconds", StringComparison.Ordinal),
            "scenery sounds are unwired, ungated in Creator Mode, or scan every frame");
        string Source(params string[] path) =>
            SourceText.Read(Path.Combine([root, "MSUIClient", .. path]));
    }

    internal static MpqMount? OpenArchives()
    {
        string data = Path.Combine(ClientConfig.FindRepoRoot(), "GameData", "Data");
        return Directory.Exists(data) ? new MpqMount(data) : null;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
