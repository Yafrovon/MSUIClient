using System.Buffers.Binary;
using System.Numerics;

namespace MSUIClient.Formats;

/// <summary>Where a cinematic camera stands, what it looks at, and its roll about that line.</summary>
public readonly record struct CinematicPose(Vector3 Eye, Vector3 Target, float Roll);

/// <summary>
/// The animated camera inside a <c>Cameras\*.m2</c> file: three spline tracks (eye, target, roll) over
/// the model's first sequence. The file has no picture, only the flight.
///
/// The camera record is 0x7c bytes: type, field of view, far, near, the eye track, its base point, the
/// target track, its base point, the roll track. A track's keys always carry a value with its in and out
/// tangent, whatever its interpolation says. The authored field of view is not used: 1.12 keeps the
/// world camera's own.
/// </summary>
public sealed class CinematicPath
{
    private readonly record struct Key(uint Time, Vector3 Value, Vector3 In, Vector3 Out);

    private readonly Key[] _eye, _target, _roll;
    private readonly int _eyeCurve, _targetCurve, _rollCurve;
    private readonly Vector3 _eyeBase, _targetBase;
    private readonly uint _start, _end;

    public double DurationSeconds => (_end - _start) / 1000.0;

    private CinematicPath(ReadOnlySpan<byte> file, int camera, uint start, uint end)
    {
        (_start, _end) = (start, end);
        (_eye, _eyeCurve) = ReadTrack(file, camera + 0x10, 3);
        _eyeBase = Vector(file, camera + 0x2C);
        (_target, _targetCurve) = ReadTrack(file, camera + 0x38, 3);
        _targetBase = Vector(file, camera + 0x54);
        (_roll, _rollCurve) = ReadTrack(file, camera + 0x60, 1);
    }

    /// <summary>Read the camera, or null when the file has none that moves for any time.</summary>
    public static CinematicPath? Parse(byte[] file)
    {
        try
        {
            if (file.Length < 0x12C || U32(file, 0) != 0x3032444D) return null;   // "MD20"
            uint sequences = U32(file, 0x1C), cameras = U32(file, 0x124);
            if (sequences == 0 || cameras == 0) return null;
            int sequence = checked((int)U32(file, 0x20));
            uint start = U32(file, sequence + 4), end = U32(file, sequence + 8);
            // Ten minutes is far past any authored flight: past it the file is not what it claims.
            if (end <= start || end - start > 600_000) return null;
            var path = new CinematicPath(file, checked((int)U32(file, 0x128)), start, end);
            return path._eye.Length > 0 || path._target.Length > 0 ? path : null;
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or OverflowException or
                                       IndexOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>The pose in the model's own space, <paramref name="seconds"/> into the flight. Before
    /// the first key and after the last the camera rests on that key.</summary>
    public CinematicPose Sample(double seconds)
    {
        double time = Math.Clamp(_start + seconds * 1000.0, _start, _end);
        return new CinematicPose(
            _eyeBase + Evaluate(_eye, _eyeCurve, time),
            _targetBase + Evaluate(_target, _targetCurve, time),
            Evaluate(_roll, _rollCurve, time).X);
    }

    /// <summary>The pose in the world: the model turned to the shot's facing at the shot's origin.</summary>
    public CinematicPose Sample(double seconds, in CinematicShot shot)
    {
        CinematicPose local = Sample(seconds);
        Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, shot.Facing);
        return new CinematicPose(
            shot.Origin + Vector3.Transform(local.Eye, turn),
            shot.Origin + Vector3.Transform(local.Target, turn), local.Roll);
    }

    private static Vector3 Evaluate(Key[] keys, int curve, double time)
    {
        if (keys.Length == 0) return Vector3.Zero;
        if (time <= keys[0].Time) return keys[0].Value;
        if (time >= keys[^1].Time) return keys[^1].Value;
        int low = 0, high = keys.Length - 1;
        while (high - low > 1)
        {
            int middle = (low + high) / 2;
            if (keys[middle].Time <= time) low = middle; else high = middle;
        }
        Key a = keys[low], b = keys[high];
        if (curve == 0 || b.Time <= a.Time) return a.Value;
        float t = (float)((time - a.Time) / (b.Time - a.Time)), s = 1f - t;
        return curve switch
        {
            2 => a.Value * (s * s * s) + a.Out * (3f * s * s * t) + b.In * (3f * s * t * t) +
                 b.Value * (t * t * t),
            3 => a.Value * ((2f * t - 3f) * t * t + 1f) + a.Out * (((t - 2f) * t + 1f) * t) +
                 b.In * ((t - 1f) * t * t) + b.Value * ((3f - 2f * t) * t * t),
            _ => Vector3.Lerp(a.Value, b.Value, t),
        };
    }

    private static (Key[] Keys, int Curve) ReadTrack(ReadOnlySpan<byte> file, int at, int width)
    {
        int curve = BinaryPrimitives.ReadUInt16LittleEndian(file[at..]);
        int times = checked((int)U32(file, at + 0x0C)), timesAt = checked((int)U32(file, at + 0x10));
        int values = checked((int)U32(file, at + 0x14)), valuesAt = checked((int)U32(file, at + 0x18));
        int count = Math.Min(times, values), stride = width * 12;
        if (count < 0 || count > file.Length / stride) throw new ArgumentOutOfRangeException(nameof(at));
        var keys = new Key[count];
        for (int i = 0; i < count; i++)
        {
            int value = checked(valuesAt + i * stride);
            keys[i] = width == 3
                ? new Key(U32(file, timesAt + i * 4), Vector(file, value), Vector(file, value + 12),
                    Vector(file, value + 24))
                : new Key(U32(file, timesAt + i * 4), new Vector3(F32(file, value), 0f, 0f),
                    new Vector3(F32(file, value + 4), 0f, 0f), new Vector3(F32(file, value + 8), 0f, 0f));
        }
        return (keys, curve);
    }

    private static uint U32(ReadOnlySpan<byte> file, int at) =>
        BinaryPrimitives.ReadUInt32LittleEndian(file[at..]);
    private static float F32(ReadOnlySpan<byte> file, int at) =>
        BinaryPrimitives.ReadSingleLittleEndian(file[at..]);
    private static Vector3 Vector(ReadOnlySpan<byte> file, int at) =>
        new(F32(file, at), F32(file, at + 4), F32(file, at + 8));
}
