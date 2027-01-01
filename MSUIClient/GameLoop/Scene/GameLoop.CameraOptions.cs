using System.Numerics;
using MSUIClient.Engine;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>
/// The 1.12 camera options on the ordinary body camera: the wheel's glide into first person, the
/// 1.12 lens, water, smart pivot, follow terrain, head bob and the five saved views. The rules are
/// in the Camera*Law files. The Command View, Creator Mode and the Quest Tabletop own their cameras
/// outright: every offset here is put back to nothing the moment one of them takes over.
/// </summary>
public sealed partial class GameLoop
{
    private readonly record struct CameraViewFlight(CameraSavedView From, CameraSavedView To,
        float Seconds, float Elapsed);

    private readonly CameraEase _slopeLean = new();
    private readonly CameraBob _cameraBob = new();
    private bool _cameraOnBody;
    private bool _cameraClipped;
    private bool _vanillaLensApplied;
    private bool _storybookLensApplied;
    private float _framedStorybookWarp = -1f;
    private (float Distance, float Pitch, float FramedDistance, float FramedPitch)? _beforeStorybook;
    private float? _zoomGlide;
    private double _slopeProbeAt;
    private int _cameraView = CameraSavedViewLaw.InitialView;
    private CameraViewFlight? _cameraViewFlight;

    /// <summary>A wheel tick on the body camera: the zoom is chosen at once and travelled to.</summary>
    private void GlideCameraZoom(float yards)
    {
        Camera camera = _window.Camera;
        if (!_cameraOnBody)
        {
            camera.Zoom(yards);
            return;
        }
        _cameraViewFlight = null;
        _zoomGlide ??= camera.Distance;
        camera.Distance = Math.Clamp(camera.Distance - yards, camera.MinDistance, camera.MaxDistance);
    }

    /// <summary>
    /// Everything about the body camera that has to be settled before the world pushes on it.
    /// Returns how far out the zoom reaches this frame.
    /// </summary>
    private float StepBodyCamera(float dt)
    {
        Camera camera = _window.Camera;
        // The table checks on closing that it leaves this camera as it found it.
        if (TabletopActive || _ttOpen) return camera.Distance;

        bool onBody = !_freeView && (!_creatorWorldRequested || StorybookStudy);
        if (_cameraOnBody && !onBody) LeaveBodyCamera(camera);
        _cameraOnBody = onBody;
        camera.MinDistance = onBody ? CameraZoomLaw.NearestOnBody : CameraZoomLaw.NearestOnRig;
        StepBodyLens(camera, onBody);
        if (!onBody || _controller is null) return camera.Distance;

        // Far sight looks at something else, so nothing about our own body may move that view.
        bool ownEye = camera.AuthoredTarget is null;
        bool looking = _window.WorldLeftHeld || _window.WorldRightHeld;
        bool translating = MathF.Abs(_moveForward) > .01f || MathF.Abs(_moveStrafe) > .01f;

        StepCameraViewFlight(camera, looking, dt);
        float reach = StepCameraZoomGlide(camera, dt);
        if (_storybookLensApplied)
        {
            (reach, camera.FieldOfViewDegrees) = StorybookLensLaw.Profile(Settings.Display.StorybookStyle.Fov, Settings.Display.StorybookWarp, reach);
        }
        StepCameraWaterPivot(camera, ownEye, dt);
        StepCameraSlope(camera, ownEye, looking, translating, dt);

        camera.TiltHolds = ownEye && !_scopedViewActive && CameraTiltLaw.Holds(
            Settings.Controls.CameraSmartPivot, translating, camera.ViewPitch, _cameraClipped);
        camera.ViewTilt = CameraTiltLaw.Ease(camera.ViewTilt, camera.TiltHolds, dt);

        StepCameraBob(camera, ownEye, translating, dt);
        return reach;
    }

    private void LeaveBodyCamera(Camera camera)
    {
        camera.Distance = MathF.Max(camera.Distance, CameraZoomLaw.NearestOnRig);
        camera.PivotLift = camera.TerrainLean = camera.ViewTilt = camera.ViewFlip = 0f;
        camera.TiltHolds = false;
        camera.BobOffset = Vector3.Zero;
        _slopeLean.Set(0f);
        _cameraBob.Reset();
        _zoomGlide = null;
        _cameraViewFlight = null;
        _cameraClipped = false;
    }

    private void StepBodyLens(Camera camera, bool onBody)
    {
        // A wide lens held level, close behind the body. Borrow it only for body
        // play and compose once, leaving orbit and zoom live.
        if (onBody && Settings.Display.Storybook && StorybookDraws && _controller is not null &&
            !_scopedViewActive && !_studioOpen && camera.AuthoredTarget is null)
        {
            float warp = Math.Clamp(Settings.Display.StorybookWarp, 0f, 1f);
            camera.LensLevel = 1f;
            camera.LensCurve = warp * StorybookLensLaw.FullCurve;
            camera.EyeHeight = 2.6f;
            _storybookLensApplied = true;
            _vanillaLensApplied = false;
            if (_beforeStorybook == null)
            {
                float distance = camera.Distance, pitch = camera.Pitch;
                FrameStorybookView();
                _beforeStorybook = (distance, pitch, camera.Distance, camera.Pitch);
            }
            return;
        }
        if (_storybookLensApplied)
        {
            camera.LensLevel = camera.LensCurve = 0f;
            camera.FieldOfViewDegrees = Settings.View.FieldOfView;
            camera.EyeHeight = Settings.Controls.EyeHeight;
            _storybookLensApplied = false;
        }
        if (!Settings.Display.Storybook && _beforeStorybook is { } old)
        {
            // Keep manual changes made during play. Never move a different rig.
            if (onBody && !_scopedViewActive && camera.AuthoredTarget == null)
            {
                if (camera.Distance == old.FramedDistance) camera.Distance = old.Distance;
                if (camera.Pitch == old.FramedPitch) camera.Pitch = old.Pitch;
            }
            _beforeStorybook = null;
        }
        if (onBody && Settings.View.VanillaFieldOfView)
        {
            camera.FieldOfViewDegrees = CameraZoomLaw.VanillaVerticalDegrees(camera.AspectRatio);
            _vanillaLensApplied = true;
        }
        else if (_vanillaLensApplied)
        {
            camera.FieldOfViewDegrees = Settings.View.FieldOfView;
            _vanillaLensApplied = false;
        }
    }

    private float StepCameraZoomGlide(Camera camera, float dt)
    {
        if (_zoomGlide is not float live) return camera.Distance;
        live = CameraZoomLaw.Glide(live, camera.Distance,
            CameraZoomLaw.GlideSpeed * MathF.Max(1f, Settings.Controls.CameraZoomSpeed), dt);
        _zoomGlide = live == camera.Distance ? null : live;
        return live;
    }

    private void StepCameraWaterPivot(Camera camera, bool ownEye, float dt)
    {
        float lift = 0f;
        if (ownEye && Settings.Controls.CameraWaterCollision && _config.Camera.Collision &&
            _controller!.Swimming && _controller.LiquidSurfaceZ is float surface && surface < 1e6f)
            lift = CameraWaterLaw.PivotHeight(camera.EyeHeight, surface - _controller.Position.Z) -
                camera.EyeHeight;
        camera.PivotLift = CameraZoomLaw.Glide(camera.PivotLift, lift, CameraWaterLaw.PivotSpeed, dt);
    }

    /// <summary>The arm, stopped where it would cross a water surface.</summary>
    private float StopCameraAtWater(Vector3 eye, Vector3 direction, float allowed)
    {
        if (!_cameraOnBody || _liquid is null || !Settings.Controls.CameraWaterCollision ||
            _window.Camera.AuthoredTarget is not null)
            return allowed;
        return CameraWaterLaw.StopDistance(eye, direction, allowed, point =>
            TryGetEyeLiquidSurface(point, out float height, out _) ? height : null) ?? allowed;
    }

    private void StepCameraSlope(Camera camera, bool ownEye, bool looking, bool translating, float dt)
    {
        CameraFollowStyle style = Settings.Controls.CameraFollowStyle;
        bool level = !Settings.Controls.CameraFollowTerrain || !ownEye || _scopedViewActive ||
            style == CameraFollowStyle.Never || _controller!.Swimming || _taxiLocked ||
            _serverRideSpline is not null;
        double now = NowSeconds();
        if (level)
        {
            _slopeLean.Aim(0f, CameraSlopeLaw.Duration(_slopeLean.Value, 0f));
        }
        else if (now >= _slopeProbeAt && _controller!.Grounded &&
                 (translating || style == CameraFollowStyle.Always))
        {
            _slopeProbeAt = now + CameraSlopeLaw.ProbeSeconds;
            Vector3 feet = _controller.Position, ahead = camera.FlatForward;
            float lean = GroundNear(feet + ahead * CameraSlopeLaw.ProbeAhead) is float front &&
                GroundNear(feet - ahead * CameraSlopeLaw.ProbeBehind) is float back
                    ? CameraSlopeLaw.Lean(front - back,
                        CameraSlopeLaw.ProbeAhead + CameraSlopeLaw.ProbeBehind)
                    : 0f;
            _slopeLean.Aim(lean, CameraSlopeLaw.Duration(_slopeLean.Value, lean));
        }
        // The hand on the camera is never argued with: the lean waits until it lets go.
        if (!looking) camera.TerrainLean = _slopeLean.Advance(dt);
    }

    /// <summary>The nearest floor under a point close to the feet: terrain, building or prop.</summary>
    private float? GroundNear(Vector3 point)
    {
        float top = point.Z + CameraSlopeLaw.ProbeLift, bottom = point.Z - CameraSlopeLaw.ProbeDrop;
        float? ground = _terrain?.SampleHeight(point.X, point.Y) is float terrain &&
            terrain <= top && terrain >= bottom ? terrain : null;
        if (_collision is { IsEmpty: false } &&
            _collision.Raycast(point with { Z = top }, -Vector3.UnitZ, top - bottom) is { } hit)
            ground = MathF.Max(ground ?? float.MinValue, top - hit.Distance);
        return ground;
    }

    private void StepCameraBob(Camera camera, bool ownEye, bool translating, float dt)
    {
        bool mounted = _entities.TryGet(ControlledGuid, out WorldEntity body) &&
            body.Fields.MountDisplayId != 0;
        bool onFoot = ownEye && !_scopedViewActive && !mounted && !_taxiLocked &&
            _controller!.Grounded && !_controller.Swimming;
        _cameraBob.Advance(CameraBob.Active(Settings.Controls.CameraHeadBob, camera.Distance,
            translating, onFoot), _controller!.PlanarSpeed, dt);
        (float right, float up) = _cameraBob.Offset;
        camera.BobOffset = right == 0f && up == 0f ? Vector3.Zero
            : new Vector3(MathF.Sin(camera.ViewYaw), -MathF.Cos(camera.ViewYaw), 0f) * right +
              Vector3.UnitZ * up;
    }

    // ── the five saved views ─────────────────────────────────────────────────

    // A one-shot composition, like selecting a saved view. Keep yaw, lens, wheel and
    // collision under ordinary control. A human occupies about 1/5 of the picture.
    private void FrameStorybookView()
    {
        Camera camera = _window.Camera;
        _framedStorybookWarp = Settings.Display.StorybookWarp;
        if (_freeView || TabletopActive || _ttOpen || _scopedViewActive ||
            camera.AuthoredTarget is not null || _controller is null || _studioOpen) return;
        _cameraViewFlight = null;
        _zoomGlide = null;
        int fov = Settings.Display.StorybookStyle.Fov;
        camera.Distance = Math.Clamp(StorybookLensLaw.Framing(fov), camera.MinDistance, camera.MaxDistance);
        if (StorybookDraws)
            camera.FieldOfViewDegrees = StorybookLensLaw.Profile(fov, _framedStorybookWarp, camera.Distance).Degrees;
        float halfHeight = MathF.Tan(camera.FieldOfViewDegrees * MathF.PI / 360f);
        camera.Pitch = MathF.Atan(StorybookLensLaw.HorizonRise * halfHeight);
        float boom = StorybookLensLaw.Profile(fov, _framedStorybookWarp, camera.Distance).Boom;
        camera.EffectiveDistance = MathF.Min(camera.EffectiveDistance, boom);
        if (_beforeStorybook is { } before)
            _beforeStorybook = before with { FramedDistance = camera.Distance, FramedPitch = camera.Pitch };
    }

    private void SelectCameraView(int view)
    {
        Camera camera = _window.Camera;
        if (!_cameraOnBody || _scopedViewActive || camera.AuthoredTarget is not null) return;
        _cameraView = view;
        _zoomGlide = null;
        camera.ResetFollow();
        CameraSavedView to = CameraSavedViewLaw.Read(Settings.Controls.CameraViews, view);
        to = to with { Distance = Math.Clamp(to.Distance, camera.MinDistance, camera.MaxDistance) };
        CameraSavedView from = CurrentCameraView(camera);
        // Turn the short way round.
        float yaw = MathF.IEEERemainder(to.YawDegrees - from.YawDegrees, 360f);
        to = to with { YawDegrees = from.YawDegrees + yaw };
        _cameraViewFlight = new CameraViewFlight(from, to, CameraSavedViewLaw.Duration(
            to.Distance - from.Distance, to.PitchDegrees - from.PitchDegrees, yaw,
            Settings.Controls.CameraFollowYawSpeed), 0f);
    }

    private static CameraSavedView CurrentCameraView(Camera camera) => new(camera.Distance,
        camera.Pitch * 180f / MathF.PI, camera.OrbitYaw * 180f / MathF.PI);

    private void StepCameraViewFlight(Camera camera, bool looking, float dt)
    {
        if (_cameraViewFlight is not { } flight) return;
        if (looking || _scopedViewActive || camera.AuthoredTarget is not null)
        {
            _cameraViewFlight = null;
            return;
        }
        float elapsed = flight.Elapsed + dt;
        float share = Math.Clamp(elapsed / flight.Seconds, 0f, 1f);
        float eased = .5f - .5f * MathF.Cos(MathF.PI * share);
        camera.Distance = float.Lerp(flight.From.Distance, flight.To.Distance, eased);
        camera.Pitch = Math.Clamp(float.Lerp(flight.From.PitchDegrees, flight.To.PitchDegrees, eased) *
            MathF.PI / 180f, -Camera.PitchLimit, Camera.PitchLimit);
        camera.OrbitYaw = 0f;
        camera.RotateView(float.Lerp(flight.From.YawDegrees, flight.To.YawDegrees, eased) * MathF.PI / 180f);
        _cameraViewFlight = share >= 1f ? null : flight with { Elapsed = elapsed };
    }

    private void UpdateCameraViewBindings(bool typing)
    {
        bool next = BindingPressedEdge(GameBinding.NextView, typing);
        bool previous = BindingPressedEdge(GameBinding.PreviousView, typing);
        if ((next || previous) && CameraSavedViewLaw.Step(_cameraView, next) is int neighbour)
            SelectCameraView(neighbour);
        for (int view = 0; view < CameraSavedViewLaw.Count; view++)
            if (BindingPressedEdge((GameBinding)((int)GameBinding.SetView1 + view), typing))
                SelectCameraView(view);
        for (int view = 1; view < CameraSavedViewLaw.Count; view++)
        {
            bool save = BindingPressedEdge((GameBinding)((int)GameBinding.SaveView2 + view - 1), typing);
            bool reset = BindingPressedEdge((GameBinding)((int)GameBinding.ResetView2 + view - 1), typing);
            if (!save && !reset || !_cameraOnBody) continue;
            // A view stored in mid-flight is the one being flown to.
            CameraSavedView value = reset ? CameraSavedViewLaw.Default(view)
                : _cameraViewFlight?.To ?? CurrentCameraView(_window.Camera);
            Settings.Controls.CameraViews =
                CameraSavedViewLaw.Write(Settings.Controls.CameraViews, view, value);
            SettingsFile?.Save();
            if (reset && view == _cameraView) SelectCameraView(view);
        }
        if (BindingPressedEdge(GameBinding.FlipCameraYaw, typing) && _cameraOnBody)
            _window.Camera.ViewFlip = _window.Camera.ViewFlip == 0f ? MathF.PI : 0f;
    }
}
