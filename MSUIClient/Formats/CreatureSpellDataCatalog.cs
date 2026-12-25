namespace MSUIClient.Formats;

/// <summary>Build-5875 CreatureSpellData.dbc: up to four abilities of a tameable creature.</summary>
public sealed class CreatureSpellDataCatalog
{
    public const string MpqPath = @"DBFilesClient\CreatureSpellData.dbc";
    // The row pairs each spell with an availability word; Beast Lore names those at 100 or more.
    private const uint AlwaysAvailable = 100;
    private readonly Dictionary<uint, uint[]> _rows = [];

    public IReadOnlyList<uint> Available(uint id) => _rows.TryGetValue(id, out uint[]? spells) ? spells : [];

    public static CreatureSpellDataCatalog? Load(MpqMount mpq)
    {
        if (mpq.ReadFile(MpqPath) is not { } bytes || DbcFile.Parse(bytes) is not { FieldCount: >= 9 } dbc)
            return null;
        var result = new CreatureSpellDataCatalog();
        for (int row = 0; row < dbc.RecordCount; row++)
            result._rows[dbc.GetUInt(row, 0)] = [.. Enumerable.Range(0, 4)
                .Where(slot => dbc.GetUInt(row, 1 + slot) != 0 && dbc.GetUInt(row, 5 + slot) >= AlwaysAvailable)
                .Select(slot => dbc.GetUInt(row, 1 + slot))];
        return result;
    }
}
