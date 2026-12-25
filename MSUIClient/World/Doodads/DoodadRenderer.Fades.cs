using System.Numerics;
using MSUIClient.World.Units;

namespace MSUIClient.World.Doodads;

public sealed partial class DoodadRenderer
{
    /// <summary>A gameobject that is gone from the world and is still easing out of the picture.</summary>
    private readonly record struct Departure(
        ulong Key, Model Model, Instance Instance, float StartedAt, float StartAlpha);

    private readonly List<Departure> _departures = [];

    /// <summary>
    /// Take a dynamic placement out of the world and let its picture ease out. From this call on it
    /// has no key, no collision and no picking. Without appear fades, or behind the loading screen,
    /// it is removed at once.
    /// </summary>
    public bool FadeOutDynamic(ulong key)
    {
        if (!AppearFade || !WorldShown || !_dynamicByKey.Remove(key, out var entry))
            return RemoveDynamic(key);

        // Coming back into range is a new arrival and eases in again.
        _appearStartByKey.Remove($"go|{key:X16}");
        float startAlpha = ArrivalAlpha(entry.Instance);
        Depart(key, entry.Model, entry.Instance, startAlpha);
        for (int slot = 0; slot < 4; slot++)
            if (_dynamicArtKitParts.Remove((key, slot), out var part))
                Depart(key, part.Model, part.Instance, startAlpha);
        _dynamicArtKits.Remove(key);
        UpdateDepartures();
        return true;
    }

    private void Depart(ulong key, Model model, Instance instance, float startAlpha)
    {
        instance.LiveCollision = false;
        instance.CosmeticOnly = true;
        // A finished despawn animation stays on its last frame instead of falling back to rest.
        if (instance.OneShot is { } oneShot)
            instance.OneShot = oneShot with { DurationSeconds = oneShot.DurationSeconds * 0.999f };
        _departures.Add(new Departure(key, model, instance, NowSeconds, startAlpha));
    }

    private float ArrivalAlpha(Instance instance)
    {
        if (instance.AppearStart <= 0f) return 1f;
        float t = Math.Clamp(
            (NowSeconds - instance.AppearStart) / MathF.Max(AppearFadeSeconds, 0.0001f), 0f, 1f);
        return t * t * t;
    }

    /// <summary>The shader reads a negative appear start as "this alpha, right now".</summary>
    private void UpdateDepartures()
    {
        for (int i = _departures.Count - 1; i >= 0; i--)
        {
            Departure departure = _departures[i];
            float alpha = ModelFadeLaw.TeardownAlpha(
                NowSeconds - departure.StartedAt, departure.StartAlpha);
            if (alpha > 0f && AppearFade)
            {
                departure.Instance.AppearStart = -alpha;
                continue;
            }
            RemoveDynamicInstance(departure.Model, departure.Instance);
            _departures.RemoveAt(i);
        }
    }

    /// <summary>The object is back (or its key is placed anew): the old picture gives way.</summary>
    private void CancelDeparture(ulong key)
    {
        for (int i = _departures.Count - 1; i >= 0; i--)
        {
            if (_departures[i].Key != key) continue;
            RemoveDynamicInstance(_departures[i].Model, _departures[i].Instance);
            _departures.RemoveAt(i);
        }
    }

    private void CollectDepartingPoses()
    {
        foreach (Departure departure in _departures)
            if (departure.Instance.StateAnimation is not null || departure.Instance.OneShot is not null)
                _perInstanceModels.Add(departure.Model);
    }

    // ── blended draw order ──────────────────────────────────────────────────

    /// <summary>One model's blended batches, for one placement or for its whole visible set.</summary>
    private readonly record struct BlendedDraw(
        Model Model, Instance? Instance, uint InstanceCount, float DistanceSquared, int Order);

    private readonly List<BlendedDraw> _deferredBlended = [];

    private static readonly Comparison<BlendedDraw> FarBlendedFirst = static (a, b) =>
    {
        int byDistance = b.DistanceSquared.CompareTo(a.DistanceSquared);
        return byDistance != 0 ? byDistance : a.Order.CompareTo(b.Order);
    };

    private static readonly Comparison<InstanceData> FarInstanceFirst = static (a, b)
        => EyeDistanceSquared(b).CompareTo(EyeDistanceSquared(a));

    private static float EyeDistanceSquared(in InstanceData instance)
        => instance.Transform.Translation.LengthSquared();

    private void DeferBlended(Model model, Instance? instance, uint count, float distanceSquared)
        => _deferredBlended.Add(new BlendedDraw(
            model, instance, count, distanceSquared, _deferredBlended.Count));
}
