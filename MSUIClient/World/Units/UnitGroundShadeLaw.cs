using System.Numerics;

namespace MSUIClient.World.Units;

/// <summary>
/// How strongly the sun reaches a unit. 1.12 gives every unit its own sun intensity: 2.5 standing
/// in the open, 0.5 on ground the map maker painted as shadow (the ADT's MCSH mask), 1.0 inside a
/// building, moving between them at 3.33 per second. The number multiplies the zone's raw sun
/// colour; the sum with the ambient saturates once.
///
/// Only daylight takes this. Night keeps the settled look exactly (the raw bands times the
/// day/night curve plus the constant lift), so everything fades back to it over the same
/// dusk and dawn hour the lit windows use. Rooms keep World/Wmo/InteriorUnitLight.
/// </summary>
public static class UnitGroundShadeLaw
{
    public const float Sunlit = 2.5f;
    public const float Shadowed = 0.5f;
    public const float Neutral = 1f;
    public const float StepPerSecond = 10f / 3f;

    /// <summary>A building's outdoor surface (a bridge, a street, a terrace) carries no painted
    /// shadow of its own and never takes the one of the ground below it.</summary>
    public static float Target(bool indoors, bool onBuilding, bool paintedShadow) =>
        indoors ? Neutral : paintedShadow && !onBuilding ? Shadowed : Sunlit;

    public static float Step(float current, float target, float seconds)
    {
        float step = StepPerSecond * MathF.Max(0f, seconds);
        return MathF.Abs(target - current) <= step ? target : current + MathF.Sign(target - current) * step;
    }

    /// <summary>
    /// The pair both unit shaders read: x is added to 1 to scale the scene's sun term, y is how much
    /// of the daylight rule applies (it takes away the constant lift and saturates the sum). Zero,
    /// GL's value for a uniform nobody set, is the old light, so portraits and the booth never move.
    /// <paramref name="sceneCurve"/> is the day/night factor already inside the scene's sun
    /// strength; 1.12 does not apply it to units, so it is divided out.
    /// </summary>
    public static Vector2 Shader(float intensity, float sceneCurve, float day)
    {
        day = Math.Clamp(day, 0f, 1f);
        return new Vector2((intensity / MathF.Max(sceneCurve, 0.05f) - 1f) * day, day);
    }

    /// <summary>Whether the painted shadow covers a world position. Texel columns run along
    /// falling world Y and rows along falling world X, as the terrain's own shader reads them.</summary>
    public static bool InPaintedShadow(byte[]? map, float chunkNorthX, float chunkWestY, float x, float y,
        float chunkSize)
    {
        const int side = Formats.AdtTerrainReader.MCSH_SIZE;
        if (map is null || map.Length < side * side) return false;
        int row = Math.Clamp((int)MathF.Floor((chunkNorthX - x) / chunkSize * side), 0, side - 1);
        int col = Math.Clamp((int)MathF.Floor((chunkWestY - y) / chunkSize * side), 0, side - 1);
        return map[row * side + col] >= 128;
    }
}
