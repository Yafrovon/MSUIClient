using System.Collections;
using System.Diagnostics;
using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.World;
using MSUIClient.World.Sound;

namespace MSUIClient;

/// <summary>
/// In-world cinematics (SMSG_TRIGGER_CINEMATIC): the race introductions and the few cameras the world
/// places. The authored camera flies through the live world with its narration, under two black bars;
/// the character stands still, the world streams round the camera, and Escape skips. The rules and the
/// clock are <see cref="CinematicLaw"/> and <see cref="CinematicPlayer"/>.
/// </summary>
public sealed partial class GameLoop
{
    private CinematicCatalog? _cinematicCatalog;
    private bool _cinematicCatalogTried;
    private (uint Id, uint Map)? _cinematicPending;     // named by the server, waiting for the loaded world
    private CinematicPlayer? _cinematic;
    private (CinematicShot Shot, CinematicPath Path)[] _cinematicShots = [];
    private Vector3 _cinematicEye, _cinematicCutFrom, _cinematicBody;
    private (float Yaw, float Orbit, float Pitch, float Distance, float Effective) _cinematicCamera;
    private bool _cinematicCameraTaken, _cinematicReload;
    private long _cinematicTick, _cinematicReadySince, _cinematicFallSince, _cinematicVoice;
    private bool? _cinematicAutomated;

    /// <summary>Keys and mouse belong to the cinematic, and the character does not move.</summary>
    private bool CinematicHoldsBody => _cinematic is { HoldsBody: true };

    /// <summary>What the world streams round and is lit for: the character, or a flying camera.</summary>
    private Vector3 StreamingFocus => _cinematic is { CameraFlies: true }
        ? _cinematicEye : _controller?.Position ?? Vector3.Zero;

    /// <summary>MSUI_CINEMATIC=1, or the cinematic probe, lets a scripted run play them.</summary>
    private static readonly bool CinematicsAsked =
        Environment.GetEnvironmentVariable("MSUI_CINEMATIC") == "1" || CinematicProbeSpec is not null;

    /// <summary>A scripted run: nothing may take its camera or its first frames.</summary>
    private bool AutomatedRun => BatchInstrumentActive || (_cinematicAutomated ??=
        Environment.GetEnvironmentVariables().Cast<DictionaryEntry>()
            .Any(pair => CinematicLaw.IsAutomationVariable(pair.Key.ToString() ?? "")));

    /// <summary>SMSG_TRIGGER_CINEMATIC. A second one replaces the first; the server keeps only one, so
    /// it is told "complete" once.</summary>
    private void ReceiveCinematic(uint id)
    {
        Console.WriteLine($"[cinematic] {id} triggered");
        _cinematicPending = (id, _queuedWorldEntry?.Map ?? (uint)_config.Start.Map);
        _cinematic?.Abort();
        StopCinematicVoice();
    }

    private CinematicSituation CinematicSituationNow() => new(
        InWorld: _net is { IsInWorld: true } || CinematicsAsked && _creatorWorldRequested,
        Creator: (_creatorWorldRequested || CreatorLaunchActive) && !CinematicsAsked,
        CommandView: _freeView,
        DrivingAnotherBody: _net is not null && ControlledGuid != LocalPlayerGuid,
        Automated: AutomatedRun && !CinematicsAsked,
        OtherViewOpen: TabletopActive || _ttOpen || _xrayActive || TacticalFreezeBlocksLiveCommands,
        InCombat: _entities.TryGet(LocalPlayerGuid, out Net.WorldEntity self) && self.InCombat,
        LoggingOut: LogoutUiActive,
        CarriedByServer: _taxiLocked || _serverRideSpline is not null || _controller?.Transport is not null);

    /// <summary>Right after the network pump and before any early return of the frame: whatever stops a
    /// cinematic must stop it even while the world is loading or gone.</summary>
    private void GuardCinematic()
    {
        if (_cinematicPending is null && _cinematic is null && !_cinematicReload) return;

        CinematicSituation now = CinematicSituationNow();
        if (!now.InWorld)
        {
            _cinematicPending = null;
            DropCinematic("left the world", tellServer: false);
            return;
        }
        if (_cinematicReload)
        {
            _cinematicReload = false;
            ReloadWorldAroundBody();
            return;
        }
        if (_cinematic is null) return;
        if (_worldLoading || _worldEntryTransitionStage != 0) DropCinematic("the world changed", tellServer: true);
        else if (CinematicLaw.Refusal(now) is { } reason) EndCinematicEarly(reason);
        else if (_controller is not null && _cinematic.CameraFlies &&
                 Vector3.Distance(_controller.Position, _cinematicBody) > CinematicLaw.MovedYards)
            EndCinematicEarly("the character was moved");
    }

    /// <summary>After the body's own camera is settled: start what is waiting, move the running one, and
    /// put the picture's camera on its path.</summary>
    private void UpdateCinematic()
    {
        if (_cinematic is null or { Done: true })
        {
            _cinematic = null;
            if (_cinematicPending is null || !TryStartCinematic()) return;
        }

        CinematicPlayer player = _cinematic!;
        long tick = Stopwatch.GetTimestamp();
        double dt = Stopwatch.GetElapsedTime(_cinematicTick, tick).TotalSeconds;
        _cinematicTick = tick;

        // Where the next cut starts from: the view that was last on screen.
        if (player.Phase != CinematicPhase.Waiting) _cinematicCutFrom = _window.Camera.Position;
        (CinematicShot shot, CinematicPath path) = _cinematicShots[player.Shot];
        Vector3 firstEye = path.Sample(0, shot).Eye;
        CinematicEvent happened = player.Advance(dt, Vector3.Distance(_cinematicCutFrom, firstEye),
            CinematicWorldReady(player));

        switch (happened)
        {
            case CinematicEvent.ShotShown:
                _net?.NextCinematicCamera();
                PlayCinematicVoice(_cinematicShots[player.Shot].Shot.SoundId);
                Console.WriteLine($"[cinematic] shot {player.Shot + 1}/{_cinematicShots.Length}, camera " +
                    $"{_cinematicShots[player.Shot].Shot.CameraId}, {_cinematicShots[player.Shot].Path.DurationSeconds:F1} s");
                break;
            case CinematicEvent.Ended:
                FinishCinematicForServer("ended");
                break;
            case CinematicEvent.ReloadBody:
                _cinematicReload = true;
                break;
        }

        if (player.CameraFlies) FlyCinematicCamera(player);
        else if (_cinematicCameraTaken) ReturnCinematicCamera();
    }

    private void FlyCinematicCamera(CinematicPlayer player)
    {
        (CinematicShot shot, CinematicPath path) = _cinematicShots[player.Shot];
        CinematicPose pose = path.Sample(player.Clock, shot);
        var camera = _window.Camera;
        camera.AuthoredPosition = _cinematicEye = pose.Eye;
        camera.AuthoredTarget = pose.Target;
        camera.AuthoredUp = CinematicLaw.Up(pose.Eye, pose.Target, pose.Roll);
        camera.AuthoredVerticalFieldOfViewRadians = null;
        camera.BobOffset = Vector3.Zero;
        // A character left in first person is seen from outside now.
        camera.EffectiveDistance = MathF.Max(camera.EffectiveDistance, 1f);
        _cinematicCameraTaken = true;
    }

    private void ReturnCinematicCamera()
    {
        _cinematicCameraTaken = false;
        var camera = _window.Camera;
        camera.AuthoredPosition = null;
        camera.AuthoredTarget = null;
        camera.AuthoredUp = null;
        (camera.Yaw, camera.OrbitYaw, camera.Pitch, camera.Distance, camera.EffectiveDistance) = _cinematicCamera;
        camera.ResetFollow();
    }

    private bool TryStartCinematic()
    {
        if (_cinematicPending is not { } pending || _controller is null || _mpq is null ||
            _loadScreen is not null) return false;
        // A fall ends first: the character is held where they are for the whole flight.
        bool falling = !_controller.Grounded && !_controller.Flying && !_controller.Swimming;
        long tick = Stopwatch.GetTimestamp();
        if (!falling) _cinematicFallSince = 0;
        else if (_cinematicFallSince == 0) _cinematicFallSince = tick;
        bool stillFalling = falling && Stopwatch.GetElapsedTime(_cinematicFallSince, tick).TotalSeconds > 5;
        if (falling && !stillFalling) return false;
        _cinematicPending = null;
        _cinematicFallSince = 0;

        string? refusal = stillFalling ? "falling" : pending.Map != (uint)_config.Start.Map
            ? "meant for another map" : CinematicLaw.Refusal(CinematicSituationNow());
        if (refusal is null)
        {
            if (!_cinematicCatalogTried)
            {
                _cinematicCatalogTried = true;
                _cinematicCatalog = CinematicCatalog.Load(_mpq);
            }
            _cinematicShots = [.. (_cinematicCatalog?.Shots(pending.Id) ?? [])
                .Select(shot => (Shot: shot, Path: _mpq.ReadFile(shot.ModelPath) is { } file
                    ? CinematicPath.Parse(file) : null))
                .Where(item => item.Path is not null)
                .Select(item => (item.Shot, item.Path!))];
            if (_cinematicShots.Length == 0) refusal = "its camera is not in the archives";
        }
        if (refusal is not null)
        {
            _net?.CompleteCinematic();
            Console.WriteLine($"[cinematic] {pending.Id} skipped: {refusal}");
            return false;
        }

        _cinematic = new CinematicPlayer([.. _cinematicShots.Select(item => item.Path.DurationSeconds)]);
        _cinematicBody = _controller.Position;
        _cinematicTick = tick;
        _cinematicReadySince = 0;
        var camera = _window.Camera;
        _cinematicCamera = (camera.Yaw, camera.OrbitYaw, camera.Pitch, camera.Distance, camera.EffectiveDistance);
        Console.WriteLine($"[cinematic] {pending.Id} starts, {_cinematicShots.Length} shot(s)");
        return true;
    }

    /// <summary>Is the world there to look at? On the way out: the camera's tile and its buildings and
    /// props, settled for half a second. On the way back: the character's tile and its collision.</summary>
    private bool CinematicWorldReady(CinematicPlayer player)
    {
        if (player.Phase is not (CinematicPhase.Waiting or CinematicPhase.Returning)) return false;
        Vector3 focus = StreamingFocus;
        bool resident = _globalWmoPlacement is not null ||
            _residentCentre == TerrainRenderer.TileAt(focus.X, focus.Y);
        bool ready = resident && (player.Phase == CinematicPhase.Returning
            ? _collisionBuildTask is null
            : (_doodads?.PendingPreloads ?? 0) == 0 && (_wmo?.PendingPreloads ?? 0) == 0);
        if (!ready) { _cinematicReadySince = 0; return false; }
        if (player.Phase == CinematicPhase.Returning) return true;
        long tick = Stopwatch.GetTimestamp();
        if (_cinematicReadySince == 0) _cinematicReadySince = tick;
        return Stopwatch.GetElapsedTime(_cinematicReadySince, tick).TotalSeconds >= 0.5;
    }

    /// <summary>Escape skips. It belongs to the cinematic until the character has control again.</summary>
    private bool ConsumeCinematicEscape()
    {
        if (!CinematicHoldsBody) return false;
        if (_cinematic!.Skip()) FinishCinematicForServer("skipped");
        return true;
    }

    private void EndCinematicEarly(string reason)
    {
        if (_cinematic!.Abort()) FinishCinematicForServer(reason);
    }

    /// <summary>No way back to walk: the world under the character is being replaced.</summary>
    private void DropCinematic(string reason, bool tellServer)
    {
        if (_cinematic is null) return;
        bool running = _cinematic.Phase is not (CinematicPhase.Ending or CinematicPhase.Returning or
            CinematicPhase.Arriving or CinematicPhase.Done);
        _cinematic = null;
        if (_cinematicCameraTaken)
        {
            // The new place has set its own facing; only the zoom is the player's.
            _cinematicCamera = (_window.Camera.Yaw, _window.Camera.OrbitYaw, _cinematicCamera.Pitch,
                _cinematicCamera.Distance, _cinematicCamera.Distance);
            ReturnCinematicCamera();
        }
        StopCinematicVoice();
        if (running && tellServer) _net?.CompleteCinematic();
        if (running) Console.WriteLine($"[cinematic] stopped: {reason}");
    }

    private void FinishCinematicForServer(string reason)
    {
        StopCinematicVoice();
        // A newer trigger is already the server's current one: its own end answers for both.
        if (_cinematicPending is null) _net?.CompleteCinematic();
        Console.WriteLine($"[cinematic] over: {reason}");
    }

    /// <summary>The character's surroundings did not come back in time: load them behind the ordinary
    /// loading screen.</summary>
    private void ReloadWorldAroundBody()
    {
        if (_controller is null || _gl is null || _worldLoading) return;
        Console.WriteLine("[cinematic] the world round the character is loaded again");
        _config.Start.X = _controller.Position.X;
        _config.Start.Y = _controller.Position.Y;
        _config.Start.Z = _controller.Position.Z;
        _config.Start.Orientation = _controller.Yaw;
        TearDownWorldContent();
        _residentCentre = null;
        BeginWorldLoad(_gl);
    }

    private void PlayCinematicVoice(uint soundId)
    {
        StopCinematicVoice();
        if (soundId == 0 || _audioMixer is null || _soundKits is null || !_audioMixer.SoundEnabled ||
            !_soundKits.TryGet(soundId, out SoundEntry kit) || kit.Variants.Count == 0) return;
        // The narration keeps its own loudness: the effects slider does not turn it down.
        _cinematicVoice = _audioMixer.Play(new AudioPlayRequest(_soundKits.PickVariant(kit).Path,
            CinematicLaw.NarrationCategory, Math.Clamp(kit.Volume * _audioMixer.MasterVolume, 0f, 1f),
            Looping: false, RequestedCue: "cinematic-narration", SoundId: soundId, Announce: true));
    }

    private void StopCinematicVoice()
    {
        if (_cinematicVoice != 0) _audioMixer?.Stop(_cinematicVoice);
        _cinematicVoice = 0;
    }

    /// <summary>The bars and the black. True while nothing else of the interface may draw.</summary>
    private bool DrawCinematicScreen()
    {
        if (_cinematic is not { } player) return false;
        Vector2 size = ImGui.GetIO().DisplaySize;
        ImDrawListPtr dl = ImGui.GetForegroundDrawList();
        if (player.CameraFlies)
        {
            float bar = CinematicLaw.BarHeight(size.X, size.Y);
            dl.AddRectFilled(Vector2.Zero, new Vector2(size.X, bar), 0xFF000000);
            dl.AddRectFilled(new Vector2(0f, size.Y - bar), size, 0xFF000000);
        }
        if (player.Curtain > 0f)
            dl.AddRectFilled(Vector2.Zero, size, (uint)MathF.Round(player.Curtain * 255f) << 24);
        if (!player.HoldsBody) return false;
        DrawPlainPointer();
        return true;
    }

    /// <summary>The ordinary pointer for a frame that no other surface draws.</summary>
    private void DrawPlainPointer()
    {
        _window.BeginHardwareCursorFrame();
        TryUseHardwareCursor(WorldCursorKind.Point.ToString());
        _window.EndHardwareCursorFrame();
    }
}
