using MSUIClient.Engine.UI;

namespace MSUIClient.Engine;

/// <summary>
/// What one character keeps of his chat: the tab filters, colours and size of the tab menu, his own
/// channels, and the zone channels he left or asked for. It sits beside GameSettings in
/// settings.json, so loading a graphics preset never changes it.
/// </summary>
public sealed class ChatCharacterSettings
{
    /// <summary>The open chat windows, docked ones in tab order; null for the two shipped ones.
    /// Their message types are in <see cref="TabHidden"/> and <see cref="TabShown"/>, by slot.</summary>
    public List<ChatWindowSettings>? Windows { get; set; }
    public const int DefaultFontSize = 14;

    /// <summary>Per tab, the message types that differ from the tab's default. Differences rather
    /// than a full list, so a type a later build adds still starts in its own default tab.</summary>
    public Dictionary<int, List<int>> TabHidden { get; set; } = new();
    public Dictionary<int, List<int>> TabShown { get; set; } = new();
    /// <summary>Message type to ImGui ABGR colour.</summary>
    public Dictionary<int, uint> Colors { get; set; } = new();
    public int FontSize { get; set; } = DefaultFontSize;
    /// <summary>Channels to join again at login, in number order. One joined with a password is
    /// not kept, because the file is plain text.</summary>
    public List<string> CustomChannels { get; set; } = new();
    /// <summary>ChatChannels.dbc rows the player left: the zone walk skips them.</summary>
    public List<uint> LeftZoneRows { get; set; } = new();
    /// <summary>Rows that are not joined by default and that the player asked for.</summary>
    public List<uint> JoinedZoneRows { get; set; } = new();

    public static string Key(ulong playerGuid) => playerGuid.ToString("X16");

    public void CaptureLook(IReadOnlyDictionary<int, HashSet<ChatFrameLaw.MsgType>> tabs,
        IReadOnlyDictionary<ChatFrameLaw.MsgType, uint> colors, int fontSize)
    {
        TabHidden = tabs.ToDictionary(tab => tab.Key,
            tab => DefaultTypes(tab.Key, shown: true).Where(type => !tab.Value.Contains(type))
                .Select(type => (int)type).ToList());
        TabShown = tabs.ToDictionary(tab => tab.Key,
            tab => DefaultTypes(tab.Key, shown: false).Where(tab.Value.Contains)
                .Select(type => (int)type).ToList());
        Colors = colors.ToDictionary(color => (int)color.Key, color => color.Value);
        FontSize = fontSize;
    }

    public int RestoreLook(Dictionary<int, HashSet<ChatFrameLaw.MsgType>> tabs,
        Dictionary<ChatFrameLaw.MsgType, uint> colors, int tabCount, IReadOnlyList<int> fontSizes)
    {
        tabs.Clear();
        colors.Clear();
        for (int tab = 0; tab < tabCount; tab++)
        {
            List<int> hidden = TabHidden?.GetValueOrDefault(tab) ?? [];
            List<int> shown = TabShown?.GetValueOrDefault(tab) ?? [];
            if (hidden.Count + shown.Count == 0) continue;
            HashSet<ChatFrameLaw.MsgType> types = DefaultTypes(tab, shown: true).ToHashSet();
            types.ExceptWith(hidden.Select(type => (ChatFrameLaw.MsgType)type));
            types.UnionWith(shown.Select(type => (ChatFrameLaw.MsgType)type));
            tabs[tab] = types;
        }
        foreach ((int type, uint color) in Colors ?? [])
            colors[(ChatFrameLaw.MsgType)type] = color | 0xFF000000u;
        return fontSizes.Contains(FontSize) ? FontSize : DefaultFontSize;
    }

    /// <summary>The types a tab shows, or does not show, before the player touches it.</summary>
    private static IEnumerable<ChatFrameLaw.MsgType> DefaultTypes(int tab, bool shown) =>
        Enum.GetValues<ChatFrameLaw.MsgType>()
            .Where(type => ChatFrameLaw.VisibleInTab(type, tab) == shown);
}

/// <summary>One chat window in settings.json (<see cref="ChatWindow"/>).</summary>
public sealed class ChatWindowSettings
{
    public int Slot { get; set; }
    public string Name { get; set; } = "";
    public bool Docked { get; set; } = true;
    public float X { get; set; }
    public float Y { get; set; }
    public bool ListedChannelsOnly { get; set; }
    public List<string> Channels { get; set; } = new();
}
