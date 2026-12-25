using MSUIClient;
using System.Numerics;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

/// <summary>Minimap: blip names, clicks aimed at the ground, the quest's arrow, territory colours, one room rule.</summary>
internal static class MinimapBlipClinicalChecks
{
    public static void Run()
    {
        string pile = MinimapUiLaw.BlipNames([.. Enumerable.Range(1, 40).Select(i => $"Raider{i}")]);
        Check(MinimapUiLaw.BlipNames(["Copper Vein", "Thrall"]) == "Copper Vein\nThrall" &&
              pile.Split('\n').Length == MinimapUiLaw.BlipNameLines && pile.EndsWith("\n+29", StringComparison.Ordinal),
            "the tooltip names everything under the pointer, and forty raiders end in a count");

        Vector2 player = new(-8842f, 626f), center = new(900f, 120f), there = new(-8800f, 600f);
        const float side = 140f, radius = 133f;
        MinimapPartyBlip blip = MinimapUiLaw.PartyBlip(player, there, center, side, radius);
        Check(!blip.IsArrow && Vector2.Distance(MinimapUiLaw.WorldAt(blip.Center, player, center, side, radius), there) < .05f,
            "a click on a blip must aim at the place the blip stands for");
        Vector2 min = center - new Vector2(side * .5f), max = center + new Vector2(side * .5f);
        Check(MinimapUiLaw.OnMap(center, min, max, true) && !MinimapUiLaw.OnMap(min + Vector2.One, min, max, true) &&
              MinimapUiLaw.OnMap(min + Vector2.One, min, max, false),
            "the corners outside a round map are not the map");

        AreaPoiInfo Quest(float x, uint rank = 9) => new(77, rank, 5, 0, new(x, 0f, 0f), 0, 0, 0, "The Defias", "", 0);
        AreaPoiSelection far = AreaPoiCatalog.Select([], 0, Vector2.Zero, radius, Quest(400f));
        Check(far.Icons.Count == 0 && far.Arrows is [{ Guide: true, Poi.Name: "The Defias" }] &&
              AreaPoiCatalog.Select([], 0, Vector2.Zero, radius, Quest(50f)) is { Icons.Count: 0, Arrows.Count: 0 } &&
              AreaPoiCatalog.Select([], 0, Vector2.Zero, radius, Quest(5000f)).Arrows.Count == 0,
            "the selected quest's point is a rim arrow while it is out of view, and nothing else");
        Check(!MinimapUiLaw.QuestPointShown(0, 0f, 0f, 0) && MinimapUiLaw.QuestPointShown(1, 5f, 5f, 1) &&
              !MinimapUiLaw.QuestPointShown(1, 5f, 5f, 0),
            "no arrow without a point, or for a point on another map");

        MinimapZonePvpInfo Zone(bool shown, uint flags = 0) => MinimapUiLaw.ZonePvp(flags, 2, 2, 4, true, shown);
        Check(Zone(true).Type == MinimapZonePvpType.Friendly && Zone(false).Type == MinimapZonePvpType.Unknown &&
              Zone(false).FactionName == "" && Zone(false, 0x80).IsArena &&
              MinimapUiLaw.TerritoryShown(false, 0x10) && !MinimapUiLaw.TerritoryShown(false, 0) &&
              RealmSelectUiLaw.IsPvp(1) && RealmSelectUiLaw.IsPvp(8) && !RealmSelectUiLaw.IsPvp(0) && !RealmSelectUiLaw.IsPvp(6),
            "zone names are coloured by territory on PvP realms, and in capitals anywhere");

        string root = ClientConfig.FindRepoRoot();
        using (var mpq = new MpqMount(Path.Combine(root, "GameData", "Data")))
            Check(mpq.ReadFile(@"Interface\Minimap\Rotating-MinimapGuideArrow.blp") is not null, "the guide arrow art is missing");
        string Read(params string[] path) => SourceText.Read(Path.Combine([root, "MSUIClient", .. path]));
        string minimap = Read("GameLoop", "Hud", "GameLoop.Minimap.cs"), blips = Read("GameLoop", "Hud", "GameLoop.MinimapBlips.cs");
        string targeting = Read("GameLoop", "Combat", "GameLoop.Targeting.cs");
        Check(!minimap.Contains("ResolveInteriorMinimapContext(", StringComparison.Ordinal) &&
              minimap.Contains("out _minimapInteriorContext)", StringComparison.Ordinal),
            "the indoor plan must come from the room the zone name comes from");
        Check(WmoMinimapProjection.TileCorners(0f, 1f, 2f, 3f) == (new Vector2(0f, 3f), new Vector2(1f, 3f), new Vector2(1f, 2f), new Vector2(0f, 2f)) &&
              minimap.Contains("p00 = OnScreen(topLeft), p10 = OnScreen(topRight)", StringComparison.Ordinal),
            "an indoor map picture is drawn upside down: local +Y is its top row");
        Check(minimap.Contains("if (member.Guid == ControlledGuid) continue;", StringComparison.Ordinal) &&
              blips.Contains("Settings.Controls.MinimapZoom", StringComparison.Ordinal) &&
              minimap.Contains("if (next != old) SettingsFile?.Save();", StringComparison.Ordinal),
            "party dots skip the driven body, and the zoom is remembered");
        Check(targeting.IndexOf("TryHandleMinimapGroundClick(click)", StringComparison.Ordinal) is > 0 and int aimed &&
              aimed < targeting.IndexOf("if (_groundCastSpell != 0)", aimed, StringComparison.Ordinal) &&
              blips.Contains("CommitGroundCast(_groundCastSpell", StringComparison.Ordinal),
            "a minimap click with a ground spell armed goes through the ordinary ground cast");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
