using System.Diagnostics;

namespace MSUIClient.Net;

// The parts of a session the player waits on: closing a socket that is still connecting, the PIN
// pad, the full-realm queue, changing realm without leaving character select, and the words shown
// when any of it fails.
public sealed partial class NetworkClient
{
    /// <summary>For the crash report, which removes these words from its text.</summary>
    internal string[] LoginSecrets => [_cfg.Account, _cfg.Password];

    private const int ParkPollMs = 100;

    private readonly object _linkLock = new();
    private IDisposable? _realmSocket;
    private IDisposable? _worldSocket;
    private RealmListLink? _realmLink;
    private LoginNotice? _failure;
    private LoginNotice? _notice;
    private bool _pinAsked;

    /// <summary>Why the session ended, for the login dialog. Null when the player ended it.</summary>
    public LoginNotice? Failure { get { lock (_linkLock) return _failure; } }

    /// <summary>The realm entered last; picked without asking when the server still offers it.</summary>
    public string RememberedRealm { get; set; } = "";

    /// <summary>Take a message for character select, where the session itself is still good.</summary>
    public bool TryTakeNotice(out LoginNotice notice)
    {
        lock (_linkLock)
        {
            notice = _notice ?? default;
            bool any = _notice is not null;
            _notice = null;
            return any;
        }
    }

    /// <summary>End the session for a reason found on this side. Keeps an earlier reason.</summary>
    public void StopBecause(string message)
    {
        if (State != NetState.Failed)
        {
            lock (_linkLock) _failure = new LoginNotice("", message);
            State = NetState.Failed;
            _status = $"failed: {message}";
        }
        Stop();
    }

    private void Fail(Exception error)
    {
        NetState stage = State;
        bool warden = _session?.WardenAskedRecently == true;
        lock (_linkLock) _failure = LoginFailureLaw.Describe(error, stage, warden, _pinAsked);
        Fail(error.Message);
    }

    private void ResetSessionLink()
    {
        CloseSockets();
        lock (_linkLock) { _failure = null; _notice = null; }
        _pinAsked = false;
        ResetQueue();
        ClearPin();
        lock (_realmSelectionLock) { _realmSwitching = false; _realmSwitchCancelled = false; }
    }

    // --- sockets --------------------------------------------------------------------------------

    private void TrackSocket(ref IDisposable? slot, IDisposable socket)
    {
        lock (_linkLock)
        {
            slot = socket;
            if (_running) return;
        }
        socket.Dispose();
        throw new OperationCanceledException("the connection was cancelled");
    }

    private void CloseSockets()
    {
        CloseRealmSockets();
        IDisposable? world;
        lock (_linkLock) { world = _worldSocket; _worldSocket = null; }
        try { world?.Dispose(); } catch { }
    }

    private void CloseRealmSockets()
    {
        IDisposable? socket; RealmListLink? link;
        lock (_linkLock)
        {
            socket = _realmSocket; link = _realmLink;
            _realmSocket = null; _realmLink = null;
        }
        try { link?.Dispose(); } catch { }
        try { socket?.Dispose(); } catch { }
    }

    private LogonResult LogOn(TimeSpan timeout)
    {
        _pinAsked = false;
        LogonResult logon = RealmClient.Logon(_cfg.RealmdHost, _cfg.RealmdPort, _account, _password, timeout,
            new LogonHooks
            {
                Opened = socket => TrackSocket(ref _realmSocket, socket),
                Pin = WaitForPin,
                KeepLink = true,
            });
        lock (_linkLock) _realmLink = logon.Link;
        return logon;
    }

    // --- PIN ------------------------------------------------------------------------------------

    private readonly ManualResetEventSlim _pinReady = new(false);
    private readonly object _pinLock = new();
    private byte[]? _pinPositions;
    private byte[] _pinGrid = [];

    /// <summary>The digit at each of the ten pad positions, while <see cref="NetState.PinEntry"/>.</summary>
    public IReadOnlyList<byte> PinGrid => Volatile.Read(ref _pinGrid);

    /// <summary>Send the pad positions the player pressed. The caller keeps no copy.</summary>
    public bool SubmitPin(ReadOnlySpan<byte> positions)
    {
        if (State != NetState.PinEntry || !PinLoginLaw.Acceptable(positions.Length)) return false;
        lock (_pinLock) _pinPositions = positions.ToArray();
        _pinReady.Set();
        return true;
    }

    private byte[] WaitForPin(uint seed)
    {
        ClearPin();
        _pinAsked = true;
        NetState before = State;
        string status = _status;
        Volatile.Write(ref _pinGrid, PinLoginLaw.Grid(seed));
        SetState(NetState.PinEntry, "the server asks for a PIN");
        while (!_pinReady.Wait(ParkPollMs))
            if (!_running || RealmSwitchCancelled) break;
        byte[]? positions;
        lock (_pinLock) { positions = _pinPositions; _pinPositions = null; }
        _pinReady.Reset();
        if (positions is null || !_running) throw new OperationCanceledException("PIN entry was cancelled");
        SetState(before, status);
        return positions;
    }

    private void ClearPin()
    {
        lock (_pinLock)
        {
            if (_pinPositions is not null) Array.Clear(_pinPositions);
            _pinPositions = null;
        }
        _pinReady.Reset();
    }

    // --- queue ----------------------------------------------------------------------------------

    private readonly List<(double At, uint Position)> _queueSamples = [];
    private uint _queuePosition;
    private bool _queued;

    /// <summary>Our place in a full realm's queue, or false when we are not in one.</summary>
    public bool TryGetQueue(out uint position, out double? secondsLeft)
    {
        lock (_linkLock)
        {
            position = _queuePosition;
            secondsLeft = _queued ? WorldQueueLaw.SecondsLeft(_queueSamples, Seconds()) : null;
            return _queued;
        }
    }

    private void OnQueued(uint position)
    {
        lock (_linkLock)
        {
            _queued = true;
            _queuePosition = position;
            _queueSamples.Add((Seconds(), position));
            if (_queueSamples.Count > WorldQueueLaw.Samples) _queueSamples.RemoveAt(0);
        }
        Console.WriteLine($"[net] {RealmName} is full: position {position} in the queue");
    }

    private void ResetQueue()
    {
        lock (_linkLock) { _queued = false; _queuePosition = 0; _queueSamples.Clear(); }
    }

    private static double Seconds() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    // --- parked at character select -------------------------------------------------------------

    /// <summary>Wait for the player's next request, noticing a link that closes meanwhile.</summary>
    private void WaitForPick()
    {
        while (!_pick.Wait(ParkPollMs))
        {
            if (!_running) return;
            _session!.PollIdle();
        }
    }

    // --- change realm ---------------------------------------------------------------------------

    private bool _realmSwitching;
    private bool _realmSwitchCancelled;
    private bool RealmSwitchCancelled { get { lock (_realmSelectionLock) return _realmSwitchCancelled; } }

    /// <summary>Leave the realm list for character select, whose session is still open. False when
    /// there is no such session to go back to.</summary>
    public bool CancelRealmSelection()
    {
        lock (_realmSelectionLock)
        {
            if (!_realmSwitching) return false;
            _realmSwitchCancelled = true;
            _realmPick.Set();
        }
        // From the list itself the realm link stays, so asking again needs no new logon.
        if (State != NetState.RealmSelect) CloseRealmSockets();
        return true;
    }

    /// <summary>
    /// Offer the realm list while the current world session stays open. Null means the player backed
    /// out or the list could not be read; either way character select carries on.
    /// </summary>
    private (LogonResult Logon, RealmInfo Realm)? ChooseOtherRealm(LogonResult current, TimeSpan timeout)
    {
        try
        {
            RealmListLink? link;
            lock (_linkLock) link = _realmLink;
            LogonResult logon = current;
            List<RealmInfo>? realms = null;
            if (link is not null)
            {
                try { realms = link.Request(); }
                catch (Exception ex) when (_running && !RealmSwitchCancelled)
                {
                    Console.WriteLine($"[net] realm link is gone ({ex.Message}); logging on again");
                    CloseRealmSockets();
                }
            }
            if (realms is null)
            {
                logon = LogOn(timeout);
                realms = logon.Realms;
            }
            if (realms.Count == 0)
            {
                lock (_linkLock) _notice = LoginFailureLaw.RealmListEmpty;
                return null;
            }
            return WaitForRealm(realms, forceSelection: true) is { } realm ? (logon, realm) : null;
        }
        catch (Exception ex) when (_running)
        {
            if (!RealmSwitchCancelled)
            {
                Console.WriteLine($"[net] realm list failed: {ex.Message}");
                lock (_linkLock)
                    _notice = ex is AuthRejectException refused
                        ? LoginFailureLaw.Realm(refused.Code, _pinAsked) : LoginFailureLaw.RealmListFailed;
                CloseRealmSockets();
            }
            return null;
        }
        finally
        {
            lock (_realmSelectionLock) { _realmSwitching = false; _realmSwitchCancelled = false; }
        }
    }

    // --- in world -------------------------------------------------------------------------------

    /// <summary>Until the world answers a character login, a read may not outlast the deadline.</summary>
    /// <returns>True while that answer is still outstanding.</returns>
    private bool LimitWorldEntry(WorldSession session, long deadline)
    {
        if (State != NetState.EnteringWorld) { session.ReadTimeoutMs = 0; return false; }
        long left = deadline - Environment.TickCount64;
        if (left <= 0) throw new TimeoutException("the world server never confirmed the character login");
        session.ReadTimeoutMs = (int)Math.Min(left, int.MaxValue);
        return true;
    }

    /// <summary>Server copies of settings are a cache: a damaged one is dropped, never fatal.</summary>
    private void ReadAccountData(WorldSession session, Op opcode, byte[] body)
    {
        uint[] wanted = [];
        try
        {
            if (opcode == Op.SMSG_ACCOUNT_DATA_MD5) wanted = AccountData.ApplyDigests(body);
            else if (!AccountData.ApplyUpdate(body))
                Console.WriteLine("[net] account cache response was unrequested or did not match its digest");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[net] damaged account data ignored: {ex.Message}");
        }
        foreach (uint type in wanted) session.RequestAccountData(type);
    }
}
