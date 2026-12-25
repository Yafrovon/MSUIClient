using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine.UI;

namespace MSUIClient;

/// <summary>The tip of the day under the login loading screen.</summary>
public sealed partial class GameLoop
{
    private IReadOnlyList<string>? _gameTips;
    private string? _gameTip;

    /// <summary>Entering the world from character select picks the next tip. Transfers and later
    /// covers raised during the same load keep it.</summary>
    /// <param name="save">False for an automatic login, which writes no settings of its own.</param>
    private void PickGameTip(uint characterLevel, bool save)
    {
        _gameTips ??= GameTipLaw.Read(_mpq?.ReadFile(GameTipLaw.MpqPath));
        (int? row, int next) = GameTipLaw.Take(Settings.NextGameTip, _gameTips.Count,
            Settings.ShowGameTips, characterLevel);
        _gameTip = row is { } shown ? _gameTips[shown] : null;
        if (row is null) return;
        Settings.NextGameTip = next;
        if (save) SettingsFile?.Save();
    }

    /// <summary>The loading curtain is drawn by GL; its one line of text goes on top through the
    /// gameplay font atlas. Bottom-justified above the bar.</summary>
    private void DrawGameTip()
    {
        if (_loadScreen is null || _gameTip is not { Length: > 0 } tip ||
            _realPortalHandoffPhase == RealPortalHandoffPhase.Transit) return;
        Vector2 display = ImGui.GetIO().DisplaySize;
        if (display.X <= 0 || display.Y <= 0) return;
        float alpha = _loadPhase == WorldLoadPhase.Fade ? Math.Clamp(_loadCurtainAlpha, 0f, 1f) : 1f;

        float height = GameTipLaw.FontHeight * display.Y;
        float wrap = GameTipLaw.WrapWidth * display.Y;
        float pitch = height + GameTipLaw.LineSpacing * display.Y;
        float space = GameText.MeasurePlain("a b", height, 1f) - GameText.MeasurePlain("ab", height, 1f);
        List<List<GameTipLaw.Word>> lines = GameTipLaw.Wrap(GameTipLaw.Words(tip), wrap, space,
            text => GameText.MeasurePlain(text, height, 1f));

        // Narrower than 4:3 the art is letterboxed, and the text moves up with it.
        float band = MathF.Max(0f, 1f - display.X / display.Y * .75f) * .5f * display.Y;
        float left = display.X * .5f - wrap * .5f;
        float top = display.Y * (1f - GameTipLaw.Bottom) - band - lines.Count * pitch;
        ImDrawListPtr draw = ImGui.GetForegroundDrawList();
        Vector2 shadow = display * GameTipLaw.ShadowOffset;
        for (int i = 0; i < lines.Count; i++)
        {
            float x = left;
            foreach (GameTipLaw.Word word in lines[i])
            {
                Vector2 at = new(x, top + i * pitch);
                float opacity = (GameTipLaw.BodyColor >> 24) / 255f * alpha;
                GameText.DrawPlain(draw, word.Text, at + shadow, height, 1f, Rgba(0, opacity));
                GameText.DrawPlain(draw, word.Text, at, height, 1f, Rgba(word.Color,
                    (word.Color >> 24) / 255f * alpha));
                x += GameText.MeasurePlain(word.Text, height, 1f) + space;
            }
        }

        static uint Rgba(uint argb, float opacity) => ImGui.ColorConvertFloat4ToU32(new Vector4(
            ((argb >> 16) & 0xff) / 255f, ((argb >> 8) & 0xff) / 255f, (argb & 0xff) / 255f, opacity));
    }
}
