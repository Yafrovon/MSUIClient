using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private MailTemplateCatalog? _mailTemplates;
    private bool _mailTemplatesLoaded;
    private bool _mailOpenedBackpack;

    private string MailTemplateBody(uint id)
    {
        if (!_mailTemplatesLoaded)
        {
            _mailTemplatesLoaded = true;
            try { if (_mpq is not null) _mailTemplates = MailTemplateCatalog.Load(_mpq); }
            catch (Exception e) { Console.WriteLine($"[mail] MailTemplate.dbc load failed: {e.Message}"); }
        }
        return _mailTemplates?.Body(id) ?? "";
    }

    /// <summary>Who the mail is from, or null while the name is still on its way.</summary>
    private string? MailSenderName(MailRow row)
    {
        string? name = null;
        if (row.Type == MailContentLaw.FromPlayer)
        {
            if (row.Stationery == MailContentLaw.GameMasterStationery)
                return InventoryGlobalString("GM_EMAIL_NAME", "Game Master");
            if (row.Sender != 0) _playerNames.TryGetValue(row.Sender, out name);
        }
        else if (row.Type == MailContentLaw.FromAuction)
        {
            EnsureAuctionCatalogs();
            if (_auctionHouses?.TryGet(row.SenderId, out AuctionHouseCatalog.House house) == true) name = house.Name;
        }
        else if (row.Type == MailContentLaw.FromCreature) _creatureNames.TryGetValue(row.SenderId, out name);
        else if (row.Type == MailContentLaw.FromGameObject &&
                 _gameObjectTemplates.TryGetValue(row.SenderId, out GameObjectTemplate? template)) name = template.Name;
        return string.IsNullOrEmpty(name) ? null : name;
    }

    /// <summary>Ask for every name and item that the list needs before it can be read.</summary>
    private void RequestMailNames(MailRow row)
    {
        if (row.Type == MailContentLaw.FromCreature && TryBeginCreatureQuery(row.SenderId))
            _net?.CreatureQuery(row.SenderId, 0);
        else if (row.Type == MailContentLaw.FromGameObject && row.SenderId != 0 &&
                 !_gameObjectTemplates.ContainsKey(row.SenderId) && _gameObjectTemplatePending.Add(row.SenderId))
            _net?.GameObjectQuery(row.SenderId, 0);
        if (MailContentLaw.ParseSubject(row.Type, row.Subject) is { } auction && _net is not null)
            _items?.Require(auction.Item, 0, _net);
    }

    private string MailSubject(MailRow row)
    {
        if (row.Type != MailContentLaw.FromAuction) return row.Subject;
        if (MailContentLaw.ParseSubject(row.Type, row.Subject) is not { FormatKey: { } key } auction) return row.Subject;
        return AuctionMailItemName(auction) is { } item
            ? LootChatLaw.Fill(InventoryGlobalString(key, "%s"), item) : "";
    }

    private string? AuctionMailItemName(in MailContentLaw.AuctionSubject auction) =>
        _items?.TryGet(auction.Item, out ItemTemplate? item) == true && item is not null
            ? _itemRandomProperties?.ItemName(item.Name, auction.RandomProperty) ?? item.Name : null;

    /// <summary>The letter's text. An auction mail has none: its figures are drawn as an invoice.</summary>
    private string MailLetterText(MailRow row) =>
        row.Type == MailContentLaw.FromAuction ? ""
        : row.ItemTextId != 0 ? _mailBodies.GetValueOrDefault(row.ItemTextId, "")
        : row.TemplateId != 0 ? MailTemplateBody(row.TemplateId) : "";

    /// <summary>An emptied auction mail or bare parcel leaves the inbox by itself, as in 1.12.</summary>
    private void DeleteEmptiedMail(uint id, uint action)
    {
        if (_mail.FirstOrDefault(row => row.Id == id) is not { } mail || TacticalFreezeBlocksLiveCommands ||
            !MailContentLaw.DeleteWhenEmptied(action, mail.Type, mail.Checked, mail.ItemEntry != 0,
                mail.Money, mail.ItemTextId != 0 || mail.TemplateId != 0)) return;
        if (_openMailId == id) CloseOpenMail(playSound: true, autoDelete: false);
        bool sent = _net?.MailDelete(_mailboxGuid, id) == true;
        EmitInterface("mail", "delete-emptied", sent ? "SENT" : "SEND_FAILED", _mailboxGuid, $"mail={id}");
    }

    private void DrawMailInvoice(ImDrawListPtr dl, MailRow row, Vector2 origin, float s, Vector4 clip)
    {
        if (MailContentLaw.ParseSubject(row.Type, row.Subject) is not { HasInvoice: true } auction ||
            AuctionMailItemName(auction) is not { } item ||
            !_mailBodies.TryGetValue(row.ItemTextId, out string? body) ||
            MailContentLaw.ParseInvoice(body) is not { } invoice) return;
        if (!_playerNames.TryGetValue(invoice.OtherParty, out string? party))
        {
            // Asked for once per name; the figures wait for it, as they do in the original.
            if (invoice.OtherParty != 0 && _mailInvoiceNamesAsked.Add(invoice.OtherParty))
                _net?.NameQuery(invoice.OtherParty);
            return;
        }

        const string font = "InvoiceTextFontNormal";
        bool sold = auction.Outcome == MailContentLaw.Sold;
        string how = "(" + (invoice.BoughtOut ? InventoryGlobalString("BUYOUT", "Buyout")
            : InventoryGlobalString("HIGH_BIDDER", "High Bidder")) + ")";
        float pitch = GameText.LinePitch(font, s);
        Vector2 at = MailUiLaw.At(MailUiLaw.OpenMailScrollFrame.ScaledMin(origin, s), MailUiLaw.InvoiceItem, s);
        string title = sold
            ? InventoryGlobalString("ITEM_SOLD_COLON", "Item sold:") + " " + item
            : InventoryGlobalString("ITEM_PURCHASED_COLON", "Item bought:") + " " + item + "  " + how;
        int line = 0;
        foreach (string part in WrapTooltipText(title, font, s, MailUiLaw.InvoiceItemWidth * s))
            GameText.Draw(dl, font, part, MailUiLaw.TextLine(at, pitch, line++), s);
        Vector2 who = MailUiLaw.TextLine(at, pitch, line) + MailUiLaw.InvoicePartyGap * s;
        string partyLine = InventoryGlobalString(sold ? "PURCHASED_BY_COLON" : "SOLD_BY_COLON",
            sold ? "Buyer:" : "Seller:") + " " + party;
        GameText.Draw(dl, font, partyLine, who, s);
        if (sold)
            GameText.Draw(dl, "InvoiceTextFontSmall", how, MailUiLaw.InvoiceHow(who,
                GameText.MeasureWidth(font, partyLine, s), pitch,
                GameText.LinePitch("InvoiceTextFontSmall", s), s), s);

        Vector2 figure = MailUiLaw.TextLine(who, pitch, 1) + MailUiLaw.InvoiceFirstFigure * s;
        Vector2 lineAt = MailUiLaw.TextLine(who, pitch, 1) + MailUiLaw.InvoiceBuyerLine * s;
        if (sold)
        {
            Figure("SALE_PRICE_COLON", "Sale price:", invoice.Bid, "", 0xffffffff);
            figure = MailUiLaw.TextLine(figure, pitch, 1) + MailUiLaw.InvoiceNextFigure * s;
            Figure("DEPOSIT_COLON", "Deposit:", invoice.Deposit, "+", 0xffffffff);
            figure = MailUiLaw.TextLine(figure, pitch, 1) + MailUiLaw.InvoiceNextFigure * s;
            Figure("AUCTION_HOUSE_CUT_COLON", "House cut:", invoice.HouseCut, "-", 0xff0000ff);
            lineAt = MailUiLaw.TextLine(figure, pitch, 1) + MailUiLaw.InvoiceSellerLine * s;
            figure = MailUiLaw.TextLine(figure, pitch, 1) + MailUiLaw.InvoiceTotal * s;
            Figure("AMOUNT_RECEIVED_COLON", "You received:", invoice.Received, "", 0xffffffff);
        }
        else Figure("AMOUNT_PAID_COLON", "You paid:", invoice.Bid, "", 0xffffffff);
        DrawArt(dl, @"Interface\MailFrame\UI-MailFrame-InvoiceLine", lineAt, MailUiLaw.InvoiceLineSize, s);

        void Figure(string key, string fallback, uint copper, string sign, uint color)
        {
            GameText.DrawRightAligned(dl, font, InventoryGlobalString(key, fallback), figure, s);
            Vector2 money = MailUiLaw.InvoiceMoney(figure, pitch, s);
            DrawMailMoneyDisplay(dl, copper, money, s, color, "OpenMailInvoice" + key, clip);
            if (sign.Length == 0) return;
            float width = MailUiLaw.Money(copper).Sum(part => GameText.MeasureWidth("NumberFontNormal",
                part.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), s) + MailUiLaw.CoinSize.X * s) +
                Math.Max(0, MailUiLaw.Money(copper).Count - 1) * MailUiLaw.MoneyCoinGap * s;
            GameText.DrawRightAligned(dl, font, sign, MailUiLaw.InvoiceSign(figure, width, s), s);
        }
    }

    private readonly HashSet<ulong> _mailInvoiceNamesAsked = [];
}
