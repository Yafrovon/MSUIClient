namespace MSUIClient.Formats;

/// <summary>
/// How the 1.12 client finds the two keys around a time in a Light band.
///
/// The keys are a CYCLE IN FILE ORDER, not a sorted list: 27 colour rows and 8 scalar rows ship
/// out of order (720, 1440, 0 half-minutes, for one). Each key is paired with the next, the last
/// with the first; a pair whose second time is not later runs across midnight. The first pair
/// that brackets the time wins. For a sorted row this is the ordinary wrap-around walk.
/// </summary>
public static class LightKeyLaw
{
    private const float Day = 24f;

    /// <summary>The bracketing pair and how far along it the time is. Hours in, 0..24.</summary>
    public static (int From, int To, float Fraction) Segment(ReadOnlySpan<float> hours, float time)
    {
        int n = hours.Length;
        if (n <= 1) return (0, 0, 0f);
        time %= Day;
        if (time < 0f) time += Day;

        for (int i = 0; i < n; i++)
        {
            int next = (i + 1) % n;
            float a = hours[i], b = hours[next], t = time;
            if (b > a)
            {
                if (t < a || t > b) continue;
            }
            else
            {
                if (t < a && t > b) continue;
                b += Day;
                if (t < a) t += Day;
            }
            return (i, next, (t - a) / (b - a));
        }
        return (n - 1, n - 1, 0f);
    }
}
