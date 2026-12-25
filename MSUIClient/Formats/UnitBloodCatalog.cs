namespace MSUIClient.Formats;

/// <summary>
/// Which blood model a melee hit throws from a body: CreatureDisplayInfo (field 10) or
/// CreatureModelData (field 5) names a UnitBloodLevels row, that row picks a UnitBlood row per
/// violence level, and the UnitBlood row names its four spurts as SpellVisualEffectName ids.
/// </summary>
public sealed class UnitBloodCatalog
{
    private readonly Dictionary<uint, uint[]> _levels = [];
    private readonly Dictionary<uint, uint[]> _blood = [];
    private readonly Dictionary<uint, (uint Own, uint Model)> _displays = [];
    private readonly Dictionary<uint, string> _paths = [];
    private uint _firstLevel;

    /// <summary>The UnitBloodLevels row a body uses. A value that names no row falls through to the
    /// next source; the table's first row (ordinary red blood) is the last one.</summary>
    public uint LevelRow(uint own, uint model) =>
        _levels.ContainsKey(own) ? own : _levels.ContainsKey(model) ? model : _firstLevel;

    /// <summary>The SpellVisualEffectName id of a spurt; 0 when this body shows none at this level.</summary>
    public uint Effect(uint levelRow, int violence, bool front, bool large) =>
        violence is >= 0 and <= 2 && _levels.TryGetValue(levelRow, out uint[]? tiers) &&
        _blood.TryGetValue(tiers[violence], out uint[]? spurts)
            ? spurts[(front ? 0 : 2) + (large ? 1 : 0)] : 0;

    public string? Path(int displayId, int violence, bool front, bool large)
    {
        (uint own, uint model) = _displays.GetValueOrDefault((uint)Math.Max(0, displayId));
        return _paths.GetValueOrDefault(Effect(LevelRow(own, model), violence, front, large));
    }

    public static UnitBloodCatalog? Load(MpqMount mpq)
    {
        if (Table(mpq, "UnitBloodLevels", 4) is not { } levels || Table(mpq, "UnitBlood", 5) is not { } blood ||
            Table(mpq, "SpellVisualEffectName", 3) is not { } names) return null;
        var result = new UnitBloodCatalog();
        for (int row = 0; row < levels.RecordCount; row++)
        {
            uint id = levels.GetUInt(row, 0);
            if (row == 0) result._firstLevel = id;
            result._levels[id] = [levels.GetUInt(row, 1), levels.GetUInt(row, 2), levels.GetUInt(row, 3)];
        }
        var wanted = new HashSet<uint>();
        for (int row = 0; row < blood.RecordCount; row++)
        {
            uint[] spurts = [blood.GetUInt(row, 1), blood.GetUInt(row, 2), blood.GetUInt(row, 3), blood.GetUInt(row, 4)];
            result._blood[blood.GetUInt(row, 0)] = spurts;
            wanted.UnionWith(spurts);
        }
        for (int row = 0; row < names.RecordCount; row++)
            if (names.GetUInt(row, 0) is var id && id != 0 && wanted.Contains(id) &&
                SpellVisualCatalog.ModelPath(names.GetString(row, 2)) is { Length: > 0 } path)
                result._paths[id] = path;
        if (Table(mpq, "CreatureDisplayInfo", 11) is { } displays)
        {
            var modelBlood = new Dictionary<uint, uint>();
            if (Table(mpq, "CreatureModelData", 6) is { } models)
                for (int row = 0; row < models.RecordCount; row++)
                    modelBlood[models.GetUInt(row, 0)] = models.GetUInt(row, 5);
            for (int row = 0; row < displays.RecordCount; row++)
                result._displays[displays.GetUInt(row, 0)] =
                    (displays.GetUInt(row, 10), modelBlood.GetValueOrDefault(displays.GetUInt(row, 1)));
        }
        return result;
    }

    private static DbcFile? Table(MpqMount mpq, string name, int fields) =>
        mpq.ReadFile($@"DBFilesClient\{name}.dbc") is { } bytes &&
        DbcFile.Parse(bytes) is { } table && table.FieldCount >= fields ? table : null;
}
