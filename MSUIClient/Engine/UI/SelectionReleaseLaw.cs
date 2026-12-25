using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient.Engine.UI;

/// <summary>
/// What happens to the target when it leaves the client's view. A group member, or a group member's
/// pet, stays selected and is drawn from the party record; anybody else is dropped. The Command View
/// keeps its own rule (a unit that is not on the field is not selected).
/// </summary>
public static class SelectionReleaseLaw
{
    public static bool KeepsOutOfView(bool commandView, bool hasGroupRecord) =>
        !commandView && hasGroupRecord;

    /// <summary>Whether the spell would have gone to that living group member had he been in view.</summary>
    public static bool WouldBindOutOfView(in SpellInfo spell, ulong member) => CastTargetLaw.Resolve(spell,
        new CastTargetCandidate(member, IsSelf: false, Friendly: true, Attackable: false, Dead: false,
            PartyEligible: true), self: null, autoSelfCast: false).Kind == CastTargetKind.Unit;
}

/// <summary>Whether a helpful spell without a usable target lands on its caster.</summary>
public static class SelfCastLaw
{
    /// <summary>
    /// The automatic fallback. A unit that was named outright (a hovered frame, a macro, a clicked
    /// target) never falls back, and the commander's card keeps the behaviour it was built on.
    /// </summary>
    public static bool FallsBackToSelf(bool explicitTarget, bool commandView, bool autoSelfCast) =>
        !explicitTarget && (commandView || autoSelfCast);

    /// <summary>
    /// Whether a refused press asks for its target with the cursor instead: only a press the player
    /// made from the body, with no unit named, for a spell that wants a friend, a corpse or any unit.
    /// </summary>
    public static bool AsksWithCursor(bool explicitTarget, bool commandView, bool spellAsksForUnit) =>
        !explicitTarget && !commandView && spellAsksForUnit;
}
