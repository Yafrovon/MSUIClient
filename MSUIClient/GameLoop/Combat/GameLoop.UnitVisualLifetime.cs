using MSUIClient.Formats;
using MSUIClient.Net;
using MSUIClient.World.Units;

namespace MSUIClient;

/// <summary>What ends a unit's held spell visuals besides the spell's own packets: its death, and the
/// channel field that armed them.</summary>
public sealed partial class GameLoop
{
    private readonly HashSet<ulong> _livingForVisuals = [];
    private readonly HashSet<ulong> _visualsReleasedAtDeath = [];

    /// <summary>
    /// On the frame a unit dies its precast, channel and aura effects, its beams and its held sound go
    /// together, instead of each waiting for its own packet. Bursts already flying apart finish.
    /// </summary>
    private void ReleaseVisualsOfTheDead()
    {
        foreach (WorldEntity unit in _entities.Units)
        {
            ulong guid = unit.Guid;
            if (!unit.IsDead)
            {
                _livingForVisuals.Add(guid);
                // Back on its feet with an aura that outlived the death: let its look be built again.
                if (_visualsReleasedAtDeath.Remove(guid))
                    _activeAuraStateFx.RemoveWhere(key => key.Unit == guid);
                continue;
            }
            if (!_livingForVisuals.Remove(guid)) continue;   // a corpse that was dead when first seen
            _visualsReleasedAtDeath.Add(guid);
            _spellEffects?.ReleaseUnit(guid);
            _spellChainBeams?.BeginCast(guid);               // its persistent beams
            _spellSounds?.FadeHold(guid);
            _creatures?.CancelSpellVisual(guid);
        }
        _livingForVisuals.RemoveWhere(guid => !_entities.TryGet(guid, out _));
        _visualsReleasedAtDeath.RemoveWhere(guid => !_entities.TryGet(guid, out _));
    }

    private uint ObservedChannelField(ulong unit) =>
        _entities.TryGet(unit, out WorldEntity entity) ? entity.Fields.ChannelSpell : 0;

    /// <summary>Is this observed unit's held pose the work of a channel that is still running?</summary>
    private bool ObservedChannelOwnsHold(ulong unit) =>
        ActionAnimationLaw.ChannelOwnsHold(_activeObservedChannels.GetValueOrDefault(unit),
            ObservedChannelField(unit));

    /// <summary>
    /// A launch by an observed unit: true when it happens during another spell's channel, which then
    /// keeps its pose, effect and sound. Any other launch takes them down, so the watcher forgets the
    /// channel and arms it again if the field still names one.
    /// </summary>
    private bool LaunchDuringObservedChannel(ulong caster, uint spell)
    {
        uint armed = _activeObservedChannels.GetValueOrDefault(caster);
        if (ActionAnimationLaw.LaunchKeepsChannel(armed, ObservedChannelField(caster), spell)) return true;
        _activeObservedChannels.Remove(caster);
        return false;
    }

    private bool IsHarmfulSpell(uint spellId) =>
        _spellCatalog?.TryGet(spellId, out SpellInfo spell) == true &&
        ActionAnimationLaw.IsHarmful(spell.Targets, spell.ImplicitTargetsA is null && spell.ImplicitTargetsB is null
            ? [spell.ImplicitTarget] : [.. spell.ImplicitTargetsA ?? [], .. spell.ImplicitTargetsB ?? []]);
}
