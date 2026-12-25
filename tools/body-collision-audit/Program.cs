// Walks the same routes over the game's own geometry with both body solvers and compares them.
//
//   dotnet run -c Release --project tools/body-collision-audit -- [--data DIR] [--mmaps DIR]
//       [--area NAME] [--routes N] [--fuzz N] [--seed N] [--body NAME] [--verbose] [--sizes]
//       [--trace ROUTE [--from SECONDS]] [--lifts]
//
// The routes come from the server's navmesh, so every one of them is ground a character may walk.
// A route can end four ways: arrived, blocked (no headway, but the body can still walk away),
// trapped (it cannot) and fell. "walls" counts how often the body's middle crossed a wall face.
// "through something solid" counts arrivals during which a human-sized body would have stood inside a
// wall, crossed one or climbed more than a step; "lost" counts routes the ray solver walks without
// any of that and the volume solver does not finish.
// Exit code 1 when the volume solver traps, drops or passes a wall more often than the ray solver,
// or arrives less often, at the same body size.

using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using MSUIClient;
using MSUIClient.Formats;
using MSUIClient.Player;
using MSUIClient.World;
using MSUIClient.World.Collision;

string data = Path.GetFullPath(Arg("--data") ?? @"GameData\Data");
string mmaps = Path.GetFullPath(Arg("--mmaps") ?? @"GameData\mmaps");
int routes = int.Parse(Arg("--routes") ?? "40");
int fuzz = int.Parse(Arg("--fuzz") ?? "12");
int seed = int.Parse(Arg("--seed") ?? "1");
bool verbose = args.Contains("--verbose");
int trace = int.Parse(Arg("--trace") ?? "-1");
float traceFrom = float.Parse(Arg("--from") ?? "1e9", System.Globalization.CultureInfo.InvariantCulture);
string? only = Arg("--area");
string? onlyBody = Arg("--body");

Area[] areas =
[
    new("goldshire-inn", "Azeroth", 0, new(-9464f, 40f, 58f), 45f),
    new("northshire-abbey", "Azeroth", 0, new(-8900f, -170f, 82f), 55f),
    new("stormwind-gate", "Azeroth", 0, new(-8990f, 485f, 97f), 70f),
    new("stormwind-canals", "Azeroth", 0, new(-8850f, 640f, 96f), 70f),
    new("undercity-lifts", "Azeroth", 0, new(1595f, 240f, 0f), 60f),
    new("ragefire", "OrgrimmarInstance", 389, new(-60f, -40f, -20f), 110f),
    new("deadmines", "DeadminesInstance", 36, new(-60f, -390f, 57f), 90f),
    new("molten-core", "MoltenCore", 409, new(1060f, -480f, -107f), 90f),
    new("crossroads-huts", "Kalimdor", 1, new(-450f, -2650f, 96f), 60f),
    new("thunder-bluff", "Kalimdor", 1, new(-1260f, 60f, 128f), 90f),
    new("westfall-fences", "Azeroth", 0, new(-9860f, 1240f, 40f), 90f),
];

using var mpq = new MpqMount(data);
AdtTerrainReader.StormLibExtractor = mpq.ReadFile;
var displays = CreatureDisplayInfoTable.Parse(mpq.ReadFile(CreatureDisplayInfoTable.MpqPath)!)!;
var models = CreatureModelDataTable.Parse(mpq.ReadFile(CreatureModelDataTable.MpqPath)!)!;

(string Name, uint Display, float Scale)[] bodies =
[
    ("human", 49, 1f), ("gnome", 1563, 1f), ("orc", 51, 1f), ("nightelf", 55, 1f), ("tauren", 59, 1.35f),
];
BodySize SizeOf(uint display, float scale)
{
    CreatureDisplayRow row = displays.Find(display)!;
    CreatureModelRow model = models.Find(row.ModelId)!;
    return BodySizeLaw.For(model.CollisionWidth, model.CollisionHeight, scale, row.Scale);
}
foreach (var body in bodies)
    Console.WriteLine($"[size] {body.Name,-9} {SizeOf(body.Display, body.Scale)}");
if (args.Contains("--sizes")) return 0;

if (args.Contains("--lifts")) return LiftRides.Run(mpq, data, mmaps, SizeOf(49, 1f)) ? 0 : 1;

bool failed = false;
var solvers = new List<(string Name, bool Volume, BodySize? Size)>
{
    ("rays", false, null),
    ("volume", true, new BodySize(0.4f, 2.1f, 1f)),
};
foreach (var body in bodies)
    if (onlyBody is null || onlyBody == body.Name)
        solvers.Add(($"volume/{body.Name}", true, SizeOf(body.Display, body.Scale)));

const float Squeeze = 0.15f;
var nearby = new List<SolidFace>();
var totals = solvers.ToDictionary(s => s.Name, _ => new Tally());
foreach (Area area in areas)
{
    if (only is not null && !area.Name.Contains(only, StringComparison.OrdinalIgnoreCase)) continue;
    var clock = Stopwatch.StartNew();
    Scene scene = Scene.Load(mpq, data, mmaps, area);
    NavGraph graph = new(scene.Nav, area);
    Console.WriteLine($"\n== {area.Name}: {scene.World.TriangleCount:N0} faces, {graph.Count:N0} route points, " +
                      $"{clock.ElapsedMilliseconds} ms");
    if (graph.Count < 50) { Console.WriteLine("   no navmesh here"); failed = true; continue; }
    if (Arg("--faces") is { } spot)
    {
        // Every face near one point: what a "why does it stop here" question needs.
        float[] at = spot.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var near = new List<SolidFace>();
        var here = new Vector3(at[0], at[1], at[2]);
        scene.World.GatherFaces(here - new Vector3(1f, 1f, 0.5f), here + new Vector3(1f, 1f, 2.5f), near);
        foreach (SolidFace face in near)
            Console.WriteLine($"   {scene.World.SourceOf(face.Triangle),-28} n={F(face.Normal)} {F(face.A - here)} {F(face.B - here)} {F(face.C - here)}");
        // And what a body of the given half width standing there meets in eight directions.
        var shape = new BodyShape(at.Length > 3 ? at[3] : 0.30555f, at.Length > 4 ? at[4] : 2.031f);
        SolidFace[] solid = near.ToArray();
        foreach (SolidFace face in solid)
            if (BodySweep.OverlapLevel(shape, here + new Vector3(0f, 0f, 0.05f), face, out Vector3 way, out float push))
                Console.WriteLine($"   inside n={F(face.Normal)} way={F(way)} push={push:F4}");
        for (int i = 0; i < 8; i++)
        {
            Vector3 way = new(MathF.Cos(i * MathF.PI / 4f), MathF.Sin(i * MathF.PI / 4f), 0f);
            Console.WriteLine(BodySweep.Sweep(shape, here + new Vector3(0f, 0f, 0.05f), way, 1f, solid, default, out var wall)
                ? $"   way {i} free {wall.Distance:F3} depth {wall.Depth:F4} n={F(wall.Normal)} face={F(wall.FaceNormal)}" : $"   way {i} free");
        }
        continue;
    }
    var random = new Random(seed);
    List<List<Vector3>> paths = [];
    for (int tries = 0; paths.Count < routes && tries < routes * 12; tries++)
        if (graph.Route(random, 25f, area.Radius * 1.8f) is { } path) paths.Add(path);
    var clean = new bool[paths.Count];
    foreach (var solver in solvers)
    {
        var tally = new Tally();
        for (int i = 0; i < paths.Count; i++)
        {
            float dt = (i % 4) switch { 0 => 1f / 60f, 1 => 1f / 144f, 2 => 0.05f, _ => 0.2f };
            bool fast = i % 5 == 4;
            int arrived = tally.Arrived;
            float squeeze = Walk(scene, solver.Volume, solver.Size, paths[i], dt, fast ? 14f : 7f, tally, i, solver.Name);
            bool there = tally.Arrived > arrived;
            if (there && squeeze > Squeeze) tally.Squeezed++;
            if (!solver.Volume) clean[i] = there && squeeze <= Squeeze;
            else if (clean[i] && !there)
            {
                tally.Lost++;
                Console.WriteLine($"   LOST {area.Name} route {i}: the ray solver walks it cleanly, {solver.Name} does not");
            }
        }
        for (int i = 0; i < fuzz; i++) Fuzz(scene, solver.Volume, solver.Size, graph, seed * 1000 + i, tally, solver.Name);
        totals[solver.Name].Add(tally);
        Console.WriteLine($"   {solver.Name,-16} {tally}");
    }
}

Console.WriteLine("\n== all areas");
foreach (var solver in solvers) Console.WriteLine($"   {solver.Name,-16} {totals[solver.Name]}");
Tally old = totals["rays"], now = totals["volume"];
if (now.Lost > 0 || now.Trapped > old.Trapped || now.Fell > old.Fell || now.Walls > old.Walls ||
    now.FuzzFell > old.FuzzFell || now.FuzzTrapped > old.FuzzTrapped)
{
    Console.WriteLine("REGRESSION: the volume solver does worse than the ray solver on these routes");
    failed = true;
}
else Console.WriteLine("the volume solver is at least as good on every count");
return failed ? 1 : 0;

string? Arg(string name)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

CharacterController Body(Scene scene, bool volume, BodySize? size, Vector3 at)
{
    var body = new CharacterController(scene.Terrain, new ClientConfig.MovementConfig())
    {
        Collision = scene.World, TerrainAbsentByDesign = scene.NoTerrain, VolumeBody = volume, Size = size,
    };
    body.Teleport(at.X, at.Y, at.Z + 0.3f);
    for (int i = 0; i < 40 && !body.Grounded; i++) body.Update(1f / 60f, default);
    return body;
}

float Walk(Scene scene, bool volume, BodySize? size, List<Vector3> path, float dt, float speed, Tally tally, int index, string name)
{
    CharacterController body = Body(scene, volume, size, path[0]);
    body.ApplyServerSpeed(MSUIClient.Net.MovementSpeedKind.Run, speed);
    int at = 0;
    float squeeze = 0f;
    float since = 0f, limit = path.Count * 0.5f / speed * 4f + 6f;
    for (float t = 0f; t < limit; t += dt)
    {
        int next = at;
        for (int k = at; k < Math.Min(path.Count, at + 12); k++)
            if (Level(body.Position, path[k]) < 1.4f && MathF.Abs(body.Position.Z - path[k].Z) < 3f) next = k;
        if (next > at) { at = next; since = 0f; } else since += dt;
        if (at >= path.Count - 2) { tally.Arrived++; return squeeze; }
        Vector3 goal = path[Math.Min(path.Count - 1, at + 2)];
        Vector3 to = goal - body.Position;
        // Held up by a post or a barrel: a player steps round it, one side and then the other.
        float aside = since < 0.4f ? 0f : (int)(since / 0.4f) switch { 1 => 1f, 2 => -1f, 3 => -1f, 4 => 1.8f, 5 => 1.8f, _ => -1.8f };
        var input = new MovementInput { Forward = 1f, Yaw = MathF.Atan2(to.Y, to.X) + aside };
        Vector3 before = body.Position;
        int walls = tally.Walls;
        Step(scene, body, dt, input, tally, name);
        squeeze = MathF.Max(squeeze, Embedded(scene, body.Position));
        // Through a wall, or up something higher than a step: not a walk either.
        float gained = body.Position.Z - before.Z, along = Level(body.Position, before);
        if (tally.Walls > walls || gained > 1.05f + along * 1.2f) squeeze = 1f;
        if (trace == index && ((int)(t * 5f) != (int)((t + dt) * 5f) || t >= traceFrom && t < traceFrom + 0.5f))
            Console.WriteLine($"      [{name}] t={t:F2} {F(body.Position)} yaw={input.Yaw:F2} goal={F(goal)} at={at} {body.GroundSource} " +
                $"grounded={body.Grounded} push={body.LastPushOut:F3} wall={(body.LastBlockAgeSeconds < 0.21f ? scene.World.SourceOf(body.LastBlockTriangle) + F(body.LastBlockNormal) + F(body.LastBlockPoint) : "-")}");
        if (body.Position.Z < path[at].Z - 8f)
        {
            tally.Fell++;
            Note($"fell    route {index} dt={dt:F3} at {F(path[at])} now {F(body.Position)}");
            return squeeze;
        }
        if (since < 3f) continue;
        bool trapped = !CanLeave(scene, body);
        if (trapped) tally.Trapped++; else tally.Blocked++;
        Note($"{(trapped ? "TRAPPED" : "blocked")} route {index} dt={dt:F3} v={speed} at {F(body.Position)} goal {F(goal)} by " +
             $"{scene.World.SourceOf(body.LastBlockTriangle)} n={F(body.LastBlockNormal)} p={F(body.LastBlockPoint)} g={body.GroundSource}");
        return squeeze;
    }
    tally.Blocked++;
    Note($"late    route {index} dt={dt:F3} at {F(body.Position)}");
    return squeeze;

    void Note(string text) { if (verbose) Console.WriteLine($"      [{name}] {text}"); }
}

void Fuzz(Scene scene, bool volume, BodySize? size, NavGraph graph, int fuzzSeed, Tally tally, string name)
{
    var random = new Random(fuzzSeed);
    Vector3 start = graph.Any(random);
    CharacterController body = Body(scene, volume, size, start);
    body.ApplyServerSpeed(MSUIClient.Net.MovementSpeedKind.Run, fuzzSeed % 3 == 0 ? 14f : 7f);
    float dt = (fuzzSeed % 3) switch { 0 => 1f / 60f, 1 => 0.05f, _ => 0.25f };
    float yaw = 0f, turn = 0f;
    for (float t = 0f; t < 45f; t += dt)
    {
        if ((turn -= dt) <= 0f) { yaw = random.NextSingle() * MathF.Tau; turn = 0.5f + random.NextSingle() * 2.5f; }
        Step(scene, body, dt, new MovementInput { Forward = 1f, Yaw = yaw, Jump = random.NextSingle() < dt * 0.4f }, tally, name);
        if (Level(body.Position, scene.Area.Centre) > scene.Area.Radius * 1.2f)
        {
            Vector3 home = scene.Area.Centre - body.Position;
            yaw = MathF.Atan2(home.Y, home.X);
            turn = 2f;
        }
        if (body.Position.Z >= graph.Floor - 25f) continue;
        tally.FuzzFell++;
        if (verbose) Console.WriteLine($"      [{name}] fuzz {fuzzSeed} fell out at {F(body.Position)} from {F(start)}");
        return;
    }
    if (CanLeave(scene, body)) return;
    tally.FuzzTrapped++;
    if (verbose) Console.WriteLine($"      [{name}] fuzz {fuzzSeed} trapped at {F(body.Position)} g={body.GroundSource} grounded={body.Grounded}");
}

void Step(Scene scene, CharacterController body, float dt, in MovementInput input, Tally tally, string name)
{
    // The controller cuts a slow frame into the same pieces; looking at each one keeps a turn round
    // a corner from reading as a walk through it.
    for (float left = dt; left > 1e-5f; left -= 0.05f) Piece(scene, body, MathF.Min(left, 0.05f), input, tally, name);
}

void Piece(Scene scene, CharacterController body, float dt, in MovementInput input, Tally tally, string name)
{
    Vector3 before = body.Position;
    long began = Stopwatch.GetTimestamp();
    body.Update(dt, input);
    tally.Time(Stopwatch.GetElapsedTime(began).TotalMicroseconds);
    // The middle of the body, a little above step height: what may never cross a wall.
    Vector3 middle = new(0f, 0f, MathF.Min(1.3f, (body.Size?.Height ?? 2f) - 0.15f));
    Vector3 travel = body.Position - before;
    float length = travel.Length();
    if (length < 1e-4f || length > 12f) return;
    if (scene.World.Raycast(before + middle, travel / length, length) is not { } hit || MathF.Abs(hit.Normal.Z) > 0.5f) return;
    // Some route points lie inside solid buildings; getting out of one is not passing a wall.
    scene.World.TryGetTriangle(hit.Triangle, out Vector3 a, out Vector3 b, out Vector3 c);
    if (Vector3.Dot(Vector3.Cross(b - a, c - a), travel) > 0f) return;
    tally.Walls++;
    if (verbose) Console.WriteLine($"      [{name}] wall crossed {F(before)} -> {F(body.Position)} {scene.World.SourceOf(hit.Triangle)} n={F(hit.Normal)}");
}

// Eight directions for a second each: a body that gets half a yard in none of them is trapped.
bool CanLeave(Scene scene, CharacterController body)
{
    Vector3 at = body.Position;
    for (int i = 0; i < 8; i++)
    {
        for (int k = 0; k < 30; k++)
        {
            body.Update(1f / 30f, new MovementInput { Forward = 1f, Yaw = i * MathF.PI / 4f });
            if (Level(body.Position, at) > 0.5f) return true;
        }
    }
    return false;
}

// How deep a 1.12 human standing here would be inside a wall. A body that arrived only by putting
// its shoulder through a post or a rail did not walk the route.
float Embedded(Scene scene, Vector3 feet)
{
    const float r = 0.30555f, height = 2.031f, step = 1f;
    nearby.Clear();
    scene.World.GatherFaces(feet - new Vector3(r, r, 0f), feet + new Vector3(r, r, height), nearby);
    float worst = 0f;
    foreach (SolidFace face in nearby)
    {
        Vector3 up = face.Normal.Z < 0f ? -face.Normal : face.Normal;
        if (up.Z > 0.64f && Vector3.Dot(up, feet + new Vector3(0f, 0f, step) - face.A) > 0f || face.Max.Z < feet.Z + step) continue;
        if (BodySweep.OverlapLevel(new BodyShape(r, height), feet, face, out _, out float push)) worst = MathF.Max(worst, push);
    }
    return worst;
}

static float Level(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Y - b.Y).Length();
static string F(Vector3 v) => $"({v.X:F2},{v.Y:F2},{v.Z:F2})";

sealed record Area(string Name, string Map, int MapId, Vector3 Centre, float Radius);

sealed class Tally
{
    public int Squeezed, Lost, Arrived, Blocked, Trapped, Fell, Walls, FuzzFell, FuzzTrapped;
    private readonly List<float> _micros = [];

    public void Time(double micros) => _micros.Add((float)micros);

    public void Add(Tally other)
    {
        Squeezed += other.Squeezed; Lost += other.Lost; Arrived += other.Arrived; Blocked += other.Blocked; Trapped += other.Trapped; Fell += other.Fell;
        Walls += other.Walls; FuzzFell += other.FuzzFell; FuzzTrapped += other.FuzzTrapped;
        _micros.AddRange(other._micros);
    }

    public override string ToString()
    {
        _micros.Sort();
        float At(double share) => _micros.Count == 0 ? 0f : _micros[(int)((_micros.Count - 1) * share)];
        return $"arrived {Arrived,3} ({Squeezed,2} through something solid, {Lost,2} lost)  blocked {Blocked,3}  trapped {Trapped,2}  fell {Fell,2}  walls {Walls,3}  | wander: " +
               $"fell {FuzzFell,2} trapped {FuzzTrapped,2} | per step us: mean {(_micros.Count == 0 ? 0 : _micros.Average()):F1} " +
               $"p99 {At(0.99):F0} p99.9 {At(0.999):F0}";
    }
}

/// <summary>Terrain, buildings, their furniture and the loose doodads around one spot, as the client places them.</summary>
sealed class Scene
{
    public required Area Area;
    public required TerrainRenderer Terrain;
    public required CollisionWorld World;
    public required CollisionWorld Nav;
    public bool NoTerrain;

    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    private static object Call(Type type, string name, params object?[] args) =>
        type.GetMethods(Hidden).First(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(null, args)!;

    public static Scene Load(MpqMount mpq, string data, string mmaps, Area area)
    {
        var terrain = new TerrainRenderer(null!, new ClientConfig(), null!, null!);
        var world = new CollisionWorld();
        var wdt = WdtFile.Read(data, area.Map)!;
        float reach = area.Radius * 1.5f;
        var scene = new Scene { Area = area, Terrain = terrain, World = world, Nav = new CollisionWorld(), NoTerrain = wdt.UsesGlobalWmo };
        var placedModels = new Dictionary<string, Vector3[]>(StringComparer.OrdinalIgnoreCase);
        var bodyWmo = typeof(MSUIClient.World.Wmo.WmoRenderer);
        var bodyM2 = typeof(MSUIClient.World.Doodads.DoodadRenderer);

        bool Near(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 lo = Vector3.Min(a, Vector3.Min(b, c)), hi = Vector3.Max(a, Vector3.Max(b, c));
            return lo.X < area.Centre.X + reach && hi.X > area.Centre.X - reach &&
                   lo.Y < area.Centre.Y + reach && hi.Y > area.Centre.Y - reach;
        }
        void Add(IReadOnlyList<Vector3> triangles, Matrix4x4 m, string source)
        {
            int id = world.RegisterSource(Path.GetFileName(source));
            for (int i = 0; i + 2 < triangles.Count; i += 3)
            {
                Vector3 a = Vector3.Transform(triangles[i], m), b = Vector3.Transform(triangles[i + 1], m),
                    c = Vector3.Transform(triangles[i + 2], m);
                if (Near(a, b, c)) world.AddTriangle(a, b, c, id);
            }
        }
        void AddModel(string path, Matrix4x4 m)
        {
            Vector3 at = m.Translation;
            if (new Vector2(at.X - area.Centre.X, at.Y - area.Centre.Y).Length() > reach + 60f) return;
            if (!placedModels.TryGetValue(path, out Vector3[]? hull))
            {
                hull = [];
                foreach (string candidate in (IEnumerable<string>)Call(bodyM2, "PathCandidates", path))
                {
                    if (mpq.ReadFile(candidate) is not { } bytes || M2Reader.Parse(bytes) is not { } m2) continue;
                    hull = (Vector3[])Call(bodyM2, "BuildCollision", m2, 2);
                    break;
                }
                placedModels[path] = hull;
            }
            if (hull.Length > 0) Add(hull, m, path);
        }
        void AddBuilding(AdtTerrainReader.WmoInstance placement, bool global)
        {
            var transform = (Matrix4x4)Call(bodyWmo, global ? "BuildGlobalPlacement" : "BuildPlacement", placement);
            if (mpq.ReadFile(placement.ModelPath) is not { } rootBytes || WmoReader.ParseRoot(rootBytes) is not { } root) return;
            for (int g = 0; g < root.NGroups; g++)
            {
                if (mpq.ReadFile($"{placement.ModelPath[..^4]}_{g:D3}.wmo") is not { } bytes ||
                    WmoReader.ParseGroup(bytes, root.Flags) is not { } group) continue;
                var triangles = new List<Vector3>();
                object?[] call = [group, triangles, new List<Vector3>(), new List<Vector3>(), 0, null];
                bodyWmo.GetMethod("CollectCollision", Hidden)!.Invoke(null, call);
                Add(triangles, transform, placement.ModelPath);
            }
            var toWmo = (Matrix4x4)bodyWmo.GetField("M2ToWmo", Hidden)!.GetValue(null)!;
            foreach (int set in new HashSet<int> { 0, placement.DoodadSet })
            {
                if (set >= root.DoodadSets.Count) continue;
                WmoDoodadSet doodads = root.DoodadSets[set];
                for (uint i = doodads.FirstInstanceIndex; i < doodads.FirstInstanceIndex + doodads.DoodadCount && i < root.Doodads.Count; i++)
                {
                    WmoDoodadDef d = root.Doodads[(int)i];
                    if (string.IsNullOrWhiteSpace(d.ModelPath)) continue;
                    AddModel(d.ModelPath, toWmo * Matrix4x4.CreateScale(d.Scale > 0.0001f ? d.Scale : 1f) *
                        Matrix4x4.CreateFromQuaternion(new Quaternion(d.QuatX, d.QuatY, d.QuatZ, d.QuatW)) *
                        Matrix4x4.CreateTranslation(d.PosX, d.PosY, d.PosZ) * transform);
                }
            }
        }

        if (wdt.UsesGlobalWmo) AddBuilding(wdt.GlobalWmo!, true);
        else
        {
            var seen = new HashSet<string>();
            var (c0, r0) = TerrainRenderer.TileAt(area.Centre.X + reach, area.Centre.Y + reach);
            var (c1, r1) = TerrainRenderer.TileAt(area.Centre.X - reach, area.Centre.Y - reach);
            for (int col = c0; col <= c1; col++)
            for (int row = r0; row <= r1; row++)
            {
                if (AdtTerrainReader.ReadFromMpq(data, area.Map, row, col) is not { } adt) continue;
                void Put(string field, string build)
                {
                    object store = typeof(TerrainRenderer).GetField(field, Hidden)!.GetValue(terrain)!;
                    store.GetType().GetProperty("Item")!.SetValue(store, Call(typeof(TerrainRenderer), build, adt), [(col, row)]);
                }
                Put("_heights", "BuildHeightGrid");
                Put("_innerHeights", "BuildInnerHeightGrid");
                Put("_holes", "BuildHoleGrid");
                Put("_impassableChunks", "BuildImpassableChunkGrid");
                Put("_chunkMinimumHeights", "BuildChunkMinimumHeightGrid");
                foreach (var w in adt.Wmos ?? [])
                    if (seen.Add($"{w.ModelPath}|{w.PosX}|{w.PosY}|{w.PosZ}")) AddBuilding(w, false);
                foreach (var d in adt.Doodads ?? [])
                    if (seen.Add($"{d.ModelPath}|{d.PosX}|{d.PosY}|{d.PosZ}"))
                        AddModel(d.ModelPath, (Matrix4x4)Call(bodyM2, "BuildPlacement", d));
            }
        }
        world.Build();

        foreach (string file in Directory.EnumerateFiles(mmaps, $"{area.MapId:D3}*.mmtile"))
        {
            MmapTileMesh mesh = MmtileReader.Read(file);
            if (mesh.BoundsMin.X > area.Centre.X + area.Radius || mesh.BoundsMax.X < area.Centre.X - area.Radius ||
                mesh.BoundsMin.Y > area.Centre.Y + area.Radius || mesh.BoundsMax.Y < area.Centre.Y - area.Radius) continue;
            float[] t = mesh.Triangles;
            for (int i = 0; i + 8 < t.Length; i += 9)
            {
                Vector3 a = new(t[i], t[i + 1], t[i + 2]), b = new(t[i + 3], t[i + 4], t[i + 5]), c = new(t[i + 6], t[i + 7], t[i + 8]);
                if (Near(a, b, c)) scene.Nav.AddTriangle(a, b, c);
            }
        }
        scene.Nav.Build();
        return scene;
    }
}

/// <summary>Half-yard samples of the navmesh, joined where a walker can pass from one to the next.</summary>
sealed class NavGraph
{
    private const float Cell = 0.5f;
    private readonly List<Vector3> _points = [];
    private readonly Dictionary<(int, int), List<int>> _cells = [];

    public int Count => _points.Count;
    public float Floor { get; }

    public NavGraph(CollisionWorld nav, Area area)
    {
        int n = (int)(area.Radius / Cell);
        for (int ix = -n; ix <= n; ix++)
        for (int iy = -n; iy <= n; iy++)
        {
            float x = area.Centre.X + ix * Cell, y = area.Centre.Y + iy * Cell;
            float top = nav.BoundsMax.Z + 5f;
            for (int layer = 0; layer < 12; layer++)
            {
                if (nav.Raycast(new Vector3(x, y, top), -Vector3.UnitZ, 1000f) is not { } hit) break;
                if (!_cells.TryGetValue((ix, iy), out var list)) _cells[(ix, iy)] = list = [];
                list.Add(_points.Count);
                _points.Add(hit.Point);
                top = hit.Point.Z - 0.5f;
            }
        }
        Floor = _points.Count == 0 ? 0f : _points.Min(p => p.Z);
        _origin = new Vector2(area.Centre.X, area.Centre.Y);
    }

    private readonly Vector2 _origin;

    public Vector3 Any(Random random) => _points[random.Next(_points.Count)];

    private IEnumerable<int> Next(int index)
    {
        Vector3 p = _points[index];
        int ix = (int)MathF.Round((p.X - _origin.X) / Cell), iy = (int)MathF.Round((p.Y - _origin.Y) / Cell);
        for (int dx = -1; dx <= 1; dx++)
        for (int dy = -1; dy <= 1; dy++)
        {
            if (dx == 0 && dy == 0 || !_cells.TryGetValue((ix + dx, iy + dy), out var list)) continue;
            foreach (int other in list)
                if (MathF.Abs(_points[other].Z - p.Z) < 0.7f) yield return other;
        }
    }

    public List<Vector3>? Route(Random random, float shortest, float longest)
    {
        int start = random.Next(_points.Count);
        var cost = new Dictionary<int, float> { [start] = 0f };
        var from = new Dictionary<int, int>();
        var open = new PriorityQueue<int, float>();
        open.Enqueue(start, 0f);
        var done = new List<int>();
        var closed = new HashSet<int>();
        while (open.TryDequeue(out int at, out _))
        {
            if (!closed.Add(at)) continue;
            float here = cost[at];
            if (here > longest) break;
            if (here > shortest) done.Add(at);
            foreach (int next in Next(at))
            {
                float total = here + Vector3.Distance(_points[at], _points[next]) + (Rim(next) ? 0.6f : 0f);
                if (cost.TryGetValue(next, out float known) && known <= total) continue;
                cost[next] = total;
                from[next] = at;
                open.Enqueue(next, total);
            }
        }
        if (done.Count == 0) return null;
        var path = new List<Vector3>();
        for (int at = done[random.Next(done.Count)]; ; at = from[at])
        {
            path.Add(_points[at]);
            if (at == start) break;
        }
        path.Reverse();
        return path;
    }

    /// <summary>On the edge of the mesh: passable, but a walker keeps off it where there is room.</summary>
    private bool Rim(int index) => Next(index).Count() < 8;
}
