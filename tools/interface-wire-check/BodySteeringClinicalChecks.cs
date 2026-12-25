using System.Numerics;
using MSUIClient;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Net;
using MSUIClient.Player;
using MSUIClient.World;
using MSUIClient.World.Collision;

/// <summary>
/// The driven body from the keys to the wire: a real controller and a real movement sender are run
/// frame by frame and the packets read back. The camera, pointer and swim rules run as laws.
/// </summary>
internal static class BodySteeringClinicalChecks
{
    private const float Dt = 1f / 60f;
    private const float Degree = MathF.PI / 180f;

    public static void Run()
    {
        CheckAirborneArc();
        CheckFallPackets();
        CheckAimAndGaitPackets();
        CheckPitchPackets();
        CheckHeartbeatOnDemand();
        CheckKeysAndPointer();
        CheckSwimAim();
        CheckZoomAndLens();
        CheckWaterCamera();
        CheckTilt();
        CheckSlopeAndBob();
        CheckSavedViews();
        CheckCameraMatrices();
        CheckWiring();
    }

    // ── jumping and falling ──────────────────────────────────────────────────

    private static void CheckAirborneArc()
    {
        // Two running jumps, one with the key let go in the air and the body turned round: same landing.
        Vector3 held = Jump(new Rig(), _ => new MovementInput { Forward = 1f }).Position;
        Vector3 released = Jump(new Rig(), frame =>
            new MovementInput { Forward = frame < 10 ? 1f : 0f, Yaw = frame < 10 ? 0f : MathF.PI }).Position;
        Check(held.X > 3f && Vector3.Distance(held, released) < .001f,
            $"the keys still steer a running jump ({held.X:F2} against {released.X:F2})");

        // A standing jump has one slow drift, and a second key changes nothing.
        Rig standing = Jump(new Rig(), frame => new MovementInput { Forward = frame < 6 ? 0f : 1f, Strafe = frame < 20 ? 0f : 1f });
        Check(standing.Position.X is > .3f and < 2.5f && MathF.Abs(standing.Position.Y) < .001f,
            $"the standing jump's nudge drifted ({standing.Position})");
        Check(standing.Opcodes.Count(op => op == Op.MSG_MOVE_START_FORWARD) == 1,
            "the standing jump's drift did not announce itself once");

        Rig rooted = new();
        rooted.Step(new MovementInput { Forward = 1f });
        rooted.Step(new MovementInput { Forward = 1f, Jump = true });
        Vector3 before = rooted.Position;
        for (int i = 0; i < 5; i++) rooted.Step(new MovementInput { Anchored = true });
        Check(MathF.Abs(rooted.Position.X - before.X) < .001f, "a root did not stop a jump's travel");
    }

    private static Rig Jump(Rig rig, Func<int, MovementInput> keys)
    {
        rig.Step(keys(0));
        rig.Clear();
        rig.Step(keys(0) with { Jump = true });
        for (int frame = 1; frame < 200 && !rig.Grounded; frame++) rig.Step(keys(frame));
        Check(rig.Grounded, "a flat jump never landed");
        return rig;
    }

    private static void CheckFallPackets()
    {
        // Off a high ledge: no packet of its own, then the long fall is told every half second.
        Rig fall = new(floorZ: 0f, startZ: 60f);
        fall.Report();   // the last word before the ledge
        fall.Clear();
        fall.Step(new MovementInput());
        Check(!fall.Opcodes.Contains(Op.MSG_MOVE_HEARTBEAT), "a walk-off opened with a packet of its own");
        int longFalls = 0;
        for (int i = 0; i < 120 && !fall.Grounded; i++)
        {
            int sent = fall.Opcodes.Count;
            fall.Step(new MovementInput());
            if (fall.Opcodes.Count > sent && fall.Opcodes[^1] == Op.MSG_MOVE_HEARTBEAT &&
                (fall.Info.Flags & (uint)MovementFlags.FallingFar) != 0)
            {
                longFalls++;
                Check(fall.Info.Jump is { } tail && tail.ZSpeed == 0f, "a walk-off was sent as a jump");
            }
        }
        Check(longFalls is >= 2 and <= 4, $"a two second fall sent {longFalls} long-fall heartbeats");

        // A direction pressed in mid-air waits for the landing packet; the release does not stop anything.
        Rig rig = new();
        rig.Step(new MovementInput { Forward = 1f });
        rig.Clear();
        rig.Step(new MovementInput { Forward = 1f, Jump = true });
        Check(rig.Opcodes.SequenceEqual([Op.MSG_MOVE_JUMP]), $"take-off sent {string.Join(',', rig.Opcodes)}");
        rig.Clear();
        for (int i = 0; i < 200 && !rig.Grounded; i++) rig.Step(new MovementInput { Strafe = 1f });
        Check(!rig.Opcodes.Contains(Op.MSG_MOVE_START_STRAFE_RIGHT) && !rig.Opcodes.Contains(Op.MSG_MOVE_STOP) &&
              rig.Opcodes[^1] == Op.MSG_MOVE_FALL_LAND &&
              (rig.Info.Flags & (uint)MovementFlags.StrafeRight) != 0,
            $"keys changed in the air leaked into the arc ({string.Join(',', rig.Opcodes)})");
    }

    private static void CheckAimAndGaitPackets()
    {
        Check(!LocalMovementSender.AimDrifted(.09f, 0f) && LocalMovementSender.AimDrifted(.11f, 0f) &&
              !LocalMovementSender.AimDrifted(.03f, MathF.Tau - .03f),
            "the 0.1 radian aim threshold or its wrap drifted");
        Rig rig = new();
        rig.Clear();
        for (int i = 1; i <= 30; i++) rig.Step(new MovementInput { Yaw = i * .01f });
        Check(rig.Opcodes.Count(op => op == Op.MSG_MOVE_SET_FACING) is 2 or 3,
            $"a slow 0.3 radian mouse turn sent {rig.Opcodes.Count} packets");
        rig.Clear();
        rig.Step(new MovementInput { Yaw = .3f, Walking = true });
        rig.Step(new MovementInput { Yaw = .3f, Walking = true });
        rig.Step(new MovementInput { Yaw = .3f });
        Check(rig.Opcodes.SequenceEqual([Op.MSG_MOVE_SET_WALK_MODE, Op.MSG_MOVE_SET_RUN_MODE]),
            $"the gait flip sent {string.Join(',', rig.Opcodes)}");
    }

    private static void CheckPitchPackets()
    {
        Rig rig = new(floorZ: -100f, startZ: 0f);
        rig.Water = 20f;
        rig.Step(new MovementInput());
        rig.Clear();
        rig.Step(new MovementInput { PitchKeys = -1, Pitch = -.05f });
        rig.Step(new MovementInput { PitchKeys = -1, Pitch = -.3f });
        rig.Step(new MovementInput { Pitch = -.3f });
        Check(rig.Opcodes.SequenceEqual([Op.MSG_MOVE_START_PITCH_DOWN, Op.MSG_MOVE_STOP_PITCH]),
            $"the pitch keys sent {string.Join(',', rig.Opcodes)}");
        rig.Clear();
        rig.Step(new MovementInput { Pitch = -.35f });
        rig.Step(new MovementInput { Pitch = -.6f });
        Check(rig.Opcodes.SequenceEqual([Op.MSG_MOVE_SET_PITCH]) && MathF.Abs(rig.Info.Pitch + .6f) < .001f,
            $"a mouse-steered dive sent {string.Join(',', rig.Opcodes)}");
    }

    private static void CheckHeartbeatOnDemand()
    {
        Rig rig = new();
        rig.Step(new MovementInput { Forward = 1f });
        rig.Clear();
        Check(rig.Report() && rig.Sender.LastOpcode == Op.MSG_MOVE_HEARTBEAT &&
              Vector3.Distance(rig.Info.Position, rig.Position) < .0001f &&
              (rig.Info.Flags & (uint)MovementFlags.Forward) != 0,
            "the pose sent ahead of an area trigger is not the live one");
        rig.Sender.Parked = true;
        Check(!rig.Report(), "a parked body reported a pose");
    }

    // ── keys and pointer ─────────────────────────────────────────────────────

    private static void CheckKeysAndPointer()
    {
        bool[] key = [false, true, true, true, false, true];
        bool was = false;
        int jumps = 0;
        foreach (bool down in key)
        {
            if (BodySteeringLaw.JumpPressed(down, was)) jumps++;
            was = down;
        }
        Check(jumps == 2, "a held jump key repeated or a second press was lost");

        Check(!BodySteeringLaw.MouseTurnsBody((byte)UnitStandState.Sit, translating: false) &&
              !BodySteeringLaw.MouseTurnsBody((byte)UnitStandState.SitChair, translating: false) &&
              BodySteeringLaw.MouseTurnsBody((byte)UnitStandState.Sit, translating: true) &&
              BodySteeringLaw.MouseTurnsBody((byte)UnitStandState.Stand, translating: false),
            "the right-drag turns a seated body, or no longer turns a standing one");

        // Pressed in the world, dragged over a window, released.
        bool world = WorldPointerLaw.Next(true, false, overInterface: false);
        Check(world && WorldPointerLaw.Next(true, world, overInterface: true) &&
              !WorldPointerLaw.Next(false, world, overInterface: false) &&
              !WorldPointerLaw.Next(true, false, overInterface: true),
            "a press changed owner while it was held");
        Check(WorldPointerLaw.WheelReachesWorld(false, false, false) &&
              WorldPointerLaw.WheelReachesWorld(true, true, false) &&
              !WorldPointerLaw.WheelReachesWorld(true, false, false) &&
              !WorldPointerLaw.WheelReachesWorld(true, true, freeSelectMode: true),
            "the wheel over the HUD drifted");
        Check(GameplayInputLaw.KeepsHeldMovement(true, false, false) &&
              !GameplayInputLaw.KeepsHeldMovement(true, true, false) &&
              !GameplayInputLaw.KeepsHeldMovement(false, false, true) &&
              !GameplayInputLaw.KeepsHeldMovement(false, false, false),
            "typing stops a running body, or a modal window does not");
        Check(RepairCursorLaw.Dropped(true, false, false, false) &&
              RepairCursorLaw.Dropped(false, false, true, false) &&
              !RepairCursorLaw.Dropped(true, true, true, true) &&
              !RepairCursorLaw.Dropped(false, true, false, true),
            "the repair cursor's two exits drifted");
    }

    private static void CheckSwimAim()
    {
        const float turn = MathF.PI;
        float Next(float held, bool mouse, float look, int keys, SwimDepthBand band, bool level = true) =>
            SwimAimLaw.Next(held, mouse, look, keys, turn, Dt, band, level);

        Check(SwimAimLaw.Band(1.5f, 0f, 2f) == SwimDepthBand.Surface &&
              SwimAimLaw.Band(2.3f, 0f, 2f) == SwimDepthBand.Submerged &&
              SwimAimLaw.Band(2.6f, 0f, 2f) == SwimDepthBand.Clear,
            "the swimmer's depth bands drifted");
        Check(Next(-.7f, mouse: false, look: .9f, keys: 0, SwimDepthBand.Clear) == -.7f,
            "the camera steers a swimmer without the mouse button");
        Check(Next(-.7f, mouse: true, look: .9f, keys: -1, SwimDepthBand.Clear) == .9f,
            "the mouse does not own the aim while it steers");
        Check(MathF.Abs(Next(0f, false, 0f, 1, SwimDepthBand.Clear) - turn * Dt) < 1e-5f &&
              Next(-1.44f, false, 0f, -1, SwimDepthBand.Clear) == -SwimAimLaw.Limit,
            "the pitch keys' rate or limit drifted");
        Check(Next(-.7f, false, 0f, 0, SwimDepthBand.Surface) == 0f &&
              Next(0f, true, -10f * Degree, 0, SwimDepthBand.Surface) == 0f &&
              Next(0f, true, -30f * Degree, 0, SwimDepthBand.Surface) == -30f * Degree &&
              Next(-.7f, false, 0f, -1, SwimDepthBand.Surface) < -.7f &&
              Next(-.7f, false, 0f, 0, SwimDepthBand.Surface, level: false) == -.7f,
            "levelling at the surface drifted");
    }

    // ── camera ───────────────────────────────────────────────────────────────

    private static void CheckZoomAndLens()
    {
        Check(CameraZoomLaw.Glide(5f, 4f, CameraZoomLaw.GlideSpeed, .06f) is > 4.49f and < 4.51f &&
              CameraZoomLaw.Glide(4.1f, 4f, CameraZoomLaw.GlideSpeed, .06f) == 4f &&
              CameraZoomLaw.Glide(4f, 4f, CameraZoomLaw.GlideSpeed, .06f) == 4f &&
              CameraZoomLaw.NearestOnBody == 0f && CameraZoomLaw.NearestOnRig == new Camera().MinDistance,
            "the zoom glide or its floors drifted");
        foreach ((float aspect, float degrees) in new[] { (4f / 3f, 54.0f), (16f / 10f, 47.7f), (16f / 9f, 44.1f), (21f / 9f, 35.45f) })
            Check(MathF.Abs(CameraZoomLaw.VanillaVerticalDegrees(aspect) - degrees) < .06f,
                $"the 1.12 lens at {aspect:F2} is {CameraZoomLaw.VanillaVerticalDegrees(aspect):F2}");
        Check(!new GameSettings.ViewSettings().VanillaFieldOfView &&
              new GameSettings.ViewSettings().FieldOfView == 70f, "the default lens changed");
    }

    private static void CheckWaterCamera()
    {
        float? Lake(Vector3 point) => point.X < 0f ? 0f : null;   // water behind the body only
        Vector3 up = Vector3.Normalize(new Vector3(-1f, 0f, -.5f));
        float? stop = CameraWaterLaw.StopDistance(new Vector3(1f, 0f, 2.2f), up, 12f, Lake);
        Check(stop is float d && MathF.Abs(2.2f + up.Z * d - CameraWaterLaw.Headroom) < .001f,
            $"a camera swung over the lake went under it ({stop})");
        Check(CameraWaterLaw.StopDistance(new Vector3(1f, 0f, 2.2f), Vector3.Normalize(new Vector3(-1f, 0f, .5f)), 12f, Lake) is null,
            "a camera above the lake was stopped");
        Vector3 rise = Vector3.Normalize(new Vector3(-1f, 0f, 1f));
        float? under = CameraWaterLaw.StopDistance(new Vector3(-1f, 0f, -3f), rise, 12f, Lake);
        Check(under is float u && MathF.Abs(-3f + rise.Z * u + CameraWaterLaw.Headroom) < .001f,
            $"a diver's camera broke the surface ({under})");
        Check(CameraWaterLaw.PivotHeight(2.2f, .5f) == 2.2f &&
              MathF.Abs(CameraWaterLaw.PivotHeight(2.2f, 2.3f) - 2.3f - CameraWaterLaw.PivotAbove) < 1e-5f &&
              MathF.Abs(CameraWaterLaw.PivotHeight(2.2f, 2.5f) - (2.5f - CameraWaterLaw.PivotBelow)) < 1e-5f &&
              CameraWaterLaw.PivotHeight(2.2f, 9f) == 2.2f,
            "the looked-at point sits in the waterline");
    }

    private static void CheckTilt()
    {
        Check(CameraTiltLaw.Holds(true, false, -.1f, true) && !CameraTiltLaw.Holds(true, true, -.1f, true) &&
              !CameraTiltLaw.Holds(true, false, .1f, true) && !CameraTiltLaw.Holds(true, false, -.1f, false) &&
              !CameraTiltLaw.Holds(false, false, -.1f, true),
            "the smart pivot's gate drifted");
        var up = CameraTiltLaw.Route(0f, -.2f, -.3f, 0f, true, 1.45f);
        var down = CameraTiltLaw.Route(.2f, -.2f, .5f, 0f, true, 1.45f);
        var far = CameraTiltLaw.Route(1f, -.2f, -2f, 0f, true, 1.45f);
        Check(up == (.3f, 0f) && down.Tilt == 0f && MathF.Abs(down.PitchDelta - .3f) < 1e-5f &&
              MathF.Abs(far.Tilt - 1.25f) < 1e-5f &&
              CameraTiltLaw.Route(0f, -.2f, -.3f, 0f, false, 1.45f) == (0f, -.3f) &&
              CameraTiltLaw.Route(0f, -.2f, -.3f, .2f, true, 1.45f) == (0f, -.3f) &&
              CameraTiltLaw.Ease(1f, true, .1f) == 1f && CameraTiltLaw.Ease(.1f, false, 1f) == 0f,
            "the smart pivot's split drifted");
    }

    private static void CheckSlopeAndBob()
    {
        float LeanDegrees(float slope) => CameraSlopeLaw.Lean(slope * 3f, 3f) / Degree;
        Check(LeanDegrees(.05f) == 0f && MathF.Abs(LeanDegrees(.1f) - 5f) < .001f &&
              MathF.Abs(LeanDegrees(-.2f) + 10f) < .001f && MathF.Abs(LeanDegrees(.9f) - 20f) < .001f &&
              CameraSlopeLaw.Duration(0f, 5f * Degree) == 3f,
            "follow terrain's steps drifted");
        var ease = new CameraEase();
        ease.Aim(1f, 2f);
        ease.Advance(1f);
        Check(MathF.Abs(ease.Value - .5f) < .001f && ease.Advance(1f) == 1f && !ease.Moving, "the lean's ease drifted");

        Check(CameraBob.Active(true, 0f, true, true) && !CameraBob.Active(true, 1f, true, true) &&
              !CameraBob.Active(false, 0f, true, true) && !CameraBob.Active(true, 0f, false, true),
            "head bob's gate drifted");
        var bob = new CameraBob();
        float widest = 0f;
        for (int i = 0; i < 120; i++) { bob.Advance(true, 7f, Dt); widest = MathF.Max(widest, MathF.Abs(bob.Offset.Right)); }
        for (int i = 0; i < 120; i++) bob.Advance(false, 0f, Dt);
        Check(MathF.Abs(widest - CameraBob.Amplitude) < .001f && bob.Offset == (0f, 0f), "head bob drifted or never settles");
        var plain = new GameSettings.ControlSettings();
        Check(plain is { CameraWaterCollision: true, CameraSmartPivot: true, CameraFollowTerrain: false, CameraHeadBob: false, CameraViews: null },
            "the camera options' stock defaults drifted");
    }

    private static void CheckSavedViews()
    {
        Check(CameraSavedViewLaw.Read(null, 0) == new CameraSavedView(0f, 0f, 0f) &&
              CameraSavedViewLaw.Read(null, 3) == new CameraSavedView(13.88f, 30f, 0f) &&
              CameraSavedViewLaw.Read([1f, 2f], 3) == CameraSavedViewLaw.Default(3),
            "the shipped views drifted");
        var mine = new CameraSavedView(7f, 25f, -40f);
        float[] stored = CameraSavedViewLaw.Write(null, 2, mine);
        Check(CameraSavedViewLaw.Read(stored, 2) == mine && CameraSavedViewLaw.Read(stored, 1) == CameraSavedViewLaw.Default(1) &&
              CameraSavedViewLaw.Read(CameraSavedViewLaw.Write(stored, 0, mine), 0).Distance == 0f,
            "a stored view did not come back, or first person was stored over");
        Check(CameraSavedViewLaw.Step(0, false) is null && CameraSavedViewLaw.Step(4, true) is null &&
              CameraSavedViewLaw.Step(1, true) == 2 && CameraSavedViewLaw.Duration(0f, 0f, 0f, 180f) == .1f &&
              CameraSavedViewLaw.Duration(40f, 0f, 0f, 180f) == 2f,
            "stepping through the views drifted");
    }

    private static void CheckCameraMatrices()
    {
        var camera = new Camera { Target = new Vector3(10f, 20f, 30f), Yaw = .7f, Pitch = -.2f, Distance = 6f, EffectiveDistance = 2f };
        Vector3 seat = camera.Position;
        Vector3 forward = camera.Forward;
        Check(Vector3.Distance(Vector3.Normalize(camera.EyeTarget - seat), forward) < .0001f, "the plain camera looks past its body");
        camera.TiltHolds = true;
        Check(camera.RouteLookPitch(-.3f, 0f) == 0f && camera.Position == seat && camera.Forward.Z > forward.Z,
            "a tilt moved the camera, or did not look up");
        Vector4 ahead = Vector4.Transform(new Vector4(seat + camera.Forward * 5f, 1f), camera.View);
        Check(MathF.Abs(ahead.X) < .001f && MathF.Abs(ahead.Y) < .001f && ahead.Z < 0f, "the drawn view and the tilt disagree");
        camera.ViewTilt = 0f;
        camera.ViewFlip = MathF.PI;
        Check(Vector2.Distance(new(camera.Forward.X, camera.Forward.Y), new(-forward.X, -forward.Y)) < .0001f &&
              camera.Yaw == .7f && camera.OrbitYaw == 0f, "looking behind turned the body");
        camera.SetFacingKeepingView(.7f);
        Check(camera.OrbitYaw == 0f, "looking behind leaked into the orbit");
        var close = new Camera { Distance = 0f, EffectiveDistance = 0f };
        Check(float.IsFinite(close.View.M11) && float.IsFinite(close.RelativeView.M43), "a zoom of 0 has no view");
    }

    private static void CheckWiring()
    {
        string root = ClientConfig.FindRepoRoot();
        string Read(params string[] parts) => SourceText.Read(Path.Combine([root, "MSUIClient", .. parts]));
        string program = Read("Program.cs"), window = Read("Engine", "ClientWindow.cs");
        string steering = Read("GameLoop", "Scene", "GameLoop.BodySteering.cs");
        string camera = Read("GameLoop", "Scene", "GameLoop.CameraOptions.cs");
        string triggers = Read("GameLoop", "Scene", "GameLoop.Instances.cs");
        Check(program.Contains("bool mouseSteering = _window.WorldRightHeld;", StringComparison.Ordinal) &&
              program.Contains("Anchored = controllerRooted || controllerIceBlockFrozen", StringComparison.Ordinal) &&
              program.Contains("HoldSeatedFacing(translating);", StringComparison.Ordinal) &&
              program.Contains("float reach = StepBodyCamera(dt);", StringComparison.Ordinal) &&
              program.Contains("allowed = StopCameraAtWater(eye, dir, allowed);", StringComparison.Ordinal) &&
              window.Contains("_lookTurnsCharacter = WorldRightHeld;", StringComparison.Ordinal),
            "body steering or the camera options are no longer wired");
        Check(!steering.Contains("PlayerGuid", StringComparison.Ordinal) && !camera.Contains("PlayerGuid", StringComparison.Ordinal) &&
              steering.Contains("ControllerOwnsControlledBodyPose", StringComparison.Ordinal),
            "body steering reads the session character instead of the driven body");
        int report = triggers.IndexOf("ReportDrivenBodyPose();", StringComparison.Ordinal);
        Check(report > 0 && triggers.IndexOf("_net?.AreaTrigger(", report, StringComparison.Ordinal) > report &&
              triggers.Contains("triggerBody.IsDead) return;", StringComparison.Ordinal),
            "an area trigger goes out without the body's pose, or for a dead body");
    }

    /// <summary>A body on a flat floor with a live sender, stepped the way the game loop steps it.</summary>
    private sealed class Rig
    {
        private readonly CharacterController _controller;
        private readonly NetworkClient _net = new(new NetSettings("localhost", 0, 0, "", "", null, null, 0, false));
        private double _now = 1.0;

        public LocalMovementSender Sender { get; } = new();
        public List<Op> Opcodes { get; } = [];
        public float? Water { get; set; }
        public Vector3 Position => _controller.Position;
        public bool Grounded => _controller.Grounded;
        public MovementInfo Info => Sender.LastInfo ?? throw new InvalidDataException("nothing was sent");

        public Rig(float floorZ = 0f, float? startZ = null)
        {
            var floor = new CollisionWorld();
            floor.AddTriangle(new(-200f, -200f, floorZ), new(200f, -200f, floorZ), new(200f, 200f, floorZ));
            floor.AddTriangle(new(-200f, -200f, floorZ), new(200f, 200f, floorZ), new(-200f, 200f, floorZ));
            floor.Build();
            _controller = new CharacterController(new TerrainRenderer(null!, new ClientConfig(), null!, null!),
                new ClientConfig.MovementConfig()) { Collision = floor, TerrainAbsentByDesign = true };
            _controller.Teleport(0f, 0f, startZ ?? floorZ + .05f);
            Sender.Reset(0f);
            if (startZ is null)
                for (int i = 0; i < 60 && !Grounded; i++) Step(new MovementInput());
        }

        public void Clear() => Opcodes.Clear();

        public bool Report() => Sender.SendHeartbeat(_net, _controller, MovementFlags.None, _now);

        public void Step(MovementInput input)
        {
            _controller.LiquidSurfaceZ = Water;
            bool wasGrounded = _controller.Grounded, wasSwimming = _controller.Swimming;
            float fallMs = _controller.FallTimeMs;
            _controller.Update(Dt, input);
            bool jumped = input.Jump && _controller.Velocity.Z > 0f &&
                (wasGrounded && !_controller.Grounded || wasSwimming && !_controller.Swimming);
            bool landed = !wasGrounded && _controller.Grounded;
            _now += Dt;
            Sender.Update(_net, _controller, input, 0f, jumped, landed,
                (uint)MathF.Round(landed ? fallMs + Dt * 1000f : _controller.FallTimeMs), MovementFlags.None, _now);
            Opcodes.AddRange(Sender.LastUpdateOpcodes);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
