namespace MSUIClient.Engine.UI;

/// <summary>What the player's map shows: both continents, one continent, or one zone.</summary>
public enum WorldMapLevel { World = -1, Continent = 0, Zone = 1 }

/// <summary>Which AreaPOI.dbc rows are landmarks on the world map, and with which icon.</summary>
public static class WorldMapLandmarkLaw
{
    public const uint ZoneFlag = 0x04, ContinentFlag = 0x08, WorldFlag = 0x10, OwnIconFlag = 0x80;
    /// <summary>The plain town dot of POIIcons, for a zone landmark without its own icon.</summary>
    public const uint PlainIcon = 15;
    public const float ButtonSize = 32f;

    public static bool ShownAt(WorldMapLevel level, uint flags) => level switch
    {
        WorldMapLevel.Zone => (flags & ZoneFlag) != 0,
        WorldMapLevel.Continent => (flags & ContinentFlag) != 0,
        _ => (flags & (WorldFlag | ContinentFlag)) == (WorldFlag | ContinentFlag),
    };

    /// <summary>A landmark of a place appears once the place is discovered, one of a world state
    /// while that state is on.</summary>
    public static bool Unlocked(uint areaId, bool areaNeedsExploring, bool areaExplored,
        uint worldStateId, uint worldStateValue) =>
        (unchecked((int)areaId) <= 0 || !areaNeedsExploring || areaExplored) &&
        (worldStateId == 0 || worldStateValue != 0);

    public static uint Icon(WorldMapLevel level, uint flags, uint icon) =>
        level == WorldMapLevel.Zone && (flags & OwnIconFlag) == 0 ? PlainIcon : icon;

    /// <summary>One step out: a zone to its continent, a continent to the world sheet, if there is one.</summary>
    public static int ZoomOut(int zoom, bool haveSheet) => zoom > 0 ? 0 : haveSheet ? -1 : 0;
}
