using System.Numerics;
using MSUIClient;
using MSUIClient.Engine.UI;

internal static class UiErrorsFrameClinicalChecks
{
    public static void Run()
    {
        Check(UiErrorsFrameUiLaw.Width == 512 && UiErrorsFrameUiLaw.Height == 60 &&
              UiErrorsFrameUiLaw.TopOffset == 122 && UiErrorsFrameUiLaw.VisibleLines == 3 &&
              UiErrorsFrameUiLaw.HoldSeconds == 5 && UiErrorsFrameUiLaw.FadeSeconds == 3 &&
              UiErrorsFrameUiLaw.Font == "ErrorFont" &&
              UiErrorsFrameUiLaw.InfoColor == new Vector4(1, 1, 0, 1) &&
              UiErrorsFrameUiLaw.ErrorColor == new Vector4(1, .1f, .1f, 1),
            "UIErrorsFrame authored MessageFrame contract drift");
        UiErrorsFrameUiLaw.ScreenRect frame = UiErrorsFrameUiLaw.FrameRect(
            new Vector2(1920, 1080), 1);
        Check(frame.Min == new Vector2(704, 122) && frame.Size == new Vector2(512, 60) &&
              UiErrorsFrameUiLaw.LineCenter(0) == new Vector2(256, 10) &&
              UiErrorsFrameUiLaw.LineCenter(2) == new Vector2(256, 50) &&
              UiErrorsFrameUiLaw.Alpha(0) == 1 && UiErrorsFrameUiLaw.Alpha(5) == 1 &&
              MathF.Abs(UiErrorsFrameUiLaw.Alpha(6.5) - .5f) < .0001f &&
              UiErrorsFrameUiLaw.Alpha(8) == 0 &&
              GameTextLaw.FadeWith(0xff000000, 0x4000ffff) == 0x40000000 &&
              GameTextLaw.FadeWith(0x80000000, 0xffffffff) == 0x80000000,
            "UIErrorsFrame seat/line/five-hold-three-fade law drift");

        var state = new UiErrorsFrameState();
        state.Push("old", UiMessageKind.Error, 0);
        state.Push("middle", UiMessageKind.Info, 1);
        state.Push("new", UiMessageKind.Error, 2);
        state.Push("newest", UiMessageKind.Info, 3);
        IReadOnlyList<UiErrorsFrameState.VisibleMessage> visible = state.Visible(4);
        Check(visible.Count == 3 && visible[0].Text == "newest" &&
              visible[1].Text == "new" && visible[2].Text == "middle" &&
              visible[0].Kind == UiMessageKind.Info,
            "UIErrorsFrame newest-on-top three-line cap drift");
        Check(state.Visible(9).Count == 2 && state.Visible(11).Count == 0,
            "UIErrorsFrame independent expiry/purge drift");

        Check(RaidNoticeFrameUiLaw.WarningTop == 192 && RaidNoticeFrameUiLaw.BossEmoteTop == 242 &&
              RaidNoticeFrameUiLaw.TopFor(ChatFrameLaw.MsgType.RaidWarning) == 192 &&
              RaidNoticeFrameUiLaw.TopFor(ChatFrameLaw.MsgType.RaidBossEmote) == 242 &&
              RaidNoticeFrameUiLaw.TopFor(ChatFrameLaw.MsgType.Raid) is null &&
              RaidNoticeFrameUiLaw.Alpha(10) == 1 && RaidNoticeFrameUiLaw.Alpha(13) == 0,
            "RaidWarningFrame/RaidBossEmoteFrame seat or ten-hold-three-fade drift");
        var notices = new RaidNoticeFrameState();
        notices.Push("a", 1, 0); notices.Push("b", 2, 1); notices.Push("c", 3, 2);
        Check(notices.Lines.Count == 2 && notices.Lines[0].Text == "c" && notices.Lines[1].Text == "b",
            "raid notice frames show the two newest lines, newest on top");
        notices.Purge(14.5);
        Check(notices.Lines.Count == 1, "a raid notice outlives its fade");
        Check(GroupUiLaw.CommandResultLines(new(0, "", 0)).Length == 0 &&
              GroupUiLaw.CommandResultLines(new(0, "Bob", 0)).Length == 1,
            "converting to a raid must not print an invite line without a name");

        string root = ClientConfig.FindRepoRoot();
        string renderer = SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop", "Dev",
            "GameLoop.UiErrorsParity.cs"));
        string route = SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop", "Panels",
            "GameLoop.Loot.cs"));
        string network = SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop", "Scene",
            "GameLoop.Net.cs"));
        string spell = SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop", "Dev",
            "GameLoop.DevTools.SpellErrors.cs"));
        string quest = SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop", "Panels",
            "GameLoop.Quest.cs"));
        // Own item progress is announced from ADD_ITEM, once a frame (QuestItemProgressLaw).
        string questNotices = SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop", "Panels",
            "GameLoop.QuestChatLines.cs"));
        string inventory = SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop", "Panels",
            "GameLoop.Inventory.cs"));
        Check(renderer.Contains("UiErrorsFrameUiLaw.FrameRect", StringComparison.Ordinal) &&
              renderer.Contains("ImGui.GetForegroundDrawList()", StringComparison.Ordinal) &&
              renderer.Contains("UiErrorsFrameUiLaw.LineCenter", StringComparison.Ordinal) &&
              renderer.Contains("UiErrorsFrameUiLaw.Font", StringComparison.Ordinal) &&
              !renderer.Contains("new Vector2(512", StringComparison.Ordinal) &&
              route.Contains("_uiErrors.Push(text, UiMessageKind.Error", StringComparison.Ordinal) &&
              route.Contains("_uiErrors.Push(text, UiMessageKind.Info", StringComparison.Ordinal) &&
              route.Contains("LootPackets.ParseFishingVerdict(body, escaped)", StringComparison.Ordinal) &&
              route.Contains("ShowUiInfo(text)", StringComparison.Ordinal) &&
              network.Contains("case Op.SMSG_FISH_NOT_HOOKED", StringComparison.Ordinal) &&
              network.Contains("case Op.SMSG_FISH_ESCAPED", StringComparison.Ordinal) &&
              spell.Contains("ShowUiError(text, SpellRefusalKey(", StringComparison.Ordinal) &&
              !spell.Contains("PushCenterText(text", StringComparison.Ordinal) &&
              quest.Contains("ShowQuestNotice(owner, QuestKillProgressText(value))", StringComparison.Ordinal) &&
              questNotices.Contains("ShowQuestNotice(LocalPlayerGuid, $\"{label}: {current}/{objective.ItemCount}\")",
                  StringComparison.Ordinal) &&
              inventory.Contains("ObserveOwnQuestItemProgress();", StringComparison.Ordinal) &&
              quest.Contains("\"Objective Complete.\"", StringComparison.Ordinal),
            "live UI error/info producers bypass the MessageFrame state/law");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
