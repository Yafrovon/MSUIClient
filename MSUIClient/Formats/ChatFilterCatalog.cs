namespace MSUIClient.Formats;

/// <summary>
/// The two chat filter lists of the installed client, in file order: words that are masked and
/// advertising that is dropped. Each row is an id and one PCRE pattern.
/// </summary>
public sealed record ChatFilterCatalog(IReadOnlyList<string> Profanity, IReadOnlyList<string> Spam)
{
    public const string ProfanityPath = @"DBFilesClient\ChatProfanity.dbc";
    public const string SpamPath = @"DBFilesClient\SpamMessages.dbc";

    /// <summary>A table this build does not have is an empty list, which filters nothing.</summary>
    public static ChatFilterCatalog Load(MpqMount mpq) =>
        new(Patterns(mpq, ProfanityPath), Patterns(mpq, SpamPath));

    private static List<string> Patterns(MpqMount mpq, string path)
    {
        var patterns = new List<string>();
        if (mpq.ReadFile(path) is not { } bytes || DbcFile.Parse(bytes) is not { FieldCount: >= 2 } table) return patterns;
        for (int row = 0; row < table.RecordCount; row++)
            if (table.GetString(row, 1) is { Length: > 0 } pattern) patterns.Add(pattern);
        return patterns;
    }
}
