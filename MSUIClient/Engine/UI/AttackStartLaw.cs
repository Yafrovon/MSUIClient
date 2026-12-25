namespace MSUIClient.Engine.UI;

/// <summary>
/// One Attack rule for the bar button, the Attack Target key and /startattack. The candidate is the
/// selection; a friend (or a selection that is not in view) is passed over for the nearest enemy,
/// anything else is kept, and what is left either swings or names the stock refusal.
/// </summary>
public static class AttackStartLaw
{
    public const string NothingToAttack = "ERR_NO_ATTACK_TARGET";
    public const string InvalidTarget = "ERR_INVALID_ATTACK_TARGET";

    /// <summary>The attacker's own state, in the reference's order. Null = may attack.</summary>
    public static string? ActorRefusal(bool deadOrGhost, uint unitFlags, bool mounted) =>
        deadOrGhost ? "ERR_ATTACK_DEAD"
        : (unitFlags & CasterStateLaw.Stunned) != 0 ? "ERR_ATTACK_STUNNED"
        : (unitFlags & CasterStateLaw.Pacified) != 0 ? "ERR_ATTACK_PACIFIED"
        : (unitFlags & CasterStateLaw.Fleeing) != 0 ? "ERR_ATTACK_FLEEING"
        : (unitFlags & CasterStateLaw.Confused) != 0 ? "ERR_ATTACK_CONFUSED"
        : mounted ? "ERR_ATTACK_MOUNTED" : null;

    /// <summary>
    /// The quiet gate on every other way to swing (a right-click, an attack ability): a pacified,
    /// fleeing, confused or dead body does not attack. A stun does not stop the order itself.
    /// </summary>
    public static bool MaySwing(bool deadOrGhost, uint unitFlags) => !deadOrGhost &&
        (unitFlags & (CasterStateLaw.Pacified | CasterStateLaw.Fleeing | CasterStateLaw.Confused)) == 0;

    public static bool KeepsSelection(bool selected, bool inView, bool isSelf, bool friendly) =>
        selected && inView && !isSelf && !friendly;

    /// <summary>The refusal once the pick is made; null = swing at it.</summary>
    public static string? TargetRefusal(bool selected, bool attackable) =>
        !selected ? NothingToAttack : attackable ? null : InvalidTarget;

    /// <summary>
    /// A swing at a victim that was thrown or blinked away: the reference stops attacking at four
    /// times the melee reach.
    /// </summary>
    public static bool SwingLeftBehind(float distance, float selfReach, float victimReach) =>
        distance >= 4f * MathF.Max(selfReach + victimReach + SpellRangeLaw.MeleeReachAdd,
            SpellRangeLaw.MeleeFloor);

    /// <summary>
    /// Self-defence: being hit, or having a hostile cast started at you, selects the attacker, but
    /// only into an empty selection. A cleared target is filled again by the next hit, as in 1.12.
    /// </summary>
    public static bool AcquiresAttacker(ulong selection, bool commandView, bool authorsBody,
        bool deadOrGhost, bool attackerInView, bool attackerDead, bool attackerFriendly) =>
        selection == 0 && !commandView && authorsBody && !deadOrGhost &&
        attackerInView && !attackerDead && !attackerFriendly;

    /// <summary>Standing up belongs to the attack only from a seat the player can leave.</summary>
    public static bool StandsUpToAttack(byte standState, uint unitFlags, bool mounted,
        bool channelling, bool casting) =>
        standState is not (0 or 7) && !mounted && !channelling && !casting &&
        (unitFlags & (CasterStateLaw.Stunned | 0x10_0000)) == 0;
}

public enum SwingRefusal { None, OutOfRange, WrongFacing }

/// <summary>
/// The server names a melee refusal once; 1.12 keeps it on screen, every four seconds, until a
/// swing lands or the attack ends.
/// </summary>
public sealed class SwingRefusalLatch
{
    public const double RepeatSeconds = 4.0;
    private double _next;

    public SwingRefusal Current { get; private set; }

    /// <summary>A refusal arrived: it is due now, whatever was latched before.</summary>
    public void Refuse(SwingRefusal refusal, double now) => (Current, _next) = (refusal, now);

    public void Clear() => Current = SwingRefusal.None;

    /// <summary>The refusal to print this frame, or None.</summary>
    public SwingRefusal Due(double now, bool attacking)
    {
        if (Current == SwingRefusal.None) return SwingRefusal.None;
        if (!attacking) { Clear(); return SwingRefusal.None; }
        if (now < _next) return SwingRefusal.None;
        _next = now + RepeatSeconds;
        return Current;
    }

    public static string Key(SwingRefusal refusal) => refusal == SwingRefusal.WrongFacing
        ? "ERR_BADATTACKFACING" : "ERR_BADATTACKPOS";
}
