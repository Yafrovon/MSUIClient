using System.Numerics;

namespace MSUIClient.Engine.UI;

/// <summary>TargetofTargetFrame's seats, in the 232x100 target frame's own pixels.</summary>
public static class TargetOfTargetUiLaw
{
    public const string Art = @"Interface\TargetingFrame\UI-TargetofTargetFrame";
    public static readonly Vector2 Size = new(93, 45);
    public static readonly Vector2 Origin = new(232 - 35 - 93, 100 + 10 - 45);
    public static readonly Vector2 PortraitMin = new(6, 6);
    public const float PortraitSize = 35;
    public static readonly Vector2 BackgroundMin = new(42, 17), BackgroundSize = new(46, 15);
    public static readonly Vector2 HealthMin = new(45, 15), PowerMin = new(45, 23), BarSize = new(46, 7);
    public static readonly Vector2 NameMin = new(42, 33);
    public static readonly Vector2 DeadCenter = new(61.5f, 21.5f);
    public static readonly Vector2 ArtUv0 = new(.015625f, 0), ArtUv1 = new(.7265625f, .703125f);

    /// <summary>Whose frame to draw, or 0: the option is on, the target lives, is not the driven body
    /// itself and has someone in its sights.</summary>
    public static ulong Shown(bool enabled, ulong body, ulong target, uint targetHealth, ulong? targetOfTarget) =>
        enabled && target != 0 && target != body && targetHealth > 0 ? targetOfTarget ?? 0 : 0;
}
