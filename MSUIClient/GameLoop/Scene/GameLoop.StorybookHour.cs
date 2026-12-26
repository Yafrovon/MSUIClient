using System.Numerics;
using MSUIClient.Engine;
using MSUIClient.World;

namespace MSUIClient;

/// <summary>Feeds <see cref="StorybookHourLaw"/>: the light here now, and the light here at noon.</summary>
public sealed partial class GameLoop
{
    private Vector3 _storybookNoon;
    private double _storybookNoonAt;
    private float _storybookOutdoors = 1f;

    private (Vector3 Relight, Vector3 Mood) StorybookHour()
    {
        double now = NowSeconds();
        if (now >= _storybookNoonAt)
        {
            _storybookNoonAt = now + .25;
            // Water and the ghost world have one light of their own at every hour.
            bool open = _exteriorLight.Ready && _atmosphere.AuthoredLightingReady && !_drivenGhost &&
                        _eyeLiquid == EyeLiquid.None && _wmo?.CameraGroup is not { IsExterior: false };
            var noon = open ? _exteriorLight.Resolve((uint)_config.Start.Map, StreamingFocus, 12f, _weatherVisual.StormBlend) : null;
            if (noon is { HasData: true })
            {
                float sun = _atmosphere.Mode == LightingMode.Parity112
                    ? _atmosphere.ParityDaylightIntensity?.Invoke(12f) ?? 1f : 1f;
                _storybookNoon = StorybookHourLaw.OpenGround(noon.Ambient * _atmosphere.AmbientStrength,
                    noon.Diffuse * sun * _atmosphere.SunStrength);
            }
            // Walking through a door takes about a second.
            _storybookOutdoors = Math.Clamp(_storybookOutdoors + (noon is { HasData: true } ? .25f : -.25f), 0f, 1f);
        }
        if (_storybookNoon == default) return (Vector3.One, Vector3.One);
        Vector3 here = StorybookHourLaw.OpenGround(_atmosphere.AmbientColor * _atmosphere.AmbientIntensity,
            _atmosphere.SunColor * _atmosphere.SunIntensity);
        return StorybookHourLaw.At(here, _storybookNoon, _atmosphere.NightFraction, _storybookOutdoors);
    }
}
