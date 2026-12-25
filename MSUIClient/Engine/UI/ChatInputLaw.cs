using MsgType = MSUIClient.Engine.UI.ChatFrameLaw.MsgType;

namespace MSUIClient.Engine.UI;

/// <summary>
/// What a typed chat line is: the one alias table for the plain chat types, the types a new line
/// starts in (ChatTypeInfo's sticky column), and the text a sent line leaves in the history.
/// </summary>
public static class ChatInputLaw
{
    public const int HistoryLines = 32;
    public const int MaxLineChars = 255;

    /// <summary>A Shift-click on something linkable must not close the line it links into.</summary>
    public static bool KeepsLineOpen(bool shift, bool leftClick) => shift && leftClick;

    /// <summary>The GlobalStrings SLASH_* aliases of the chat types that carry only a message.
    /// Whisper and channels take a name first and are parsed by their own rules.</summary>
    public static MsgType? SendType(string command) => command.ToLowerInvariant() switch
    {
        "/s" or "/say" => MsgType.Say,
        "/y" or "/yell" or "/sh" or "/shout" => MsgType.Yell,
        "/g" or "/gc" or "/gu" or "/guild" => MsgType.Guild,
        "/o" or "/officer" or "/osay" => MsgType.Officer,
        "/p" or "/party" => MsgType.Party,
        "/raid" or "/ra" or "/rsay" => MsgType.Raid,
        "/rw" or "/raidwarning" => MsgType.RaidWarning,
        "/e" or "/em" or "/emote" or "/me" => MsgType.Emote,
        "/afk" or "/away" => MsgType.Afk,
        "/dnd" or "/busy" => MsgType.Dnd,
        "/bg" or "/battleground" => MsgType.Battleground,
        _ => null,
    };

    public static bool IsWhisperCommand(string command) => command.ToLowerInvariant() is
        "/w" or "/whisper" or "/t" or "/tell" or "/send";

    /// <summary>ChatTypeInfo[...].sticky == 1 in the shipped ChatFrame.lua.</summary>
    public static bool IsSticky(MsgType type) => type is
        MsgType.Say or MsgType.Party or MsgType.Raid or MsgType.Guild or MsgType.Battleground;

    public static MsgType AfterSend(MsgType sticky, MsgType sent) => IsSticky(sent) ? sent : sticky;

    /// <summary>ChatFrame_OpenChat: the sticky type, or Say once its group is gone.</summary>
    public static MsgType OnOpen(MsgType sticky, bool inGroup, bool inRaid, bool inGuild) =>
        sticky switch
        {
            MsgType.Party when !inGroup => MsgType.Say,
            MsgType.Raid or MsgType.Battleground when !inRaid => MsgType.Say,
            MsgType.Guild when !inGuild => MsgType.Say,
            _ => sticky,
        };

    /// <summary>A leading '.' or '!' that starts a word is a server command. The server reads it
    /// under every chat type, so the client must neither refuse nor rewrite such a line.</summary>
    public static bool IsServerCommand(string text) =>
        text.Length > 1 && text[0] is '.' or '!' && char.IsLetter(text[1]);

    /// <summary>The recalled form names its type, so it is not sent under a later sticky type.</summary>
    public static string HistoryText(string line, MsgType baseType)
    {
        string text = line.Trim();
        if (text.Length == 0 || text[0] == '/' || IsServerCommand(text)) return text;
        string prefix = baseType switch
        {
            MsgType.Party => "/p ",
            MsgType.Raid => "/raid ",
            MsgType.Guild => "/g ",
            MsgType.Battleground => "/bg ",
            _ => "/s ",
        };
        text = prefix + text;
        return text.Length <= MaxLineChars ? text : text[..MaxLineChars];
    }
}

/// <summary>The edit box's 32 recalled lines (ChatFrame.xml historyLines, Alt-Up / Alt-Down).</summary>
public sealed class ChatInputHistory
{
    private readonly List<string> _lines = [];
    private int _cursor;

    public int Count => _lines.Count;

    public void Add(string line)
    {
        if (line.Length > 0)
        {
            if (_lines.Count == ChatInputLaw.HistoryLines) _lines.RemoveAt(0);
            _lines.Add(line);
        }
        Rewind();
    }

    /// <summary>The next Alt-Up starts at the newest line again.</summary>
    public void Rewind() => _cursor = _lines.Count;

    public string? Older()
    {
        if (_lines.Count == 0) return null;
        _cursor = Math.Max(0, _cursor - 1);
        return _lines[_cursor];
    }

    /// <summary>Past the newest line the box is empty again.</summary>
    public string? Newer()
    {
        if (_lines.Count == 0) return null;
        _cursor = Math.Min(_lines.Count, _cursor + 1);
        return _cursor == _lines.Count ? "" : _lines[_cursor];
    }
}

/// <summary>
/// Chat lines whose names are still being asked for, in one arrival-order list shared by chat,
/// channel notices, rolls and emotes. A line is held until it can be written with its names, and a
/// batch is released forwards.
/// </summary>
public sealed class PendingChatLines
{
    /// <summary>After this long the line is written with what is known, so text is never lost.</summary>
    public const double HoldSeconds = 10;

    private readonly List<(Func<bool, bool> TryPost, double Until)> _lines = [];

    public int Count => _lines.Count;
    public void Clear() => _lines.Clear();

    /// <param name="tryPost">Writes the line and answers true, or answers false while a name is
    /// missing. Its argument is true when it must write now, whatever is missing.</param>
    public void PostOrHold(Func<bool, bool> tryPost, double now)
    {
        if (!tryPost(false)) _lines.Add((tryPost, now + HoldSeconds));
    }

    public void Flush(double now)
    {
        for (int i = 0; i < _lines.Count;)
        {
            (Func<bool, bool> tryPost, double until) = _lines[i];
            if (tryPost(now >= until)) _lines.RemoveAt(i);
            else i++;
        }
    }
}
