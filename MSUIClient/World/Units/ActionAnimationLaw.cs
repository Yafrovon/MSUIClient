using MSUIClient.Net;

namespace MSUIClient.World.Units;

/// <summary>How a one-shot plays: over the whole body, on the torso only, on the steed, or not at all.</summary>
public enum OneShotRoute { FullBody, UpperBody, Mount, Refused }

/// <summary>
/// Rules about WHICH play wins on a unit and on which bones, shared by the own-body renderer and the
/// streamed-unit renderer so that a driven bot behaves like any other body. Ids are AnimationData.dbc.
/// </summary>
public static class ActionAnimationLaw
{
    public const int Knockdown = 121, LiftOff = 192, Land = 200;
    public const int StandWound = 8, CombatWound = 9, CombatCritical = 10, EmoteEat = 61;

    /// <summary>UNIT template flag: this creature shows neither a flinch nor a parry.</summary>
    public const uint DoNotPlayWoundAnimation = 0x8;

    /// <summary>Emotes.dbc flags: refused while moving, and dropped by the NPC you are dealing with.</summary>
    public const uint EmoteNeedsStandingStill = 0x4000, EmoteStopsForInteraction = 0x2000;

    /// <summary>Movement that moves the body's feet: the four directions and swimming.</summary>
    public const uint PoseBreakingMovement = 0x0020000F;

    // ── locks ────────────────────────────────────────────────────────────────

    /// <summary>A knockdown, take-off or landing holds the body until its clip ends. Death and
    /// mounting still win.</summary>
    public static bool Locks(int animationId) => animationId is Knockdown or LiftOff or Land;

    // ── one-shot routing ─────────────────────────────────────────────────────

    /// <summary>Ids 1.12 can restrict to the upper body. Everything else always takes the whole body.</summary>
    public static bool CanMask(int id) => id is 2 or >= 8 and <= 10 or >= 14 and <= 36
        or >= 46 and <= 49 or >= 51 and <= 74 or >= 76 and <= 78 or >= 80 and <= 90
        or >= 105 and <= 113 or 117 or 118 or >= 122 and <= 125 or >= 128 and <= 130
        or 133 or 134 or >= 136 and <= 138 or 185 or 186 or 195;

    /// <summary>Special attacks, death and rise-type clips are whole-body even when they are in the set above.</summary>
    public static bool ForcesFullBody(int id) => id is 1 or 6 or 57 or 58 or 118 or 131 or 132;

    /// <summary>Ids that belong to the steed when the unit rides.</summary>
    public static bool PlaysOnMount(int id) => id is 0 or 1 or >= 3 and <= 6 or >= 8 and <= 13
        or >= 37 and <= 45 or >= 92 and <= 95 or 119 or 120 or 127 or 131 or 132 or 135 or 143 or 187;

    public static bool IsCombat(int id) => id is 10 or >= 16 and <= 24 or 30 or 36
        or >= 57 and <= 59 or >= 85 and <= 88 or 95 or 117 or 118;

    /// <summary>The route of a one-shot, decided once when it is armed.</summary>
    public static OneShotRoute Route(int id, bool moving, bool turning, bool swimming, bool seated,
        bool mounted, bool falling)
    {
        if (mounted)
            return CanMask(id) ? OneShotRoute.UpperBody
                : PlaysOnMount(id) ? OneShotRoute.Mount : OneShotRoute.Refused;
        if (id == EmoteEat) return OneShotRoute.UpperBody;
        if (ForcesFullBody(id) || !CanMask(id)) return OneShotRoute.FullBody;
        return CharacterPoseLaw.CommittedLower(moving, turning, swimming, seated, mounted: false,
            combatAnimation: IsCombat(id), falling)
            ? OneShotRoute.UpperBody : OneShotRoute.FullBody;
    }

    // ── the aura state kit's pose ────────────────────────────────────────────

    /// <summary>A stun, sleep or similar aura holds its pose unless the unit is actually travelling.</summary>
    public static bool StatePoseHolds(int animationId, uint moveFlags, bool travelling) =>
        animationId > 0 && !travelling && (moveFlags & PoseBreakingMovement) == 0;

    /// <summary>A wound clip named by a state kit is a reaction to its arrival, not a pose to hold.</summary>
    public static bool IsStatePose(int animationId) =>
        animationId > 0 && animationId is not (StandWound or CombatWound or CombatCritical);

    /// <summary>Follow a unit's aura list: auras that are gone leave, new ones go to the front, so the
    /// newest one's pose shows and the one before it returns when it ends.</summary>
    public static void FollowStatePoses(List<(uint Spell, int Animation)> pins,
        IReadOnlyList<(uint Spell, int Animation)> auras)
    {
        pins.RemoveAll(pin => !auras.Contains(pin));
        foreach ((uint Spell, int Animation) aura in auras)
            if (!pins.Contains(aura)) pins.Insert(0, aura);
    }

    // ── flinch ───────────────────────────────────────────────────────────────

    public static int WoundAnimation(bool critical, bool engaged) =>
        critical ? CombatCritical : engaged ? CombatWound : StandWound;

    /// <summary>The flinch takes every bone over a combat stance, and for a standing wound on a body
    /// at rest; over anything else only the torso.</summary>
    public static bool WoundMasked(int baseAnimationId, int woundId, bool moving, bool mounted) =>
        baseAnimationId is not (>= 25 and <= 29) && (woundId != StandWound || moving || mounted);

    /// <summary>Weight of the flinch over the running animation: 75 % at the hit, smoothly to zero.</summary>
    public static float WoundWeight(float time, float duration)
    {
        if (!(duration > 0f)) return 0f;
        float remaining = Math.Clamp(1f - time / duration, 0f, 1f);
        return (3f - 2f * remaining) * remaining * remaining * 0.75f;
    }

    /// <summary>A body held by a freeze effect does not flinch.</summary>
    public static bool RefusesWound(AuraVisualState? aura) => aura?.AnimationRate is not null;

    // ── emotes ───────────────────────────────────────────────────────────────

    /// <summary>
    /// May a received emote play its animation? Sleeping, swimming and casting bodies refuse all of
    /// them; a fighting one refuses all but take-off and landing, which are part of the fight.
    /// </summary>
    public static bool EmotePlays(int animationId, bool asleep, bool swimming, bool casting, bool inCombat) =>
        !asleep && !swimming && !casting && (!inCombat || animationId is LiftOff or Land);

    /// <summary>
    /// Does a unit's work or dance loop (UNIT_NPC_EMOTESTATE) play? Not in a fight, where the combat
    /// stance shows, and not for a loop flagged to stop while its NPC is being dealt with.
    /// </summary>
    public static bool StateEmotePlays(uint emoteFlags, bool engaged, bool openInteraction) =>
        !engaged && !(openInteraction && (emoteFlags & EmoteStopsForInteraction) != 0);

    // ── channels ─────────────────────────────────────────────────────────────

    /// <summary>
    /// The channel field armed a unit's held pose, effect and sound, and only a change of that field
    /// ends them: a failure of the cast it replaced leaves them alone.
    /// </summary>
    public static bool ChannelOwnsHold(uint armedChannel, uint channelField) =>
        armedChannel != 0 && channelField != 0;

    /// <summary>A launch of another spell during a channel (each missile of a volley) plays over it. The
    /// channel spell's own launch starts the hold afresh.</summary>
    public static bool LaunchKeepsChannel(uint armedChannel, uint channelField, uint spell) =>
        ChannelOwnsHold(armedChannel, channelField) && spell != armedChannel;

    // ── spells ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Does this spell hurt its target? Explicit unit-enemy targeting decides first; otherwise one
    /// effect that implicitly selects enemies is enough. Only such an arrival makes its victim flinch.
    /// </summary>
    public static bool IsHarmful(uint targets, IEnumerable<uint> implicitTargets)
    {
        const uint UnitAlly = 0x100, UnitEnemy = 0x80;
        if ((targets & UnitAlly) != 0) return false;
        if ((targets & UnitEnemy) != 0) return true;
        return implicitTargets.Any(t => t is 2 or 6 or 15 or 16 or 24 or 28 or 53 or 54);
    }
}
