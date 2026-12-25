using System.Numerics;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;
using MSUIClient.World;
using MSUIClient.World.Units;

namespace MSUIClient;

/// <summary>
/// Gathers what <see cref="CasterStateLaw"/> and <see cref="SpellRangeLaw"/> decide on, always from
/// the driven body. Anything that is not known (a template still in flight, a bot field the server
/// does not mirror) is reported as satisfied, so the server keeps the last word.
/// </summary>
public sealed partial class GameLoop
{
    private const uint PlayerFlagGameMaster = 0x8;

    private bool RefuseCasterBeforeForm(in SpellInfo spell) =>
        RefuseCasterState(spell, CasterStateLaw.BeforeForm(spell, ActorCasterState(spell)));

    private bool RefuseCasterAfterForm(in SpellInfo spell) =>
        RefuseCasterState(spell, CasterStateLaw.AfterForm(spell, ActorCasterState(spell)));

    private bool RefuseCasterState(in SpellInfo spell, byte? refusal)
    {
        if (refusal is not { } reason) return false;
        SpellCastFailureContext? context = reason is CasterStateLaw.EquippedItemClass
                or CasterStateLaw.MainHand or CasterStateLaw.OffHand
            ? new SpellCastFailureContext(ItemClass: spell.EquippedItemClass,
                SubclassMask: spell.EquippedItemSubclassMask)
            : null;
        string text = context is not null
            ? ContextualSpellFailureText(reason, "", context)
            : InventoryGlobalString(SpellCastResultNames.Name(reason), SpellCastResultNames.Text(reason));
        EmitCastVerdict(spell.Id, CastTargetReason.CasterState, 0, sent: false);
        RefuseCast(spell.Id, "LOCAL_" + SpellCastResultNames.Name(reason), text);
        return true;
    }

    /// <summary>
    /// The driven body's state as one spell sees it. The action button can feed the same value to
    /// <see cref="CasterStateLaw.Refusal"/> to grey itself.
    /// </summary>
    private CasterState ActorCasterState(in SpellInfo spell)
    {
        if (!_entities.TryGet(ControlledGuid, out WorldEntity actor)) return default;
        uint playerFlags = actor.IsPlayer ? actor.Fields.PlayerFlags : 0;
        bool gameMaster = _serverGmMode == true || (playerFlags & PlayerFlagGameMaster) != 0;
        long castTime = ActorSpellModifiers(ControlledGuid, spell, SpellModifierStore.CastTime)
            .ApplyInteger(spell.CastTimeMs);
        return new CasterState(
            DeadOrGhost: CasterStateLaw.DeadOrGhost(actor.IsDead, actor.IsPlayer, playerFlags),
            UnitFlags: actor.Fields.UnitFlags,
            StandState: (byte)actor.Fields.UnitStandState,
            Moving: ActorIsMoving(),
            CastTimeMs: (int)Math.Clamp(castTime, 0, int.MaxValue),
            NotStealthed: (spell.Attributes & 0x0002_0000) != 0 && !ActorIsStealthed(actor),
            Indoors: (spell.Attributes & 0x8000) != 0 && !gameMaster && ActorIsIndoors(),
            HasPet: actor.Fields.Summon is { } pet && _entities.TryGet(pet, out WorldEntity summoned) &&
                !summoned.IsDead,
            HasCharm: actor.Fields.Charm is { } charm && _entities.TryGet(charm, out WorldEntity charmed) &&
                charmed.IsCreature,
            MissingEquipment: actor.IsPlayer && ActorLacksEquipment(spell, actor),
            MissingAmmo: actor.IsPlayer && CasterStateLaw.NeedsAmmo(spell) && ActorLacksAmmo(actor));
    }

    /// <summary>Walking, strafing, backing up or in the air, by our own controller.</summary>
    private bool ActorIsMoving()
    {
        if (!ControllerOwnsControlledBodyPose || _controller is null) return false;
        uint flags = _movementSender.LastFlags;
        // A held key against a wall sends the flag but the body stands still; the server times a
        // cast by position, so that one goes through.
        return (flags & (uint)MovementFlags.Falling) != 0 ||
               (flags & 0xF) != 0 && _controller.PlanarSpeed > .1f;
    }

    private bool ActorIsStealthed(WorldEntity actor)
    {
        if (actor.Fields.UnitIsStealthed) return true;
        if (_spellCatalog is null) return true;
        foreach (var aura in actor.Fields.Auras())
            if (!_spellCatalog.TryGet(aura.SpellId, out SpellInfo row) ||
                row.AuraIds?.Contains(16u) == true) return true;
        return false;
    }

    /// <summary>
    /// Inside a building's interior group. The core calls every group carrying 0x8000 outdoors, so a
    /// group the client draws as an interior but the core does not is not refused here.
    /// </summary>
    private bool ActorIsIndoors()
    {
        if (_wmo is null || !TryGetControlledBodyPose(out WorldBodyPose body)) return false;
        float? ground = _terrain?.SampleHeight(body.Position.X, body.Position.Y);
        return _wmo.ResolveAreaMinimapIdentity(body.Position, ground) is { } group &&
            (group.GroupFlags & 0x8000) == 0;
    }

    private bool ActorLacksEquipment(in SpellInfo spell, WorldEntity actor, bool mainHandHidden = false)
    {
        if (!CasterStateLaw.DemandsEquipment(spell) || _items is null || _net is null) return false;
        // Weapons sit in 15-17; armour demands (a shield) are answered by the worn slots, the off
        // hand and the ranged slot.
        for (int slot = 0; slot < 18; slot++)
        {
            if (spell.EquippedItemClass == 2 ? slot < 15 : slot == 15) continue;
            if (slot == 15 && mainHandHidden) continue;
            uint entry = actor.Fields.PlayerVisibleItemEntry(slot);
            ulong guid = actor.Fields.PlayerInventorySlot(slot);
            WorldEntity? item = guid != 0 && _entities.TryGet(guid, out WorldEntity known) ? known : null;
            if (item is not null) entry = item.Entry;
            else if (guid != 0 && entry == 0) return false;
            if (entry == 0) continue;
            if (!_items.TryGet(entry, out ItemTemplate? template) || template is null)
            {
                _items.Require(entry, guid, _net);
                return false;
            }
            bool broken = item is { Fields.ItemMaxDurability: > 0, Fields.ItemDurability: 0 };
            if (!broken && CasterStateLaw.FitsEquipment(spell, template.Class, template.Subclass)) return false;
        }
        return true;
    }

    /// <summary>A bow, gun or crossbow with no ammunition chosen, or none of it left.</summary>
    private bool ActorLacksAmmo(WorldEntity actor)
    {
        // The worn instance is only known for a body whose bags we hold; without it, say nothing.
        ulong ranged = actor.Fields.PlayerInventorySlot(17);
        if (ranged == 0 || !_entities.TryGet(ranged, out WorldEntity weapon) || _items is null ||
            !_items.TryGet(weapon.Entry, out ItemTemplate? template) ||
            template is not { Class: 2, Subclass: 2 or 3 or 18 }) return false;
        if (actor.Fields.GetU32(ObjectFields.PLAYER_AMMO_ID) is not { } ammo)
            return actor.Guid == LocalPlayerGuid;   // our own snapshot leaves out zeroes; a bot's may leave out the field
        if (ammo == 0) return true;
        for (int bag = 19; bag < 23; bag++)
            if (actor.Fields.PlayerInventorySlot(bag) is var guid && guid != 0 && !_entities.TryGet(guid, out _))
                return false;
        return CarriedCount(ammo) == 0;
    }

    // ── range ───────────────────────────────────────────────────────────────

    /// <summary>The one range test behind the press refusal and the action button.</summary>
    private (float Min, float Max)? ActorSpellBounds(in SpellInfo spell, SpellRangeRow row, WorldEntity target)
    {
        _entities.TryGet(ControlledGuid, out WorldEntity? self);
        return SpellRangeLaw.Bounds(spell, ActorSpellRange(spell, ControlledGuid, row),
            self is null ? new SpellRangeUnit(1.5f) : RangeUnit(self), RangeUnit(target),
            ActorRangedModRange(self));
    }

    private SpellRangeUnit RangeUnit(WorldEntity unit)
    {
        float walk = unit.Speeds is { Length: > 1 } speeds ? speeds[0] : 2.5f;
        float run = unit.Speeds is { Length: > 1 } runs ? runs[1] : 7f;
        bool chases;
        if (unit.Guid == ControlledGuid && ControllerOwnsControlledBodyPose)
        {
            uint flags = _movementSender.LastFlags;
            chases = SpellRangeLaw.ChasesAtRunSpeed(flags,
                (flags & (uint)MovementFlags.WalkMode) != 0 ? walk : run, walk);
        }
        else if (unit.Spline is { } spline)
            chases = SpellRangeLaw.ChasesAtRunSpeed((uint)MovementFlags.Forward, spline.AverageSpeed, walk);
        else
            chases = SpellRangeLaw.ChasesAtRunSpeed(unit.MoveFlags, unit.IsWalking ? walk : run, walk);
        return new SpellRangeUnit(unit.Fields.CombatReach, unit.IsPlayer, chases);
    }

    private float? ActorRangedModRange(WorldEntity? actor) => actor is { IsPlayer: true } &&
        _items?.TryGet(actor.Fields.PlayerVisibleItemEntry(17), out ItemTemplate? ranged) == true
            ? ranged?.RangedModRange : null;

    // ── target facts ────────────────────────────────────────────────────────

    /// <summary>1 &lt;&lt; (creature type - 1), or 0 when the type is not known or does not matter.</summary>
    private uint CastCreatureTypeMask(WorldEntity candidate)
    {
        const uint formalTypeWaiver = 8179;   // Grounding Totem's aura: the core lets anything through
        if (candidate.Fields.Auras().Any(aura => aura.SpellId == formalTypeWaiver)) return 0;
        uint type;
        if (candidate.IsPlayer)
        {
            byte form = candidate.Fields.ShapeshiftForm;
            if (form == 0) type = 7;
            else if (_shapeshiftForms?.TryGet(form, out ShapeshiftFormInfo info) == true)
                type = info.CreatureType > 0 ? (uint)info.CreatureType : 7;
            else return 0;
        }
        else if (_creatureQueryRecords.TryGetValue(candidate.Entry, out CreatureQueryInfo? query) && query is not null)
            type = query.CreatureType;
        else return 0;
        return type is 0 or > 32 ? 0 : 1u << (int)(type - 1);
    }
}
