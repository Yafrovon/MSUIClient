// Ground census: every terrain texture (tileset BLP) the stock world paints with, where and how much.
//
//   dotnet run -c Release --project tools/model-census -- --ground [--thumbs <dir>]
//
// Writes MSUIClient/Data/model-index/ground.json (one row per texture, sorted by path). With --thumbs it also writes
// one <index>.bmp per texture (the texture itself, for the vision pass). It measures; it does not tag.
using System.Collections.Concurrent;
using System.Text.Json;
using MSUIClient;
using MSUIClient.Formats;

internal static class Ground
{
    private sealed class Use
    {
        public string Path = "";
        public int Chunks, BaseChunks;
        public readonly Dictionary<string, int> Zones = new();
        public readonly Dictionary<string, int> Maps = new();
    }

    public static void Run(MpqMount mpq, MapTable maps, AreaTableCatalog areas, string outDir, string? thumbs, string packArchive)
    {
        var uses = new ConcurrentDictionary<string, Use>(StringComparer.OrdinalIgnoreCase);
        var devMaps = new HashSet<int> { 169, 451 };
        foreach (var map in maps.All)
        {
            if (devMaps.Contains(map.Id)) continue;
            var wdtBytes = mpq.ReadFileExcluding($@"World\Maps\{map.Directory}\{map.Directory}.wdt", packArchive);
            var wdt = wdtBytes is null ? null : WdtFile.Parse(wdtBytes);
            if (wdt is null || wdt.UsesGlobalWmo || wdt.TileCount == 0) continue;
            Parallel.ForEach(wdt.Tiles, tile =>
            {
                var bytes = mpq.ReadFileExcluding($@"World\Maps\{map.Directory}\{map.Directory}_{tile.Col}_{tile.Row}.adt", packArchive);
                var adt = bytes is null ? null : AdtTerrainReader.Parse(bytes, tile.Row, tile.Col);
                if (adt?.Chunks is null) return;
                foreach (var chunk in adt.Chunks)
                {
                    if (chunk?.Layers is null) continue;
                    uint zoneId = areas.ParentZoneId(chunk.AreaId) is var z and > 0 ? z : chunk.AreaId;
                    string zone = areas.ZoneName(zoneId);
                    for (int li = 0; li < chunk.Layers.Length; li++)
                    {
                        int ti = chunk.Layers[li].TextureIndex;
                        if (ti < 0 || ti >= adt.Textures.Count) continue;
                        var u = uses.GetOrAdd(adt.Textures[ti], p => new Use { Path = p });
                        lock (u)
                        {
                            u.Chunks++;
                            if (li == 0) u.BaseChunks++;
                            u.Zones[zone] = u.Zones.GetValueOrDefault(zone) + 1;
                            u.Maps[map.Name] = u.Maps.GetValueOrDefault(map.Name) + 1;
                        }
                    }
                }
            });
        }

        var all = uses.Values.OrderBy(u => u.Path, StringComparer.OrdinalIgnoreCase).ToList();
        if (thumbs is not null) Directory.CreateDirectory(thumbs);
        var rows = new List<object>();
        for (int i = 0; i < all.Count; i++)
        {
            var u = all[i];
            int w = 0, h = 0;
            int[]? colour = null;
            bool missing = true;
            try
            {
                if (mpq.ReadFileExcluding(u.Path, packArchive) is { } blp)
                {
                    byte[] bgra = BlpDecoder.GetPixels(blp, 0, out w, out h);
                    long b = 0, g = 0, r = 0;
                    for (int p = 0; p < w * h; p++) { b += bgra[p * 4]; g += bgra[p * 4 + 1]; r += bgra[p * 4 + 2]; }
                    colour = [(int)(r / (w * h)), (int)(g / (w * h)), (int)(b / (w * h))];
                    missing = false;
                    if (thumbs is not null) WriteBmp(Path.Combine(thumbs, $"{i:D4}.bmp"), bgra, w, h);
                }
            }
            catch (Exception ex) { Console.WriteLine($"unreadable {u.Path}: {ex.Message}"); }
            rows.Add(new
            {
                path = u.Path, missing, pixels = new[] { w, h }, averageColour = colour,
                chunks = u.Chunks, baseChunks = u.BaseChunks,
                zones = u.Zones.OrderByDescending(z => z.Value).Take(6).ToDictionary(z => z.Key, z => z.Value),
                maps = u.Maps.OrderByDescending(z => z.Value).Take(4).ToDictionary(z => z.Key, z => z.Value),
            });
        }
        File.WriteAllText(Path.Combine(outDir, "ground.json"), JsonSerializer.Serialize(rows));
        Console.WriteLine($"{all.Count} ground texture(s), {all.Count(u => u.Chunks >= 100)} used on 100+ chunks -> {Path.Combine(outDir, "ground.json")}");
        foreach (var g in all.GroupBy(u => string.Join('\\', u.Path.Split('\\').Take(2)), StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).Take(40))
            Console.WriteLine($"  {g.Key}: {g.Count()} texture(s), {g.Sum(u => u.Chunks)} chunk layer(s)");
    }

    private static void WriteBmp(string path, byte[] bgra, int w, int h)
    {
        using var f = new BinaryWriter(File.Create(path));
        int size = w * h * 3 + ((4 - w * 3 % 4) % 4) * h;
        f.Write((byte)'B'); f.Write((byte)'M'); f.Write(54 + size); f.Write(0); f.Write(54);
        f.Write(40); f.Write(w); f.Write(-h); f.Write((short)1); f.Write((short)24); f.Write(0); f.Write(size); f.Write(2835); f.Write(2835); f.Write(0); f.Write(0);
        int pad = (4 - w * 3 % 4) % 4;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++) { int p = (y * w + x) * 4; f.Write(bgra[p]); f.Write(bgra[p + 1]); f.Write(bgra[p + 2]); }
            for (int k = 0; k < pad; k++) f.Write((byte)0);
        }
    }
}
