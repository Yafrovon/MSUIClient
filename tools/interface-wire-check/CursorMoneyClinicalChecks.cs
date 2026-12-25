using MSUIClient;
using MSUIClient.Engine.UI;

/// <summary>Money on the cursor: how much may be picked up, where it may go, and that a drop alone
/// never sends it.</summary>
internal static class CursorMoneyClinicalChecks
{
    public static void Run()
    {
        Law();
        Wiring();
    }

    private static void Law()
    {
        const uint purse = 1_23_45_67;   // 123 gold 45 silver 67 copper
        Check(CursorMoneyLaw.Unit(0) == 10_000 && CursorMoneyLaw.Unit(1) == 100 && CursorMoneyLaw.Unit(2) == 1 &&
              CursorMoneyLaw.MostCoins(purse, 0) == 123 && CursorMoneyLaw.MostCoins(purse, 1) == 12_345 &&
              CursorMoneyLaw.MostCoins(purse, 2) == 1_234_567 && CursorMoneyLaw.MostCoins(99, 1) == 0,
            "a purse column offers the wrong number of coins");
        Check(CursorMoneyLaw.Held(7, 500, 7, purse) == 500 && CursorMoneyLaw.Held(7, 500, 8, purse) == 0 &&
              CursorMoneyLaw.Held(7, 500, 7, 300) == 300 && CursorMoneyLaw.Held(0, 500, 0, purse) == 0,
            "held money outlives its body or its purse");
        Check(CursorMoneyLaw.Available(1000, 300, 200) == 500 && CursorMoneyLaw.Available(1000, 900, 200) == 0 &&
              CursorMoneyLaw.Available(1000, 0, -5) == 1000,
            "the purse does not leave out what is held and offered");
        Check(CursorMoneyLaw.Added(200, 300, 1000) == 500u && CursorMoneyLaw.Added(800, 300, 1000) is null &&
              CursorMoneyLaw.Added(200, 0, 1000) is null && CursorMoneyLaw.Added(uint.MaxValue, 5, uint.MaxValue) is null,
            "a drop is not added to the window's amount, or goes past the purse");
        Check(CursorMoneyLaw.OpensForDrop(7, 9, 7, 9) && !CursorMoneyLaw.OpensForDrop(7, 9, 7, 8) &&
              !CursorMoneyLaw.OpensForDrop(7, 9, 6, 9) && !CursorMoneyLaw.OpensForDrop(0, 0, 0, 0),
            "coins meant for one player went into another's trade");
        Check(LootInteractionLaw.CoinIcon(5) != LootInteractionLaw.CoinIcon(500_000), "the cursor's coin never changes");
    }

    private static void Wiring()
    {
        string Source(params string[] path) => SourceText.Read(
            Path.Combine([ClientConfig.FindRepoRoot(), "MSUIClient", "GameLoop", .. path]));
        string money = Source("Panels", "GameLoop.CursorMoney.cs");
        foreach (string send in new[] { "AcceptTrade(", "SendMail(", "SendCurrentMail(", "BeginTrade(", "_net.PlayerGuid", "LocalPlayerGuid" })
            Check(!money.Contains(send, StringComparison.Ordinal), $"cursor money uses {send}");
        int offer = money.IndexOf("private bool AddTradeMoney", StringComparison.Ordinal);
        int gold = money.IndexOf(".SetTradeGold(", offer, StringComparison.Ordinal);
        Check(offer > 0 && gold > money.IndexOf("RefuseTacticalFrozenActor(", offer, StringComparison.Ordinal) &&
              gold > money.IndexOf("RefuseTacticalFreezeLiveCommand(", offer, StringComparison.Ordinal),
            "a frozen world still changes the offer");
        string bags = Source("Panels", "GameLoop.Inventory.cs");
        int clear = bags.IndexOf("private void ClearCarriedItem()", StringComparison.Ordinal);
        Check(clear > 0 && bags.IndexOf("_cursorMoney = default;", clear, StringComparison.Ordinal) is var gone and > 0 &&
              gone < bags.IndexOf("private void ClearCarriedItemOnEscape()", StringComparison.Ordinal) &&
              Source("Panels", "GameLoop.Pet.cs").Contains("ClearCarriedItem();", StringComparison.Ordinal),
            "coins stay on the cursor across a change of body");
        Check(Source("Panels", "GameLoop.Settings.cs").Contains("HeldMoney != 0", StringComparison.Ordinal) &&
              bags.Contains("ClickPurseCoin(", StringComparison.Ordinal) &&
              Source("Panels", "GameLoop.Trade.cs").Contains("OfferHeldMoney()", StringComparison.Ordinal) &&
              Source("Panels", "GameLoop.Mail.cs").Contains("PutHeldMoneyInMail()", StringComparison.Ordinal) &&
              Source("Panels", "GameLoop.TradeOffer.cs").Contains("TryTradeMoneyWith(guid)", StringComparison.Ordinal) &&
              Source("Combat", "GameLoop.Targeting.cs").Contains("TryDropMoneyInWorld(", StringComparison.Ordinal),
            "coins cannot be picked up, dropped or put back");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException("cursor money: " + message);
    }
}
