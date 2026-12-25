using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    /// <summary>The full link of an item, its permanent enchant, suffix and seed taken from the real one.</summary>
    private string ItemLinkOf(ItemTemplate item, WorldEntity? instance)
    {
        if (instance is null || (instance.Fields.ItemFlags & InventoryUiLaw.ItemDynamicWrapped) != 0)
            return UiTextMarkupLaw.ItemLink(item.Entry, item.Name, item.Quality);
        return UiTextMarkupLaw.ItemLink(item.Entry, ItemTooltipInstanceName(item, instance), item.Quality,
            unchecked((uint)instance.Fields.ItemRandomProperty), instance.Fields.ItemEnchantmentId(0),
            instance.Fields.ItemRandomSeed);
    }

    /// <summary>Another player's worn item as far as the server shows it: suffix and first enchant.</summary>
    private WorldEntity InspectLinkInstance(ObjectFields fields, int slot) =>
        RemoteTooltipInstance(fields.PlayerVisibleItemRandomProperty(slot), fields.PlayerVisibleItemEnchant(slot, 0));

    /// <summary>
    /// What every item button does first with a modified left click: Ctrl tries the item on, Shift
    /// links it into the open chat line. True when the click is spent.
    /// </summary>
    private bool LinkOrTryOnItem(ItemTemplate? item, WorldEntity? instance, bool leftClicked) =>
        item is not null && LinkOrTryOn(leftClicked, item.Entry, () => ItemLinkOf(item, instance));

    private bool LinkOrTryOn(bool leftClicked, uint entry, Func<string> link)
    {
        if (!leftClicked) return false;
        ImGuiIOPtr io = ImGui.GetIO();
        switch (ItemRefTooltipUiLaw.ItemButtonAction(io.KeyCtrl && entry != 0, io.KeyShift, _chatEditOpen))
        {
            case ItemRefClickAction.DressUp:
                TryOnDressUp(entry);
                return true;
            case ItemRefClickAction.InsertItemLink:
                InsertChatLink(link());
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// A recipe links what it makes. One that makes nothing (an enchant) links its own spell; a
    /// beast training entry links nothing.
    /// </summary>
    private bool LinkOrTryOnRecipe(ProfessionRecipe recipe, bool tradeSkill, bool leftClicked)
    {
        if (IsBeastTraining) return false;
        ItemTemplate? made = null;
        if (recipe.Product != 0) _items?.TryGet(recipe.Product, out made);
        if (tradeSkill) return LinkOrTryOnItem(made, null, leftClicked);
        return LinkOrTryOn(leftClicked, made?.Entry ?? 0,
            () => UiTextMarkupLaw.EnchantLink(recipe.SpellId, recipe.Name));
    }

    /// <summary>A link goes into the line whole or not at all: the server refuses a cut one.</summary>
    private void InsertChatLink(string link)
    {
        if (link.Length > 0 && _chatInput.Length + link.Length <= ChatInputLaw.MaxLineChars) InsertChatText(link);
    }
}
