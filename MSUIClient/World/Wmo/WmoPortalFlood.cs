using System.Numerics;
using MSUIClient.Formats;

namespace MSUIClient.World.Wmo;

/// <summary>
/// Which groups of one placed building the camera can see through its doorways, and which of them
/// belong to the same closed interior as the camera (they take the building's own fog).
///
/// Three passes, as 1.12 runs them. FIRST the walk from the camera's room, each doorway narrowing
/// the piece of screen the next room may use. A doorway onto an outdoor (0x8) group leaves that
/// piece of screen behind as a WINDOW. SECOND, per window, every outdoor group whose box touches
/// the view through that window is visible and is walked from in turn: a shell part nobody can see
/// through any doorway stays culled, and a room seen through its far wall's doorway is found.
/// THIRD, groups flagged to draw always (0x10000) are visible whatever the walk said; the frustum
/// test that follows is their only gate.
///
/// From outside the building every outdoor group starts the walk with the full screen, and there
/// are no windows.
///
/// Two deliberate widenings, both towards drawing more: a doorway reached along two routes keeps
/// the box around both pieces of screen (1.12 keeps the first it meets), and the depth cap is
/// above 1.12's ten.
/// </summary>
public static class WmoPortalFlood
{
    public const uint Exterior = 0x8, ExteriorLit = 0x40, AlwaysDraw = 0x10000;
    private const int DepthCap = 64;
    private const int MaxSteps = 1 << 16;
    private const float RectEps = 0.001f;
    private const float WClampBand = 0.001f, WClampSub = 1.0e-5f;

    /// <summary>One group as the walk needs it; <see cref="Index"/> is its file number.</summary>
    public readonly record struct Group(int Index, uint Flags, int PortalStart, int PortalCount,
        Vector3 Min, Vector3 Max);

    /// <summary>The parts of a building that never change, prepared once.</summary>
    public sealed class Graph
    {
        public readonly Group[] Groups;
        public readonly IReadOnlyList<WmoPortal> Portals;
        public readonly IReadOnlyList<WmoPortalRef> Refs;
        public readonly IReadOnlyList<(float x, float y, float z)> Vertices;
        public readonly Dictionary<int, int> ByIndex;

        public Graph(Group[] groups, IReadOnlyList<WmoPortal> portals, IReadOnlyList<WmoPortalRef> refs,
            IReadOnlyList<(float x, float y, float z)> vertices)
        {
            Groups = groups; Portals = portals; Refs = refs; Vertices = vertices;
            ByIndex = new Dictionary<int, int>(groups.Length);
            for (int i = 0; i < groups.Length; i++) ByIndex[groups[i].Index] = i;
        }
    }

    public sealed class Result
    {
        public readonly HashSet<int> Visible = [];
        /// <summary>False when there was nowhere to start: the caller keeps its own rule.</summary>
        public bool Seeded;
        /// <summary>Rooms joined to the camera's room by interior groups only.</summary>
        public readonly HashSet<int> SameInterior = [];
        /// <summary>Screen pieces (min x, min y, max x, max y) opening onto the outdoors.</summary>
        public readonly List<Vector4> Windows = [];
    }

    private readonly record struct Step(int Group, int Came, Vector4 Rect, int Depth, bool Chain);

    private static readonly Vector4 FullScreen = new(-1f, -1f, 1f, 1f);

    public static bool IsInterior(uint flags) => (flags & (Exterior | ExteriorLit)) == 0;

    /// <summary><paramref name="seeds"/>: the camera's room(s), or null from outside. The view matrix
    /// is camera-relative, row vectors, as Camera.RelativeViewProjection.</summary>
    public static Result Compute(Graph graph, IReadOnlyList<int>? seeds, Matrix4x4 placement,
        Vector3 camera, Matrix4x4 relativeViewProjection)
    {
        var result = new Result();
        if (!Matrix4x4.Invert(placement, out var inverse)) return result;
        Vector3 eye = Vector3.Transform(camera, inverse);
        Matrix4x4 clip = placement * Matrix4x4.CreateTranslation(-camera) * relativeViewProjection;

        var stack = new Stack<Step>();
        var windows = new Dictionary<int, Vector4>();
        var walked = new List<(Vector4 Rect, bool Chain)>?[graph.Groups.Length];
        bool inside = seeds is not null;
        if (seeds is not null)
        {
            foreach (int seed in seeds)
                if (graph.ByIndex.ContainsKey(seed)) stack.Push(new Step(seed, -1, FullScreen, 0, true));
        }
        else
            foreach (var g in graph.Groups)
                if ((g.Flags & Exterior) != 0) stack.Push(new Step(g.Index, -1, FullScreen, 0, false));
        if (stack.Count == 0) return result;
        result.Seeded = true;

        int steps = 0;
        Walk(graph, stack, result, eye, clip, inside ? windows : null, walked, ref steps);

        foreach (Vector4 window in windows.Values)
        {
            result.Windows.Add(window);
            foreach (var g in graph.Groups)
                if ((g.Flags & (Exterior | AlwaysDraw)) == Exterior && BoxInWindow(clip, g.Min, g.Max, window))
                    stack.Push(new Step(g.Index, -1, window, 0, false));
            Walk(graph, stack, result, eye, clip, null, walked, ref steps);
        }

        foreach (var g in graph.Groups)
            if ((g.Flags & AlwaysDraw) != 0) result.Visible.Add(g.Index);
        return result;
    }

    private static void Walk(Graph graph, Stack<Step> stack, Result result, Vector3 eye, Matrix4x4 clip,
        Dictionary<int, Vector4>? windows, List<(Vector4 Rect, bool Chain)>?[] walked, ref int steps)
    {
        while (stack.Count > 0)
        {
            Step step = stack.Pop();
            if (++steps > MaxSteps) { stack.Clear(); break; }
            result.Visible.Add(step.Group);
            if (!graph.ByIndex.TryGetValue(step.Group, out int slot)) continue;   // no geometry: a dead end
            ref readonly Group group = ref graph.Groups[slot];
            bool chain = step.Chain && IsInterior(group.Flags);
            if (chain) result.SameInterior.Add(step.Group);
            if (step.Depth >= DepthCap || AlreadyWalked(ref walked[slot], step)) continue;

            int end = Math.Min(group.PortalStart + group.PortalCount, graph.Refs.Count);
            for (int i = Math.Max(0, group.PortalStart); i < end; i++)
            {
                WmoPortalRef reference = graph.Refs[i];
                int next = reference.GroupIndex;
                if (next == ushort.MaxValue || next == step.Came || reference.PortalIndex >= graph.Portals.Count)
                    continue;
                WmoPortal portal = graph.Portals[reference.PortalIndex];
                float distance = portal.NormalX * eye.X + portal.NormalY * eye.Y + portal.NormalZ * eye.Z
                    + portal.PlaneDistance;
                if ((reference.Side < 0 ? -distance : distance) < 0f) continue;   // facing away

                Vector4 opening;
                // Standing in the doorway itself the projection is singular: the room ahead gets
                // everything this one had, or it would vanish for exactly one frame.
                if (MathF.Abs(distance) <= 0.01f && EyeInPortal(graph, portal, eye)) opening = FullScreen;
                else if (!ScreenRect(graph, portal, clip, out opening)) continue;

                var rect = new Vector4(MathF.Max(step.Rect.X, opening.X), MathF.Max(step.Rect.Y, opening.Y),
                    MathF.Min(step.Rect.Z, opening.Z), MathF.Min(step.Rect.W, opening.W));
                if (rect.Z - rect.X < RectEps || rect.W - rect.Y < RectEps) continue;

                if (windows is not null && graph.ByIndex.TryGetValue(next, out int nextSlot) &&
                    (graph.Groups[nextSlot].Flags & Exterior) != 0)
                    windows[reference.PortalIndex] = windows.TryGetValue(reference.PortalIndex, out var had)
                        ? new Vector4(MathF.Min(had.X, rect.X), MathF.Min(had.Y, rect.Y),
                            MathF.Max(had.Z, rect.Z), MathF.Max(had.W, rect.W))
                        : rect;
                stack.Push(new Step(next, step.Group, rect, step.Depth + 1, chain));
            }
        }
    }

    /// <summary>A walk through the same room with a piece of screen at least as large already found
    /// everything this one could; a city's many loops would otherwise repeat it hundreds of times.</summary>
    private static bool AlreadyWalked(ref List<(Vector4 Rect, bool Chain)>? walks, in Step step)
    {
        walks ??= new(2);
        foreach (var (r, chain) in walks)
            if ((chain || !step.Chain) && r.X <= step.Rect.X && r.Y <= step.Rect.Y &&
                r.Z >= step.Rect.Z && r.W >= step.Rect.W)
                return true;
        walks.Add((step.Rect, step.Chain));
        return false;
    }

    /// <summary>Conservative: false only when all eight corners lie beyond one side of the window.</summary>
    public static bool BoxInWindow(Matrix4x4 clip, Vector3 min, Vector3 max, Vector4 window)
    {
        int outside = 0b1111;
        for (int c = 0; c < 8 && outside != 0; c++)
        {
            Vector4 v = Vector4.Transform(new Vector4((c & 1) == 0 ? min.X : max.X,
                (c & 2) == 0 ? min.Y : max.Y, (c & 4) == 0 ? min.Z : max.Z, 1f), clip);
            int sides = 0;
            if (v.X < window.X * v.W) sides |= 1;
            if (v.Y < window.Y * v.W) sides |= 2;
            if (v.X > window.Z * v.W) sides |= 4;
            if (v.Y > window.W * v.W) sides |= 8;
            outside &= sides;
        }
        return outside == 0;
    }

    /// <summary>The doorway's bounding rectangle on screen, clipped to the four side planes only:
    /// with no near plane a doorway around the eye opens wide instead of collapsing.</summary>
    private static bool ScreenRect(Graph graph, WmoPortal portal, Matrix4x4 clip, out Vector4 rect)
    {
        rect = default;
        int start = portal.StartVertex, count = portal.VertexCount;
        if (count < 3 || start + count > graph.Vertices.Count || count > 60) return false;
        Span<Vector4> a = stackalloc Vector4[68], b = stackalloc Vector4[68];
        for (int i = 0; i < count; i++)
        {
            var v = graph.Vertices[start + i];
            a[i] = Vector4.Transform(new Vector4(v.x, v.y, v.z, 1f), clip);
        }
        for (int plane = 0; plane < 4; plane++)
        {
            int kept = 0;
            for (int i = 0; i < count; i++)
            {
                Vector4 p = a[i], q = a[i + 1 == count ? 0 : i + 1];
                float fp = Side(p, plane), fq = Side(q, plane);
                if (fp >= 0f) b[kept++] = p;
                if ((fp >= 0f) != (fq >= 0f)) b[kept++] = p + (q - p) * (fp / (fp - fq));
            }
            if (kept < 3) return false;
            count = kept;
            Span<Vector4> swap = a; a = b; b = swap;
        }
        rect = new Vector4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
        for (int i = 0; i < count; i++)
        {
            float w = MathF.Abs(a[i].W) < WClampBand ? WClampSub : a[i].W;
            float x = a[i].X / w, y = a[i].Y / w;
            rect = new Vector4(MathF.Min(rect.X, x), MathF.Min(rect.Y, y), MathF.Max(rect.Z, x), MathF.Max(rect.W, y));
        }
        return true;

        static float Side(Vector4 v, int plane) => plane switch
        {
            0 => v.W + v.X, 1 => v.W - v.X, 2 => v.W + v.Y, _ => v.W - v.Y,
        };
    }

    private static bool EyeInPortal(Graph graph, WmoPortal portal, Vector3 eye)
    {
        int start = portal.StartVertex, count = portal.VertexCount;
        if (count < 3 || start + count > graph.Vertices.Count) return false;
        float ax = MathF.Abs(portal.NormalX), ay = MathF.Abs(portal.NormalY), az = MathF.Abs(portal.NormalZ);
        int drop = ax >= ay && ax >= az ? 0 : ay >= az ? 1 : 2;
        Vector2 Flat(float x, float y, float z) => drop switch { 0 => new(y, z), 1 => new(x, z), _ => new(x, y) };
        Vector2 point = Flat(eye.X, eye.Y, eye.Z);
        bool inside = false;
        var last = graph.Vertices[start + count - 1];
        Vector2 previous = Flat(last.x, last.y, last.z);
        for (int i = 0; i < count; i++)
        {
            var v = graph.Vertices[start + i];
            Vector2 current = Flat(v.x, v.y, v.z);
            if ((current.Y > point.Y) != (previous.Y > point.Y) &&
                point.X < (previous.X - current.X) * (point.Y - current.Y) / (previous.Y - current.Y) + current.X)
                inside = !inside;
            previous = current;
        }
        return inside;
    }
}
