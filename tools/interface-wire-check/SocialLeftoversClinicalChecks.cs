using System.Text;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;
using Who = MSUIClient.Engine.UI.FriendsFrameUiLaw.WhoEntry;

/// <summary>Who and roster order, level losses, GM tickets, the score board, a dead login and drink.</summary>
internal static class SocialLeftoversClinicalChecks
{
    public static void Run()
    {
        WhoOrder();
        RosterOrder();
        LevelLoss();
        Tickets();
        ScoreBoard();
        DeadLogin();
        Drink();
    }

    private static void WhoOrder()
    {
        // Class ids 1 Warrior, 4 Rogue, 11 Druid: by name the ids run 11, 4, 1.
        FriendsWhoSortChain.Row[] rows =
        [
            new(new Who("Zed", "", 60, 1, 1, 9), "Warrior", "Human", "Westfall"),
            new(new Who("abe", "", 12, 4, 1, 8), "Rogue", "Human", "Ashenvale"),
            new(new Who("Bea", "", 60, 11, 1, 7), "Druid", "Human", ""),
            new(new Who("Cal", "", 30, 1, 1, 8), "Warrior", "Human", "Ashenvale"),
        ];
        var chain = new FriendsWhoSortChain();
        string Names() => string.Join(' ', chain.Order(rows).Select(row => row.Name));
        Check(Names() == "abe Cal Zed Bea", $"who default is not zone, level: {Names()}");
        chain.Click(FriendsWhoSort.Class);
        Check(Names() == "Bea abe Cal Zed", $"who classes are not in the order of their names: {Names()}");
        chain.Click(FriendsWhoSort.Level);
        Check(Names() == "abe Cal Bea Zed", $"who lost the last column as tie-break: {Names()}");
        chain.Click(FriendsWhoSort.Level);
        Check(Names() == "Bea Zed Cal abe", $"a second click did not reverse the level: {Names()}");
        chain.Click(FriendsWhoSort.Name);
        Check(Names() == "abe Bea Cal Zed", $"who names are ordered by capital letters: {Names()}");
    }

    private static void RosterOrder()
    {
        static GuildRosterSortProjection Member(string name, string zone) =>
            new(name, 1, 60, zone, "Mage", true, "", 0);
        GuildRosterSortProjection[] rows =
            [Member("A", "Westfall"), Member("B", ""), Member("C", "Ashenvale"), Member("D", "Durotar"),
             Member("E", ""), Member("F", "Barrens")];
        var sort = new GuildRosterSortLaw();
        sort.Select(GuildRosterSortField.Zone);
        for (int turn = 0; turn < rows.Length; turn++)
        {
            GuildRosterSortProjection[] turned = [.. rows[turn..], .. rows[..turn]];
            string order = string.Concat(sort.Order(turned, true).Select(index => turned[index].Name));
            Check(order == "CFDABE", $"unknown zones unsettle the roster: {order} from turn {turn}");
        }
        GuildRosterSortProjection[] twins = [.. Enumerable.Range(0, 40).Select(_ => Member("Same", "Same"))];
        Check(sort.Order(twins, true).SequenceEqual(Enumerable.Range(0, 40)), "equal members change places");
    }

    private static void LevelLoss()
    {
        string all = string.Join('\n', LevelUpChatLaw.Lines(11, -20, -15, [-2, 0, -1, 0, 0]));
        Check(all == "Congratulations, you have reached level 11!\nYou have gained -20 hit points.",
            $"a lost level reads: {all}");
    }

    private static void Tickets()
    {
        var ticket = new HelpTicket { Text = "stuck in a wall", Category = 3 };
        Check(!ticket.Open && ticket.Submit() == "stuck in a wall", "first ticket");
        HelpTicketLaw.Answer sent = ticket.ApplyWritten(2);
        Check(ticket.Open && !sent.Failed && sent.AskAgain && !sent.Text.Contains('2'),
            "a created ticket reads as a number or leaves the next one a second creation");
        ticket.ApplyTicket("stuck in a wall", 3);
        ticket.Text = "still stuck";
        ticket.ApplyTicket("stuck in a wall", 3);
        Check(ticket.Text == "still stuck" && ticket.Unsaved, "the server's copy replaced unsent words");
        ticket.Submit();
        Check(!ticket.ApplyWritten(4).Failed && !ticket.Unsaved, "a changed ticket");
        ticket.Text = "third text";
        ticket.Submit();
        Check(ticket.ApplyWritten(5) is { Key: "ERR_TICKET_UPDATE_ERROR" } && ticket.Unsaved &&
              ticket.ApplyWritten(1).Key == "ERR_TICKET_ALREADY_EXISTS" &&
              ticket.ApplyWritten(3).Key == "ERR_TICKET_CREATE_ERROR" && ticket.Text == "third text",
            "a refused change lost its text or its reason");
        Check(!ticket.ApplyDeleted(9).Failed && !ticket.Open && ticket.Text == "", "a withdrawn ticket");
        Check(ticket.QueueOpen, "tickets start open");
        ticket.ApplyStatus(0);
        Check(!ticket.QueueOpen, "a switched-off queue still offers the form");
        ticket.ApplyStatus(1);
        Check(ticket.QueueOpen, "a queue switched on again");
        string wide = HelpTicketLaw.Cut(new string('a', 1998) + "éé");
        Check(Encoding.UTF8.GetByteCount(wide) == 1998 &&
              Encoding.UTF8.GetByteCount(HelpTicketLaw.Cut(new string('a', 5000))) == 1999 &&
              HelpTicketLaw.Cut("short") == "short", "a ticket is not cut at 1999 whole bytes");
    }

    private static void ScoreBoard()
    {
        BattlefieldScoreRow Row(ulong guid, uint blows, uint deaths, uint honor, uint flags) =>
            new(guid, 0, blows, 5, deaths, honor, [flags]);
        BattlefieldScoreRow[] rows =
            [Row(1, 2, 3, 10, 0), Row(2, 9, 1, 50, 1), Row(3, 2, 1, 5, 4), Row(4, 2, 1, 80, 0)];
        RaceTeam? Team(ulong guid) => guid switch { 1 or 2 => RaceTeam.Alliance, 3 => RaceTeam.Horde, _ => null };
        string Name(ulong guid) => guid switch { 1 => "Dora", 2 => "Cid", 3 => "Bo", _ => "Al" };
        string Order(BattlefieldScoreUiLaw.Sort sort, RaceTeam? side = null) => string.Concat(
            BattlefieldScoreUiLaw.Order(rows, sort, side, Team, Name).Select(row => row.Guid));
        var standing = BattlefieldScoreUiLaw.Sort.Standing;
        Check(Order(standing) == "2431", $"score standing: {Order(standing)}");
        Check(Order(standing, RaceTeam.Alliance) == "21" && Order(standing, RaceTeam.Horde) == "3",
            "a side's tab shows the other side");
        var flags = standing.Click(BattlefieldScoreUiLaw.Objective);
        Check(Order(flags) == "3241" && Order(flags.Click(BattlefieldScoreUiLaw.Objective)) == "4123",
            $"an objective column: {Order(flags)}, {Order(flags.Click(BattlefieldScoreUiLaw.Objective))}");
        Check(Order(flags.Click(BattlefieldScoreUiLaw.ByName)) == "4321", "score names from A");
        Check(BattlefieldScoreUiLaw.NameColor(RaceTeam.Horde, false) != BattlefieldScoreUiLaw.NameColor(
                  RaceTeam.Alliance, false) &&
              BattlefieldScoreUiLaw.NameColor(RaceTeam.Horde, true) == 0xff00d1ffu, "score name colours");
    }

    private static void DeadLogin()
    {
        Check(DeathFrameUiLaw.ReleasesAtLogin(atLogin: true, dead: true, ghost: false) &&
              !DeathFrameUiLaw.ReleasesAtLogin(atLogin: false, dead: true, ghost: false) &&
              !DeathFrameUiLaw.ReleasesAtLogin(atLogin: true, dead: true, ghost: true) &&
              !DeathFrameUiLaw.ReleasesAtLogin(atLogin: true, dead: false, ghost: false) &&
              (ushort)Op.SMSG_GROUP_CANCEL == 0x71, "dead login or withdrawn invitation");
    }

    private static void Drink()
    {
        foreach ((byte before, byte after, int[] lines) in new (byte, byte, int[])[]
                 {
                     (0, 1, [2]), (1, 0, [1]), (0, 49, [2]), (0, 50, [2]), (49, 50, [3]), (50, 49, [2]),
                     (89, 90, [4]), (90, 89, [3]), (0, 95, [2, 4]), (95, 0, [1, 2, 3]), (30, 95, [3]),
                     (60, 60, []), (100, 255, []),
                 })
            Check(DrunkLaw.Messages(before, after).SequenceEqual(lines),
                $"drink {before} to {after}: {string.Join(' ', DrunkLaw.Messages(before, after))}");
        Check(DrunkLaw.ShownLevel(20, 50) == 18 && DrunkLaw.ShownLevel(20, 50, rounded: true) == 17 &&
              DrunkLaw.ShownLevel(30, 10) == 30 && DrunkLaw.ShownLevel(30, 10, rounded: true) == 29 &&
              DrunkLaw.ShownLevel(3, 100) == 1 && DrunkLaw.ShownLevel(60, 0) == 60 &&
              DrunkLaw.ShownLevel(0, 100) == 0, "levels seen while drunk");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }
}
