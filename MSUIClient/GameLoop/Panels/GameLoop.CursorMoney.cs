using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>
/// Money on the cursor: a click on a coin of the backpack's purse asks how many, and the coins go
/// onto a trade, a mail or a friendly player. The purse is the driven body's. Dropping only fills in
/// the window's own amount; Trade or Send still has to be pressed there.
/// </summary>
public sealed partial class GameLoop
{
    private const int CoinSplitContainer = -201;

    private (ulong Actor, uint Copper) _cursorMoney;
    private (ulong Actor, ulong Partner, uint Copper) _tradeDropMoney;   // waits for the window it asked for
    private int _coinSplitColumn;

    private uint ControlledPurse => _entities.TryGet(ControlledGuid, out WorldEntity body) ? body.Fields.Coinage : 0;

    private uint HeldMoney => _cursorMoney.Copper == 0 ? 0
        : CursorMoneyLaw.Held(_cursorMoney.Actor, _cursorMoney.Copper, ControlledGuid, ControlledPurse);

    private uint PickableMoney => CursorMoneyLaw.Available(ControlledPurse, HeldMoney, _tradeOpen ? _tradeMoney : 0);

    /// <summary>One coin column of the purse was clicked: put held coins back, or ask how many.</summary>
    private void ClickPurseCoin(int column, Vector2 purseTopRight)
    {
        if (!CanAuthorControlledOrSelf || HasCarriedItem) return;
        if (HeldMoney != 0)
        {
            _cursorMoney = default;
            PlayUiSound("igBackPackCoinSelect");
            return;
        }
        if (CursorMoneyLaw.MostCoins(PickableMoney, column) is not (> 0 and var most)) return;
        CancelStackSplit();
        _coinSplitColumn = column;
        (_splitContainer, _splitSlot, _splitMaximum) = (CoinSplitContainer, 0, most);
        (_splitCount, _splitTyped, _splitOwnerTopRight, _splitOwnerVisible) = (1, false, purseTopRight, true);
        PlayUiSound("igBackPackCoinSelect");
    }

    /// <summary>The purse can change under the open question; false closes it.</summary>
    private bool RefreshCoinSplit()
    {
        _splitMaximum = CursorMoneyLaw.MostCoins(PickableMoney, _coinSplitColumn);
        _splitCount = StackSplitUiLaw.Clamp(_splitCount, _splitMaximum);
        return _splitOwnerVisible && _splitMaximum > 0;
    }

    private void DrawCoinSplitIcon(ImDrawListPtr draw, Vector2 frameMin, float scale)
    {
        uint icons = _gameplayArt?.Handle(@"Interface\MoneyFrame\UI-MoneyIcons") ?? 0;
        if (icons == 0) return;
        Vector2 min = StackSplitUiLaw.Point(frameMin, StackSplitUiLaw.CoinIcon, scale);
        draw.AddImage((nint)icons, min, min + new Vector2(16f) * scale,
            new Vector2(_coinSplitColumn * .25f, 0), new Vector2((_coinSplitColumn + 1) * .25f, 1));
    }

    private void PickUpCoins(int coins)
    {
        uint copper = (uint)coins * CursorMoneyLaw.Unit(_coinSplitColumn);
        if (!CanAuthorControlledOrSelf || copper == 0 || copper > PickableMoney) return;
        ClearCarriedItem();
        ClearActionBarCursorOnEscape();
        _cursorMoney = (ControlledGuid, copper);
        PlayUiSound("igBackPackCoinOK");
    }

    private void DrawCursorMoney(float scale)
    {
        if (_cursorMoney.Copper == 0) return;
        // The cursor holds one thing: an item or a spell picked up now replaces the coins.
        if (HasCarriedItem || HasActionBarCursor || HeldMoney == 0) { _cursorMoney = default; return; }
        uint icon = _gameplayArt?.Handle(LootInteractionLaw.CoinIcon(HeldMoney)) ?? 0;
        if (icon == 0) return;
        Vector2 min = ImGui.GetIO().MousePos + new Vector2(12f) * scale;
        ImGui.GetForegroundDrawList().AddImage((nint)icon, min, min + new Vector2(32f) * scale,
            Vector2.Zero, Vector2.One, 0xccffffff);
    }

    /// <summary>A left click in the world with coins in hand: a friendly player is asked to trade,
    /// anywhere else puts them back. True when the click was used.</summary>
    private bool TryDropMoneyInWorld(ulong picked)
    {
        if (HeldMoney == 0) return false;
        if (!TryTradeMoneyWith(picked)) _cursorMoney = default;
        return true;
    }

    private bool TryTradeMoneyWith(ulong guid)
    {
        if (guid == 0 || guid == ControlledGuid || HeldMoney is not (> 0 and var held) || !CanAuthorControlledOrSelf ||
            !_entities.TryGet(guid, out WorldEntity player) || !player.IsPlayer ||
            !_entities.TryGet(ControlledGuid, out WorldEntity self) ||
            ReactionBetween(self, player) != FactionReaction.Friendly) return false;
        if (_tradeOpen)
        {
            if (guid != _tradePartnerGuid) return false;
            OfferHeldMoney();
            return true;
        }
        if (RequestTradeWith(guid)) _tradeDropMoney = (ControlledGuid, guid, held);
        _cursorMoney = default;
        return true;
    }

    /// <summary>A trade window opened. The coins go in only when it is the one they asked for: another
    /// player's request may have been answered first.</summary>
    private void OfferDroppedMoney()
    {
        (ulong actor, ulong partner, uint copper) = _tradeDropMoney;
        _tradeDropMoney = default;
        if (CursorMoneyLaw.OpensForDrop(actor, partner, ControlledGuid, _tradePartnerGuid)) AddTradeMoney(copper);
    }

    private void OfferHeldMoney()
    {
        if (HeldMoney is > 0 and var held && AddTradeMoney(held)) _cursorMoney = default;
    }

    /// <summary>Raises our offer in the open trade. Both sides still have to press Trade.</summary>
    private bool AddTradeMoney(uint copper)
    {
        if (!_tradeOpen || !CanAuthorControlledOrSelf ||
            CursorMoneyLaw.Added((uint)Math.Max(0, _tradeMoney), copper, ControlledPurse) is not { } total) return false;
        if (RefuseTacticalFreezeLiveCommand("changing a trade offer")) return false;
        if (RefuseTacticalFrozenActor(_tradePartnerGuid, "change a trade with them")) return false;
        int offer = TradeOfferLaw.OfferedMoney((int)Math.Min(int.MaxValue, total), ControlledPurse);
        if (_net?.SetTradeGold((uint)offer) != true) return false;
        _tradeMoney = offer;
        _tradeOfferTouched = true;
        _tradeAccepted = _tradePartnerAccepted = false;   // any change un-accepts both sides
        PlayUiSound("igBackPackCoinSelect");
        return true;
    }

    /// <summary>A click on the open window beside its buttons and fields.</summary>
    private bool MoneyDroppedOnWindow() => HeldMoney != 0 && ImGui.IsWindowHovered() &&
        !ImGui.IsAnyItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Left);

    /// <summary>Adds the coins to the amount of the letter being written; Send asks before they go.</summary>
    private void PutHeldMoneyInMail()
    {
        uint already = _mailCodMode ? 0 : MailAmountCopper();
        if (_mailSendPending || CursorMoneyLaw.Added(already, HeldMoney, ControlledPurse) is not { } total) return;
        _mailCodMode = false;
        (_mailGoldInput, _mailSilverInput, _mailCopperInput) =
            ((int)(total / 10_000), (int)(total / 100 % 100), (int)(total % 100));
        _cursorMoney = default;
        PlayUiSound("igBackPackCoinSelect");
    }
}
