namespace MSUIClient.Engine.UI;

public enum QuestLineKind { Accepted, Completed, Failed }

/// <summary>One line of the chat about one character's quest.</summary>
public readonly record struct QuestLine(ulong Owner, uint QuestId, QuestLineKind Kind);

/// <summary>
/// The chat lines the 1.12 client writes about a quest: taking it, finishing it with its
/// experience and money, and failing it. Reward items are not here: the server announces each one
/// through SMSG_ITEM_PUSH_RESULT, whose line names the item that was really handed over.
/// </summary>
public static class QuestChatLineLaw
{
    public readonly record struct Text(string Key, string Fallback);

    /// <summary>The titled line, or null where the client stays silent: a quest that leads
    /// straight into the next one of its chain is not announced as completed.</summary>
    public static Text? Titled(QuestLineKind kind, uint nextQuestInChain) => kind switch
    {
        QuestLineKind.Accepted => new("ERR_QUEST_ACCEPTED_S", "Quest accepted: %s"),
        QuestLineKind.Completed => nextQuestInChain != 0 ? null
            : new("ERR_QUEST_COMPLETE_S", "%s completed."),
        QuestLineKind.Failed => new("ERR_QUEST_FAILED_S", "%s failed."),
        _ => null,
    };

    public static Text? Experience(uint experience) => experience == 0 ? null
        : new("ERR_QUEST_REWARD_EXP_I", "Experience gained: %d.");

    /// <summary>A quest that costs money sends the price as a negative amount.</summary>
    public static Text? Money(int copper) => copper <= 0 ? null
        : new("ERR_QUEST_REWARD_MONEY_S", "Received %s.");

    /// <summary>
    /// Quests newly standing in the log slots. Nothing on the first look after a login, and
    /// nothing for a quest that was already held past the twenty slots and only moved into one.
    /// </summary>
    public static uint[] NewlyAccepted(bool known, IReadOnlySet<uint> before,
        IEnumerable<uint> now, Func<uint, bool> heldWithoutSlot) =>
        known ? [.. now.Where(id => !before.Contains(id) && !heldWithoutSlot(id))] : [];

    /// <summary>Takes the lines that waited for this quest's record, oldest first.</summary>
    public static QuestLine[] Release(List<QuestLine> waiting, uint questId)
    {
        QuestLine[] due = [.. waiting.Where(line => line.QuestId == questId)];
        waiting.RemoveAll(line => line.QuestId == questId);
        return due;
    }
}

/// <summary>
/// The "Item: 3/8" notice. SMSG_QUESTUPDATE_ADD_ITEM carries only how many were added and comes
/// before the bags change, so the total is what the bags held when it came plus what it added.
/// </summary>
public static class QuestItemProgressLaw
{
    /// <summary>What a new notice counts from: the bags, or the total an earlier notice promised
    /// that has not reached the bags yet.</summary>
    public static uint Base(uint held, uint? promised) => Math.Max(held, promised ?? 0);

    /// <summary>
    /// How many items these packets announce. The server sends one packet for every quest that
    /// wants the item, each with no more than that quest still needs.
    /// </summary>
    public static uint Added(IReadOnlyList<uint> packets, int questsWanting)
    {
        uint total = 0;
        foreach (uint[] oneItem in packets.Chunk(Math.Max(1, questsWanting))) total += oneItem.Max();
        return total;
    }

    public static uint Shown(uint counted, uint added, uint needed) =>
        (uint)Math.Min((ulong)counted + added, needed);
}
