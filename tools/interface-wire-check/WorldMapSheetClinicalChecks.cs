using MSUIClient;
using System.Numerics;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;

/// <summary>The sheet of both continents, map landmarks and zooming out, against the archives.</summary>
internal static class WorldMapSheetClinicalChecks
{
    public static void Run()
    {
        Check(WorldMapLandmarkLaw.ZoomOut(1, haveSheet: true) == 0 && WorldMapLandmarkLaw.ZoomOut(0, haveSheet: true) == -1 &&
              WorldMapLandmarkLaw.ZoomOut(0, haveSheet: false) == 0,
            "Zoom Out goes from a zone to its continent to both continents");
        Check(WorldMapLandmarkLaw.ShownAt(WorldMapLevel.Zone, 0x04) && !WorldMapLandmarkLaw.ShownAt(WorldMapLevel.Continent, 0x04) &&
              WorldMapLandmarkLaw.ShownAt(WorldMapLevel.Continent, 0x08) && !WorldMapLandmarkLaw.ShownAt(WorldMapLevel.World, 0x08) &&
              WorldMapLandmarkLaw.ShownAt(WorldMapLevel.World, 0x18) &&
              WorldMapLandmarkLaw.Icon(WorldMapLevel.Zone, 0, 7) == WorldMapLandmarkLaw.PlainIcon &&
              WorldMapLandmarkLaw.Icon(WorldMapLevel.Zone, WorldMapLandmarkLaw.OwnIconFlag, 7) == 7,
            "landmark levels and icons follow the AreaPOI flags");
        Check(!WorldMapLandmarkLaw.Unlocked(12, true, areaExplored: false, 0, 0) &&
              WorldMapLandmarkLaw.Unlocked(12, true, areaExplored: true, 0, 0) &&
              WorldMapLandmarkLaw.Unlocked(12, areaNeedsExploring: false, false, 0, 0) &&
              !WorldMapLandmarkLaw.Unlocked(0, false, false, 2372, 0) && WorldMapLandmarkLaw.Unlocked(0, false, false, 2372, 1),
            "a landmark waits for its place to be discovered and its world state to be on");

        string root = ClientConfig.FindRepoRoot();
        using var mpq = new MpqMount(Path.Combine(root, "GameData", "Data"));
        IReadOnlyList<WorldMapSheetRow> rows = WorldMapSheetCatalog.Load(mpq);
        WorldMapSheetRow east = rows.Single(row => row.MapId == 0), west = rows.Single(row => row.MapId == 1);
        Near(Project(east, -8842f, 626f), new(.71748f, .63016f), "Stormwind");
        Near(Project(west, 1629f, -4373f), new(.29480f, .43740f), "Orgrimmar");
        Check(east.Bounds.Contains(Project(east, -8842f, 626f)) && !west.Bounds.Contains(Project(east, -8842f, 626f)) &&
              west.Bounds.Contains(Project(west, 1629f, -4373f)),
            "each city must lie on its own continent's part of the sheet");
        for (int tile = 1; tile <= 12; tile++)
            Check(mpq.ReadFile($@"Interface\WorldMap\World\World{tile}.blp") is not null, $"world sheet tile {tile} is missing");
        foreach (string continent in new[] { "Azeroth", "Kalimdor" })
            Check(mpq.ReadFile(WorldMapSheetRow.HighlightPath(continent)) is not null, $"{continent} highlight is missing");

        string map = SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop", "Panels", "GameLoop.WorldMap.cs"));
        Check(map.Contains("ZoomWorldMapOut(area.MapId, haveArea)", StringComparison.Ordinal) &&
              map.Contains("DrawWorldMapSheetHover(", StringComparison.Ordinal) &&
              map.Contains("DrawWorldMapLandmarks(", StringComparison.Ordinal),
            "the world map lost its continent sheet or landmarks");
    }

    private static Vector2 Project(WorldMapSheetRow row, float x, float y)
    {
        WorldMapAreaInfo sheet = row.Sheet();
        return new((sheet.Left - y) / (sheet.Left - sheet.Right), (sheet.Top - x) / (sheet.Top - sheet.Bottom));
    }

    private static void Near(Vector2 actual, Vector2 expected, string what) =>
        Check(Vector2.Distance(actual, expected) < .0005f, $"{what} lands at {actual} on the world sheet, not {expected}");

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
