using System.Numerics;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;
using MSUIClient.World;
using MSUIClient.World.Units;

namespace MSUIClient;

/// <summary>
/// Starting, answering and ending melee for the body being driven: the one Attack command, the
/// attacker picked up by being hit, the repeating swing refusals, and what a death ends. Every
/// input is <see cref="ControlledGuid"/>'s, so a driven bot follows the same rules.
/// </summary>
public sealed partial class GameLoop
{
    private readonly SwingRefusalLatch _swingRefusal = new();
    private ulong _lifeEdgeGuid;
    private bool _lifeEdgeDead;
    private uint _castTargetSpell;
    private ulong _castTargetGuid;
    private bool _castTargetSeenAlive;

    /// <summary>The driven body is dead, or a released ghost (which has 1 health).</summary>
    private bool ActorIsDeadOrGhost => _entities.TryGet(ControlledGuid, out WorldEntity actor) &&
        CasterStateLaw.DeadOrGhost(actor.IsDead, actor.IsPlayer, actor.Fields.PlayerFlags);

    /// <summary>The Attack button, the Attack Target key and /startattack.</summary>
    private void StartAttackCommand()
    {
        if (_net is null) return;
        _entities.TryGet(ControlledGuid, out WorldEntity? actor);
        if (actor is not null && AttackStartLaw.ActorRefusal(ActorIsDeadOrGhost,
                actor.Fields.UnitFlags, actor.Fields.MountDisplayId != 0) is { } refused)
        {
            ShowUiError(InventoryGlobalString(refused, "You can't attack right now."));
            return;
        }
        bool inView = _entities.TryGet(_selectionGuid, out WorldEntity? selected);
        if (!AttackStartLaw.KeepsSelection(_selectionGuid != 0, inView, _selectionGuid == ControlledGuid,
                inView && !CanAttack(selected!) &&
                ReactionPlayerToward(selected!) == FactionReaction.Friendly))
            AutoAcquireAttackTarget();
        bool attackable = _entities.TryGet(_selectionGuid, out selected) && CanAttack(selected);
        if (AttackStartLaw.TargetRefusal(_selectionGuid != 0, attackable) is { } key)
        {
            ShowUiError(InventoryGlobalString(key, key == AttackStartLaw.NothingToAttack
                ? "No enemy is near." : "That is not something you can attack."));
            return;
        }
        CommitSelection(_selectionGuid, beginAttack: true);
    }

    /// <summary>The last step before CMSG_ATTACKSWING: may this body swing, and is it on its feet.</summary>
    private bool PrepareSwing()
    {
        if (!_entities.TryGet(ControlledGuid, out WorldEntity actor)) return true;
        if (!AttackStartLaw.MaySwing(ActorIsDeadOrGhost, actor.Fields.UnitFlags)) return false;
        if (AttackStartLaw.StandsUpToAttack((byte)actor.Fields.UnitStandState, actor.Fields.UnitFlags,
                actor.Fields.MountDisplayId != 0, actor.Fields.ChannelSpell != 0,
                _castBarPhase is CastBarPhase.Casting or CastBarPhase.Channel))
            TrySetLocalStandState(StandStateUiLaw.Stand);
        return true;
    }

    // ── being attacked ──────────────────────────────────────────────────────

    private void ObserveControlledSwing(CombatEvent value)
    {
        ObservePlateDamage(value);
        if (value is not CombatMeleeSwing swing) return;
        if (swing.Victim == ControlledGuid) AcquireAttacker(swing.Attacker);
        if (swing.Attacker != ControlledGuid || !_entities.TryGet(swing.Victim, out WorldEntity victim)) return;
        _swingRefusal.Clear();
        // Knocked back, blinked or teleported away: the reference stops rather than run a swing timer
        // against something four reaches off.
        if (TryGetControlledBodyPose(out WorldBodyPose body) &&
            _entities.TryGet(ControlledGuid, out WorldEntity actor) &&
            AttackStartLaw.SwingLeftBehind(Vector3.Distance(body.Position, victim.Position),
                actor.Fields.CombatReach, victim.Fields.CombatReach))
            StopAttack("victim-out-of-reach");
    }

    private void ObserveHostileSpellStart(SpellStartPacket packet)
    {
        if (packet.Targets.Unit == ControlledGuid) AcquireAttacker(packet.Caster);
    }

    private void AcquireAttacker(ulong attacker)
    {
        if (attacker == 0 || attacker == ControlledGuid || _selectionGuid != 0) return;
        bool inView = _entities.TryGet(attacker, out WorldEntity? unit) && unit.IsUnit &&
            UnitSelectable(unit);
        if (AttackStartLaw.AcquiresAttacker(_selectionGuid, _freeView, CanAuthorControlledGameplay,
                ActorIsDeadOrGhost, inView, inView && unit!.Fields.ReadsDead,
                inView && !CanAttack(unit!) && ReactionPlayerToward(unit!) == FactionReaction.Friendly))
            CommitSelection(attacker, beginAttack: false);
    }

    // ── swing refusals ──────────────────────────────────────────────────────

    /// <summary>
    /// SMSG_ATTACKSWING_*. Range and facing are latched and repeated; a dead or unattackable victim
    /// ends the attack without a line, as in 1.12.
    /// </summary>
    private void ApplySwingRefusal(Op opcode, ulong actor)
    {
        if (actor != ControlledGuid) return;
        switch (opcode)
        {
            case Op.SMSG_ATTACKSWING_NOTINRANGE:
                _swingRefusal.Refuse(SwingRefusal.OutOfRange, NowSeconds());
                break;
            case Op.SMSG_ATTACKSWING_BADFACING:
                _swingRefusal.Refuse(SwingRefusal.WrongFacing, NowSeconds());
                break;
            case Op.SMSG_ATTACKSWING_NOTSTANDING:
                ShowUiError(CombatAttackErrorText.ForOpcode(opcode));
                break;
            default:
                StopAttack("server-refused");
                break;
        }
    }

    // ── per-frame edges ─────────────────────────────────────────────────────

    /// <summary>Before the selection's own death edge, so a cast can still name its dead target.</summary>
    private void UpdateCombatEdges()
    {
        if (_net is null) return;
        if (_freeView && _unitCastSpell != 0) CancelUnitTargeting();   // that view has its own cursor
        SwingRefusal due = _swingRefusal.Due(NowSeconds(), _attackTargetGuid != 0);
        if (due != SwingRefusal.None)
            ShowUiError(InventoryGlobalString(SwingRefusalLatch.Key(due),
                CombatAttackErrorText.ForOpcode(due == SwingRefusal.WrongFacing
                    ? Op.SMSG_ATTACKSWING_BADFACING : Op.SMSG_ATTACKSWING_NOTINRANGE)));
        ObserveControlledDeath();
        ObserveCastTargetDeath();
    }

    private void ObserveControlledDeath()
    {
        bool dead = ActorIsDeadOrGhost;
        bool died = _lifeEdgeGuid == ControlledGuid && !_lifeEdgeDead && dead;
        (_lifeEdgeGuid, _lifeEdgeDead) = (ControlledGuid, dead);
        // In Command View the selection and the panels are the commander's, not the fallen body's.
        if (!died || _freeView) return;
        if (_pendingCastSpell != 0) CancelPendingCast("CASTER_DEAD");
        CancelGroundTargeting();
        CancelItemTargeting();
        CancelGiftWrapping();
        if (_selectionGuid != 0) CommitSelection(0, beginAttack: false);
        ReleaseLoot();
    }

    private void TrackCastTarget(uint spellId, ulong target) =>
        (_castTargetSpell, _castTargetGuid, _castTargetSeenAlive) = (spellId, target, false);

    private void ObserveCastTargetDeath()
    {
        if (_pendingCastSpell == 0 || _pendingCastSpell != _castTargetSpell || _castTargetGuid == 0 ||
            _castTargetGuid == ControlledGuid ||
            !_entities.TryGet(_castTargetGuid, out WorldEntity target)) return;
        if (!target.IsDead) { _castTargetSeenAlive = true; return; }
        if (!_castTargetSeenAlive || _spellCatalog?.TryGet(_pendingCastSpell, out SpellInfo spell) != true ||
            CastTargetLaw.WorksOnDead(spell)) return;
        CancelPendingCast("TARGET_DEAD");
    }

    private void CancelPendingCast(string cause)
    {
        uint spell = _pendingCastSpell;
        EmitCastBarVerdict("CANCEL_SEND", spell, cancelSource: cause);
        _net?.CancelCast(spell);
        ApplySpellFailure(ControlledGuid, spell, "INTERRUPTED");
    }

    /// <summary>Auto Shot and wand Shoot are aimed at the selection, so they end with it.</summary>
    private void StopAutoRepeatOnTargetDeath()
    {
        if (_autoRepeatSpell == 0 || _net is null || !CanAuthorControlledGameplay) return;
        _net.CancelAutoRepeat();
        _autoRepeatSpell = 0;
        SetVisualSheath(0);
        CancelControlledSpellVisual();
    }
}
