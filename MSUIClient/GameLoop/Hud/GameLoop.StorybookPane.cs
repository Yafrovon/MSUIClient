using System.Globalization;
using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;

namespace MSUIClient;

/// <summary>
/// A small pane with the Storybook dials that stays up while you play. Ctrl-Alt-Shift-P shows and
/// hides it (rebindable, "Storybook Pane"); it remembers whether it was up and where it stood.
/// Escape leaves it alone. Every dial works while it is dragged, and a gold notch marks its default.
/// </summary>
public sealed partial class GameLoop
{
    private static readonly GameSettings.DisplaySettings StorybookDefault = new();
    private Vector2 _storybookPaneGrip;

    private void UpdateStorybookPaneInput(bool typing)
    {
        if (BindingPressedEdge(GameBinding.ToggleStorybookPane, typing) &&
            (_net is { IsInWorld: true } || CreatorInWorld || HudPreview))
            ShowStorybookPane(!Settings.Display.StorybookPane);
    }

    private void ShowStorybookPane(bool show)
    {
        Settings.Display.StorybookPane = show;
        SettingsFile?.Save();
    }

    private void DrawStorybookPane()
    {
        GameSettings.DisplaySettings d = Settings.Display;
        if (!d.StorybookPane || _gameplayArt is null) return;
        float s = GameplayUiScale();
        Vector2 display = ImGui.GetIO().DisplaySize / s;
        Vector2 origin = StorybookPaneLaw.Origin(display, new Vector2(d.StorybookPaneX, d.StorybookPaneY));
        Vector2 min = origin * s, max = min + StorybookPaneLaw.Size * s;
        ImGui.SetNextWindowPos(min, ImGuiCond.Always);
        ImGui.SetNextWindowSize(max - min, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        bool open = ImGui.Begin("##storybook-pane", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoNav |
            ImGuiWindowFlags.NoFocusOnAppearing);
        ImGui.PopStyleVar();
        if (!open) { ImGui.End(); return; }
        PassWheelToWorld();
        ImDrawListPtr dl = ImGui.GetWindowDrawList();
        // The frame's rails stand half outside its box.
        dl.PushClipRectFullScreen();
        if (StorybookHud) DrawStorybookFrame(dl, min, max, s);
        else
        {
            dl.AddRectFilled(min + new Vector2(3) * s, max - new Vector2(3) * s, 0xE0080808u, 3 * s);
            _skin?.DrawBackdrop(dl, min, max, WowSkin.Tooltip, Vector4.Zero, new Vector4(.8f, .8f, .8f, 1f));
        }

        float left = min.X + StorybookPaneLaw.Pad * s, right = max.X - StorybookPaneLaw.Pad * s;
        float y = min.Y + 7 * s;
        GameText.Draw(dl, "GameFontNormal", "Storybook", new Vector2(left, y), s);
        DragStorybookPane(display, origin, min, s);
        if (PaneArtButton(dl, "##book-close", @"Interface\Buttons\UI-Panel-MinimizeButton-Up",
                @"Interface\Buttons\UI-Panel-MinimizeButton-Down", new Vector2(max.X - 27 * s, min.Y - 1 * s), 27 * s))
            ShowStorybookPane(false);

        y = min.Y + StorybookPaneLaw.Title * s;
        PaneCheck(dl, "Painted world", new Vector2(left, y), s, d.Storybook, v => d.Storybook = v);
        if (d.Storybook)
            PaneCheck(dl, "HUD", new Vector2(left + 126 * s, y), s, d.StorybookHud, v => d.StorybookHud = v);
        y += StorybookPaneLaw.Checks * s;

        PaneSlider(dl, "Depth", d.StorybookWarp, StorybookDefault.StorybookWarp, 0f, 1f, .01f, "{0:0%}", left, right, ref y, s, v =>
        {
            d.StorybookWarp = v;
            _framedStorybookWarp = v; // judged from where you stand: the options page would reframe
        });
        PaneSlider(dl, "Small trees", d.StorybookTrees, StorybookDefault.StorybookTrees, 0f, 1f, .01f, "{0:0%}",
            left, right, ref y, s, v => d.StorybookTrees = v);
        PaneSlider(dl, "Pixel size", d.StorybookPixel, StorybookDefault.StorybookPixel, 0f, 6f, 1f, "{0:0;-0;Auto}",
            left, right, ref y, s, v => d.StorybookPixel = (int)v);
        PaneSlider(dl, "Brush marks", d.StorybookTexture, StorybookDefault.StorybookTexture, 0f, 1.5f, .01f, "{0:0%}",
            left, right, ref y, s, v => d.StorybookTexture = v);
        PaneSlider(dl, "Illustration", d.StorybookStrength, StorybookDefault.StorybookStrength, 0f, 1f, .01f, "{0:0%}",
            left, right, ref y, s, v => d.StorybookStrength = v);

        var button = new Vector2((StorybookPaneLaw.Width - StorybookPaneLaw.Pad * 2 - 6) / 2, 21);
        if (VanillaButton(dl, "##book-frame", "Reframe", new Vector2(left, y), button, s, d.Storybook))
            FrameStorybookView();
        // The whole look in one press, from any state. The camera stays: that is Reframe's.
        if (VanillaButton(dl, "##book-reset", "Default", new Vector2(right - button.X * s, y), button, s))
        {
            d.StorybookStyle = new();
            (d.Storybook, d.StorybookHud) = (true, StorybookDefault.StorybookHud);
            (d.StorybookWarp, d.StorybookTrees, d.StorybookPixel, d.StorybookTexture, d.StorybookStrength) =
                (StorybookDefault.StorybookWarp, StorybookDefault.StorybookTrees, StorybookDefault.StorybookPixel,
                 StorybookDefault.StorybookTexture, StorybookDefault.StorybookStrength);
            _framedStorybookWarp = d.StorybookWarp;
            KeepStorybookDials();
        }
        dl.PopClipRect();
        ImGui.End();
    }

    private void KeepStorybookDials()
    {
        ApplySettings(Settings);
        SettingsFile?.Save();
    }

    private void DragStorybookPane(Vector2 display, Vector2 origin, Vector2 min, float s)
    {
        ImGui.SetCursorScreenPos(min);
        ImGui.InvisibleButton("##book-drag", new Vector2(StorybookPaneLaw.Width - 28, StorybookPaneLaw.Title) * s);
        Vector2 pointer = ImGui.GetIO().MousePos / s;
        if (ImGui.IsItemActivated()) _storybookPaneGrip = pointer - origin;
        if (ImGui.IsItemActive())
        {
            Vector2 home = StorybookPaneLaw.Origin(display, Vector2.Zero);
            Vector2 moved = StorybookPaneLaw.Origin(display, pointer - _storybookPaneGrip - home) - home;
            (Settings.Display.StorybookPaneX, Settings.Display.StorybookPaneY) = (moved.X, moved.Y);
        }
        if (ImGui.IsItemDeactivated()) SettingsFile?.Save();
    }

    private bool PaneArtButton(ImDrawListPtr dl, string id, string up, string down, Vector2 at, float size)
    {
        ImGui.SetCursorScreenPos(at);
        bool clicked = ImGui.InvisibleButton(id, new Vector2(size));
        uint art = _gameplayArt!.Handle(ImGui.IsItemActive() ? down : up);
        if (art != 0) dl.AddImage((nint)art, at, at + new Vector2(size));
        return clicked;
    }

    private void PaneCheck(ImDrawListPtr dl, string caption, Vector2 at, float s, bool on, Action<bool> set)
    {
        float box = 26 * s;
        ImGui.SetCursorScreenPos(at);
        bool clicked = ImGui.InvisibleButton("##book-" + caption,
            new Vector2(box + 3 * s + GameText.MeasureWidth("GameFontHighlightSmall", caption, s), box));
        foreach (string? path in new[] { ImGui.IsItemActive() ? "Down" : "Up", on ? "Check" : null })
            if (path is not null && _gameplayArt!.Handle(@"Interface\Buttons\UI-CheckBox-" + path) is uint art and not 0)
                dl.AddImage((nint)art, at, at + new Vector2(box));
        GameText.Draw(dl, "GameFontHighlightSmall", caption, at + new Vector2(27, 8) * s, s);
        if (!clicked) return;
        set(!on);
        KeepStorybookDials();
    }

    private void PaneSlider(ImDrawListPtr dl, string caption, float value, float usual, float low, float high, float step,
        string format, float left, float right, ref float y, float s, Action<float> set)
    {
        // The knob art is mostly empty border: its middle travels, half a grip short of either end.
        float grip = StorybookPaneLaw.Grip * s, knob = StorybookPaneLaw.Knob * s;
        float start = left + grip * .5f, travel = right - left - grip, middle = y + 20 * s;
        bool live = Settings.Display.Storybook;
        ImGui.SetCursorScreenPos(new Vector2(left, middle - 9 * s));
        if (live)
        {
            ImGui.InvisibleButton("##book-" + caption, new Vector2(right - left, 18 * s));
            if (ImGui.IsItemActive())
            {
                float next = StorybookPaneLaw.Value(
                    (ImGui.GetIO().MousePos.X - start) / travel, low, high, step);
                if (next != value)
                {
                    set(value = next);
                    ApplySettings(Settings);
                }
            }
            if (ImGui.IsItemDeactivated()) SettingsFile?.Save();
        }
        GameText.Draw(dl, live ? "GameFontNormalSmall" : "GameFontDisableSmall", caption, new Vector2(left, y), s);
        GameText.DrawRightAligned(dl, live ? "GameFontHighlightSmall" : "GameFontDisableSmall",
            string.Format(CultureInfo.InvariantCulture, format, value), new Vector2(right, y), s);
        var half = new Vector2(0, 8.5f * s);
        _skin?.DrawBackdrop(dl, new Vector2(left, middle) - half, new Vector2(right, middle) + half, WowSkin.SliderTrack);
        float notch = MathF.Round(start + travel * StorybookPaneLaw.Along(usual, low, high)), wide = MathF.Max(1f, MathF.Round(s));
        dl.AddRectFilled(new Vector2(notch - wide, middle - 7 * s), new Vector2(notch + wide, middle + 7 * s),
            live ? UiGoldU32() : 0x60808080u);
        uint art = _gameplayArt!.Handle(@"Interface\Buttons\UI-SliderBar-Button-Horizontal");
        Vector2 at = new Vector2(start + travel * StorybookPaneLaw.Along(value, low, high), middle) - new Vector2(knob * .5f);
        if (art != 0)
            dl.AddImage((nint)art, at, at + new Vector2(knob), Vector2.Zero, Vector2.One, live ? 0xffffffffu : 0x60ffffffu);
        y += StorybookPaneLaw.Slider * s;
    }
}
