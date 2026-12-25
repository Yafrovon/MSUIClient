using System.Numerics;

namespace MSUIClient.Formats;

/// <summary>
/// Where one continent lies on the world sheet (Interface\WorldMap\World), from
/// WorldMapContinent.dbc: its map tile bounds, both ends included, and its offset and scale there.
/// </summary>
public readonly record struct WorldMapSheetRow(uint MapId, uint LeftTile, uint RightTile,
    uint TopTile, uint BottomTile, float OffsetX, float OffsetY, float Scale)
{
    public const string SheetDirectory = "World";
    /// <summary>The sheet's own size in map tiles at scale 1.</summary>
    public const float TilesWide = 62.625f, TilesHigh = 41.75f;
    private const float TileYards = 533.33333f;

    /// <summary>
    /// The whole sheet as a WorldMapArea row in this continent's coordinates, so a position on the
    /// continent lands on the sheet through the same arithmetic as on any zone map.
    /// </summary>
    public WorldMapAreaInfo Sheet()
    {
        float u = Scale / (TilesWide * TileYards), v = Scale / (TilesHigh * TileYards);
        float left = (OffsetX / TilesWide + .5f) / u, top = (OffsetY / TilesHigh + .5f) / v;
        return new(0, MapId, 0, SheetDirectory, left, left - 1f / u, top, top - 1f / v);
    }

    /// <summary>The continent's own part of the sheet, 0..1: what the pointer lights and opens.</summary>
    public WorldMapNormalizedRect Bounds
    {
        get
        {
            float x = (TilesWide * .5f - 32f * Scale) + OffsetX, y = (TilesHigh * .5f - 32f * Scale) + OffsetY;
            return new((LeftTile * Scale + x) / TilesWide, (TopTile * Scale + y) / TilesHigh,
                ((RightTile + 1) * Scale + x) / TilesWide, ((BottomTile + 1) * Scale + y) / TilesHigh);
        }
    }

    /// <summary>How much of the square highlight art is used: all of the longer side.</summary>
    public Vector2 HighlightUv
    {
        get
        {
            float width = RightTile - LeftTile + 1f, height = BottomTile - TopTile + 1f;
            return width > height ? new(1f, height / width) : new(width / height, 1f);
        }
    }

    public static string HighlightPath(string continentDirectory) =>
        $@"Interface\WorldMap\{continentDirectory}\{continentDirectory}Highlight.blp";
}

public static class WorldMapSheetCatalog
{
    public const string Path = @"DBFilesClient\WorldMapContinent.dbc";

    /// <summary>The continents of the world sheet; empty when the archives have no such table.</summary>
    public static IReadOnlyList<WorldMapSheetRow> Load(MpqMount mpq)
    {
        byte[]? bytes = mpq.ReadFile(Path);
        DbcFile? dbc = bytes is null ? null : DbcFile.Parse(bytes);
        if (dbc is null || dbc.FieldCount < 9) return [];
        var rows = new List<WorldMapSheetRow>(dbc.RecordCount);
        for (int row = 0; row < dbc.RecordCount; row++)
            if (dbc.GetFloat(row, 8) > 0f)
                rows.Add(new(dbc.GetUInt(row, 1), dbc.GetUInt(row, 2), dbc.GetUInt(row, 3),
                    dbc.GetUInt(row, 4), dbc.GetUInt(row, 5), dbc.GetFloat(row, 6),
                    dbc.GetFloat(row, 7), dbc.GetFloat(row, 8)));
        return rows;
    }
}
