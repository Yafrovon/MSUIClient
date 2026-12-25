using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    /// <summary>
    /// Whose talents change a spell: the caster's own, or for the driven body's pet its owner's
    /// (Unit::GetSpellModOwner).
    /// </summary>
    private ulong SpellModifierOwner(ulong actor) =>
        actor != 0 && actor == _petGuid && GuidInfo.IsPet(actor) ? ControlledGuid : actor;

    /// <summary>
    /// The level a spell scales by: the caster's skill in the spell's line over five, capped by the
    /// spell's MaxLevel. A spell that needs a weapon follows the skill of the weapon in hand. A pet has no lines and uses its level; so does a body whose skill rows are
    /// not on this wire.
    /// </summary>
    private uint ActorSpellLevel(in SpellInfo spell, WorldEntity? body, uint fallback)
    {
        if (body is null) return fallback;
        if (!body.IsPlayer || !body.Fields.PlayerSkills().Any()) return body.Fields.Level;
        SpellInfo skill = _spellCatalog is null ? spell
            : SpellSkillLaw.SkillSpell(spell, _spellCatalog, slot => ActorWeaponInHand(body, slot));
        return SpellResourceLaw.Rank(skill, body, _skillLines?.SpellRankLine(skill.Id) ?? 0) / 5;
    }

    /// <summary>The weapon subclass a player shows at a hand slot, disarm taken into account.</summary>
    private uint? ActorWeaponInHand(WorldEntity body, int slot)
    {
        uint? Worn(int hand)
        {
            uint entry = body.Fields.PlayerVisibleItemEntry(hand);
            if (entry == 0 || _items is null) return null;
            if (_items.TryGet(entry, out ItemTemplate? item)) return item is { Class: 2 } ? item.Subclass : null;
            if (_net is not null) _items.Require(entry, 0, _net);
            return null;
        }
        return (body.Fields.UnitFlags & UnitFlagDisarmed) != 0
            ? SpellSkillLaw.HandWhileDisarmed(slot, Worn) : Worn(slot);
    }

    /// <summary>A pet trainer teaches the pet, so its services read for the pet (trainer type 3).</summary>
    private ulong TrainerTooltipCaster => _trainer is { TrainerType: 3 } ? _petGuid : 0;

    private SpellTooltipFacts ActorTooltipFacts(ulong actor, uint fallbackLevel)
    {
        _entities.TryGet(actor, out WorldEntity? body);
        return new SpellTooltipFacts
        {
            Strings = InventoryGlobalString,
            Level = spell => ActorSpellLevel(spell, body, fallbackLevel),
            PowerCost = spell => body is null ? spell.ManaCost : ActorSpellCost(spell, body),
            Female = DrivenBodyIsFemale,
            MeleeReach = SpellTooltipLaw.MeleeReach(body?.Fields.CombatReach ?? 1.5f),
        };
    }

    /// <summary>$g in spell and aura text always reads the player character, a pet's text included.</summary>
    private bool DrivenBodyIsFemale =>
        _entities.TryGet(ControlledGuid, out WorldEntity player) && player.Fields.Bytes0.Gender == 1;

    /// <summary>The spell's own price. A drain-all spell still has one; the drain is its own row.</summary>
    private uint ActorSpellCost(in SpellInfo spell, WorldEntity body)
    {
        ActorCanPaySpell(spell with { AttributesEx = spell.AttributesEx & ~0x2u }, body, out _, out uint cost);
        return cost;
    }

    private List<SpellTooltipRequirement> ActorSpellRequirements(in SpellInfo spell, ulong actor)
    {
        if (_spellCatalog is null || !_entities.TryGet(actor, out WorldEntity body)) return [];
        bool pet = !body.IsPlayer;
        string? equipped = null;
        if (spell.EquippedItemClass >= 0 && (spell.Targets & 0x10) == 0 && _mpq is not null)
        {
            _itemSubClasses ??= ItemSubClassCatalog.Load(_mpq);
            equipped = _itemSubClasses?.RequirementName((uint)spell.EquippedItemClass,
                spell.EquippedItemSubclassMask);
        }
        PlayerActions? cooldowns = pet ? AddressedCooldownStore(actor) : ActionsFor(actor);
        return SpellTooltipRequirementLaw.Rows(spell, _spellCatalog, new SpellTooltipCaster
        {
            Pet = pet,
            Form = body.Fields.ShapeshiftForm,
            ItemName = TooltipItemName,
            Carries = entry => ActorCarriesItem(body, entry),
            FormName = form => _shapeshiftForms?.TryGet(form, out ShapeshiftFormInfo info) == true ? info.Name : "",
            EquippedItemName = equipped,
            EquippedItemMet = pet || equipped is null || ActorWearsRequiredItem(spell, body),
            // Category only: a global cooldown is not this spell's own recovery.
            CooldownRemaining = cooldowns?.CooldownRemaining(spell.Id, NowSeconds(), spell.Category) ?? 0,
            Chance = effect => effect switch
            {
                20 => body.Fields.GetF32(ObjectFields.PLAYER_DODGE_PERCENTAGE),
                22 => body.Fields.GetF32(ObjectFields.PLAYER_PARRY_PERCENTAGE),
                23 => body.Fields.GetF32(ObjectFields.PLAYER_BLOCK_PERCENTAGE),
                78 => body.Fields.GetF32(ObjectFields.PLAYER_CRIT_PERCENTAGE),
                _ => null,
            },
            Strings = InventoryGlobalString,
        });
    }

    /// <summary>An item's name for a tooltip row, asked for when this session has not met it yet.</summary>
    private string? TooltipItemName(uint entry)
    {
        if (_items is null || entry == 0) return null;
        if (!_items.TryGet(entry, out ItemTemplate? item) && _net is not null) _items.Require(entry, 0, _net);
        return item?.Name;
    }

    /// <summary>One copy anywhere on the body: worn, bagged or on the keyring.</summary>
    private bool ActorCarriesItem(WorldEntity body, uint entry)
    {
        for (int slot = 0; slot < InventoryUiLaw.KeyringAddressableSlots; slot++)
            if (body.Fields.PlayerKeyringSlot(slot) is var key && key != 0 &&
                _entities.TryGet(key, out WorldEntity ring) && ring.Entry == entry) return true;
        foreach (ulong guid in EnumeratePlayerInventoryGuids(body))
            if (guid != 0 && _entities.TryGet(guid, out WorldEntity item) && item.Entry == entry) return true;
        return false;
    }

    /// <summary>
    /// Player::HasItemFitToSpellRequirements: a worn, unbroken item of the class and one of the
    /// subclasses. AttributesEx3 can narrow a weapon to one hand.
    /// </summary>
    private bool ActorWearsRequiredItem(in SpellInfo spell, WorldEntity body)
    {
        if (_items is null) return true;
        bool mainOnly = (spell.AttributesEx3 & 0x400) != 0, offOnly = (spell.AttributesEx3 & 0x0100_0000) != 0;
        for (int slot = 0; slot < 19; slot++)
        {
            if (mainOnly && slot != 15 || offOnly && slot != 16) continue;
            ulong guid = body.Fields.PlayerInventorySlot(slot);
            if (guid == 0 || !_entities.TryGet(guid, out WorldEntity worn) ||
                !_items.TryGet(worn.Entry, out ItemTemplate? item) || item is null ||
                item.Class != (uint)spell.EquippedItemClass || item.Subclass >= 32 ||
                (spell.EquippedItemSubclassMask & (1u << (int)item.Subclass)) == 0) continue;
            if (item.MaxDurability == 0 || worn.Fields.ItemDurability != 0) return true;
        }
        return false;
    }
}
