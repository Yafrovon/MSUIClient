using MSUIClient.Net;

namespace MSUIClient.Engine.UI;

public enum ChannelAdminCommand
{
    Password,
    SetOwner,
    Owner,
    Moderator,
    Unmoderator,
    Mute,
    Unmute,
    Invite,
    Kick,
    Ban,
    Unban,
    Announcements,
    Moderate,
}

public readonly record struct ChannelAdminRoute(
    ChannelAdminCommand Command,
    string Channel,
    string Value);

/// <summary>Build-5875 channel slots, slash grammar, and GlobalStrings notice composition.</summary>
public static class ChatChannelLaw
{
    public const int MaximumChannels = 10;

    public static int NumberOf(IReadOnlyList<string?> joined, string name)
    {
        for (int i = 0; i < joined.Count; i++)
            if (joined[i]?.Equals(name, StringComparison.OrdinalIgnoreCase) == true) return i + 1;
        return 0;
    }

    public static string? NameOf(IReadOnlyList<string?> joined, int number) =>
        number > 0 && number <= joined.Count ? joined[number - 1] : null;

    /// <summary>What a player types for a channel: its number, its full name, or the name without
    /// the zone ("General" for "General - Elwynn Forest"). Null when he is in no such channel.</summary>
    public static string? Find(IReadOnlyList<string?> joined, string selector)
    {
        if (int.TryParse(selector, out int number)) return NameOf(joined, number);
        if (NumberOf(joined, selector) is > 0 and int named) return NameOf(joined, named);
        return selector.Length == 0 ? null : joined.FirstOrDefault(name => name is not null &&
            ChatFrameLaw.StripChannelZone(name).Equals(selector, StringComparison.OrdinalIgnoreCase));
    }

    public static string DisplayName(IReadOnlyList<string?> joined, string channel)
    {
        int number = NumberOf(joined, channel);
        return number == 0 ? channel : $"{number}. {channel}";
    }

    public static bool TryResolveSend(IReadOnlyList<string?> joined, string command,
        string arguments, out string channel, out string message)
    {
        channel = "";
        message = "";
        string token = command.TrimStart('/').ToLowerInvariant();
        if (int.TryParse(token, out int number))
        {
            channel = NameOf(joined, number) ?? "";
            message = arguments;
            return channel.Length > 0;
        }
        if (token is not ("c" or "csay")) return false;
        int split = arguments.IndexOf(' ');
        string selector = split < 0 ? arguments : arguments[..split];
        message = split < 0 ? "" : arguments[(split + 1)..].TrimStart();
        channel = Find(joined, selector) ?? "";
        return channel.Length > 0;
    }

    /// <summary>
    /// Resolves the vanilla channel-administration slash family. A recognized verb returns
    /// true even when its operands are incomplete; the empty channel marks a silent no-op so
    /// a malformed administration command can never fall through as ordinary chat text.
    /// </summary>
    public static bool TryResolveAdmin(IReadOnlyList<string?> joined, string command,
        string arguments, out ChannelAdminRoute route)
    {
        string verb = command.ToLowerInvariant();
        string[] words = arguments.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        string channel = words.Length > 0 ? ResolveSelector(joined, words[0]) : "";
        string value = words.Length > 1 ? words[1].Trim() : "";

        ChannelAdminCommand? kind = verb switch
        {
            "/password" or "/pass" or "/chatpassword" or "/chatpass" or "/cpass" =>
                ChannelAdminCommand.Password,
            "/setowner" => ChannelAdminCommand.SetOwner,
            "/owner" or "/chatowner" => value.Length > 0
                ? ChannelAdminCommand.SetOwner : ChannelAdminCommand.Owner,
            "/moderator" or "/mod" => ChannelAdminCommand.Moderator,
            "/unmoderator" or "/unmod" => ChannelAdminCommand.Unmoderator,
            "/mute" or "/squelch" or "/unvoice" => ChannelAdminCommand.Mute,
            "/unmute" or "/unsquelch" or "/voice" => ChannelAdminCommand.Unmute,
            "/cinvite" or "/chatinvite" => ChannelAdminCommand.Invite,
            "/ckick" => ChannelAdminCommand.Kick,
            "/ban" => ChannelAdminCommand.Ban,
            "/unban" => ChannelAdminCommand.Unban,
            "/announcements" or "/announce" or "/ann" => ChannelAdminCommand.Announcements,
            "/moderate" => ChannelAdminCommand.Moderate,
            _ => null,
        };
        if (kind is null)
        {
            route = default;
            return false;
        }

        bool requiresValue = kind is ChannelAdminCommand.SetOwner or
            ChannelAdminCommand.Moderator or ChannelAdminCommand.Unmoderator or
            ChannelAdminCommand.Mute or ChannelAdminCommand.Unmute or
            ChannelAdminCommand.Invite or ChannelAdminCommand.Kick or
            ChannelAdminCommand.Ban or ChannelAdminCommand.Unban;
        if (channel.Length == 0 || (requiresValue && value.Length == 0)) channel = "";
        route = new(kind.Value, channel, value);
        return true;
    }

    private static string ResolveSelector(IReadOnlyList<string?> joined, string selector)
    {
        if (Find(joined, selector) is { } found) return found;
        return int.TryParse(selector, out _) ? "" : selector;
    }

    public static string FormatMember(string displayChannel, string player, bool joined) =>
        $"[{ChatFrameLaw.StripChannelZone(displayChannel)}] [{player}] " +
        (joined ? "joined channel." : "left channel.");

    /// <summary>The list as the 1.12 client writes it: every member by name, '*' for the owner,
    /// '@' for a moderator, '#' for one without voice in a moderated channel, cut into lines of at
    /// most 256 characters.</summary>
    public static List<string> FormatList(string displayChannel, byte channelFlags,
        IReadOnlyList<(string Name, byte Flags)> members)
    {
        const int lineChars = 256;
        string line = $"[{displayChannel}] ";
        var lines = new List<string>();
        bool first = true;
        foreach ((string name, byte flags) in members)
        {
            string mark = (flags & 0x1) != 0 ? "*" : (flags & 0x2) != 0 ? "@"
                : (channelFlags & 0x2) != 0 && (flags & 0x4) == 0 ? "#" : "";
            string entry = mark + name;
            if (!first && line.Length + 2 + entry.Length > lineChars)
            {
                lines.Add(line);
                line = "";
                first = true;
            }
            line += first ? entry : ", " + entry;
            first = false;
        }
        lines.Add(line);
        return lines;
    }

    /// <summary>The player's own channels, for /chatlist without a name.</summary>
    public static string FormatOwn(IReadOnlyList<string?> joined) => string.Join(' ',
        joined.Select((name, index) => name is null ? "" : $"[{index + 1}. {name}]")
            .Where(part => part.Length > 0));

    /// <summary>The GlobalStrings keys a MODE_CHANGE prints: moderator and voice, on and off.</summary>
    public static IEnumerable<(string Key, string Fallback)> ModeChangeLines(byte oldFlags, byte newFlags)
    {
        int changed = oldFlags ^ newFlags;
        if ((changed & 0x2) != 0)
            yield return (newFlags & 0x2) != 0
                ? ("CHAT_SET_MODERATOR_NOTICE", "[%s] Moderation privileges given to %s.")
                : ("CHAT_UNSET_MODERATOR_NOTICE", "[%s] %s no longer has moderator privileges.");
        if ((changed & 0x4) != 0)
            yield return (newFlags & 0x4) != 0
                ? ("CHAT_SET_VOICE_NOTICE", "[%s] Channel voice privileges given to %s.")
                : ("CHAT_UNSET_VOICE_NOTICE", "[%s] %s no longer has channel voice.");
    }

    public static string? FormatNotice(byte notice, string channel, string a = "", string b = "")
        => notice switch
        {
            ChannelNotice.YouJoined => $"Joined Channel: [{channel}]",
            ChannelNotice.YouLeft => $"Left Channel: [{channel}]",
            ChannelNotice.WrongPassword => $"Wrong password for {channel}.",
            ChannelNotice.NotMember => $"Not on channel {channel}.",
            ChannelNotice.NotModerator => $"Not a moderator of {channel}.",
            ChannelNotice.PasswordChanged => $"[{channel}] Password changed by {a}.",
            ChannelNotice.OwnerChanged => $"[{channel}] Owner changed to {a}.",
            ChannelNotice.PlayerNotFound => $"[{channel}] Player {a} is not on channel.",
            ChannelNotice.NotOwner => $"[{channel}] You are not the channel owner.",
            ChannelNotice.ChannelOwner => $"[{channel}] Channel owner is {a}.",
            ChannelNotice.ModeChange => null,
            ChannelNotice.AnnouncementsOn => $"[{channel}] Channel announcements enabled by {a}.",
            ChannelNotice.AnnouncementsOff => $"[{channel}] Channel announcements disabled by {a}.",
            ChannelNotice.ModerationOn => $"[{channel}] Channel moderation enabled by {a}.",
            ChannelNotice.ModerationOff => $"[{channel}] Channel moderation disabled by {a}.",
            ChannelNotice.Muted => $"[{channel}] You do not have permission to speak.",
            ChannelNotice.PlayerKicked => $"[{channel}] Player {a} kicked by {b}.",
            ChannelNotice.Banned => $"[{channel}] You are banned from that channel.",
            ChannelNotice.PlayerBanned => $"[{channel}] Player {a} banned by {b}.",
            ChannelNotice.PlayerUnbanned => $"[{channel}] Player {a} unbanned by {b}.",
            ChannelNotice.PlayerNotBanned => $"[{channel}] Player {a} is not banned.",
            ChannelNotice.PlayerAlreadyMember => $"[{channel}] Player {a} is already on the channel.",
            ChannelNotice.Invite => $"{a} has invited you to join the channel '{channel}'.",
            ChannelNotice.InviteWrongFaction => $"Target is in the wrong alliance for {channel}.",
            ChannelNotice.WrongFaction => $"Wrong alliance for {channel}.",
            ChannelNotice.InvalidName => "Invalid channel name",
            ChannelNotice.NotModerated => $"{channel} is not moderated",
            ChannelNotice.PlayerInvited => $"[{channel}] You invited {a} to join the channel",
            ChannelNotice.PlayerInviteBanned => $"[{channel}] {a} has been banned.",
            ChannelNotice.Throttled => $"[{channel}] The number of messages that can be sent to " +
                "this channel is limited, please wait to send another message.",
            _ => null,
        };
}
