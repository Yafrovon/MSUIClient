using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Net;
using MSUIClient.Player;

namespace MSUIClient;

/// <summary>
/// What the keys and the mouse ask of the driven body, before the controller moves it. The rules
/// are in <see cref="BodySteeringLaw"/> and <see cref="SwimAimLaw"/>; this only remembers last
/// frame. Everything here follows <see cref="ControlledGuid"/>, so a driven bot obeys it too.
/// </summary>
public sealed partial class GameLoop
{
    private bool _jumpWasDown;
    private float _swimAim;
    private ulong _swimAimBody;
    private int _swimPitchKeys;
    private bool _mouseLookWithoutBody;
    private bool _repairDropRightWasDown;
    private bool _repairDropTargetingWasArmed;

    /// <summary>One jump per press. Call exactly once a frame.</summary>
    private bool JumpPressedThisFrame(bool jumpDown)
    {
        bool pressed = BodySteeringLaw.JumpPressed(jumpDown, _jumpWasDown);
        _jumpWasDown = jumpDown;
        return pressed;
    }

    /// <summary>
    /// The driven body's own swim aim for this frame. A harness that scripts the movement keys has
    /// no mouse button to hold, so its camera steers the way the right button does.
    /// </summary>
    private float UpdateSwimAim(float dt, float turnRate, bool mouseSteering, bool blocked, bool drunk)
    {
        _swimPitchKeys = 0;
        if (_swimAimBody != ControlledGuid)
        {
            _swimAimBody = ControlledGuid;
            _swimAim = 0f;
        }
        if (_controller is null) return _swimAim;
        if (!_controller.Swimming || _controller.LiquidSurfaceZ is not float surface)
        {
            // A breach leaves the water for a moment and keeps its aim; walking or flying drops it.
            if (_controller.Grounded || _controller.Flying) _swimAim = 0f;
            return _swimAim;
        }
        if (blocked) return _swimAim;

        if (!mouseSteering)
            _swimPitchKeys = (BindingDown(GameBinding.PitchUp) ? 1 : 0) -
                (BindingDown(GameBinding.PitchDown) ? 1 : 0);
        _swimAim = SwimAimLaw.Next(_swimAim, mouseSteering, _window.Camera.LookPitch, _swimPitchKeys,
            turnRate, dt,
            SwimAimLaw.Band(surface, _controller.Position.Z, _controller.CollisionHeight),
            mayLevel: _autoFollowGuid == 0 && !drunk);
        return _swimAim;
    }

    /// <summary>
    /// Keep a seated body facing its chair while the right button swings the camera, and hand it
    /// the camera's heading again once it stands with the button still down.
    /// </summary>
    private void HoldSeatedFacing(bool translating)
    {
        if (_controller is null || !_window.WorldRightHeld || !ControllerOwnsControlledBodyPose)
        {
            _mouseLookWithoutBody = false;
            return;
        }
        byte standState = _entities.TryGet(ControlledGuid, out WorldEntity body)
            ? body.Fields.StandState
            : (byte)0;
        if (!BodySteeringLaw.MouseTurnsBody(standState, translating))
        {
            _window.Camera.SetFacingKeepingView(_controller.Yaw);
            _mouseLookWithoutBody = true;
        }
        else if (_mouseLookWithoutBody)
        {
            _window.Camera.FoldOrbitIntoFacing();
            _mouseLookWithoutBody = false;
        }
    }

    /// <summary>
    /// Tell the server where the driven body stands right before a request it judges by position.
    /// The free-view rig and a parked stream are never reported: neither is the body.
    /// </summary>
    private void ReportDrivenBodyPose()
    {
        if (_net is null || _controller is null || !ControllerOwnsControlledBodyPose) return;
        _movementSender.SendHeartbeat(_net, _controller,
            _movementRooted ? MovementFlags.Root : MovementFlags.None,
            MovementInfo.ClientUptimeMs() / 1000.0);
    }

    /// <summary>
    /// Call inside a HUD window that has nothing to scroll: a wheel tick over it goes on to the
    /// camera, as it does over any stock frame without a wheel handler.
    /// </summary>
    private void PassWheelToWorld()
    {
        if (ImGuiNET.ImGui.IsWindowHovered()) _window.LetWheelThrough();
    }

    /// <summary>Put the merchant's repair cursor away on a world right press or a targeting cursor.</summary>
    private void UpdateRepairCursor()
    {
        bool right = _window.WorldRightHeld;
        bool targeting = _groundCastSpell != 0 || _itemCastSpell != 0 || _giftWrap is not null;
        if (_vendorRepairMode && RepairCursorLaw.Dropped(right, _repairDropRightWasDown,
                targeting, _repairDropTargetingWasArmed))
            _vendorRepairMode = false;
        _repairDropRightWasDown = right;
        _repairDropTargetingWasArmed = targeting;
    }
}
