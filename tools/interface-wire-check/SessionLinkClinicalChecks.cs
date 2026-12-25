using System.Diagnostics;
using MSUIClient;
using MSUIClient.Net;

/// <summary>The real network client against servers on this machine: what the player is told, and
/// where the session ends up, when a login takes an unusual turn.</summary>
internal static class SessionLinkClinicalChecks
{
    private const ulong Tester = 7;

    public static void Run()
    {
        PinVectors();
        PinThenQueueThenWarden();
        WrongPin();
        SurveyLogon();
        EnterWorldLimits();
        DamagedAccountData();
        ChangeRealm();
        RememberedRealm();
        CancelWhileConnecting();
        PlayerPaths();
    }

    private static void PinVectors()
    {
        Check(string.Concat(PinLoginLaw.Grid(0)) == "0123456789" &&
              string.Concat(PinLoginLaw.Grid(1)) == "1023456789" &&
              string.Concat(PinLoginLaw.Grid(0x12345678)) == "6321987045" &&
              string.Concat(PinLoginLaw.Grid(3628799)) == "9876543210" &&
              string.Concat(PinLoginLaw.Grid(uint.MaxValue)) == "5820493176", "PIN pad order");
        byte[] server = Enumerable.Range(0, 16).Select(i => (byte)(i * 7 + 3)).ToArray();
        byte[] client = Enumerable.Range(0, 16).Select(i => (byte)(i * 11 + 5)).ToArray();
        Check(Convert.ToHexString(PinLoginLaw.Hash(server, [3, 1, 4, 1, 5], client)) ==
              "2ADB828BD7FB392698E25A06932267AD5258FA90", "PIN hash");
        Check(!PinLoginLaw.Acceptable(3) && PinLoginLaw.Acceptable(4) &&
              PinLoginLaw.Acceptable(10) && !PinLoginLaw.Acceptable(11), "PIN length");
    }

    private static void PinThenQueueThenWarden()
    {
        var drop = new TaskCompletionSource();
        var admit = new TaskCompletionSource();
        using var servers = new FakeLoginServers
        {
            PinPositions = [3, 1, 4, 1],
            World = async link =>
            {
                await link.Send(Op.SMSG_WARDEN_DATA, 1, 2, 3);
                await link.Send(Op.SMSG_AUTH_RESPONSE, 0x1B, 0, 0, 0, 0, 0, 0, 0, 0, 0, 5, 0, 0, 0);
                await link.Send(Op.SMSG_AUTH_RESPONSE, 0x1B, 3, 0, 0, 0);
                await admit.Task;
                await link.ToCharacterSelect();
                await drop.Task;
            },
        }.Start();
        using NetworkClient net = Connect(servers);
        Until(net, () => net.State == NetState.PinEntry, "the PIN pad opens");
        Check(net.PinGrid.SequenceEqual(PinLoginLaw.Grid(servers.PinSeed)), "the pad shows the server's order");
        Check(!net.SubmitPin([1, 2, 3]) && net.SubmitPin([3, 1, 4, 1]), "a PIN has at least four digits");
        Until(net, () => net.TryGetQueue(out uint place, out _) && place == 3, "the queue position is shown");
        admit.SetResult();
        Until(net, () => net.State == NetState.CharacterSelect, "the queue lets us in and Warden is read past");
        Check(!net.TryGetQueue(out _, out _) && net.Characters.Single().Guid == Tester, "roster after the queue");
        drop.SetResult();
        Until(net, () => net.State == NetState.Failed, "a link lost at character select is noticed");
        Check(net.Failure == LoginFailureLaw.WardenDisconnect, "the Warden server is named as the reason");
        Check(servers.Error is null, $"fake server: {servers.Error}");
    }

    private static void WrongPin()
    {
        using var servers = new FakeLoginServers { PinPositions = [3, 1, 4, 1] }.Start();
        using NetworkClient net = Connect(servers);
        Until(net, () => net.State == NetState.PinEntry, "the PIN pad opens");
        net.SubmitPin([3, 1, 4, 2]);
        Until(net, () => net.State == NetState.Failed, "a wrong PIN is refused");
        Check(net.Failure?.Key == "LOGIN_UNKNOWN_ACCOUNT_PIN", "the refusal mentions the PIN");
    }

    private static void SurveyLogon()
    {
        using var servers = new FakeLoginServers
        {
            Survey = true,
            World = async link => { await link.ToCharacterSelect(); await link.Idle(); },
        }.Start();
        using NetworkClient net = Connect(servers);
        Until(net, () => net.State == NetState.CharacterSelect, "success with a survey is a success");
    }

    private static void EnterWorldLimits()
    {
        using (var silent = new FakeLoginServers
        {
            World = async link =>
            {
                await link.ToCharacterSelect();
                await link.Expect(Op.CMSG_PLAYER_LOGIN);
                await link.Idle();
            },
        }.Start())
        {
            using NetworkClient net = Connect(silent, enterWorldMs: 700);
            Until(net, () => net.State == NetState.CharacterSelect, "character select");
            net.SelectCharacter(Tester);
            Until(net, () => net.State == NetState.Failed, "Enter World gives up on a silent server");
            Check(net.Failure == LoginFailureLaw.EnterWorldTimedOut, "the reason is the silence");
        }
        using (var dropping = new FakeLoginServers
        {
            World = async link => { await link.ToCharacterSelect(); await link.Expect(Op.CMSG_PLAYER_LOGIN); },
        }.Start())
        {
            using NetworkClient net = Connect(dropping);
            Until(net, () => net.State == NetState.CharacterSelect, "character select");
            net.SelectCharacter(Tester);
            Until(net, () => net.State == NetState.Failed, "a link lost after Enter World ends the wait");
            Check(net.Failure == LoginFailureLaw.Disconnected, "the reason is the lost link");
        }
    }

    private static void DamagedAccountData()
    {
        using var servers = new FakeLoginServers
        {
            World = async link =>
            {
                await link.ToCharacterSelect();
                await link.Expect(Op.CMSG_PLAYER_LOGIN);
                await link.Send(Op.SMSG_LOGIN_VERIFY_WORLD, new byte[20]);
                await link.Send(Op.SMSG_ACCOUNT_DATA_MD5, 1, 2, 3);
                await link.Send(Op.SMSG_UPDATE_ACCOUNT_DATA, 0xFF, 0xFF, 0xFF, 0xFF, 1);
                await link.Send(Op.SMSG_NOTIFICATION, 0x41, 0);
                await link.Idle();
            },
        }.Start();
        using NetworkClient net = Connect(servers);
        Until(net, () => net.State == NetState.CharacterSelect, "character select");
        net.SelectCharacter(Tester);
        bool arrived = false;
        Until(net, () =>
        {
            while (net.TryDequeue(out ushort opcode, out _, out _)) arrived |= opcode == (ushort)Op.SMSG_NOTIFICATION;
            return arrived;
        }, "packets after damaged account data still arrive");
        Check(net.State == NetState.InWorld, "damaged account data does not disconnect");
    }

    private static void ChangeRealm()
    {
        using var servers = new FakeLoginServers
        {
            World = async link => { await link.ToCharacterSelect(); await link.Expect(Op.CMSG_PLAYER_LOGIN); await link.Send(Op.SMSG_LOGIN_VERIFY_WORLD, new byte[20]); await link.Idle(); },
        }.Start();
        using NetworkClient net = Connect(servers);
        Until(net, () => net.State == NetState.CharacterSelect, "character select");
        servers.Realms = ["Alpha", "Beta"];
        Check(net.RequestRealmSelection(), "Change Realm");
        Until(net, () => net.State == NetState.RealmSelect && net.Realms.Count == 2, "a fresh realm list");
        Check(net.CancelRealmSelection(), "Cancel");
        Until(net, () => net.State == NetState.CharacterSelect, "Cancel returns to character select");
        Check(servers.WorldConnections == 1 && servers.Logons == 1, "without a new login");
        net.SelectCharacter(Tester);
        Until(net, () => net.State == NetState.InWorld, "and the character still enters");

        using NetworkClient other = Connect(servers);
        Until(other, () => other.State == NetState.RealmSelect, "two realms are offered");
        Check(!other.CancelRealmSelection(), "there is no character select to return to yet");
        other.SelectRealm(other.Realms[1]);
        Until(other, () => other.State == NetState.CharacterSelect && other.RealmName == "Beta", "the picked realm");
    }

    private static void RememberedRealm()
    {
        using var servers = new FakeLoginServers
        {
            Realms = ["Alpha", "Beta"],
            World = async link => { await link.ToCharacterSelect(); await link.Idle(); },
        }.Start();
        using NetworkClient net = Connect(servers, remembered: "beta");
        Until(net, () => net.State == NetState.CharacterSelect, "the remembered realm is entered unasked");
        Check(net.RealmName == "Beta", "and it is the right one");
        using NetworkClient gone = Connect(servers, remembered: "Gamma");
        Until(gone, () => gone.State == NetState.RealmSelect, "a realm that is gone asks again");
    }

    private static void CancelWhileConnecting()
    {
        using var servers = new FakeLoginServers { Mute = true }.Start();
        using NetworkClient net = Connect(servers);
        Thread.Sleep(150);
        long started = Stopwatch.GetTimestamp();
        net.Stop();
        Check(Stopwatch.GetElapsedTime(started).TotalMilliseconds < 900, "Cancel does not wait for the server");
        Check(net.State == NetState.Disconnected && net.Failure is null, "and is not reported as an error");
    }

    /// <summary>GameLoop needs a window, so its two ways out of the world are read, not run.</summary>
    private static void PlayerPaths()
    {
        string root = Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient", "GameLoop");
        string net = SourceText.Read(Path.Combine(root, "Scene", "GameLoop.Net.cs"));
        string lost = SourceText.Read(Path.Combine(root, "Scene", "GameLoop.SessionReset.cs"));
        string logout = SourceText.Read(Path.Combine(root, "Panels", "GameLoop.Logout.cs"));
        int branch = net.IndexOf("if (net.State is NetState.Failed or NetState.Disconnected)", StringComparison.Ordinal);
        int alive = net.IndexOf("_sessionLossHandled = false;", StringComparison.Ordinal);
        int call = net.IndexOf("LeaveLostSession();", StringComparison.Ordinal);
        Check(branch > 0 && call > branch && alive > call, "PumpNet leaves a lost session");
        int method = lost.IndexOf("private void LeaveLostSession()", StringComparison.Ordinal);
        Check(method > 0 && lost.IndexOf("ResetWorldSession(", method, StringComparison.Ordinal) > method,
            "a lost session uses the shared reset");
        int shared = logout.IndexOf("private void ResetWorldSession(", StringComparison.Ordinal);
        int end = logout.IndexOf("private void RestoreGlueScenes()", StringComparison.Ordinal);
        Check(shared > 0 && end > shared, "shared reset");
        string body = logout[shared..end];
        foreach (string line in (string[])["_worldLoadStarted = false;", "_loadScreen = null;", "_worldLoading = false;",
            "_worldportAckPending = false;", "_entities.Clear();", "ResetSuiControl();"])
            Check(body.Contains(line, StringComparison.Ordinal), $"the shared reset lacks {line}");
        Check(logout.Contains("ResetWorldSession(\"logout returned to character select\");", StringComparison.Ordinal),
            "a clean logout uses the shared reset");
    }

    private static NetworkClient Connect(FakeLoginServers servers, int enterWorldMs = 20_000, string remembered = "")
    {
        var net = new NetworkClient(new NetSettings("127.0.0.1", servers.RealmPort, 1, FakeLoginServers.Account,
            FakeLoginServers.Password, TimeoutMs: 5000, EnterWorldTimeoutMs: enterWorldMs)) { RememberedRealm = remembered };
        net.Start();
        return net;
    }

    private static void Until(NetworkClient net, Func<bool> done, string what)
    {
        long started = Stopwatch.GetTimestamp();
        while (!done())
        {
            if (Stopwatch.GetElapsedTime(started).TotalSeconds > 10)
                throw new InvalidOperationException($"session link: {what} (state {net.State}: {net.Status})");
            Thread.Sleep(10);
        }
    }

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException($"session link: {what}");
    }
}
