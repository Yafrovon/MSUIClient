using System.Numerics;

namespace MSUIClient.Engine.UI;

/// <summary>One open chat window: its name, where it stands and which channels it listens to.</summary>
public sealed class ChatWindow(int slot)
{
    public int Slot { get; } = slot;
    /// <summary>Empty means the shipped name of the slot.</summary>
    public string Name { get; set; } = "";
    public bool Docked { get; set; } = true;
    /// <summary>Top left of the message area while undocked, in interface units.</summary>
    public Vector2 Position { get; set; }
    /// <summary>False: every channel but the ones in <see cref="Channels"/>, so a channel joined
    /// later shows up too. True: only those.</summary>
    public bool ListedChannelsOnly { get; set; }
    /// <summary>Channel names without their zone.</summary>
    public HashSet<string> Channels { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool ShowsChannel(string channel) => channel.Length == 0 ||
        ListedChannelsOnly == Channels.Contains(ChatFrameLaw.StripChannelZone(channel));

    /// <summary>Whether the menu's row for all channels is ticked.</summary>
    public bool ChannelsTicked(bool typeShown) => typeShown && (!ListedChannelsOnly || Channels.Count > 0);

    /// <summary>The row for all channels was clicked; returns whether channel chat is shown now.</summary>
    public bool ToggleAllChannels(bool typeShown)
    {
        bool ticked = ChannelsTicked(typeShown);
        if (ticked && !ListedChannelsOnly) return false;
        Channels.Clear();
        ListedChannelsOnly = ticked;
        return true;
    }

    /// <summary>One channel's row was clicked. Ticking the first one shows that one alone.</summary>
    public void ToggleChannel(string channel, bool typeShown)
    {
        string name = ChatFrameLaw.StripChannelZone(channel);
        if (!ChannelsTicked(typeShown))
        {
            Channels.Clear();
            ListedChannelsOnly = true;
        }
        if (!Channels.Remove(name)) Channels.Add(name);
    }
}

/// <summary>
/// The open chat windows. 1.12 has seven of them: slot 0 is General and can be neither closed nor
/// undocked, slot 1 starts as the Combat Log, the rest are the player's own.
/// </summary>
public sealed class ChatWindowBook
{
    public const int Slots = 7, MostLetters = 31;
    public const string NamePopupType = "NAME_CHAT";
    public static readonly StaticPopupCoordinatorLaw.Definition NamePopup = new(NamePopupType,
        WhileDead: true, HideOnEscape: true, HasAccept: true, HasOnShow: true, HasOnHide: true,
        HasEditBox: true, MaxLetters: MostLetters, HasEditBoxEnter: true);

    private readonly ChatWindow?[] _slots = new ChatWindow?[Slots];
    private readonly List<ChatWindow> _open = [];

    public ChatWindowBook() => Load(null);

    /// <summary>Every open window; the docked ones among them stand in tab order.</summary>
    public IReadOnlyList<ChatWindow> Open => _open;
    public bool Full => _open.Count == Slots;
    public ChatWindow? Get(int slot) => slot is >= 0 and < Slots ? _slots[slot] : null;

    /// <summary>Opens a window at the end of the dock. The Combat Log's slot is taken last.</summary>
    public ChatWindow? Create(string name)
    {
        int slot = Array.IndexOf(_slots, null, 2);
        if (slot < 0) slot = Array.IndexOf(_slots, null);
        if (slot < 0) return null;
        ChatWindow window = Add(slot);
        window.Name = CleanName(name);
        window.ListedChannelsOnly = true;
        return window;
    }

    public bool Close(int slot)
    {
        if (slot == 0 || Get(slot) is not { } window) return false;
        _open.Remove(window);
        _slots[slot] = null;
        return true;
    }

    public bool Undock(int slot, Vector2 position)
    {
        if (slot == 0 || Get(slot) is not { Docked: true } window) return false;
        window.Docked = false;
        window.Position = position;
        return true;
    }

    /// <summary>Docks a window behind another one's tab, or last.</summary>
    public bool Dock(int slot, int behind = -1)
    {
        if (Get(slot) is not { Docked: false } window) return false;
        _open.Remove(window);
        int at = Get(behind) is { Docked: true } left ? _open.IndexOf(left) + 1 : _open.Count;
        _open.Insert(at, window);
        window.Docked = true;
        return true;
    }

    public static string CleanName(string name)
    {
        name = name.Trim();
        if (name.Length > MostLetters) name = name[..MostLetters].TrimEnd();
        return name.Length > 0 && char.IsHighSurrogate(name[^1]) ? name[..^1] : name;
    }

    /// <summary>What the settings file keeps; null while the windows are the two shipped ones.</summary>
    public List<ChatWindowSettings>? Save()
    {
        if (_open is [{ Slot: 0 } first, { Slot: 1 } second] && Shipped(first) && Shipped(second)) return null;
        return _open.Select(window => new ChatWindowSettings
        {
            Slot = window.Slot, Name = window.Name, Docked = window.Docked,
            X = window.Position.X, Y = window.Position.Y,
            ListedChannelsOnly = window.ListedChannelsOnly, Channels = [.. window.Channels],
        }).ToList();
    }

    private static bool Shipped(ChatWindow window) => window.Docked && window.Name.Length == 0 &&
        !window.ListedChannelsOnly && window.Channels.Count == 0;

    public void Load(IReadOnlyList<ChatWindowSettings>? saved)
    {
        _open.Clear();
        Array.Clear(_slots);
        Add(0);
        if (saved is null) { Add(1); return; }
        foreach (ChatWindowSettings kept in saved)
        {
            if (kept is null || kept.Slot is < 0 or >= Slots || kept.Slot != 0 && _slots[kept.Slot] is not null) continue;
            ChatWindow window = _slots[kept.Slot] ?? Add(kept.Slot);
            window.Name = CleanName(kept.Name ?? "");
            window.Docked = kept.Docked || kept.Slot == 0;
            window.Position = float.IsFinite(kept.X) && float.IsFinite(kept.Y) ? new(kept.X, kept.Y) : default;
            window.ListedChannelsOnly = kept.ListedChannelsOnly;
            window.Channels.Clear();
            window.Channels.UnionWith((kept.Channels ?? []).Where(name => !string.IsNullOrEmpty(name)));
        }
    }

    private ChatWindow Add(int slot)
    {
        var window = new ChatWindow(slot);
        _slots[slot] = window;
        _open.Add(window);
        return window;
    }

    /// <summary>What a new window listens to: the groups SAY, YELL, GUILD, WHISPER, PARTY and CHANNEL.</summary>
    public static bool NewWindowShows(ChatFrameLaw.MsgType type) => type is
        ChatFrameLaw.MsgType.Say or ChatFrameLaw.MsgType.Emote or ChatFrameLaw.MsgType.TextEmote or
        ChatFrameLaw.MsgType.Yell or ChatFrameLaw.MsgType.Guild or ChatFrameLaw.MsgType.Officer or
        ChatFrameLaw.MsgType.Whisper or ChatFrameLaw.MsgType.WhisperInform or
        ChatFrameLaw.MsgType.Party or ChatFrameLaw.MsgType.Raid or ChatFrameLaw.MsgType.RaidLeader or
        ChatFrameLaw.MsgType.RaidWarning or ChatFrameLaw.MsgType.Battleground or
        ChatFrameLaw.MsgType.BattlegroundLeader or ChatFrameLaw.MsgType.Channel or
        ChatFrameLaw.MsgType.ChannelJoin or ChatFrameLaw.MsgType.ChannelLeave or
        ChatFrameLaw.MsgType.ChannelNotice or ChatFrameLaw.MsgType.ChannelNoticeUser;

    /// <summary>The width between a docked tab's caps: its own, or an equal share once the tabs
    /// together are wider than the frame.</summary>
    public static float TabMiddle(float natural, float total, int docked) =>
        total <= ChatFrameLaw.FrameWidth || docked == 0 ? natural
            : MathF.Max(0, ChatFrameLaw.FrameWidth / docked - ChatFrameLaw.TabCap * 2);

    /// <summary>The start of a name that fits a narrowed tab.</summary>
    public static string FitLabel(string label, float width, Func<string, float> measure)
    {
        if (measure(label) <= width) return label;
        for (int length = label.Length - 1; length > 0; length--)
            if (!char.IsHighSurrogate(label[length - 1]) && measure(label[..length] + "..") is var fits && fits <= width)
                return label[..length] + "..";
        return "";
    }
}
