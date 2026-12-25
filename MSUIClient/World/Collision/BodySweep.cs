using System.Numerics;

namespace MSUIClient.World.Collision;

/// <summary>One world-space collision triangle a body is tested against.</summary>
public readonly struct SolidFace
{
    public readonly Vector3 A, B, C;

    /// <summary>Unit normal as wound. The sweeps are two-sided and turn it toward the body.</summary>
    public readonly Vector3 Normal;

    public readonly Vector3 Min, Max;

    /// <summary>Index in the <see cref="CollisionWorld"/>, or -1 for a live object.</summary>
    public readonly int Triangle;

    public SolidFace(Vector3 a, Vector3 b, Vector3 c, int triangle)
    {
        (A, B, C, Triangle) = (a, b, c, triangle);
        Vector3 cross = Vector3.Cross(b - a, c - a);
        float length = cross.Length();
        Normal = length > 1e-9f ? cross / length : Vector3.Zero;
        Min = Vector3.Min(a, Vector3.Min(b, c));
        Max = Vector3.Max(a, Vector3.Max(b, c));
    }
}

/// <summary>
/// The moving body as a volume: the 1.12 shape, a square column standing on an upside-down pyramid
/// whose point is the feet. The column never turns with the body, so turning on the spot cannot
/// push it into a wall. The slanted foot is what lets a body ride over a low lip.
/// </summary>
public readonly record struct BodyShape(float HalfWidth, float Height)
{
    /// <summary>Rise of the foot pyramid per yard of half width.</summary>
    public const float FootRise = 1.849399f;

    /// <summary>Where the slanted foot ends and the straight sides begin.</summary>
    public float ShoulderZ => MathF.Min(HalfWidth * FootRise, Height * 0.9f);
}

/// <summary>
/// First contact of a <see cref="BodyShape"/> with a set of triangles, by a swept separating-axis
/// test. Exact for the convex pair, so nothing is thin or fast enough to be missed between samples.
/// </summary>
public static class BodySweep
{
    /// <summary>
    /// <paramref name="Distance"/> is the travel to the contact and <paramref name="Normal"/> the
    /// direction from the face to the body there. <paramref name="FaceNormal"/> is the triangle's
    /// own normal on the body's side: it says whether the face is a floor or a wall, which the
    /// contact direction at an edge does not.
    /// </summary>
    public readonly record struct Contact(
        float Distance, Vector3 Normal, Vector3 FaceNormal, int Index, float Depth);

    /// <summary>
    /// A body already inside a face by less than this is only touching it. The margin also keeps
    /// the float error of a resting body from reading as a collision.
    /// </summary>
    public const float Touch = 0.004f;

    /// <summary>
    /// The nearest face that stops <paramref name="shape"/> moving from <paramref name="feet"/>.
    /// A face the body already overlaps stops only motion that would go deeper into it, so an
    /// embedded body can always leave. Faces for which <paramref name="ignore"/> is set are skipped.
    /// </summary>
    public static bool Sweep(in BodyShape shape, Vector3 feet, Vector3 direction, float distance,
        ReadOnlySpan<SolidFace> faces, ReadOnlySpan<bool> ignore, out Contact contact)
    {
        contact = default;
        if (faces.Length == 0 || distance < 0f) return false;
        float r = shape.HalfWidth;
        Vector3 travel = direction * distance;
        Vector3 lo = Vector3.Min(feet, feet + travel) - new Vector3(r, r, 0f) - new Vector3(Touch);
        Vector3 hi = Vector3.Max(feet, feet + travel) + new Vector3(r, r, shape.Height) + new Vector3(Touch);
        bool found = false;
        float best = distance;
        for (int i = 0; i < faces.Length; i++)
        {
            if (ignore.Length != 0 && ignore[i]) continue;
            ref readonly SolidFace face = ref faces[i];
            if (face.Max.X < lo.X || face.Min.X > hi.X || face.Max.Y < lo.Y || face.Min.Y > hi.Y ||
                face.Max.Z < lo.Z || face.Min.Z > hi.Z)
                continue;
            if (!SweepFace(shape, feet, direction, best, face, out float t, out Vector3 normal, out float depth))
                continue;
            if (depth > 0f)
            {
                if (Vector3.Dot(direction, normal) >= -1e-3f) continue;
                t = 0f;
            }
            if (found && t >= best) continue;
            found = true;
            best = t;
            contact = new Contact(t, normal, FaceToward(face, normal, direction), i, depth);
        }
        return found;
    }

    /// <summary>
    /// How deep <paramref name="shape"/> stands in <paramref name="face"/> and the shortest way out
    /// among directions level enough to push a body sideways. False when they are apart or only touch.
    /// </summary>
    public static bool OverlapLevel(in BodyShape shape, Vector3 feet, in SolidFace face,
        out Vector3 outward, out float push)
    {
        outward = default;
        push = float.MaxValue;
        Overlap test = new() { Best = float.MaxValue, BestLevel = float.MaxValue };
        if (!VisitAxes(shape, feet, face, ref test)) return false;
        if (test.Best <= Touch || test.BestLevel == float.MaxValue) return false;
        outward = test.LevelNormal;
        push = test.BestLevel;
        return true;
    }

    private static Vector3 FaceToward(in SolidFace face, Vector3 contactNormal, Vector3 direction)
    {
        float side = Vector3.Dot(face.Normal, contactNormal);
        if (MathF.Abs(side) < 1e-3f) side = -Vector3.Dot(face.Normal, direction);
        return side < 0f ? -face.Normal : face.Normal;
    }

    private interface IAxisTest
    {
        /// <summary>Body spans [bodyMin, bodyMax] and the face [faceMin, faceMax] on a unit axis.
        /// False ends the test: the two never meet.</summary>
        bool Visit(Vector3 axis, float bodyMin, float bodyMax, float faceMin, float faceMax);
    }

    private struct Swept : IAxisTest
    {
        public Vector3 Direction;
        public float Limit, Enter, Exit, Depth;
        public Vector3 EnterNormal, DepthNormal;

        public bool Visit(Vector3 axis, float bodyMin, float bodyMax, float faceMin, float faceMax)
        {
            float speed = Vector3.Dot(axis, Direction);
            float below = faceMin - bodyMax;   // > 0: the body is on the low side
            float above = bodyMin - faceMax;   // > 0: the body is on the high side
            if (below > -Touch || above > -Touch)
            {
                bool low = below > above;
                float gap = low ? below : above;
                float closing = low ? speed : -speed;
                if (closing <= 1e-7f) return false;
                float t = MathF.Max(0f, gap / closing);
                if (t > Limit) return false;
                if (t > Enter || EnterNormal == Vector3.Zero)
                {
                    Enter = t;
                    EnterNormal = low ? -axis : axis;
                }
                float leave = (low ? faceMax - bodyMin : bodyMax - faceMin) / closing;
                Exit = MathF.Min(Exit, leave);
                return Enter <= Exit;
            }
            float overlap = MathF.Min(-below, -above);
            if (overlap < Depth)
            {
                Depth = overlap;
                DepthNormal = -below < -above ? -axis : axis;
            }
            if (MathF.Abs(speed) > 1e-7f)
                Exit = MathF.Min(Exit, (speed > 0f ? faceMax - bodyMin : bodyMax - faceMin) / MathF.Abs(speed));
            return Enter <= Exit;
        }
    }

    private struct Overlap : IAxisTest
    {
        public float Best, BestLevel;
        public Vector3 LevelNormal;

        public bool Visit(Vector3 axis, float bodyMin, float bodyMax, float faceMin, float faceMax)
        {
            float low = bodyMax - faceMin, high = faceMax - bodyMin;
            float overlap = MathF.Min(low, high);
            if (overlap <= 0f) return false;
            Best = MathF.Min(Best, overlap);
            Vector2 level = new(axis.X, axis.Y);
            float levelness = level.Length();
            if (levelness < 0.3f) return true;
            float push = overlap / levelness;
            if (push >= BestLevel) return true;
            BestLevel = push;
            level /= low < high ? -levelness : levelness;
            LevelNormal = new Vector3(level, 0f);
            return true;
        }
    }

    private static bool SweepFace(in BodyShape shape, Vector3 feet, Vector3 direction, float limit,
        in SolidFace face, out float distance, out Vector3 normal, out float depth)
    {
        Swept test = new()
        {
            Direction = direction, Limit = limit, Enter = 0f, Exit = float.MaxValue, Depth = float.MaxValue,
        };
        distance = depth = 0f;
        normal = default;
        if (!VisitAxes(shape, feet, face, ref test)) return false;
        if (test.EnterNormal == Vector3.Zero)
        {
            depth = test.Depth;
            normal = test.DepthNormal;
            return true;
        }
        distance = test.Enter;
        normal = test.EnterNormal;
        return true;
    }

    private static bool VisitAxes<T>(in BodyShape shape, Vector3 feet, in SolidFace face, ref T test)
        where T : struct, IAxisTest
    {
        float r = shape.HalfWidth, h = shape.Height, foot = shape.ShoulderZ;
        Vector3 a = face.A - feet, b = face.B - feet, c = face.C - feet;

        // The body's own faces first: they reject most neighbours.
        if (!Try(Vector3.UnitX, ref test) || !Try(Vector3.UnitY, ref test) || !Try(Vector3.UnitZ, ref test) ||
            !Try(face.Normal, ref test))
            return false;
        float slope = 1f / MathF.Sqrt(foot * foot + r * r);
        float side = foot * slope, down = -r * slope;
        if (!Try(new Vector3(side, 0f, down), ref test) || !Try(new Vector3(-side, 0f, down), ref test) ||
            !Try(new Vector3(0f, side, down), ref test) || !Try(new Vector3(0f, -side, down), ref test))
            return false;
        for (int i = 0; i < 3; i++)
        {
            Vector3 edge = i == 0 ? b - a : i == 1 ? c - b : a - c;
            if (!TryCross(new Vector3(0f, -edge.Z, edge.Y), ref test) ||      // edge x X
                !TryCross(new Vector3(edge.Z, 0f, -edge.X), ref test) ||      // edge x Y
                !TryCross(new Vector3(-edge.Y, edge.X, 0f), ref test) ||      // edge x Z
                !TryCross(Vector3.Cross(edge, new Vector3(r, r, foot)), ref test) ||
                !TryCross(Vector3.Cross(edge, new Vector3(-r, r, foot)), ref test) ||
                !TryCross(Vector3.Cross(edge, new Vector3(r, -r, foot)), ref test) ||
                !TryCross(Vector3.Cross(edge, new Vector3(-r, -r, foot)), ref test))
                return false;
        }
        return true;

        bool TryCross(Vector3 axis, ref T visitor)
        {
            float lengthSq = axis.LengthSquared();
            // Parallel edges give no axis of their own.
            return lengthSq < 1e-8f || Try(axis / MathF.Sqrt(lengthSq), ref visitor);
        }

        bool Try(Vector3 axis, ref T visitor)
        {
            float level = r * (MathF.Abs(axis.X) + MathF.Abs(axis.Y));
            float top = axis.Z * h, shoulder = axis.Z * foot;
            float bodyMax = MathF.Max(0f, level + MathF.Max(top, shoulder));
            float bodyMin = MathF.Min(0f, MathF.Min(top, shoulder) - level);
            float da = Vector3.Dot(axis, a), db = Vector3.Dot(axis, b), dc = Vector3.Dot(axis, c);
            return visitor.Visit(axis, bodyMin, bodyMax,
                MathF.Min(da, MathF.Min(db, dc)), MathF.Max(da, MathF.Max(db, dc)));
        }
    }
}
