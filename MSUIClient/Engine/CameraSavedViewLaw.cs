namespace MSUIClient.Engine;

/// <summary>One of 1.12's five camera views. Yards, and degrees: pitch positive looking down, yaw
/// measured from behind the body.</summary>
public readonly record struct CameraSavedView(float Distance, float PitchDegrees, float YawDegrees);

/// <summary>The five camera views a player steps through, stores and restores.</summary>
public static class CameraSavedViewLaw
{
    public const int Count = 5;
    /// <summary>The view a new character starts on. View 0 is first person and cannot be stored over.</summary>
    public const int InitialView = 1;
    public const float DistancePerSecond = CameraZoomLaw.GlideSpeed, PitchDegreesPerSecond = 45f;
    public const float ShortestSeconds = .1f, LongestSeconds = 2f;
    private const int FieldsPerView = 3;

    private static readonly CameraSavedView[] Shipped =
    [
        new(0f, 0f, 0f), new(5.55f, 10f, 0f), new(5.55f, 20f, 0f),
        new(13.88f, 30f, 0f), new(13.88f, 10f, 0f),
    ];

    public static CameraSavedView Default(int view) => Shipped[Math.Clamp(view, 0, Count - 1)];

    /// <summary>Stored views are fifteen plain numbers; anything damaged reads as the shipped view.</summary>
    public static CameraSavedView Read(IReadOnlyList<float>? stored, int view)
    {
        CameraSavedView shipped = Default(view);
        if (view <= 0 || view >= Count || stored is null || stored.Count != Count * FieldsPerView)
            return shipped;
        int at = view * FieldsPerView;
        CameraSavedView read = new(stored[at], stored[at + 1], stored[at + 2]);
        return float.IsFinite(read.Distance) && float.IsFinite(read.PitchDegrees) &&
            float.IsFinite(read.YawDegrees) && read.Distance >= 0f ? read : shipped;
    }

    public static float[] Write(IReadOnlyList<float>? stored, int view, CameraSavedView value)
    {
        var all = new float[Count * FieldsPerView];
        for (int i = 0; i < Count; i++)
        {
            CameraSavedView row = i == view && i > 0 ? value : Read(stored, i);
            (all[i * FieldsPerView], all[i * FieldsPerView + 1], all[i * FieldsPerView + 2]) =
                (row.Distance, row.PitchDegrees, row.YawDegrees);
        }
        return all;
    }

    /// <summary>The neighbouring view, or null at either end of the row.</summary>
    public static int? Step(int current, bool forward)
    {
        int next = current + (forward ? 1 : -1);
        return next is >= 0 and < Count ? next : null;
    }

    /// <summary>Distance, pitch and yaw arrive together, at the pace of whichever has furthest to go.</summary>
    public static float Duration(float yards, float pitchDegrees, float yawDegrees, float yawDegreesPerSecond) =>
        Math.Clamp(MathF.Max(MathF.Abs(yards) / DistancePerSecond, MathF.Max(
                MathF.Abs(pitchDegrees) / PitchDegreesPerSecond,
                MathF.Abs(yawDegrees) / MathF.Max(1f, yawDegreesPerSecond))),
            ShortestSeconds, LongestSeconds);
}
