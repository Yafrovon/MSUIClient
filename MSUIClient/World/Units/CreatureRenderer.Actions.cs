using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient.World.Units;

/// <summary>
/// What a streamed unit's plays depend on besides its movement: the weapons it holds, a flinch laid
/// over the running clip, a clip that may not be interrupted, and the authored idle variations. The
/// rules are in WeaponAnimationLaw, ActionAnimationLaw and SequenceVariationLaw; this file only keeps
/// their per-unit state.
/// </summary>
public sealed partial class CreatureRenderer
{
    private const int ReactionAnimationTrack = 3;

    // Longer than any locked clip in the game (a dragon's take-off runs three seconds); the clip's own
    // end normally releases the unit well before this.
    private const float LockedActionSeconds = 12f;

    private readonly RangedPropPoses _rangedProps = new();

    /// <summary>The lean of a swimmer whose own client reports a pitch; a server path carries none.</summary>
    private static float SwimTilt(WorldEntity unit) => Player.SwimAimLaw.BodyTilt(
        (unit.MoveFlags & (uint)MovementFlags.Swimming) != 0,
        (unit.MoveFlags & (uint)(MovementFlags.Forward | MovementFlags.Backward)) != 0,
        unit.Spline is null ? unit.MovementPitch : 0f);

    /// <summary>The live unit behind a guid, so a trigger that only carries a guid can see what the
    /// unit holds and whether it is held by an aura.</summary>
    public Func<ulong, WorldEntity?>? UnitFor { get; set; }

    /// <summary>Emotes.dbc flags of an emote id.</summary>
    public Func<uint, uint>? EmoteFlagsResolver { get; set; }

    /// <summary>The NPC whose window the acting body has open, or 0.</summary>
    public Func<ulong>? OpenInteractionNpc { get; set; }

    /// <summary>True while every body plays only the first variation of an animation: the workshop
    /// needs the same take every time.</summary>
    public Func<bool>? HeadClipsOnly { get; set; }

    private sealed class Flinch(int animationId)
    {
        public readonly int AnimationId = animationId;
        public float Time;
        public bool? Masked;   // decided on the first frame it is drawn, then kept
    }

    private readonly Dictionary<ulong, Flinch> _flinches = [];
    private readonly Dictionary<ulong, VariationCursor> _variations = [];
    private readonly Dictionary<ulong, uint> _deathRolls = [];
    private readonly Dictionary<ulong, float> _deathLandsAt = [];
    private readonly Dictionary<ulong, int> _statePoses = [];
    private readonly Dictionary<ulong, int> _mountOneShots = [];

    /// <summary>
    /// The unit's weapons. A player's (a bot's too) come from its visible equipment, because the server
    /// fills UNIT_VIRTUAL_ITEM_* for creatures only; an NPC's come from those fields.
    /// </summary>
    public HeldWeapons HeldWeaponsOf(WorldEntity? unit)
    {
        if (unit is null) return default;
        bool disarmed = (unit.Fields.UnitFlags & WeaponAnimationLaw.UnitFlagDisarmed) != 0;
        return unit.IsPlayer
            ? new HeldWeapons(VisibleItem(unit, 15), VisibleItem(unit, 16), VisibleItem(unit, 17), disarmed)
            : new HeldWeapons(VirtualItem(unit, 0), VirtualItem(unit, 1), VirtualItem(unit, 2), disarmed);
    }

    private HeldItem VisibleItem(WorldEntity unit, int slot)
    {
        uint entry = unit.Fields.PlayerVisibleItemEntry(slot);
        if (entry == 0 || PlayerItemResolver is null) return default;
        (bool settled, ItemTemplate? item) = PlayerItemResolver(entry);
        return settled && item is not null
            ? new HeldItem((byte)item.Class, (byte)item.Subclass, (byte)item.Material,
                (int)item.InventoryType, item.DisplayInfoId)
            : default;
    }

    private static HeldItem VirtualItem(WorldEntity unit, int slot)
    {
        uint display = unit.Fields.VirtualItemDisplay(slot);
        var info = unit.Fields.VirtualItemInfo(slot);
        return new HeldItem((byte)info.Class, (byte)info.Subclass, (byte)info.Material,
            info.InventoryType, display);
    }

    private const uint HeadRoll = SequenceVariationLaw.RollMask + 1;   // outside every roll: the head clip

    private VariationCursor VariationsOf(ulong guid)
    {
        if (!_variations.TryGetValue(guid, out VariationCursor? cursor))
            _variations[guid] = cursor = new VariationCursor(guid);
        return cursor;
    }

    /// <summary>A knockdown, take-off or landing is still running on this unit.</summary>
    private bool ActionLocked(ulong guid) =>
        _combatActions.TryGetValue(guid, out CombatAction action) &&
        ActionAnimationLaw.Locks(action.AnimationId) && action.ExpiresAt > _globalTime;

    private void ArmAction(ulong guid, int animationId, float seconds, bool authoredExact)
    {
        _combatActions[guid] = new CombatAction(animationId, _globalTime,
            _globalTime + (ActionAnimationLaw.Locks(animationId) ? LockedActionSeconds : seconds),
            authoredExact, HeadClipsOnly?.Invoke() == true ? HeadRoll : VariationsOf(guid).Roll());
        _combatActionRoute.Remove(guid);
        // A fresh primary play on the same bones ends the flinch still running there.
        _flinches.Remove(guid);
        CombatActionsTriggered++;
    }

    private void EndAction(ulong guid)
    {
        _combatActions.Remove(guid);
        _combatActionRoute.Remove(guid);
    }

    private bool ShowsNoWound(WorldEntity? unit) => unit is { IsCreature: true } &&
        TypeFlagsFor?.Invoke(unit.Entry) is uint flags &&
        (flags & ActionAnimationLaw.DoNotPlayWoundAnimation) != 0;

    /// <summary>Play a one-shot on the steed under a rider: the flourish, or an emote that belongs to it.</summary>
    public void TriggerMountOneShot(ulong riderGuid, int animationId)
    {
        TriggerMountFlourish(riderGuid);
        if (_mountFlourishTime.ContainsKey(riderGuid)) _mountOneShots[riderGuid] = animationId;
    }

    /// <summary>
    /// Has a dying unit reached the ground? True for a corpse that was already lying there, and for one
    /// this renderer does not animate. The loot sparkle waits for it.
    /// </summary>
    public bool CorpseHasLanded(ulong guid)
    {
        if (_knownAlive.Contains(guid)) return false;   // its death has not been drawn yet
        return !_deathTime.TryGetValue(guid, out float at) || float.IsPositiveInfinity(at) ||
            _deathLandsAt.TryGetValue(guid, out float lands) && at >= lands;
    }

    /// <summary>Seconds into a death clip at which the body lands: the model's own marker, else the end.</summary>
    public static float DeathLandingSeconds(M2Model model, M2Animator.Clip clip)
    {
        if (clip.SequenceIndex < 0 || clip.SequenceIndex >= model.Sequences.Count) return clip.DurationSeconds;
        M2Sequence sequence = model.Sequences[clip.SequenceIndex];
        float best = clip.DurationSeconds;
        foreach (M2EventMarker marker in model.Events)
        {
            if (!marker.Identifier.TrimEnd('\0').Equals("$DTH", StringComparison.Ordinal)) continue;
            foreach (uint at in marker.Times)
                if (at >= sequence.StartTimestamp && at <= sequence.EndTimestamp)
                    best = MathF.Min(best, (at - sequence.StartTimestamp) / 1000f);
        }
        return best;
    }

    private void ForgetActionState(ulong guid)
    {
        _flinches.Remove(guid);
        _variations.Remove(guid);
        _deathRolls.Remove(guid);
        _deathLandsAt.Remove(guid);
        _statePoses.Remove(guid);
        _mountOneShots.Remove(guid);
        _rangedProps.Forget(guid);
    }
}
