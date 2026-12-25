using ImGuiNET;
using System.Numerics;
using MSUIClient.Engine.UI;

namespace MSUIClient;

// The big centre-screen copies of raid warnings and boss emotes (RaidWarning.lua, ChatFrame.lua:1456).
public sealed partial class GameLoop
{
    private readonly RaidNoticeFrameState _raidWarnings = new();
    private readonly RaidNoticeFrameState _raidBossEmotes = new();

    /// <summary>A raid warning shows its bare text; a boss emote the whole line the chat shows.</summary>
    private void PushRaidNotice(ChatFrameLaw.MsgType type, string message, string chatLine)
    {
        if (type == ChatFrameLaw.MsgType.RaidWarning)
            _raidWarnings.Push(message, ChatFrameLaw.Color(type), NowSeconds());
        else if (type == ChatFrameLaw.MsgType.RaidBossEmote)
            _raidBossEmotes.Push(chatLine, ChatFrameLaw.Color(type), NowSeconds());
    }

    private void ResetRaidNotices()
    {
        _raidWarnings.Clear();
        _raidBossEmotes.Clear();
    }

    private void DrawRaidNotices()
    {
        DrawRaidNoticeFrame(_raidWarnings, RaidNoticeFrameUiLaw.WarningTop);
        DrawRaidNoticeFrame(_raidBossEmotes, RaidNoticeFrameUiLaw.BossEmoteTop);
    }

    private void DrawRaidNoticeFrame(RaidNoticeFrameState state, float top)
    {
        double now = NowSeconds();
        state.Purge(now);
        if (state.Lines.Count == 0) return;
        float scale = GameplayUiScale();
        ImDrawListPtr draw = ImGui.GetForegroundDrawList(); // HIGH strata, like UIErrorsFrame
        for (int row = 0; row < state.Lines.Count; row++)
        {
            RaidNoticeFrameState.Line line = state.Lines[row];
            uint alpha = (uint)MathF.Round(255f * RaidNoticeFrameUiLaw.Alpha(now - line.Born));
            GameText.DrawCentered(draw, RaidNoticeFrameUiLaw.Font, line.Text,
                RaidNoticeFrameUiLaw.LineCenter(ImGui.GetIO().DisplaySize, top, row, scale), scale,
                (line.Color & 0x00ff_ffffu) | (alpha << 24));
        }
    }
}
