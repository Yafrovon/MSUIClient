using MSUIClient;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

/// <summary>Quest lines in chat, item notices, quest log rows, quest marks and spirit guides.</summary>
internal static class QuestLinesClinicalChecks
{
    public static void Run()
    {
        ChatLines();
        ItemNotices();
        LogRows();
        TemplateFields();
        MarksAndGuides();
        KindNames();
        Wiring();
    }

    private static void ChatLines()
    {
        Check(QuestChatLineLaw.Titled(QuestLineKind.Accepted, 5)?.Key == "ERR_QUEST_ACCEPTED_S" &&
              QuestChatLineLaw.Titled(QuestLineKind.Completed, 0)?.Key == "ERR_QUEST_COMPLETE_S" &&
              QuestChatLineLaw.Titled(QuestLineKind.Completed, 5) is null &&
              QuestChatLineLaw.Titled(QuestLineKind.Failed, 0)?.Key == "ERR_QUEST_FAILED_S",
            "quest chat line per event, silent into the next quest of a chain");
        Check(QuestChatLineLaw.Experience(0) is null && QuestChatLineLaw.Experience(10) is not null &&
              QuestChatLineLaw.Money(0) is null && QuestChatLineLaw.Money(-50) is null &&
              QuestChatLineLaw.Money(50) is not null, "reward lines only for a real reward");

        var before = new HashSet<uint> { 1, 2 };
        Check(QuestChatLineLaw.NewlyAccepted(false, before, [1, 2, 3], _ => false).Length == 0 &&
              QuestChatLineLaw.NewlyAccepted(true, before, [1, 2, 3, 4], id => id == 4).SequenceEqual([3u]),
            "a login or a quest moving into a slot was announced as accepted");

        var waiting = new List<QuestLine>
        {
            new(1, 7, QuestLineKind.Accepted), new(2, 8, QuestLineKind.Accepted),
            new(1, 7, QuestLineKind.Failed),
        };
        QuestLine[] due = QuestChatLineLaw.Release(waiting, 7);
        Check(due.Select(line => line.Kind).SequenceEqual([QuestLineKind.Accepted, QuestLineKind.Failed]) &&
              due.All(line => line.Owner == 1) && waiting.Count == 1 &&
              QuestChatLineLaw.Release(waiting, 7).Length == 0,
            "a waiting quest line was lost, printed twice or given to another character");
    }

    private static void ItemNotices()
    {
        // The bags still hold 2 when the packet says one was added: the notice reads 3.
        Check(QuestItemProgressLaw.Shown(QuestItemProgressLaw.Base(2, null),
                  QuestItemProgressLaw.Added([1], 1), 8) == 3, "quest item notice ran one behind");
        Check(QuestItemProgressLaw.Added([1, 1], 2) == 1 && QuestItemProgressLaw.Added([1, 1], 1) == 2 &&
              QuestItemProgressLaw.Added([3, 1], 2) == 3,
            "one item wanted by two quests was counted twice");
        Check(QuestItemProgressLaw.Base(2, 3) == 3 && QuestItemProgressLaw.Base(4, 3) == 4 &&
              QuestItemProgressLaw.Shown(7, 5, 8) == 8, "quest item count base or cap");
    }

    private static void LogRows()
    {
        (uint Level, string Title)[] rows = [(12, "beta"), (12, "Alpha"), (9, "Zeta")];
        Check(QuestLogRowLaw.Order(rows, row => row.Level, row => row.Title).Select(row => row.Title)
                .SequenceEqual(["Zeta", "Alpha", "beta"]), "quest order inside a header");
        Check(QuestLogRowLaw.Tag(0, "Elite", "Complete", "Failed") == "(Elite)" &&
              QuestLogRowLaw.Tag(QuestLogRowLaw.Complete, "Elite", "Complete", "Failed") == "(Complete)" &&
              QuestLogRowLaw.Tag(QuestLogRowLaw.Failed | QuestLogRowLaw.Complete, "Elite", "Complete", "Failed") == "(Failed)" &&
              QuestLogRowLaw.Tag(0, "", "Complete", "Failed") == "", "quest row tag");
        Check(QuestLogRowLaw.MateMark(2) == "[2] " && QuestLogRowLaw.MateMark(0) == "", "group mate mark");
        Check(QuestLogRowLaw.State(0, -1) == QuestLogRowLaw.Failed && QuestLogRowLaw.State(0, 0) == 0 &&
              QuestLogRowLaw.State(0, null) == 0 && QuestLogRowLaw.State(QuestLogRowLaw.Complete, -1) == QuestLogRowLaw.Complete,
            "a timed quest fails when its time is out, a finished one does not");
        Check(QuestLogRowLaw.SecondsLeft(1000, 900, 0) == 99 && QuestLogRowLaw.SecondsLeft(1000, null, 950) == 49,
            "quest timer before the server clock is known");
        Check(QuestLogRowLaw.ReputationMet(3000, 3000, false) && !QuestLogRowLaw.ReputationMet(2999, 3000, true) &&
              QuestLogRowLaw.ReputationMet(null, 3000, true), "reputation objective");
    }

    private static void TemplateFields()
    {
        var w = new PacketWriter();
        uint[] head = [77, 2, 40, 12, 81, 529, 3000, 0, 0, 78, 0, 0, 0, 0, 0];
        foreach (uint value in head) w.WriteU32(value);
        for (int i = 0; i < 20 + 4; i++) w.WriteU32(0);
        foreach (string text in new[] { "Title", "", "", "" }) w.WriteCString(text);
        for (int i = 0; i < 16; i++) w.WriteU32(0);
        for (int i = 0; i < 4; i++) w.WriteCString("");
        QuestTemplate quest = QuestPackets.ParseQueryResponse(w.ToArray());
        Check(quest.QuestId == 77 && quest.Title == "Title" && quest.Type == 81 && quest.RepFaction == 529 &&
              quest.RepValue == 3000 && quest.NextQuestInChain == 78,
            "quest kind, reputation objective and next quest are read from the query");
    }

    private static void MarksAndGuides()
    {
        Check(!QuestStatusRefreshLaw.MayAsk(FactionReaction.Hostile) &&
              QuestStatusRefreshLaw.MayAsk(FactionReaction.Neutral) &&
              QuestStatusRefreshLaw.MayAsk(FactionReaction.Friendly), "a hostile quest giver was asked");

        const ulong a = 11, b = 12;
        Check(AreaSpiritHealerUiLaw.Guide(0, [(a, 19f * 19)]) == a &&
              AreaSpiritHealerUiLaw.Guide(0, [(a, 21f * 21)]) == 0 &&
              AreaSpiritHealerUiLaw.Guide(a, [(b, 1), (a, 21f * 21)]) == a &&
              AreaSpiritHealerUiLaw.Guide(a, [(a, 23f * 23), (b, 25)]) == b &&
              AreaSpiritHealerUiLaw.Guide(a, []) == 0, "spirit guide pickup or keep range");
    }

    private static void KindNames()
    {
        string data = Path.Combine(ClientConfig.FindRepoRoot(), "GameData", "Data");
        using var mpq = new MpqMount(data);
        QuestInfoCatalog kinds = QuestInfoCatalog.Parse(mpq.ReadFile(QuestInfoCatalog.MpqPath)!)!;
        Check(kinds.Name(1).Length != 0 && kinds.Name(81).Length != 0 && kinds.Name(1) != kinds.Name(81) &&
              kinds.Name(9999) == "", "QuestInfo.dbc names");
    }

    private static void Wiring()
    {
        string panels = Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient", "GameLoop", "Panels");
        string quest = SourceText.Read(Path.Combine(panels, "GameLoop.Quest.cs"));
        string log = SourceText.Read(Path.Combine(panels, "GameLoop.PartyQuestLog.cs"));
        Check(quest.Contains("ShowQuestRewardLines(", StringComparison.Ordinal) &&
              quest.Contains("NoteOwnQuestItem(", StringComparison.Ordinal) &&
              quest.Contains("FlushQuestLines(", StringComparison.Ordinal) &&
              (quest + log).Contains("QuestLogRowLaw.Order(", StringComparison.Ordinal),
            "quest lines or rows are not wired to their law");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
