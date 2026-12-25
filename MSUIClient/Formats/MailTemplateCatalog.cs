namespace MSUIClient.Formats;

/// <summary>Build-5875 MailTemplate.dbc: the letters that quests and events send.</summary>
public sealed class MailTemplateCatalog
{
    public const string MpqPath = @"DBFilesClient\MailTemplate.dbc";
    private readonly Dictionary<uint, string> _bodies = [];

    public string Body(uint id) => _bodies.GetValueOrDefault(id, "");

    public static MailTemplateCatalog? Load(MpqMount mpq) =>
        mpq.ReadFile(MpqPath) is { } bytes ? Parse(bytes) : null;

    public static MailTemplateCatalog? Parse(byte[] bytes)
    {
        DbcFile? dbc = DbcFile.Parse(bytes);
        if (dbc is null || dbc.FieldCount != 10 || dbc.RecordSize != 40) return null;
        var result = new MailTemplateCatalog();
        for (int row = 0; row < dbc.RecordCount; row++)
            result._bodies[dbc.GetUInt(row, 0)] = dbc.GetString(row, 1);
        return result;
    }
}
