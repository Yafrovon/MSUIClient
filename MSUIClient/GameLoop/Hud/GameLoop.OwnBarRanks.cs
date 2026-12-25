using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    /// <summary>
    /// Save bar slots a spellbook packet changed. CMSG_SET_ACTION_BUTTON always writes the
    /// SESSION character's bar on the server, so only that character's own store may feed it:
    /// a driven bot's packets arrive proxied, change the bot's store and never come here.
    /// </summary>
    private void SaveOwnBarSlots(IReadOnlyList<int> slots)
    {
        if (_net is null) return;
        foreach (int slot in slots)
            _net.SetActionButton((byte)slot, OwnActions[slot]?.Packed ?? 0);
    }

    /// <summary>
    /// The server stores the bar as it was last saved and never moves a slot to a trained rank,
    /// so a bar saved with an old rank is corrected once both login lists are in. Running it
    /// again changes nothing: a corrected slot holds a known spell.
    /// </summary>
    private void CorrectOwnBarRanks()
    {
        if (OwnActions.OccupiedCount == 0 || OwnActions.KnownSpells.Count == 0) return;
        if (_skillLines is null && _mpq is not null) _skillLines = SkillLineCatalog.Load(_mpq);
        if (_skillLines is not { } lines) return;
        SaveOwnBarSlots(OwnActions.CorrectOutgrownRanks(lines.NextAbilityRank));
    }
}
