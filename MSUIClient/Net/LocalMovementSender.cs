using System.Numerics;
using MSUIClient.Player;

namespace MSUIClient.Net;

/// <summary>
/// Diffs the controlled avatar's movement into the build-5875 MSG_MOVE_*
/// transition stream. The server extrapolates from these flags, so every start
/// edge needs a matching stop and moving poses need periodic heartbeats.
/// </summary>
public sealed class LocalMovementSender
{
    private const double HeartbeatSeconds = 0.5;
    private const uint ForwardBackMask = (uint)(MovementFlags.Forward | MovementFlags.Backward);
    private const uint StrafeMask = (uint)(MovementFlags.StrafeLeft | MovementFlags.StrafeRight);
    private const uint TurnMask = (uint)(MovementFlags.TurnLeft | MovementFlags.TurnRight);
    private const uint PitchMask = (uint)(MovementFlags.PitchUp | MovementFlags.PitchDown);

    /// <summary>A new facing or pitch is worth a packet only this far from the last one sent.</summary>
    public const float AimThreshold = 0.1f;
    private const MovementFlags RootIncompatibleFlags =
        MovementFlags.Forward | MovementFlags.Backward |
        MovementFlags.StrafeLeft | MovementFlags.StrafeRight |
        MovementFlags.PitchUp | MovementFlags.PitchDown |
        MovementFlags.Falling | MovementFlags.FallingFar |
        MovementFlags.SplineEnabled;

    private uint _previousFlags;
    private float _previousFacing;
    private float _previousPitch;
    private float _sentFacing;
    private float _sentPitch;
    private double _lastHeartbeat;
    private bool _initialized;
    private readonly List<Op> _lastUpdateOpcodes = [];

    /// <summary>
    /// External park (possession pending, freecam): flush one MSG_MOVE_STOP,
    /// then send nothing until unparked — same server-invisible behaviour as
    /// free-fly. The controller keeps simulating locally.
    /// </summary>
    public bool Parked { get; set; }

    public long PacketsSent { get; private set; }
    public Op? LastOpcode { get; private set; }
    public uint LastFlags => _previousFlags;
    public IReadOnlyList<Op> LastUpdateOpcodes => _lastUpdateOpcodes;

    /// <summary>The pose block of the last packet, for traces and checks.</summary>
    public MovementInfo? LastInfo { get; private set; }

    public void Reset(float facing)
    {
        _previousFlags = 0;
        _previousFacing = _sentFacing = Normalize(facing);
        _previousPitch = _sentPitch = 0f;
        _lastHeartbeat = 0;
        _initialized = true;
        PacketsSent = 0;
        LastOpcode = null;
    }

    /// <summary>
    /// Flush moving flags before acknowledging a server root. The subsequent root ack carries
    /// MOVEFLAG_ROOT itself; the ordinary movement stream remains parked until input is ungated.
    /// </summary>
    public void ParkForRoot(NetworkClient net, CharacterController controller)
        => Park(net, controller.Position, Normalize(controller.Yaw));

    /// <summary>Live mover state used by addressed movement acknowledgements.</summary>
    public MovementInfo SnapshotForAck(CharacterController controller,
        MovementFlags extraFlags = MovementFlags.None)
    {
        const MovementFlags controllerStateMask = MovementFlags.WaterWalking |
            MovementFlags.FeatherFalling | MovementFlags.Hover | MovementFlags.Swimming |
            MovementFlags.OnTransport;
        MovementFlags flags = (MovementFlags)_previousFlags & ~controllerStateMask;
        flags |= controller.GrantedMovementFlags;
        if (controller.Swimming) flags |= MovementFlags.Swimming;
        if (controller.Transport is not null) flags |= MovementFlags.OnTransport;
        flags |= extraFlags;
        var info = MovementInfo.Create(controller.Position, Normalize(controller.Yaw), flags);
        if (controller.Swimming) info.Pitch = controller.SwimPitch;
        info.Transport = controller.Transport;
        info.FallTime = (uint)Math.Clamp(MathF.Round(controller.FallTimeMs), 0f, uint.MaxValue);
        if ((flags & MovementFlags.Falling) != 0)
        {
            Vector2 horizontal = new(controller.HorizontalVelocity.X, controller.HorizontalVelocity.Y);
            float speed = horizontal.Length();
            float cos = speed > 1e-4f ? horizontal.X / speed : MathF.Cos(controller.Yaw);
            float sin = speed > 1e-4f ? horizontal.Y / speed : MathF.Sin(controller.Yaw);
            info.Jump = controller.ForcedJump ?? new JumpInfo(controller.FallResetArc ? 0 : 0f - controller.LaunchSpeed, cos, sin, speed);
        }
        return info;
    }

    /// <summary>
    /// Report the live pose now, ahead of a request the server judges by position. Sends nothing
    /// while the stream is parked or free-flying, when the server's own pose is the right one.
    /// </summary>
    public bool SendHeartbeat(NetworkClient net, CharacterController controller,
        MovementFlags extraFlags, double nowSeconds)
    {
        if (!_initialized || Parked || controller.Flying) return false;
        MovementInfo info = SnapshotForAck(controller, extraFlags);
        net.SendMovement(Op.MSG_MOVE_HEARTBEAT, info);
        PacketsSent++;
        LastOpcode = Op.MSG_MOVE_HEARTBEAT;
        LastInfo = info;
        _sentFacing = info.Orientation;
        if (controller.Swimming) _sentPitch = info.Pitch;
        _lastHeartbeat = nowSeconds;
        return true;
    }

    public void Update(
        NetworkClient net,
        CharacterController controller,
        in MovementInput input,
        float turn,
        bool jumped,
        bool landed,
        uint fallTimeMs,
        MovementFlags serverGrantedFlags,
        double nowSeconds)
    {
        _lastUpdateOpcodes.Clear();
        bool fallReset = controller.ConsumeFallReset(out bool resetBeganJump);
        float facing = Normalize(controller.Yaw);
        if (!_initialized) Reset(facing);

        if (controller.Flying || Parked)
        {
            Park(net, controller.Position, facing);
            return;
        }

        MovementFlags flags = MovementFlags.None;
        if (input.Forward > 0.01f) flags |= MovementFlags.Forward;
        else if (input.Forward < -0.01f) flags |= MovementFlags.Backward;
        if (input.Strafe < -0.01f) flags |= MovementFlags.StrafeLeft;
        else if (input.Strafe > 0.01f) flags |= MovementFlags.StrafeRight;
        if (turn > 0.01f) flags |= MovementFlags.TurnLeft;
        else if (turn < -0.01f) flags |= MovementFlags.TurnRight;
        if (input.Walking) flags |= MovementFlags.WalkMode;
        flags |= controller.GrantedMovementFlags;
        if (controller.Swimming) flags |= MovementFlags.Swimming;
        if (controller.Swimming && input.PitchKeys > 0) flags |= MovementFlags.PitchUp;
        else if (controller.Swimming && input.PitchKeys < 0) flags |= MovementFlags.PitchDown;
        if (controller.Transport is not null) flags |= MovementFlags.OnTransport;
        if (!controller.Grounded)
        {
            if (!controller.Swimming)
            {
                flags |= MovementFlags.Falling;
                if (controller.FallingFar) flags |= MovementFlags.FallingFar;
            }
        }
        flags |= serverGrantedFlags;
        if ((flags & MovementFlags.Root) != 0)
            flags &= ~RootIncompatibleFlags;

        uint current = (uint)flags;
        bool falling = (current & (uint)MovementFlags.Falling) != 0;
        // A direction pressed in mid-air changes nothing until the landing, except where it
        // really moves the body: on the jump frame itself and for a standing jump's one drift.
        bool startsInAir = jumped || controller.AirDriftStarted;
        if (falling && !startsInAir)
            current &= ~((ForwardBackMask | StrafeMask) & ~_previousFlags);
        uint added = current & ~_previousFlags;
        uint removed = _previousFlags & ~current;
        bool sent = false;
        // A start bit is introduced by its own opcode; packets sent before that one leave it out.
        // The landing packet is the exception: it carries every direction held at touchdown.
        uint introduced = added & (TurnMask | PitchMask |
            (landed ? 0u : ForwardBackMask | StrafeMask));

        MovementInfo Snapshot(bool initialJump = false)
        {
            var info = MovementInfo.Create(controller.Position, facing,
                (MovementFlags)(current & ~introduced));
            if (controller.Swimming) info.Pitch = controller.SwimPitch;
            info.Transport = controller.Transport;
            info.FallTime = fallReset ? 0 : fallTimeMs;
            if (falling)
            {
                Vector2 horizontal = new(controller.HorizontalVelocity.X, controller.HorizontalVelocity.Y);
                float speed = horizontal.Length();
                float cos = speed > 1e-4f ? horizontal.X / speed : MathF.Cos(facing);
                float sin = speed > 1e-4f ? horizontal.Y / speed : MathF.Sin(facing);
                // The 5875 movement wire stores jump z-speed down-positive.
                info.Jump = initialJump ? new JumpInfo(0f - controller.LaunchSpeed, cos, sin, speed)
                    : controller.ForcedJump ?? new JumpInfo(controller.FallResetArc ? 0 : 0f - controller.LaunchSpeed, cos, sin, speed);
            }
            return info;
        }

        void Send(Op opcode, bool initialJump = false)
        {
            MovementInfo info = Snapshot(initialJump);
            net.SendMovement(opcode, info);
            PacketsSent++;
            LastOpcode = opcode;
            LastInfo = info;
            _lastUpdateOpcodes.Add(opcode);
            _sentFacing = facing;
            if (controller.Swimming) _sentPitch = controller.SwimPitch;
            sent = true;
        }

        void Start(MovementFlags bit, Op opcode)
        {
            introduced &= ~(uint)bit;
            Send(opcode);
        }

        // Arc lifecycle is independent of directional axes. A walk-off opens with no packet of
        // its own: the next one, at the latest the 500 ms heartbeat, carries the falling state.
        if (fallReset && falling)
        {
            // A very low ceiling can stop ascent during the first jump frame. The Core must
            // observe that jump before the reset; both packets carry the actual contact pose.
            if (resetBeganJump) Send(Op.MSG_MOVE_JUMP, initialJump: true);
            Send(Op.CMSG_MOVE_FALL_RESET);
        }
        else if (jumped) Send(Op.MSG_MOVE_JUMP);
        else if (landed) Send(Op.MSG_MOVE_FALL_LAND);

        if ((added & (uint)MovementFlags.Swimming) != 0) Send(Op.MSG_MOVE_START_SWIM);
        else if ((removed & (uint)MovementFlags.Swimming) != 0) Send(Op.MSG_MOVE_STOP_SWIM);

        // Board/deboard has no dedicated opcode. The reference emits an
        // immediate heartbeat when ON_TRANSPORT is the only state edge so the
        // server receives (or stops expecting) the local pose tail at once.
        if (!sent && ((added | removed) & (uint)MovementFlags.OnTransport) != 0)
            Send(Op.MSG_MOVE_HEARTBEAT);

        // Walk and run are announced when the gait flips, standing still or airborne alike.
        if ((added & (uint)MovementFlags.WalkMode) != 0) Send(Op.MSG_MOVE_SET_WALK_MODE);
        else if ((removed & (uint)MovementFlags.WalkMode) != 0) Send(Op.MSG_MOVE_SET_RUN_MODE);

        // Vanilla defers ordinary forward/strafe transitions while airborne; a release rides the
        // next packet, a press the landing one, which therefore needs no start or stop after it.
        if (!landed && (!falling || startsInAir))
        {
            if ((added & (uint)MovementFlags.Forward) != 0) Start(MovementFlags.Forward, Op.MSG_MOVE_START_FORWARD);
            else if ((added & (uint)MovementFlags.Backward) != 0) Start(MovementFlags.Backward, Op.MSG_MOVE_START_BACKWARD);
            else if (!falling && (removed & ForwardBackMask) != 0 && (current & ForwardBackMask) == 0) Send(Op.MSG_MOVE_STOP);

            if ((added & (uint)MovementFlags.StrafeLeft) != 0) Start(MovementFlags.StrafeLeft, Op.MSG_MOVE_START_STRAFE_LEFT);
            else if ((added & (uint)MovementFlags.StrafeRight) != 0) Start(MovementFlags.StrafeRight, Op.MSG_MOVE_START_STRAFE_RIGHT);
            else if (!falling && (removed & StrafeMask) != 0 && (current & StrafeMask) == 0) Send(Op.MSG_MOVE_STOP_STRAFE);
        }

        if ((added & (uint)MovementFlags.PitchUp) != 0) Start(MovementFlags.PitchUp, Op.MSG_MOVE_START_PITCH_UP);
        else if ((added & (uint)MovementFlags.PitchDown) != 0) Start(MovementFlags.PitchDown, Op.MSG_MOVE_START_PITCH_DOWN);
        else if ((removed & PitchMask) != 0 && (current & PitchMask) == 0) Send(Op.MSG_MOVE_STOP_PITCH);

        if ((added & (uint)MovementFlags.TurnLeft) != 0) Start(MovementFlags.TurnLeft, Op.MSG_MOVE_START_TURN_LEFT);
        else if ((added & (uint)MovementFlags.TurnRight) != 0) Start(MovementFlags.TurnRight, Op.MSG_MOVE_START_TURN_RIGHT);
        else if ((removed & TurnMask) != 0 && (current & TurnMask) == 0) Send(Op.MSG_MOVE_STOP_TURN);

        // Mouse facing is independent. Keyboard turn flags already tell an
        // observer how to rotate, so those frames suppress SET_FACING.
        if ((current & TurnMask) == 0 && facing != _previousFacing && AimDrifted(facing, _sentFacing))
            Send(Op.MSG_MOVE_SET_FACING);
        // A swimmer's pitch follows the same rule against its own keys.
        float pitch = controller.Swimming ? controller.SwimPitch : 0f;
        if (controller.Swimming && (current & PitchMask) == 0 &&
            pitch != _previousPitch && AimDrifted(pitch, _sentPitch))
            Send(Op.MSG_MOVE_SET_PITCH);

        if (!sent && current != 0 && nowSeconds - _lastHeartbeat >= HeartbeatSeconds)
            Send(Op.MSG_MOVE_HEARTBEAT);

        if (sent) _lastHeartbeat = nowSeconds;
        _previousFacing = facing;
        _previousPitch = pitch;
        _previousFlags = current;
    }

    /// <summary>Whether an aim has moved far enough from the last one the server was told.</summary>
    public static bool AimDrifted(float aim, float lastSent) =>
        MathF.Abs(MathF.IEEERemainder(aim - lastSent, MathF.PI * 2f)) >= AimThreshold;

    /// <summary>Flush stale locomotion before local developer free-fly takes over.</summary>
    private void Park(NetworkClient net, Vector3 position, float facing)
    {
        if (_previousFlags != 0)
        {
            net.SendMovement(Op.MSG_MOVE_STOP, MovementInfo.Create(position, facing, MovementFlags.None));
            PacketsSent++;
            LastOpcode = Op.MSG_MOVE_STOP;
            _lastUpdateOpcodes.Add(Op.MSG_MOVE_STOP);
            _sentFacing = facing;
        }
        _previousFlags = 0;
        _previousFacing = facing;
    }

    private static float Normalize(float radians)
    {
        const float tau = MathF.PI * 2f;
        return ((radians % tau) + tau) % tau;
    }
}
