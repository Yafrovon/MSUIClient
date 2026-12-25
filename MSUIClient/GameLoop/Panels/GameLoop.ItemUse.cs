using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>
/// Using an item on an item or a world object (a poison, an oil, a key), and what the client
/// refuses or asks before the use goes out.
/// </summary>
public sealed partial class GameLoop
{
    private const ushort UseTargetItem = 0x0010, UseTargetGameObject = 0x0800;

    /// <summary>The used item behind an armed item cursor; null when a spell armed it.</summary>
    private (ulong Actor, ulong Item, uint Entry, uint Spell)? _itemTargetUse;

    private void ArmItemTargetUse(WorldEntity instance, uint spellId)
    {
        CancelGroundTargeting();
        CancelItemTargeting();
        _itemTargetUse = (ControlledGuid, instance.Guid, instance.Entry, spellId);
        _itemCastSpell = spellId;
        EmitInterface("inventory", "use-target", "ARMED", instance.Guid,
            $"item={instance.Entry};spell={spellId};actor=0x{ControlledGuid:X};waitingForObject=true");
    }

    /// <summary>False when no used item armed the cursor. The same copy is found again by guid,
    /// so a move in the bags or a change of body cannot spend another one.</summary>
    private bool CommitItemTargetUse(uint spellId, ulong target, ushort flag)
    {
        if (_itemTargetUse is not { } intent) return false;
        CancelItemTargeting();
        if (!CanAuthorControlledOrSelf || ControlledGuid != intent.Actor || spellId != intent.Spell) return true;
        if (!UseItemCopy(intent.Item, intent.Entry, (target, flag)))
            ShowSpellError(spellId, "LOCAL_ITEM_MISSING", "That item is no longer available.", "LOCAL_GATE");
        return true;
    }

    private readonly HashSet<ulong> _agreedToBind = [];

    /// <summary>False when that copy is gone.</summary>
    private bool UseItemCopy(ulong guid, uint entry, (ulong Guid, ushort Flag)? target)
    {
        if (!_entities.TryGet(ControlledGuid, out WorldEntity actor) ||
            _items?.TryGet(entry, out ItemTemplate? template) != true || template is null) return false;
        foreach (var copy in EnumerateActionItemCopies(actor, entry))
        {
            if (copy.Item.Guid != guid) continue;
            SendItemUse(copy.Bag, copy.Slot, copy.Item, template, target: target, confirmed: true);
            return true;
        }
        return false;
    }

    /// <summary>True when the use stops here: refused with its red line, or waiting for an answer.</summary>
    private bool RefuseOrAskItemUse(byte bag, byte slot, WorldEntity instance, ItemTemplate item)
    {
        if (IsItemLocked(instance.Guid)) return true;
        if (!_entities.TryGet(ControlledGuid, out WorldEntity actor)) return false;
        bool worn = bag == InventoryUiLaw.PlayerInventoryBag && slot < 19;
        if (ItemUseRefusal(item, actor, worn) is { } key)
        {
            ShowUiError(InventoryGlobalString(key, "You can't use that item."));
            EmitInterface("inventory", "use", "REFUSED", instance.Guid, $"item={item.Entry};key={key}");
            return true;
        }
        // A bot's bag rows carry no item flags, so one answer per item has to do.
        if (!ItemUseLaw.AsksToBind(item.Bonding, ItemIsBound(instance) || _agreedToBind.Contains(instance.Guid)))
            return false;
        ulong owner = ControlledGuid, guid = instance.Guid;
        ShowBindConfirm(new(BindConfirmUiLaw.UseType, item.Entry,
            () => CanAuthorControlledOrSelf && ControlledGuid == owner && _entities.TryGet(guid, out _),
            () => { if (UseItemCopy(guid, item.Entry, null)) _agreedToBind.Add(guid); }));
        return true;
    }

    private string? ItemUseRefusal(ItemTemplate item, WorldEntity actor, bool worn)
    {
        if (ItemRequirementRefusal(item, actor) is { } refusal) return refusal;
        byte form = (byte)actor.Fields.ShapeshiftForm;
        uint? flags = _shapeshiftForms?.TryGet(form, out ShapeshiftFormInfo info) == true ? info.Flags : null;
        return ItemUseLaw.FormRefusesItems(form, flags, worn) ? ItemUseLaw.Shapeshifted : null;
    }

    private string? ItemRequirementRefusal(ItemTemplate item, WorldEntity actor)
    {
        (byte race, byte cls, _, _) = actor.Fields.Bytes0;
        // A driven body whose spells have not arrived yet reads as unknown, not as unable. The server
        // never sends a bot's skill and honor fields: no skill line at all means neither is known.
        bool ownFieldsKnown = actor.Fields.PlayerSkills().Any();
        IReadOnlySet<uint> known = ActionsFor(ControlledGuid).KnownSpells;
        var has = new ItemUseLaw.Actor(actor.Level, race, cls,
            InventoryUiLaw.IsItemProficient(item.Class, item.Subclass, ItemProficienciesFor(ControlledGuid)),
            item.RequiredSkill == 0 || !ownFieldsKnown ? null : actor.Fields.PlayerSkillValueWithBonuses(item.RequiredSkill),
            known.Count == 0 ? null : known.Contains(item.RequiredSpell),
            ownFieldsKnown ? actor.Fields.PlayerHighestHonorRank : null,
            item.RequiredReputationFaction != 0 && TryCurrentReputationRank(ControlledGuid,
                item.RequiredReputationFaction, race, cls, out byte rank) ? rank : null);
        var needs = new ItemUseLaw.Needs(item.RequiredLevel, item.AllowableRace, item.AllowableClass,
            Math.Max(1u, item.RequiredSkillRank), item.RequiredSpell != 0, item.RequiredHonorRank,
            item.RequiredReputationRank);
        return ItemUseLaw.RequirementRefusal(needs, has);
    }

    private bool ItemIsBound(WorldEntity instance)
    {
        if ((instance.Fields.ItemFlags & 1) != 0) return true;
        for (int i = 0; i < 7; i++)
            if (_enchantCatalog?.BindsItem(instance.Fields.ItemEnchantmentId(i)) == true) return true;
        return false;
    }
}
