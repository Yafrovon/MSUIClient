using System.Numerics;
using MSUIClient.Formats;

namespace MSUIClient.World;

/// <summary>What the camera eye is inside of.</summary>
public enum EyeLiquid : byte { None, Water, Ocean, Magma, Slime }

/// <summary>
/// Which of a zone's five light sets applies, before any colour is read. Light.dbc authors clear,
/// clear under water, storm, storm under water and death. Magma and slime own one fixed set each
/// for the whole world.
/// </summary>
public static class SceneLightLaw
{
    public const uint SlimeParams = 6, MagmaParams = 7;

    /// <summary>
    /// <paramref name="shaderType"/> is the drawn liquid type (1 ocean, 3 slime, 6 magma, else
    /// fresh water). Only terrain water can be ocean: a building's pool never is.
    /// </summary>
    public static EyeLiquid Classify(byte shaderType, bool terrainWater) => shaderType switch
    {
        3 => EyeLiquid.Slime,
        6 => EyeLiquid.Magma,
        1 when terrainWater => EyeLiquid.Ocean,
        _ => EyeLiquid.Water,
    };

    public static bool IsWater(EyeLiquid liquid) => liquid is EyeLiquid.Water or EyeLiquid.Ocean;

    /// <summary>The set that replaces every zone's own, or 0.</summary>
    public static uint FixedParams(EyeLiquid liquid) => liquid switch
    {
        EyeLiquid.Slime => SlimeParams,
        EyeLiquid.Magma => MagmaParams,
        _ => 0,
    };

    /// <summary>
    /// The pair a zone blends between by the storm amount. A ghost's set wins over water and
    /// weather alike. An unset slot reads the zone's clear set.
    /// </summary>
    public static (uint Calm, uint Storm) Slots(LightZone zone, EyeLiquid liquid, bool ghost)
    {
        uint Or(uint slot, uint fallback) => slot == 0 ? fallback : slot;
        if (ghost)
        {
            uint death = Or(zone.ParamsDeath, zone.ParamsClear);
            return (death, death);
        }
        if (!IsWater(liquid)) return (zone.ParamsClear, zone.ParamsStorm);
        uint calm = Or(zone.ParamsClearWater, zone.ParamsClear);
        return (calm, Or(zone.ParamsStormWater, calm));
    }

    /// <summary>
    /// The sea dims with depth: over the first 30 yards below sea level the ambient falls to a
    /// half and the sun to three quarters. No other liquid does.
    /// </summary>
    public static (float Ambient, float Sun) DepthScale(EyeLiquid liquid, float eyeZ)
    {
        if (liquid != EyeLiquid.Ocean) return (1f, 1f);
        float k = 1f + Math.Clamp(eyeZ, -30f, 0f) / 30f;
        return ((k + 1f) * 0.5f, k * 0.25f + 0.75f);
    }
}
