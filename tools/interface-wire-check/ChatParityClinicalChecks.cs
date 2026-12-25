using System.Text.RegularExpressions;
using MSUIClient;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using Msg = MSUIClient.Engine.UI.ChatFrameLaw.MsgType;

/// <summary>The chat window, its verbs, channels and system lines against the 1.12 client.</summary>
internal static class ChatParityClinicalChecks
{
    public static void Run()
    {
        TypedLines();
        AwayAndRefusals();
        VerbsAndNames();
        ChannelNumbers();
        Notices();
        SettingsAndGlyphs();
        Wiring();
    }

    private static void TypedLines()
    {
        Check(ChatInputLaw.SendType("/SHOUT") == Msg.Yell && ChatInputLaw.SendType("/gu") == Msg.Guild &&
              ChatInputLaw.SendType("/osay") == Msg.Officer && ChatInputLaw.SendType("/w") is null &&
              ChatInputLaw.IsWhisperCommand("/send"), "chat type aliases");
        Check(ChatInputLaw.AfterSend(Msg.Say, Msg.Party) == Msg.Party &&
              ChatInputLaw.AfterSend(Msg.Party, Msg.Yell) == Msg.Party &&
              ChatInputLaw.AfterSend(Msg.Party, Msg.Whisper) == Msg.Party &&
              ChatInputLaw.OnOpen(Msg.Party, true, false, false) == Msg.Party &&
              ChatInputLaw.OnOpen(Msg.Party, false, false, false) == Msg.Say &&
              ChatInputLaw.OnOpen(Msg.Raid, true, false, true) == Msg.Say &&
              ChatInputLaw.OnOpen(Msg.Guild, false, false, true) == Msg.Guild,
            "the last chat type must stay, and fall back to Say without its group");

        var history = new ChatInputHistory();
        for (int i = 0; i < 40; i++) history.Add($"line {i}");
        Check(history.Count == 32 && history.Older() == "line 39" && history.Older() == "line 38" &&
              history.Newer() == "line 39" && history.Newer() == "", "recalled lines");
        Check(ChatInputLaw.HistoryText("again", Msg.Party) == "/p again" &&
              ChatInputLaw.HistoryText("/y hey", Msg.Party) == "/y hey" &&
              ChatInputLaw.HistoryText(".gm on", Msg.Party) == ".gm on", "history text keeps its type");

        // A line whose sender is unknown waits, and a batch comes out in arrival order.
        var pending = new PendingChatLines();
        var written = new List<string>();
        bool named = false;
        for (int i = 1; i <= 3; i++)
        {
            int line = i;
            pending.PostOrHold(force =>
            {
                if (!named && !force) return false;
                written.Add($"{line}{(named ? "" : "?")}");
                return true;
            }, now: 100);
        }
        pending.Flush(101);
        Check(written.Count == 0 && pending.Count == 3, "an unnamed line was written early");
        named = true;
        pending.Flush(102);
        Check(written.SequenceEqual(["1", "2", "3"]) && pending.Count == 0, "held lines lost their order");
        named = false;
        pending.PostOrHold(force => { if (force) written.Add("late"); return force; }, now: 200);
        pending.Flush(200 + PendingChatLines.HoldSeconds);
        Check(written[^1] == "late", "a line whose name never comes was lost");

        Check(ChatFrameLaw.HoldScroll(5, 2) == 7 && ChatFrameLaw.HoldScroll(0, 2) == 0,
            "a scrolled view must hold its place and the bottom must follow");
        Check(ChatFrameLaw.IgnoredSender(true, Msg.Whisper, 7, 3) ==
                  ChatFrameLaw.IgnoredSenderAction.Continue &&
              ChatFrameLaw.IgnoredSender(true, Msg.Say, uint.MaxValue, 3) ==
                  ChatFrameLaw.IgnoredSenderAction.Drop &&
              ChatFrameLaw.IgnoredSender(true, Msg.Say, 7, 1) == ChatFrameLaw.IgnoredSenderAction.Drop,
            "a game master was silenced by the ignore list");
    }

    private static void AwayAndRefusals()
    {
        var alone = new ChatSendLaw.Sender(false, false, false, false, false);
        var party = alone with { InGroup = true };
        var raid = party with { InRaid = true };
        Check(ChatSendLaw.Refusal(Msg.Party, alone) == "ERR_NOT_IN_GROUP" &&
              ChatSendLaw.Refusal(Msg.Raid, party) == "ERR_NOT_IN_RAID" &&
              ChatSendLaw.Refusal(Msg.RaidWarning, raid) == "ERR_NOT_LEADER" &&
              ChatSendLaw.Refusal(Msg.RaidWarning, raid with { Assistant = true }) is null &&
              ChatSendLaw.Refusal(Msg.Say, alone with { Dead = true }) == "ERR_CHAT_WHILE_DEAD" &&
              ChatSendLaw.Refusal(Msg.Party, party with { Dead = true }) is null &&
              ChatSendLaw.Refusal(Msg.Say, alone) is null, "chat refusals");
        Check(ChatSendLaw.OutgoingType(Msg.Raid, raid with { Leader = true }) == Msg.RaidLeader &&
              (uint)Msg.RaidLeader == 0x57 && (uint)Msg.BattlegroundLeader == 0x5D &&
              ChatSendLaw.OutgoingType(Msg.Raid, raid) == Msg.Raid, "the raid leader's own type");
        Check(ChatInputLaw.IsServerCommand(".gps") && ChatInputLaw.IsServerCommand("!help") &&
              !ChatInputLaw.IsServerCommand("...") && !ChatInputLaw.IsServerCommand("hi"),
            "server commands must pass untouched");
        Check(ChatSendLaw.ExpandTokens("kill %t, %N! 50%", "Onyxia", "nobody") ==
                  "kill Onyxia, Onyxia! 50%" &&
              ChatSendLaw.ExpandTokens("%t", null, "nobody") == "nobody", "%t and %n");
        Check(ChatSendLaw.Slur("so this is a sit", 1f, () => 0.5f, "%s ...hic!") == "sho thish ish a sit" &&
              ChatSendLaw.Slur("so", 1f, () => 0f, "%s ...hic!") == "sho ...hic!" &&
              ChatSendLaw.Slur("so |cffffffff|Hitem:1|h[so so]|h|r", 1f, () => 0.5f, "%s") ==
                  "sho |cffffffff|Hitem:1|h[so so]|h|r" &&
              ChatSendLaw.Slur("so", 0f, () => 0f, "%s ...hic!") == "so", "drunk speech");

        Check(ChatAwayLaw.Afk(false, "", "Away") == new ChatAwayLaw.Outcome("Away", "MARKED_AFK_MESSAGE") &&
              ChatAwayLaw.Afk(true, "", "Away") == new ChatAwayLaw.Outcome("", "CLEARED_AFK") &&
              ChatAwayLaw.Dnd(false, "raid", "Busy") == new ChatAwayLaw.Outcome("raid", "MARKED_DND") &&
              ChatAwayLaw.Dnd(true, "", "Busy") == new ChatAwayLaw.Outcome("", "CLEARED_DND") &&
              ChatAwayLaw.ClearsAfk(true, false, true) && !ChatAwayLaw.ClearsAfk(true, true, true) &&
              !ChatAwayLaw.ClearsAfk(false, false, true), "AFK and DND answers");
        // The server toggles on an empty body, so walking must not send the clear twice.
        var away = new ChatAwayState();
        away.Observe(ChatAwayLaw.AfkFlag, 1);
        away.ExpectAfk(false, 1);
        away.Observe(ChatAwayLaw.AfkFlag, 1.1);
        Check(!away.IsAfk, "the AFK clear would be sent again before the server answered");
        away.Observe(0, 1.2);
        Check(!away.IsAfk, "AFK after the server cleared it");
    }

    private static void VerbsAndNames()
    {
        Check(ClientSlashCommandLaw.Resolve("/TAR") == ClientSlashCommand.Target &&
              ClientSlashCommandLaw.Resolve("/a") == ClientSlashCommand.Assist &&
              ClientSlashCommandLaw.Resolve("/gleader") == ClientSlashCommand.GuildLeader &&
              ClientSlashCommandLaw.Resolve("/dance") is null, "slash verb table");
        foreach (string alias in ClientSlashCommandLaw.Aliases.Keys)
            Check(EmoteCommandLaw.Resolve(alias) is null && ChatInputLaw.SendType(alias) is null &&
                  !ChatInputLaw.IsWhisperCommand(alias), $"{alias} has two meanings");

        UnitNameSearchLaw.Candidate[] units =
        [
            new(1, "Ragged Wolf", 25f), new(2, "Ragnaros", 900f), new(3, "Rag", 400f),
            new(4, "Bob", 9f), new(5, "Bobby", 1f), new(6, "Ragnaros", 100f),
            new(7, "Zed", UnitNameSearchLaw.UnseenDistance),
        ];
        Check(UnitNameSearchLaw.Resolve("ragnaros", units) == 6 && UnitNameSearchLaw.Resolve("Rag", units) == 3 &&
              UnitNameSearchLaw.Resolve("bob", units) == 4 && UnitNameSearchLaw.Resolve("Bobb", units) == 5 &&
              UnitNameSearchLaw.Resolve("Ragn", units) == 6 && UnitNameSearchLaw.Resolve("zed", units) == 7 &&
              UnitNameSearchLaw.Resolve("xyz", units) == 0 && UnitNameSearchLaw.MissKey("xyz") == "ERR_UNIT_NOT_FOUND",
            "a name must find its unit: whole name, then longest beginning, then nearest");
    }

    private static void ChannelNumbers()
    {
        var book = new ChannelSlotBook();
        ZoneChannelWant[] city = [new(1, "General - Stormwind", true), new(2, "Trade - City", true),
            new(22, "LocalDefense - Stormwind", true)];
        ZoneChannelWant[] forest = [new(1, "General - Elwynn", true), new(2, "Trade - City", false),
            new(22, "LocalDefense - Elwynn", true)];
        Check(book.Walk(city).Select(edit => (edit.Join, edit.Name)).SequenceEqual(
                  city.Select(want => (true, want.Name))), "first zone walk");
        foreach (ZoneChannelWant want in city) Check(!book.Confirm(want.Name), "a first join is a join");
        Check(!book.Confirm("raidchat") && book.Names[3] == "raidchat", "custom channel after the zone channels");

        List<ChannelWireEdit> border = book.Walk(forest);
        Check(border.Count(edit => edit.Join) == 2 && border.Count(edit => !edit.Join) == 3 &&
              book.Names.SequenceEqual(["General - Elwynn", null, "LocalDefense - Elwynn", "raidchat"]),
            "a border moved a channel to another number");
        Check(book.Leave("General - Stormwind") is null && book.Leave("Trade - City") == "2. Trade - City" &&
              book.Confirm("General - Elwynn") && !book.Confirm("General - Elwynn"),
            "a border must print one change line, and a suspended channel its leave");
        Check(!book.Confirm("World") && book.Names[4] == "World", "a suspended number was given away");
        book.Walk(city);
        Check(book.Names[1] == "Trade - City" && !book.Confirm("Trade - City"), "Trade lost its number");
        Check(book.DropRow(2) == "Trade - City" && book.Leave("Trade - City") == "2. Trade - City" &&
              !book.HasRow(2) && book.RowOf("raidchat") == 0, "a left zone channel must free its number");

        var catalog = LoadChannels();
        if (catalog is not null)
        {
            List<ZoneChannelWant> away = Wanted(catalog, false, [], [], true);
            Check(away.Any(want => want.Name.Contains("Elwynn", StringComparison.Ordinal)) &&
                  away.Any(want => !want.Eligible), "the shipped rows give no zone or no suspended channel");
            uint first = away[0].RowId;
            Check(!Wanted(catalog, false, [first], [], true).Any(want => want.RowId == first),
                "a left zone channel came back");
            foreach (ChatChannelsCatalog.Row row in catalog.Rows.Where(row => row.IsGuildRecruitment))
                Check(Wanted(catalog, true, [], [], false).Any(want => want.RowId == row.Id && want.Eligible) &&
                      !Wanted(catalog, true, [], [], true).Any(want => want.RowId == row.Id) &&
                      !Wanted(catalog, false, [], [], false).Any(want => want.RowId == row.Id),
                    "guild recruitment is for the guildless in a capital");
        }

        List<string> list = ChatChannelLaw.FormatList("1. World", 0,
            [("Ann", 1), ("Bob", 2), ("Cid", 4), ("Dan", 0)]);
        Check(list.SequenceEqual(["[1. World] *Ann, @Bob, Cid, Dan"]) &&
              ChatChannelLaw.FormatList("1. World", 2, [("Cid", 4), ("Dan", 0)])[0].EndsWith("Cid, #Dan") &&
              ChatChannelLaw.FormatList("World", 0, Enumerable.Range(0, 60)
                  .Select(i => ($"Member{i}", (byte)0)).ToArray()) is { Count: > 1 } many &&
              many.All(line => line.Length <= 256), "/chatlist names");
        Check(ChatChannelLaw.FormatOwn(["General", null, "World"]) == "[1. General] [3. World]", "own channels");
        Check(ChatChannelLaw.ModeChangeLines(0, 2).Single().Key == "CHAT_SET_MODERATOR_NOTICE" &&
              ChatChannelLaw.ModeChangeLines(4, 0).Single().Key == "CHAT_UNSET_VOICE_NOTICE" &&
              !ChatChannelLaw.ModeChangeLines(1, 0).Any(), "moderator and voice notices");
    }

    private static List<ZoneChannelWant> Wanted(ChatChannelsCatalog catalog, bool city, uint[] left,
        uint[] joined, bool guilded) =>
        ZoneChannelLaw.Wanted(catalog, "Elwynn Forest", city, "City", left, joined, guilded, _ => false);

    private static ChatChannelsCatalog? LoadChannels()
    {
        string data = Path.Combine(ClientConfig.FindRepoRoot(), "GameData", "Data");
        if (!Directory.Exists(data)) return null;
        using var mpq = new MpqMount(data);
        ChatChannelsCatalog? catalog = ChatChannelsCatalog.Load(mpq);
        Check(catalog is { Rows.Count: > 0 }, "ChatChannels.dbc did not load");
        return catalog;
    }

    private static void Notices()
    {
        string Key(string key, string fallback) => fallback.Length > 0 ? fallback : key;
        Check(ChatNoticeLaw.Printf("%2$s of %1$s, %d:%02d 100%%", "a", "b", 7, 5) is { } text &&
              text.StartsWith("b of a", StringComparison.Ordinal) && text.EndsWith("100%", StringComparison.Ordinal) &&
              ChatNoticeLaw.Printf("%d:%02d", 7, 5) == "7:05", "GlobalStrings formats");
        byte Rank(int standing) => ReputationRank(standing);
        List<string> gain = ChatNoticeLaw.Reputation(
            [new("Stormwind", 2990, 3010, true), new("Darnassus", 10, 15, true),
                new("Ironforge", 2999, 3001, true), new("Hidden", 0, 5000, false)], Rank, false, Key);
        Check(gain.Count == 3 && gain[0].Contains("20") && gain[1].Contains("Stormwind") &&
              gain[2].Contains("Ironforge"), "reputation lines: amount once, rank for each");
        Check(ChatNoticeLaw.Reputation([new("Stormwind", 100, 75, true)], Rank, false, Key)
                  .Single().Contains("25"), "reputation loss");

        string Named(string key, string _) => key + ":%s";
        Check(ChatNoticeLaw.Learned(0, "Fireball", "Rank 2", Named) == "ERR_LEARN_SPELL_S:Fireball (Rank 2)" &&
              ChatNoticeLaw.Learned(0x10, "Rend", "", Named) == "ERR_LEARN_ABILITY_S:Rend" &&
              ChatNoticeLaw.Learned(0x30, "Copper Chain Belt", "x", Named) == "ERR_LEARN_RECIPE_S:Copper Chain Belt" &&
              ChatNoticeLaw.Learned(0x80, "Hidden", "", Named) is null &&
              ChatNoticeLaw.Unlearned(0, 0, "Rend", Named) == "ERR_SPELL_UNLEARNED_S:Rend" &&
              ChatNoticeLaw.Unlearned(0, 1, "Rend", Named) is null, "learned spell lines");

        List<string> who = ChatNoticeLaw.Who([new("Ann", "", 12, "Human", "Mage", "Elwynn Forest"),
            new("Bob", "Steel", 60, "Dwarf", "Priest", "Ironforge")], 2, Key);
        Check(who.Count == 3 && who[0].Contains("[Ann]") && who[0].Contains("Elwynn Forest") &&
              who[1].Contains("<Steel>") && who[2].StartsWith("2 "), "/who answers in chat");
        MSUIClient.Net.SocialPackets.WhoRequest war = MSUIClient.Net.SocialPackets.ParseWhoFilter(
            "c-war z-storm", name => name == "storm" ? [1519u, 1637u] : []);
        Check(war.ClassMask == ((1u << 1) | (1u << 9)) && war.Zones.SequenceEqual([1519u, 1637u]),
            "/who tags must match part of a name");

        var deaths = new PartyDeathEdges();
        Check(!deaths.Observe(1, true, true) && !deaths.Observe(1, true, false) &&
              deaths.Observe(1, true, true) && !deaths.Observe(1, true, true) &&
              !deaths.Observe(2, false, true), "a groupmate's death is one line");
        var ready = new ReadyCheckTally();
        Check(ready.Finish(0) is null, "no ready check, no result");
        ready.Start([(1, "Ann"), (2, "Bob")], 10);
        ready.Answer(1);
        Check(ready.Finish(39) is null && ready.Finish(40)!.SequenceEqual(["Bob"]) && !ready.Running,
            "the silent member must be named after thirty seconds");
        ready.Start([(1, "Ann")], 50);
        ready.Answer(1);
        Check(ready.Finish(51) is { Count: 0 }, "everyone ready ends the check early");
    }

    private static byte ReputationRank(int standing) => (byte)(standing < 0 ? 3 : standing < 3000 ? 3 : 4);

    private static void SettingsAndGlyphs()
    {
        var tabs = new Dictionary<int, HashSet<Msg>> { [0] = [Msg.Say, Msg.Money] };
        var colors = new Dictionary<Msg, uint> { [Msg.Say] = 0xff112233u };
        var saved = new ChatCharacterSettings();
        saved.CaptureLook(tabs, colors, 18);
        ChatCharacterSettings loaded = System.Text.Json.JsonSerializer.Deserialize<ChatCharacterSettings>(
            System.Text.Json.JsonSerializer.Serialize(saved))!;
        var tabsBack = new Dictionary<int, HashSet<Msg>> { [1] = [] };
        var colorsBack = new Dictionary<Msg, uint>();
        Check(loaded.RestoreLook(tabsBack, colorsBack, 2, [12, 14, 18]) == 18 && tabsBack.Count == 1 &&
              tabsBack[0].SetEquals(tabs[0]) && colorsBack[Msg.Say] == 0xff112233u, "saved chat look");
        Check(new ChatCharacterSettings().RestoreLook(tabsBack, colorsBack, 2, [12, 14, 18]) == 14 &&
              tabsBack.Count == 0 && colorsBack.Count == 0, "another character inherited the look");

        ushort[] ranges = ChatGlyphLaw.ChatRanges(GameTextLaw.GlyphRanges);
        Check(ranges[^1] == 0 && ranges.Take(ranges.Length - 1).All(value => value != 0) &&
              ranges.Length % 2 == 1 && ranges[^3] == 0x0400 && !GameTextLaw.GlyphRanges.Contains((ushort)0x0400),
            "chat face glyph ranges");
        byte[] cyrillic = Ttf(0x0410, 0x044F), latin = Ttf(0x0020, 0x007E);
        Check(ChatGlyphLaw.HasGlyph(cyrillic, 0x0430) && !ChatGlyphLaw.HasGlyph(latin, 0x0430) &&
              ChatGlyphLaw.Lender(cyrillic, "f", _ => cyrillic) is null &&
              ChatGlyphLaw.Lender(latin, "f", path => path.EndsWith("arial.ttf") ? cyrillic : null) ==
                  Path.Combine("f", "arial.ttf") &&
              ChatGlyphLaw.Lender(latin, "f", _ => null) is null, "the Cyrillic lender");
    }

    /// <summary>A TTF with nothing but a one-segment format 4 character map.</summary>
    private static byte[] Ttf(ushort first, ushort last)
    {
        var data = new List<byte>();
        void U16(int value) { data.Add((byte)(value >> 8)); data.Add((byte)value); }
        void U32(int value) { U16(value >> 16); U16(value & 0xffff); }
        U32(0x00010000); U16(1); U16(0); U16(0); U16(0);
        U32(0x636D6170); U32(0); U32(28); U32(44);
        U16(0); U16(1); U16(3); U16(1); U32(12);
        U16(4); U16(32); U16(0); U16(4); U16(4); U16(1); U16(0);
        U16(last); U16(0xffff); U16(0); U16(first); U16(0xffff); U16(1); U16(1); U16(0); U16(0);
        return data.ToArray();
    }

    private static void Wiring()
    {
        string root = Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient", "GameLoop");
        string Read(params string[] parts) => SourceText.Read(Path.Combine([root, .. parts]));
        string guild = Read("Panels", "GameLoop.Guild.cs");
        string roster = Regex.Match(guild, @"private void ApplyGuildRoster\(.*?\n    }", RegexOptions.Singleline).Value;
        Check(roster.Length > 0 && !roster.Contains("_guildOpen", StringComparison.Ordinal) &&
              Regex.Matches(guild, @"MakesRosterStale\(").Count == Regex.Matches(guild, @"_guildOpen && GuildFramePacketLaw\.\w*MakesRosterStale\(").Count,
            "a guild roster opened the window by itself");
        string net = Read("Scene", "GameLoop.Net.cs"), control = Read("Scene", "GameLoop.Control.cs");
        Check(net.Contains("UpdateChatRuntime();", StringComparison.Ordinal) &&
              net.Contains("_pendingChat.Flush(NowSeconds());", StringComparison.Ordinal) &&
              net.Contains("PostSpellLearned(learned, LocalPlayerGuid);", StringComparison.Ordinal) &&
              control.Contains("PostSpellLearned(learned, source);", StringComparison.Ordinal),
            "chat runtime or learned-spell routing");
        string confirms = Read("Panels", "GameLoop.Confirms.cs");
        Check(confirms.Contains("if (BeginLedReadyCheck()) return;", StringComparison.Ordinal) &&
              confirms.Contains("_readyCheck.Answer(wire.Guid);", StringComparison.Ordinal),
            "the leader was asked by his own ready check");
        string chat = Read("Panels", "GameLoop.Chat.cs");
        Check(chat.Contains("SubmitTypedChatLine(_chatInput);", StringComparison.Ordinal) &&
              chat.Contains("ClientSlashCommandLaw.Resolve(command)", StringComparison.Ordinal) &&
              !chat.Contains("Player-{", StringComparison.Ordinal) &&
              chat.Contains("SaveChatLook();", StringComparison.Ordinal), "chat window wiring");
        string input = Read("Panels", "GameLoop.ChatInput.cs");
        Check(Regex.Matches(input, @"if \(!CanAuthorControlledGameplay\) return;").Count == 2 &&
              input.Contains("TryGetInteractionBodyPose(out WorldBodyPose body)", StringComparison.Ordinal),
            "/target and /assist must act for the driven body");
        Check(Read("Panels", "GameLoop.Reputation.cs").Contains("PostReputationChanges(owner, before, updates);",
            StringComparison.Ordinal), "reputation lines are not posted");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException("chat parity: " + message);
    }
}
