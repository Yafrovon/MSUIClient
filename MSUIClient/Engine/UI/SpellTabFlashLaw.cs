namespace MSUIClient.Engine.UI;

/// <summary>
/// The spellbook's "new spell in this tab" glow. A learned spell waits until the book is opened,
/// then its skill-line tab pulses, half a second in and half a second out, for thirty seconds, until
/// the tab is clicked or the book is closed.
/// </summary>
public sealed class SpellTabFlashLaw
{
    public const double FadeSeconds = .5;
    public const double DurationSeconds = 30;

    private readonly HashSet<uint> _spells = [];
    private ulong _body;
    private double _opened = -1;

    public bool Waiting => _spells.Count != 0;

    /// <summary>A spell the driven body learned. A new body starts with a clean book.</summary>
    public void Learned(ulong body, uint spellId)
    {
        if (body != _body) Clear();
        _body = body;
        _spells.Add(spellId);
    }

    public void Closed()
    {
        if (_opened >= 0) Clear();
    }

    private void Clear()
    {
        _spells.Clear();
        _opened = -1;
    }

    /// <summary>The learned spells still to be shown to this body, or none; starts the clock on the
    /// first frame of the open book.</summary>
    public IReadOnlyCollection<uint> Shown(ulong body, double now)
    {
        if (body != _body) Clear();
        if (_spells.Count == 0) return [];
        if (_opened < 0) _opened = now;
        if (now - _opened >= DurationSeconds) Clear();
        return _spells;
    }

    public void TabClicked(Func<uint, bool> onThisTab) => _spells.RemoveWhere(id => onThisTab(id));

    public float Alpha(double now)
    {
        if (_opened < 0) return 0;
        double phase = (now - _opened) % (FadeSeconds * 2);
        return (float)(phase < FadeSeconds ? phase / FadeSeconds : 2 - phase / FadeSeconds);
    }
}
