using System.Numerics;

namespace MSUIClient.Net;

/// <summary>
/// The world questions unit motion has to ask. The game loop supplies them, so the entity store knows
/// nothing about terrain or buildings. Heights are raw WoW Z.
/// </summary>
public interface IUnitGround
{
    /// <summary>The highest surface a body can stand on between two heights, or null.</summary>
    float? FloorBetween(float x, float y, float top, float bottom);

    /// <summary>The liquid surface over or under this point, or null when it is dry.</summary>
    float? LiquidSurface(Vector3 point);

    /// <summary>Where a walking body gets to when it wants this level step: up to a wall, then along it.</summary>
    Vector3 StepAgainstWalls(Vector3 from, Vector3 to);
}

/// <summary>Where a walked body was last put on the ground.</summary>
public readonly record struct UnitFooting(Vector3 Position, float Offset);

/// <summary>
/// Height of a body walking a server path. The server sends corners; between them the path is a straight
/// line that cuts through hills and hangs over dips, and the 1.12 client ignores its height and walks the
/// ground instead. Two facts keep the body on the right floor: it stood on this floor a moment ago, and
/// the corners themselves are on it. A body on a bridge or an upper floor therefore never finds the
/// terrain below, and one that lost its floor takes the server's height again.
/// </summary>
public static class UnitGroundLaw
{
    /// <summary>A ledge or stair a walking body climbs in one step.</summary>
    public const float StepUp = 1.5f;
    /// <summary>How far down the next foothold may be.</summary>
    public const float StepDown = 2f;
    /// <summary>How far below the server's height a body with no foothold yet looks for one.</summary>
    public const float SettleDown = 4f;
    /// <summary>Steepest rise per yard a path can take (50 degrees).</summary>
    public const float Slope = 1.1917536f;
    /// <summary>How far a corner itself can be off the drawn ground (the server's navmesh is coarse).</summary>
    public const float CornerSlack = 2f;
    /// <summary>A sudden drop deeper than this may be a crack between planks: ask beside it too.</summary>
    public const float Crack = 0.6f;
    /// <summary>Beyond this from the viewer the path's own height is good enough.</summary>
    public const float FarYards = 130f;
    /// <summary>Within this the ground is asked every frame; farther out once per <see cref="FarStride"/>.</summary>
    public const float NearYards = 60f;
    public const float FarStride = 1f;
    /// <summary>A longer jump than this between two frames is not a step.</summary>
    private const float LongestStep = 3f;

    // Levitating, fixed-height and flying bodies of the core's movement flags, which the client has no names for.
    private const uint KeepsOwnHeight = 0x0000_0400 | 0x0000_0800 | 0x0100_0000 |
        (uint)(MovementFlags.Swimming | MovementFlags.Hover | MovementFlags.OnTransport);

    private static readonly Vector2[] Beside = [new(.35f, 0f), new(-.35f, 0f), new(0f, .35f), new(0f, -.35f)];

    /// <summary>
    /// Whether a path's height is the ground's to decide. A flying, falling or deck path carries its own
    /// height, as does a swimmer's or a hovering body's. Paths without a server id are our own (Encounter Lab).
    /// </summary>
    public static bool Walks(CreatureSpline path, uint moveFlags) =>
        path.Id != 0 && !path.Flying && !path.Falling && path.TransportGuid == 0 && Walks(moveFlags);

    public static bool Walks(uint moveFlags) => (moveFlags & KeepsOwnHeight) == 0;

    /// <summary>
    /// The height to draw a walked body at. <paramref name="path"/> is the point on the server's line,
    /// <paramref name="cornerYards"/> the distance to the nearest corner (infinity when unknown).
    /// Returns the server's height and no footing when no floor fits.
    /// </summary>
    public static float Resolve(IUnitGround ground, Vector3 path, UnitFooting? footing, float cornerYards,
        bool waterWalking, out UnitFooting? next)
    {
        next = null;
        float? floor = null;
        if (footing is { } last)
        {
            float step = Level(path, last.Position);
            if (step <= LongestStep)
            {
                float rise = step * Slope;
                floor = Floor(ground, path, last.Position.Z + StepUp + rise,
                    last.Position.Z - StepDown - rise, last.Position.Z - rise);
                // The floor has to lead to the next corner as well, or it is the wrong one.
                if (floor is { } found && MathF.Abs(found - path.Z) > CornerSlack + cornerYards * Slope)
                    floor = null;
            }
        }
        floor ??= Floor(ground, path, path.Z + StepUp, path.Z - SettleDown, path.Z);

        if (floor is null || path.Z - floor > 1f)
        {
            float? surface = ground.LiquidSurface(path);
            // Nothing tells us that a creature swims. A path well above the bed and under the surface is one.
            if (surface is { } water && water > (floor ?? float.NegativeInfinity) + 1f && path.Z <= water + .5f &&
                !waterWalking)
                return path.Z;
        }
        if (waterWalking && ground.LiquidSurface(path) is { } top && top > (floor ?? float.NegativeInfinity) &&
            top <= path.Z + StepUp && top >= path.Z - SettleDown)
            floor = top;
        if (floor is not { } z) return path.Z;
        next = new UnitFooting(path with { Z = z }, z - path.Z);
        return z;
    }

    /// <summary>
    /// The height after a level step of a body whose packets already carry a grounded pose. No floor in
    /// reach: keep the height, the fall is the sender's to report.
    /// </summary>
    public static float AfterStep(IUnitGround ground, Vector3 from, Vector3 to, bool waterWalking)
    {
        float rise = Level(from, to) * Slope;
        float? floor = Floor(ground, to, from.Z + StepUp + rise, from.Z - StepDown - rise, from.Z - rise);
        if (waterWalking && ground.LiquidSurface(to) is { } top && MathF.Abs(top - from.Z) <= StepUp &&
            top > (floor ?? float.NegativeInfinity))
            floor = top;
        return floor ?? from.Z;
    }

    private static float? Floor(IUnitGround ground, Vector3 at, float top, float bottom, float expected)
    {
        float? floor = ground.FloorBetween(at.X, at.Y, top, bottom);
        if (floor is { } found && found >= expected - Crack) return floor;
        // One ray fell through or deep: the body is wider than a ray, so a plank beside it still holds.
        foreach (Vector2 side in Beside)
            if (ground.FloorBetween(at.X + side.X, at.Y + side.Y, top, bottom) is { } beside &&
                beside >= expected - Crack && (floor is null || beside > floor))
                floor = beside;
        return floor;
    }

    private static float Level(Vector3 a, Vector3 b) =>
        Vector2.Distance(new Vector2(a.X, a.Y), new Vector2(b.X, b.Y));
}
