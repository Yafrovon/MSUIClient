using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>The quest lines of the chat window, and the words the quest log puts beside a title
/// or an objective.</summary>
public sealed partial class GameLoop
{
    /// <summary>How long an accept we sent for a character may take to show up in its log.</summary>
    private const double QuestAcceptWaitSeconds = 15;
    /// <summary>After this an announced item that never reached the bags is forgotten.</summary>
    private const double QuestItemUnderwaySeconds = 5;

    private readonly List<QuestLine> _waitingQuestLines = [];
    private readonly Dictionary<(ulong Owner, uint Quest), double> _questAcceptsSent = [];
    private readonly Dictionary<uint, (uint Counted, List<uint> Packets)> _questItemArrivals = [];
    private readonly Dictionary<uint, (uint Total, double At)> _questItemsPromised = [];
    private QuestInfoCatalog? _questInfo;
    private bool _questInfoLoaded;

    private void ResetQuestChatLines()
    {
        _waitingQuestLines.Clear();
        _questAcceptsSent.Clear();
        _questItemArrivals.Clear();
        _questItemsPromised.Clear();
    }

    /// <summary>Writes the line now, or when the quest's record has arrived.</summary>
    private void RaiseQuestLine(ulong owner, uint questId, QuestLineKind kind)
    {
        if (questId == 0) return;
        var line = new QuestLine(owner, questId, kind);
        if (_questTemplates.TryGetValue(questId, out QuestTemplate? template))
        {
            WriteQuestLine(line, template);
            return;
        }
        _waitingQuestLines.Add(line);
        RequireQuestTemplate(questId);
    }

    private void WriteQuestLine(QuestLine line, QuestTemplate template)
    {
        if (template.Title.Length == 0 ||
            QuestChatLineLaw.Titled(line.Kind, template.NextQuestInChain) is not { } text) return;
        ShowQuestChat(line.Owner, LootChatLaw.Fill(
            InventoryGlobalString(text.Key, text.Fallback), template.Title));
        EmitInterface("quest", "chat-line", line.Kind.ToString().ToUpperInvariant(), line.Owner,
            $"quest={line.QuestId}");
    }

    /// <summary>A quest record landed: write what waited for its title.</summary>
    private void FlushQuestLines(QuestTemplate template)
    {
        foreach (QuestLine line in QuestChatLineLaw.Release(_waitingQuestLines, template.QuestId))
            WriteQuestLine(line, template);
    }

    private void ShowQuestRewardLines(ulong owner, QuestComplete value)
    {
        RaiseQuestLine(owner, value.QuestId, QuestLineKind.Completed);
        if (QuestChatLineLaw.Experience(value.Experience) is { } experience)
            ShowQuestChat(owner, LootChatLaw.Fill(
                InventoryGlobalString(experience.Key, experience.Fallback), value.Experience));
        if (QuestChatLineLaw.Money(value.Money) is { } money)
            ShowQuestChat(owner, LootChatLaw.Fill(
                InventoryGlobalString(money.Key, money.Fallback), LootCoins((uint)value.Money)));
    }

    private void NoteQuestAcceptSent(uint questId)
    {
        ulong owner = !_freeView && ControlledGuid != 0 ? ControlledGuid : LocalPlayerGuid;
        if (owner != 0 && questId != 0) _questAcceptsSent[(owner, questId)] = NowSeconds();
    }

    /// <summary>Our own log slots gained quests: one line for each.</summary>
    private void AnnounceOwnAcceptedQuests(IEnumerable<uint> now)
    {
        foreach (uint quest in QuestChatLineLaw.NewlyAccepted(_questLogSnapshotKnown,
                     _questLogSnapshot, now, HeldPastTheSlots))
        {
            _questAcceptsSent.Remove((LocalPlayerGuid, quest));
            RaiseQuestLine(LocalPlayerGuid, quest, QuestLineKind.Accepted);
        }

        bool HeldPastTheSlots(uint quest) => MemberQuestEntries(LocalPlayerGuid).Any(entry =>
            entry.QuestId == quest && entry.Overflow && !entry.Rewarded);
    }

    /// <summary>
    /// A companion's log, or our own quests past the twenty slots, reach us only as pushed facts.
    /// Only an accept the player made as that character is announced: what a companion takes by
    /// itself or through a party act is not.
    /// </summary>
    private void AnnounceAcceptedQuestFacts(ulong owner, IEnumerable<MemberQuestEntry> entries)
    {
        if (_questAcceptsSent.Count == 0) return;
        double now = NowSeconds();
        foreach (var late in _questAcceptsSent.Where(p => now - p.Value > QuestAcceptWaitSeconds)
                     .Select(p => p.Key).ToArray())
            _questAcceptsSent.Remove(late);
        foreach (MemberQuestEntry entry in entries)
        {
            if (entry.Rewarded || owner == LocalPlayerGuid && !entry.Overflow ||
                !_questAcceptsSent.Remove((owner, entry.QuestId))) continue;
            RaiseQuestLine(owner, entry.QuestId, QuestLineKind.Accepted);
        }
    }

    /// <summary>The server counted an item toward a quest of ours; the bags change later.</summary>
    private void NoteOwnQuestItem(uint itemId, uint added)
    {
        if (itemId == 0 || added == 0) return;
        if (!_questItemArrivals.TryGetValue(itemId, out var arrival))
        {
            uint? promised = _questItemsPromised.TryGetValue(itemId, out var due) &&
                NowSeconds() - due.At <= QuestItemUnderwaySeconds ? due.Total : null;
            arrival = (QuestItemProgressLaw.Base(CarriedCount(itemId, LocalPlayerGuid), promised), []);
            _questItemArrivals[itemId] = arrival;
        }
        arrival.Packets.Add(added);
    }

    /// <summary>
    /// Once a frame: one notice for each quest an item was counted toward. It waits for the quest
    /// and item records it needs a name from.
    /// </summary>
    private void ShowOwnQuestItemNotices()
    {
        foreach ((uint itemId, var promised) in _questItemsPromised.ToArray())
            if (CarriedCount(itemId, LocalPlayerGuid) >= promised.Total ||
                NowSeconds() - promised.At > QuestItemUnderwaySeconds)
                _questItemsPromised.Remove(itemId);
        if (_questItemArrivals.Count == 0) return;
        uint[] log = [.. MergedOwnQuestLog().Select(q => q.QuestId)];
        foreach (uint quest in log) RequireQuestTemplate(quest);
        if (log.Any(quest => !_questTemplates.ContainsKey(quest))) return;
        foreach ((uint itemId, var arrival) in _questItemArrivals.ToArray())
        {
            var rows = log.SelectMany(quest => _questTemplates[quest].Objectives
                .Where(o => o.ItemId == itemId && o.ItemCount > 0)
                .Select(o => (Quest: quest, Objective: o))).ToArray();
            var wanting = rows.Where(row => arrival.Counted < row.Objective.ItemCount).ToArray();
            if (wanting.Length != 0) rows = wanting;
            string name = _items?.TryGet(itemId, out ItemTemplate? item) == true && item is not null
                ? item.Name : "";
            if (name.Length == 0 && rows.Any(row => row.Objective.Text.Length == 0))
            {
                if (_net is not null) _items?.Require(itemId, 0, _net);
                continue;
            }
            _questItemArrivals.Remove(itemId);
            uint added = QuestItemProgressLaw.Added(arrival.Packets, wanting.Length);
            _questItemsPromised[itemId] = (arrival.Counted + added, NowSeconds());
            foreach ((uint quest, QuestLogObjective objective) in rows)
            {
                uint current = QuestItemProgressLaw.Shown(arrival.Counted, added, objective.ItemCount);
                string label = objective.Text.Length > 0 ? objective.Text : name;
                ShowQuestNotice(LocalPlayerGuid, $"{label}: {current}/{objective.ItemCount}");
                AutoWatchQuest(quest);
                EmitInterface("quest", "item-progress-notice", "DISPLAYED", LocalPlayerGuid,
                    $"quest={quest};item={itemId};current={current};required={objective.ItemCount}");
            }
        }
    }

    /// <summary>
    /// Whose marks we collect: another body at the controls, or that body dying, reviving or
    /// changing sides, asks every giver again.
    /// </summary>
    private ulong QuestActorGeneration()
    {
        if (ControlledGuid == LocalPlayerGuid ||
            !_entities.TryGet(ControlledGuid, out WorldEntity actor)) return 0;
        return unchecked(((((ControlledGuid * 31) + actor.Level) * 31 + (actor.Fields.IsDead ? 1u : 0u)) * 31 +
            actor.Fields.PlayerFlags) * 31 + actor.Fields.FactionTemplate);
    }

    private string QuestKindName(uint kind)
    {
        if (!_questInfoLoaded && _mpq is not null)
        {
            _questInfoLoaded = true;
            try
            {
                if (_mpq.ReadFile(QuestInfoCatalog.MpqPath) is { } bytes)
                    _questInfo = QuestInfoCatalog.Parse(bytes);
            }
            catch (Exception e) { Console.WriteLine($"[quest] QuestInfo load failed: {e.Message}"); }
        }
        return kind == 0 ? "" : _questInfo?.Name(kind) ?? "";
    }

    private string QuestLogTag(uint state, uint kind) => QuestLogRowLaw.Tag(state, QuestKindName(kind),
        InventoryGlobalString("COMPLETE", "Complete"), InventoryGlobalString("FAILED", "Failed"));

    /// <summary>The state byte of a log entry, with a timer that ran out counted as failed.</summary>
    private uint QuestLogState(uint counters, uint deadline) => QuestLogRowLaw.State(counters >> 24,
        _questServerUnixStamp == 0 ? null : QuestSignedSecondsLeft(deadline, (byte)(counters >> 24)));

    /// <summary>Asks for an object's name by its number; the server answers without the object
    /// being anywhere near.</summary>
    private string? QuestGameObjectName(uint entry)
    {
        if (_gameObjectTemplates.TryGetValue(entry, out GameObjectTemplate? template))
            return template.Name;
        if (entry != 0 && _net is not null && _gameObjectTemplatePending.Add(entry))
            _net.GameObjectQuery(entry, 0);
        return null;
    }

    /// <summary>"Faction:  Friendly / Honored", or null for a quest that asks no standing.</summary>
    private (string Text, bool Finished)? QuestReputationLine(ulong owner, QuestTemplate template,
        bool complete)
    {
        if (template.RepFaction == 0) return null;
        int? standing = null;
        string name = "";
        if (_factionCatalog?.TryGetById(template.RepFaction, out FactionInfo info) == true)
        {
            name = info.Name;
            if (info.ReputationIndex is >= 0 and < 64 &&
                ReputationFor(owner) is { } states && TryQuestOwnerTraits(owner, out byte race, out byte cls))
                standing = info.BaseStanding(race, cls) + states[info.ReputationIndex].Standing;
        }
        string text = LootChatLaw.Fill(InventoryGlobalString("QUEST_FACTION_NEEDED", "%s:  %s / %s"),
            name, standing is { } now ? StandingName(now) : "?", StandingName(template.RepValue));
        return (text, QuestLogRowLaw.ReputationMet(standing, template.RepValue, complete));

        string StandingName(int value) => InventoryGlobalString(
            $"FACTION_STANDING_LABEL{ReputationRankIndex(value) + 1}", ReputationRank(value).Name);
    }

    private bool TryQuestOwnerTraits(ulong owner, out byte race, out byte playerClass)
    {
        race = playerClass = 0;
        if (_entities.TryGet(owner, out WorldEntity body))
            (race, playerClass) = (body.Fields.Bytes0.Race, body.Fields.Bytes0.Class);
        else if (_playerTraits.TryGetValue(owner, out PlayerTraits traits))
            (race, playerClass) = (traits.Race, traits.Class);
        return race != 0;
    }

    /// <summary>
    /// Whether a character of the group is on a quest. The server tells us all about companions;
    /// of another player we only see the quest numbers in the log slots the game shows group
    /// members.
    /// </summary>
    private bool GroupMemberHoldsQuest(ulong guid, uint questId)
    {
        if (guid == LocalPlayerGuid) return MergedOwnQuestLog().Any(quest => quest.QuestId == questId);
        if (HasMemberQuestFacts(guid))
            return MemberQuestEntries(guid).Any(entry => entry.QuestId == questId && !entry.Rewarded);
        return _entities.TryGet(guid, out WorldEntity player) &&
            player.Fields.QuestLog().Any(quest => quest.QuestId == questId);
    }
}
