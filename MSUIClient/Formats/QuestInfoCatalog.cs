namespace MSUIClient.Formats;

/// <summary>QuestInfo.dbc: the kind of a quest (Elite, Dungeon, Raid, PvP and so on).</summary>
public sealed class QuestInfoCatalog
{
    public const string MpqPath = @"DBFilesClient\QuestInfo.dbc";
    private readonly Dictionary<uint, string> _names = [];

    public static QuestInfoCatalog? Parse(byte[] data)
    {
        DbcFile? dbc = DbcFile.Parse(data);
        if (dbc is null || dbc.FieldCount < 2) return null;
        var result = new QuestInfoCatalog();
        for (int row = 0; row < dbc.RecordCount; row++)
        {
            uint id = dbc.GetUInt(row, 0);
            string name = dbc.GetString(row, 1);
            if (id != 0 && name.Length != 0) result._names[id] = name;
        }
        return result;
    }

    public string Name(uint id) => _names.GetValueOrDefault(id, "");
}
