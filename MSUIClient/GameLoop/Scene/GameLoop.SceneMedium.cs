using System.Numerics;
using MSUIClient.World;

namespace MSUIClient;

// What the camera and the driven body are in: a liquid, or death. Both change the whole scene's
// light and fog and the finished picture, and both are read fresh every frame, so surfacing,
// reviving or taking over another body ends them by itself.
public sealed partial class GameLoop
{
    private EyeLiquid _eyeLiquid;
    private bool _drivenGhost;
    private bool _sceneMediumLive;
    private UnderwaterMoteRenderer? _underwaterMotes;
    private CelestialRenderer? _celestial;

    /// <summary>Leaving the world: the login and character scenes are neither dead nor under water,
    /// and no sun shines over them.</summary>
    private void ResetSceneMedium()
    {
        _eyeLiquid = EyeLiquid.None;
        _drivenGhost = false;
        _sceneMediumLive = false;
    }

    private void RefreshSceneMedium()
    {
        ResetSceneMedium();
        if (_worldLoading || _terrain is null) return;
        _sceneMediumLive = true;

        Vector3 eye = _window.Camera.Position;
        if (_liquid is { Enabled: true } && TryGetEyeLiquidSurface(eye, out float surface, out byte type) &&
            eye.Z < surface)
            _eyeLiquid = SceneLightLaw.Classify(type,
                terrainWater: _wmo?.CameraGroup is not { IsExterior: false });
        if (_celestial is not null)
            _celestial.Enabled = (_skybox?.ForceModelPath ?? _exteriorLight.SkyboxPath(_activeSkyboxId)) is null;
        _drivenGhost = _entities.TryGet(ControlledGuid, out var body) && body.Fields.PlayerIsGhost;
    }

    private void LoadCelestialBodies(Silk.NET.OpenGL.GL gl, string shaderDir)
    {
        if (_sky is null || _mpq is null || _celestial is not null) return;
        try
        {
            _celestial = new CelestialRenderer(gl, _config);
            _celestial.Load(_mpq, _config.ClientDataPath, shaderDir);
            _sky.Bodies = _celestial;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[sky] stars, sun and moon unavailable: {ex.Message}");
            _sky.Bodies = null;
            _celestial = null;
        }
    }

    /// <summary>The sun's and moon's glare over the finished world. A zone's own sky model hides
    /// the bodies and with them the glare.</summary>
    private void RenderCelestialGlare(float seconds)
    {
        if (!_sceneMediumLive || _celestial is null || _sky is not { Enabled: true } || _terrain is null ||
            !_atmosphere.AuthoredCelestialReady)
            return;
        bool open = _celestial.Enabled && _eyeLiquid == EyeLiquid.None &&
                    _wmo?.CameraGroup is not { IsExterior: false };
        _celestial.RenderGlare(_window.Camera, _atmosphere.TimeOfDayHours, _weatherVisual.StormBlend,
            _atmosphere.CelestialColor, _sky.Clouds, open, Math.Clamp(seconds, 0f, 0.25f));
    }

    /// <summary>The last thing drawn in the world: specks in the water around the eye.</summary>
    private void RenderUnderwaterMotes(float seconds)
    {
        if (_gl is null) return;
        if (_eyeLiquid == EyeLiquid.None && _underwaterMotes is null) return;
        (_underwaterMotes ??= new UnderwaterMoteRenderer(_gl)).Render(_window.Camera, _eyeLiquid,
            seconds, _config.ClientDataPath,
            _atmosphere.FogColor, _atmosphere.ShaderFogStart, _atmosphere.ShaderFogEnd);
    }

    private void ApplyScreenPass()
    {
        if (_glow is null) return;
        _glow.Death = _drivenGhost;
        _glow.Submerged = _eyeLiquid != EyeLiquid.None;
        _glow.Seconds = NowSeconds();
        _glow.Apply();
    }
}
