using MSUIClient.Formats;

namespace MSUIClient.World.Units;

/// <summary>
/// The authored variations of one animation. A model stores several sequences under one id, each with
/// a frequency and a link to the next; a roll walks that chain. Idle loops re-roll when their
/// repetitions are used up, which is what makes a guard look around, and one-shots roll at their start.
/// </summary>
public static class SequenceVariationLaw
{
    /// <summary>A roll is 15 bits wide; the frequencies of one chain add up to the same range.</summary>
    public const int RollMask = 0x7FFF;

    /// <summary>The next value of a small linear generator; only its upper bits are used by callers.</summary>
    public static uint Next(ref uint state)
    {
        state = unchecked(state * 214013u + 2531011u);
        return (state >> 16) & RollMask;
    }

    /// <summary>Walk the chain from its head: the first sequence whose share contains the roll. A roll
    /// beyond every share, a broken link or a loop in the data gives the head.</summary>
    public static int Pick(IReadOnlyList<M2Sequence> sequences, int head, uint roll)
    {
        if (head < 0 || head >= sequences.Count) return head;
        int remaining = (int)(roll & RollMask);
        int at = head;
        for (int steps = 0; steps < sequences.Count; steps++)
        {
            M2Sequence sequence = sequences[at];
            if (remaining < sequence.Frequency) return at;
            remaining -= sequence.Frequency;
            int next = sequence.NextVariation;
            if (next < 0 || next >= sequences.Count ||
                sequences[next].AnimationId != sequences[head].AnimationId) return head;
            at = next;
        }
        return head;
    }

    /// <summary>How many passes a looping sequence plays before the next roll.</summary>
    public static int Repeats(M2Sequence sequence, uint roll)
    {
        if (!sequence.IsLooping) return 1;   // a clip that holds its last frame has nothing to repeat
        long low = sequence.MinimumRepetitions, high = sequence.MaximumRepetitions;
        if (high < low) high = low;
        long count = low + ((roll & RollMask) * (high - low) >> 15);
        return (int)Math.Clamp(count, 1, 1000);
    }

    /// <summary>
    /// May this base animation wander? Never while fighting or casting. The gaits keep their one
    /// cycle: a stride that is swapped mid-run would pop the legs.
    /// </summary>
    public static bool Relaxed(int animationId, bool engaged, bool casting) =>
        !engaged && !casting && !ActionAnimationLaw.IsCombat(animationId) &&
        animationId is not (4 or 5 or 11 or 12 or 13 or 25 or 26 or 27 or 28 or 29
            or >= 37 and <= 45 or >= 51 and <= 54 or 92 or 93 or 119 or 135);
}

/// <summary>One body's place in the variations of its current base animation.</summary>
public sealed class VariationCursor
{
    private M2Animator.Clip? _head;
    private M2Animator.Clip? _current;
    private float _endsAt, _lastTime;
    private uint _random;

    public VariationCursor(ulong seed) => _random = unchecked((uint)(seed ^ (seed >> 32)) * 2654435761u + 1u);

    /// <summary>A fresh one-shot roll from this body's own sequence.</summary>
    public uint Roll() => SequenceVariationLaw.Next(ref _random);

    /// <summary>
    /// The clip to show for base animation <paramref name="head"/> at <paramref name="time"/>.
    /// <paramref name="restarted"/> tells the caller to start its clock at zero, because a different
    /// variation has begun.
    /// </summary>
    public M2Animator.Clip? Advance(M2Animator animator, M2Animator.Clip? head, float time,
        bool relaxed, out bool restarted)
    {
        restarted = false;
        if (head is null || !relaxed || !head.Looping || !animator.HasVariations(head))
        {
            restarted = _current is not null && !ReferenceEquals(_current, head) &&
                ReferenceEquals(_head, head);
            _head = head;
            _current = null;
            return head;
        }
        if (!ReferenceEquals(_head, head) || _current is null)
        {
            // Entering the animation always starts on its ordinary clip; the first roll follows.
            _head = head;
            _current = head;
            _lastTime = float.PositiveInfinity;
        }
        if (time < _lastTime)
        {
            // Just entered, or the clock was set back by a swing or a cast in between: count the
            // passes from here.
            _endsAt = (MathF.Floor(MathF.Max(0f, time) / _current.DurationSeconds) +
                animator.Repeats(_current, Roll())) * _current.DurationSeconds;
        }
        _lastTime = time;
        if (time < _endsAt) return _current;
        M2Animator.Clip next = animator.Variation(head, Roll());
        int passes = animator.Repeats(next, Roll());
        if (ReferenceEquals(next, _current))
        {
            _endsAt = MathF.Max(_endsAt, time) + passes * next.DurationSeconds;
            return next;
        }
        _current = next;
        _endsAt = passes * next.DurationSeconds;
        _lastTime = 0f;
        restarted = true;
        return next;
    }

    /// <summary>The variation on show, for a body whose clocks are stopped.</summary>
    public M2Animator.Clip? Held(M2Animator.Clip? head) =>
        ReferenceEquals(_head, head) && _current is not null ? _current : head;
}
