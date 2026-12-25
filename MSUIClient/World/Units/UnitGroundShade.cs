using System.Numerics;
using System.Runtime.InteropServices;

namespace MSUIClient.World.Units;

/// <summary>Each unit's sun intensity (<see cref="UnitGroundShadeLaw"/>), sampled where it stands and
/// eased over time. A unit at rest costs a dictionary lookup.</summary>
public sealed class UnitGroundShade
{
    private struct Entry
    {
        public Vector3 Feet;
        public float Intensity;
        public bool Shadowed, OnBuilding, Sampled;
        public int Version;
        public double SeenAt;
    }

    private readonly Dictionary<ulong, Entry> _entries = new();
    private readonly List<ulong> _prune = [];
    private double _now, _dt, _prunedAt;

    /// <summary>Painted shadow at a world position; null when that ground is not loaded.</summary>
    public Func<float, float, bool?>? PaintedShadow { get; set; }
    public Func<Vector3, bool>? OnBuilding { get; set; }

    /// <summary>1 by day, 0 at night or wherever the old light must stay.</summary>
    public float Day { get; private set; }
    public float SceneCurve { get; private set; } = 1f;
    public int WorldVersion { get; private set; }

    public void BeginFrame(double nowSeconds, float day, float sceneCurve, int worldVersion)
    {
        _dt = Math.Clamp(nowSeconds - _now, 0.0, 0.25);
        _now = nowSeconds;
        Day = day;
        SceneCurve = sceneCurve;
        WorldVersion = worldVersion;
        if (_now - _prunedAt <= 5.0) return;
        _prunedAt = _now;
        _prune.Clear();
        foreach (var (guid, e) in _entries)
            if (_now - e.SeenAt > 30.0) _prune.Add(guid);
        foreach (ulong guid in _prune) _entries.Remove(guid);
    }

    public Vector2 For(ulong guid, Vector3 feet, bool indoors)
    {
        if (Day <= 0f) return Vector2.Zero;
        ref Entry e = ref CollectionsMarshal.GetValueRefOrAddDefault(_entries, guid, out bool exists);
        if (!e.Sampled || e.Version != WorldVersion || Vector3.DistanceSquared(e.Feet, feet) > 0.25f)
        {
            bool? shadow = PaintedShadow?.Invoke(feet.X, feet.Y);
            e.Shadowed = shadow == true;
            // Only a unit over painted shadow needs the floor ray that can overrule it.
            e.OnBuilding = e.Shadowed && OnBuilding?.Invoke(feet) == true;
            e.Feet = feet;
            e.Version = WorldVersion;
            e.Sampled = shadow is not null || PaintedShadow is null;
        }
        float target = UnitGroundShadeLaw.Target(indoors, e.OnBuilding, e.Shadowed);
        // Coming back into view (or into the day) starts settled; only a change seen on screen eases.
        if (!exists || _now - e.SeenAt > 1.0) e.Intensity = target;
        else if (e.SeenAt != _now) e.Intensity = UnitGroundShadeLaw.Step(e.Intensity, target, (float)_dt);
        e.SeenAt = _now;
        return UnitGroundShadeLaw.Shader(e.Intensity, SceneCurve, Day);
    }

    public float IntensityOf(ulong guid) => _entries.TryGetValue(guid, out var e) ? e.Intensity : 1f;
}
