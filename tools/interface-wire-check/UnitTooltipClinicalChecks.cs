using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using MSUIClient;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

/// <summary>The unit tooltip: name and colour, owner, group and corpse state, skinning, Beast Lore, fade.</summary>
internal static class UnitTooltipClinicalChecks
{
    private static string Words(string key, string fallback) => fallback;

    public static void Run()
    {
        CheckNames();
        CheckLines();
        CheckSkinning();
        CheckStudied();
        CheckLifecycle();
        CheckFactions();
        CheckParty();
    }

    private static void CheckNames()
    {
        Check(UnitTooltipLaw.RankedName("Bob", "Private", Words) == "Private Bob" && UnitTooltipLaw.RankedName("Bob", null, Words) == "Bob",
            "a player's rank title is lost or invented");
        // Two players who may attack each other are red, one-sided yellow, a flagged friend green, else white.
        Check(UnitTooltipLaw.NameReaction(true, 2, attacksUs: true, weAttack: true, pvp: true) == 2 &&
              UnitTooltipLaw.NameReaction(true, 2, true, false, true) == 0 &&
              UnitTooltipLaw.NameReaction(true, 4, false, true, true) == 4 &&
              UnitTooltipLaw.NameReaction(true, 5, false, false, true) == 6 &&
              UnitTooltipLaw.NameReaction(true, 5, false, false, false) == 0 &&
              UnitTooltipLaw.NameReaction(false, 2, false, false, false) == 2,
            "a unit's name takes the wrong colour");

        Check(UnitTooltipLaw.OwnerKey(false, 1, 0) == "UNITNAME_TITLE_PET" && UnitTooltipLaw.OwnerKey(false, 3, 56) == "UNITNAME_TITLE_MINION" &&
              UnitTooltipLaw.OwnerKey(false, 4, 42) == "UNITNAME_TITLE_GUARDIAN" && UnitTooltipLaw.OwnerKey(false, 0, 87) == "UNITNAME_TITLE_CREATION" &&
              UnitTooltipLaw.OwnerKey(true, 1, 42) == "UNITNAME_TITLE_PET",
            "whose pet, minion, guardian or creation a unit is, is misjudged");
        Check(UnitTooltipLaw.OwnerLine("UNITNAME_TITLE_PET", "Bob", Words) == "Bob's Pet", "the owner line lost its owner");

        var refusals = new PlayerNameRefusals();
        object first = new(), second = new();
        Check(!refusals.AskAgain(7, first), "a name nobody refused is asked twice");
        refusals.Refuse(7, first);
        Check(!refusals.AskAgain(7, first) && refusals.AskAgain(7, second) && !refusals.AskAgain(7, second),
            "a refused player name is asked every frame, or never again");
    }

    private static GameTooltipUnitSnapshot Unit(string name) => new("world-unit:7", true, name, null, 20, 25, 5, false,
        null, null, "Beast", 0, false, null, false, false, false, false, 50, 100);

    private static string[] Text(GameTooltipUnitSnapshot unit) =>
        [.. GameTooltipUiLaw.UnitContent(unit)!.Lines.Select(line => line.Text)];

    private static void CheckLines()
    {
        string[] pet = Text(Unit("Cat") with { OwnerLine = "Bob's Pet", FactionName = "Stormwind", Pvp = true, StudiedLines = "10 Armor\nTameable" });
        Check(pet[0] == "Cat" && pet[1] == "Bob's Pet" && pet[2].Contains("20") && pet[3..] is ["Stormwind", "PvP", "10 Armor", "Tameable"],
            "unit lines out of order: " + string.Join(" | ", pet));
        // Offline closes the tooltip: what follows would describe someone who is not there.
        string[] gone = Text(Unit("Bob") with { IsPlayer = true, OfflineLine = "Offline", FactionName = "Stormwind", Pvp = true, ResurrectableLine = "Resurrectable" });
        Check(gone.Length == 3 && gone[^1] == "Offline", "an offline member still shows: " + string.Join(" | ", gone));
        Check(Text(Unit("Bob") with { ResurrectableLine = "Resurrectable" })[^1] == "Resurrectable", "a corpse does not say it can be raised");

        GameTooltipLine Name(int? reaction) => GameTooltipUiLaw.UnitContent(Unit("Bob") with { NameReaction = reaction })!.Lines[0];
        Check(Name(0).Tone == GameTooltipTextTone.White && Name(2).Tone == GameTooltipTextTone.UnitReaction && Name(null).Tone == GameTooltipTextTone.UnitReaction,
            "a neutral player's name is not white");
        GameTooltipUnitSnapshot enemy = Unit("Bob") with { IsPlayer = true, Reaction = 2, Level = 60, PlayerLevel = 20 };
        Check(GameTooltipUiLaw.LevelReadsUnknown(enemy) && !GameTooltipUiLaw.LevelReadsUnknown(enemy with { Reaction = 5 }) &&
              !GameTooltipUiLaw.LevelReadsUnknown(enemy with { Level = 25 }),
            "a hostile player ten levels above shows a level");
    }

    private static void CheckSkinning()
    {
        Check(UnitTooltipLaw.SkinningRequired(5) == 1 && UnitTooltipLaw.SkinningRequired(15) == 50 &&
              UnitTooltipLaw.SkinningRequired(20) == 100 && UnitTooltipLaw.SkinningRequired(60) == 300,
            "the skinning requirement left the server's formula");
        Check(UnitTooltipLaw.SkinnableTone(5, 0) == GameTooltipTextTone.Red && UnitTooltipLaw.SkinnableTone(60, 299) == GameTooltipTextTone.Red &&
              UnitTooltipLaw.SkinnableTone(60, 300) == GameTooltipTextTone.SkillOrange && UnitTooltipLaw.SkinnableTone(20, 300) == GameTooltipTextTone.SkillGray,
            "\"Skinnable\" ignores the body's skill");
        GameTooltipLine line = GameTooltipUiLaw.UnitContent(Unit("Cat") with { Skinnable = true, SkinnableTone = GameTooltipTextTone.SkillYellow })!.Lines[^1];
        Check(line == new GameTooltipLine("Skinnable", GameTooltipTextTone.SkillYellow), "the skinnable line lost its colour");
    }

    private static void CheckStudied()
    {
        var cat = new WorldEntity();
        cat.Fields.SetU32(ObjectFields.UNIT_MINDAMAGE, BitConverter.SingleToUInt32Bits(10.4f));
        cat.Fields.SetU32(ObjectFields.UNIT_MAXDAMAGE, BitConverter.SingleToUInt32Bits(14.2f));
        cat.Fields.SetU32(ObjectFields.UNIT_RESISTANCES, 300);
        cat.Fields.SetU32(ObjectFields.UNIT_HEALTH, 900);
        string[] lines = UnitTooltipLaw.StudiedLines(cat.Fields, "Meat, Fish", ["Bite 3", "Claw 2"], Words);
        Check(lines is ["10 - 15 Damage", "300 Armor", "900 Health", "Diet: Meat, Fish", "Tameable", "Tamed Abilities: Bite 3, Claw 2"],
            "Beast Lore: " + string.Join(" | ", lines));
        Check(UnitTooltipLaw.StudiedLines(cat.Fields, "", null, Words)[^1] == "Cannot be Tamed", "an untameable beast reads as tameable");
    }

    private static void CheckLifecycle()
    {
        // Leaving a unit holds the tooltip for a second and fades it over the next one.
        Check(GameTooltipUiLaw.WorldFadeSeconds == 2d, "the world tooltip does not take two seconds to go");
        var token = new GameTooltipLifecycleState() with { Owner = new("world-unit", 7), Generation = 1, Visible = true, Alpha = 1f, FadeStartedAt = 10d, FadeSeconds = 2d };
        float Alpha(double at) => GameTooltipUiLaw.TickFade(token, at).State.Alpha;
        Check(Alpha(10.9) == 1f && MathF.Abs(Alpha(11.5) - .5f) < .001f && !GameTooltipUiLaw.TickFade(token, 12d).State.Visible,
            $"fade: {Alpha(10.9)} {Alpha(11.5)}");

        // One at the cursor has nowhere to stay, so it goes with the hover.
        object game = RuntimeHelpers.GetUninitializedObject(typeof(GameLoop));
        object? Call(string method, params object?[] arguments) => (typeof(GameLoop).GetMethod(method,
            BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new InvalidDataException(method + " is missing")).Invoke(game, arguments);
        bool Shown() => ((GameTooltipLifecycleState)typeof(GameLoop).GetField("_sharedTooltipLifecycle",
            BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(game)!).Visible;
        foreach ((bool cursor, bool stays) in new[] { (true, false), (false, true) })
        {
            object?[] show = [7UL, new GameTooltipGameObjectSnapshot("Mailbox", [], cursor), cursor ? Vector2.One : null, null];
            Check(Call("TryShowWorldGameObjectGameTooltip", show) is true, "a world object's tooltip did not open");
            Call("BeginSharedGameTooltipFade", show[3], 10d, 2d);
            Call("TickSharedGameTooltip", 10d);
            Check(Shown() == stays, "a tooltip at the cursor lingers, or one in the corner vanishes at once");
        }
    }

    private static void CheckFactions()
    {
        using var mpq = new MpqMount(Path.Combine(ClientConfig.FindRepoRoot(), "GameData", "Data"));
        FactionCatalog factions = FactionCatalog.Parse(mpq.ReadFile(FactionCatalog.MpqPath)!) ?? throw new InvalidDataException("Faction.dbc unavailable");
        // Stormwind (72) for a human warrior; the Horde's Orgrimmar (76) starts hidden to him.
        Check(factions.TryGetById(72, out FactionInfo stormwind) && stormwind.TooltipShowsFor(1, 1), "a human does not read \"Stormwind\"");
        Check(factions.TryGetById(76, out FactionInfo orgrimmar) && orgrimmar.TooltipShowsFor(2, 1), "an orc does not read \"Orgrimmar\"");
        Check(Enumerable.Range(1, 1000).Any(id => factions.TryGetById((uint)id, out FactionInfo row) && !row.TooltipShowsFor(1, 1)),
            "a faction that starts hidden is named anyway");
        Check((CreatureSpellDataCatalog.Load(mpq) ?? throw new InvalidDataException("CreatureSpellData.dbc unavailable")) is { } abilities &&
              Enumerable.Range(1, 20_000).Any(id => abilities.Available((uint)id).Count > 0),
            "no creature has a tamed ability");
    }

    private static void CheckParty()
    {
        string? Line(bool online, bool inSight, string? zone, bool pvp) => PartyFrameUiLaw.TooltipStatusLine(online, inSight, zone, pvp, "Offline");
        Check(Line(false, false, "Elwynn Forest", true) == "Offline" && Line(true, false, "Elwynn Forest", true) == "Elwynn Forest" &&
              Line(true, true, "Elwynn Forest", true) == "PvP" && Line(true, true, "Elwynn Forest", false) is null,
            "a party member's tooltip misses where or whether they are");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException("UnitTooltip: " + message);
    }
}
