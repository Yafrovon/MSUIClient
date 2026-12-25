using System.Numerics;
using System.Text.Json;
using MSUIClient;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using Msg = MSUIClient.Engine.UI.ChatFrameLaw.MsgType;

/// <summary>The player's own chat windows: what they may do, what each shows and what is kept.</summary>
internal static class ChatWindowClinicalChecks
{
    public static void Run()
    {
        Shipped();
        Lifecycle();
        Contents();
        Kept();
        TabsAndMenu();
        Wiring();
    }

    private static string Order(ChatWindowBook book) =>
        string.Join(' ', book.Open.Select(window => (window.Docked ? "" : "~") + window.Slot));

    private static void Shipped()
    {
        var book = new ChatWindowBook();
        Check(Order(book) == "0 1" && book.Save() is null && book.Open.All(window => window.ShowsChannel("Trade - City")),
            "the chat no longer starts as General and Combat Log with every channel");
        Check(Enum.GetValues<Msg>().All(type => ChatFrameLaw.VisibleInTab(type, 0) !=
                  (type is Msg.Money or Msg.CombatXpGain or Msg.CombatFactionChange || CombatLogLaw.Owns(type))),
            "General shows something else than before");
        Check(ChatWindowBook.TabMiddle(33, 200, 2) == 33, "two tabs changed their width");
    }

    private static void Lifecycle()
    {
        var book = new ChatWindowBook();
        Check(!book.Close(0) && !book.Undock(0, default), "General was closed or undocked");
        Check(book.Create("  Trade  ") is { Slot: 2, Name: "Trade", Docked: true } && Order(book) == "0 1 2",
            "a new window is not docked last under its name");
        Check(book.Undock(2, new(5, 6)) && !book.Undock(2, default) && book.Get(2)!.Position == new Vector2(5, 6) &&
              Order(book) == "0 1 ~2" && book.Dock(2, 0) && !book.Dock(2) && Order(book) == "0 2 1",
            "a window did not dock behind the tab it was dropped on");
        Check(book.Close(1) && !book.Close(1) && Order(book) == "0 2" && book.Create("") is { Slot: 3 },
            "the Combat Log's place was given away while others were free");
        while (book.Create("") is not null) { }
        Check(book.Full && book.Open.Count == 7 && book.Get(1) is not null, "1.12 has seven chat windows");
        Check(ChatWindowBook.CleanName(new string('x', 40)).Length == 31, "a window name is longer than 1.12's 31");
    }

    private static void Contents()
    {
        var book = new ChatWindowBook();
        ChatWindow window = book.Create("")!;
        bool Shows(Msg type, string channel = "") =>
            ChatFrameLaw.VisibleInTab(type, window.Slot) && window.ShowsChannel(channel);
        Check(Shows(Msg.Say) && Shows(Msg.Officer) && Shows(Msg.WhisperInform) && Shows(Msg.RaidWarning) &&
              !Shows(Msg.System) && !Shows(Msg.Loot) && !Shows(Msg.CombatSelfHits) && !Shows(Msg.Channel, "Trade - City"),
            "a new window listens to other groups than 1.12's");

        Check(!window.ChannelsTicked(true), "a window without channels shows them ticked");
        window.ToggleChannel("Trade - Stormwind City", true);
        Check(window.ShowsChannel("Trade - Ironforge") && !window.ShowsChannel("General - Elwynn Forest") &&
              window.ShowsChannel("") && window.ChannelsTicked(true), "one ticked channel is not the only one shown");
        Check(window.ToggleAllChannels(true) && !window.ShowsChannel("Trade") && window.ToggleAllChannels(true) &&
              window.ShowsChannel("Trade") && window.ShowsChannel("Joined later"), "the row for all channels");

        ChatWindow general = book.Get(0)!;
        general.ToggleChannel("Trade - Stormwind City", true);
        Check(!general.ShowsChannel("trade") && general.ShowsChannel("World") && general.ChannelsTicked(true),
            "hiding one channel in General hid others");
        Check(!general.ToggleAllChannels(true), "General's channels cannot be switched off");
        general.ToggleChannel("World", false);
        Check(general.ShowsChannel("World") && !general.ShowsChannel("General"),
            "ticking one channel brought all of them back");

        var history = new ChatHistory(ChatWindowBook.Slots, 128);
        void Say(string text, Msg type, string channel = "") => history.Add(text, type, (kind, slot) =>
            book.Get(slot) is { } open && ChatFrameLaw.VisibleInTab(kind, slot) && open.ShowsChannel(channel));
        window.ToggleChannel("Trade", false);   // from all channels off: Trade alone
        Say("wts", Msg.Channel, "Trade - City");
        Say("hi", Msg.Say);
        Say("lfg", Msg.Channel, "World");
        Check(history.Texts(2).SequenceEqual(["wts", "hi"]) && history.Texts(0).SequenceEqual(["hi", "lfg"]) &&
              history.Count(3) == 0, "a channel line went to a window that does not list it, or to a closed one");
        history.Clear(2);
        Check(history.Count(2) == 0 && history.Count(0) == 2, "a closed window kept its lines, or took others with it");
    }

    private static void Kept()
    {
        var book = new ChatWindowBook();
        ChatWindow raid = book.Create("Raid")!;
        raid.ToggleChannel("World", true);
        book.Create("");
        book.Undock(3, new(200, 300));
        book.Dock(3, 0);
        book.Undock(2, new(40, 50));
        book.Close(1);
        var types = new Dictionary<int, HashSet<Msg>> { [2] = [Msg.Raid, Msg.Channel, Msg.CombatSelfHits] };
        var saved = new ChatCharacterSettings { Windows = book.Save() };
        saved.CaptureLook(types, new Dictionary<Msg, uint>(), 14);
        var loaded = JsonSerializer.Deserialize<ChatCharacterSettings>(JsonSerializer.Serialize(saved))!;
        var back = new ChatWindowBook();
        back.Load(loaded.Windows);
        var typesBack = new Dictionary<int, HashSet<Msg>>();
        loaded.RestoreLook(typesBack, new(), ChatWindowBook.Slots, [14]);
        Check(Order(back) == "0 3 ~2" && back.Get(2) is { Name: "Raid", ListedChannelsOnly: true } kept &&
              kept.Position == new Vector2(40, 50) && kept.ShowsChannel("world") && !kept.ShowsChannel("Trade") &&
              typesBack[2].SetEquals(types[2]) && !typesBack.ContainsKey(3), "the windows did not survive the settings file");
        back.Load(null);
        Check(Order(back) == "0 1", "another character inherited the windows");
        back.Load([new() { Slot = 9 }, new() { Slot = 2, X = float.NaN, Channels = null!, Name = null! },
            new() { Slot = 2 }, new() { Slot = 0, Docked = false }]);
        Check(Order(back) == "0 2" && back.Get(2)!.Position == default, "a damaged settings file broke the windows");
    }

    private static void TabsAndMenu()
    {
        float middle = ChatWindowBook.TabMiddle(60, 7 * 92, 7);
        Check(MathF.Abs((middle + ChatFrameLaw.TabCap * 2) * 7 - ChatFrameLaw.FrameWidth) < .01f,
            "seven tabs do not fit the frame");
        Check(ChatWindowBook.FitLabel("Combat Log", 100, text => text.Length * 6) == "Combat Log" &&
              ChatWindowBook.FitLabel("Combat Log", 36, text => text.Length * 6) == "Comb..", "tab label fitting");

        string Kinds(bool main, bool docked, bool full) => string.Join(' ', ChatTabMenuUiLaw.RootFor(main, docked, full)
            .TakeWhile(row => row.Kind != ChatTabMenuRowKind.Submenu).Select(row => row.Kind.ToString().Replace("Window", "")));
        Check(Kinds(true, true, false) == "Lock Rename New" && Kinds(false, true, false) == "Lock Rename New Close Undock" &&
              Kinds(false, false, true) == "Rename Close Dock", "a window's menu offers the wrong rows");
        Check(ChatTabMenuUiLaw.RootFor(true, true, false).Count(row => row.Nested != ChatTabMenuLevel.None) ==
              ChatTabMenuUiLaw.Root.Count(row => row.Nested != ChatTabMenuLevel.None), "a filter row went missing");
    }

    private static void Wiring()
    {
        string Source(params string[] path) => SourceText.Read(
            Path.Combine([ClientConfig.FindRepoRoot(), "MSUIClient", "GameLoop", .. path]));
        string chat = Source("Panels", "GameLoop.Chat.cs");
        Check(chat.Contains("ChatTypeVisible(kind, slot) && window.ShowsChannel(channel)", StringComparison.Ordinal) &&
              chat.Contains("AddChatMessage(line, type, packet.Channel)", StringComparison.Ordinal) &&
              chat.Contains("DrawFloatingChatWindows(dl, logicalDisplay, s)", StringComparison.Ordinal) &&
              chat.Contains("RunChatWindowRow(row.Kind, _chatTabMenuTab)", StringComparison.Ordinal),
            "the chat does not route lines by window or draw the undocked ones");
        string settings = Source("Panels", "GameLoop.ChatSettings.cs");
        Check(settings.Contains("LoadChatWindows(own.Windows)", StringComparison.Ordinal) &&
              settings.Contains("own.Windows = _chatWindows.Save()", StringComparison.Ordinal) &&
              Source("Hud", "GameLoop.PartyFrames.cs").Contains("ApplyChatNamePopupEffect(effect)", StringComparison.Ordinal) &&
              Source("Panels", "GameLoop.Confirms.cs").Contains("DrawChatNamePopup();", StringComparison.Ordinal),
            "the windows are not kept, or cannot be named");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException("chat windows: " + message);
    }
}
