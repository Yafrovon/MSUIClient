using MSUIClient.World.Units;

namespace MSUIClient;

public sealed partial class GameLoop
{
    /// <summary>What a reflected spell flies back with.</summary>
    private readonly record struct ReflectedShot(ulong Caster, uint Spell, uint Visual, string? Model,
        string? Texture, float Scale, ushort Attachment, float Speed, uint Sound);

    /// <summary>The reflector shrugs the spell off, and it returns to its caster with its outcome.</summary>
    private void ReturnReflectedSpell(ulong reflector, byte? outcome, ReflectedShot shot)
    {
        PlayDefense(reflector, SpellReflectLaw.Dodges);
        void Home()
        {
            if (SpellReflectLaw.HitsCaster(outcome)) ApplySpellImpact(shot.Caster, shot.Spell, shot.Visual);
            else if (SpellReflectLaw.CasterReaction(outcome) is > 0 and var reaction) PlayDefense(shot.Caster, reaction);
        }
        if (shot.Speed <= 0f || _spellEffects is null) { Home(); return; }
        long voice = 0;
        _spellEffects.SpawnReturningMissile(reflector, shot.Caster, shot.Spell, shot.Model, shot.Attachment,
            shot.Speed, NowSeconds(), SpellEffectUnitPose, (_, _, _, _) => Home(), shot.Texture,
            launched: () => voice = PlaySpellSound(reflector, shot.Sound, forceLoop: true, trackHold: false),
            ended: () => _spellSounds?.Stop(voice), shot.Scale);
    }

    private void PlayDefense(ulong unit, uint victimState)
    {
        if (_net is null || unit != ControlledGuid || ControlledBodyIsStreamed)
            _creatures?.TriggerCombatReaction(unit, victimState, landedHit: false);
        else if (!ControlledBodyTacticallyFrozen)
            _character?.TriggerCombatReaction(victimState, landedHit: false);
    }
}
