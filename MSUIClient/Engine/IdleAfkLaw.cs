namespace MSUIClient.Engine;

/// <summary>
/// When a player who stopped touching the keyboard and the mouse is marked AFK and sat down, after
/// the five minutes 1.12 allows. 1.12 also logs the character out after thirty; MSUI never does.
/// A body that plays on without its player (a bot at work, a raid, a scripted run) is never idle.
/// </summary>
public sealed class IdleAfkLaw
{
    public const long IdleMs = 300_000;

    /// <summary>What keeps the player from ever counting as idle.</summary>
    public readonly record struct Session(bool Enabled, bool InWorld, bool OwnBody, bool CommandView,
        bool LeadsBots, bool Raid, bool Creator, bool Scripted)
    {
        public bool MayIdle => Enabled && InWorld && OwnBody && !CommandView && !LeadsBots && !Raid &&
            !Creator && !Scripted;
    }

    public readonly record struct Body(bool Standing, bool InCombat, bool Mounted, bool SelfMoving,
        bool OnTaxi, bool Dead, bool Afk);

    private long _since;
    private bool _marked, _sat;

    /// <summary>
    /// What to do now. Each is asked once per stretch without input: an AFK message sent twice would
    /// switch AFK off again. Time in a session that may not idle does not count.
    /// </summary>
    public (bool MarkAfk, bool Sit) Step(in Session session, in Body body, long lastInputMs, long nowMs)
    {
        if (!session.MayIdle || lastInputMs > _since)
        {
            _since = session.MayIdle ? lastInputMs : nowMs;
            _marked = _sat = false;
        }
        if (!session.MayIdle || nowMs - _since <= IdleMs || body.Dead) return default;
        bool mark = !_marked && !body.Afk && !body.OnTaxi;
        bool sit = !_sat && body.Standing && !body.InCombat && !body.Mounted && !body.SelfMoving && !body.OnTaxi;
        _marked |= mark || body.Afk;
        _sat |= sit;
        return (mark, sit);
    }

    /// <summary>Every probe, showcase and harness of this client is started through an MSUI_ variable.</summary>
    public static bool IsHarnessVariable(string name) =>
        name.StartsWith("MSUI_", StringComparison.OrdinalIgnoreCase);
}
