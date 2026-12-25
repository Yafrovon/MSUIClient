using System.Numerics;
using System.Runtime.CompilerServices;
using MSUIClient.Formats;

namespace MSUIClient.World.Units;

/// <summary>
/// The animation of a held bow, crossbow or gun. Zero is the weapon at rest; a pull is a share of
/// the weapon's own draw, everything else runs on its own seconds.
/// </summary>
public readonly record struct RangedPropPose(int AnimationId, float Seconds, float Share)
{
    public bool Moves => AnimationId != 0;
}

/// <summary>
/// The body's clip drives the weapon in its hand. The load clip's $BWP key starts the draw, which
/// ends together with that clip; the ready clip holds it; the attack clip's $BWR key lets go: a bow
/// springs back to rest, a crossbow or gun plays its release, which is where a gun's flash is.
/// </summary>
public static class RangedPropLaw
{
    public const int Pull = 160, Release = 161;
    private const int AttackBow = 46, AttackRifle = 49, LoadBow = 105, LoadRifle = 106,
        ReadyBow = 109, ReadyRifle = 110;
    /// <summary>The longest release in the stock models; the weapon is at rest again after it.</summary>
    public const float ReleaseSeconds = 2f;

    public sealed class State
    {
        public RangedPropPose Pose;
        internal bool Loosed;
        internal float BodySeconds;
        internal bool Idle => !Pose.Moves && !Loosed;
    }

    public static bool DrivesProp(int bodyAnimation) => bodyAnimation is AttackBow or AttackRifle or
        LoadBow or LoadRifle or ReadyBow or ReadyRifle;

    /// <summary>The key that starts the weapon's part of this clip.</summary>
    public static string Marker(int bodyAnimation) =>
        bodyAnimation is LoadBow or LoadRifle ? "$BWP" : bodyAnimation is AttackBow or AttackRifle ? "$BWR" : "";

    public static void Step(State state, int bodyAnimation, float seconds, float duration, float? marker, float dt)
    {
        bool attack = bodyAnimation is AttackBow or AttackRifle;
        if (!attack || seconds < state.BodySeconds) state.Loosed = false;
        state.BodySeconds = seconds;
        if (state.Pose.AnimationId == Release)
        {
            float age = state.Pose.Seconds + Math.Max(0f, dt);
            state.Pose = age < ReleaseSeconds ? state.Pose with { Seconds = age } : default;
        }
        if (bodyAnimation is LoadBow or LoadRifle)
        {
            if (marker is { } nock && seconds >= nock)
                state.Pose = new(Pull, 0f, duration > nock ? Math.Clamp((seconds - nock) / (duration - nock), 0f, 1f) : 1f);
            else if (state.Pose.AnimationId == Pull) state.Pose = default;
        }
        else if (attack)
        {
            if (state.Loosed || marker is not { } loose || seconds < loose) return;
            state.Loosed = true;
            state.Pose = bodyAnimation == AttackBow ? default : new(Release, seconds - loose, 0f);
        }
        else if (bodyAnimation is not (ReadyBow or ReadyRifle) && state.Pose.AnimationId == Pull)
            state.Pose = default;   // the shot was called off: the string goes back
    }

    /// <summary>Seconds into the clip at which a key of this name fires, if it does.</summary>
    public static float? MarkerSeconds(M2Model body, int sequenceIndex, string identifier)
    {
        if (identifier.Length == 0 || sequenceIndex < 0 || sequenceIndex >= body.Sequences.Count) return null;
        M2Sequence sequence = body.Sequences[sequenceIndex];
        foreach (M2EventMarker marker in body.Events)
            if (marker.Identifier == identifier)
                foreach (uint time in marker.Times)
                    if (time >= sequence.StartTimestamp && time <= sequence.EndTimestamp)
                        return (time - sequence.StartTimestamp) / 1000f;
        return null;
    }
}

/// <summary>The weapons in motion, by the unit that holds them.</summary>
public sealed class RangedPropPoses
{
    private readonly Dictionary<ulong, RangedPropLaw.State> _states = [];

    public RangedPropPose Of(ulong unit) =>
        _states.TryGetValue(unit, out RangedPropLaw.State? state) ? state.Pose : default;

    public void Observe(ulong unit, M2Model body, M2Animator.Clip? clip, float seconds, bool inHand, float dt)
    {
        int animation = clip?.AnimationId ?? -1;
        if (!_states.TryGetValue(unit, out RangedPropLaw.State? state))
        {
            if (!inHand || !RangedPropLaw.DrivesProp(animation)) return;
            _states[unit] = state = new RangedPropLaw.State();
        }
        if (inHand)
            RangedPropLaw.Step(state, animation, seconds, clip?.DurationSeconds ?? 0f, clip is null ? null
                : RangedPropLaw.MarkerSeconds(body, clip.SequenceIndex, RangedPropLaw.Marker(animation)), dt);
        if (!inHand || state.Idle) _states.Remove(unit);
    }

    public void Forget(ulong unit) => _states.Remove(unit);
}

/// <summary>Poses a weapon model by its own animations. One that has not got the animation asked for,
/// as every melee weapon, reports nothing and stays as it is drawn today.</summary>
public static class RangedPropRig
{
    private sealed class Rig { public M2Animator? Animator; }
    private static readonly ConditionalWeakTable<M2Model, Rig> Rigs = [];

    public static bool TrySample(M2Model item, RangedPropPose pose, out M2Animator.Clip clip, out float seconds)
    {
        clip = null!;
        seconds = 0f;
        if (!pose.Moves || item.TryFindSequenceIndexByAnimationId((ushort)pose.AnimationId) < 0) return false;
        Rig rig = Rigs.GetValue(item, static model =>
            new Rig { Animator = M2Animator.Build(model, [RangedPropLaw.Pull, RangedPropLaw.Release], true) });
        if (rig.Animator?.Find(pose.AnimationId) is not { } found) return false;
        clip = found;
        seconds = pose.AnimationId == RangedPropLaw.Pull
            ? pose.Share * found.DurationSeconds : Math.Min(pose.Seconds, found.DurationSeconds);
        return true;
    }

    /// <summary>The weapon's bone palette for this pose; 0 when it has none to show.</summary>
    public static int Palette(M2Model item, RangedPropPose pose, Matrix4x4[] skin)
    {
        if (!TrySample(item, pose, out M2Animator.Clip clip, out float seconds)) return 0;
        Rigs.TryGetValue(item, out Rig? rig);
        rig!.Animator!.Evaluate(clip, seconds, seconds, skin);
        return Math.Min(rig.Animator.BoneCount, M2Animator.MaxBones);
    }
}
