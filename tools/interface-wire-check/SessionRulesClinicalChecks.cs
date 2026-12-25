using System.Diagnostics;
using System.Text;
using MSUIClient;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;
using MSUIClient.World;

/// <summary>Loading screen tips, realm list words, transfer refusals, the queue text, the world
/// clock, object resets, and what a crash report leaves out.</summary>
internal static class SessionRulesClinicalChecks
{
    public static void Run()
    {
        Tips();
        Realms();
        Messages();
        Clock();
        ObjectReset();
        Reports();
        Wiring();
    }

    private static void Tips()
    {
        Check(GameTipLaw.Take(0, 3, true, 12) == (0, 1) && GameTipLaw.Take(1, 3, true, 12) == (1, 2) &&
              GameTipLaw.Take(3, 3, true, 12) == (0, 1), "tips follow one another and start over");
        Check(GameTipLaw.Take(2, 3, false, 12) == ((int?)null, 2) &&
              GameTipLaw.Take(2, 0, true, 12) == ((int?)null, 2), "no tip leaves the place in the table alone");
        var words = GameTipLaw.Words("|cffffd100Tip:|r Look  up.\r\n");
        Check(words.Select(w => w.Text).SequenceEqual(["Tip:", "Look", "up."]) &&
              words[0].Color == 0xffffd100 && words[1].Color == GameTipLaw.BodyColor, "tip colours");
        var lines = GameTipLaw.Wrap(words, 7, 1, text => text.Length);
        Check(lines.Count == 2 && lines[0].Count == 1 && lines[1].Count == 2 ||
              lines.Sum(l => l.Count) == 3 && lines.All(l => l.Sum(w => w.Text.Length) + l.Count - 1 <= 8), "tip lines");
        // A table from a client in another language has text only in its own column.
        Check(GameTipLaw.Read(Dbc(10, [[1, "english", 0, 0, 0, 0, 0, 0, 0, 0], [2, 0, 0, 0, "deutsch", 0, 0, 0, 0, 0]]))
            .SequenceEqual(["english", "deutsch"]), "text of the installed language");
    }

    private static void Realms()
    {
        Check(new uint[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 77 }.Select(RealmSelectUiLaw.TypeName).SequenceEqual(
            ["Normal", "PvP", "Normal", "PvP", "Normal", "PvP", "RP", "RP", "RP-PvP", "Normal", "PvP", "Normal"]),
            "realm types");
        RealmInfo Realm(float population, byte flags = 0, byte category = 1) =>
            new("R", "h:1", population, 0, 0, flags, category);
        RealmInfo[] list = [Realm(0.1f), Realm(1f), Realm(1f), Realm(3f)];
        var band = RealmSelectUiLaw.PopulationBand(list);
        Check(list.Select(r => RealmSelectUiLaw.Status(r, band).Fallback)
            .SequenceEqual(["Low", "Medium", "Medium", "High"]), "population words");
        var alone = RealmSelectUiLaw.PopulationBand([Realm(1f)]);
        Check(RealmSelectUiLaw.Status(Realm(1f), alone).Fallback == "Medium", "a lone realm");
        Check(RealmSelectUiLaw.Status(Realm(1, 0x22), band).Fallback == "Offline" &&
              RealmSelectUiLaw.Status(Realm(1, 0x20), band).Fallback == "Recommended" &&
              RealmSelectUiLaw.Status(Realm(1, 0x40), band).Fallback == "New" &&
              RealmSelectUiLaw.Status(Realm(1, 0x80), band).Fallback == "Full", "realm flags");
        Check(RealmSelectUiLaw.CleanName("|cffff0000Red|r Realm\n") == "Red Realm" &&
              RealmSelectUiLaw.CleanName("A|B") == "A|B", "realm names");
        Check(RealmSelectUiLaw.Categories([Realm(1, 0, 5), Realm(1), Realm(1, 0, 5)]).SequenceEqual(new byte[] { 1, 5 }),
            "realm categories");
        var names = RealmSelectUiLaw.CategoryNames(Dbc(11,
            [[1, 3, "Abroad", 0, 0, 0, 0, 0, 0, 0, 0], [1, 1, "Home", 0, 0, 0, 0, 0, 0, 0, 0]]));
        Check(names[1] == "Home", "category names of this client's region");

        var body = new MemoryStream();
        body.Write([0, 0, 0, 0, 3]);
        foreach (float mark in (float[])[600, 200, 400])
        {
            body.Write([0, 0, 0, 0, 0]);
            body.Write("R\0h:1\0"u8);
            body.Write(BitConverter.GetBytes(mark));
            body.Write([0, 1, 0]);
        }
        body.Write([0, 0]);
        Check(RealmClient.ParseRealmListPayload(body.ToArray())
            .Select(r => RealmSelectUiLaw.Status(r, (1, 0)).Fallback)
            .SequenceEqual(["Recommended", "New", "Full"]), "population marks");
    }

    private static void Messages()
    {
        Check(Enumerable.Range(0, 8).Select(i => TransferAbortLaw.Message((byte)i)?.Key).SequenceEqual(
            [null, "TRANSFER_ABORT_MAX_PLAYERS", "TRANSFER_ABORT_NOT_FOUND", "TRANSFER_ABORT_TOO_MANY_INSTANCES",
             null, "TRANSFER_ABORT_ZONE_IN_COMBAT", null, null]), "transfer refusals");
        Check(WorldQueueLaw.Position([0x1B, 0, 0, 0, 0, 0, 0, 0, 0, 0, 9, 0, 0, 0]) == 9 &&
              WorldQueueLaw.Position([0x1B, 4, 0, 0, 0]) == 4, "queue position");
        Check(WorldQueueLaw.SecondsLeft([(0, 10)], 0) is null &&
              WorldQueueLaw.SecondsLeft([(0, 10), (20, 8)], 20) == 80, "queue pace");
        string text = WorldQueueLaw.Text("A%d", 8, 180, (_, fallback) => fallback);
        Check(text.StartsWith("A%d is full", StringComparison.Ordinal) && text.Contains(": 8", StringComparison.Ordinal) &&
              text.Contains("3 min", StringComparison.Ordinal), "queue text");
        Check(LoginFailureLaw.Realm(0x03).Key == "LOGIN_BANNED" && LoginFailureLaw.World(0x18).Key == "AUTH_SERVER_SHUTTING_DOWN",
            "login refusals");
        Check(!WorldLoadLimitLaw.GiveUpOnSupport(true, false, 89) && WorldLoadLimitLaw.GiveUpOnSupport(true, false, 91) &&
              !WorldLoadLimitLaw.GiveUpOnSupport(true, true, 999) && !WorldLoadLimitLaw.GiveUpOnSupport(false, false, 999) &&
              WorldLoadLimitLaw.WaitForAppearance(false, 29) && !WorldLoadLimitLaw.WaitForAppearance(false, 31) &&
              !WorldLoadLimitLaw.WaitForAppearance(true, 0), "loading limits");
    }

    private static void Clock()
    {
        static uint Packed(uint hour, uint minute) => minute | hour << 6;
        static bool At(WorldClock clock, float hours) => MathF.Abs(clock.CurrentHours - hours) < 0.05f;
        long now = Stopwatch.GetTimestamp(), hourAgo = now - 3600 * Stopwatch.Frequency;
        var clock = new WorldClock();
        clock.SetServerTime(Packed(6, 0), 2f / 60f, hourAgo);
        Check(At(clock, 8), "the clock runs at the login speed");
        clock.SetGameSpeed(1f / 60f, hourAgo + 1800 * Stopwatch.Frequency);
        Check(At(clock, 7.5f), "a new speed keeps the time already reached");
        clock.SetGameSpeed(float.NaN, now);
        clock.SetGameSpeed(0, now);
        Check(clock.Timescale == 1f / 60f, "a useless speed is ignored");
        clock.SetGameTime(SessionTransferPackets.ParseGameTime(BitConverter.GetBytes(Packed(22, 30))), now);
        Check(At(clock, 22.5f) && clock.Timescale == 1f / 60f, "a new time keeps the speed");
        Check(SessionTransferPackets.ParseGameSpeed(BitConverter.GetBytes(0.5f)) == 0.5f &&
              Refuses(() => SessionTransferPackets.ParseGameSpeed([1])) &&
              Refuses(() => SessionTransferPackets.ParseGameTime(new byte[5])), "clock packet sizes");
        Check((ushort)Op.SMSG_GAMETIME_UPDATE == 0x43 && (ushort)Op.SMSG_GAMETIME_SET == 0x45 &&
              (ushort)Op.SMSG_GAMESPEED_SET == 0x47 && (ushort)Op.SMSG_GAMEOBJECT_RESET_STATE == 0x2A7, "opcodes");
    }

    private static void ObjectReset()
    {
        // Lid predicted open and shown open; the server says it is shut.
        Check(GameObjectAnimationLaw.Reset(1, 0, 0u) == (1u, 1u, (uint?)0u), "a predicted lid swings back");
        Check(GameObjectAnimationLaw.Reset(1, 1, 1u) == (1u, 1u, (uint?)null), "a settled object is set down again");
    }

    private static void Reports()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        const string key = "2adb828bd7fb392698e25a06932267ad5258fa902adb828bd7fb392698e25a06932267ad5258fa90";
        string dashed = BitConverter.ToString(Convert.FromHexString(key));
        string report = CrashReport.Compose(new InvalidOperationException($"boom in {home}\\x for fixture"), "game",
            new DateTime(2026, 1, 2, 3, 4, 5), "build-7",
            ["[net] auto-login as CheckerOne", $"key {key}", $"key {dashed}", "guid 0xF130000C2A0012AB stays"],
            ["checkerone", "Fixture", "", null]);
        Check(report.Contains("build-7", StringComparison.Ordinal) && report.Contains("InvalidOperationException", StringComparison.Ordinal) &&
              report.Contains("[net] auto-login as <hidden>", StringComparison.Ordinal) &&
              report.Contains("0xF130000C2A0012AB", StringComparison.Ordinal), "a report says what broke");
        foreach (string secret in (string[])["CheckerOne", "fixture", key, dashed, home])
            Check(!report.Contains(secret, StringComparison.OrdinalIgnoreCase), "a report leaks a secret");

        string folder = Path.Combine(Path.GetTempPath(), $"msui-crash-check-{Guid.NewGuid():N}");
        try
        {
            var error = new InvalidOperationException("once");
            string? path = CrashReport.Write(error, "check", folder);
            Check(path is not null && File.ReadAllText(path).Contains("once", StringComparison.Ordinal) &&
                  CrashReport.Write(error, "check", folder) is null &&
                  Directory.GetFiles(folder).Length == 1, "one crash writes one file");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    /// <summary>What needs a window to run is read instead.</summary>
    private static void Wiring()
    {
        string root = Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient");
        string Source(params string[] path) => SourceText.Read(Path.Combine([root, .. path]));
        void Has(string source, string text) => Check(source.Contains(text, StringComparison.Ordinal), $"missing: {text}");
        string net = Source("GameLoop", "Scene", "GameLoop.Net.cs"), program = Source("Program.cs");
        Has(net, "ApplyTransferAborted(reason);");
        Has(net, "ShowServerLine(text);");
        Has(net, "ShowServerLine(new PacketReader(body).ReadCString());");
        Has(net, "ReleaseHeldServerLines();");
        Has(net, "ApplyGameObjectResetState(body);");
        Has(net, "DrawPinEntry();");
        Has(program, "CrashReport.Install();");
        int tip = program.IndexOf("DrawGameTip();", StringComparison.Ordinal);
        Check(tip > 0 && tip < program.IndexOf("if ((_worldLoading || _loadScreen is not null) && !hiddenPrime) return;",
            StringComparison.Ordinal), "the tip is drawn while the loading cover is up");
        foreach (string file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
                     .Where(f => Path.GetFileName(f) is "GameLoop.PinEntry.cs" or "PinLoginLaw.cs" or "NetworkClient.SessionLink.cs"))
            Check(!SourceText.Read(file).Split('\n').Any(line => line.Contains("Console.Write", StringComparison.Ordinal) &&
                (line.Contains("osition}", StringComparison.Ordinal) && line.Contains("pin", StringComparison.OrdinalIgnoreCase) ||
                 line.Contains("_pin", StringComparison.Ordinal))), "the PIN never reaches a log");
    }

    /// <summary>A small WDBC: numbers stay numbers, strings become offsets.</summary>
    internal static byte[] Dbc(int fields, object[][] rows)
    {
        var strings = new MemoryStream();
        strings.WriteByte(0);
        var records = new MemoryStream();
        foreach (object[] row in rows)
            foreach (object value in row)
                if (value is string text)
                {
                    records.Write(BitConverter.GetBytes((uint)strings.Length));
                    strings.Position = strings.Length;
                    strings.Write(Encoding.UTF8.GetBytes(text + "\0"));
                }
                else records.Write(BitConverter.GetBytes(Convert.ToUInt32(value)));
        return [.. "WDBC"u8, .. BitConverter.GetBytes(rows.Length), .. BitConverter.GetBytes(fields),
            .. BitConverter.GetBytes(fields * 4), .. BitConverter.GetBytes((int)strings.Length),
            .. records.ToArray(), .. strings.ToArray()];
    }

    private static bool Refuses(Action action)
    {
        try { action(); return false; }
        catch (InvalidDataException) { return true; }
    }

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException($"session rules: {what}");
    }
}
