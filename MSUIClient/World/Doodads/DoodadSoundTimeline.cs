using System.Numerics;
using MSUIClient.Formats;

namespace MSUIClient.World.Doodads;

/// <summary>
/// The sounds a placed model carries in its own animation: $DSL starts a loop, $DSE ends it, $DSO
/// and $SND play once. Built once per model; a mark belongs to the clip whose time band holds it.
/// </summary>
public sealed class DoodadSoundTimeline
{
    /// <summary>A loop mark; kit 0 is the end mark.</summary>
    public readonly record struct Loop(double At, uint Kit, Vector3 Position);
    public readonly record struct Cue(double At, uint Kit, Vector3 Position);

    private sealed record Clip(double Span, bool Looping, Loop[] Loops, Cue[] Cues);

    private const int MaxCuesPerTick = 8;
    private readonly Clip[] _clips;

    private DoodadSoundTimeline(Clip[] clips)
    {
        _clips = clips;
        CueKits = clips.SelectMany(clip => clip.Cues).Select(cue => cue.Kit).Distinct().ToArray();
    }

    public static DoodadSoundTimeline? Build(M2Model model)
    {
        if (!model.Events.Any(marker => IsLoopMark(marker.Identifier) || IsCueMark(marker.Identifier)))
            return null;
        var clips = new Clip[model.Sequences.Count];
        bool any = false;
        for (int index = 0; index < clips.Length; index++)
        {
            M2Sequence sequence = model.Sequences[index];
            var loops = new List<Loop>();
            var cues = new List<Cue>();
            foreach (M2EventMarker marker in model.Events)
            {
                bool loop = IsLoopMark(marker.Identifier);
                if (!loop && (!IsCueMark(marker.Identifier) || marker.Data == 0)) continue;
                foreach (uint time in marker.Times)
                {
                    if (time < sequence.StartTimestamp || time > sequence.EndTimestamp) continue;
                    double at = (time - sequence.StartTimestamp) / 1000.0;
                    if (loop)
                        loops.Add(new(at, marker.Identifier == "$DSE" ? 0 : marker.Data, marker.Position));
                    else cues.Add(new(at, marker.Data, marker.Position));
                }
            }
            any |= loops.Count > 0 || cues.Count > 0;
            // OrderBy is stable: marks on the same instant keep their file order, the last one wins.
            clips[index] = new(sequence.DurationMs / 1000.0, sequence.IsLooping,
                loops.OrderBy(mark => mark.At).ToArray(), cues.OrderBy(mark => mark.At).ToArray());
        }
        return any ? new(clips) : null;
    }

    private static bool IsLoopMark(string id) => id is "$DSL" or "$DSE";
    private static bool IsCueMark(string id) => id is "$DSO" or "$SND";

    /// <summary>Every one-shot kit of the model.</summary>
    public uint[] CueKits { get; }
    public bool HasCues => CueKits.Length > 0;
    public bool ClipHasCues(int sequence) =>
        (uint)sequence < (uint)_clips.Length && _clips[sequence].Cues.Length > 0;

    /// <summary>
    /// The loop in force at a moment of a clip: the last mark passed. A clip that has gone round
    /// carries its last mark over the seam. Before any mark the loop from the previous clip holds,
    /// because only an end mark ends it.
    /// </summary>
    public Loop LoopAt(int sequence, double clock, Loop current)
    {
        if ((uint)sequence >= (uint)_clips.Length || _clips[sequence].Loops is not { Length: > 0 } marks)
            return current;
        Clip clip = _clips[sequence];
        bool wrapped = clip.Looping && clip.Span > 0 && clock >= clip.Span;
        double phase = wrapped ? clock % clip.Span : clock;
        for (int i = marks.Length - 1; i >= 0; i--)
            if (marks[i].At <= phase + 1e-6) return marks[i];
        return wrapped ? marks[^1] : current;
    }

    /// <summary>The one-shots passed between two moments of a clip.</summary>
    public void Crossed(int sequence, double previous, double now, List<Cue> into)
    {
        if ((uint)sequence >= (uint)_clips.Length || now <= previous) return;
        Clip clip = _clips[sequence];
        int budget = MaxCuesPerTick;
        foreach (Cue cue in clip.Cues)
        {
            if (!clip.Looping || clip.Span <= 0)
            {
                if (cue.At > previous && cue.At <= now && budget-- > 0) into.Add(cue);
                continue;
            }
            // After a stall a cue that came round more than once is one cue.
            double last = Math.Floor((now - cue.At) / clip.Span) * clip.Span + cue.At;
            if (last >= cue.At && last > previous && budget-- > 0) into.Add(cue);
        }
    }
}
