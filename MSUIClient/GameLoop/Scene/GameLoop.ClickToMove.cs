using System.Numerics;
using MSUIClient.Engine.UI;
using MSUIClient.Net;
using MSUIClient.Player;

namespace MSUIClient;

/// <summary>
/// Click-to-Move (Interface Options, off by default): a right-click walks the driven body to the spot,
/// or up to what was clicked and then does what the click would have done in reach. The rules are in
/// <see cref="ClickToMoveLaw"/>. The walk is ordinary movement: it holds forward and turns the body.
/// </summary>
public sealed partial class GameLoop
{
    private ClickToMoveLaw.Walk _clickWalk;
    private ulong _clickWalkBody;
    private ulong _clickWalkTarget;
    /// <summary>The clicked point, in the frame of <see cref="_clickWalkDeck"/> when it is not zero.</summary>
    private Vector3 _clickWalkPoint;
    private ulong _clickWalkDeck;
    /// <summary>Arrived; what the click meant is done once the body has stopped.</summary>
    private (ClickToMoveLaw.Goal Goal, ulong Guid) _clickWalkOwed;

    private bool ClickWalking => _clickWalk.Active;

    private void StopClickWalk()
    {
        _clickWalk = default;
        _clickWalkOwed = default;
    }

    private ClickToMoveLaw.Situation ClickWalkSituation(bool click)
    {
        bool haveBody = _entities.TryGet(ControlledGuid, out WorldEntity body);
        return new ClickToMoveLaw.Situation(
            Enabled: Settings.Controls.ClickToMove,
            InWorld: _net is { IsInWorld: true } && _controller is { Flying: false },
            CommandView: _freeView || TabletopActive || _creatorWorldRequested,
            OwnsBody: ControllerOwnsControlledBodyPose && _movementScript is null,
            Alive: haveBody && body.Fields.Health > 0,
            Controllable: haveBody && !_taxiLocked && !VanillaSelfControlLocksMover &&
                (body.Fields.UnitFlags & AutoFollowStunnedFlag) == 0 && !TacticalFreezeBlocksLiveCommands,
            ClickHasOtherOwner: click && (_groundCastSpell != 0 || _itemCastSpell != 0 || _giftWrap is not null ||
                HasCarriedItem || _vendorRepairMode || _loot.IsOpen || _lootPendingGuid != 0 || _hudEditMode));
    }

    /// <summary>
    /// Offer a world right-click to Click-to-Move. True when the walk took it over; false leaves the
    /// click to its ordinary meaning, which for an enemy also happens when the walk starts.
    /// </summary>
    private bool TryClickToMove(Vector2 pixel, ulong unit, ulong gameObject)
    {
        if (!Settings.Controls.ClickToMove || _controller is not { } mover ||
            !ClickToMoveLaw.Allowed(ClickWalkSituation(click: true))) return false;
        Vector3 at = mover.Position;

        if (gameObject != 0)
        {
            if (!_entities.TryGet(gameObject, out WorldEntity go) || !GameObjectHighlightable(go)) return false;
            float reach = GameObjectUseDistance(go);
            return Vector3.Distance(at, go.Position) > reach &&
                StartClickWalk(ClickToMoveLaw.Goal.Use, reach, gameObject, go.Position);
        }
        if (unit != 0)
        {
            if (unit == ControlledGuid || !_entities.TryGet(unit, out WorldEntity target) ||
                !_entities.TryGet(ControlledGuid, out WorldEntity self)) return false;
            float distance = Vector3.Distance(at, target.Position);
            float melee = MathF.Sqrt(WorldCursorUiLaw.UnitMeleeReachSquared(
                self.Fields.CombatReach, target.Fields.CombatReach));
            if (target.IsDead)
            {
                bool wanted = target.IsCreature && LootInteractionLaw.ClickCorpse(
                    self.MountDisplayId != 0, target.Fields.Lootable,
                    (target.Fields.UnitFlags & WorldCursorUiLaw.Skinnable) != 0,
                    KnownSkinningSpell() != 0) != LootInteractionLaw.CorpseClick.None;
                if (!wanted || distance <= melee) return false;
                CommitSelection(unit, beginAttack: false);
                return StartClickWalk(ClickToMoveLaw.Goal.Loot, melee, unit, target.Position);
            }
            if (WorldCursorServiceKind(target) is not null)
            {
                if (distance <= NpcSessionUiLaw.ServiceRange) return false;
                CommitSelection(unit, beginAttack: false);
                return StartClickWalk(ClickToMoveLaw.Goal.Talk, NpcSessionUiLaw.ServiceRange, unit, target.Position);
            }
            // The swing starts as it always does; the walk only closes the distance, to where the enemy stands now.
            if (CanAttack(target) && distance > melee && self.MountDisplayId == 0)
                StartClickWalk(ClickToMoveLaw.Goal.Melee, MathF.Sqrt(WorldCursorUiLaw.UnitMeleeReachSquared(
                    self.Fields.CombatReach, self.Fields.CombatReach)), 0, target.Position);
            return false;
        }
        return TryPickGround(pixel, out Vector3 spot) &&
            StartClickWalk(ClickToMoveLaw.Goal.Ground, 0f, 0, spot);
    }

    private bool StartClickWalk(ClickToMoveLaw.Goal goal, float reach, ulong target, Vector3 at)
    {
        StopAutoFollow(showStatus: true);
        StopClickWalk();
        if (_controller is not { } mover) return false;
        if (ClickToMoveLaw.TooFar(goal, mover.Position, at))
        {
            ShowUiError(InventoryGlobalString("ERR_AUTOFOLLOW_TOO_FAR", "That is too far to walk to."));
            return false;
        }
        _autorunToggled = false;
        _clickWalk = new ClickToMoveLaw.Walk(goal, ClickToMoveLaw.StopFor(goal, reach)) { LastPosition = mover.Position };
        _clickWalkBody = ControlledGuid;
        _clickWalkTarget = target;
        _clickWalkDeck = 0;
        _clickWalkPoint = at;
        if (target == 0 && _controlledTransportRide is { } ride && _entities.TryGet(ride.Guid, out WorldEntity deck))
        {
            _clickWalkDeck = ride.Guid;
            _clickWalkPoint = TransportRiderLaw.ToLocal(deck.Position, deck.GameObjectFacing, at);
        }
        return true;
    }

    /// <summary>Call once a frame after auto-follow, with the axes the keys produced.</summary>
    private void ApplyClickToMoveInput(ref float forward, float dt, bool typing, bool mouseSteering)
    {
        if (!_clickWalk.Active && _clickWalkOwed.Guid == 0) return;
        if (_controller is not { } mover || _clickWalkBody != ControlledGuid || mouseSteering || _autorunToggled ||
            AutoFollowMovementMask(typing) != 0 || !ClickToMoveLaw.Allowed(ClickWalkSituation(click: false)))
        {
            StopClickWalk();
            return;
        }
        if (_clickWalkOwed.Guid != 0)
        {
            // The server refuses loot from a moving body, so the stop has to be on the wire first.
            if (LootInteractionLaw.IsMoving(_movementSender.LastFlags)) return;
            (ClickToMoveLaw.Goal goal, ulong guid) = _clickWalkOwed;
            StopClickWalk();
            RunArrivedClick(goal, guid);
            return;
        }
        if (!TryClickWalkTarget(out Vector3 target)) { StopClickWalk(); return; }

        ClickToMoveLaw.Goal walking = _clickWalk.Goal;
        ClickToMoveLaw.Tick tick = ClickToMoveLaw.Step(_clickWalk, mover.Position, _window.Camera.Yaw, target,
            mover.PlanarSpeed, mover.Swimming, _movementRooted, dt);
        if (tick.Yaw != _window.Camera.Yaw) _window.Camera.SetFacingKeepingView(tick.Yaw);
        _clickWalk = tick.Walk;
        if (tick.Forward) forward = Math.Clamp(forward + 1f, -1f, 1f);
        if (tick.Ending == ClickToMoveLaw.Ending.Arrived && _clickWalkTarget != 0)
            _clickWalkOwed = (walking, _clickWalkTarget);
    }

    private bool TryClickWalkTarget(out Vector3 target)
    {
        target = _clickWalkPoint;
        if (_clickWalkTarget != 0)
        {
            if (!_entities.TryGet(_clickWalkTarget, out WorldEntity entity)) return false;
            target = entity.Position;
            // A vendor that died, or a corpse that rose, is no longer what was clicked.
            return !entity.IsUnit || entity.IsDead == (_clickWalk.Goal == ClickToMoveLaw.Goal.Loot);
        }
        if (_clickWalkDeck == 0) return true;
        if (!_entities.TryGet(_clickWalkDeck, out WorldEntity deck)) return false;
        target = TransportRiderLaw.Compose(deck.Position, deck.GameObjectFacing, _clickWalkPoint, 0f).Position;
        return true;
    }

    private void RunArrivedClick(ClickToMoveLaw.Goal goal, ulong guid)
    {
        if (!_entities.TryGet(guid, out WorldEntity target)) return;
        ReportDrivenBodyPose();
        switch (goal)
        {
            case ClickToMoveLaw.Goal.Use:
                if (GameObjectHighlightable(target)) UseGameObject(guid);
                break;
            case ClickToMoveLaw.Goal.Loot:
                if (target.IsDead && target.IsCreature) ClickCorpse(target);
                break;
            case ClickToMoveLaw.Goal.Talk:
                if (WorldCursorServiceKind(target) is { } service) OpenNpcService(target, service);
                break;
        }
    }
}
