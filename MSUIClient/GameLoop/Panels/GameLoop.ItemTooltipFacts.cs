using System.Numerics;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    /// <summary>How deep a recipe's product is being described; a recipe can make another recipe.</summary>
    private int _itemTooltipDepth;
    private const int ItemTooltipMaxDepth = 4;

    private SpellInfo? TooltipSpell(uint id) =>
        id != 0 && _spellCatalog?.TryGet(id, out SpellInfo spell) == true ? spell : null;

    /// <summary>
    /// "Locked" and what opens it, for a lockbox the server has not flagged as unlocked. Only a real
    /// item can be locked; a link or a vendor's row says nothing about it.
    /// </summary>
    private IEnumerable<PreparedItemTooltipPaintOp> ItemLockLines(ItemTemplate item, WorldEntity? instance,
        uint instanceFlags, ulong owner)
    {
        if (item.LockId == 0 || instance is not { Guid: not 0 } ||
            (instanceFlags & InventoryUiLaw.ItemDynamicUnlocked) != 0) return [];
        EnsureLockCatalog();
        if (_locks?.Slots(item.LockId) is not { Count: > 0 } slots) return [];
        _entities.TryGet(owner, out WorldEntity? body);
        uint Skill(uint spell) => body is null ? 0
            : body.Fields.PlayerSkillValueWithBonuses(_skillLines?.SpellLine(spell) ?? 0);
        GameObjectLockOutcome outcome = GameObjectLockLaw.Resolve(slots, TooltipKnownSpells(owner), TooltipSpell,
            Skill, entry => body is not null && ActorCarriesItem(body, entry), static _ => true, item.ItemLevel,
            out GameObjectLockMatch? tried);
        return LockTooltipLaw.ItemLines(slots, outcome, tried, TooltipItemName, _locks.TypeName, InventoryGlobalString)
            .Select(line => PreparedItemTooltipColored(line.Text, SharedGameTooltipToneColor(line.Tone, null)));
    }

    private IReadOnlySet<uint> TooltipKnownSpells(ulong owner) =>
        _actionsByGuid is not null && _actionsByGuid.TryGetValue(owner, out PlayerActions? actions)
            ? actions.KnownSpells : new HashSet<uint>();

    /// <summary>Whether what this item teaches is already known to the body, or to its pet.</summary>
    private bool ItemTeachesKnownSpell(ItemTemplate item, IReadOnlySet<uint> known)
    {
        if (item.Spells.Any(spell => spell.Trigger == 6 && spell.SpellId != 0 && known.Contains(spell.SpellId)))
            return true;
        return ItemTooltipLaw.Teaches(item, TooltipSpell) is { } taught && ItemTooltipLaw.Known(taught.SpellId,
            taught.Pet ? _petBookSpells.Select(PetSpellBookUiLaw.SpellId) : known, _skillLines);
    }

    /// <summary>Under a recipe's own line: the product's whole tooltip, then the reagents.</summary>
    private IEnumerable<PreparedItemTooltipPaintOp> RecipeLines(uint itemSpell, ulong owner)
    {
        if (_spellCatalog is null || ItemTooltipLaw.RecipeOf(itemSpell, TooltipSpell) is not { } recipe) return [];
        var lines = new List<PreparedItemTooltipPaintOp>();
        PreparedItemTooltipPaintOp blank = PreparedItemTooltipColored("", Vector4.One, wrap: true);
        if (_itemTooltipDepth < ItemTooltipMaxDepth && TooltipItemName(recipe.Product) is not null &&
            _items!.TryGet(recipe.Product, out ItemTemplate? product) && product is not null)
        {
            _itemTooltipDepth++;
            try
            {
                lines.Add(blank);
                lines.AddRange(PrepareItemTooltipBodySnapshot(product, 1, ownerGuid: owner).Operations);
            }
            finally { _itemTooltipDepth--; }
        }
        // One missing name holds the whole line back until the item cache answers.
        var reagents = _spellCatalog.Reagents(recipe.SpellId)
            .Select(row => (Name: TooltipItemName(row.ItemId), row.Count)).ToArray();
        if (reagents.Length > 0 && reagents.All(row => row.Name is not null))
        {
            lines.Add(blank);
            lines.Add(PreparedItemTooltipColored(SpellTooltipLaw.Format(
                InventoryGlobalString("ITEM_REQ_SKILL", "Requires %s"), string.Join(", ", reagents.Select(row =>
                    row.Count > 1 ? $"{row.Name} ({row.Count})" : row.Name))), Vector4.One, wrap: true));
        }
        return lines;
    }

    /// <summary>What is left of the item's own use cooldown on the body that carries it.</summary>
    private double ItemUseCooldown(ItemTemplate item, ulong owner)
    {
        if (_actionsByGuid is null || !_actionsByGuid.TryGetValue(owner, out PlayerActions? actions)) return 0;
        foreach (ItemSpellTemplate use in item.Spells)
        {
            if (use.SpellId == 0 || use.Trigger is not (0 or 5) || TooltipSpell(use.SpellId) is not { } spell) continue;
            // The global cooldown is not the item's.
            spell = spell with { StartRecoveryCategory = 0, Category = use.Category != 0 ? use.Category : spell.Category };
            return actions.CooldownRemaining(use.SpellId, item.Entry, spell, NowSeconds());
        }
        return 0;
    }

    /// <summary>A player's name for a tooltip line, asked for once when it is not known.</summary>
    private string? TooltipPlayerName(ulong guid)
    {
        if (guid == 0) return null;
        if (_playerNames.TryGetValue(guid, out string? name)) return name.Length > 0 ? name : null;
        if (guid == LocalPlayerGuid && _net is not null) return _net.PlayerName;
        if (_queriedPlayerNames.Add(guid)) _net?.NameQuery(guid);
        return null;
    }

    /// <summary>The copy of an action bar's item on the driven body, worn or bagged.</summary>
    private WorldEntity? CarriedInstance(uint entry)
    {
        if (!_entities.TryGet(ControlledGuid, out WorldEntity body)) return null;
        foreach (ulong guid in EnumeratePlayerInventoryGuids(body))
            if (guid != 0 && _entities.TryGet(guid, out WorldEntity item) && item.Entry == entry) return item;
        return null;
    }

    /// <summary>ItemButtonTemplate's Count: right aligned, 5 in and 2 up from the lower right corner.</summary>
    private static void DrawItemStackCount(ImGuiNET.ImDrawListPtr draw, uint count, Vector2 max, float scale)
    {
        if (count < 2) return;
        GameText.DrawRightAligned(draw, "NumberFontNormal", count.ToString(),
            max - new Vector2(5f * scale, GameText.EmPixels("NumberFontNormal", scale) + 2f * scale), scale);
    }

    /// <summary>Every action bar's tooltip for what is not a spell: the carried item, or a macro's name.</summary>
    private void OfferActionTooltip(in GameTooltipOwnerKey tooltipOwner, ActionSlot action,
        ItemTemplate? itemInfo, string title)
    {
        (Vector2 anchor, Vector2 pivot) = DefaultItemTooltipSeat();
        if (itemInfo is not null)
        {
            WorldEntity? carried = CarriedInstance(itemInfo.Entry);
            ItemTooltipBodySnapshot tooltipBody = PrepareItemTooltipBodySnapshot(itemInfo,
                carried?.Fields.ItemStackCount ?? 1, liveInstance: carried);
            OfferPreparedItemTooltip(tooltipOwner, tooltipBody, anchor, nextWindowPivot: pivot);
        }
        else if (action.Kind == ActionSlot.Macro && title.Length > 0)
            OfferOwnerAnchoredSharedGameTooltip(tooltipOwner, [new(title, GameTooltipTextTone.White)], anchor, pivot);
    }

    /// <summary>GameTooltip_SetDefaultAnchor for an item: the action buttons' lower right corner.</summary>
    private (Vector2 Anchor, Vector2 Pivot) DefaultItemTooltipSeat() =>
        (SharedGameTooltipDefaultAnchor(ImGuiNET.ImGui.GetIO().DisplaySize, Vector2.Zero, GameplayUiScale(),
            CurrentUiParentManagedState()), Vector2.One);
}
