using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private uint _itemRefEntry;
    private string _itemRefPayload = "";
    private uint _itemRefEnchantSpell;

    private void ActivateChatLink(UiTextLinkInfo link, ImGuiMouseButton button)
    {
        if (link.Payload.StartsWith("player:", StringComparison.OrdinalIgnoreCase))
        {
            string rawName = link.Payload[7..];
            string name = rawName.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .LastOrDefault() ?? "";
            if (name.Length == 0) return;
            switch (ItemRefTooltipUiLaw.PlayerAction(ImGui.GetIO().KeyShift,
                        _chatEditOpen, button == ImGuiMouseButton.Right))
            {
                case ItemRefClickAction.InsertPlayerName:
                    InsertChatText(name);
                    break;
                case ItemRefClickAction.OpenFriendMenu:
                    OpenFriendPopup(name, ImGui.GetIO().MousePos);
                    break;
                case ItemRefClickAction.Whisper:
                    OpenChatEditWith($"/w {name} ");
                    break;
            }
            return;
        }

        uint enchantSpell = 0;
        if (!ItemRefTooltipUiLaw.TryParseItem(link.Payload, out ItemRefTooltipUiLaw.ItemLinkParts parts) &&
            (!link.Payload.StartsWith("enchant:", StringComparison.OrdinalIgnoreCase) ||
             !uint.TryParse(link.Payload[8..], out enchantSpell) || TooltipSpell(enchantSpell) is null)) return;
        uint entry = parts.Entry;
        string itemMarkup = link.FullMarkup.Length > 0 ? link.FullMarkup : link.Markup;
        switch (ItemRefTooltipUiLaw.ItemAction(ImGui.GetIO().KeyCtrl,
                    ImGui.GetIO().KeyShift, _chatEditOpen, itemMarkup.Length > 0))
        {
            case ItemRefClickAction.DressUp:
                if (entry != 0) TryOnDressUp(entry);
                return;
            case ItemRefClickAction.InsertItemLink:
                InsertChatLink(itemMarkup);
                return;
            case ItemRefClickAction.None:
                return;
        }
        // The same link again puts the window away.
        bool repeated = link.Payload == _itemRefPayload && CloseItemRefTooltip();
        if (repeated) return;
        _itemRefEntry = entry;
        _itemRefEnchantSpell = enchantSpell;
        _itemRefPayload = link.Payload;
        if (entry != 0 && _items is not null && _net is not null) _items.Require(entry, 0, _net);
        EmitInterface("item-ref", "open", "OPENED", 0,
            $"entry={entry};control={ImGui.GetIO().KeyCtrl};payload={SanitizeEvidence(link.Payload)}");
    }

    private void DrawItemRefTooltip()
    {
        if ((_itemRefEntry == 0 && _itemRefEnchantSpell == 0) || _gameplayArt is null || _skin is null) return;
        ItemTooltipBodySnapshot body;
        if (_itemRefEnchantSpell != 0) body = PrepareEnchantLinkBody(_itemRefEnchantSpell);
        else if (_items?.TryGet(_itemRefEntry, out ItemTemplate? item) == true && item is not null &&
                 ItemRefTooltipUiLaw.TryParseItem(_itemRefPayload, out ItemRefTooltipUiLaw.ItemLinkParts parts))
            body = PrepareItemTooltipBodySnapshot(item, 1,
                liveInstance: RemoteTooltipInstance(parts.RandomProperty, parts.Enchant));
        else body = new([PreparedItemTooltipColored(
            InventoryGlobalString("RETRIEVING_ITEM_INFO", "Retrieving item information"), new(1f, .125f, .125f, 1f))]);

        // The shared item renderer lays the lines out; this window only adds room for its button.
        float scale = GameplayUiScale();
        if (PrepareInventoryItemTooltipRenderer(body, Vector2.Zero, Vector2.Zero) is not { } renderer) return;
        Vector2 size = ItemRefTooltipUiLaw.WindowSize(renderer.Size / scale);
        Vector2 logicalOrigin = ItemRefTooltipUiLaw.Origin(ImGui.GetIO().DisplaySize / scale, size);
        if (!BeginVanillaWindow("##item-ref-tooltip", logicalOrigin, size,
                out ImDrawListPtr draw, out Vector2 origin, out float s)) { ImGui.End(); return; }
        _skin.DrawBackdrop(draw, origin, origin + size * s, WowSkin.Tooltip);
        DrawPreparedItemTooltipLines(draw, renderer,
            ItemRefTooltipUiLaw.LinePosition(origin, 0, s) - renderer.Position);

        DrawImageButton(draw, "##item-ref-close",
            origin + ItemRefTooltipUiLaw.CloseOrigin(size) * s,
            ItemRefTooltipUiLaw.Close.Size * s,
            @"Interface\Buttons\UI-Panel-MinimizeButton-Up",
            @"Interface\Buttons\UI-Panel-MinimizeButton-Down",
            @"Interface\Buttons\UI-Panel-MinimizeButton-Highlight");
        if (ImGui.IsItemClicked()) CloseItemRefTooltip();
        ImGui.End();
    }

    /// <summary>An enchanting recipe has no item to show: its spell's name, needs and effect.</summary>
    private ItemTooltipBodySnapshot PrepareEnchantLinkBody(uint spellId)
    {
        SpellInfo spell = TooltipSpell(spellId)!.Value;
        SpellTooltipView view = BuildActorSpellTooltip(spell, 0, ControlledGuid);
        var lines = new List<PreparedItemTooltipPaintOp> { PreparedItemTooltipColored(view.Name, Vector4.One) };
        foreach (SpellTooltipRequirement row in view.Requirements ?? [])
            lines.Add(PreparedItemTooltipColored(row.Text,
                row.Met ? Vector4.One : new(1f, .125f, .125f, 1f), wrap: true));
        lines.Add(PreparedItemTooltipColored(view.Description, new(1f, .82f, 0f, 1f), wrap: true));
        return new([.. lines]);
    }

    private bool CloseItemRefTooltip()
    {
        if (_itemRefEntry == 0 && _itemRefEnchantSpell == 0) return false;
        uint entry = _itemRefEntry;
        _itemRefEntry = _itemRefEnchantSpell = 0;
        _itemRefPayload = "";
        EmitInterface("item-ref", "close", "CLOSED", 0, $"entry={entry}");
        return true;
    }
}
