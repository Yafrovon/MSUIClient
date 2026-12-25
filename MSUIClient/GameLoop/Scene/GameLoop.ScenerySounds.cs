using System.Numerics;
using MSUIClient.Formats;
using MSUIClient.World.Doodads;
using MSUIClient.World.Sound;

namespace MSUIClient;

/// <summary>
/// Campfires, street lamps, waterfalls, windmills, zeppelin engines: the sounds placed models carry
/// in their own animation. They sit at the very bottom of the mix (AudioVoicePriorityLaw.Scenery).
/// </summary>
public sealed partial class GameLoop
{
    private SceneryLoopPool? _sceneryLoops;
    private double _sceneryNextGatherAt;
    private readonly Dictionary<uint, DoodadRenderer.SceneryLoop> _sceneryNearest = [];
    private readonly List<DoodadRenderer.SceneryCue> _sceneryCues = [];
    private readonly Dictionary<uint, double> _sceneryCueLastAt = [];
    /// <summary>A gameobject's display sound that is authored as a loop, held until its next state.</summary>
    private readonly Dictionary<ulong, uint> _gameObjectLoops = [];
    private const double SceneryGatherSeconds = .25;
    private const double SceneryCueRepeatSeconds = .1;

    private void UpdateScenerySounds(double now, Vector3 listener, float listenerYaw)
    {
        float amp = _audioMixer?.CategoryAmp(AudioVoicePriorityLaw.SceneryCategory) ?? 0f;
        // Creator Mode's stage stays as quiet as its author left it.
        if (_doodads is null || _soundKits is null || _audioMixer is not { Audible: true } mixer ||
            amp <= 0f || CreatorInWorld || !AudioFeaturePolicy.ExpandedWorldAudioEnabled)
        {
            ResetScenerySounds();
            return;
        }
        SoundKitLibrary library = _soundKits;
        _sceneryLoops ??= new(new SceneryVoices(mixer, library), id =>
            library.TryGet(id, out SoundEntry entry) && entry.Variants.Count > 0 && entry.CutoffDistance > 0f
                ? new(entry.Volume, entry.MinDistance, entry.CutoffDistance) : null);

        if (now >= _sceneryNextGatherAt)
        {
            _sceneryNextGatherAt = now + SceneryGatherSeconds;
            _sceneryNearest.Clear();
            _doodads.GatherSceneryLoops(listener, id =>
                library.TryGet(id, out SoundEntry entry) ? entry.CutoffDistance : 0f, _sceneryNearest);
            foreach (var (guid, kit) in _gameObjectLoops)
            {
                if (!_entities.TryGet(guid, out var go)) continue;
                float distance = Vector3.DistanceSquared(go.Position, listener);
                if (!_sceneryNearest.TryGetValue(kit, out var best) || distance < best.DistanceSquared)
                    _sceneryNearest[kit] = new(kit, go.Position, distance);
            }
            _sceneryLoops.Choose(now, listener,
                _sceneryNearest.Values.Select(static loop => (loop.Kit, loop.Position)));
        }
        _sceneryLoops.Update(now, listener, listenerYaw, amp);

        _sceneryCues.Clear();
        _doodads.TakeSceneryCues(_sceneryCues);
        foreach (DoodadRenderer.SceneryCue cue in _sceneryCues)
            PlaySceneryCue(cue, now, listener, listenerYaw, amp);
    }

    private void PlaySceneryCue(in DoodadRenderer.SceneryCue cue, double now, Vector3 listener,
        float listenerYaw, float amp)
    {
        if (!_soundKits!.TryGet(cue.Kit, out SoundEntry entry) || entry.Variants.Count == 0) return;
        // Neighbouring copies of one model strike in the same instant: that is one sound.
        if (_sceneryCueLastAt.TryGetValue(cue.Kit, out double last) &&
            now - last < SceneryCueRepeatSeconds) return;
        float gain = amp * SpatialAudioLaw.Gain(entry.Volume, entry.MinDistance, entry.CutoffDistance,
            cue.Position, listener);
        if (gain <= 0f) return;
        _sceneryCueLastAt[cue.Kit] = now;
        // Once means once, even where the kit itself is authored as a loop.
        _audioMixer!.Play(new AudioPlayRequest(_soundKits.PickVariant(entry).Path,
            AudioVoicePriorityLaw.SceneryCategory, gain, Looping: false,
            RequestedCue: $"scenery-{cue.Kit}", SoundId: cue.Kit,
            Pan: SpatialAudioLaw.Pan(cue.Position, listener, listenerYaw),
            PlaybackFrequency: entry.VaryPitch ? SoundVariationLaw.NextPitchFrequency() : 0,
            NoDuplicates: entry.NoDuplicates));
    }

    private void ResetScenerySounds()
    {
        _sceneryLoops?.StopAll();
        _sceneryNextGatherAt = 0;
        _sceneryNearest.Clear();
    }

    private sealed class SceneryVoices(AudioMixer mixer, SoundKitLibrary library) : ISceneryVoices
    {
        public long Start(uint kit) => library.TryGet(kit, out SoundEntry entry) && entry.Variants.Count > 0
            ? mixer.Play(new AudioPlayRequest(library.PickVariant(entry).Path,
                AudioVoicePriorityLaw.SceneryCategory, 0f, Looping: true,
                RequestedCue: $"scenery-{kit}", SoundId: kit, StartWhenSilent: true))
            : 0;
        public void SetMix(long voice, float gain, float pan) => mixer.SetVoiceGainPan(voice, gain, pan);
        public void Stop(long voice) => mixer.Stop(voice);
        public bool IsLive(long voice) => mixer.IsLive(voice);
        public bool FailedForGood(long voice) =>
            mixer.TakeStartFailure(voice) == AudioMixer.StartFailure.BadFile;
    }
}
