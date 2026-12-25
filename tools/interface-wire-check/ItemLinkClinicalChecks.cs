using MSUIClient;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

/// <summary>
/// The item tooltip's own facts (damage, containers, locks, price, what a recipe teaches) and the
/// item and enchant links a Shift-click writes and a click on a link reads.
/// </summary>
internal static class ItemLinkClinicalChecks
{
    private static string Words(string key, string fallback) => fallback;

    public static void Run()
    {
        using var mpq = new MpqMount(Path.Combine(ClientConfig.FindRepoRoot(), "GameData", "Data"));
        CheckLinks(mpq);
        CheckItemLines();
        CheckRecipes(mpq);
        CheckLocks(mpq);
    }

    private static void CheckLinks(MpqMount mpq)
    {
        // The server's chat validator wants the quality colour, the suffixed name and all four fields.
        string link = UiTextMarkupLaw.ItemLink(7355, "Elder's Boots of the Eagle", 2, 845, 929, 1234567);
        Check(link == "|cff1eff00|Hitem:7355:929:845:1234567|h[Elder's Boots of the Eagle]|h|r",
            "an item link lost its enchant, suffix or seed: " + link);
        Check(ItemRefTooltipUiLaw.TryParseItem("item:7355:929:845:1234567", out var parts) &&
              parts == new ItemRefTooltipUiLaw.ItemLinkParts(7355, 929, 845, 1234567),
            "a link does not read back what was written");
        Check(ItemRefTooltipUiLaw.TryParseItem("item:25", out parts) && parts == new ItemRefTooltipUiLaw.ItemLinkParts(25, 0, 0, 0) &&
              !ItemRefTooltipUiLaw.TryParseItem("item:0:0:0:0", out _) && !ItemRefTooltipUiLaw.TryParseItem("player:Bob", out _),
            "short or foreign links are misread");
        // A bare link reaches every tooltip through the same carrier the enchant and suffix lines read.
        var properties = ItemRandomPropertyCatalog.Load(mpq) ?? throw new InvalidDataException("ItemRandomProperties.dbc unavailable");
        WorldEntity linked = ItemInstanceTooltipLaw.Remote(845, 929, null, false, properties);
        Check(linked.Fields.ItemEnchantmentId(0) == 929 && properties.TryGet(845, out var suffix) &&
              suffix.Suffix.Length > 0 && linked.Fields.ItemEnchantmentId(3) == suffix.Enchantments[0],
            "a linked item shows neither its enchant nor its suffix bonuses");

        Check(UiTextMarkupLaw.EnchantLink(7418, "Enchant Bracer - Minor Health") ==
              "|cffffffff|Henchant:7418|h[Enchant Bracer - Minor Health]|h|r" && UiTextMarkupLaw.EnchantLink(0, "x") == "",
            "an enchant link is not in the form the server accepts");

        Check(ItemRefTooltipUiLaw.ItemButtonAction(control: false, shift: true, chatOpen: true) == ItemRefClickAction.InsertItemLink &&
              ItemRefTooltipUiLaw.ItemButtonAction(false, true, false) == ItemRefClickAction.None &&
              ItemRefTooltipUiLaw.ItemButtonAction(true, false, false) == ItemRefClickAction.DressUp &&
              ItemRefTooltipUiLaw.ItemButtonAction(false, false, true) == ItemRefClickAction.None,
            "a modified click on an item does not link, try on, or stay the button's own");
        Check(ChatInputLaw.KeepsLineOpen(shift: true, leftClick: true) && !ChatInputLaw.KeepsLineOpen(false, true) &&
              !ChatInputLaw.KeepsLineOpen(true, false),
            "the click that links into the chat line also closes it");
    }

    private static void CheckItemLines()
    {
        (string, string?)[] Damage(ItemTemplate item) => [.. ItemTooltipLaw.DamageLines(item, Words)];
        var sword = new ItemTemplate { Class = 2, DelayMs = 2600, Damages = [new(74.4f, 139.2f, 0), new(5, 10, 2)] };
        Check(Damage(sword) is [("74 - 140 Damage", "Speed 2.60"), ("+ 5 - 10 Fire Damage", null), ("(44.0 damage per second)", null)],
            "weapon damage: " + string.Join(" | ", Damage(sword)));
        Check(Damage(new ItemTemplate { Class = 6, Damages = [new(17, 18, 0)] }) is [("Adds 17.5 damage per second", null)],
            "ammunition does not state its mean damage per second");
        Check(Damage(new ItemTemplate { Class = 2, DelayMs = 2000, Damages = [new(5, 5, 0)] })[0].Item1 == "5 Damage" &&
              Damage(new ItemTemplate { Class = 4, Damages = [new(0, 0, 0)] }).Length == 0,
            "a single or absent damage value is spelled as a range");
        Check(ItemTooltipLaw.ContainerLine(16, "Quiver", Words) == "16 Slot Quiver" &&
              ItemTooltipLaw.ContainerLine(16, null, Words) is null,
            "a container does not use its own kind's name");
        Check(ItemTooltipLaw.ResistanceOrder is [5, 1, 2, 3, 4], "resistances left the original's order");

        var wand = new ItemTemplate { SellPrice = 1000 };
        Check(ItemTooltipLaw.SellAmount(wand, null, 0, 3) == 3000 && ItemTooltipLaw.SellAmount(wand, null, 400, 1) == 600 &&
              ItemTooltipLaw.SellAmount(wand, null, 5000, 1) == 1,
            "the sell price ignores the stack or the repair the merchant takes off");
        wand.Spells[0] = new(1, 0, -5, 0, 0, 0);
        Check(ItemTooltipLaw.SellAmount(wand, -2, 0, 1) == 400 && ItemTooltipLaw.SellAmount(wand, -5, 0, 1) == 1000,
            "a half-used charged item sells for its full price");
        Check(ItemTooltipLaw.StripColor("|cff00ff00<Right Click to Open>|r") == "<Right Click to Open>",
            "a string's own colour code is printed");
    }

    private static void CheckRecipes(MpqMount mpq)
    {
        SpellCatalog spells = SpellCatalog.Load(mpq) ?? throw new InvalidDataException("Spell.dbc unavailable");
        SkillLineCatalog skills = SkillLineCatalog.Load(mpq) ?? throw new InvalidDataException("SkillLine data unavailable");
        SpellInfo? Find(uint id) => spells.TryGet(id, out SpellInfo spell) ? spell : null;
        // Linen Bag (3755) makes item 4238; its pattern casts a spell that teaches it.
        uint teacher = Enumerable.Range(1, 30_000).Select(id => (uint)id).FirstOrDefault(id =>
            ItemTooltipLaw.RecipeOf(id, Find) is { SpellId: 3755, Product: 4238 });
        Check(teacher != 0 && ItemTooltipLaw.RecipeOf(3755, Find) is null, "a pattern's product is not found through its teaching spell");
        var pattern = new ItemTemplate();
        pattern.Spells[0] = new(teacher, 0, -1, 0, 0, 0);
        Check(ItemTooltipLaw.Teaches(pattern, Find) == new ItemTooltipLaw.Taught(3755, false) &&
              ItemTooltipLaw.Teaches(new ItemTemplate(), Find) is null,
            "an item does not say what it teaches");
        // The body's own spells decide: exact spell, or a higher rank of it, never a lower one.
        Check(ItemTooltipLaw.Known(3755, [3755], skills) && !ItemTooltipLaw.Known(3755, [116], skills) &&
              // Expert First Aid (7924) to an artisan (10846) and to a journeyman (3274).
              ItemTooltipLaw.Known(7924, [10846], skills) && !ItemTooltipLaw.Known(7924, [3274], skills),
            "\"Already known\" does not follow the known spells and their ranks");
    }

    private static void CheckLocks(MpqMount mpq)
    {
        LockCatalog locks = LockCatalog.Load(mpq) ?? throw new InvalidDataException("Lock.dbc unavailable");
        Check(locks.TypeName(1) == "Pick Lock" && locks.TypeName(2) == "Herbalism" && locks.TypeName(3) == "Mining",
            "LockType.dbc's names are misread: " + string.Join(", ", Enumerable.Range(1, 20).Select(id => locks.TypeName((uint)id))));
        GameTooltipTextTone Tone(int points) => LockTooltipLaw.SkillTone(100, points);
        Check(Tone(99) == GameTooltipTextTone.Red && Tone(100) == GameTooltipTextTone.SkillOrange &&
              Tone(125) == GameTooltipTextTone.SkillYellow && Tone(150) == GameTooltipTextTone.LockOpen &&
              Tone(200) == GameTooltipTextTone.SkillGray,
            "the lock colours left the difficulty steps");

        LockSlot[] vein = [new(LockCatalog.KeySkill, 3, 65, 0)], keyed = [new(LockCatalog.KeyItem, 7146, 0, 1)];
        string? Item(uint id) => id == 7146 ? "The Scarlet Key" : null;
        var unmet = new GameObjectLockOutcome(GameObjectLockOutcomeKind.Unmet, 0);
        GameTooltipGameObjectLine[] World(LockSlot[] slots, bool locked, GameObjectLockOutcome outcome, GameObjectLockMatch? tried) =>
            [.. LockTooltipLaw.ObjectLines(slots, LockCatalog.StateReady, locked, outcome, tried, Item, locks.TypeName, Words)];
        Check(World(vein, false, unmet, null) is [{ Text: "Requires Mining", Tone: GameTooltipTextTone.Red }] &&
              World(vein, false, unmet, new(65, 40)) is [{ Text: "Requires Mining", Tone: GameTooltipTextTone.Red }] &&
              World(vein, false, new(GameObjectLockOutcomeKind.OpenBySpell, 2575), new(65, 70))
                  is [{ Text: "Requires Mining", Tone: GameTooltipTextTone.SkillOrange }],
            "a vein does not name Mining in the colour of the body's skill");
        Check(World(keyed, true, unmet, null) is
                  [{ Text: "Locked", Tone: GameTooltipTextTone.Red }, { Text: "Requires The Scarlet Key", Tone: GameTooltipTextTone.White }] &&
              World(keyed, true, new(GameObjectLockOutcomeKind.OpenByKey, 7146), null)[0].Tone == GameTooltipTextTone.LockOpen &&
              World([], false, new(GameObjectLockOutcomeKind.Unlocked, 0), null).Length == 0,
            "a locked door does not name its key");
        LockSlot[] box = [new(LockCatalog.KeySkill, 1, 70, 0)];
        Check(LockTooltipLaw.ItemLines(box, unmet, null, Item, locks.TypeName, Words) is [{ Text: "Locked", Tone: GameTooltipTextTone.Red }] &&
              LockTooltipLaw.ItemLines(box, new(GameObjectLockOutcomeKind.OpenBySpell, 1804), new(70, 300), Item, locks.TypeName, Words)
                  is [{ Text: "Locked" }, { Text: "Requires Pick Lock", Tone: GameTooltipTextTone.SkillGray }],
            "a lockbox tooltip misjudges who can pick it");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException("ItemLink: " + message);
    }
}
