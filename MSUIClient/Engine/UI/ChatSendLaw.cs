using System.Text;
using MsgType = MSUIClient.Engine.UI.ChatFrameLaw.MsgType;

namespace MSUIClient.Engine.UI;

/// <summary>
/// What the 1.12 client does to a line between the Enter key and CMSG_MESSAGECHAT: refuse a
/// channel the player is not in, pick the leader's own type, fill %t, and slur a drunk's words.
/// </summary>
public static class ChatSendLaw
{
    public readonly record struct Sender(bool InGroup, bool InRaid, bool Leader, bool Assistant, bool Dead);

    /// <summary>The GlobalStrings key of the refusal, or null when the line may go out.</summary>
    public static string? Refusal(MsgType type, in Sender sender) => type switch
    {
        MsgType.Say or MsgType.Yell or MsgType.Emote => sender.Dead ? "ERR_CHAT_WHILE_DEAD" : null,
        MsgType.Party => sender.InGroup ? null : "ERR_NOT_IN_GROUP",
        MsgType.Raid or MsgType.Battleground => sender.InRaid ? null : "ERR_NOT_IN_RAID",
        MsgType.RaidWarning => !sender.InRaid ? "ERR_NOT_IN_RAID"
            : sender.Leader || sender.Assistant ? null : "ERR_NOT_LEADER",
        _ => null,
    };

    /// <summary>ERR_CHAT_WHILE_DEAD is a red screen error; the group refusals are chat lines.</summary>
    public static bool RefusalIsScreenError(string key) => key == "ERR_CHAT_WHILE_DEAD";

    /// <summary>The raid leader's lines go out under their own type, which the server requires and
    /// every client colours apart.</summary>
    public static MsgType OutgoingType(MsgType type, in Sender sender) => type switch
    {
        MsgType.Raid when sender.InRaid && sender.Leader => MsgType.RaidLeader,
        MsgType.Battleground when sender.InRaid && sender.Leader => MsgType.BattlegroundLeader,
        _ => type,
    };

    /// <summary>%t and %n (either case) become the target's name; any other percent stays.</summary>
    public static string ExpandTokens(string text, string? targetName, string noTarget)
    {
        if (!text.Contains('%')) return text;
        string name = string.IsNullOrEmpty(targetName) ? noTarget : targetName;
        var result = new StringBuilder(text.Length + name.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '%' && i + 1 < text.Length && text[i + 1] is 't' or 'T' or 'n' or 'N')
            {
                result.Append(name);
                i++;
            }
            else result.Append(text[i]);
        }
        return result.ToString();
    }

    public static float DrunkStrength(byte drunk) => Math.Min(drunk, (byte)100) * .01f;

    /// <summary>
    /// A drunk's words. An s that opens a word gains an h unless a space or another s follows, an s
    /// that closes one before a space gains an h, each on its own draw against the strength; last, a
    /// draw against a quarter of it wraps the line in SLURRED_SPEECH. A |c...|r run is left alone.
    /// </summary>
    public static string Slur(string text, float strength, Func<float> draw, string slurredSpeech)
    {
        if (strength <= 0f || text.Length == 0) return text;
        var result = new StringBuilder(text.Length + 8);
        bool wordStart = true;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '|' && i + 1 < text.Length && text[i + 1] == 'c' &&
                text.IndexOf("|r", i, StringComparison.Ordinal) is var close and > 0)
            {
                result.Append(text, i, close + 2 - i);
                i = close + 1;
                wordStart = false;
                continue;
            }
            result.Append(c);
            if (c == ' ') { wordStart = true; continue; }
            if (c is 's' or 'S')
            {
                char next = i + 1 < text.Length ? text[i + 1] : '\0';
                if (wordStart)
                {
                    // "sit" must not turn into profanity: the stock masker tests exactly this word.
                    if (next is not (' ' or 's' or 'S') && !MakesProfanity(text, i + 1) &&
                        draw() < strength)
                        result.Append('h');
                }
                else if (next == ' ' && draw() < strength) result.Append('h');
            }
            wordStart = false;
        }
        string line = result.ToString();
        return draw() < strength * .25f
            ? slurredSpeech.Replace("%s", line, StringComparison.Ordinal) : line;
    }

    private static bool MakesProfanity(string text, int rest) =>
        string.Compare(text, rest, "it", 0, 2, StringComparison.OrdinalIgnoreCase) == 0;
}

/// <summary>
/// AFK and DND. The verbs answer with a system line and send the default text when none was typed;
/// playing on ends AFK. The server TOGGLES on an empty body, so an empty body may only be sent
/// while the flag is really set.
/// </summary>
public static class ChatAwayLaw
{
    public const uint AfkFlag = 0x2;
    public const uint DndFlag = 0x4;

    /// <summary>One send: the body, and the GlobalStrings line to print (null = none).</summary>
    public readonly record struct Outcome(string Body, string? LineKey);

    public static Outcome Afk(bool isAfk, string text, string defaultText) =>
        isAfk
            ? text.Length == 0 ? new("", "CLEARED_AFK") : new(text, null)
            : new(text.Length == 0 ? defaultText : text, "MARKED_AFK_MESSAGE");

    public static Outcome Dnd(bool isDnd, string text, string defaultText) =>
        isDnd && text.Length == 0
            ? new("", "CLEARED_DND")
            : new(text.Length == 0 ? defaultText : text, "MARKED_DND");

    /// <summary>Any chat but /afk itself, and any movement key, ends a standing AFK. In combat the
    /// server ignores the packet, so nothing is sent then.</summary>
    public static bool ClearsAfk(bool isAfk, bool inCombat, bool acted) => isAfk && acted && !inCombat;
}

/// <summary>The AFK/DND flags as the player last left them: a verb counts at once, and the server's
/// flags take over as soon as they change or the grace runs out.</summary>
public sealed class ChatAwayState
{
    public const double GraceSeconds = 5;
    private uint _seenFlags;
    private uint _expected;
    private double _until;

    public void Observe(uint playerFlags, double now)
    {
        uint flags = playerFlags & (ChatAwayLaw.AfkFlag | ChatAwayLaw.DndFlag);
        if (flags != _seenFlags) { _seenFlags = flags; _until = 0; }
        if (now >= _until) _expected = _seenFlags;
    }

    public bool IsAfk => (_expected & ChatAwayLaw.AfkFlag) != 0;
    public bool IsDnd => (_expected & ChatAwayLaw.DndFlag) != 0;

    public void ExpectAfk(bool on, double now) =>
        Expect(on ? ChatAwayLaw.AfkFlag : _expected & ~ChatAwayLaw.AfkFlag, now);

    public void ExpectDnd(bool on, double now) =>
        Expect(on ? ChatAwayLaw.DndFlag : _expected & ~ChatAwayLaw.DndFlag, now);

    private void Expect(uint flags, double now) { _expected = flags; _until = now + GraceSeconds; }
}
