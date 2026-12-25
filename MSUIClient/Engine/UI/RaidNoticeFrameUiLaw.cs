using System.Numerics;

namespace MSUIClient.Engine.UI;

/// <summary>
/// RaidWarning.xml's two centre-screen MessageFrames: raid warnings directly under the error lines,
/// boss emotes under those. 512x40, GameFontNormalHuge, newest on top, engine default ten seconds and
/// a three second fade.
/// </summary>
public static class RaidNoticeFrameUiLaw
{
    public const float Width = 512f;
    public const float Height = 40f;
    public const float Gap = 10f;
    public const float LineHeight = 20f;
    public const int VisibleLines = 2;
    public const double HoldSeconds = 10;
    public const double FadeSeconds = 3;
    public const string Font = "GameFontNormalHuge";

    public static float WarningTop => UiErrorsFrameUiLaw.TopOffset + UiErrorsFrameUiLaw.Height + Gap;
    public static float BossEmoteTop => WarningTop + Height + Gap;

    /// <summary>Which of the two frames a chat line also shows in; null for every other kind.</summary>
    public static float? TopFor(ChatFrameLaw.MsgType type) => type switch
    {
        ChatFrameLaw.MsgType.RaidWarning => WarningTop,
        ChatFrameLaw.MsgType.RaidBossEmote => BossEmoteTop,
        _ => null,
    };

    public static Vector2 LineCenter(Vector2 displayPixels, float top, int row, float scale) =>
        new(displayPixels.X * .5f, (top + (row + .5f) * LineHeight) * scale);

    public static float Alpha(double age) => age < 0 || age >= HoldSeconds + FadeSeconds ? 0
        : age <= HoldSeconds ? 1 : (float)(1 - (age - HoldSeconds) / FadeSeconds);
}

public sealed class RaidNoticeFrameState
{
    public readonly record struct Line(string Text, uint Color, double Born);

    private readonly List<Line> _lines = [];

    /// <summary>Newest first.</summary>
    public IReadOnlyList<Line> Lines => _lines;

    public void Push(string text, uint color, double now)
    {
        if (string.IsNullOrEmpty(text)) return;
        _lines.Insert(0, new(text, color, now));
        if (_lines.Count > RaidNoticeFrameUiLaw.VisibleLines)
            _lines.RemoveRange(RaidNoticeFrameUiLaw.VisibleLines, _lines.Count - RaidNoticeFrameUiLaw.VisibleLines);
    }

    public void Purge(double now) => _lines.RemoveAll(line => RaidNoticeFrameUiLaw.Alpha(now - line.Born) <= 0);

    public void Clear() => _lines.Clear();
}
