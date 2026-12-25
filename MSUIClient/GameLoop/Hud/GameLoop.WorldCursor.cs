using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private WorldCursorKind? WorldCursorServiceKind(WorldEntity unit)
    {
        if (!unit.IsCreature || unit.IsDead ||
            ReactionTargetTowardPlayer(unit) == FactionReaction.Hostile) return null;
        uint? status = _questStatuses.TryGetValue(unit.Guid, out uint questStatus)
            ? questStatus : null;
        return WorldCursorUiLaw.ServiceKind(unit.NpcFlags, status);
    }

    private void DrawWorldHoverCursor()
    {
        if (_gameplayArt is null || _window.MouseCaptured || _settingsOpen) return;
        if (_liveForcedCursorFrames > 0)
        {
            _liveForcedCursorFrames--;
            DrawBagHoverCursor(_liveForcedCursorStem);
            return;
        }
        bool pointerOverUi = ImGui.GetIO().WantCaptureMouse;
        if (_giftWrap is not null)
        {
            DrawBagHoverCursor(new WorldCursorState(WorldCursorKind.Cast, Unable: !pointerOverUi).Stem);
            return;
        }
        if (_itemCastSpell != 0)
        {
            bool acceptsItem = _spellCatalog?.TryGet(_itemCastSpell, out SpellInfo itemSpell) == true &&
                CastTargetLaw.AcceptsItem(itemSpell);
            bool valid = pointerOverUi ? acceptsItem : ArmedSpellAcceptsGameObject(_hoveredGameObjectGuid);
            DrawBagHoverCursor(new WorldCursorState(WorldCursorKind.Cast, Unable: !valid).Stem);
            return;
        }
        if (_unitCastSpell != 0)
        {
            bool valid = pointerOverUi ? _hovercastFrameHover != 0 && UnitCursorAccepts(_hovercastFrameHover)
                : UnitCursorAccepts(_hoveredGuid);
            DrawBagHoverCursor(new WorldCursorState(WorldCursorKind.Cast, Unable: !valid).Stem);
            return;
        }
        if (_rtsUnitCastSpellId != 0)
        {
            bool valid = !pointerOverUi && _hoveredGuid != 0 &&
                _entities.TryGet(_hoveredGuid, out WorldEntity candidate) &&
                _spellCatalog?.TryGet(_rtsUnitCastSpellId, out SpellInfo spell) == true &&
                CastTargetLaw.Resolve(spell,
                    CastCandidate(candidate, _hoveredGuid == _rtsUnitCastPrimary, _rtsUnitCastPrimary),
                    self: null, autoSelfCast: false).Kind == CastTargetKind.Unit;
            DrawBagHoverCursor(new WorldCursorState(WorldCursorKind.Cast,
                Unable: !valid).Stem);
            return;
        }
        if (_groundCastSpell != 0)
        {
            bool valid = !pointerOverUi && _groundCursorPoint is { } point &&
                GroundPointAcceptable(_groundCastSpell, ControlledGuid, point);
            DrawBagHoverCursor(new WorldCursorState(WorldCursorKind.Cast, Unable: !valid).Stem);
            return;
        }
        if (pointerOverUi || _tacticalGroundSpellId != 0) return;

        // Point is the reference's base in-world cursor. A unit verdict replaces it; empty world,
        // non-interactive geometry and gameobjects without a data-driven cursor retain Point.
        string stem = WorldCursorKind.Point.ToString();
        if (_hoveredGameObjectGuid != 0 &&
            _entities.TryGet(_hoveredGameObjectGuid, out WorldEntity hoveredGo) &&
            hoveredGo.IsGameObject && !DeadActorCannotUse(hoveredGo))
        {
            RequireGameObjectTemplate(hoveredGo);
            EnsureLockCatalog();
            _gameObjectTemplates.TryGetValue(hoveredGo.Entry, out GameObjectTemplate? template);
            uint firstLockType = template is null ? 0 :
                _locks?.FirstCursorLockType(template.LockId) ?? 0;
            GameObjectLockOutcome lockOutcome = ResolveGameObjectLock(hoveredGo);
            bool lockMet = !lockOutcome.BlocksUsable(
                (hoveredGo.Fields.GameObjectFlags & WorldCursorUiLaw.GameObjectLocked) != 0);
            GameObjectInteractionFacts facts = ResolveGameObjectInteractionFacts(hoveredGo);
            bool goSessionScoped = hoveredGo.GameObjectType is 9 or 19;
            WorldBodyPose goActorBody;
            // Mailbox / plaque: ranged from the body that will use it — the driven bot while
            // possessing, else the session character (same law as UseGameObject).
            bool goBodyAvailable = goSessionScoped
                ? TryGetInteractionBodyPose(out goActorBody)
                : TryGetControlledBodyPose(out goActorBody);
            bool goInReach = goBodyAvailable &&
                (goSessionScoped || CanAuthorControlledGameplay) &&
                GameObjectInReach(hoveredGo, goActorBody.Position) &&
                GameObjectSeatInReach(hoveredGo, goActorBody.Position);
            WorldCursorState? goState = WorldCursorUiLaw.GameObject(
                unchecked((int)hoveredGo.GameObjectType), hoveredGo.Fields.GameObjectFlags,
                hoveredGo.Fields.GameObjectDynamicFlags, firstLockType,
                facts.FishingChannelOwned, facts.MeetingStoneQueued,
                facts.HostileTowardPlayer, lockMet, goInReach, facts.TrapOffered);
            if (goState is not null) stem = goState.Value.Stem;
            DrawBagHoverCursor(stem);
            return;
        }
        if (_hoveredGuid == 0 || !_entities.TryGet(_hoveredGuid, out WorldEntity unit) ||
            !_entities.TryGet(ControlledGuid, out WorldEntity player))
        {
            DrawBagHoverCursor(stem);
            return;
        }

        uint? questStatus = _questStatuses.TryGetValue(unit.Guid, out uint status)
            ? status : null;
        WorldCursorKind? serviceKind = WorldCursorServiceKind(unit);
        // Loot, skinning and NPC services are session-character interactions. Attacks are
        // routed through the controlled combat body. Neither route ever measures from the
        // Free View camera rig.
        // [SUI] P4b: an NPC service (gossip / vendor / trainer) is now performed AS
        // the driven bot, so its cursor must measure from the CONTROLLED body when
        // possessing (the interaction body), not the parked main — otherwise the
        // hand never turns into the gossip bubble while driving a bot up to an NPC.
        // A corpse's loot/skin stays the session character's, and attacks route
        // through the controlled combat body, both unchanged.
        WorldEntity actor = player;
        WorldBodyPose actorPose;
        bool hasActorPose;
        if (serviceKind is not null)
            hasActorPose = TryGetInteractionBodyPose(out actorPose);
        else if (unit.IsDead && _entities.TryGet(ControlledGuid, out WorldEntity lootingBody))
        {
            // POSSESS_LAW 2.1: loot is done by the driven body (LootHandler runs as the actor).
            actor = lootingBody;
            hasActorPose = TryGetInteractionBodyPose(out actorPose);
        }
        else
            hasActorPose = TryGetControlledBodyPose(out actorPose);
        float distanceSquared = hasActorPose
            ? Vector3.DistanceSquared(actorPose.Position, unit.Position)
            : float.PositiveInfinity;
        bool knowsSkinning = KnownSkinningSpell() != 0;   // the acting body's, as the click casts it
        WorldCursorState? state = WorldCursorUiLaw.Unit(unit.IsPlayer, unit.IsDead,
            unit.Fields.Lootable, (unit.Fields.UnitFlags & WorldCursorUiLaw.Skinnable) != 0,
            knowsSkinning, !ActorIsDeadOrGhost && CanAttack(unit),
            serviceKind is not null,
            unit.NpcFlags, questStatus, distanceSquared, actor.Fields.CombatReach,
            unit.Fields.CombatReach, autoLoot: Settings.Controls.AutoLoot, ImGui.GetIO().KeyShift);
        if (state is not null) stem = state.Value.Stem;
        DrawBagHoverCursor(stem);
    }
}
