namespace MSUIClient.Engine.UI;

/// <summary>What one row of the quest log says beside its title, and the order of the rows.</summary>
public static class QuestLogRowLaw
{
    public const float RowWidth = 275f;
    public const float TagRightInset = 2f;
    public const float TagGap = 15f;
    public const uint Complete = 1;
    public const uint Failed = 2;

    /// <summary>Inside a header: easiest first, then by title whatever its capitals.</summary>
    public static T[] Order<T>(IEnumerable<T> quests, Func<T, uint> level, Func<T, string> title) =>
        [.. quests.OrderBy(level).ThenBy(title, StringComparer.OrdinalIgnoreCase)];

    /// <summary>The bracketed word at the right end: how it stands, else what kind it is.</summary>
    public static string Tag(uint state, string kind, string complete, string failed)
    {
        string word = (state & Failed) != 0 ? failed : (state & Complete) != 0 ? complete : kind;
        return word.Length == 0 ? "" : $"({word})";
    }

    /// <summary>The number of group members on the quest stands before the title; none, no number.</summary>
    public static string MateMark(int mates) => mates > 0 ? $"[{mates}] " : "";

    public static float TitleWidth(float tagWidth) =>
        RowWidth - (tagWidth > 0 ? TagGap + tagWidth : 0);

    /// <summary>
    /// A timed quest is lost when its time runs out, a moment before the server says so. One that
    /// is already complete can still be handed in.
    /// </summary>
    public static uint State(uint state, long? secondsLeft) =>
        secondsLeft < 0 && (state & Complete) == 0 ? state | Failed : state;

    /// <summary>
    /// Seconds to a deadline in server time. Until the server's clock is known the computer's own
    /// one stands in, so the timer shows from the first frame.
    /// </summary>
    public static long SecondsLeft(uint deadline, double? serverNow, double localNow) =>
        (long)Math.Floor(deadline - (serverNow ?? localNow) - 1.0);

    /// <summary>The faction objective: met at the wanted standing, unknown standing decided by the
    /// server's own verdict on the quest.</summary>
    public static bool ReputationMet(int? standing, int needed, bool serverComplete) =>
        standing is { } now ? now >= needed : serverComplete;
}
