namespace MSUIClient.Engine.UI;

/// <summary>
/// What a command gets that the player's saved key file has never heard of. It takes its shipped
/// key only when the player has not put that key on something else.
/// </summary>
public static class BindingDefaultLaw
{
    /// <summary>One command from the saved file: the keys it has now and the keys it shipped with.</summary>
    public readonly record struct SavedCommand(BindingChord Primary, BindingChord Secondary,
        BindingChord ShippedPrimary, BindingChord ShippedSecondary)
    {
        // Two shipped commands may share a key on purpose (one per camera mode), so only a key the
        // player moved here counts as taken.
        public bool Took(BindingChord chord) =>
            (Primary == chord || Secondary == chord) &&
            ShippedPrimary != chord && ShippedSecondary != chord;
    }

    public static BindingChord ForNewCommand(BindingChord shipped, IEnumerable<SavedCommand> saved) =>
        shipped.IsBound && saved.Any(command => command.Took(shipped)) ? default : shipped;
}
