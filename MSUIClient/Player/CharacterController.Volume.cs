using System.Numerics;
using System.Runtime.InteropServices;
using MSUIClient.World.Collision;

namespace MSUIClient.Player;

/// <summary>
/// The body as a volume. The ground is still chosen by <see cref="ResolveGround"/>; this file owns
/// everything that decides where a wall, a post, a door frame or a ceiling stops the body:
/// <see cref="BodySweep"/> over the triangles around it instead of rays from its centre line.
///
/// Three rules keep a body from getting stuck for good. A face it already overlaps never stops it
/// from leaving. It is pushed out of walls sideways at the start of every step. And if it stands in
/// something, or in a pocket too narrow for it, and gets nowhere, it squeezes out on its centre line
/// (<see cref="SqueezeOut"/>), which still may not cross a wall.
/// </summary>
public sealed partial class CharacterController
{
    /// <summary>Sweep the body's volume. Off: rays from the centre line, one size for everyone.</summary>
    public bool VolumeBody { get; set; }

    private BodySize? _bodySize;

    /// <summary>The driven body's own size, from its model. Ignored unless <see cref="VolumeBody"/>.</summary>
    public BodySize? Size
    {
        get => _bodySize;
        set => _bodySize = value is { } size && size.Valid ? size : null;
    }

    private float BodyRadius => VolumeBody && _bodySize is { } size ? size.HalfWidth : _opts.Radius;
    private float BodyHeight => VolumeBody && _bodySize is { } size ? size.Height : _opts.Height;
    private float BodyStep => VolumeBody && _bodySize is { } size ? size.Step : _opts.StepHeight;

    /// <summary>
    /// Live solid objects (doors) for the volume, the counterpart of <see cref="DynamicCollisionProbe"/>:
    /// append every face inside the box.
    /// </summary>
    public Action<Vector3, Vector3, List<SolidFace>>? DynamicCollisionGather { get; set; }

    /// <summary>Gap kept to a wall, so the next sweep along it starts clear.</summary>
    private const float WallSkin = 0.01f;

    /// <summary>Embedded and going nowhere for this long: squeeze out.</summary>
    private const float EmbeddedSeconds = 0.25f;

    /// <summary>
    /// Not embedded, but held within this distance of one spot after pushing in this many of eight
    /// directions: a pocket. Neither a wall nor the corner of a room holds a body in so many.
    /// </summary>
    private const float PocketReach = 0.35f;
    private const int PocketDirections = 5;

    /// <summary>How near the centre line may come to a wall while squeezing.</summary>
    private const float SqueezeRadius = 0.12f;

    /// <summary>The thickest wall a body placed inside it walks out of.</summary>
    private const float SolidDepth = 2f;

    private readonly List<SolidFace> _faces = [];
    private bool[] _faceIgnored = [];
    private float _embeddedSeconds;
    private bool _squeezing;
    private Vector3 _pocketAt;
    private int _pocketTried;
    private float _wedgeSeconds;
    private bool _wedged;

    private ReadOnlySpan<SolidFace> Faces => CollectionsMarshal.AsSpan(_faces);

    private void GatherFaces(Vector3 min, Vector3 max)
    {
        _faces.Clear();
        Collision?.GatherFaces(min, max, _faces);
        DynamicCollisionGather?.Invoke(min, max, _faces);
        if (_faceIgnored.Length < _faces.Count) _faceIgnored = new bool[Math.Max(64, _faces.Count * 2)];
    }

    /// <summary>
    /// Floors belong to the ground resolver while the body walks: a walkable face whose plane passes
    /// below step height is climbed, not collided with.
    /// </summary>
    private ReadOnlySpan<bool> IgnoreFloors(Vector3 feet)
    {
        ReadOnlySpan<SolidFace> faces = Faces;
        Vector3 reach = feet + new Vector3(0f, 0f, BodyStep);
        for (int i = 0; i < faces.Length; i++)
        {
            Vector3 up = faces[i].Normal.Z < 0f ? -faces[i].Normal : faces[i].Normal;
            _faceIgnored[i] = up.Z > _minGroundZ && Vector3.Dot(up, reach - faces[i].A) > 0f;
        }
        return _faceIgnored.AsSpan(0, faces.Length);
    }

    /// <summary>Push a body that stands inside a wall straight out of it, sideways only.</summary>
    private void DepenetrateVolume()
    {
        LastPushOut = 0f;
        if (!HasGeometryCollision || _squeezing) return;
        float r = BodyRadius;
        BodyShape shape = new(r, BodyHeight - GroundContactEpsilon);
        Vector3 start = Position;
        GatherFaces(start - new Vector3(r * 3f, r * 3f, 0f), start + new Vector3(r * 3f, r * 3f, BodyHeight));
        ReadOnlySpan<SolidFace> faces = Faces;
        if (faces.Length == 0) return;
        ReadOnlySpan<bool> floors = IgnoreFloors(start);
        for (int pass = 0; pass < 4; pass++)
        {
            Vector3 feet = Position + new Vector3(0f, 0f, GroundContactEpsilon);
            float deepest = 0f;
            Vector3 way = default;
            for (int i = 0; i < faces.Length; i++)
            {
                if (floors[i] || !BodySweep.OverlapLevel(shape, feet, faces[i], out Vector3 outward, out float push) ||
                    push <= deepest)
                    continue;
                deepest = push;
                way = outward;
            }
            if (deepest <= 0f) break;
            float allowed = MathF.Min(deepest + WallSkin * 0.5f, r * 2f - Vector3.Distance(start, Position));
            if (allowed <= 0f) break;
            if (BodySweep.Sweep(shape, feet, way, allowed, faces, floors, out BodySweep.Contact wall))
                allowed = MathF.Max(0f, wall.Distance - WallSkin * 0.5f);
            if (allowed <= 1e-4f) break;
            Position += way * allowed;
        }
        LastPushOut = Vector3.Distance(start, Position);
    }

    private void MoveHorizontalVolume(Vector3 move, float dt)
    {
        if (move.LengthSquared() < 1e-8f) return;
        ConstrainTerrainHorizontal(ref move);
        if (move.LengthSquared() < 1e-8f) return;
        if (!HasGeometryCollision) { Position += move; return; }

        if (_squeezing)
        {
            SqueezeOut(move);
            return;
        }

        Vector3 start = Position, wanted = move;
        float asked = move.Length();
        float r = BodyRadius;
        float reach = r + asked + StepUpAdvance + 0.1f;
        GatherFaces(start - new Vector3(reach, reach, BodyStep),
            start + new Vector3(reach, reach, BodyHeight + BodyStep));
        BodyShape shape = new(r, BodyHeight - GroundContactEpsilon);
        Vector3 lastWall = default;
        for (int slide = 0; slide < 4; slide++)
        {
            float distance = move.Length();
            if (distance < 1e-5f) break;
            Vector3 direction = move / distance;
            ReadOnlySpan<bool> floors = Grounded ? IgnoreFloors(Position) : default;
            Vector3 feet = Position + new Vector3(0f, 0f, GroundContactEpsilon);
            if (!BodySweep.Sweep(shape, feet, direction, distance, Faces, floors, out BodySweep.Contact wall))
            {
                Position += move;
                break;
            }
            if (Grounded && slide < 2 && TryStepUpVolume(direction, distance, wall)) break;

            SolidFace face = Faces[wall.Index];
            LastBlockPoint = Vector3.Clamp(feet + direction * wall.Distance, face.Min, face.Max);
            LastBlockNormal = wall.FaceNormal;
            LastBlockTriangle = face.Triangle;
            LastBlockAgeSeconds = 0f;

            Vector3 level = wall.Normal with { Z = 0f };
            float levelness = level.Length();
            float into = -Vector3.Dot(direction, wall.Normal);
            float advance = MathF.Max(0f, wall.Distance - WallSkin / MathF.Max(0.1f, into));
            Position += direction * advance;
            if (levelness < 1e-3f) break;
            level /= levelness;
            move = direction * (distance - advance);
            float inward = Vector3.Dot(move, level);
            if (inward < 0f) move -= level * inward;
            move.Z = 0f;
            // Between two walls that lean on each other there is nowhere left to slide.
            if (lastWall != default && Vector3.Dot(move, lastWall) < -1e-5f) break;
            lastWall = level;
        }

        Vector2 made = new(Position.X - start.X, Position.Y - start.Y);
        if (Vector3.Distance(Position, _pocketAt) > PocketReach) (_pocketAt, _pocketTried) = (Position, 0);
        if (made.Length() >= asked * 0.1f) { _embeddedSeconds = 0f; return; }
        _pocketTried |= 1 << ((int)MathF.Round(MathF.Atan2(wanted.Y, wanted.X) / (MathF.PI / 4f)) & 7);
        _embeddedSeconds = StandsInWall() ? _embeddedSeconds + dt : 0f;
        _squeezing = _embeddedSeconds >= EmbeddedSeconds ||
            BitOperations.PopCount((uint)_pocketTried) >= PocketDirections;
    }

    /// <summary>
    /// The way out for a body bigger than the space it stands in (a change of form, a server
    /// placement, a fall between crates): its shoulders pass, its centre line does not, and it is an
    /// ordinary body again once it stands clear.
    /// </summary>
    private void SqueezeOut(Vector3 move)
    {
        for (int slide = 0; slide < 2; slide++)
        {
            float distance = move.Length();
            if (distance < 1e-5f) break;
            Vector3 direction = move / distance;
            RayHit? wall = null;
            for (int band = 0; band < 3; band++)
            {
                float height = band switch { 0 => BodyStep + GroundContactEpsilon, 1 => BodyHeight * 0.5f, _ => BodyHeight * 0.9f };
                if (FrontOfWall(Position + new Vector3(0f, 0f, MathF.Min(height, BodyHeight * 0.9f)), direction,
                        distance + SqueezeRadius) is { } hit && (wall is null || hit.Distance < wall.Value.Distance))
                    wall = hit;
            }
            if (wall is not { } stop) { Position += move; break; }
            Position += direction * MathF.Max(0f, stop.Distance - SqueezeRadius);
            Vector3 level = stop.Normal with { Z = 0f };
            if (level.LengthSquared() < 1e-6f) break;
            level = Vector3.Normalize(level);
            move -= level * MathF.Min(0f, Vector3.Dot(move, level));
        }
        if (StandsInWall()) return;
        _squeezing = false;
        _embeddedSeconds = 0f;
        (_pocketAt, _pocketTried) = (Position, 0);
    }

    /// <summary>
    /// The nearest wall ahead of the centre line. When that line itself stands inside a wall, the
    /// near side of it is the way out and does not count. Inside means a face met from behind both
    /// ahead and at the back, at most <see cref="SolidDepth"/> apart: not every building's faces are
    /// wound the same way, so one face met from behind proves nothing. A door always counts.
    /// </summary>
    private RayHit? FrontOfWall(Vector3 origin, Vector3 direction, float distance)
    {
        if (RaycastGeometry(origin, direction, distance) is not { } hit) return null;
        if (FromBehind(origin, direction, hit.Distance + 1e-4f) is not { } ahead || ahead < hit.Distance - 1e-3f ||
            FromBehind(origin, -direction, SolidDepth - ahead) is null)
            return hit;
        float passed = ahead + 1e-3f;
        if (passed >= distance ||
            RaycastGeometry(origin + direction * passed, direction, distance - passed) is not { } next) return null;
        return next with { Distance = next.Distance + passed };
    }

    /// <summary>Distance to the first face of the still world, if the ray meets that face from behind.</summary>
    private float? FromBehind(Vector3 origin, Vector3 direction, float distance)
    {
        if (distance <= 0f || Collision?.Raycast(origin, direction, distance) is not { } hit ||
            !Collision.TryGetTriangle(hit.Triangle, out Vector3 a, out Vector3 b, out Vector3 c)) return null;
        return Vector3.Dot(Vector3.Cross(b - a, c - a), direction) > 0f ? hit.Distance : null;
    }

    private bool StandsInWall()
    {
        float r = BodyRadius;
        GatherFaces(Position - new Vector3(r, r, 0f), Position + new Vector3(r, r, BodyHeight));
        ReadOnlySpan<bool> floors = IgnoreFloors(Position);
        BodyShape shape = new(r, BodyHeight - GroundContactEpsilon);
        Vector3 feet = Position + new Vector3(0f, 0f, GroundContactEpsilon);
        for (int i = 0; i < Faces.Length; i++)
            if (!floors[i] && BodySweep.OverlapLevel(shape, feet, Faces[i], out _, out float push) && push > WallSkin)
                return true;
        return false;
    }

    /// <summary>
    /// The atomic ledge step for a volume: up by the free height, forward as far as the raised body
    /// goes, down onto a walkable floor. The same two looks as <see cref="TryStepUp"/>, a body length
    /// for a lone kerb and just past the edge for a flight of steps.
    /// </summary>
    private bool TryStepUpVolume(Vector3 direction, float travel, in BodySweep.Contact wall)
    {
        float wallDistance = wall.Distance;
        if (!Grounded || travel <= 1e-6f) return false;
        BodyShape shape = new(BodyRadius, BodyHeight - GroundContactEpsilon);
        Vector3 feet = Position + new Vector3(0f, 0f, GroundContactEpsilon);
        float raise = BodyStep;
        if (BodySweep.Sweep(shape, feet, Vector3.UnitZ, raise, Faces, default, out BodySweep.Contact ceiling))
            raise = MathF.Max(0f, ceiling.Distance - WallSkin);
        if (raise <= GroundContactEpsilon) return false;

        float far = MathF.Max(travel, StepUpAdvance);
        float run = far;
        Vector3 raised = feet + new Vector3(0f, 0f, raise);
        // Floors are what this looks for; only what the raised body would run into shortens the look.
        ReadOnlySpan<bool> floors = IgnoreFloors(Position + new Vector3(0f, 0f, raise));
        if (BodySweep.Sweep(shape, raised, direction, far, Faces, floors, out BodySweep.Contact ahead))
            run = MathF.Max(0f, ahead.Distance - WallSkin);
        if (run < 0.05f) return false;

        // The sides meet the riser first; the feet are over the tread once the middle has crossed it.
        float into = MathF.Max(0.25f, -Vector3.Dot(direction, wall.Normal));
        float middle = BodyRadius * (MathF.Abs(wall.Normal.X) + MathF.Abs(wall.Normal.Y)) / into;
        float near = MathF.Max(travel, wallDistance + middle + MathF.Min(0.15f, BodyRadius * 0.5f));
        return StepOnto(direction, travel, run, raise, wallDistance) ||
               near < run - 1e-3f && StepOnto(direction, travel, near, raise, wallDistance);
    }

    private bool StepOnto(Vector3 direction, float travel, float advance, float raise, float wallDistance)
    {
        Vector3 target = Position + direction * advance;
        Vector3 probe = target + Vector3.UnitZ * (raise + GroundContactEpsilon);
        float settleReach = raise + advance * StepSlopeRatio + StepSnapSlack + GroundContactEpsilon;
        if (RaycastGeometry(probe, Down, settleReach) is not { } down || down.Normal.Z <= _minGroundZ)
            return false;
        float top = probe.Z - down.Distance;
        float rise = top - Position.Z;
        if (rise <= GroundContactEpsilon || rise > raise) return false;

        // Only this step's travel is spent, or the little more it takes for the feet to be over the
        // tread: short of it the ground resolver would put the body back down inside the riser. The
        // look ahead certified the tread; going all the way to it at once would be a hop.
        float commit = MathF.Min(advance, MathF.Max(travel, wallDistance + 0.02f));
        while (commit < advance && !TreadUnderfoot(Position + direction * commit, top))
            commit = MathF.Min(advance, commit + BodyRadius * 0.2f);
        Vector3 landed = Position + direction * commit;
        Position = new Vector3(landed.X, landed.Y, top);
        Velocity.Z = 0f;
        Grounded = true;
        return true;
    }

    /// <summary>Whether the ground resolver's own support probes would find the tread from here.</summary>
    private bool TreadUnderfoot(Vector3 at, float top)
    {
        foreach (Vector2 direction in SupportProbeDirections)
        {
            Vector2 offset = direction * (BodyRadius * 0.85f);
            Vector3 origin = new(at.X + offset.X, at.Y + offset.Y, top + 0.1f);
            if (RaycastGeometry(origin, Down, 0.15f) is { } hit && hit.Normal.Z > _minGroundZ) return true;
        }
        return false;
    }

    /// <summary>Let the body fall by <paramref name="drop"/>, sliding down whatever is too steep to stand on.</summary>
    private void MoveFallingVolume(float drop)
    {
        if (!HasGeometryCollision) { Position.Z -= drop; return; }
        float r = BodyRadius;
        BodyShape shape = new(r, BodyHeight);
        Vector3 reach = new(r + drop, r + drop, drop + GroundContactEpsilon);
        GatherFaces(Position - reach, Position + reach + new Vector3(0f, 0f, BodyHeight));
        Vector3 remaining = new(0f, 0f, -drop);
        for (int slide = 0; slide < 4; slide++)
        {
            float distance = remaining.Length();
            if (distance < 1e-5f) return;
            Vector3 direction = remaining / distance;
            if (!BodySweep.Sweep(shape, Position, direction, distance, Faces, default, out BodySweep.Contact contact))
            {
                Position += remaining;
                return;
            }
            bool onFace = Vector3.Dot(contact.Normal, contact.FaceNormal) > 0.99f;
            if (onFace && contact.FaceNormal.Z > _minGroundZ)
            {
                // Standing on it. The ground resolver settles the height and owns the landing.
                Position += direction * contact.Distance;
                return;
            }
            float into = -Vector3.Dot(direction, contact.Normal);
            float advance = MathF.Max(0f, contact.Distance - WallSkin / MathF.Max(0.1f, into));
            Position += direction * advance;
            remaining -= direction * advance;
            float velocityInto = Velocity.Z * contact.Normal.Z;
            if (velocityInto < 0f) Velocity.Z -= contact.Normal.Z * velocityInto;
            float inward = Vector3.Dot(remaining, contact.Normal);
            if (inward >= -1e-6f) return;
            remaining -= contact.Normal * inward;
            remaining.Z = MathF.Min(0f, remaining.Z);
        }
    }

    /// <summary>How far the head may rise this step before it meets something overhead.</summary>
    private bool ClipRiseVolume(float startZ, ref float rise)
    {
        float r = BodyRadius;
        Vector3 feet = Position with { Z = startZ };
        GatherFaces(feet - new Vector3(r, r, 0f), feet + new Vector3(r, r, BodyHeight + rise + WallSkin));
        if (!BodySweep.Sweep(new BodyShape(r, BodyHeight), feet, Vector3.UnitZ, rise + WallSkin, Faces, default,
                out BodySweep.Contact ceiling) || ceiling.Normal.Z >= -0.01f)
            return false;
        rise = Math.Clamp(ceiling.Distance - WallSkin, 0f, rise);
        return true;
    }

    /// <summary>
    /// A volume can come to rest where no floor is under its feet: across a gap narrower than itself,
    /// on the top of a post. It stands there. Without this it would hang in a fall it cannot finish.
    /// </summary>
    private void SettleWedgedVolume(float startZ, float dt)
    {
        if (Grounded) { _wedgeSeconds = 0f; _wedged = false; return; }
        _wedgeSeconds = Velocity.Z <= 0f && HasGeometryCollision && !NoGroundBelow
            ? AirborneArcLaw.RestingClock(_wedgeSeconds, startZ - Position.Z, dt) : 0f;
        _wedged = AirborneArcLaw.Resting(_wedgeSeconds);
        if (!_wedged) return;
        Grounded = true;
        GroundSource = "wedged";
        Velocity.Z = 0f;
    }
}
