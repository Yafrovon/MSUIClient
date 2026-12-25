using MSUIClient;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;
using Window = MSUIClient.Engine.UI.ItemOfferLaw.Window;

/// <summary>Trade, vendors, mail, auctions, trainers, professions and the dressing room.</summary>
internal static class TradeServicesClinicalChecks
{
    public static void Run()
    {
        CheckOffers();
        CheckTrade();
        CheckPrices();
        CheckMail();
        CheckAuctions();
        CheckTrainers();
        CheckProfessionsAndDressUp();
        CheckArchives();
        CheckWiring();
    }

    private static void CheckOffers()
    {
        var plain = new ItemOfferLaw.Item(0, 0, false, false, false, false);
        Window[] all = [Window.Trade, Window.Mail, Window.Auction];
        Check(all.All(window => ItemOfferLaw.Refusal(window, plain) is null &&
                  ItemOfferLaw.Refusal(window, plain with { Bonding = 4 }) is null),
            "an unbound item was refused although the server takes it");
        Check(ItemOfferLaw.Refusal(Window.Trade, plain with { Bound = true }) == "ERR_TRADE_BOUND_ITEM" &&
              ItemOfferLaw.Refusal(Window.Mail, plain with { Bound = true }) == "ERR_MAIL_BOUND_ITEM" &&
              ItemOfferLaw.Refusal(Window.Auction, plain with { Bound = true, Bonding = 4 }) == "ERR_AUCTION_QUEST_ITEM" &&
              all.All(window => ItemOfferLaw.Refusal(window, plain with { BagWithItems = true }) is not null),
            "a bound item or a filled bag was offered");
        Check(ItemOfferLaw.Refusal(Window.Trade, plain with { TemplateFlags = ItemOfferLaw.ConjuredFlag }) is null &&
              ItemOfferLaw.Refusal(Window.Trade, plain with { Timed = true }) is null &&
              ItemOfferLaw.Refusal(Window.Mail, plain with { TemplateFlags = ItemOfferLaw.ConjuredFlag }) == "ERR_MAIL_CONJURED_ITEM" &&
              ItemOfferLaw.Refusal(Window.Auction, plain with { Timed = true }) == "ERR_AUCTION_CONJURED_ITEM",
            "conjured items may be handed over but neither mailed nor auctioned");
        Check(ItemOfferLaw.Refusal(Window.Trade, plain with { Bound = true }, keptByOwner: true) is null,
            "a bound item must be allowed in the slot that is not traded");
    }

    private static void CheckTrade()
    {
        Check(TradeOfferLaw.Click(true, true) == TradeOfferLaw.SlotAction.Place &&
              TradeOfferLaw.Click(false, true) == TradeOfferLaw.SlotAction.TakeBack &&
              TradeOfferLaw.Click(false, false) == TradeOfferLaw.SlotAction.Arm &&
              TradeOfferLaw.FirstFreeSlot([true, false, false, false, false, false, false]) == 1 &&
              TradeOfferLaw.FirstFreeSlot([true, true, true, true, true, true, false]) == -1,
            "trade slot clicks or the free slot drifted");
        Check(TradeOfferLaw.OfferedMoney(500, 300) == 300 && TradeOfferLaw.OfferedMoney(-1, 300) == 0 &&
              TradeOfferLaw.OfferedMoney(200, 300) == 200,
            "a trade offered money that the purse does not hold");
        Check(TradeOfferLaw.EnchantOnColumn(true, 11, 22) == 22 && TradeOfferLaw.EnchantOnColumn(false, 11, 22) == 11,
            "each trade column must show the spell the other side cast");
        Check(TradeOfferLaw.LeashBroken(true, 11.2f * 11.2f) && !TradeOfferLaw.LeashBroken(true, 11f * 11f) &&
              TradeOfferLaw.LeashBroken(false, 0),
            "the trade distance drifted");
        Check(TradeOfferLaw.CloseReason(4, 0) != TradeOfferLaw.CloseReason(4, 1) &&
              TradeOfferLaw.CloseReason(0, 0) is null &&
              TradeOfferLaw.StatusLine(0, 0, 0, weAsked: false) is null &&
              TradeOfferLaw.StatusLine(0, 0, 0, weAsked: true) is { Kind: TradeOfferLaw.LineKind.Chat } &&
              TradeOfferLaw.AnswerWithCancel(3) && TradeOfferLaw.AnswerWithCancel(12) && !TradeOfferLaw.AnswerWithCancel(8),
            "trade status lines drifted");
        Check(Convert.ToHexString(WorldSession.BuildCastSpellOnItemBody(7421, 6, TradeOfferLaw.TargetTradeItem)) ==
                  "FD1C000000100106",
            "a spell on the partner's slot must name the trade slot, not an item");
    }

    private static void CheckPrices()
    {
        Check(VendorPriceLaw.Multiplier(72, true, 0, false) == .9f &&
              VendorPriceLaw.Multiplier(72, true, 7, false) == 1f - .1f - .1f &&
              VendorPriceLaw.Multiplier(72, false, 6, true) == 1f - .05f &&
              VendorPriceLaw.Multiplier(21, true, 18, false) == .9f &&
              VendorPriceLaw.Multiplier(0, true, 18, false) == 1f,
            "the standing and rank discount drifted");
        Check(VendorPriceLaw.Apply(105, .9f) == 95 && VendorPriceLaw.Apply(1, .8f) == 1,
            "a discounted price must round half up");
        Check(VendorPriceLaw.LargestPurchase(20, 1, 10, 95, uint.MaxValue) == 9 &&
              VendorPriceLaw.LargestPurchase(20, 1, 10, 1000, 4) == 4 &&
              VendorPriceLaw.LargestPurchase(20, 5, 10, 1000, 4) == 0 &&
              VendorPriceLaw.LargestPurchase(20, 5, 10, 1000, uint.MaxValue) == 1 &&
              VendorPriceLaw.LargestPurchase(200, 1, 0, 0, uint.MaxValue) == 200 &&
              VendorPriceLaw.LargestPurchase(1000, 1, 0, 0, uint.MaxValue) == 255 &&
              VendorPriceLaw.LargestPurchase(20, 1, 10, 9, uint.MaxValue) == 0,
            "a purchase could ask for more than one stack, the purse or the stock allows");
        Check(VendorPriceLaw.TooDear(102, 1, 100) && !VendorPriceLaw.TooDear(101, 1, 100),
            "a repair within rounding of the purse must be left to the server");
        Check(VendorPriceLaw.BuyRefusalKey(2) == "ERR_NOT_ENOUGH_MONEY" &&
              VendorPriceLaw.SellRefusalKey(2) == "ERR_VENDOR_NOT_INTERESTED",
            "vendor refusals must come from the archives' sentences");
    }

    private static void CheckMail()
    {
        Check(MailContentLaw.ParseSubject(2, "2589:0:1") is
                  { Item: 2589, RandomProperty: 0, HasInvoice: true, FormatKey: "AUCTION_WON_MAIL_SUBJECT" } &&
              MailContentLaw.ParseSubject(2, "15210:-7:3") is
                  { RandomProperty: -7, HasInvoice: false, FormatKey: "AUCTION_EXPIRED_MAIL_SUBJECT" } &&
              MailContentLaw.ParseSubject(0, "2589:0:1") is null && MailContentLaw.ParseSubject(2, "hello") is null,
            "an auction mail's coded subject was not understood");
        Check(MailContentLaw.ParseInvoice("             1A2:5000:9000:120:250") is { } sold &&
              sold.OtherParty == 0x1A2 && sold.Received == 4870 && !sold.BoughtOut &&
              MailContentLaw.ParseInvoice("1a2:9000:9000") is { BoughtOut: true, Deposit: 0, HouseCut: 0 } &&
              MailContentLaw.ParseInvoice("") is null,
            "an auction invoice was misread");
        Check(MailContentLaw.DeleteWhenEmptied(2, 0, 0, false, 0, hasLetter: false) &&
              !MailContentLaw.DeleteWhenEmptied(2, 0, 0, false, 0, hasLetter: true) &&
              !MailContentLaw.DeleteWhenEmptied(2, 2, 0, false, 10, hasLetter: false) &&
              MailContentLaw.DeleteWhenEmptied(1, 2, 0, false, 0, hasLetter: true) &&
              !MailContentLaw.DeleteWhenEmptied(1, 2, 0, true, 0, hasLetter: true) &&
              !MailContentLaw.DeleteWhenEmptied(1, 0, 0, false, 0, hasLetter: false) &&
              MailContentLaw.DeleteWhenEmptied(1, 0, MailContentLaw.CheckedCodPayment, false, 0, false) &&
              !MailContentLaw.DeleteWhenEmptied(4, 2, 0, false, 0, false),
            "a mail was thrown away with something left in it, or kept when empty");
        Check(MailContentLaw.ResultKey(0, 0, 0) == "ERR_MAIL_SENT" && MailContentLaw.ResultKey(1, 0, 0) is null &&
              MailContentLaw.ResultKey(0, 15, 0) == "ERR_MAIL_REACHED_CAP" &&
              MailContentLaw.ResultKey(2, 1, 50) == InventoryErrorUiLaw.GlobalStringKey(50),
            "mail results drifted");
        Check(WorldSession.BuildMailCreateTextItemBody(1, 2, 83)[12] == 83,
            "a copied quest letter must name its template");
    }

    private static void CheckAuctions()
    {
        Check(AuctionListLaw.Remaining(1_800_000, 0) == 1_800_000 &&
              AuctionFrameUiLaw.TimeLeftBucket((uint)AuctionListLaw.Remaining(1_800_000, 1)) == 1 &&
              AuctionListLaw.Ended(AuctionListLaw.Remaining(1000, 11.1)) &&
              !AuctionListLaw.Ended(AuctionListLaw.Remaining(1000, 10.9)) &&
              AuctionListLaw.Ended(AuctionListLaw.Remaining(unchecked((uint)-20_000), 0)),
            "auction rows do not age or end");
        AuctionListEntry Row(uint id, uint buyout) => new(id, 100, 0, 0, 0, 1, 0, 1, 10, 0, buyout, 1000, 0, 0);
        uint[] first = AuctionListLaw.InTieOrder([Row(3, 5), Row(1, 5), Row(2, 4)], _ => "x").Select(row => row.Id).ToArray();
        Check(first.SequenceEqual(new uint[] { 2, 1, 3 }), "equal auction rows have no fixed order");
        List<AuctionListEntry> rows = [Row(1, 5), Row(2, 5)];
        AuctionListLaw.ApplyBid(rows, 2, 9, 77, 4);
        Check(rows[0].Bid == 0 && rows[1] is { Bidder: 9, Bid: 77, MinIncrement: 4 },
            "a newer bid did not reach its row");

        var book = new AuctionOutbidBook();
        book.Lost(5, 1, 700); book.Lost(5, 1, 700); book.Lost(6, 1, 701); book.Lost(5, 7, 702);
        Check(book.For(5, 1).SequenceEqual([700u]) && book.For(6, 1).SequenceEqual([701u]) &&
              Convert.ToHexString(WorldSession.BuildAuctionBidderBody(1, 0, book.For(5, 1))) ==
                  "01000000000000000000000001000000BC020000",
            "lost auctions must be asked for per bidder and house");
        book.Settled(700);
        Check(book.For(5, 1).Count == 0 && book.For(5, 7).Count == 1, "a settled auction stayed in the outbid list");
    }

    private static SpellInfo Spell(uint id, string description, uint attributes = 0, uint teaches = 0) =>
        new(id, "", "", "", attributes, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, description, 0,
            EffectIds: [teaches == 0 ? 0u : 36u, 0, 0], EffectTriggerSpells: [teaches, 0, 0]);

    private static void CheckTrainers()
    {
        var book = new Dictionary<uint, SpellInfo>
        {
            [2] = Spell(2, "taught"), [3] = Spell(3, "", TrainerServiceDetailLaw.TradeSkillAttribute),
        };
        SpellInfo lesson = Spell(1, "", teaches: 2), recipe = Spell(4, "", teaches: 3), own = Spell(5, "own", teaches: 2);
        SpellInfo? Taught(SpellInfo wire) => TrainerServiceDetailLaw.Taught(wire, book.TryGetValue);
        string Text(uint type, byte state, SpellInfo wire) => TrainerServiceDetailLaw.Description(type, state, wire,
            Taught(wire), "product", spell => spell.Description);
        Check(Taught(lesson)?.Id == 2 && Taught(Spell(9, "", teaches: 99)) is null &&
              Text(0, 0, lesson) == "taught" && Text(0, 0, own) == "own" && Text(2, 0, recipe) == "product" &&
              Text(0, 0, recipe) == "" && Text(1, TrainerFrameUiLaw.UsedState, own) == "taught" &&
              TrainerServiceDetailLaw.ShowsProduct(book[3]) && !TrainerServiceDetailLaw.ShowsProduct(book[2]),
            "trainer details describe the teaching spell instead of the lesson");
        bool seen = false;
        Check(!NpcSessionUiLaw.RoleLost(ref seen, false) && !NpcSessionUiLaw.RoleLost(ref seen, true) &&
              !NpcSessionUiLaw.RoleLost(ref seen, true) && NpcSessionUiLaw.RoleLost(ref seen, false),
            "a service window must close when its role goes, and only if the role was ever seen");
    }

    private static void CheckProfessionsAndDressUp()
    {
        ProfessionFrameUiLaw.TradeSkillNode Node(int index, uint level, int tier) =>
            new(index, 4, 1, "Cloth", 5, level, tier, "Item");
        int[] order = ProfessionFrameUiLaw.BuildTradeSkillTree([Node(0, 10, 1), Node(1, 40, 1), Node(2, 5, 0)],
            new HashSet<ulong>(), null, null).Where(row => !row.Header).Select(row => row.RecipeIndex).ToArray();
        Check(order.SequenceEqual(new[] { 2, 1, 0 }), "within one colour the highest item level comes first");
        Check(ProfessionFrameUiLaw.CraftButton(3).Key == "ENSCRIBE" && ProfessionFrameUiLaw.CraftButton(1).Key == "TRAIN" &&
              ProfessionFrameUiLaw.CraftButton(0).Key == "USE",
            "the craft button's word does not follow the craft");
        Check(DressUpFrameUiLaw.TryOnSlot(13, 13, true) == 16 && DressUpFrameUiLaw.TryOnSlot(13, 13, false) == 15 &&
              DressUpFrameUiLaw.TryOnSlot(13, 17, true) == 15 && DressUpFrameUiLaw.TryOnSlot(13, 0, true) == 15 &&
              DressUpFrameUiLaw.TryOnSlot(21, 13, true) == 15 &&
              DressUpFrameUiLaw.HeldLanesCoexist(13, 13, true) && !DressUpFrameUiLaw.HeldLanesCoexist(13, 13, false),
            "a dual wielder's second weapon does not reach the off hand");
        Check(new uint[] { 0, 18, 24, 27, 29 }.All(DressUpFrameUiLaw.NotEquippable) &&
              !new uint[] { 2, 11, 12, 13, 28 }.Any(DressUpFrameUiLaw.NotEquippable),
            "the dressing room's refusals drifted");
    }

    private static void CheckArchives()
    {
        string data = Path.Combine(ClientConfig.FindRepoRoot(), "GameData", "Data");
        if (!Directory.Exists(data)) return;
        using var mpq = new MpqMount(data);
        Check(MailTemplateCatalog.Load(mpq) is { } letters && letters.Body(87).Length > 40 && letters.Body(1) == "",
            "MailTemplate.dbc was not read");
        SkillLineCatalog? lines = SkillLineCatalog.Load(mpq);
        Check(lines is not null && lines.IsLaterRank(284, 78) && lines.IsLaterRank(285, 78) &&
              !lines.IsLaterRank(78, 284) && !lines.IsLaterRank(78, 78),
            "a later rank must count as knowing the earlier one");
    }

    private static void CheckWiring()
    {
        string panels = Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient", "GameLoop", "Panels");
        string Read(string name) => SourceText.Read(Path.Combine(panels, $"GameLoop.{name}.cs"));
        string mail = Read("Mail"), auction = Read("Auction"), professions = Read("Professions");
        Check(mail.Contains("RefuseItemOffer(ItemOfferLaw.Window.Mail", StringComparison.Ordinal) &&
              auction.Split("RefuseItemOffer(ItemOfferLaw.Window.Auction").Length == 3,
            "mail or auction takes an item without asking the offer law");
        Check(!mail.Contains("if (expiry <= 0f)", StringComparison.Ordinal),
            "reading the inbox must not delete mail");
        Check(auction.Contains("_auctionOutbid.For(ControlledGuid, _auctionHouseId)", StringComparison.Ordinal),
            "the Bids tab does not ask for lost auctions");
        Check(professions.Contains("CloseProfessionFrame()) return true;", StringComparison.Ordinal),
            "a profession button does not close its own window");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
