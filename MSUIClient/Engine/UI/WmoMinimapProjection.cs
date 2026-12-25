using System.Numerics;

namespace MSUIClient.Engine.UI;

/// <summary>
/// Pure coordinate and asset-name law for vanilla WMO interior minimaps.
/// Blizzard bakes each group at 0.5 yard per texel. A tile edge is the next
/// power of two that covers the group on that axis, clamped to 32..256 px;
/// groups wider than a full 128-yard tile use multiple tiles.
/// </summary>
public static class WmoMinimapProjection
{
    public const float YardsPerTexel = 0.5f;
    public const float FullTileYards = 128f;
    public const uint CompositeSize = 256;
    public const float CompositeHalfExtentScale = 1.5f;
    public const float CompositeBlitFraction = 1f / CompositeHalfExtentScale;
    public const float InteriorAlphaReference = 224f / 255f;

    public static readonly float[] ZoomRadiusYards = [150f, 120f, 90f, 60f, 40f, 25f];

    public static string? Stem(string instancePath)
    {
        if (string.IsNullOrWhiteSpace(instancePath)) return null;
        string normalized = instancePath.Replace('/', '\\').ToLowerInvariant();
        int world = normalized.IndexOf(@"world\", StringComparison.Ordinal);
        if (world < 0 || !normalized.EndsWith(".wmo", StringComparison.Ordinal)) return null;
        return normalized[(world + 6)..^4];
    }

    public static string LogicalTile(string stem, int groupIndex, int column, int row)
        => $@"{stem}_{groupIndex:000}_{column:00}_{row:00}.blp";

    public static (int Count, float SpanYards) AxisGrid(float extent)
    {
        if (!float.IsFinite(extent) || extent <= 0f) return (1, 16f);
        uint texels = (uint)MathF.Ceiling(MathF.Max(1f, extent / YardsPerTexel));
        uint pixels = NextPowerOfTwo(texels);
        pixels = Math.Clamp(pixels, 32u, 256u);
        int count = Math.Max(1, (int)MathF.Ceiling(extent / FullTileYards));
        return (count, pixels * YardsPerTexel);
    }

    /// <summary>A tile's local corners in picture order: top left, top right, bottom right, bottom
    /// left. The pictures are stored with local +Y at the top row (Stormwind's street 285 covers 98 %
    /// of its own floor this way and 8 % the other way up).</summary>
    public static (Vector2 TopLeft, Vector2 TopRight, Vector2 BottomRight, Vector2 BottomLeft) TileCorners(
        float x0, float x1, float y0, float y1) =>
        (new(x0, y1), new(x1, y1), new(x1, y0), new(x0, y0));

    /// <summary>North-up screen projection: world +X is up, world +Y is left.</summary>
    public static Vector2 ToScreen(Vector3 world, Vector3 playerWorld, Vector2 center, float pixelsPerYard)
        => center + new Vector2(
            -(world.Y - playerWorld.Y) * pixelsPerYard,
            -(world.X - playerWorld.X) * pixelsPerYard);

    /// <summary>Convert an on-screen minimap point into the fixed target's GL clip frame.</summary>
    public static Vector2 ToCompositeClip(Vector2 screenPoint, Vector2 screenCenter, float screenSide)
    {
        if (!float.IsFinite(screenSide) || screenSide <= 0f) return Vector2.Zero;
        Vector2 target = new Vector2(CompositeSize * .5f) +
            (screenPoint - screenCenter) * (CompositeSize /
                (CompositeHalfExtentScale * screenSide));
        return new Vector2(target.X * (2f / CompositeSize) - 1f,
            1f - target.Y * (2f / CompositeSize));
    }

    private static uint NextPowerOfTwo(uint value)
    {
        if (value <= 1) return 1;
        value--;
        value |= value >> 1;
        value |= value >> 2;
        value |= value >> 4;
        value |= value >> 8;
        value |= value >> 16;
        return value + 1;
    }
}
