using System.Numerics;
using MSUIClient.Formats;
using MSUIClient.Net;
using MSUIClient.World.Sound;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private GameObjectSoundCatalog? _gameObjectSounds;
    private readonly Dictionary<ulong, uint> _knownGameObjectSoundStates = [];
    private readonly Dictionary<ulong, (int Sequence, double Clock)>
        _gameObjectEventClocks = [];

    /// <summary>
    /// Follow the event timelines of the dynamic M2s the doodad renderer already owns: the mark
    /// in the opening or closing clip plays the display's sound, the state change itself is
    /// mute. First sight seeds the observers silently.
    /// </summary>
    private void UpdateGameObjectSounds()
    {
        if (!AudioFeaturePolicy.ExpandedWorldAudioEnabled)
        {
            ResetGameObjectSoundState();
            return;
        }
        if (_gameObjectSounds is null) return;
        HashSet<ulong> seen = [];
        Vector3 listener = _controller?.Position ?? Vector3.Zero;
        foreach (WorldEntity go in _entities.Entities.Values.Where(entity => entity.IsGameObject))
        {
            seen.Add(go.Guid);
            uint state = go.Fields.GameObjectState;
            if (_knownGameObjectSoundStates.TryGetValue(go.Guid, out uint previousState) &&
                previousState != state)
            {
                _gameObjectLoops.Remove(go.Guid);
                int slot = GameObjectSoundLaw.StateChangeSlot(state,
                    _doodads?.DynamicGameObjectAnimationEnabled != false);
                if (slot >= 0) PlayGameObjectSlot(go, slot, listener);
            }
            _knownGameObjectSoundStates[go.Guid] = state;

            if (_doodads?.TryGetDynamicEventTimeline(go.Guid, out M2Model model,
                    out int sequence, out double currentAnimationClock) != true)
            {
                _gameObjectEventClocks.Remove(go.Guid);
                continue;
            }
            if (!_gameObjectEventClocks.TryGetValue(go.Guid, out var previous) ||
                previous.Sequence != sequence || currentAnimationClock < previous.Clock)
            {
                // Arm frames are silent. Start just before zero so the next
                // frame crosses an authored t=0 marker exactly once.
                _gameObjectEventClocks[go.Guid] = (sequence, -1e-9);
                continue;
            }
            _gameObjectEventClocks[go.Guid] = (sequence, currentAnimationClock);
            foreach (GameObjectSlotEvent sound in GameObjectSoundLaw.CrossedEvents(
                         model, sequence, previous.Clock, currentAnimationClock))
                PlayGameObjectSlot(go, sound.Slot, listener);
        }

        foreach (ulong stale in _knownGameObjectSoundStates.Keys
                     .Where(guid => !seen.Contains(guid)).ToArray())
        {
            _knownGameObjectSoundStates.Remove(stale);
            _gameObjectLoops.Remove(stale);
        }
        foreach (ulong stale in _gameObjectEventClocks.Keys
                     .Where(guid => !seen.Contains(guid)).ToArray())
            _gameObjectEventClocks.Remove(stale);
    }

    private void PlayGameObjectSlot(WorldEntity go, int slot, Vector3 listener)
    {
        // Loading/world-settle cover drops events rather than replaying them late.
        if (!_soundscapePlaybackArmed || _spellSounds is null) return;
        uint kit = _gameObjectSounds?.Sound(go.Fields.GameObjectDisplayId, slot) ?? 0;
        if (kit == 0) return;
        if (!CreatorInWorld && _spellSounds.TryGetEntry(kit, out SoundEntry entry) && entry.Looping)
        {
            // One hum until the next state, however often the mark comes round.
            _gameObjectLoops[go.Guid] = kit;
            return;
        }
        _spellSounds.Play(kit, go.Guid, go.Position, listener,
            forceLoop: false, trackHold: false, category: "sfx");
    }

    private void ResetGameObjectSoundState()
    {
        _knownGameObjectSoundStates.Clear();
        _gameObjectEventClocks.Clear();
        _gameObjectLoops.Clear();
    }
}
