using System.Numerics;
using System.Text;
using ImGuiNET;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;

namespace MSUIClient;

/// <summary>
/// The player's own chat windows (FloatingChatFrame): made, named, undocked, moved, docked and
/// closed from the tab menu or by dragging a tab. Without any the chat is General and Combat Log.
/// </summary>
public sealed partial class GameLoop
{
    private struct ChatReveal { public float Value, Target, Hover; }

    private readonly ChatWindowBook _chatWindows = new();
    // By slot; the dock fades as one, under slot 0.
    private readonly ChatReveal[] _chatReveals = new ChatReveal[ChatWindowBook.Slots];
    private readonly int[] _chatScrolls = new int[ChatWindowBook.Slots];
    private int _chatScroll
    {
        get => _chatScrolls[_chatSelectedTab];
        set => _chatScrolls[_chatSelectedTab] = value;
    }

    private readonly List<(int Slot, float X)> _chatDockTabs = [];
    private int _chatDragSlot;                        // 0 = no tab held; General's never moves
    private bool _chatDragging;
    private Vector2 _chatDragGrab;

    private int _chatNamingSlot = -1;                 // -1 = the name is for a new window
    private readonly byte[] _chatNameInput = new byte[ChatWindowBook.MostLetters * 4 + 1];
    private bool _chatNameFocusRequested;
    private string ChatNamePrompt => InventoryGlobalString("NAME_CHAT_WINDOW", "Name of the window:");

    private string ChatWindowName(ChatWindow window) => window.Name.Length > 0 ? window.Name : window.Slot switch
    {
        0 => InventoryGlobalString("GENERAL", "General"),
        1 => InventoryGlobalString("COMBAT_LOG", "Combat Log"),
        _ => ChatNoticeLaw.Printf(InventoryGlobalString("CHAT_NAME_TEMPLATE", "Chat %d"), window.Slot + 1),
    };

    private void LoadChatWindows(List<ChatWindowSettings>? saved)
    {
        _chatWindows.Load(saved);
        for (int slot = 2; slot < ChatWindowBook.Slots; slot++) _chat.Clear(slot);
        Array.Clear(_chatScrolls);
        _chatDragSlot = 0;
        KeepChatSelectionDocked();
        CloseChatTabMenu();
    }

    private void KeepChatSelectionDocked()
    {
        if (_chatWindows.Get(_chatSelectedTab) is not { Docked: true }) _chatSelectedTab = 0;
    }

    private void SelectChatTab(int slot)
    {
        if (_chatSelectedTab != slot) _chatScrolls[slot] = 0;
        _chatSelectedTab = slot;
    }

    // ── The tab menu's window rows ──────────────────────────────────────────────────────────

    private IReadOnlyList<ChatTabMenuRow> ChatTabMenuRows(ChatTabMenuLevel level) => level switch
    {
        ChatTabMenuLevel.Root => ChatTabMenuUiLaw.RootFor(
            _chatTabMenuTab == 0, _chatWindows.Get(_chatTabMenuTab)?.Docked != false, _chatWindows.Full),
        ChatTabMenuLevel.JoinedChannels => _chatChannels.OfType<string>().Select(name => new ChatTabMenuRow(
            ChatChannelLaw.DisplayName(_chatChannels, name), ChatTabMenuRowKind.Channel, Channel: name)).ToArray(),
        ChatTabMenuLevel.Channels when _chatChannels.All(name => name is null) =>
            ChatTabMenuUiLaw.Channels.Select(row => row.Nested == ChatTabMenuLevel.JoinedChannels
                ? row with { Nested = ChatTabMenuLevel.None } : row).ToArray(),
        _ => ChatTabMenuUiLaw.Rows(level),
    };

    private bool ChatTypeTicked(ChatFrameLaw.MsgType type, int slot) => type == ChatFrameLaw.MsgType.Channel
        ? _chatWindows.Get(slot)?.ChannelsTicked(ChatTypeVisible(type, slot)) == true
        : ChatTypeVisible(type, slot);

    private bool ChatChannelTicked(string channel, int slot) =>
        ChatTypeTicked(ChatFrameLaw.MsgType.Channel, slot) && _chatWindows.Get(slot)?.ShowsChannel(channel) == true;

    private void ToggleAllChatChannels(int slot)
    {
        if (_chatWindows.Get(slot) is not { } window) return;
        ShowChatChannelType(slot, window.ToggleAllChannels(ChatTypeVisible(ChatFrameLaw.MsgType.Channel, slot)));
        SaveChatLook();
    }

    private void ToggleChatChannel(string channel, int slot)
    {
        if (_chatWindows.Get(slot) is not { } window) return;
        window.ToggleChannel(channel, ChatTypeVisible(ChatFrameLaw.MsgType.Channel, slot));
        ShowChatChannelType(slot, true);
        SaveChatLook();
    }

    private void ShowChatChannelType(int slot, bool shown)
    {
        if (ChatTypeVisible(ChatFrameLaw.MsgType.Channel, slot) == shown) return;
        HashSet<ChatFrameLaw.MsgType> types = EnsureVisibilitySeeded(slot);
        if (shown) types.Add(ChatFrameLaw.MsgType.Channel);
        else types.Remove(ChatFrameLaw.MsgType.Channel);
    }

    private void RunChatWindowRow(ChatTabMenuRowKind kind, int slot)
    {
        switch (kind)
        {
            case ChatTabMenuRowKind.NewWindow: AskChatWindowName(-1); return;
            case ChatTabMenuRowKind.RenameWindow: AskChatWindowName(slot); return;
            case ChatTabMenuRowKind.CloseWindow:
                if (!_chatWindows.Close(slot)) return;
                _chatVisibilityOverrides.Remove(slot);
                _chat.Clear(slot);
                break;
            case ChatTabMenuRowKind.UndockWindow:
                Vector2 display = ImGui.GetIO().DisplaySize / GameplayUiScale();
                _chatWindows.Undock(slot, (display - ChatFrameLaw.FrameRect.Size) * .5f);
                break;
            case ChatTabMenuRowKind.DockWindow:
                if (_chatWindows.Dock(slot)) SelectChatTab(slot);
                break;
        }
        KeepChatSelectionDocked();
        SaveChatLook();
    }

    private void OpenNewChatWindow(string name)
    {
        if (_chatWindows.Create(name) is not { } window) return;
        _chatVisibilityOverrides[window.Slot] =
            Enum.GetValues<ChatFrameLaw.MsgType>().Where(ChatWindowBook.NewWindowShows).ToHashSet();
        _chat.Clear(window.Slot);
        SelectChatTab(window.Slot);
        SaveChatLook();
    }

    // ── The name popup ──────────────────────────────────────────────────────────────────────

    private void AskChatWindowName(int slot)
    {
        ExecuteStaticPopupPlan(StaticPopupCoordinatorLaw.HideByType(_staticPopupSlots, ChatWindowBook.NamePopupType));
        _chatNamingSlot = slot;
        ExecuteStaticPopupPlan(StaticPopupCoordinatorLaw.Show(_staticPopupSlots, ChatWindowBook.NamePopup,
            playerDeadOrGhost: false));
    }

    private void ApplyChatNamePopupEffect(StaticPopupCoordinatorLaw.Effect effect)
    {
        switch (effect.Kind)
        {
            case StaticPopupCoordinatorLaw.EffectKind.ClearEditBox:
                Array.Clear(_chatNameInput); break;
            case StaticPopupCoordinatorLaw.EffectKind.OnShow:
                _chatNameFocusRequested = true; break;
            case StaticPopupCoordinatorLaw.EffectKind.Accept:
            case StaticPopupCoordinatorLaw.EffectKind.EditBoxEnter:
                string name = ReadBuffer(_chatNameInput);
                if (_chatNamingSlot < 0) OpenNewChatWindow(name);
                else if (_chatWindows.Get(_chatNamingSlot) is { } window)
                {
                    window.Name = ChatWindowBook.CleanName(name);
                    SaveChatLook();
                }
                break;
            case StaticPopupCoordinatorLaw.EffectKind.OnHide:
                Array.Clear(_chatNameInput);
                _chatNameFocusRequested = false;
                if (_chatEditOpen) _chatEditJustOpened = true;
                break;
        }
    }

    private void DrawChatNamePopup()
    {
        if (ConfirmPopupUiLaw.Visible(_staticPopupSlots, ChatWindowBook.NamePopupType) is not { } visible ||
            _skin is null) return;
        float s = GameplayUiScale(), line = GameText.LinePitch("GameFontHighlight", 1);
        var layout = StaticPopupCoordinatorLaw.NarrowEditLayout(line);
        Vector2 origin = StaticPopupOrigin(visible.Slot, layout.Width, s), size = layout.Size * s;
        ImGui.SetNextWindowPos(origin, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.SetNextWindowBgAlpha(0);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        bool begun = ImGui.Begin($"##chat-name-{visible.Slot}", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoNav);
        ImGui.PopStyleVar(2);
        if (!begun) { ImGui.End(); return; }
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        draw.PushClipRectFullScreen();
        _skin.DrawBackdrop(draw, origin, origin + size, WowSkin.Dialog);
        GameText.DrawCentered(draw, "GameFontHighlight", ChatNamePrompt,
            origin + layout.Text.Center * s, s);
        Vector2 editMin = origin + layout.EditBox.Min * s;
        DrawStaticPopupEditBoxBorder(draw, editMin, s);
        if (_chatNameFocusRequested) { ImGui.SetKeyboardFocusHere(); _chatNameFocusRequested = false; }
        bool entered = VanillaBareInputText("##chat-name-edit", _chatNameInput,
            editMin + StaticPopupCoordinatorLaw.EditTextOffset * s, new Vector2(layout.EditBox.Width, line),
            Vector2.Zero, s, ImGuiInputTextFlags.EnterReturnsTrue);
        bool accepted = DrawPartyInviteButton(draw, "##chat-name-accept", InventoryGlobalString("ACCEPT", "Accept"),
            origin + layout.Button1.Min * s, s, false, default);
        bool cancelled = DrawPartyInviteButton(draw, "##chat-name-cancel", InventoryGlobalString("CANCEL", "Cancel"),
            origin + layout.Button2.Min * s, s, false, default);
        draw.PopClipRect();
        ImGui.End();
        if (entered)
        {
            ExecuteStaticPopupPlan(StaticPopupCoordinatorLaw.EditBoxEnter(_staticPopupSlots, visible.Slot));
            ExecuteStaticPopupPlan(StaticPopupCoordinatorLaw.HideByType(_staticPopupSlots, ChatWindowBook.NamePopupType));
        }
        else if (accepted || cancelled)
            ExecuteStaticPopupPlan(StaticPopupCoordinatorLaw.Click(_staticPopupSlots, visible.Slot, accepted ? 1 : 2));
    }

    // ── Undocked windows and dragging ───────────────────────────────────────────────────────

    /// <summary>Takes the press on a tab that can be dragged, so the camera does not turn with it.</summary>
    private void CatchChatTab(int slot, ChatFrameLaw.LogicalRect tab, float s)
    {
        if (slot == 0) return;
        ImGui.SetNextWindowPos(tab.Min * s, ImGuiCond.Always);
        ImGui.SetNextWindowSize(tab.Size * s, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        bool begun = ImGui.Begin($"##chat-tab-{slot}", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoNav |
            ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus);
        ImGui.PopStyleVar(2);
        if (begun)
        {
            ImGui.InvisibleButton("##drag", tab.Size * s);
            if (ImGui.IsItemActivated())
            {
                _chatDragSlot = slot;
                _chatDragging = false;
                _chatDragGrab = ImGui.GetIO().MousePos / s - (tab.Min - new Vector2(0, ChatFrameLaw.TabTop));
            }
        }
        ImGui.End();
    }

    /// <summary>Moves the window whose tab is held. A docked one leaves the dock, and one let go
    /// over the dock's tabs joins it behind the tab under the cursor.</summary>
    private void UpdateChatTabDrag(Vector2 dock, Vector2 display, float s)
    {
        if (_chatWindows.Get(_chatDragSlot) is not { Slot: > 0 } window) { _chatDragSlot = 0; return; }
        Vector2 mouse = ImGui.GetIO().MousePos / s;
        _chatDragging |= ImGui.IsMouseDragging(ImGuiMouseButton.Left);
        if (_chatDragging)
        {
            _chatWindows.Undock(window.Slot, default);
            window.Position = ChatFrameLaw.ClampFrameOrigin(mouse - _chatDragGrab, display);
            KeepChatSelectionDocked();
        }
        if (ImGui.IsMouseDown(ImGuiMouseButton.Left)) return;
        _chatDragSlot = 0;
        if (!_chatDragging) return;
        _chatDragging = false;
        Vector2 at = mouse - dock - new Vector2(0, ChatFrameLaw.TabTop);
        if (at.X >= 0 && at.X < ChatFrameLaw.FrameWidth && at.Y >= 0 && at.Y < ChatFrameLaw.TabHeight &&
            _chatWindows.Dock(window.Slot, _chatDockTabs.LastOrDefault(tab => tab.X <= at.X).Slot))
            SelectChatTab(window.Slot);
        SaveChatLook();
    }

    private void DrawFloatingChatWindows(ImDrawListPtr dl, Vector2 display, float s)
    {
        foreach (ChatWindow window in _chatWindows.Open)
        {
            if (window.Docked) continue;
            int slot = window.Slot;
            Vector2 root = ChatFrameLaw.ClampFrameOrigin(window.Position, display);
            ref ChatReveal reveal = ref _chatReveals[slot];
            StepChatReveal(ref reveal, root, s, hold: _chatDragSlot == slot);
            DrawChatChrome(dl, root, s, reveal.Value);
            DrawChatMessages(dl, root, s, slot);
            DrawChatScrollButton(dl, root + ChatFrameLaw.ScrollUpButtonRect.Min, "ScrollUp",
                () => _chatScrolls[slot]++);
            DrawChatScrollButton(dl, root + ChatFrameLaw.ScrollDownButtonRect.Min, "ScrollDown",
                () => _chatScrolls[slot] = Math.Max(0, _chatScrolls[slot] - 1));
            DrawChatScrollButton(dl, root + ChatFrameLaw.ScrollEndButtonRect.Min, "ScrollEnd",
                () => _chatScrolls[slot] = 0);
            if (reveal.Value <= .001f) continue;
            string label = ChatWindowName(window);
            DrawChatTab(dl, root, 0, GameText.MeasureWidth(ChatFrameLaw.TabFont, label, s) / s + 5f, label,
                slot, ChatFrameLaw.TabSelectedAlpha, reveal.Value, s);
        }
    }
}
