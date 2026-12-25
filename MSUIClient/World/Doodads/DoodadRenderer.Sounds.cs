using System.Numerics;

namespace MSUIClient.World.Doodads;

/// <summary>
/// What the placed models around the listener want to sound like. The renderer already owns every
/// placement and its running clip, so it answers two questions and plays nothing itself: the
/// nearest source of each looping kit (asked a few times a second), and the one-shots passed since
/// the last frame (asked only of the few placements found in range).
/// </summary>
public sealed partial class DoodadRenderer
{
    public readonly record struct SceneryLoop(uint Kit, Vector3 Position, float DistanceSquared);
    public readonly record struct SceneryCue(uint Kit, Vector3 Position);

    private const int MaxCueSources = 24;
    private const double JustStartedSeconds = .5;
    private readonly List<(Model Model, Instance Instance, float DistanceSquared)> _cueSources = [];
    private readonly List<DoodadSoundTimeline.Cue> _crossedCues = [];

    /// <summary>
    /// Collect the nearest placement of every looping kit within that kit's own reach, and refresh
    /// the list of placements whose one-shots are followed. <paramref name="reach"/> is a kit's
    /// cutoff distance, 0 for a kit that does not exist.
    /// </summary>
    public void GatherSceneryLoops(Vector3 listener, Func<uint, float> reach,
        Dictionary<uint, SceneryLoop> nearest)
    {
        foreach (var source in _cueSources) source.Instance.FollowsCues = false;
        _cueSources.Clear();
        foreach (var (model, instances) in _byModel)
        {
            if (model.SoundTimeline is not { } timeline) continue;
            bool cues = timeline.HasCues;
            DoodadSoundTimeline.Loop shared = default;
            bool sharedKnown = false;
            float sharedReach = 0f;
            foreach (Instance instance in instances)
            {
                DoodadSoundTimeline.Loop loop;
                if (instance.DynamicGuid == 0)
                {
                    // Scenery runs on one clock, so one answer serves every copy of the model.
                    if (!sharedKnown)
                    {
                        sharedKnown = true;
                        if (TrySoundClock(model, instance, out int clip, out double clock))
                            shared = timeline.LoopAt(clip, clock, default);
                        if (shared.Kit != 0) sharedReach = reach(shared.Kit);
                    }
                    loop = shared;
                }
                else loop = OwnLoop(model, instance, timeline);

                if (loop.Kit != 0)
                {
                    float cutoff = instance.DynamicGuid == 0 ? sharedReach : reach(loop.Kit);
                    Vector3 at = Vector3.Transform(loop.Position, instance.Transform);
                    float distance = Vector3.DistanceSquared(at, listener);
                    if (distance < cutoff * cutoff &&
                        (!nearest.TryGetValue(loop.Kit, out SceneryLoop best) ||
                         distance < best.DistanceSquared))
                        nearest[loop.Kit] = new(loop.Kit, at, distance);
                }
                if (cues) ConsiderCueSource(model, instance, timeline, listener, reach);
            }
        }
        if (_cueSources.Count > MaxCueSources)
        {
            _cueSources.Sort(static (a, b) => a.DistanceSquared.CompareTo(b.DistanceSquared));
            _cueSources.RemoveRange(MaxCueSources, _cueSources.Count - MaxCueSources);
        }
        foreach (var (model, instance, _) in _cueSources)
        {
            instance.FollowsCues = true;
            if (instance.CueClip != int.MinValue) continue;
            // Newly in range: what its clip has already passed is history, unless the thing has
            // only just appeared or moved.
            if (TrySoundClock(model, instance, out int clip, out double clock))
                (instance.CueClip, instance.CueClock) =
                    (clip, instance.DynamicGuid != 0 && clock < JustStartedSeconds ? -1e-9 : clock);
        }
        // A placement that left the list starts afresh when it returns.
        foreach (Instance gone in _cueClocks) if (!gone.FollowsCues) gone.CueClip = int.MinValue;
        _cueClocks.Clear();
        foreach (var source in _cueSources) _cueClocks.Add(source.Instance);
    }

    private readonly List<Instance> _cueClocks = [];

    private void ConsiderCueSource(Model model, Instance instance, DoodadSoundTimeline timeline,
        Vector3 listener, Func<uint, float> reach)
    {
        float cutoff = 0f;
        foreach (uint kit in timeline.CueKits) cutoff = MathF.Max(cutoff, reach(kit));
        // The marker may stand off the placement's origin by as much as the model is large.
        Vector3 nearestPoint = Vector3.Clamp(listener, instance.WorldMin, instance.WorldMax);
        float distance = Vector3.DistanceSquared(nearestPoint, listener);
        if (distance < cutoff * cutoff) _cueSources.Add((model, instance, distance));
    }

    /// <summary>The one-shots the followed placements have passed since the previous call.</summary>
    public void TakeSceneryCues(List<SceneryCue> into)
    {
        foreach (var (model, instance, _) in _cueSources)
        {
            if (model.SoundTimeline is not { } timeline ||
                !TrySoundClock(model, instance, out int clip, out double clock)) continue;
            // A new clip, or the same one started again, plays its first mark too.
            double previous = instance.CueClip == clip && clock >= instance.CueClock
                ? instance.CueClock : -1e-9;
            (instance.CueClip, instance.CueClock) = (clip, clock);
            if (!timeline.ClipHasCues(clip)) continue;
            _crossedCues.Clear();
            timeline.Crossed(clip, previous, clock, _crossedCues);
            foreach (DoodadSoundTimeline.Cue cue in _crossedCues)
                into.Add(new(cue.Kit, Vector3.Transform(cue.Position, instance.Transform)));
        }
    }

    /// <summary>
    /// The loop of a placement with a clip of its own. A ship's or zeppelin's part keeps its loop
    /// through clip changes until the model ends it; a gameobject starts every state fresh and has
    /// no use for the end mark.
    /// </summary>
    private DoodadSoundTimeline.Loop OwnLoop(Model model, Instance instance, DoodadSoundTimeline timeline)
    {
        bool part = instance.DynamicGuid >> 48 == 0xFFFF;
        if (!TrySoundClock(model, instance, out int clip, out double clock))
            return part ? instance.HeldLoop : default;
        DoodadSoundTimeline.Loop held = instance.HeldLoop;
        if (!part && instance.HeldLoopClip != clip) held = default;
        DoodadSoundTimeline.Loop loop = timeline.LoopAt(clip, clock, held);
        if (!part && loop.Kit == 0) loop = held;
        (instance.HeldLoop, instance.HeldLoopClip) = (loop, clip);
        return loop;
    }

    /// <summary>The clip a placement is in and its time in it, as the skinning pass plays it.</summary>
    private bool TrySoundClock(Model model, Instance instance, out int clip, out double clock)
    {
        clip = -1;
        clock = 0;
        if (model.EventSource is not { Sequences.Count: > 0 } source) return false;
        if (model.BoneAnimator is { } animator && instance.OneShot is { } once)
        {
            clip = animator.FindOrBake(once.AnimationId, includeStaticSequences: true)?.SequenceIndex ?? -1;
            clock = Math.Clamp(NowSeconds - once.StartedAt, 0f, once.DurationSeconds);
        }
        else if (model.BoneAnimator is { } stateAnimator && instance.StateAnimation is { } state)
        {
            if (state.Frozen) return false;
            clip = stateAnimator.FindOrBake(state.AnimationId, includeStaticSequences: true)?.SequenceIndex ?? -1;
            clock = Math.Max(0f, NowSeconds - state.StartedAt);
        }
        else
        {
            clip = model.BoneClip?.SequenceIndex ?? source.TryFindSequenceIndexByAnimationId(0);
            clock = NowSeconds;
        }
        if (clip < 0) clip = 0;
        return true;
    }
}
