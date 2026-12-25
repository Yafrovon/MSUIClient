using MSUIClient;
using MSUIClient.Engine.UI;
using MSUIClient.Net;
using Click = MSUIClient.Engine.UI.LootInteractionLaw.CorpseClick;
using Drop = MSUIClient.Engine.UI.BagButtonLaw.Drop;
using Verdict = MSUIClient.Engine.UI.LootInteractionLaw.RequestVerdict;

/// <summary>Items, bags and looting: what the client decides itself before anything is sent.</summary>
internal static class ItemsLootClinicalChecks
{
    public static void Run()
    {
        CheckUse();
        CheckLootSession();
        CheckBags();
        CheckChat();
        CheckWiring();
    }

    private static void CheckUse()
    {
        const ulong guid = 0xF130001C9600B6E2;
        Check(Convert.ToHexString(WorldSession.BuildUseItemBody(255, 23, 0, guid, null, 0x0010)) ==
                  "FF17001000DBE2B6961C30F1" &&
              Convert.ToHexString(WorldSession.BuildUseItemBody(255, 23, 0, guid, null, 0x0800)) ==
                  "FF17000008DBE2B6961C30F1",
            "an item used on an item or a game object must carry that target's own flag");

        var body = new ItemUseLaw.Actor(30, 4, 11, true, 100, true, 5, 4);
        var plain = new ItemUseLaw.Needs(0, -1, -1, 1, false, 0, 0);
        Check(ItemUseLaw.RequirementRefusal(plain, body) is null &&
              ItemUseLaw.RequirementRefusal(plain with { Level = 31 }, body) == ItemUseLaw.CantUse &&
              ItemUseLaw.RequirementRefusal(plain with { Classes = 1 }, body) == ItemUseLaw.CantUse &&
              ItemUseLaw.RequirementRefusal(plain with { Races = 1 << 3 }, body) is null &&
              ItemUseLaw.RequirementRefusal(plain, body with { Proficient = false }) == ItemUseLaw.NeedsProficiency &&
              ItemUseLaw.RequirementRefusal(plain with { SkillRank = 101 }, body) == ItemUseLaw.CantUse &&
              ItemUseLaw.RequirementRefusal(plain with { Spell = true }, body with { KnowsRequiredSpell = false }) == ItemUseLaw.CantUse &&
              ItemUseLaw.RequirementRefusal(plain with { HonorRank = 6 }, body) == ItemUseLaw.CantUse &&
              ItemUseLaw.RequirementRefusal(plain with { ReputationRank = 5 }, body) == ItemUseLaw.CantUse,
            "item requirement refusal drift");
        var unknown = new ItemUseLaw.Actor(30, 4, 11, true, null, null, null, null);
        var strict = new ItemUseLaw.Needs(0, -1, -1, 300, true, 10, 7);
        Check(ItemUseLaw.RequirementRefusal(strict, unknown) is null &&
              ItemUseLaw.RequirementRefusal(strict with { Level = 60 }, body with { Level = 0 }) is null,
            "facts that have not arrived for a driven body must not refuse its items");
        Check(!ItemUseLaw.FormRefusesItems(0, 0, false) && ItemUseLaw.FormRefusesItems(1, 0, false) &&
              !ItemUseLaw.FormRefusesItems(17, 0x1, false) && !ItemUseLaw.FormRefusesItems(1, 0x8, false) &&
              !ItemUseLaw.FormRefusesItems(1, 0x40, true) && ItemUseLaw.FormRefusesItems(1, 0x40, false) &&
              !ItemUseLaw.FormRefusesItems(1, null, false),
            "shapeshift item gate drift");
        Check(ItemUseLaw.AsksToBind(3, false) && !ItemUseLaw.AsksToBind(3, true) &&
              !ItemUseLaw.AsksToBind(2, false) && !ItemUseLaw.AsksToBind(1, false),
            "only an unbound bind-on-use item asks before its use");
        foreach (string type in new[] { BindConfirmUiLaw.LootType, BindConfirmUiLaw.UseType })
        {
            var shown = StaticPopupCoordinatorLaw.Show(StaticPopupCoordinatorLaw.Slots.Empty,
                BindConfirmUiLaw.Definition(type), playerDeadOrGhost: false);
            Check(shown.Outcome == StaticPopupCoordinatorLaw.Outcome.Shown &&
                  BindConfirmUiLaw.Visible(shown.Slots)?.Slot == 1 &&
                  StaticPopupCoordinatorLaw.Click(shown.Slots, 1, 1).Effects.Any(e =>
                      e.Kind == StaticPopupCoordinatorLaw.EffectKind.Accept && BindConfirmUiLaw.IsType(e.Type)) &&
                  StaticPopupCoordinatorLaw.Escape(shown.Slots).Effects.Any(e =>
                      e.Kind == StaticPopupCoordinatorLaw.EffectKind.CancelClicked),
                type + " popup route drift");
        }
    }

    private static void CheckLootSession()
    {
        Check(LootInteractionLaw.ClickCorpse(false, true, true, true) == Click.Loot &&
              LootInteractionLaw.ClickCorpse(false, false, true, true) == Click.Skin &&
              LootInteractionLaw.ClickCorpse(false, false, true, false) == Click.None &&
              LootInteractionLaw.ClickCorpse(false, false, false, true) == Click.None &&
              LootInteractionLaw.ClickCorpse(true, true, false, true) == Click.None,
            "corpse click must loot first, then skin with a known skill");
        Check(LootInteractionLaw.Request(false, 0, false) == Verdict.Send &&
              LootInteractionLaw.Request(true, 0, false) == Verdict.Silent &&
              LootInteractionLaw.Request(false, 1, false) == Verdict.NotStanding &&
              LootInteractionLaw.Request(false, 0, true) == Verdict.Silent,
            "loot request must refuse a rider, a seated and a moving body");
        foreach (MovementFlags flag in new[] { MovementFlags.Forward, MovementFlags.Backward,
                     MovementFlags.StrafeLeft, MovementFlags.StrafeRight, MovementFlags.TurnLeft,
                     MovementFlags.TurnRight, MovementFlags.Falling })
            Check(LootInteractionLaw.ClosesOnMovement(true, (uint)flag, false) &&
                  !LootInteractionLaw.ClosesOnMovement(true, (uint)flag, true) &&
                  !LootInteractionLaw.ClosesOnMovement(false, (uint)flag, false),
                $"{flag} must close a driven body's world loot, and nothing else");
        Check(!LootInteractionLaw.ClosesOnMovement(true,
                  (uint)(MovementFlags.WalkMode | MovementFlags.Swimming), false) &&
              LootInteractionLaw.ClosesOnStandState(1, false) &&
              !LootInteractionLaw.ClosesOnStandState(1, true) && !LootInteractionLaw.ClosesOnStandState(0, false),
            "standing still, or an item opened in the bags, must keep the window");
        Check(LootInteractionLaw.DropsTargetOnClose(false, 7, 7, true, 0) &&
              !LootInteractionLaw.DropsTargetOnClose(false, 7, 7, true, 50) &&
              !LootInteractionLaw.DropsTargetOnClose(false, 8, 7, true, 0) &&
              !LootInteractionLaw.DropsTargetOnClose(true, 7, 7, true, 0) &&
              LootInteractionLaw.ClosesOnTargetChange(false, 7, true, 8) &&
              !LootInteractionLaw.ClosesOnTargetChange(false, 7, true, 7) &&
              !LootInteractionLaw.ClosesOnTargetChange(false, 7, false, 8) &&
              !LootInteractionLaw.ClosesOnTargetChange(true, 7, true, 8),
            "loot window and target tie drift");
        Check(LootInteractionLaw.AsksToBind(true, 1, 2) && !LootInteractionLaw.AsksToBind(true, 1, 1) &&
              !LootInteractionLaw.AsksToBind(true, 2, 4) && !LootInteractionLaw.AsksToBind(false, 1, 4),
            "LOOT_BIND gate drift");
        LootItem[] rows = [new(0, 10, 1, 0, 0, 0), new(1, 11, 1, 0, 0, 1), new(2, 12, 1, 0, 0, 2),
            new(3, 20, 1, 0, 0, 0), new(4, 21, 1, 0, 0, 0), new(5, 13, 1, 0, 0, 0)];
        var (take, ask) = LootInteractionLaw.Sweep(rows, id => id >= 20);
        Check(take.Select(row => row.Slot).SequenceEqual(new byte[] { 0, 5 }) && ask?.Slot == 3,
            "auto-loot must take the plain rows only and ask about the first that binds");
        Check(LootInteractionLaw.Refusal(0).Key == "ERR_LOOT_DIDNT_KILL" &&
              LootInteractionLaw.Refusal(8).Key == "ERR_LOOT_NOTSTANDING" &&
              LootInteractionLaw.Refusal(12) == ("ERR_LOOT_MASTER_INV_FULL", true) &&
              LootInteractionLaw.Refusal(13) == ("ERR_LOOT_MASTER_UNIQUE_ITEM", true) &&
              LootInteractionLaw.Refusal(14) == ("ERR_LOOT_MASTER_OTHER", true) &&
              !LootInteractionLaw.Refusal(4).KeepsWindow,
            "loot refusal table drift");
        Check(LootInteractionLaw.RepeatsOpen(true, false, 60) && LootInteractionLaw.RepeatsOpen(false, true, .3) &&
              !LootInteractionLaw.RepeatsOpen(false, true, 5) && !LootInteractionLaw.RepeatsOpen(false, false, 0),
            "a second click on an object being opened must not cast again");
        Check(string.Concat(new uint[] { 9, 10, 99, 100, 999, 1000, 9999, 10000, 99999, 100000 }
                  .Select(copper => LootInteractionLaw.CoinIcon(copper)[^1])) == "5663344112",
            "coin icon ladder drift");

        var rolls = new GroupLootRollState();
        for (uint i = 0; i < 6; i++) rolls.Start(new LootStartRoll(0x100 + i, i, 1000 + i, 0, 60000), i);
        Check(rolls.Waiting.Count == 2 && rolls.Close(new(0x102, 2)) && rolls.Frames[2]?.ItemId == 1004 &&
              rolls.RemainingMilliseconds(rolls.Frames[2]!, 14) == 50000 && rolls.Waiting.Count == 1 &&
              rolls.Close(new(0x105, 5)) && rolls.Waiting.Count == 0 && rolls.Find(new(0x105, 5)) is null,
            "a roll past the fourth must wait, keep its running time and take the freed frame");
    }

    private static void CheckBags()
    {
        Drop At(bool backpack = false, bool empty = false, bool same = false, bool inside = false,
            bool isBag = false, bool fromBagSlot = false, bool split = false) =>
            BagButtonLaw.Decide(backpack, empty, same, inside, isBag, fromBagSlot, split);
        Check(At() == Drop.Store && At(backpack: true) == Drop.Store && At(empty: true) == Drop.PlaceInSlot &&
              At(isBag: true) == Drop.PlaceInSlot && At(fromBagSlot: true) == Drop.PlaceInSlot &&
              At(backpack: true, isBag: true) == Drop.Store && At(same: true, isBag: true) == Drop.Cancel &&
              At(inside: true) == Drop.Cancel && At(split: true) == Drop.StoreSplit,
            "bag button drop drift");
        Check(BagButtonLaw.WireBag(0) == 255 && BagButtonLaw.WireBag(1) == 19 && BagButtonLaw.WireBag(4) == 22 &&
              BagButtonLaw.WireBag(5) == 63 && BagButtonLaw.WireBag(10) == 68 && BagButtonLaw.WireBag(-1) is null,
            "bag button wire address drift");
        Check(InventoryUiLaw.BagBarAction(0, true, false) == InventoryUiLaw.BagBarClickAction.PickupOrPlace,
            "a held item clicked on the backpack button must go in, not toggle it");
        Check(InventoryUiLaw.ClickAction(false, true, false, true, true, 1, false, false) ==
                  InventoryUiLaw.SlotClickAction.ClearThenContext &&
              InventoryUiLaw.ClickAction(false, true, false, true, false, 0, false, false) ==
                  InventoryUiLaw.SlotClickAction.ClearCarried &&
              InventoryUiLaw.ClickAction(false, true, false, false, true, 1, true, false) ==
                  InventoryUiLaw.SlotClickAction.None,
            "right click must free the cursor and still act, but never on a locked item");
        Check(ItemLockLaw.StillPending(5, 20, 5, 20, 6) && !ItemLockLaw.StillPending(5, 20, 5, 19, 1) &&
              !ItemLockLaw.StillPending(5, 20, 9, 20, 1) && !ItemLockLaw.StillPending(5, 20, 0, 0, 1) &&
              ItemLockLaw.HeldByWindow(5, 5, 0, 0, []) && ItemLockLaw.HeldByWindow(5, 0, 5, 0, []) &&
              ItemLockLaw.HeldByWindow(5, 0, 0, 5, []) && ItemLockLaw.HeldByWindow(5, 0, 0, 0, [0, 5]) &&
              !ItemLockLaw.HeldByWindow(5, 1, 2, 3, [4]) && !ItemLockLaw.HeldByWindow(0, 0, 0, 0, [0]),
            "item lock drift");
    }

    private static void CheckChat()
    {
        Check(LootChatLaw.ItemPushKey(true, false, false, true, 1) == "LOOT_ITEM_SELF" &&
              LootChatLaw.ItemPushKey(true, true, false, true, 3) == "LOOT_ITEM_PUSHED_SELF_MULTIPLE" &&
              LootChatLaw.ItemPushKey(true, true, true, true, 1) == "LOOT_ITEM_CREATED_SELF" &&
              LootChatLaw.ItemPushKey(false, false, false, true, 2) == "LOOT_ITEM_MULTIPLE" &&
              LootChatLaw.ItemPushKey(false, false, true, true, 1) == "CREATED_ITEM" &&
              LootChatLaw.ItemPushKey(false, true, false, true, 1) is null &&
              LootChatLaw.ItemPushKey(true, false, false, false, 1) is null,
            "item push line choice drift");
        Check(LootChatLaw.Coins(42503, "G", "S", "C") == "4 G, 25 S, 3 C" &&
              LootChatLaw.Coins(10000, "G", "S", "C") == "1 G" && LootChatLaw.Coins(7, "G", "S", "C") == "7 C" &&
              LootChatLaw.Coins(0, "G", "S", "C") == "",
            "coin words drift");
        Check(LootChatLaw.Fill("%s gets %sx%d.", "A", "[B%s]", 3) == "A gets [B%s]x3." &&
              LootChatLaw.Fill("%2$s: %1$s 100%%", "A", "B") == "B: A 100%" &&
              LootChatLaw.Fill("%s %d", "A") == "A %d",
            "GlobalStrings fill drift");
        Check(UiTextMarkupLaw.ItemLink(7, "Cape of the Bear", 2, 1179).Contains(
                  "|Hitem:7:0:1179:0|h[Cape of the Bear]|h", StringComparison.Ordinal),
            "a loot link must carry its random property");
    }

    // The laws above only count when the live paths ask them.
    private static void CheckWiring()
    {
        string root = Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient", "GameLoop");
        string Read(params string[] path) => SourceText.Read(Path.Combine([root, .. path]));
        string net = Read("Scene", "GameLoop.Net.cs"), control = Read("Scene", "GameLoop.Control.cs"),
            inventory = Read("Panels", "GameLoop.Inventory.cs"), delete = Read("Panels", "GameLoop.DeleteItem.cs"),
            bars = Read("Hud", "GameLoop.ActionBars.cs"), page = Read("Panels", "GameLoop.CharacterPage.cs"),
            targeting = Read("Combat", "GameLoop.Targeting.cs"), casting = Read("Combat", "GameLoop.Casting.cs"),
            session = Read("Panels", "GameLoop.LootSession.cs");
        Check(net.Contains("ApplyLootMoneyNotify(body, net.PlayerGuid)", StringComparison.Ordinal) &&
              control.Contains("ApplyLootMoneyNotify(inner, source)", StringComparison.Ordinal),
            "group money must reach the chat for the own and the driven body");
        Check(inventory.Contains("ArmItemTargetUse(instance, useSpell.SpellId)", StringComparison.Ordinal) &&
              inventory.Contains("RefuseOrAskItemUse(bag, slot, instance, template)", StringComparison.Ordinal) &&
              bars.Contains("CommitItemTargetUse(spellId, itemGuid, UseTargetItem)", StringComparison.Ordinal),
            "item use must arm an object cursor and run its own refusals first");
        Check(!inventory.Contains("ImGui.IsItemClicked(ImGuiMouseButton.Right)", StringComparison.Ordinal) &&
              !page.Contains("ImGui.IsItemClicked(ImGuiMouseButton.Right)", StringComparison.Ordinal),
            "bag and equipment right clicks must act on release");
        Check(delete.IndexOf("PointerOverAnyWindow()", StringComparison.Ordinal) is > 0 and var guard &&
              guard < delete.IndexOf("_deleteItemConfirmation =", delete.IndexOf(
                  "void TryOpenDeleteItemConfirmation", StringComparison.Ordinal), StringComparison.Ordinal),
            "the destroy question must stay off panels");
        Check(targeting.Contains("ClickCorpse(corpse)", StringComparison.Ordinal) &&
              casting.Contains("packet.Caster == ControlledGuid && packet.Targets.Unit is ulong lootTarget",
                  StringComparison.Ordinal) &&
              session.Contains("ActionsFor(ControlledGuid).KnownSpells", StringComparison.Ordinal) &&
              !session.Contains("LocalPlayerGuid", StringComparison.Ordinal),
            "corpse clicks and gather casts must act as the driven body");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
