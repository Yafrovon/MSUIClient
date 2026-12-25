using System.Globalization;
using System.Text;

namespace MSUIClient.Engine.UI;

/// <summary>
/// The loot and money lines of the chat window: which GlobalStrings template a packet picks and
/// how it is filled. The text itself always comes from the player's own archives.
/// </summary>
public static class LootChatLaw
{
    /// <summary>
    /// SMSG_ITEM_PUSH_RESULT's line. Ours: created, then handed over by an NPC, then looted.
    /// Another member's: created or looted, and nothing for what an NPC handed them.
    /// </summary>
    public static string? ItemPushKey(bool self, bool received, bool created, bool showInChat,
        uint count)
    {
        if (!showInChat || !self && received && !created) return null;
        string key = self
            ? created ? "LOOT_ITEM_CREATED_SELF" : received ? "LOOT_ITEM_PUSHED_SELF" : "LOOT_ITEM_SELF"
            : created ? "CREATED_ITEM" : "LOOT_ITEM";
        return unchecked((int)count) > 1 ? key + "_MULTIPLE" : key;
    }

    /// <summary>"4 Gold, 25 Silver, 3 Copper", leaving out what is zero; empty for nothing.</summary>
    public static string Coins(uint copper, string gold, string silver, string copperName)
    {
        var parts = new List<string>(3);
        if (copper / 10_000 is > 0 and var g) parts.Add($"{g} {gold}");
        if (copper / 100 % 100 is > 0 and var s) parts.Add($"{s} {silver}");
        if (copper % 100 is > 0 and var c) parts.Add($"{c} {copperName}");
        return string.Join(", ", parts);
    }

    /// <summary>
    /// C format words as GlobalStrings uses them: %s, %d, %% and the ordered %1$s form that some
    /// translations need. A word with no argument is left as it is.
    /// </summary>
    public static string Fill(string format, params object[] args)
    {
        var text = new StringBuilder(format.Length + 32);
        int next = 0;
        for (int i = 0; i < format.Length; i++)
        {
            if (format[i] != '%' || i + 1 >= format.Length) { text.Append(format[i]); continue; }
            if (format[i + 1] == '%') { text.Append('%'); i++; continue; }
            int at = i + 1, order = 0;
            while (at < format.Length && char.IsAsciiDigit(format[at]))
                order = order * 10 + format[at++] - '0';
            bool ordered = order > 0 && at < format.Length && format[at] == '$';
            if (ordered) at++;
            else at = i + 1;
            int index = ordered ? order - 1 : next;
            if (at >= format.Length || format[at] is not ('s' or 'd') || index >= args.Length)
            {
                text.Append('%');
                continue;
            }
            text.Append(Convert.ToString(args[index], CultureInfo.InvariantCulture));
            if (!ordered) next++;
            i = at;
        }
        return text.ToString();
    }
}
