namespace MSUIClient.Engine;

/// <summary>The wheel zoom of the ordinary body camera, and its lens.</summary>
public static class CameraZoomLaw
{
    /// <summary>The wheel reaches first person on a body. The free view and Creator Mode keep a boom.</summary>
    public const float NearestOnBody = 0f;
    public const float NearestOnRig = 1.5f;

    /// <summary>1.12's zoom travel, yards a second.</summary>
    public const float GlideSpeed = 8.33f;

    /// <summary>One frame of the glide from the live zoom toward the one the wheel asked for.</summary>
    public static float Glide(float live, float target, float speed, float dt)
    {
        float step = MathF.Max(0f, speed * dt);
        return MathF.Abs(target - live) <= step ? target : live + MathF.Sign(target - live) * step;
    }

    /// <summary>
    /// The vertical angle 1.12.1 derives from the window's shape: a quarter turn measured across
    /// the diagonal. 54.0 degrees at 4:3, 47.7 at 16:10, 44.1 at 16:9, 35.0 at 21:9.
    /// </summary>
    public static float VanillaVerticalDegrees(float aspectRatio)
    {
        float aspect = float.IsFinite(aspectRatio) && aspectRatio > 0f ? aspectRatio : 4f / 3f;
        return 90f / MathF.Sqrt(aspect * aspect + 1f);
    }
}
