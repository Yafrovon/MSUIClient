using System.Numerics;
using MSUIClient.Formats;
using MSUIClient.Engine;
using MSUIClient.World;
using MSUIClient.World.Units;

namespace MSUIClient;

// Feeds World/Units/UnitGroundShade: the painted terrain shadow and the building floors around a
// unit, and whether the daylight rule applies to this frame at all.
public sealed partial class GameLoop
{
    private readonly UnitGroundShade _unitGroundShade = new();
    private bool _fullSunOnUnits;

    private void BeginUnitGroundShade()
    {
        _unitGroundShade.PaintedShadow ??= PaintedShadowAt;
        _unitGroundShade.OnBuilding ??= feet =>
            _wmo?.StandsOnBuilding(feet, _terrain?.SampleHeight(feet.X, feet.Y)) == true;
        // The Quest Tabletop and the void stage have their own light, and the older lighting mode
        // keeps its own look.
        bool applies = _fullSunOnUnits && _atmosphere.Mode == LightingMode.Parity112 && _atmosphere.AuthoredLightingReady &&
                       !TabletopActive && !_creatorStageActive;
        float curve = _atmosphere.SunStrength > 0f
            ? _atmosphere.SunIntensity / _atmosphere.SunStrength : 1f;
        _unitGroundShade.BeginFrame(_worldTime, applies ? 1f - _atmosphere.NightFraction : 0f, curve,
            _wmo?.ResidentVersion ?? 0);
    }

    private Vector2 GroundShadeFor(ulong guid, Vector3 feet) =>
        _unitGroundShade.For(guid, feet, _interiorUnitLight.Indoors(guid));

    private bool? PaintedShadowAt(float x, float y)
    {
        (int col, int row) = TerrainRenderer.TileAt(x, y);
        if (_adts is null || !_adts.TryPeek(col, row, out var adt)) return null;
        if (adt?.Chunks is not { Length: >= 256 } chunks) return false;
        const float chunk = TerrainRenderer.GridSize / 16f;
        float north = (32 - row) * TerrainRenderer.GridSize, west = (32 - col) * TerrainRenderer.GridSize;
        int cy = Math.Clamp((int)MathF.Floor((north - x) / chunk), 0, 15);
        int cx = Math.Clamp((int)MathF.Floor((west - y) / chunk), 0, 15);
        return UnitGroundShadeLaw.InPaintedShadow(chunks[cy * 16 + cx]?.ShadowMap,
            north - cy * chunk, west - cx * chunk, x, y, chunk);
    }
}
