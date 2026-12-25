using System.Numerics;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;
using MSUIClient.World.Units;
using Silk.NET.Input;

namespace MSUIClient;

/// <summary>
/// The 1.12 unit targeting cursor, for a spell or an item whose target the player still has to name:
/// a unit in the world, its name plate, a party, player or target frame, or the body a released
/// player left behind. It joins the ground and item cursors and ends the same way they do. The
/// Command View has a cursor of its own (GameLoop.CommandShelf.cs), which this never touches.
/// </summary>
public sealed partial class GameLoop
{
    private const ushort CorpseAllyMask = 0x8000, CorpseEnemyMask = 0x0200;

    private uint _unitCastSpell;
    private GroundItemUse? _unitItemUse;
    private bool _selfCastPress;

    private bool TryArmUnitTargeting(in SpellInfo spell, bool explicitTarget, GroundItemUse? item = null)
    {
        if (!CanAuthorControlledGameplay ||
            !SelfCastLaw.AsksWithCursor(explicitTarget, _freeView, CastTargetLaw.AsksForUnit(spell)))
            return false;
        CancelGroundTargeting();
        CancelItemTargeting();
        _unitCastSpell = spell.Id;
        _unitItemUse = item;
        EmitCastVerdict(spell.Id, CastTargetReason.UnitTargeting, 0, sent: false);
        return true;
    }

    private void CancelUnitTargeting()
    {
        _unitCastSpell = 0;
        _unitItemUse = null;
    }

    /// <summary>A click on a unit frame while the cursor is armed. False = not armed.</summary>
    private bool TryUnitFrameSpellClick(ulong guid, bool rightButton)
    {
        if (_unitCastSpell == 0) return false;
        if (rightButton) CancelUnitTargeting();
        else CommitUnitCast(guid);
        return true;
    }

    private bool TryHandleUnitSpellClick(WorldMouseClick click, TargetPressPick press)
    {
        if (_unitCastSpell == 0) return false;
        if (click.Button != MouseButton.Left) CancelUnitTargeting();
        else
        {
            ulong picked = press.Armed ? press.UnitGuid : PickUnit(click.Position);
            if (picked != 0) CommitUnitCast(picked);   // empty ground leaves the cursor up
        }
        return true;
    }

    private bool UnitCursorAccepts(ulong guid) =>
        _spellCatalog?.TryGet(_unitCastSpell, out SpellInfo spell) == true &&
        _entities.TryGet(guid, out WorldEntity unit) && UnitCastBinds(spell, unit);

    private bool UnitCastBinds(in SpellInfo spell, WorldEntity unit)
    {
        CastTargetCandidate? candidate = unit.IsUnit ? CastCandidate(unit, unit.Guid == ControlledGuid)
            : CorpseCastCandidate(unit);
        return candidate is { } named &&
            CastTargetLaw.Resolve(spell, named, self: null, autoSelfCast: false).Kind == CastTargetKind.Unit;
    }

    private void CommitUnitCast(ulong guid)
    {
        uint spellId = _unitCastSpell;
        if (_spellCatalog?.TryGet(spellId, out SpellInfo spell) != true) { CancelUnitTargeting(); return; }
        if (!_entities.TryGet(guid, out WorldEntity unit) || !UnitCastBinds(spell, unit))
        {
            // A wrong pick refuses and leaves the cursor up for the next one.
            RefuseCast(spellId, "LOCAL_UNIT_TARGET", InventoryGlobalString("SPELL_FAILED_BAD_TARGETS", "Invalid target"));
            return;
        }
        GroundItemUse? item = _unitItemUse;
        CancelUnitTargeting();
        if (item is { } use) { CommitUnitItemUse(use, guid); return; }
        TryCast(spellId, guid);
    }

    // The cursor owns the item instance it was armed from, as the ground cursor does.
    private void CommitUnitItemUse(GroundItemUse use, ulong target)
    {
        if (ControlledGuid != use.Actor || !_entities.TryGet(ControlledGuid, out WorldEntity actor) ||
            _items?.TryGet(use.Entry, out ItemTemplate? template) != true || template is null) return;
        foreach (var copy in EnumerateActionItemCopies(actor, use.Entry))
        {
            if (copy.Item.Guid != use.Item) continue;
            SendItemUse(copy.Bag, copy.Slot, copy.Item, template,
                target: (target, CorpseTargetMask(target) is var mask and not 0 ? mask : WorldSession.UseTargetUnit),
                confirmed: true);   // the bind-on-use question was answered when the cursor was armed
            return;
        }
        ShowSpellError(use.Spell, "LOCAL_ITEM_MISSING", "That item is no longer available.", "LOCAL_GATE");
    }

    // ── released bodies ─────────────────────────────────────────────────────

    /// <summary>Same side as the driven body: a Corpse object carries a race and no faction.</summary>
    private CastTargetCandidate? CorpseCastCandidate(WorldEntity corpse)
    {
        if (corpse.Type != ObjectTypeId.Corpse || !_entities.TryGet(ControlledGuid, out WorldEntity actor)) return null;
        var body = new CorpseAppearance(corpse.Fields);
        if (body.IsBones) return null;
        return new CastTargetCandidate(corpse.Guid, IsSelf: false,
            Friendly: Alliance(body.Race) == Alliance(actor.Fields.Bytes0.Race), Attackable: false,
            Dead: true, ReleasedCorpse: true);

        static bool Alliance(byte race) => race is 1 or 3 or 4 or 7;
    }

    /// <summary>The wire mask for a target that is a Corpse object; 0 for an ordinary unit.</summary>
    private ushort CorpseTargetMask(ulong target) =>
        _entities.TryGet(target, out WorldEntity corpse) && CorpseCastCandidate(corpse) is { } body
            ? body.Friendly ? CorpseAllyMask : CorpseEnemyMask : (ushort)0;

    private static Vector3 CastTargetPosition(WorldEntity target) => target.Type == ObjectTypeId.Corpse
        ? new CorpseAppearance(target.Fields).Position : target.Position;

    /// <summary>Released bodies are only worth pointing at while a spell for the dead is armed.</summary>
    private void AddCorpsePickCandidates()
    {
        if (_unitCastSpell == 0 || _creatures is null ||
            _spellCatalog?.TryGet(_unitCastSpell, out SpellInfo spell) != true ||
            !CastTargetLaw.AcceptsCorpse(spell)) return;
        foreach (WorldEntity corpse in _visibleWorldCorpses)
            if (_creatures.TryGetSpellPose(corpse.Guid, out SpellUnitPose pose))
                _unitPickCandidates.Add(new UnitPickCandidate(corpse.Guid, Dead: true, pose));
    }

    // ── self cast ───────────────────────────────────────────────────────────

    /// <summary>
    /// The self-cast modifier held over an action key: match the key's own chord with the modifier
    /// ignored. It gives way when some other command is bound to exactly that combination, and in
    /// Command View, where the same keys belong to the commander's card.
    /// </summary>
    private bool SelfCastBindingDown(GameBinding binding)
    {
        if (_freeView || !BindingModifierHeld(GameBinding.SelfCastModifier)) return false;
        (bool alt, bool control, bool shift) = BindingModifierMask(GameBinding.SelfCastModifier);
        BindingPair pair = BoundKeys(binding);
        return Matches(pair.Primary) || Matches(pair.Secondary);

        bool Matches(BindingChord chord)
        {
            if (!chord.IsBound || chord.Pointer != BindingPointerKey.None || !InputKeyDown(chord.Key) ||
                !alt && chord.Alt != AltHeld() || !control && chord.Control != CtrlHeld() ||
                !shift && chord.Shift != ShiftHeld()) return false;
            var held = new BindingChord(chord.Key, Alt: AltHeld(), Control: CtrlHeld(), Shift: ShiftHeld());
            return !_bindings.Any(row => row.Key != binding && row.Value.Contains(held));
        }
    }

    private void UseActionOnSelf(int wireSlot)
    {
        // As in 1.12, the modifier means nothing to a macro: its own lines name their targets.
        _selfCastPress = _actions?[wireSlot] is { Kind: ActionSlot.Spell or ActionSlot.Item };
        try { UseAction(wireSlot); }
        finally { _selfCastPress = false; }
    }

    private void UpdateSelfCastBinding(bool typing)
    {
        if (!BindingPressedEdge(GameBinding.ToggleAutoSelfCast, typing)) return;
        Settings.Controls.AutoSelfCast = !Settings.Controls.AutoSelfCast;
        AddChatMessage($"{InventoryGlobalString("AUTO_SELF_CAST_TEXT", "Auto Self Cast")}: " +
            (Settings.Controls.AutoSelfCast ? "on" : "off"));
    }

    // ── group members out of view ───────────────────────────────────────────

    private readonly WorldEntity _farTargetView = new();
    private ulong _farTargetAsked;

    /// <summary>
    /// The selected group member (or a member's pet) as the party record knows it. A private view for
    /// the target frame only: it never enters the entity store, so nothing can cast or swing at it.
    /// </summary>
    private bool TryFarGroupUnit(ulong guid, out WorldEntity view)
    {
        view = _farTargetView;
        if (guid == 0) return false;
        PartyMember? member = null;
        PartyMemberStatsSnapshot stats = default;
        bool pet = false;
        foreach (PartyMember row in _partyMembers)
        {
            _partyStats.TryGetValue(row.Guid, out PartyMemberStatsSnapshot rowStats);
            if (row.Guid != guid && rowStats.PetGuid != guid) continue;
            (member, stats, pet) = (row, rowStats, row.Guid != guid);
            break;
        }
        if (member is null) return false;
        if (stats.MaxHealth is null && _farTargetAsked != guid)
        {
            _farTargetAsked = guid;
            _net?.RequestPartyMemberStats(member.Guid);
        }
        byte power = (byte)Math.Min((int)((pet ? stats.PetPowerType : stats.PowerType) ?? 0), 4);
        byte race = 0, @class = 0, gender = 0;
        if (!pet && _playerTraits.TryGetValue(guid, out PlayerTraits traits))
            (race, @class, gender) = (traits.Race, traits.Class, traits.Gender);
        view.Guid = guid;
        view.Type = pet ? ObjectTypeId.Unit : ObjectTypeId.Player;
        ObjectFields fields = view.Fields;
        fields.SetU32(ObjectFields.UNIT_BYTES_0, (uint)(race | @class << 8 | gender << 16 | power << 24));
        fields.SetU32(ObjectFields.UNIT_HEALTH, (pet ? stats.PetHealth : stats.Health) ?? 0u);
        fields.SetU32(ObjectFields.UNIT_MAXHEALTH, (pet ? stats.PetMaxHealth : stats.MaxHealth) ?? 0u);
        for (byte type = 0; type < 5; type++)
        {
            fields.SetU32((ushort)(ObjectFields.UNIT_POWER1 + type),
                type == power ? (pet ? stats.PetPower : stats.Power) ?? 0u : 0u);
            fields.SetU32((ushort)(ObjectFields.UNIT_MAXPOWER1 + type),
                type == power ? (pet ? stats.PetMaxPower : stats.MaxPower) ?? 0u : 0u);
        }
        fields.SetU32(ObjectFields.UNIT_LEVEL, pet ? 0u : stats.Level ?? 0u);   // the record has no pet level
        // A group is one side, so the member reads as the driven body does.
        fields.SetU32(ObjectFields.UNIT_FACTIONTEMPLATE,
            _entities.TryGet(ControlledGuid, out WorldEntity actor) ? actor.Fields.FactionTemplate : 0);
        return true;
    }

    private string FarGroupUnitName(ulong guid)
    {
        foreach (PartyMember row in _partyMembers)
        {
            if (row.Guid == guid) return row.Name;
            if (_partyStats.TryGetValue(row.Guid, out PartyMemberStatsSnapshot stats) && stats.PetGuid == guid)
                return stats.PetName is { Length: > 0 } name ? name : "Pet";
        }
        return "";
    }

    /// <summary>
    /// The selected group member is too far away to be seen, and the spell is one he could take: the
    /// press is out of range. Without this it would quietly land on the caster instead.
    /// </summary>
    private bool FarSelectionWouldBind(in SpellInfo spell) => KeepsFarSelection &&
        SelectionReleaseLaw.WouldBindOutOfView(spell, _selectionGuid);

    private bool KeepsFarSelection => SelectionReleaseLaw.KeepsOutOfView(_freeView, TryFarGroupUnit(_selectionGuid, out _));
}
