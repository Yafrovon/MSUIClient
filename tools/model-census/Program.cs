// model-census: every placeable building (WMO root) and world prop (World\*.m2) of the stock game, measured, plus
// where the stock world places each one (shared_docs/VOICE_WORLD_BUILDER.md §4.5 - the evidence for the model index).
//
//   dotnet run -c Release --project tools/model-census [-- --out <dir>]
//
// Reads GameData/Data PAST patch-7.MPQ (World Content Packs), so it sees the stock world, not your edits.
// Writes MSUIClient/Data/model-index/census.json (one row per model; the Creator tagging station reads it) and prints a summary. It measures; it does not rank or tag.
using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using MSUIClient;
using MSUIClient.Formats;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string root = ClientConfig.FindRepoRoot();
string outDir = args.SkipWhile(a => a != "--out").Skip(1).FirstOrDefault() ?? Path.Combine(root, "MSUIClient", "Data", "model-index");
Directory.CreateDirectory(outDir);
const string PackArchive = "patch-7.MPQ";
const float Tile = 533.33333f;
using var mpq = new MpqMount(Path.Combine(root, "GameData", "Data"));
var maps = MapTable.Parse(mpq.ReadFile(MapTable.MpqPath) ?? throw new InvalidOperationException("Map.dbc missing"))!;
var areas = AreaTableCatalog.Parse(mpq.ReadFile(AreaTableCatalog.MpqPath) ?? throw new InvalidOperationException("AreaTable.dbc missing"))!;
var wmoAreas = WmoAreaCatalog.Parse(mpq.ReadFile(WmoAreaCatalog.MpqPath) ?? throw new InvalidOperationException("WMOAreaTable.dbc missing"))!;
if (args.Contains("--ground"))
{
    Ground.Run(mpq, maps, areas, outDir, args.SkipWhile(a => a != "--thumbs").Skip(1).FirstOrDefault(), PackArchive);
    return 0;
}

// ── 1. the catalogue (same rule as the World Builder's WbBuildCatalogue) ────────────────────────────────────────────
var models = new ConcurrentDictionary<string, Model>(StringComparer.OrdinalIgnoreCase);
foreach (var name in mpq.ListedFiles())
{
    if (name.EndsWith(".wmo", StringComparison.OrdinalIgnoreCase))
    {
        string stem = Path.GetFileNameWithoutExtension(name);
        int us = stem.LastIndexOf('_');
        if (us > 0 && stem.Length - us == 4 && stem[(us + 1)..].All(char.IsDigit)) continue;   // group file
        models[name] = new Model { Path = name, Kind = "wmo" };
    }
    else if (name.EndsWith(".m2", StringComparison.OrdinalIgnoreCase) && name.StartsWith("World\\", StringComparison.OrdinalIgnoreCase))
        models[name] = new Model { Path = name, Kind = "m2" };
}
Console.WriteLine($"catalogue: {models.Values.Count(m => m.Kind == "wmo")} WMO root(s), {models.Values.Count(m => m.Kind == "m2")} world M2(s)");

// ── 2. geometry ─────────────────────────────────────────────────────────────────────────────────────────────────────
Parallel.ForEach(models.Values, m =>
{
    try
    {
        var bytes = mpq.ReadFileExcluding(m.Path, PackArchive);
        if (bytes is null) { m.Missing = true; return; }
        if (m.Kind == "wmo")
        {
            var r = WmoReader.ParseRoot(bytes);
            if (r is null) { m.Missing = true; return; }
            m.SizeX = r.BbMaxX - r.BbMinX; m.SizeY = r.BbMaxY - r.BbMinY; m.SizeZ = r.BbMaxZ - r.BbMinZ;
            m.Reach = MathF.Max(MathF.Max(MathF.Abs(r.BbMinX), MathF.Abs(r.BbMaxX)), MathF.Max(MathF.Abs(r.BbMinY), MathF.Abs(r.BbMaxY)));
            m.Top = r.BbMaxZ;
            m.Groups = (int)r.NGroups;
            m.InteriorGroups = r.GroupInfos.Count(g => (g.Flags & 0x2000) != 0);
            m.ExteriorGroups = r.GroupInfos.Count(g => (g.Flags & 0x8) != 0);
            m.Portals = (int)r.NPortals;
            m.DoodadSets = r.DoodadSets.Select(s => s.Name).ToList();
            m.EmbeddedDoodads = r.Doodads.Count;
            m.WmoId = r.WmoId;
            // The largest room: where the tagging station stands to look at the inside (model space, feet on its floor).
            if (m.InteriorGroups > 0)
            {
                float best = 0f;
                string stem = m.Path[..^4];
                for (int g = 0; g < r.GroupInfos.Count; g++)
                {
                    if ((r.GroupInfos[g].Flags & 0x2000) == 0) continue;
                    var gb = mpq.ReadFileExcluding($"{stem}_{g:D3}.wmo", PackArchive);
                    var grp = gb is null ? null : WmoReader.ParseGroup(gb, r.Flags);
                    if (grp is null) continue;
                    float dx = grp.BbMaxX - grp.BbMinX, dy = grp.BbMaxY - grp.BbMinY, dz = grp.BbMaxZ - grp.BbMinZ;
                    m.Rooms.Add(new[] { MathF.Round(dx, 1), MathF.Round(dy, 1), MathF.Round(dz, 1) });
                    if (dx * dy <= best) continue;
                    if (Floor.Find(grp) is not { } spot) continue;
                    best = dx * dy;
                    m.Inside = new[] { MathF.Round(spot.X, 2), MathF.Round(spot.Y, 2), MathF.Round(spot.Z + 0.1f, 2) };
                }
            }
            m.AreaNames = Enumerable.Range(0, 8).Select(ns => wmoAreas.DefaultRow(r.WmoId, (uint)ns)?.Name)
                .Where(n => !string.IsNullOrEmpty(n)).Select(n => n!).Distinct().ToList();
        }
        else
        {
            var r = M2Reader.Parse(bytes);
            if (r is null || r.Vertices.Count == 0) { m.Missing = true; return; }
            float x0 = float.MaxValue, y0 = x0, z0 = x0, x1 = float.MinValue, y1 = x1, z1 = x1;
            foreach (var v in r.Vertices)
            {
                x0 = MathF.Min(x0, v.PosX); x1 = MathF.Max(x1, v.PosX);
                y0 = MathF.Min(y0, v.PosY); y1 = MathF.Max(y1, v.PosY);
                z0 = MathF.Min(z0, v.PosZ); z1 = MathF.Max(z1, v.PosZ);
            }
            m.SizeX = x1 - x0; m.SizeY = y1 - y0; m.SizeZ = z1 - z0;
            m.Reach = m.Top = new[] { x0, y0, z0, x1, y1, z1 }.Max(MathF.Abs);   // axis order not assumed for M2
            m.HasCollision = r.HasCollision;
        }
    }
    catch (Exception e) { m.Missing = true; m.Error = e.GetType().Name; }
});

// ── 3. where the stock world places each model ──────────────────────────────────────────────────────────────────────
var devMaps = new HashSet<int> { 169, 451 };
var seen = new ConcurrentDictionary<(int, string, int, int, int), byte>();
foreach (var map in maps.All)
{
    if (devMaps.Contains(map.Id)) continue;
    var wdtBytes = mpq.ReadFileExcluding($@"World\Maps\{map.Directory}\{map.Directory}.wdt", PackArchive);
    var wdt = wdtBytes is null ? null : WdtFile.Parse(wdtBytes);
    if (wdt is null || wdt.UsesGlobalWmo || wdt.TileCount == 0) continue;
    int scanned = 0;
    Parallel.ForEach(wdt.Tiles, tile =>
    {
        var bytes = mpq.ReadFileExcluding($@"World\Maps\{map.Directory}\{map.Directory}_{tile.Col}_{tile.Row}.adt", PackArchive);
        var adt = bytes is null ? null : AdtTerrainReader.Parse(bytes, tile.Row, tile.Col);
        if (adt?.Chunks is null) return;
        Interlocked.Increment(ref scanned);
        void Use(string path, float px, float py, float pz, float scale)
        {
            // MODF/MDDF repeat a placement in every tile it overlaps: count each (model, position) once per map.
            if (!seen.TryAdd((map.Id, path.ToLowerInvariant(), (int)MathF.Round(px), (int)MathF.Round(py), (int)MathF.Round(pz)), 0)) return;
            string key = path.EndsWith(".mdx", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".mdl", StringComparison.OrdinalIgnoreCase)
                ? Path.ChangeExtension(path, ".m2") : path;
            if (!models.TryGetValue(key, out var m)) return;
            int cx = Math.Clamp((int)((px / Tile - tile.Col) * 16f), 0, 15), cy = Math.Clamp((int)((pz / Tile - tile.Row) * 16f), 0, 15);
            uint area = adt.Chunks[cy * 16 + cx]?.AreaId ?? 0;
            uint zoneId = areas.ParentZoneId(area) is var z and > 0 ? z : area;
            string zone = areas.ZoneName(zoneId), sub = area != zoneId ? areas.AreaName(area) : "";
            lock (m)
            {
                m.Placements++;
                m.Zones[zone] = m.Zones.GetValueOrDefault(zone) + 1;
                if (sub.Length > 0) m.Subzones[sub] = m.Subzones.GetValueOrDefault(sub) + 1;
                m.ScaleMin = MathF.Min(m.ScaleMin, scale); m.ScaleMax = MathF.Max(m.ScaleMax, scale);
            }
        }
        foreach (var w in adt.Wmos ?? []) Use(w.ModelPath, w.PosX, w.PosY, w.PosZ, 1f);
        foreach (var d in adt.Doodads ?? []) Use(d.ModelPath, d.PosX, d.PosY, d.PosZ, d.Scale);
    });
    if (scanned > 0) Console.WriteLine($"map {map.Id} {map.Name}: {scanned} tile(s)");
}

// ── 4. write + summarise ────────────────────────────────────────────────────────────────────────────────────────────
var all = models.Values.OrderBy(m => m.Path, StringComparer.OrdinalIgnoreCase).ToList();
File.WriteAllText(Path.Combine(outDir, "census.json"), JsonSerializer.Serialize(all.Select(m => new
{
    path = m.Path, kind = m.Kind, missing = m.Missing, error = m.Error,
    size = new[] { MathF.Round(m.SizeX, 1), MathF.Round(m.SizeY, 1), MathF.Round(m.SizeZ, 1) },
    reach = MathF.Round(m.Reach, 1), top = MathF.Round(m.Top, 1),
    groups = m.Groups, interiorGroups = m.InteriorGroups, exteriorGroups = m.ExteriorGroups, portals = m.Portals,
    inside = m.Inside, rooms = m.Rooms.Count > 0 ? m.Rooms : null,
    doodadSets = m.DoodadSets, embeddedDoodads = m.EmbeddedDoodads, wmoId = m.WmoId, areaNames = m.AreaNames,
    collision = m.HasCollision, placements = m.Placements,
    scale = m.Placements > 0 && m.Kind == "m2" ? new[] { m.ScaleMin, m.ScaleMax } : null,
    zones = m.Zones.OrderByDescending(z => z.Value).Take(6).ToDictionary(z => z.Key, z => z.Value),
    subzones = m.Subzones.OrderByDescending(z => z.Value).Take(6).ToDictionary(z => z.Key, z => z.Value),
})));

void Section(string t) => Console.WriteLine($"\n== {t} ==");
string Bucket(float a) => a < 3 ? "<3" : a < 8 ? "3-8" : a < 15 ? "8-15" : a < 30 ? "15-30" : a < 60 ? "30-60" : a < 150 ? "60-150" : ">=150";
string[] bucketOrder = ["<3", "3-8", "8-15", "15-30", "30-60", "60-150", ">=150"];
foreach (string kind in new[] { "wmo", "m2" })
{
    var set = all.Where(m => m.Kind == kind && !m.Missing).ToList();
    Section($"{kind}: {set.Count} readable of {all.Count(m => m.Kind == kind)}");
    Console.WriteLine($"placed on a terrain map at least once: {set.Count(m => m.Placements > 0)}; never placed: {set.Count(m => m.Placements == 0)}; total placements {set.Sum(m => m.Placements)}");
    if (kind == "wmo")
    {
        Console.WriteLine($"has interior groups: {set.Count(m => m.InteriorGroups > 0)}; exterior only: {set.Count(m => m.InteriorGroups == 0)}; interior only: {set.Count(m => m.ExteriorGroups == 0 && m.InteriorGroups > 0)}");
        Console.WriteLine($"has portals: {set.Count(m => m.Portals > 0)}; more than one doodad set: {set.Count(m => m.DoodadSets.Count > 1)}; has a WMOAreaTable name: {set.Count(m => m.AreaNames.Count > 0)}");
        Console.WriteLine("longest horizontal side (yd), all | placed: " + string.Join("  ", bucketOrder.Select(b =>
            $"{b}: {set.Count(m => Bucket(MathF.Max(m.SizeX, m.SizeY)) == b)}|{set.Count(m => m.Placements > 0 && Bucket(MathF.Max(m.SizeX, m.SizeY)) == b)}")));
        var setNames = set.SelectMany(m => m.DoodadSets).GroupBy(n => n, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).Take(30);
        Console.WriteLine("doodad set names: " + string.Join(", ", setNames.Select(g => $"{g.Key} {g.Count()}")));
    }
    else
    {
        Console.WriteLine($"has collision: {set.Count(m => m.HasCollision)}");
        Console.WriteLine("longest side (yd), all | placed: " + string.Join("  ", bucketOrder.Select(b =>
            $"{b}: {set.Count(m => Bucket(MathF.Max(m.SizeX, MathF.Max(m.SizeY, m.SizeZ))) == b)}|{set.Count(m => m.Placements > 0 && Bucket(MathF.Max(m.SizeX, MathF.Max(m.SizeY, m.SizeZ))) == b)}")));
    }
    foreach (int depth in new[] { 2, 3, 4 })
    {
        var byPrefix = set.GroupBy(m => string.Join('\\', m.Path.Split('\\').Take(depth)), StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count()).ToList();
        Console.WriteLine($"-- path prefix depth {depth}: {byPrefix.Count} distinct; top (models/placed/placements):");
        foreach (var g in byPrefix.Take(depth == 2 ? 20 : 40))
            Console.WriteLine($"   {g.Key,-70} {g.Count(),5} {g.Count(m => m.Placements > 0),5} {g.Sum(m => m.Placements),7}");
    }
    // The vocabulary the file names already carry: split stems on case, digits and underscores.
    var tokens = set.SelectMany(m => Regex.Matches(Path.GetFileNameWithoutExtension(m.Path), "[A-Z]?[a-z]{2,}|[A-Z]{2,}(?![a-z])")
            .Select(t => t.Value.ToLowerInvariant()).Distinct())
        .GroupBy(t => t).OrderByDescending(g => g.Count()).ToList();
    Console.WriteLine($"-- file-name words: {tokens.Count} distinct; top 120: " + string.Join(", ", tokens.Take(120).Select(g => $"{g.Key} {g.Count()}")));
    Console.WriteLine("-- most placed: ");
    foreach (var m in set.OrderByDescending(m => m.Placements).Take(25))
        Console.WriteLine($"   {m.Placements,6}  {m.SizeX:F0}x{m.SizeY:F0}x{m.SizeZ:F0}  {m.Path}  [{string.Join(", ", m.Zones.OrderByDescending(z => z.Value).Take(3).Select(z => z.Key))}]");
    var zoneSpread = set.Where(m => m.Placements > 0).Select(m => m.Zones.Count).ToList();
    if (zoneSpread.Count > 0)
        Console.WriteLine($"-- zone spread of placed models: one zone only {zoneSpread.Count(c => c == 1)}, 2-3 zones {zoneSpread.Count(c => c is 2 or 3)}, 4-9 zones {zoneSpread.Count(c => c is >= 4 and <= 9)}, 10+ zones {zoneSpread.Count(c => c >= 10)}");
}
Console.WriteLine($"\nunreadable: {all.Count(m => m.Missing)} ({string.Join(", ", all.Where(m => m.Error is not null).GroupBy(m => m.Error).Select(g => $"{g.Key} {g.Count()}"))})");
Console.WriteLine($"wrote {Path.Combine(outDir, "census.json")}");
return 0;

/// <summary>A standing spot inside a WMO group: over an upward-facing triangle with at least 3 yd of headroom,
/// as close to the middle of the room as a 9x9 grid of candidates allows.</summary>
static class Floor
{
    public static System.Numerics.Vector3? Find(WmoGroupData g)
    {
        var v = g.Vertices;
        var tris = new List<(System.Numerics.Vector3 A, System.Numerics.Vector3 B, System.Numerics.Vector3 C, float Nz)>();
        var nrm = g.Normals;
        for (int i = 0; i + 2 < g.Indices.Count; i += 3)
        {
            if (g.Indices[i] >= v.Count || g.Indices[i + 1] >= v.Count || g.Indices[i + 2] >= v.Count) continue;
            // The authored vertex normals say which way a face looks (a floor up, a ceiling down), whatever the winding.
            float nz = nrm.Count == v.Count ? (nrm[g.Indices[i]].z + nrm[g.Indices[i + 1]].z + nrm[g.Indices[i + 2]].z) / 3f : 1f;
            tris.Add((new(v[g.Indices[i]].x, v[g.Indices[i]].y, v[g.Indices[i]].z),
                      new(v[g.Indices[i + 1]].x, v[g.Indices[i + 1]].y, v[g.Indices[i + 1]].z),
                      new(v[g.Indices[i + 2]].x, v[g.Indices[i + 2]].y, v[g.Indices[i + 2]].z), nz));
        }
        float cx = (g.BbMinX + g.BbMaxX) / 2f, cy = (g.BbMinY + g.BbMaxY) / 2f;
        (float Score, System.Numerics.Vector3 At)? best = null;
        for (int ix = 0; ix < 9; ix++)
        for (int iy = 0; iy < 9; iy++)
        {
            float x = g.BbMinX + (g.BbMaxX - g.BbMinX) * (ix + 0.5f) / 9f, y = g.BbMinY + (g.BbMaxY - g.BbMinY) * (iy + 0.5f) / 9f;
            var hits = new List<(float Z, float Nz)>();
            foreach (var (a, b, c, nz) in tris)
            {
                float d = (b.Y - c.Y) * (a.X - c.X) + (c.X - b.X) * (a.Y - c.Y);
                if (MathF.Abs(d) < 1e-6f) continue;
                float w0 = ((b.Y - c.Y) * (x - c.X) + (c.X - b.X) * (y - c.Y)) / d, w1 = ((c.Y - a.Y) * (x - c.X) + (a.X - c.X) * (y - c.Y)) / d;
                float w2 = 1f - w0 - w1;
                if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                hits.Add((w0 * a.Z + w1 * b.Z + w2 * c.Z, nz));
            }
            hits.Sort((p, q) => p.Z.CompareTo(q.Z));
            for (int h = 0; h < hits.Count; h++)
            {
                if (hits[h].Nz < 0.7f) continue;
                // A room: the next surface overhead is at least 3 yd up and is NOT another floor seen from below
                // (that is the sealed space under a raised floor). Nothing overhead = a roof top or an open yard.
                if (h + 1 >= hits.Count || hits[h + 1].Nz > 0.3f) continue;
                float above = hits[h + 1].Z - hits[h].Z;
                if (above < 3f) continue;
                float off = MathF.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                float score = MathF.Min(above, 8f) - off * 0.5f;
                if (best is null || score > best.Value.Score) best = (score, new System.Numerics.Vector3(x, y, hits[h].Z));
                break;                                                              // the lowest usable floor of this column
            }
        }
        return best?.At;
    }
}

sealed class Model
{
    public string Path = "", Kind = "";
    public bool Missing, HasCollision;
    public string? Error;
    public float SizeX, SizeY, SizeZ, Reach, Top, ScaleMin = float.MaxValue, ScaleMax = float.MinValue;
    public int Groups, InteriorGroups, ExteriorGroups, Portals, EmbeddedDoodads, Placements;
    public uint WmoId;
    public List<string> DoodadSets = new(), AreaNames = new();
    public float[]? Inside;
    public List<float[]> Rooms = new();
    public Dictionary<string, int> Zones = new(), Subzones = new();
}
