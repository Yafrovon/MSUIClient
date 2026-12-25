using System.Numerics;
using MSUIClient.Formats;

namespace MSUIClient;

/// <summary>The $DTH mark of a death animation: the body hits the ground.</summary>
public sealed partial class GameLoop
{
    private DeathThudCatalog? _deathThuds;
    private bool _deathThudsLoaded;

    private void PlayDeathThud(ulong guid, int displayId, Vector3 feet)
    {
        if (!_soundscapePlaybackArmed || displayId <= 0 || _mpq is null) return;
        if (!_deathThudsLoaded)
        {
            _deathThudsLoaded = true;
            _deathThuds = DeathThudCatalog.Load(_mpq);
            if (_deathThuds is null) Console.WriteLine("[audio] death thud tables unavailable");
        }
        if (_deathThuds is null) return;

        StartWorldCameraShake(_deathThuds.ShakeFor((uint)displayId), feet);

        if (_spellSounds is null || _footsteps is null) return;
        if (_wmo?.TrySampleFootstepTerrain(feet, _terrain?.SampleHeight(feet.X, feet.Y),
                out uint terrainType, out _, out _) != true)
        {
            if (_terrain?.SampleGroundEffect(feet.X, feet.Y) is not int effect ||
                !_footsteps.TryTerrainForEffect(effect, out terrainType)) return;
        }
        if (!_footsteps.TryTerrainSound(terrainType, out uint terrainSound)) return;
        float depth = TryGetBodyLiquidSurface(feet, out float surface, out _) ? surface - feet.Z : 0f;
        uint kit = _deathThuds.Kit((uint)displayId, terrainSound, depth);
        if (kit != 0)
            _spellSounds.Play(kit, guid, feet, _controller?.Position ?? feet,
                forceLoop: false, trackHold: false, category: "sfx");
    }

    /// <summary>One CameraShakes.dbc row from a point in the world, faded by distance like a
    /// spell's shake. Bodies that fall in the same instant are one jolt.</summary>
    private void StartWorldCameraShake(uint shakeRow, Vector3 source)
    {
        if (shakeRow == 0 || _spellVisualCatalog?.TryGetCameraShakeRow(shakeRow, out CameraShakeInfo wave) != true ||
            CameraShakeLaw.Falloff(Vector3.Distance(source, _window.Camera.EyeTarget)) <= 0f) return;
        double now = SpellClockNow;
        if (_cameraShakes.Any(s => s.Waves.Count == 1 && s.Waves[0] == wave && now - s.Started < 0.1)) return;
        _cameraShakes.Add(([wave], now, source));
    }
}
