using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;
using MSUIClient.World.Sound;
using MSUIClient.World.Units;

namespace MSUIClient;

public sealed partial class GameLoop
{
    /// <summary>
    /// Emotes.dbc id -&gt; AnimationData id (0 if unknown or a zero-anim state row), from the
    /// live <see cref="EmoteCatalog"/>. The single resolver for the state-emote (Dance,
    /// UNIT_NPC_EMOTESTATE) path on both renderers - the same DBC the SMSG_EMOTE one-shot
    /// path (<see cref="ApplyEmote"/>) reads, so there is no second hand-maintained table to
    /// drift. Wired onto _character and _creatures where they are created.
    /// </summary>
    private int ResolveEmoteAnim(uint emoteId) =>
        _emotes is not null && _emotes.TryGet(emoteId, out EmoteInfo info) ? (int)info.AnimationId : 0;

    /// <summary>What the streamed-unit renderer has to ask about a unit when it picks an animation.</summary>
    private void WireUnitActions(CreatureRenderer creatures)
    {
        creatures.UnitFor = guid => _entities.TryGet(guid, out WorldEntity unit) ? unit : null;
        creatures.EmoteFlagsResolver = id =>
            _emotes is not null && _emotes.TryGet(id, out EmoteInfo info) ? info.Flags : 0;
        creatures.OpenInteractionNpc = ActiveInteractionGuid;
        creatures.HeadClipsOnly = () => _creatorWorldRequested;
    }

    private void ApplyEmote(EmotePacket packet)
    {
        if (_emotes?.TryGet(packet.EmoteId, out EmoteInfo emote) != true ||
            emote.AnimationId == 0 ||
            !_entities.TryGet(packet.UnitGuid, out WorldEntity unit)) return;

        // The receive-side client gate is deliberately EmoteFlags-blind. Sleep and swim suppress
        // every unit; channel/combat are the common one-shot gate used by the reference. A dragon's
        // take-off and landing pass the combat test, since that is where they are sent.
        if (!ActionAnimationLaw.EmotePlays((int)emote.AnimationId,
                asleep: unit.Fields.UnitStandState == StandStateUiLaw.Sleep,
                swimming: (unit.MoveFlags & (uint)MovementFlags.Swimming) != 0,
                casting: unit.Fields.ChannelSpell != 0, inCombat: unit.InCombat)) return;

        if (packet.UnitGuid == ControlledGuid && !ControlledBodyIsStreamed)
        {
            if (!ControlledBodyTacticallyFrozen)
                _character?.TriggerOneShot((int)emote.AnimationId);
        }
        else
            _creatures?.TriggerOneShot(packet.UnitGuid, (int)emote.AnimationId);
        // No sound here: SMSG_EMOTE is mute in 1.12. The voice comes with SMSG_TEXT_EMOTE, and the
        // row's event sound belongs to a held state (PlayHeldEmoteSound).
    }

    /// <summary>The $ESD mark in the clip of a unit that is holding an emote state (a smith's
    /// hammer, a dancer): the state's own sound.</summary>
    private void PlayHeldEmoteSound(ulong guid, System.Numerics.Vector3 position)
    {
        if (!_soundscapePlaybackArmed || _spellSounds is null ||
            !_entities.TryGet(guid, out WorldEntity unit) ||
            _emotes?.TryGet(unit.Fields.NpcEmoteState, out EmoteInfo emote) != true) return;
        uint kit = EmoteVoiceLaw.StateSound(emote.SpecProc, emote.EventSoundId);
        if (kit != 0)
            _spellSounds.Play(kit, guid, position, _controller?.Position ?? position,
                forceLoop: false, trackHold: false, category: "sfx");
    }

    private readonly Dictionary<ulong, long> _emoteVoices = [];

    private bool EmoteVoiceAudible(ulong emoter) => EmoteVoiceLaw.Audible(emoter, LocalPlayerGuid,
        ControlledGuid, _partyMembers.Any(member => member.Guid == emoter &&
            (member.Subgroup & 0x7f) == (_partyOwnFlags & 0x7f)), _ignored.Contains(emoter));

    /// <summary>A unit has one emote voice: the new one ends the old, but only once it has a voice
    /// of its own.</summary>
    private void KeepOneEmoteVoice(ulong emoter, long voice)
    {
        if (voice == 0 || _spellSounds is null) return;
        if (_emoteVoices.Remove(emoter, out long previous) && previous != voice)
            _audioMixer?.Stop(previous);
        foreach (ulong done in _emoteVoices.Where(pair => _audioMixer?.IsLive(pair.Value) != true)
                     .Select(pair => pair.Key).ToArray()) _emoteVoices.Remove(done);
        _emoteVoices[emoter] = voice;
    }
}
