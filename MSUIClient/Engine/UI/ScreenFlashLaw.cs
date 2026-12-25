namespace MSUIClient.Engine.UI;

/// <summary>One full-screen glow: half a second in, half a second out, over and over while its
/// condition holds. When the condition ends the running pulse still fades away.</summary>
public sealed class ScreenFlashLaw
{
    public const string LowHealthArt = @"Interface\FullScreenTextures\LowHealth";
    public const string OutOfControlArt = @"Interface\FullScreenTextures\OutOfControl";
    public const float LowHealthFraction = .2f;
    public const double PulseSeconds = 1;

    private double _start = double.NaN, _end;

    /// <summary>Hurt to a fifth or less, and still alive.</summary>
    public static bool LowHealth(uint health, uint maxHealth, bool dead) =>
        !dead && health > 0 && maxHealth > 0 && health <= maxHealth * LowHealthFraction;

    public void Set(bool on, double now)
    {
        if (on)
        {
            if (double.IsNaN(_start) || now >= _end) _start = now;
            _end = double.PositiveInfinity;
        }
        else if (!double.IsNaN(_start) && double.IsPositiveInfinity(_end))
            _end = _start + Math.Ceiling((now - _start) / PulseSeconds) * PulseSeconds;
    }

    public void Clear() => _start = double.NaN;

    public float Alpha(double now)
    {
        if (double.IsNaN(_start) || now < _start || now >= _end) return 0;
        double phase = (now - _start) % PulseSeconds / PulseSeconds;
        return (float)(phase < .5 ? phase * 2 : 2 - phase * 2);
    }
}
