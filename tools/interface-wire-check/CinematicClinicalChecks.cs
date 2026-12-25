using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using MSUIClient;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

/// <summary>
/// SMSG_TRIGGER_CINEMATIC: the camera tables and spline, when a flight may run, and that every flight
/// ends and hands the view back. Runs the rules and the clock on made-up files, without archives.
/// </summary>
internal static class CinematicClinicalChecks
{
    public static void Run()
    {
        Check((ushort)Op.SMSG_TRIGGER_CINEMATIC == 250 && (ushort)Op.CMSG_NEXT_CINEMATIC_CAMERA == 251 &&
              (ushort)Op.CMSG_COMPLETE_CINEMATIC == 252, "cinematic opcodes drifted");
        Tables();
        Flight();
        Refusals();
        Clock();
        Seams();
    }

    private static void Tables()
    {
        // Two cameras; row 2 plays both, row 3 names one that does not exist.
        var text = "\0Cameras\\A.mdx\0Cameras\\B.mdx\0";
        byte[] cameras = Dbc(7, text,
            [7, 1, 3740, F(1f), F(2f), F(3f), F(0.5f)],
            [8, (uint)text.IndexOf("Cameras\\B", StringComparison.Ordinal), 0, F(4f), F(5f), F(6f), 0]);
        byte[] sequences = Dbc(10, "\0", [2, 0, 7, 8, 0, 7, 0, 0, 0, 0], [3, 0, 99, 0, 0, 0, 0, 0, 0, 0]);
        CinematicCatalog? catalog = CinematicCatalog.Parse(sequences, cameras);
        Check(catalog is not null && catalog.Shots(2).Count == 2 &&
              catalog.Shots(2)[0] == new CinematicShot(7, "Cameras\\A.m2", 3740, new Vector3(1, 2, 3), 0.5f) &&
              catalog.Shots(2)[1].ModelPath == "Cameras\\B.m2",
            "CinematicSequences/CinematicCamera rows are read wrong (the .mdx name must become .m2, " +
            "and the first empty slot ends the list)");
        Check(catalog!.Shots(3).Count == 0 && catalog.Shots(12345).Count == 0,
            "a sequence without a known camera has nothing to play");
        Check(CinematicCatalog.Parse([], []) is null, "a missing camera table must read as none");
    }

    private static void Flight()
    {
        CinematicPath? path = CinematicPath.Parse(CameraModel());
        Check(path is not null && path.DurationSeconds == 2.0, "the camera's two seconds are its first sequence");
        CinematicPose start = path!.Sample(0), middle = path.Sample(1), end = path.Sample(99);
        Check(Near(start.Eye, new Vector3(10, 0, 5)) && Near(end.Eye, new Vector3(30, 0, 5)) &&
              Near(middle.Eye, new Vector3(20, 0, 5)) && Near(start.Target, new Vector3(0, 0, 1)),
            $"the eye must run its keys from the base point: {start.Eye} {middle.Eye} {end.Eye} {start.Target}");
        var shot = new CinematicShot(1, "", 0, new Vector3(100, 200, 300), MathF.PI / 2f);
        Check(Near(path.Sample(0, shot).Eye, new Vector3(100, 210, 305)),
            "the flight must be turned to the shot's facing and moved to its origin");
        Check(CinematicPath.Parse(new byte[400]) is null && CinematicPath.Parse(CameraModel()[..340]) is null,
            "a damaged camera file must read as none, not throw");
        Check(CinematicLaw.Up(Vector3.Zero, Vector3.UnitX, 0f) == Vector3.UnitZ &&
              Near(CinematicLaw.Up(Vector3.Zero, Vector3.UnitX, MathF.PI), -Vector3.UnitZ),
            "the roll must turn the camera's up about its line of sight");
        Check(CinematicLaw.BarHeight(1600, 1200) == 200f && CinematicLaw.BarHeight(1920, 1080) == 60f &&
              CinematicLaw.BarHeight(3440, 1440) == 0f, "the black bars drifted");
    }

    private static void Refusals()
    {
        var free = new CinematicSituation(true, false, false, false, false, false, false, false, false);
        Check(CinematicLaw.Refusal(free) is null, "an ordinary character in the world must see the cinematic");
        Check(CinematicLaw.Refusal(free with { InWorld = false }) is not null &&
              CinematicLaw.Refusal(free with { Creator = true }) is not null &&
              CinematicLaw.Refusal(free with { CommandView = true }) is not null &&
              CinematicLaw.Refusal(free with { DrivingAnotherBody = true }) is not null &&
              CinematicLaw.Refusal(free with { Automated = true }) is not null &&
              CinematicLaw.Refusal(free with { OtherViewOpen = true }) is not null &&
              CinematicLaw.Refusal(free with { InCombat = true }) is not null &&
              CinematicLaw.Refusal(free with { LoggingOut = true }) is not null &&
              CinematicLaw.Refusal(free with { CarriedByServer = true }) is not null,
            "Creator mode, Command View, a driven bot, scripted runs, combat, logout and rides keep their camera");
        Check(CinematicLaw.IsAutomationVariable("MSUI_MOUNT_PROBE") &&
              CinematicLaw.IsAutomationVariable("MSUI_WB_SCRIPT") &&
              CinematicLaw.IsAutomationVariable("MSUI_STUDIO_REEL") &&
              !CinematicLaw.IsAutomationVariable("MSUI_SETTINGS_PATH") &&
              !CinematicLaw.IsAutomationVariable("MSUI_AUDIO_OFF") &&
              !CinematicLaw.IsAutomationVariable("PROBE_ELSEWHERE"),
            "scripted runs must be recognised, and ordinary settings must not count as one");
    }

    private static void Clock()
    {
        // A near cut plays at once; the server hears each shot and one end; the view comes back.
        var (events, seconds, _) = Play(new CinematicPlayer([3.0, 2.0]), cutYards: 5f, ready: _ => true);
        Check(events.SequenceEqual([CinematicEvent.ShotShown, CinematicEvent.ShotShown, CinematicEvent.Ended]) &&
              seconds is > 5.0 and < 6.5, $"two shots must play through once: {string.Join(',', events)} {seconds:F2}");

        // A far cut stays black until the world is there, and the flight's clock waits with it.
        var far = new CinematicPlayer([3.0]);
        for (int i = 0; i < 100; i++) far.Advance(0.05, 5000f, worldReady: false);
        Check(far.Phase == CinematicPhase.Waiting && far.Curtain == 1f && far.Clock == 0 && far.CameraFlies,
            "a far shot must wait in black for its world");
        far.Advance(0.05, 5000f, worldReady: true);
        Check(far.Phase == CinematicPhase.Playing, "a loaded world must start the shot");

        // Nothing ever loads: it still ends, and asks for the character's world.
        (events, seconds, bool done) = Play(new CinematicPlayer([3.0, 2.0]), cutYards: 5000f, ready: _ => false);
        Check(done && events[^1] == CinematicEvent.ReloadBody && events.Count(e => e == CinematicEvent.Ended) == 1 &&
              seconds < CinematicLaw.LongestSeconds([3.0, 2.0]) + CinematicLaw.WorldWaitSeconds + 1.0,
            $"a cinematic must end though the world never loads: {string.Join(',', events)} {seconds:F1}");

        // Escape, at every moment: accepted once, no second end, controls back within the fade.
        for (double at = 0; at < 4.0; at += 0.1)
        {
            var player = new CinematicPlayer([3.0]);
            for (double t = 0; t < at; t += 0.05) player.Advance(0.05, 5f, true);
            bool accepted = player.Skip(), again = player.Skip();
            var (after, left, finished) = Play(player, 5f, _ => true);
            Check(finished && !again && left < 0.7 &&
                  after.Count(e => e == CinematicEvent.Ended) == 0 &&
                  (accepted || at >= 3.0), $"a skip at {at:F1} s must end it once ({accepted}, {left:F2} s)");
        }

        var aborted = new CinematicPlayer([3.0]);
        for (int i = 0; i < 20; i++) aborted.Advance(0.05, 5f, true);
        Check(aborted.CameraFlies && aborted.HoldsBody && aborted.Abort() && !aborted.CameraFlies &&
              !aborted.Abort(), "an abort must drop the flying camera in the same frame, once");
        aborted.Advance(0.05, 0f, true);
        Check(!aborted.HoldsBody, "the character must have control again while the picture clears");
    }

    private static (List<CinematicEvent> Events, double Seconds, bool Done) Play(CinematicPlayer player,
        float cutYards, Func<CinematicPhase, bool> ready)
    {
        var events = new List<CinematicEvent>();
        double seconds = 0;
        for (; !player.Done && seconds < 300; seconds += 0.02)
            if (player.Advance(0.02, cutYards, ready(player.Phase)) is not CinematicEvent.None and var happened)
                events.Add(happened);
        return (events, seconds, player.Done);
    }

    /// <summary>What only the source can show: the trigger is no longer answered with an instant skip, and
    /// the guard runs where a loading world cannot pass it by.</summary>
    private static void Seams()
    {
        string root = Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient");
        string net = SourceText.Read(Path.Combine(root, "GameLoop", "Scene", "GameLoop.Net.cs"));
        string program = SourceText.Read(Path.Combine(root, "Program.cs"));
        Check(net.Contains("ReceiveCinematic(", StringComparison.Ordinal) &&
              !net.Contains("CompleteCinematic(", StringComparison.Ordinal),
            "SMSG_TRIGGER_CINEMATIC must reach the cinematic player");
        int pump = program.IndexOf("        PumpNet(dt);", StringComparison.Ordinal);
        int guard = program.IndexOf("        GuardCinematic();", StringComparison.Ordinal);
        Check(pump >= 0 && guard > pump && !program[pump..guard].Contains("return;", StringComparison.Ordinal),
            "the cinematic guard must follow the network pump before any early return");
    }

    // ── made-up files ──────────────────────────────────────────────────────────────────────────────

    private static uint F(float value) => BitConverter.SingleToUInt32Bits(value);

    private static byte[] Dbc(int fields, string strings, params uint[][] rows)
    {
        var file = new List<byte>(Encoding.ASCII.GetBytes("WDBC"));
        void Add(uint value) => file.AddRange(BitConverter.GetBytes(value));
        Add((uint)rows.Length);
        Add((uint)fields);
        Add((uint)fields * 4);
        Add((uint)strings.Length);
        foreach (uint[] row in rows)
            foreach (uint value in row) Add(value);
        file.AddRange(Encoding.ASCII.GetBytes(strings));
        return [.. file];
    }

    /// <summary>An MD20 with one sequence (1000 to 3000 ms) and one camera whose eye runs 20 yards.</summary>
    private static byte[] CameraModel()
    {
        const int sequence = 0x140, camera = 0x190, times = 0x220, eyes = 0x240, zeros = 0x2A0;
        var file = new byte[0x340];
        void U(int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(at), value);
        void Track(int at, uint count, int values)
        {
            file[at] = 1;                       // linear
            U(at + 0x0C, count); U(at + 0x10, times);
            U(at + 0x14, count); U(at + 0x18, (uint)values);
        }
        U(0, 0x3032444D);
        U(0x1C, 1); U(0x20, sequence);
        U(0x124, 1); U(0x128, camera);
        U(sequence + 4, 1000); U(sequence + 8, 3000);
        U(times, 1000); U(times + 4, 3000);
        Track(camera + 0x10, 2, eyes);
        U(camera + 0x2C, F(10f)); U(camera + 0x34, F(5f));      // the eye's base point
        U(eyes + 36, F(20f));                                   // the second key, after value/in/out
        Track(camera + 0x38, 1, zeros);
        U(camera + 0x5C, F(1f));                                // the target's base point
        Track(camera + 0x60, 1, zeros);
        return file;
    }

    private static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 0.001f;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Cinematic: " + message);
    }
}
