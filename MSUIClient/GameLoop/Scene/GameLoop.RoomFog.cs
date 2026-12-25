using System.Numerics;
using MSUIClient.World;
using MSUIClient.World.Wmo;

namespace MSUIClient;

// The building's own fog around the camera (World/Wmo/WmoFogLaw). Runs once a frame between the
// atmosphere and the first world draw; every renderer that draws indoors is told the same fog and
// asks the building renderer which rooms it covers.
public sealed partial class GameLoop
{
    private readonly RoomMembership _roomMembership = new();
    private WmoFogLaw.Fog _roomFogTarget;
    private int _roomFogInstance;
    private float _roomFogWeight;

    private void RefreshRoomFog(float seconds)
    {
        _roomMembership.BeginFrame();
        WmoFogLaw.Fog? wanted = null;
        // Under water the water's own fog wins, and the board of the Quest Tabletop has its own.
        if (_wmo is not null && _eyeLiquid == EyeLiquid.None && !TabletopActive && !_creatorStageActive &&
            _atmosphere.FogEnabled)
            wanted = _wmo.CameraRoomFog(_window.Camera.Position, out _roomFogInstance);
        if (wanted is { } fog) _roomFogTarget = fog;
        _roomFogWeight = Math.Clamp(_roomFogWeight +
            (wanted is null ? -1f : 1f) * WmoFogLaw.FadePerSecond * Math.Clamp(seconds, 0f, 0.25f), 0f, 1f);

        RoomFog? room = null;
        if (wanted is not null && _roomFogWeight > 0f)
        {
            var (color, start, end) = WmoFogLaw.Mix(_atmosphere.FogColor, _atmosphere.ShaderFogStart,
                _atmosphere.ShaderFogEnd, _roomFogTarget, _roomFogWeight,
                MathF.Min(_atmosphere.VisibilityDistance, _window.Camera.FarPlane));
            room = new RoomFog(_roomFogInstance, color, start, end);
        }
        // A portal crossing swaps whole renderers, so the questions follow whichever is live.
        if (_wmo is not null && _liquid is not null && !ReferenceEquals(_liquid.PoolVisible?.Target, _wmo))
        {
            _liquid.PoolVisible = _wmo.IsPoolVisible;
            _liquid.PoolInRoomFog = _wmo.InRoomFog;
        }
        if (_wmo is not null && _doodads is not null && !ReferenceEquals(_doodads.PropInRoomFog?.Target, _wmo))
        {
            _doodads.PropInRoomFog = _wmo.InRoomFog;
            _doodads.ObjectInRoomFog = InRoomFog;
        }
        if (_wmo is not null) _wmo.RoomFog = room;
        if (_doodads is not null) _doodads.RoomFog = room;
        if (_liquid is not null) _liquid.RoomFog = room;
        if (_creatures is not null) _creatures.RoomFog = room;
    }

    private bool InRoomFog(ulong guid, Vector3 feet) =>
        _wmo is { RoomFog: not null } && _roomMembership.InFog(_wmo, guid, feet, _interiorUnitLight.TerrainHeight);

    /// <summary>The local body has one fog, set just before its draw.</summary>
    private void ApplyRoomFogToBody(Vector3 feet)
    {
        if (_character is null || _wmo?.RoomFog is not { } fog || !InRoomFog(RenderSelfGuid, feet)) return;
        _character.FogColor = fog.Color;
        _character.FogStart = fog.Start;
        _character.FogEnd = fog.End;
    }
}
