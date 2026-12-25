using System.Numerics;
using MSUIClient.Net;

namespace MSUIClient.World.Units;

// Streamed units easing in and out. The entity store stays the only truth about who is here: a
// departing unit is a picture kept by this renderer alone, so it has no pick pose, no nameplate,
// no sounds and no lifecycle record.
public sealed partial class CreatureRenderer
{
    private readonly record struct Departure(WorldEntity Entity, long StartedMs, float StartAlpha);

    private readonly Dictionary<ulong, Departure> _departures = [];
    private readonly List<ulong> _departureScratch = [];
    /// <summary>Units whose last draw blended with what was behind them; they draw after the rest.</summary>
    private readonly HashSet<ulong> _blendedUnits = [];
    private readonly Dictionary<ulong, float> _lastUnitAlpha = [];
    private bool _worldShown;
    private long _worldShownMs = long.MaxValue;
    private long _frameMs;

    /// <summary>The "fade models in" setting (Detail). Off: units appear and vanish at once.</summary>
    public bool AppearFade { get; set; } = true;

    /// <summary>False while a loading screen covers the world. Units streamed in behind it do not ease in.</summary>
    public bool WorldShown
    {
        get => _worldShown;
        set
        {
            if (value == _worldShown) return;
            _worldShown = value;
            _worldShownMs = value ? MovementInfo.ClientUptimeMs() : long.MaxValue;
            _departures.Clear();
        }
    }

    /// <summary>
    /// The server took this unit away. Keep its picture for the two-second fade when it was on
    /// screen; a unit nobody was looking at just goes.
    /// </summary>
    public void BeginDeparture(WorldEntity entity)
    {
        if (!_lastUnitAlpha.Remove(entity.Guid, out float alpha)) alpha = 1f;
        if (!AppearFade || !_worldShown || !entity.IsUnit || entity.Guid == SelfPlayerGuid ||
            !_spellPoses.ContainsKey(entity.Guid))
        {
            _blendedUnits.Remove(entity.Guid);
            return;
        }
        _departures[entity.Guid] = new Departure(entity, MovementInfo.ClientUptimeMs(), alpha);
    }

    /// <summary>Add the units still easing out to this frame's list and drop those that finished or returned.</summary>
    private void AppendDepartures(Vector3 eye)
    {
        _frameMs = MovementInfo.ClientUptimeMs();
        if (_departures.Count == 0) return;
        _departureScratch.Clear();
        foreach ((ulong guid, Departure departure) in _departures)
            if ((_frameMs - departure.StartedMs) / 1000f >= ModelFadeLaw.DurationSeconds ||
                departure.StartAlpha < ModelFadeLaw.MinimumStartAlpha)
                _departureScratch.Add(guid);
        foreach (ulong guid in _departureScratch) _blendedUnits.Remove(guid);
        foreach (WorldEntity unit in _orderedUnits)
            if (_departures.ContainsKey(unit.Guid)) _departureScratch.Add(unit.Guid);
        foreach (ulong guid in _departureScratch) _departures.Remove(guid);
        foreach (Departure departure in _departures.Values)
            if (Vector3.DistanceSquared(departure.Entity.Position, eye) <= AnimateDistance * AnimateDistance)
                _orderedUnits.Add(departure.Entity);
    }

    /// <summary>This frame's fade for one unit; <paramref name="departing"/> when it is only a picture.</summary>
    private float LifecycleAlpha(WorldEntity entity, out bool departing)
    {
        departing = _departures.TryGetValue(entity.Guid, out Departure departure) &&
            ReferenceEquals(departure.Entity, entity);
        if (departing)
            return ModelFadeLaw.TeardownAlpha((_frameMs - departure.StartedMs) / 1000f, departure.StartAlpha);
        float alpha = entity.IsCreature ? RespawnFadeAlpha(entity.Guid) : 1f;
        if (AppearFade)
            alpha = MathF.Min(alpha, ModelFadeLaw.ArrivalAlpha(_frameMs, entity.ArrivedMs, _worldShownMs));
        _lastUnitAlpha[entity.Guid] = alpha;
        return alpha;
    }

    /// <summary>
    /// Solid units near to far, so the depth buffer saves hidden pixels, then every unit with
    /// blended surfaces far to near, so what is seen through them is already on screen.
    /// </summary>
    private int CompareUnitDrawOrder(WorldEntity left, WorldEntity right)
    {
        bool blendedLeft = _blendedUnits.Contains(left.Guid), blendedRight = _blendedUnits.Contains(right.Guid);
        if (blendedLeft != blendedRight) return blendedLeft ? 1 : -1;
        int nearFirst = CompareUnitDistance(left, right);
        return blendedLeft ? -nearFirst : nearFirst;
    }

    private void NoteBlendedUnit(ulong guid, bool blended)
    {
        if (blended) _blendedUnits.Add(guid);
        else _blendedUnits.Remove(guid);
    }

    /// <summary>The hover and target lift: the scene's ambient, as the original samples it.</summary>
    private Vector3 HighlightLift => AmbientColor * AmbientIntensity;
}
