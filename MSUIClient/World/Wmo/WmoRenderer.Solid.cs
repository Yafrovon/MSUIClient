using System.Numerics;
using MSUIClient.Formats;
using MSUIClient.World.Collision;

namespace MSUIClient.World.Wmo;

/// <summary>What a body near a building needs to know: is it here yet, and can it be walked on yet.</summary>
public sealed partial class WmoRenderer
{
    /// <summary>Buildings of the resident tiles whose model was still loading when they were due.</summary>
    private readonly Dictionary<string, (string Path, Vector3 Min, Vector3 Max)> _awaited = [];

    private void NoteAwaited(string key, AdtTerrainReader.WmoInstance placement, bool waiting)
    {
        if (!waiting) { _awaited.Remove(key); return; }
        (Vector3 min, Vector3 max) = ModfBoxInWorld(placement, PlacementToWorld);
        _awaited[key] = (placement.ModelPath, min, max);
    }

    public bool AwaitsBuildings => _awaited.Count > 0;

    /// <summary>
    /// A late building has loaded: place what is due now. Each one is told of once, since its tile may
    /// have been left behind meanwhile. One that failed to load is forgotten.
    /// </summary>
    public bool AwaitedBuildingArrived()
    {
        if (_awaited.Count == 0) return false;
        bool arrived = false;
        foreach ((string key, var late) in _awaited)
        {
            if (!_models.TryGetValue(late.Path, out Model? model)) continue;
            _awaited.Remove(key);
            arrived |= model is not null;
        }
        return arrived;
    }

    /// <summary>
    /// A building of this place that is not solid yet: its model is still loading, or it stands
    /// there while the world is <paramref name="rebuilding"/> and <paramref name="solid"/> lacks it.
    /// </summary>
    public bool HasUnsolidBuilding(Vector3 min, Vector3 max, bool rebuilding, CollisionWorld? solid)
    {
        foreach (var late in _awaited.Values)
            if (Meets(late.Min, late.Max, min, max)) return true;
        if (!rebuilding) return false;
        foreach (Instance instance in _instances)
            if (instance.DynamicGuid == 0 && Meets(instance.WorldMin, instance.WorldMax, min, max) &&
                instance.Model.CollisionTriangles.Length >= 3 &&
                solid?.HoldsPlacement(instance.Path, instance.Transform.Translation) != true)
                return true;
        return false;
    }

    private static bool Meets(Vector3 aMin, Vector3 aMax, Vector3 bMin, Vector3 bMax) =>
        aMin.X <= bMax.X && aMax.X >= bMin.X && aMin.Y <= bMax.Y && aMax.Y >= bMin.Y &&
        aMin.Z <= bMax.Z && aMax.Z >= bMin.Z;
}
