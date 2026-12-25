namespace MSUIClient.World.Units;

/// <summary>
/// How a model enters and leaves the world. Arrivals ramp up over two seconds from the moment the
/// server announced them (<see cref="CreatureRespawnFadeLaw"/>). Removals ease out over two
/// seconds as a picture only: the entity itself is gone at once.
/// </summary>
public static class ModelFadeLaw
{
    public const float DurationSeconds = CreatureRespawnFadeLaw.DurationSeconds;

    /// <summary>Below this a removal is not worth easing: the model was invisible already.</summary>
    public const float MinimumStartAlpha = 0.01f;

    /// <summary>Smoothstep down from the alpha the model had when it was removed.</summary>
    public static float TeardownAlpha(float elapsedSeconds, float startAlpha)
    {
        if (startAlpha < MinimumStartAlpha) return 0f;
        float t = Math.Clamp((1f - elapsedSeconds / DurationSeconds) * startAlpha, 0f, 1f);
        return (3f - 2f * t) * t * t;
    }

    /// <summary>
    /// An arrival's alpha. Zero <paramref name="arrivedMs"/> means "not announced by the server"
    /// (tools, previews) and an arrival from before the loading screen lifted was never seen
    /// arriving: both are simply there.
    /// </summary>
    public static float ArrivalAlpha(long nowMs, long arrivedMs, long worldShownMs)
        => arrivedMs == 0 || arrivedMs <= worldShownMs
            ? 1f : CreatureRespawnFadeLaw.Alpha((nowMs - arrivedMs) / 1000f);
}
