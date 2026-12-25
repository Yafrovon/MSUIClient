using System.Text.RegularExpressions;

namespace MSUIClient.Engine.UI;

/// <summary>
/// The chat lines of a group loot roll. With 1.12's "Detailed Loot Information" off, the single
/// votes and rolls are silent and the winner's line carries the winning roll instead.
/// </summary>
public static partial class LootRollChatLaw
{
    public enum Event { Need, Greed, Pass, Dice, Won, AllPassed }

    public static bool Shows(Event what, bool detailed) => detailed || what is Event.Won or Event.AllPassed;

    /// <summary>The GlobalStrings key; <paramref name="need"/> tells a need roll from a greed roll.</summary>
    public static string Key(Event what, bool detailed, bool self, bool need) => what switch
    {
        Event.Need => self ? "LOOT_ROLL_NEED_SELF" : "LOOT_ROLL_NEED",
        Event.Greed => self ? "LOOT_ROLL_GREED_SELF" : "LOOT_ROLL_GREED",
        Event.Pass => self ? "LOOT_ROLL_PASSED_SELF" : "LOOT_ROLL_PASSED",
        Event.Dice => need ? "LOOT_ROLL_ROLLED_NEED" : "LOOT_ROLL_ROLLED_GREED",
        Event.AllPassed => "LOOT_ROLL_ALL_PASSED",
        _ => (self ? "LOOT_ROLL_YOU_WON" : "LOOT_ROLL_WON") +
             (detailed ? "" : need ? "_NO_SPAM_NEED" : "_NO_SPAM_GREED"),
    };

    /// <summary>Our wording for a build without the string, with one word for the item.</summary>
    public static string Fallback(Event what, bool detailed, bool self, bool need) => what switch
    {
        Event.Need => self ? "Need: %s" : "%s chose Need: %s",
        Event.Greed => self ? "Greed: %s" : "%s chose Greed: %s",
        Event.Pass => self ? "Passed: %s" : "%s passed: %s",
        Event.Dice => (need ? "Need" : "Greed") + " %d for %s, %s",
        Event.AllPassed => "All passed: %s",
        _ => self ? "Won: %s" : "%s wins %s",
    };

    /// <summary>
    /// Fills a template. The item's seven words (colour, four numbers, name, end) stand for the
    /// ready-made link; the winner's short form counts them in its word order.
    /// </summary>
    public static string Line(string format, Event what, bool detailed, bool self, string name, int number, string link)
    {
        const string item = "\u0001";
        string text = ItemWords().Replace(format, item);
        if (text == format) return LootChatLaw.Fill(format, what == Event.Dice ? [number, link, name] : self || what == Event.AllPassed ? [link] : [name, link]);
        object[] words = what switch
        {
            Event.Dice => [number, name],
            Event.Won when !detailed => self ? [number] : [name, number],
            _ => self ? [] : [name],
        };
        return LootChatLaw.Fill(text, words).Replace(item, link, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"%(\d\$)?s\|Hitem:(%(\d\$)?d:?){4}\|h\[%(\d\$)?s\]\|h%(\d\$)?s")]
    private static partial Regex ItemWords();
}
