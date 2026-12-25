using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>1.12's chat options: the word and spam filters, guild member alert, attack on assist.</summary>
public sealed partial class GameLoop
{
    private Task<ChatFilter>? _chatFilter;

    /// <summary>Compiles the lists on a worker, so the first line of a session does not wait for them.</summary>
    private Task<ChatFilter>? PrepareChatFilter()
    {
        if (_chatFilter is not null || _mpq is null) return _chatFilter;
        ChatFilterCatalog lists = ChatFilterCatalog.Load(_mpq);
        return _chatFilter = Task.Run(() => new ChatFilter(lists));
    }

    /// <summary>
    /// The incoming line through the filters; null is advertising, which is dropped without a word.
    /// What this character, the driven body or any of their orders say is left alone.
    /// </summary>
    private string? FilterIncomingChat(ChatFrameLaw.MsgType type, ulong sender, string text)
    {
        bool words = Settings.Controls.ProfanityFilter, spam = Settings.Controls.SpamFilter;
        if (!words && !spam ||
            !ChatFilterLaw.Covers(type, sender != 0 && (sender == LocalPlayerGuid || sender == ControlledGuid)) ||
            PrepareChatFilter() is not { } preparing) return text;
        ChatFilter filter = preparing.GetAwaiter().GetResult();
        if (spam && filter.IsSpam(text)) return null;
        return words ? filter.Mask(text) : text;
    }

    /// <summary>
    /// Whether a guild member's login or logout gets a line. A friend's already has the friend list's.
    /// </summary>
    private bool AnnouncesGuildPresence(ulong member) => GuildPresenceLaw.Announces(
        Settings.Controls.GuildMemberAlert, member == LocalPlayerGuid,
        _friends.Any(friend => friend.Guid == member), _ignored.Contains(member));

    /// <summary>1.12's assistAttack: the assisted target is also attacked, when it can be.</summary>
    private void SelectAssisted(ulong target) => CommitSelection(target,
        beginAttack: Settings.Controls.AttackOnAssist &&
            _entities.TryGet(target, out WorldEntity unit) && !unit.Fields.ReadsDead);
}
