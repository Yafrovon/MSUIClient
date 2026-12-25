namespace MSUIClient.Engine;

/// <summary>
/// 1.12's "follow terrain": the view leans with the slope the body runs on, in four steps. Positive
/// looks up the hill. Off unless the player asks for it.
/// </summary>
public static class CameraSlopeLaw
{
    public const float ProbeSeconds = .1f;
    /// <summary>Where the ground is felt, ahead of and behind the feet, and how far above and below.</summary>
    public const float ProbeAhead = 10f / 3f, ProbeBehind = 5f / 18f, ProbeLift = 5f / 3f, ProbeDrop = 64f / 9f;
    public const float DegreesPerSecond = 7.5f, ShortestSeconds = 3f, LongestSeconds = 10f;

    private const float StepSlope = .09f;
    private const int Steps = 4;
    private const float StepDegrees = 5f;

    /// <summary>The lean for a rise over a run, in radians.</summary>
    public static float Lean(float rise, float run)
    {
        if (run <= 0f || !float.IsFinite(rise)) return 0f;
        float slope = rise / run;
        int step = Math.Min(Steps, (int)(MathF.Abs(slope) / StepSlope + 1e-4f));
        return MathF.Sign(slope) * step * StepDegrees * MathF.PI / 180f;
    }

    public static float Duration(float from, float to) => Math.Clamp(
        MathF.Abs(to - from) * 180f / MathF.PI / DegreesPerSecond, ShortestSeconds, LongestSeconds);
}

/// <summary>One value easing to another along a half cosine.</summary>
public sealed class CameraEase
{
    private float _from, _elapsed, _duration;

    public float Value { get; private set; }
    public float Target { get; private set; }
    public bool Moving => _elapsed < _duration;

    public void Set(float value)
    {
        Value = Target = value;
        _elapsed = _duration = 0f;
    }

    /// <summary>Head for a new target from where the value is now. The same target keeps its flight.</summary>
    public void Aim(float target, float seconds)
    {
        if (MathF.Abs(target - Target) < 1e-4f) return;
        _from = Value;
        Target = target;
        _elapsed = 0f;
        _duration = seconds;
    }

    public float Advance(float dt)
    {
        if (!Moving) return Value;
        _elapsed = MathF.Min(_duration, _elapsed + MathF.Max(0f, dt));
        Value = _elapsed >= _duration
            ? Target
            : _from + (Target - _from) * (.5f - .5f * MathF.Cos(MathF.PI * _elapsed / _duration));
        return Value;
    }
}
