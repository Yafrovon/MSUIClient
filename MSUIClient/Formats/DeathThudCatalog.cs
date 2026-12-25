namespace MSUIClient.Formats;

/// <summary>
/// The body-fall chain: a display's size class (its own, else its model's) and the ground's sound
/// class name one land and one water kit in DeathThudLookups.dbc; the model also names the
/// CameraShakes row its fall causes.
/// </summary>
public sealed class DeathThudCatalog
{
    public const string LookupPath = @"DBFilesClient\DeathThudLookups.dbc";
    /// <summary>A body with more water than this over its feet sinks without a sound.</summary>
    public const float SilentDepth = 2f;
    private const int SizeClasses = 5;

    private readonly Dictionary<(int Size, uint Terrain), (uint Land, uint Water)> _kits = [];
    private readonly Dictionary<uint, (int Size, uint Shake)> _displays = [];

    public int Count => _kits.Count;

    /// <summary>The CameraShakes.dbc row of a display's fall; 0 for most bodies.</summary>
    public uint ShakeFor(uint displayId) => _displays.GetValueOrDefault(displayId).Shake;

    public bool TrySizeClass(uint displayId, out int size) =>
        (size = _displays.TryGetValue(displayId, out var row) ? row.Size : -1) is >= 0 and < SizeClasses;

    /// <summary>The kit for a fall, or 0. <paramref name="depth"/> is the water over the feet;
    /// zero or less is dry ground.</summary>
    public uint Kit(uint displayId, uint terrainSound, float depth)
    {
        if (depth > SilentDepth || !TrySizeClass(displayId, out int size) ||
            !_kits.TryGetValue((size, terrainSound), out var kits)) return 0;
        return depth > 0f ? kits.Water : kits.Land;
    }

    public static DeathThudCatalog? Load(MpqMount mpq)
    {
        DbcFile? lookup = Parse(mpq, LookupPath);
        DbcFile? displays = Parse(mpq, CreatureDisplayInfoTable.MpqPath);
        DbcFile? models = Parse(mpq, CreatureModelDataTable.MpqPath);
        if (lookup is null || displays is null || models is null ||
            lookup.FieldCount < 5 || displays.FieldCount < 10 || models.FieldCount < 13) return null;

        var result = new DeathThudCatalog();
        for (int row = 0; row < lookup.RecordCount; row++)
            result._kits[(lookup.GetInt(row, 1), lookup.GetUInt(row, 2))] =
                (lookup.GetUInt(row, 3), lookup.GetUInt(row, 4));

        var modelRows = new Dictionary<uint, (int Size, uint Shake)>();
        for (int row = 0; row < models.RecordCount; row++)
            modelRows[models.GetUInt(row, 0)] = (models.GetInt(row, 3), models.GetUInt(row, 12));
        for (int row = 0; row < displays.RecordCount; row++)
        {
            (int Size, uint Shake) model = modelRows.TryGetValue(displays.GetUInt(row, 1), out var found)
                ? found : (-1, 0);
            int own = displays.GetInt(row, 9);
            result._displays[displays.GetUInt(row, 0)] = (own >= 0 ? own : model.Size, model.Shake);
        }
        return result;
    }

    private static DbcFile? Parse(MpqMount mpq, string path) =>
        mpq.ReadFile(path) is { } bytes ? DbcFile.Parse(bytes) : null;
}
