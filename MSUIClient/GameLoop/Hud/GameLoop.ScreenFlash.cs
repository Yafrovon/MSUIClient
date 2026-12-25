using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private const uint UnitFlagTaxiFlight = 0x0010_0000;
    private readonly ScreenFlashLaw _lowHealthFlash = new(), _controlLostFlash = new();
    private ulong _screenFlashBody;

    /// <summary>
    /// The red screen edges of the body being driven: hurt to a fifth, or feared, charmed or confused
    /// out of our hands. Under the HUD, and never in the Command View, which has no body of its own.
    /// </summary>
    private void DrawScreenFlash()
    {
        double now = NowSeconds();
        bool seen = _entities.TryGet(ControlledGuid, out WorldEntity body);
        if (!Settings.Controls.ScreenEdgeFlash || _freeView || !seen || _screenFlashBody != ControlledGuid)
        {
            _screenFlashBody = ControlledGuid;
            _lowHealthFlash.Clear();
            _controlLostFlash.Clear();
            return;
        }
        _lowHealthFlash.Set(ScreenFlashLaw.LowHealth(body.Fields.Health, body.Fields.MaxHealth, body.IsDead), now);
        _controlLostFlash.Set(VanillaSelfControlLocksMover && !body.IsDead &&
            (body.Fields.UnitFlags & UnitFlagTaxiFlight) == 0, now);
        DrawScreenGlow(ScreenFlashLaw.LowHealthArt, _lowHealthFlash.Alpha(now));
        DrawScreenGlow(ScreenFlashLaw.OutOfControlArt, _controlLostFlash.Alpha(now));
    }

    private void DrawScreenGlow(string path, float alpha)
    {
        uint art = alpha > 0 ? _gameplayArt?.AdditiveHandle(path) ?? 0 : 0;
        if (art == 0) return;
        ImGui.GetBackgroundDrawList().AddImage((nint)art, Vector2.Zero, ImGui.GetIO().DisplaySize,
            Vector2.Zero, Vector2.One, ImGui.ColorConvertFloat4ToU32(new Vector4(1, 1, 1, alpha)));
    }
}
