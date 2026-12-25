using System.Numerics;

namespace MSUIClient.Engine.UI;

/// <summary>
/// How near a body must stand to use a world object. One rule for the click and for the cursor.
/// The core grows the object's own box by a radius that depends on the object's type, or on the
/// spell that opens its lock. The rule here is never stricter than the core's: when in doubt the
/// click goes out and the server decides.
/// </summary>
public static class GameObjectUseLaw
{
    public const uint Trap = 6, Chair = 7, Mailbox = 19;

    /// <summary>A click has always been allowed this far from an object's centre.</summary>
    public const float LeastRange = 6f;
    public const float SeatRange = 3f;

    private const uint UnitPvp = 0x1000;
    private const uint UnitImmune = 0x8000_0000;

    /// <summary>The core's radius per type (GameObjectInfo::GetInteractionDistance).</summary>
    public static float TypeRange(uint type) => type switch
    {
        4 => 10f,
        7 or 17 => 100f,
        2 or 9 or 24 or 26 or 27 => NpcSessionUiLaw.ServiceRange,
        _ => 5f,
    };

    /// <summary>The radius for one object. <paramref name="openerRange"/> is the longest reach of
    /// the spell that opens its lock, 0 when no spell does. The mail window has its own limit
    /// and closes past it, so a mailbox opens no farther than that.</summary>
    public static float Range(uint type, float openerRange) => type == Mailbox
        ? NpcSessionUiLaw.ServiceRange
        : MathF.Max(LeastRange, openerRange > 0 ? openerRange : TypeRange(type));

    /// <summary>How far a point lies outside an object's box, measured along the box's own axes
    /// the way the core grows it. 0 inside.</summary>
    public static float BoxDistance(Vector3 point, Vector3 min, Vector3 max, in Matrix4x4 transform)
    {
        if (!Matrix4x4.Invert(transform, out Matrix4x4 inverse)) return float.PositiveInfinity;
        Vector3 local = Vector3.Transform(point, inverse);
        Vector3 outside = Vector3.Max(Vector3.Zero, Vector3.Max(min - local, local - max));
        float scale = new Vector3(transform.M11, transform.M12, transform.M13).Length();
        return MathF.Max(outside.X, MathF.Max(outside.Y, outside.Z)) * scale;
    }

    /// <summary>The distance to the nearest seat. Seats stand in a line across the chair's
    /// facing, one object size apart, with the object's centre in the middle.</summary>
    public static float SeatDistance(Vector3 chair, float facing, int seats, float size, Vector3 body)
    {
        float best = float.PositiveInfinity;
        int count = Math.Max(1, seats);
        for (int i = 0; i < count; i++)
        {
            float along = size * (i - (count - 1) / 2f);
            var seat = new Vector2(chair.X + along * MathF.Cos(facing + MathF.PI / 2),
                chair.Y + along * MathF.Sin(facing + MathF.PI / 2));
            best = MathF.Min(best, Vector2.Distance(seat, new Vector2(body.X, body.Y)));
        }
        return best;
    }

    /// <summary>The template column that forbids use under an immunity such as Divine Shield.</summary>
    public static bool RefusesImmune(uint type, IReadOnlyList<int> data, uint unitFlags)
    {
        int column = type switch { 0 or 26 => 3, 1 => 4, 2 or 24 => 5, 10 => 11, _ => -1 };
        return (unitFlags & UnitImmune) != 0 && column >= 0 && column < data.Count && data[column] != 0;
    }

    /// <summary>A trap can be pointed at only when it has a lock to work on, and one laid by a
    /// player only while that player is flagged for PvP. Facts not yet known do not refuse.</summary>
    public static bool TrapOffered(uint? lockId, uint? layerUnitFlags) =>
        lockId != 0 && (layerUnitFlags is not { } flags || (flags & UnitPvp) != 0);
}
