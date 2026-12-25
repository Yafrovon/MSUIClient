using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>The login server's PIN pad. Only pad positions are held, and only until they are sent.</summary>
public sealed partial class GameLoop
{
    private readonly byte[] _pinPressed = new byte[PinLoginLaw.MaximumDigits];
    private int _pinCount;
    private IReadOnlyList<byte>? _pinShownGrid;

    private void ClearPinEntry()
    {
        Array.Clear(_pinPressed);
        _pinCount = 0;
        _pinShownGrid = null;
    }

    private void DrawPinEntry()
    {
        DrawScreenshotStatus();
        if (_net is null) return;
        IReadOnlyList<byte> grid = _net.PinGrid;
        if (grid.Count != 10) return;
        if (!ReferenceEquals(grid, _pinShownGrid)) { ClearPinEntry(); _pinShownGrid = grid; }

        Vector2 display = ImGui.GetIO().DisplaySize;
        float s = MathF.Max(display.Y / GlueCanvasH, .1f);
        var host = LoginUiLaw.Host(display);
        ImGui.SetNextWindowPos(host.Min, ImGuiCond.Always);
        ImGui.SetNextWindowSize(host.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        bool open = ImGui.Begin("##glue-pin", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize |
            ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse |
            ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoSavedSettings);
        ImGui.PopStyleVar();
        if (!open) { ImGui.End(); return; }
        ImDrawListPtr dl = ImGui.GetWindowDrawList();
        float saved = _skin?.Scale ?? 1f;
        if (_skin is not null) _skin.Scale = s;

        Vector2 size = new Vector2(300f, 330f) * s, origin = (display - size) * .5f;
        if (_skin is not null) _skin.DrawBackdrop(dl, origin, origin + size, WowSkin.Dialog);
        else dl.AddRectFilled(origin, origin + size, 0xEE000000);
        GlueText(dl, GlueString("ENTER_PIN_NUMBER", "Enter your PIN"), display.X * .5f,
            origin.Y + 20f * s, 16f * s, WowSkin.GlueGold, 1);
        GlueText(dl, new string('*', _pinCount), display.X * .5f, origin.Y + 48f * s, 18f * s,
            WowSkin.Normal, 1);

        bool Button(string caption, string id, float x, float y, float width, bool enabled)
        {
            ImGui.SetCursorScreenPos(origin + new Vector2(x, y) * s);
            ImGui.PushID(id);
            if (!enabled) ImGui.BeginDisabled();
            Vector2 box = new Vector2(width, 32f) * s;
            bool pressed = _skin?.GlueButton(caption, box, enabled) ?? ImGui.Button(caption, box);
            if (!enabled) ImGui.EndDisabled();
            ImGui.PopID();
            return enabled && pressed;
        }

        bool room = _pinCount < PinLoginLaw.MaximumDigits;
        // Three rows of three, then the last position alone in the middle.
        for (byte position = 0; position < 10; position++)
        {
            float x = position == 9 ? 110f : 25f + position % 3 * 85f;
            float y = 78f + position / 3 * 40f;
            if (Button(grid[position].ToString(), $"pin{position}", x, y, 80f, room)) PressPin(position);
        }
        if (Button("<", "pin-back", 195f, 198f, 80f, _pinCount > 0)) DropPin();
        for (byte digit = 0; digit < 10; digit++)
            if (ImGui.IsKeyPressed(ImGuiKey._0 + digit, false) || ImGui.IsKeyPressed(ImGuiKey.Keypad0 + digit, false))
                PressPin((byte)PositionShowing(grid, digit));
        if (ImGui.IsKeyPressed(ImGuiKey.Backspace, false)) DropPin();

        bool ready = PinLoginLaw.Acceptable(_pinCount);
        bool okay = Button(GlueString("OKAY", "Okay"), "pin-ok", 25f, 270f, 120f, ready) ||
            ready && (ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false));
        bool cancel = Button(GlueString("CANCEL", "Cancel"), "pin-cancel", 155f, 270f, 120f, true) ||
            ImGui.IsKeyPressed(ImGuiKey.Escape, false);
        if (okay)
        {
            _net.SubmitPin(_pinPressed.AsSpan(0, _pinCount));
            ClearPinEntry();
        }
        else if (cancel)
        {
            ClearPinEntry();
            LeaveConnecting();
        }
        if (_skin is not null) _skin.Scale = saved;
        ImGui.End();
    }

    private void PressPin(byte position)
    {
        if (_pinCount < _pinPressed.Length) _pinPressed[_pinCount++] = position;
    }

    private void DropPin()
    {
        if (_pinCount > 0) _pinPressed[--_pinCount] = 0;
    }

    private static int PositionShowing(IReadOnlyList<byte> grid, byte digit)
    {
        for (int i = 0; i < grid.Count; i++) if (grid[i] == digit) return i;
        return 0;
    }
}
