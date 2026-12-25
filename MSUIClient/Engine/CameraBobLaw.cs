namespace MSUIClient.Engine;

/// <summary>1.12's head bob: the first-person view sways with the stride. Off unless asked for.</summary>
public sealed class CameraBob
{
    /// <summary>First person, measured on the zoom the player chose and not on a camera pushed in.</summary>
    public const float FirstPersonDistance = 1f / 6f;
    /// <summary>Two inches each way.</summary>
    public const float Amplitude = 2f / 36f;
    public const float Frequency = .8f;
    private const float ReferenceSpeed = 7.2f;

    private float _phase, _fade, _heldRight, _heldUp;

    /// <summary>The sway this frame, in yards along the camera's right and up.</summary>
    public (float Right, float Up) Offset { get; private set; }

    public static bool Active(bool enabled, float zoomDistance, bool moving, bool onFoot) =>
        enabled && onFoot && moving && zoomDistance <= FirstPersonDistance;

    public static float Rate(float speed) =>
        Frequency * Math.Clamp(speed / ReferenceSpeed, .5f, 1.5f);

    public void Reset()
    {
        _phase = _fade = _heldRight = _heldUp = 0f;
        Offset = default;
    }

    public void Advance(bool active, float speed, float dt)
    {
        if (active)
        {
            _phase = (_phase + MathF.Tau * Rate(speed) * dt) % MathF.Tau;
            _heldRight = Amplitude * MathF.Sin(_phase);
            _heldUp = Amplitude * MathF.Sin(2f * _phase);
            _fade = 1f;
            Offset = (_heldRight, _heldUp);
            return;
        }
        if (_fade <= 0f) return;

        // The stride ends where it was caught and settles along a half cosine.
        float seconds = MathF.Max(MathF.Abs(_heldRight), MathF.Abs(_heldUp)) / Amplitude / Frequency;
        _fade = seconds <= 0f ? 0f : MathF.Max(0f, _fade - dt / seconds);
        float left = .5f - .5f * MathF.Cos(MathF.PI * _fade);
        Offset = (_heldRight * left, _heldUp * left);
        if (_fade <= 0f) Reset();
    }
}
