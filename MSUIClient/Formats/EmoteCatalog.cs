namespace MSUIClient.Formats;

public readonly record struct EmoteInfo(uint AnimationId, uint EventSoundId, uint Flags = 0,
    uint SpecProc = 0);

/// <summary>Emotes.dbc id -> AnimationData one-shot, EventSoundID kit and flags, and the emote each
/// numbered text emote (EmotesText.dbc) stands for.</summary>
public sealed class EmoteCatalog
{
    public const string MpqPath = @"DBFilesClient\Emotes.dbc";
    public const string TextMpqPath = @"DBFilesClient\EmotesText.dbc";
    private readonly Dictionary<uint, EmoteInfo> _rows = [];
    private readonly Dictionary<uint, uint> _textEmotes = [];

    public bool TryGet(uint id, out EmoteInfo info) => _rows.TryGetValue(id, out info);

    /// <summary>The emote a text emote (/wave, /dance) performs. A text with no animation has none.</summary>
    public bool TryGetTextEmote(uint textId, out EmoteInfo info)
    {
        info = default;
        return _textEmotes.TryGetValue(textId, out uint id) && id != 0 && TryGet(id, out info);
    }

    public static EmoteCatalog? Load(MpqMount mpq)
    {
        byte[]? bytes = mpq.ReadFile(MpqPath);
        DbcFile? dbc = bytes is null ? null : DbcFile.Parse(bytes);
        if (dbc is null || dbc.FieldCount < 7) return null;
        var result = new EmoteCatalog();
        for (int row = 0; row < dbc.RecordCount; row++)
        {
            uint id = dbc.GetUInt(row, 0);
            if (id != 0)
                result._rows[id] = new(dbc.GetUInt(row, 2), dbc.GetUInt(row, 6), dbc.GetUInt(row, 3),
                    dbc.GetUInt(row, 4));
        }
        if (mpq.ReadFile(TextMpqPath) is { } textBytes && DbcFile.Parse(textBytes) is { FieldCount: >= 3 } text)
            for (int row = 0; row < text.RecordCount; row++)
                result._textEmotes[text.GetUInt(row, 0)] = text.GetUInt(row, 2);
        Console.WriteLine($"[dbc] Emotes: {result._rows.Count} row(s)");
        return result;
    }
}
