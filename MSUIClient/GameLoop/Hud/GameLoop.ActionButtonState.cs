using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>
/// What each action slot stands for and whether it can be used, for the body being driven. The walk
/// touches bags, gear and auras, so a slot is judged again only when something it reads has changed,
/// and at most four times a second otherwise. The range distance is still measured every frame.
/// </summary>
public sealed partial class GameLoop
{
    private const double ActionStateRefreshSeconds = .25;
    private const uint UnitFlagDisarmed = 0x0020_0000;

    private sealed class ActionSlotState
    {
        public ActionSlot Slot;
        public double At = double.NegativeInfinity;
        public int Facts;
        /// <summary>The spell the button acts for: its own, its item's on-use spell or a macro's.</summary>
        public SpellInfo? Spell;
        public ItemTemplate? Item;
        public ButtonUsability Usability;
        public uint Power, Cost;
        public int Count;
        public bool Worn, RangeApplies;
    }

    private readonly ActionSlotState?[] _actionSlotStates = new ActionSlotState?[120];
    private int _actionFacts, _actionFactsFrame = -1;
    private readonly Dictionary<uint, (string Body, ulong Actor, int Known, SpellInfo? Spell)> _macroSpells = [];

    /// <summary>One number that moves whenever a unit field the buttons read moves.</summary>
    private int ActionFacts()
    {
        int frame = ImGui.GetFrameCount();
        if (frame == _actionFactsFrame) return _actionFacts;
        _actionFactsFrame = frame;
        var hash = new HashCode();
        hash.Add(ControlledGuid);
        hash.Add(_selectionGuid);
        hash.Add(_actions.KnownSpells.Count);
        if (_entities.TryGet(ControlledGuid, out WorldEntity actor))
        {
            hash.Add(actor.IsDead);
            hash.Add(actor.Fields.UnitFlags);
            hash.Add(actor.Fields.AuraState);
            hash.Add(actor.Fields.ShapeshiftForm);
            hash.Add(actor.Fields.UnitIsStealthed);
            hash.Add(actor.Fields.PlayerFlags);
            hash.Add(actor.Fields.Power(actor.Fields.Bytes0.PowerType));
            hash.Add(actor.Fields.PlayerComboPoints);
            hash.Add(actor.Fields.PlayerComboTarget);
        }
        if (_entities.TryGet(_selectionGuid, out WorldEntity target))
        {
            hash.Add(target.IsDead);
            hash.Add(target.Fields.UnitFlags);
            hash.Add(target.Fields.AuraState);
            hash.Add(target.Fields.FactionTemplate);
        }
        return _actionFacts = hash.ToHashCode();
    }

    private ActionSlotState ActionState(int wireSlot, in ActionSlot action, WorldEntity player)
    {
        ActionSlotState state = _actionSlotStates[wireSlot] ??= new();
        double now = NowSeconds();
        int facts = ActionFacts();
        if (state.Slot == action && state.Facts == facts && now >= state.At &&
            now - state.At < ActionStateRefreshSeconds) return state;
        state.Slot = action;
        state.Facts = facts;
        state.At = now;
        state.Item = null;
        state.Count = 0;
        state.Worn = false;
        state.Power = state.Cost = 0;
        state.Spell = action.Kind switch
        {
            ActionSlot.Spell => _spellCatalog?.TryGet(action.ActionId, out SpellInfo own) == true ? own : null,
            ActionSlot.Macro => MacroBoundSpell(action.ActionId),
            _ => null,
        };
        if (action.Kind == ActionSlot.Item)
        {
            if (_items?.TryGet(action.ActionId, out ItemTemplate? item) == true) state.Item = item;
            if (state.Item is { UseSpellId: not 0 } usable &&
                _spellCatalog?.TryGet(usable.UseSpellId, out SpellInfo onUse) == true) state.Spell = onUse;
            state.Count = ActionItemCount(player, action.ActionId, state.Item);
            state.Worn = IsItemEquipped(player, action.ActionId);
            ButtonUsability? spell = state.Spell is { } use
                ? ActionSpellUsability(use, player, state, state.Item) : null;
            state.Usability = ActionButtonLaw.ItemUsability(state.Count, state.Worn, spell,
                (player.Fields.UnitFlags & (CasterStateLaw.Confused | CasterStateLaw.Fleeing)) != 0);
        }
        else
            state.Usability = state.Spell is { } cast
                ? ActionSpellUsability(cast, player, state, null) : ButtonUsability.Usable;
        state.RangeApplies = state.Spell is { } ranged && _selectionGuid != 0 &&
            _entities.TryGet(_selectionGuid, out WorldEntity selected) &&
            ActionButtonLaw.RangeApplies(ranged, CastCandidate(selected, selected.Guid == ControlledGuid));
        return state;
    }

    private ButtonUsability ActionSpellUsability(in SpellInfo spell, WorldEntity player,
        ActionSlotState state, ItemTemplate? item)
    {
        CasterState caster = ActorCasterState(spell);
        // A disarmed main hand is out of the 1.12 button's weapon search. The press still goes out:
        // the live core does not look at the disarm there.
        if (!caster.MissingEquipment && player.IsPlayer &&
            (player.Fields.UnitFlags & UnitFlagDisarmed) != 0)
            caster = caster with { MissingEquipment = ActorLacksEquipment(spell, player, mainHandHidden: true) };
        bool canPay = ActorCanPaySpell(spell, player, out uint power, out uint cost);
        (state.Power, state.Cost) = (power, cost);
        WorldEntity? target = _entities.TryGet(_selectionGuid, out WorldEntity selected) ? selected : null;
        uint category = item is { UseSpellCategory: not 0 } ? item.UseSpellCategory : spell.Category;
        return ActionButtonLaw.SpellUsability(spell, caster, new ActionButtonFacts(
            MissingReagent: _spellCatalog!.Reagents(spell.Id)
                .Any(reagent => CarriedCount(reagent.ItemId) < reagent.Count),
            MissingTool: _spellCatalog.Tools(spell.Id).Any(tool => CarriedCount(tool) == 0),
            WrongForm: SpellFormRestrictionFor(spell, player) != SpellFormRestriction.None,
            NotReactive: SpellReactiveLaw.Refusal(spell, player, target) is not null,
            CooldownOnHold: _actions.HasOnHoldRecord(spell.Id, category),
            CanPay: canPay));
    }

    /// <summary>The spell of a macro's first /cast line, among the spells the driven body knows.</summary>
    private SpellInfo? MacroBoundSpell(uint id)
    {
        EnsureMacrosLoaded();
        if (FindMacro(id) is not { } macro || _spellCatalog is null) return null;
        if (_macroSpells.TryGetValue(id, out var bound) && ReferenceEquals(bound.Body, macro.Body) &&
            bound.Actor == ControlledGuid && bound.Known == _actions.KnownSpells.Count) return bound.Spell;
        SpellInfo? spell = MacroBookLaw.FirstCastName(macro.Body) is { } name
            ? _spellCatalog.FindKnownByName(name, _actions.KnownSpells) : null;
        _macroSpells[id] = (macro.Body, ControlledGuid, _actions.KnownSpells.Count, spell);
        return spell;
    }

    /// <summary>The number on an item button: bags, worn slots and the keyring, in charges when the
    /// item has a finite number of them.</summary>
    private int ActionItemCount(WorldEntity player, uint entry, ItemTemplate? template)
    {
        int total = 0;
        int charges = template?.SpellCharges0 ?? 0;
        foreach (ulong guid in CarriedItemGuids(player))
            if (_entities.TryGet(guid, out WorldEntity item) && item.Entry == entry)
                total += ActionButtonLaw.CountWeight(charges, item.Fields.ItemSpellCharges(0),
                    item.Fields.ItemStackCount);
        return total;
    }

    private IEnumerable<ulong> CarriedItemGuids(WorldEntity player)
    {
        for (int slot = 0; slot < 23; slot++)
            if (player.Fields.PlayerInventorySlot(slot) is var worn and not 0) yield return worn;
        for (int slot = 0; slot < 16; slot++)
            if (player.Fields.PlayerBackpackSlot(slot) is var packed and not 0) yield return packed;
        for (int bagSlot = 19; bagSlot < 23; bagSlot++)
        {
            ulong bagGuid = player.Fields.PlayerInventorySlot(bagSlot);
            if (bagGuid == 0 || !_entities.TryGet(bagGuid, out WorldEntity bag)) continue;
            int slots = (int)Math.Min(bag.Fields.ContainerNumSlots, 36);
            for (int slot = 0; slot < slots; slot++)
                if (bag.Fields.ContainerSlot(slot) is var guid and not 0) yield return guid;
        }
        for (int slot = 0; slot < 32; slot++)
            if (player.Fields.PlayerKeyringSlot(slot) is var key and not 0) yield return key;
    }

    /// <summary>The sweep of a slot: the item's own cooldown, or that of the spell it stands for.</summary>
    private bool TryActionCooldown(int wireSlot, double now, out CooldownDisplay cooldown)
    {
        cooldown = default;
        if (_actionSlotStates[wireSlot] is not { } state) return false;
        if (state.Item is { UseSpellId: not 0 } item)
            return _actions.TryCooldownDisplay(item.UseSpellId, item.Entry, item.UseSpellCategory, now,
                out cooldown);
        return state.Slot.Kind != ActionSlot.Item && state.Spell is { } spell &&
            _actions.TryCooldownDisplay(spell.Id, 0, spell, now, out cooldown);
    }

    private static bool ActionDragStarted(Vector2 press) =>
        ActionButtonLaw.DragStarted(press, ImGui.GetIO().MousePos, ImGui.GetIO().DisplaySize);

    // ── the four extra bars ─────────────────────────────────────────────────

    private static readonly string[] ExtraBarOptionKeys =
        ["SHOW_MULTIBAR1_TEXT", "SHOW_MULTIBAR2_TEXT", "SHOW_MULTIBAR3_TEXT", "SHOW_MULTIBAR4_TEXT"];
    private static readonly string[] ExtraBarOptionNames =
        ["Show Bottom Left ActionBar", "Show Bottom Right ActionBar", "Show Right ActionBar", "Show Right ActionBar 2"];

    /// <summary>The logged-in character's stored choice; it holds for every body it drives.</summary>
    private byte ActionBarToggles =>
        _net is not null && _entities.TryGet(LocalPlayerGuid, out WorldEntity self)
            ? (byte)(self.Fields.PlayerFieldBytes >> 16) : (byte)0;

    private bool ExtraBarPopulated(int bar) =>
        Enumerable.Range(MultiActionBarUiLaw.Base((BottomMultiActionBar)bar), MultiActionBarUiLaw.ButtonsPerBar)
            .Any(slot => _actions[slot] is not null);

    private bool ExtraBarVisible(int bar) =>
        ActionBarToggleLaw.Visible(ActionBarToggles, bar, ExtraBarPopulated(bar));

    private void SetExtraBar(int bar, bool on) =>
        _net?.SetActionBarToggles(ActionBarToggleLaw.Toggle(ActionBarToggles, bar, on, ExtraBarPopulated));
}
