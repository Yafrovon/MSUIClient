using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;

namespace MSUIClient;

/// <summary>What a character keeps of his chat between sessions (<see cref="ChatCharacterSettings"/>)
/// and the verbs that change it.</summary>
public sealed partial class GameLoop
{
    private readonly ChannelSlotBook _channelSlots = new();
    /// <summary>Channels joined with a password this session; settings.json is plain text.</summary>
    private readonly HashSet<string> _unsavedChannels = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The character whose filters, colours and size are in use; 0 = not loaded yet.</summary>
    private ulong _chatLookGuid;

    private static readonly int[] ChatFontSizes =
        ChatTabMenuUiLaw.FontSizes.Select(row => row.FontPt).Where(size => size > 0).ToArray();

    /// <summary>The logged-in character's record; null offline, where nothing is kept.</summary>
    private ChatCharacterSettings? OwnChatSettings(bool create)
    {
        if (SettingsFile is not { } file || _net?.PlayerGuid is not (> 0 and ulong guid)) return null;
        string key = ChatCharacterSettings.Key(guid);
        if (file.ChatByCharacter.TryGetValue(key, out ChatCharacterSettings? own) || !create) return own;
        return file.ChatByCharacter[key] = new ChatCharacterSettings();
    }

    private void SaveChatSettings(Action<ChatCharacterSettings> change)
    {
        if (OwnChatSettings(create: true) is not { } own) return;
        change(own);
        SettingsFile?.Save();
    }

    /// <summary>Loads the character's look the first time his chat is drawn.</summary>
    private void EnsureChatLook()
    {
        if (_net?.PlayerGuid is not (> 0 and ulong guid) || guid == _chatLookGuid) return;
        _chatLookGuid = guid;
        ChatCharacterSettings own = OwnChatSettings(create: false) ?? new ChatCharacterSettings();
        _chatFontSizePt = own.RestoreLook(
            _chatVisibilityOverrides, _chatColorOverrides, ChatWindowBook.Slots, ChatFontSizes);
        LoadChatWindows(own.Windows);
    }

    private void SaveChatLook() => SaveChatSettings(own =>
    {
        own.CaptureLook(_chatVisibilityOverrides, _chatColorOverrides, _chatFontSizePt);
        own.Windows = _chatWindows.Save();
    });

    // ── Channels ────────────────────────────────────────────────────────────────────────────

    /// <summary>A name the player typed that stands for a zone channel ("General"): it is his again,
    /// under its own number and composed for this zone. False for a custom channel.</summary>
    private bool TryJoinZoneChannel(string typed)
    {
        LoadChatChannelCatalog();
        if (_chatChannelCatalog is null ||
            ZoneChannelLaw.RowFor(_chatChannelCatalog, typed) is not { } row) return false;
        SaveChatSettings(own =>
        {
            own.LeftZoneRows.Remove(row.Id);
            if (!row.IsInitial && !own.JoinedZoneRows.Contains(row.Id)) own.JoinedZoneRows.Add(row.Id);
        });
        WalkZoneChannels();
        return true;
    }

    /// <summary>/leave: a zone channel stays left at the next border and at the next login. True when
    /// nothing is left to send, because the channel was only holding its number.</summary>
    private bool RememberLeftChannel(string selector, string name)
    {
        LoadChatChannelCatalog();
        uint rowId = _channelSlots.RowOf(name);
        bool suspended = false;
        if (rowId == 0 && _chatChannelCatalog is not null &&
            ZoneChannelLaw.RowFor(_chatChannelCatalog, selector) is { } row && _channelSlots.HasRow(row.Id))
        {
            rowId = row.Id;
            suspended = _channelSlots.DropRow(rowId) is null;
        }
        if (rowId != 0)
            SaveChatSettings(own =>
            {
                own.JoinedZoneRows.Remove(rowId);
                if (!own.LeftZoneRows.Contains(rowId)) own.LeftZoneRows.Add(rowId);
            });
        return suspended;
    }

    /// <summary>YOU_JOINED and YOU_LEFT decide what is a custom channel of ours.</summary>
    private void SaveCustomChannel(string name, bool joined)
    {
        ChatCharacterSettings? own = OwnChatSettings(create: false);
        bool saved = own?.CustomChannels.Contains(name, StringComparer.OrdinalIgnoreCase) == true;
        if (joined == saved || joined && _unsavedChannels.Contains(name)) return;
        SaveChatSettings(settings =>
        {
            if (joined) settings.CustomChannels.Add(name);
            else settings.CustomChannels.RemoveAll(kept => kept.Equals(name, StringComparison.OrdinalIgnoreCase));
        });
    }

    /// <summary>Custom channels come after the first zone walk, so General keeps number 1.</summary>
    private void RestoreCustomChannels()
    {
        if (_channelSlots.CustomRestored) return;
        _channelSlots.CustomRestored = true;
        foreach (string name in OwnChatSettings(create: false)?.CustomChannels ?? [])
            _net?.JoinChannel(name);
    }
}
