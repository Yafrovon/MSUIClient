namespace MSUIClient.Formats;

/// <summary>
/// VocalUISounds.dbc: (line, race, sex) to the SoundEntries kit of a spoken refusal. The two
/// "annoyed" columns are not read: none of their ids exists in this build's SoundEntries.dbc.
/// </summary>
public sealed class VocalUiSoundCatalog
{
    public const string MpqPath = @"DBFilesClient\VocalUISounds.dbc";
    private readonly Dictionary<(uint Line, uint Race, int Sex), uint> _kits = [];

    public int Rows { get; private set; }

    public bool TryGet(uint line, uint race, int sex, out uint kit) =>
        _kits.TryGetValue((line, race, sex), out kit);

    public static VocalUiSoundCatalog? Load(MpqMount mpq)
    {
        DbcFile? dbc = mpq.ReadFile(MpqPath) is { } bytes ? DbcFile.Parse(bytes) : null;
        if (dbc is null || dbc.FieldCount < 5) return null;
        var rows = new (uint, uint, uint, uint)[dbc.RecordCount];
        for (int row = 0; row < rows.Length; row++)
            rows[row] = (dbc.GetUInt(row, 1), dbc.GetUInt(row, 2),
                dbc.GetUInt(row, 3), dbc.GetUInt(row, 4));
        return FromRows(rows);
    }

    /// <summary>Rows in file order; on a duplicate the first one wins, as in 1.12.</summary>
    public static VocalUiSoundCatalog FromRows(
        params (uint Line, uint Race, uint MaleKit, uint FemaleKit)[] rows)
    {
        var result = new VocalUiSoundCatalog { Rows = rows.Length };
        foreach (var row in rows)
        {
            Add(row.Line, row.Race, 0, row.MaleKit);
            Add(row.Line, row.Race, 1, row.FemaleKit);
        }
        return result;

        void Add(uint line, uint race, int sex, uint kit)
        {
            if (kit is not (0 or uint.MaxValue)) result._kits.TryAdd((line, race, sex), kit);
        }
    }
}
