using System.Text.RegularExpressions;
using MSUIClient;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using Roll = MSUIClient.Engine.UI.LootRollChatLaw.Event;
using Type = MSUIClient.Engine.UI.ChatFrameLaw.MsgType;

/// <summary>
/// 1.12's chat options on the installed tables: the word and spam filters, guild member alert,
/// detailed loot rolls, auto clear AFK and attack on assist, each at the original's default.
/// </summary>
internal static class ChatOptionsClinicalChecks
{
    public static void Run()
    {
        using var mpq = new MpqMount(Path.Combine(ClientConfig.FindRepoRoot(), "GameData", "Data"));
        Defaults();
        Filters(mpq);
        GuildAlert();
        LootRolls(mpq);
        SessionLines();
        Check(!ChatAwayLaw.ClearsAfk(true, false, acted: false) && ChatAwayLaw.ClearsAfk(true, false, acted: true),
            "auto clear AFK does not decide");
        Wiring();
    }

    private static void Defaults()
    {
        var c = new GameSettings.ControlSettings();
        Check(c.ProfanityFilter && c.SpamFilter && !c.GuildMemberAlert && c.DetailedLootRolls && c.AutoClearAfk &&
              !c.AttackOnAssist, "a chat option does not start at 1.12's default");
    }

    private static void Filters(MpqMount mpq)
    {
        ChatFilterCatalog lists = ChatFilterCatalog.Load(mpq);
        var filter = new ChatFilter(lists);
        Check(lists.Profanity.Count > 2000 && filter.ProfanityCount == lists.Profanity.Count &&
              lists.Spam.Count == 28 && filter.SpamCount == 28,
            $"filter rows lost: {filter.ProfanityCount}/{lists.Profanity.Count}, {filter.SpamCount}/{lists.Spam.Count}");

        const string plain = "hello there friend, how are you doing today in the Barrens?";
        Check(filter.Mask(plain) == plain && !filter.IsSpam(plain), "an ordinary line was changed");
        // One made-up list: the symbols run on from word to word and from line to line.
        var own = new ChatFilter(new ChatFilterCatalog([@"\<bad\>", "wo+rse"], [@"gold\s*\.\s*com"]));
        Check(own.Mask("a Bad, badly wooorse") == "a !@#, badly $%^&*!@" && own.Mask("bad") == "#$%",
            "the mask does not run on or misses a word edge");
        Check(own.Mask("|cff00bad0|Hitem:1:0:0:0|h[bad]|h|r") is var link &&
              link.StartsWith("|cff00bad0|Hitem:1:0:0:0|h[", StringComparison.Ordinal) &&
              link.EndsWith("]|h|r", StringComparison.Ordinal) && !link.Contains("[bad]", StringComparison.Ordinal),
            $"a link's codes were masked: {link}");
        Check(own.IsSpam("buy at GOLD . com") && !own.IsSpam("gold coins"), "the spam list does not match");
        Check(filter.IsSpam("cheap at www.itembay.ca"), "a shipped spam row does not match");
        Check(new ChatFilter(new([ "(" , "ok"], [])).ProfanityCount == 1, "a broken row stops the list");

        foreach (Type type in Enum.GetValues<Type>())
            Check(!ChatFilterLaw.Covers(type, ownLine: true), $"your own {type} line is filtered");
        foreach (Type type in new[] { Type.Say, Type.Yell, Type.Whisper, Type.Party, Type.Raid, Type.Guild, Type.Channel })
            Check(ChatFilterLaw.Covers(type, ownLine: false), $"{type} is not filtered");
        foreach (Type type in new[] { Type.System, Type.MonsterSay, Type.MonsterYell, Type.WhisperInform, Type.Loot })
            Check(!ChatFilterLaw.Covers(type, ownLine: false), $"{type} is filtered");
    }

    private static void GuildAlert()
    {
        Check(GuildPresenceLaw.Announces(true, false, false, false), "the guild alert says nothing");
        Check(!GuildPresenceLaw.Announces(false, false, false, false) &&
              !GuildPresenceLaw.Announces(true, true, false, false) &&
              !GuildPresenceLaw.Announces(true, false, true, false) &&
              !GuildPresenceLaw.Announces(true, false, false, true),
            "the guild alert speaks while off, about yourself, a friend or someone ignored");
    }

    private static void LootRolls(MpqMount mpq)
    {
        string lua = System.Text.Encoding.UTF8.GetString(mpq.ReadFile(@"Interface\FrameXML\GlobalStrings.lua")
            ?? throw new InvalidDataException("GlobalStrings.lua unavailable"));
        string Line(Roll what, bool detailed, bool self, bool need)
        {
            string key = LootRollChatLaw.Key(what, detailed, self, need);
            Match row = Regex.Match(lua, $"(?m)^{key} = \"(.*?)\";");
            Check(row.Success, $"{key} is not in GlobalStrings");
            return LootRollChatLaw.Line(row.Groups[1].Value, what, detailed, self, "Ann", 87, "<item>");
        }
        (Roll What, bool Detailed, bool Self, bool Need, string Text)[] table =
        [
            (Roll.Need, true, true, false, "You have selected Need for: <item>"),
            (Roll.Greed, true, false, false, "Ann has selected Greed for: <item>"),
            (Roll.Pass, true, false, false, "Ann passed on: <item>"),
            (Roll.Dice, true, false, true, "Need Roll - 87 for <item> by Ann"),
            (Roll.Won, true, true, true, "You won: <item>"),
            (Roll.Won, true, false, true, "Ann won: <item>"),
            (Roll.Won, false, true, true, "You won: <item> |cff818181(Need - 87)|r"),
            (Roll.Won, false, false, false, "Ann won: <item> |cff818181(Greed - 87)|r"),
            (Roll.AllPassed, false, false, false, "Everyone passed on: <item>"),
        ];
        foreach (var row in table)
            Check(Line(row.What, row.Detailed, row.Self, row.Need) == row.Text,
                $"{row.What}: {Line(row.What, row.Detailed, row.Self, row.Need)}");
        Check(LootRollChatLaw.Line(LootRollChatLaw.Fallback(Roll.Dice, true, false, true), Roll.Dice, true, false,
            "Ann", 87, "<item>") == "Need 87 for <item>, Ann", "the fallback wording mixes its words up");
        foreach (Roll what in Enum.GetValues<Roll>())
            Check(LootRollChatLaw.Shows(what, true) &&
                  LootRollChatLaw.Shows(what, false) == what is Roll.Won or Roll.AllPassed,
                $"{what} is shown or hidden wrongly");
    }

    // Experience, honor, levels, discoveries and worn equipment reach only the logged-in character:
    // while a companion is driven, those lines name him.
    private static void SessionLines()
    {
        Check(ChatNoticeLaw.SessionPrefix(2, 1, "Ann") == "Ann: " && ChatNoticeLaw.SessionPrefix(1, 1, "Ann") == "" &&
              ChatNoticeLaw.SessionPrefix(2, 1, "") == "" && ChatNoticeLaw.SessionPrefix(0, 1, "Ann") == "",
            "a line of the logged-in character is not named while another body is driven");
        CombatLogLine Line(Type type, CombatLogFamily family) => new(type, family, 3, 0, 0, new());
        Check(CombatLogLaw.AboutSession(Line(Type.CombatHonorGain, CombatLogLaw.HonorKill)) &&
              CombatLogLaw.AboutSession(Line(Type.CombatMiscInfo, CombatLogLaw.EquipmentWorn)) &&
              !CombatLogLaw.AboutSession(Line(Type.CombatMiscInfo, CombatLogLaw.LoyaltyGain)),
            "the combat log names the wrong lines");
        foreach ((string folder, string file, string text) in new[]
                 {
                     ("Panels", "GameLoop.Chat.cs", "SessionPrefix() + ChatFrameLaw.FormatXpGain("),
                     ("Panels", "GameLoop.Chat.cs", "SessionPrefix() + ChatFrameLaw.FormatExplorationLine("),
                     ("Panels", "GameLoop.RestXp.cs", "SessionPrefix() + message"),
                     ("Combat", "GameLoop.DeathRez.cs", "SessionPrefix() + ChatNoticeLaw.Printf("),
                     ("Combat", "GameLoop.CombatLog.cs", "CombatLogLaw.AboutSession(line) ? SessionPrefix()"),
                 })
            Check(SourceText.Read(Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient", "GameLoop", folder, file))
                .Contains(text, StringComparison.Ordinal), $"{file} does not name the logged-in character");
    }

    private static void Wiring()
    {
        string Source(string name) => SourceText.Read(Path.Combine(ClientConfig.FindRepoRoot(),
            "MSUIClient", "GameLoop", "Panels", name));
        string chat = Source("GameLoop.Chat.cs");
        int filter = chat.IndexOf("FilterIncomingChat(type, packet.SenderGuid, message)", StringComparison.Ordinal);
        Check(filter > chat.IndexOf("message = ApplyChatLanguage(", StringComparison.Ordinal) &&
              filter < chat.IndexOf("TrySpawnChatBubble(packet.SenderGuid", StringComparison.Ordinal),
            "incoming chat is not filtered before it is shown");
        Check(!Source("GameLoop.ChatInput.cs").Contains("ChatFilter", StringComparison.Ordinal),
            "what the player types is filtered");
        Check(Source("GameLoop.Guild.cs").Contains("AnnouncesGuildPresence(", StringComparison.Ordinal) &&
              Source("GameLoop.ChatInput.cs").Contains("acted: Settings.Controls.AutoClearAfk", StringComparison.Ordinal) &&
              Source("GameLoop.ChatInput.cs").Contains("SelectAssisted(assisted)", StringComparison.Ordinal),
            "a chat option is not read");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException("chat options: " + message);
    }
}
