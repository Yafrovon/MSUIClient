using System.Numerics;
using MSUIClient.Net;
using MSUIClient.World;
using MSUIClient.World.Collision;

namespace MSUIClient;

// The world answers for unit motion: the entity store asks through IUnitGround and never sees the
// renderers. Terrain, buildings, solid gameobjects and armed vessels count, as they do for our own body.
public sealed partial class GameLoop
{
    private sealed class UnitGroundProbe(GameLoop game) : IUnitGround
    {
        private const float WalkableNormalZ = .17f;   // steeper is a wall, not a floor
        private const float WallNormalZ = .64f;       // flatter is a slope to walk up, not a wall
        private const float BodyRadius = .35f, ChestHeight = 1.2f;

        public float? FloorBetween(float x, float y, float top, float bottom)
        {
            float? floor = null;
            if (game._globalWmoPlacement is null &&
                game._terrain?.TrySampleMovementSurface(x, y, out TerrainSurfaceSample land, out _) == true &&
                land.Height <= top && land.Height >= bottom)
                floor = land.Height;

            float from = top;
            for (int hits = 0; hits < 6; hits++)
            {
                float reach = from - (floor ?? bottom);
                if (reach <= 0f || Hit(new Vector3(x, y, from), -Vector3.UnitZ, reach) is not { } hit) break;
                if (hit.Normal.Z >= WalkableNormalZ) return from - hit.Distance;
                from -= hit.Distance + .05f;
            }
            return floor;
        }

        public float? LiquidSurface(Vector3 point) =>
            game.TryGetBodyLiquidSurface(point, out float height, out _) ? height : null;

        public Vector3 StepAgainstWalls(Vector3 from, Vector3 to)
        {
            Vector3 step = to - from;
            step.Z = 0f;
            for (int pass = 0; pass < 2; pass++)
            {
                float yards = step.Length();
                if (yards < 1e-4f) return from;
                Vector3 direction = step / yards;
                if (Hit(from + new Vector3(0f, 0f, ChestHeight), direction, yards + BodyRadius) is not { } hit ||
                    MathF.Abs(hit.Normal.Z) > WallNormalZ)
                    return from + step;
                if (pass == 1) return from;   // a corner
                // Along the wall: drop the part of the step that goes into it.
                Vector3 wall = Vector3.Normalize(hit.Normal with { Z = 0f });
                float into = Vector3.Dot(step, wall);
                float free = MathF.Max(0f, hit.Distance - BodyRadius) * Vector3.Dot(direction, wall);
                step -= wall * (into - MathF.Max(into, free));
            }
            return from;
        }

        private RayHit? Hit(Vector3 origin, Vector3 direction, float reach)
        {
            RayHit? best = game._collision?.Raycast(origin, direction, reach);
            if (game.ProbeStatefulGameObjectCollision(origin, direction, best?.Distance ?? reach) is { } solid &&
                (best is null || solid.Distance < best.Value.Distance))
                best = solid;
            if (direction.Z < -.5f &&
                game.ProbeMovingTransportGround(origin, best?.Distance ?? reach) is { } deck &&
                (best is null || deck.Distance < best.Value.Distance))
                best = new RayHit(deck.Distance, deck.Point, deck.Normal, -1);
            return best;
        }
    }

    /// <summary>Tell the entity store what this frame's unit motion may use, before it ticks.</summary>
    private void PrepareUnitMotion()
    {
        _entities.Ground ??= new UnitGroundProbe(this);
        _entities.Viewer = _window.Camera.Target;
        _entities.LocallyDriven = ControllerOwnsControlledBodyPose ? ControlledGuid : 0;
    }
}
