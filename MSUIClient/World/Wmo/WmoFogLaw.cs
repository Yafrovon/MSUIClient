using System.Numerics;
using MSUIClient.Formats;

namespace MSUIClient.World.Wmo;

/// <summary>The fog of the rooms the camera stands among, ready for the shaders.</summary>
public readonly record struct RoomFog(int InstanceId, Vector3 Color, float Start, float End);

/// <summary>
/// A building's own indoor fog (MFOG), as 1.12 chooses it. A building with a single record keeps the
/// outdoor fog; most do. Otherwise the first record is the building's default, and every record the
/// camera's room names that reaches the camera is blended over it, farthest first, by how deep the
/// camera is inside its radius. Records flagged 1 never take part.
/// </summary>
public static class WmoFogLaw
{
    /// <summary>The building's fog arrives and leaves over four seconds.</summary>
    public const float FadePerSecond = 0.25f;

    public readonly record struct Fog(Vector3 Color, float End, float StartScale);

    public static Fog? Select(IReadOnlyList<WmoFog> fogs, ReadOnlySpan<byte> roomFogs, Vector3 eyeLocal)
    {
        if (fogs.Count < 2) return null;
        Span<(float Distance, int Index)> near = stackalloc (float, int)[4];
        int count = 0;
        foreach (byte index in roomFogs)
        {
            if (index >= fogs.Count || count == near.Length || (fogs[index].Flags & 1) != 0) continue;
            float distance = Vector3.Distance(eyeLocal, fogs[index].Position);
            if (distance > fogs[index].Outer) continue;
            int at = count++;
            for (; at > 0 && near[at - 1].Distance < distance; at--) near[at] = near[at - 1];
            near[at] = (distance, index);
        }

        var fog = new Fog(fogs[0].Color, fogs[0].End, fogs[0].StartScale);
        for (int i = 0; i < count; i++)
        {
            WmoFog f = fogs[near[i].Index];
            float band = f.Outer - f.Inner;
            float weight = band > 0f ? Math.Clamp(1f - (near[i].Distance - f.Inner) / band, 0f, 1f) : 1f;
            fog = new Fog(Vector3.Lerp(fog.Color, f.Color, weight), fog.End + (f.End - fog.End) * weight,
                fog.StartScale + (f.StartScale - fog.StartScale) * weight);
        }
        return fog;
    }

    /// <summary>The blend between the outdoor fog and the building's. The end never passes
    /// <paramref name="drawLimit"/>, past which the world is not drawn at all: a farther end would
    /// show that edge.</summary>
    public static (Vector3 Color, float Start, float End) Mix(Vector3 sceneColor, float sceneStart,
        float sceneEnd, in Fog fog, float weight, float drawLimit)
    {
        float end = MathF.Min(fog.End, drawLimit);
        return (Vector3.Lerp(sceneColor, fog.Color, weight),
            sceneStart + (end * fog.StartScale - sceneStart) * weight,
            sceneEnd + (end - sceneEnd) * weight);
    }
}

/// <summary>Which building room something stands in, asked again only when it moves or the world
/// around it changes. Used while a building's fog is up, so the rest of the time it costs nothing.</summary>
public sealed class RoomMembership
{
    private readonly record struct Entry(Vector3 Feet, int Version, int InstanceId, int Group);
    private readonly Dictionary<ulong, Entry> _entries = new();
    private int _asked;

    public void BeginFrame()
    {
        _asked = 0;
        if (_entries.Count > 4096) _entries.Clear();
    }

    public bool InFog(WmoRenderer wmo, ulong guid, Vector3 feet, Func<float, float, float?>? terrain)
    {
        if (!_entries.TryGetValue(guid, out Entry e) || e.Version != wmo.ResidentVersion ||
            Vector3.DistanceSquared(e.Feet, feet) > 1f)
        {
            if (_asked >= 24 && e.Version != 0) return wmo.InRoomFog(e.InstanceId, e.Group);
            _asked++;
            var room = wmo.RoomUnder(feet, terrain?.Invoke(feet.X, feet.Y));
            e = new Entry(feet, wmo.ResidentVersion, room?.InstanceId ?? 0, room?.Group ?? -1);
            _entries[guid] = e;
        }
        return wmo.InRoomFog(e.InstanceId, e.Group);
    }
}
