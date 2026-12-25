using System.Numerics;
using MSUIClient.Player;
using MSUIClient.World;

namespace MSUIClient;

/// <summary>
/// Keep the driven body where it is while the ground or a building it is about to touch is still
/// loading. The rules are in <see cref="WorldHoldLaw"/>; this answers "is it all there". The loading
/// screen, server rides and the free-view camera never come here.
/// </summary>
public sealed partial class GameLoop
{
    private WorldHoldLaw.Hold _worldHold;
    private ulong _worldHoldBody;
    private float _worldHoldSkippedSeconds;
    private int _lateTilesPlaced;

    private bool HoldForLoadingWorld(float dt, in MovementInput input)
    {
        if (_controller is not { } body) return false;
        if (_worldHoldBody != ControlledGuid)
        {
            _worldHoldBody = ControlledGuid;
            _worldHold = default;
            _worldHoldSkippedSeconds = 0f;
        }

        bool applies = ControllerOwnsControlledBodyPose && !_freeView && !body.Flying &&
            !_creatorWorldRequested && _controlledTransportRide is null;
        string? missing = applies ? LoadingUnderBody(body, dt, input) : null;
        bool wasHeld = _worldHold.Active, hadGivenUp = _worldHold.GaveUp;
        _worldHold = WorldHoldLaw.Step(_worldHold, missing is null, dt);

        if (_worldHold.Active)
        {
            if (!wasHeld) Console.WriteLine($"[hold] {missing} is still loading at {body.Position}: the body waits");
            _worldHoldSkippedSeconds += dt;
            // The prop rebuild waits for streaming to settle. A body waiting for it does not.
            if (_doodadCollisionDirty)
            {
                _doodadCollisionRebuildCooldown = 0f;
                _doodadCollisionDeferredFor = DoodadCollisionMaxDeferSeconds;
            }
            return true;
        }
        if (_worldHoldSkippedSeconds > 0f)
        {
            uint skipped = (uint)MathF.Round(_worldHoldSkippedSeconds * 1000f);
            _worldHoldSkippedSeconds = 0f;
            Console.WriteLine(_worldHold.GaveUp && !hadGivenUp
                ? $"[hold] gave up waiting for {missing} after {skipped} ms"
                : $"[hold] released after {skipped} ms");
            if (skipped > 0 && !_movementSender.Parked) _net?.MoveTimeSkipped(ControlledGuid, skipped);
        }
        return false;
    }

    /// <summary>What the next step would touch that is not there yet, or null.</summary>
    private string? LoadingUnderBody(CharacterController body, float dt, in MovementInput input)
    {
        float speed = body.EffectiveRunSpeed * MathF.Max(0.05f, body.SpeedMultiplier);
        Vector3 travel = body.Grounded || body.Swimming
            ? WorldHoldLaw.Wish(input.Forward, input.Strafe, input.Yaw) * (speed * dt)
            : body.HorizontalVelocity * dt + new Vector3(0f, 0f, MathF.Min(0f, body.Velocity.Z * dt));
        (Vector3 min, Vector3 max) = WorldHoldLaw.Reach(body.Position, travel, _drivenBodySize ?? new BodySize(
            _config.Movement.Radius, _config.Movement.Height, _config.Movement.StepHeight));

        if (_terrain is not null && _globalWmoPlacement is null)
        {
            // The box is far smaller than a tile, so its corners name every tile it touches.
            if (_terrain.IsAwaited(TerrainRenderer.TileAt(min.X, min.Y)) ||
                _terrain.IsAwaited(TerrainRenderer.TileAt(min.X, max.Y)) ||
                _terrain.IsAwaited(TerrainRenderer.TileAt(max.X, min.Y)) ||
                _terrain.IsAwaited(TerrainRenderer.TileAt(max.X, max.Y)))
                return "ground";
        }
        if (!ClientGeometryCollision) return null;
        bool rebuilding = _collisionBuildTask is not null || _doodadCollisionDirty;
        if ((rebuilding || _wmo!.AwaitsBuildings) && _wmo!.HasUnsolidBuilding(min, max, rebuilding, _collision))
            return "a building";
        return rebuilding && _doodads?.HasUnsolidProp(min, max, _collision) == true ? "an object" : null;
    }

    /// <summary>
    /// A loading screen that ran out of time opened on a world with holes in it. Put in the buildings
    /// it left out as their models arrive, instead of at the next tile border.
    /// </summary>
    private void PlaceLateBuildings()
    {
        if (_terrain is null || _wmo is null || _adts is null || _globalWmoPlacement is not null ||
            _residentCentre is not { } centre || _collisionBuildTask is not null) return;
        bool lateTile = _terrain.LateTiles != _lateTilesPlaced;
        if (!_wmo.AwaitedBuildingArrived() && !lateTile) return;
        _lateTilesPlaced = _terrain.LateTiles;
        if (lateTile)
        {
            _wmo.QueuePreloadForTiles(_terrain.LoadedTiles, _adts);
            _liquid?.LoadForTiles(_terrain.LoadedTiles, _adts);
        }
        _wmo.LoadForTiles(_terrain.LoadedTiles, _adts, warmedOnly: true);
        PopulateDoodads(centre, reportDiagnostics: false);
        BeginCollisionBuild();
        Console.WriteLine($"[stream] placed late arrivals: {_terrain.TileCount} terrain, {_wmo.InstanceCount} WMO");
    }
}
