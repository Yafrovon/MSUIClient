using MSUIClient.Player;

namespace MSUIClient.Engine;

/// <summary>
/// Water as a camera obstacle. The camera stays on the side of the surface the point it looks at is
/// on, and that point is itself kept clear of the waterline, so a swimmer's view is always plainly
/// above or plainly below the water.
/// </summary>
public static class CameraWaterLaw
{
    /// <summary>The eye never comes closer to the surface than this.</summary>
    public const float Headroom = 1f / 9f;
    /// <summary>How far the looked-at point stands off the surface, above it and below it.</summary>
    public const float PivotAbove = 2f / 9f;
    public const float PivotBelow = 5f / 6f;
    /// <summary>Yards a second the looked-at point moves when the body goes under or comes up.</summary>
    public const float PivotSpeed = 1.2f;

    /// <summary>Height above the feet to look at, for a body standing or swimming this deep.</summary>
    public static float PivotHeight(float eyeHeight, float depth) =>
        SwimAimLaw.Band(depth, 0f, eyeHeight) switch
        {
            SwimDepthBand.Surface => MathF.Max(eyeHeight, depth + PivotAbove),
            SwimDepthBand.Submerged => MathF.Max(depth - PivotBelow, PivotBelow),
            _ => eyeHeight,
        };

    /// <summary>
    /// How far out the camera may sit along its arm before it crosses the surface, or null when
    /// it does not cross. <paramref name="surfaceAt"/> gives the water level over a point, null
    /// where there is none.
    /// </summary>
    public static float? StopDistance(System.Numerics.Vector3 eye, System.Numerics.Vector3 direction,
        float reach, Func<System.Numerics.Vector3, float?> surfaceAt, int steps = 10)
    {
        if (reach <= 0f) return null;
        float? own = surfaceAt(eye);
        bool under = own is float level && eye.Z < level;
        // A looked-at point still closer to the water than the headroom keeps what it has.
        float room = own is float over ? MathF.Min(Headroom, MathF.Abs(eye.Z - over)) : Headroom;

        float previous = 0f;
        for (int i = 1; i <= steps; i++)
        {
            float distance = reach * i / steps;
            System.Numerics.Vector3 point = eye + direction * distance;
            if (surfaceAt(point) is float surface)
            {
                float limit = under ? surface - room : surface + room;
                if (under ? point.Z > limit : point.Z < limit)
                {
                    if (MathF.Abs(direction.Z) < 1e-5f) return previous;
                    return Math.Clamp((limit - eye.Z) / direction.Z, previous, distance);
                }
            }
            previous = distance;
        }
        return null;
    }
}
