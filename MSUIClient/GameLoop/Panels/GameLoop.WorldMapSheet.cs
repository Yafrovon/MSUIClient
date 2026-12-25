using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>The world map's landmarks, its zone-level hover names, and the sheet of both continents.</summary>
public sealed partial class GameLoop
{
    private IReadOnlyList<WorldMapSheetRow>? _worldMapSheetRows;

    private readonly record struct WorldMapHover(string Name, string Description);

    private IReadOnlyList<WorldMapSheetRow> WorldMapSheets() =>
        _worldMapSheetRows ??= _mpq is null ? [] : WorldMapSheetCatalog.Load(_mpq);

    private WorldMapLevel WorldMapLevelShown(bool haveZone) =>
        haveZone ? WorldMapLevel.Zone : _worldMapZoom < 0 ? WorldMapLevel.World : WorldMapLevel.Continent;

    /// <summary>The stock Zoom Out button and right click.</summary>
    private void ZoomWorldMapOut(uint viewedMapId, bool zoneShown)
    {
        _worldMapZoom = WorldMapLandmarkLaw.ZoomOut(zoneShown ? 1 : 0, WorldMapSheets().Count > 0);
        if (_worldMapZoom >= 0) _worldMapSelectedMapId = viewedMapId;
        CloseWorldMapDropdowns();
    }

    /// <summary>The continent under the pointer lights up, and a left click opens it.</summary>
    private WorldMapHover? DrawWorldMapSheetHover(ImDrawListPtr dl, Vector2 mapMin, Vector2 mapSize, bool clicked)
    {
        Vector2 point = CommanderMapUiLaw.Unproject(mapMin, mapSize, ImGui.GetMousePos());
        foreach (WorldMapSheetRow row in WorldMapSheets())
        {
            if (!row.Bounds.Contains(point) ||
                _worldMapAreas?.TryGetContinent(row.MapId, out WorldMapAreaInfo continent) != true) continue;
            uint texture = _gameplayArt!.AdditiveHandle(WorldMapSheetRow.HighlightPath(continent.Directory));
            if (texture != 0)
                dl.AddImage((nint)texture,
                    WorldMapUiLaw.MapPoint(mapMin, mapSize, row.Bounds.Left, row.Bounds.Top),
                    WorldMapUiLaw.MapPoint(mapMin, mapSize, row.Bounds.Right, row.Bounds.Bottom),
                    Vector2.Zero, row.HighlightUv, 0xffffffff);
            if (clicked)
            {
                _worldMapSelectedMapId = row.MapId;
                _worldMapSelectedAreaId = 0;
                _worldMapZoom = 0;
                CloseWorldMapDropdowns();
            }
            return new(WorldMapContinentName(row.MapId), "");
        }
        return null;
    }

    /// <summary>
    /// The name under the pointer on a zone map: a discovered part of the zone, else the neighbouring
    /// zone whose ground this is. Names only; nothing lights and a click stays where it is.
    /// </summary>
    private WorldMapHover? WorldMapZoneHover(WorldMapAreaInfo area, WorldEntity? sessionPlayer,
        Vector2 mapMin, Vector2 mapSize)
    {
        if (_areas is null) return null;
        Vector2 point = CommanderMapUiLaw.Unproject(mapMin, mapSize, ImGui.GetMousePos());
        if (_worldMapOverlays is not null && sessionPlayer is not null)
            foreach (WorldMapOverlayInfo overlay in _worldMapOverlays.ForMapArea(area.Id))
                if (overlay.HitRectRight > overlay.HitRectLeft && overlay.HitRectBottom > overlay.HitRectTop &&
                    overlay.HitRectContains(point.X * WorldMapUiLaw.MapRect.Width, point.Y * WorldMapUiLaw.MapRect.Height) &&
                    _areas.AreaName(overlay.AreaId0) is { Length: > 0 } name &&
                    overlay.IsExplored(id => _areas.ExplorationFlag(id) is uint flag &&
                        sessionPlayer.Fields.PlayerHasExplored(flag)))
                    return new(name, "");
        return _worldMapHits?.TryResolveArea(area.MapId, area, point, out uint neighbour) == true &&
               neighbour != area.AreaId && _areas.ZoneName(neighbour) is { Length: > 0 } zone
            ? new(zone, "") : null;
    }

    /// <summary>
    /// AreaPOI.dbc's landmarks: towns, cities and contested towers. Discovery is the session
    /// character's, like the overlays. Returns the hovered one, whose name takes the area label.
    /// </summary>
    private WorldMapHover? DrawWorldMapLandmarks(ImDrawListPtr dl, WorldMapLevel level, WorldMapAreaInfo area,
        WorldEntity? sessionPlayer, Vector2 mapMin, Vector2 mapSize, float s, bool pointerOnMap)
    {
        EnsureMinimapAreaPois();
        uint texture = _gameplayArt?.Handle(@"Interface\Minimap\POIIcons") ?? 0;
        if (_minimapAreaPois is null || texture == 0) return null;
        WorldMapHover? hovered = null;
        Vector2 icon = Vector2.One * (WorldMapUiLaw.PoiIconSize * s);
        Vector2 button = Vector2.One * (WorldMapLandmarkLaw.ButtonSize * s);
        foreach (AreaPoiInfo poi in _minimapAreaPois.Rows)
        {
            if (poi.ContinentId != area.MapId || !WorldMapLandmarkLaw.ShownAt(level, poi.Flags) ||
                !WorldMapLandmarkLaw.Unlocked(poi.AreaId, _areas?.NeedsExploring(poi.AreaId) == true,
                    _areas?.ExplorationFlag(poi.AreaId) is uint flag &&
                        sessionPlayer?.Fields.PlayerHasExplored(flag) == true,
                    poi.WorldStateId, _worldStateUiValues.GetValueOrDefault(poi.WorldStateId)) ||
                !WorldMapUiLaw.TryPlayerMarker(poi.ContinentId, area.MapId, poi.Position,
                    area.Left, area.Right, area.Top, area.Bottom, mapMin, mapSize, out Vector2 center) ||
                !AreaPoiCatalog.TryIconUv(WorldMapLandmarkLaw.Icon(level, poi.Flags, poi.Icon),
                    out Vector2 uvMin, out Vector2 uvMax)) continue;
            dl.AddImage((nint)texture, center - icon * .5f, center + icon * .5f, uvMin, uvMax);
            if (pointerOnMap && ImGui.IsMouseHoveringRect(center - button * .5f, center + button * .5f, false))
                hovered = new(poi.Name, poi.Description);
        }
        return hovered;
    }
}
