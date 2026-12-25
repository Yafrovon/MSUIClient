using System.Numerics;

namespace MSUIClient.World;

/// <summary>
/// The specks that hang in the water around a submerged eye: a box of them travels with the eye,
/// each one wrapping to the far side as it leaves, and a slow gust pushes the whole field. In
/// magma they are larger and only sink. Slime has none. Positions are relative to the eye, Z up.
/// </summary>
public sealed class UnderwaterMoteField
{
    public const int Count = 4000, DrawLimit = 666;
    public const float BoxEdge = 30f, BoxHalf = BoxEdge / 2f;
    public const float WaterSize = 1f / 36f, MagmaSize = 1f / 9f;
    private const float GustFrequency = 0.0125f, GustStrength = 0.005f, MagmaSink = -0.02f;

    public readonly record struct Mote(Vector3 Offset, float Edge, int Cell);

    private readonly Vector3[] _offsets = new Vector3[Count];
    private readonly float[] _edges = new float[Count];
    private readonly Random _random;
    private Vector3 _eye, _gustDirection = Vector3.UnitZ;
    private float _gustFrequency = GustFrequency, _gustAmplitude = GustStrength, _gustPhase;

    public UnderwaterMoteField(int seed = 7) => _random = new Random(seed);

    public EyeLiquid Liquid { get; private set; }
    public bool Active => Liquid is EyeLiquid.Water or EyeLiquid.Ocean or EyeLiquid.Magma;
    public Vector3 Offset(int index) => _offsets[index];
    public float Edge(int index) => _edges[index];

    public void Update(EyeLiquid liquid, Vector3 eye, float seconds)
    {
        bool entered = liquid != Liquid;
        Liquid = liquid;
        if (!Active) return;
        Vector3 travelled = _eye - eye;
        _eye = eye;
        if (entered || travelled.LengthSquared() > BoxEdge * BoxEdge)
        {
            Scatter();
            travelled = Vector3.Zero;
        }

        Vector3 shift = travelled + Gust(seconds);
        for (int i = 0; i < Count; i++)
        {
            Vector3 p = _offsets[i] + shift;
            _offsets[i] = new Vector3(Wrap(p.X), Wrap(p.Y), Wrap(p.Z));
        }
    }

    private static float Wrap(float v) => v > BoxHalf ? v - BoxEdge : v < -BoxHalf ? v + BoxEdge : v;

    private void Scatter()
    {
        float size = Liquid == EyeLiquid.Magma ? MagmaSize : WaterSize;
        for (int i = 0; i < Count; i++)
        {
            _offsets[i] = new Vector3(_random.NextSingle(), _random.NextSingle(), _random.NextSingle())
                          * BoxEdge - new Vector3(BoxHalf);
            _edges[i] = size * (0.5f + _random.NextSingle());
        }
    }

    private Vector3 Gust(float seconds)
    {
        if (Liquid == EyeLiquid.Magma) return new Vector3(0f, 0f, MagmaSink * seconds);
        _gustPhase += seconds;
        float turn = _gustPhase * _gustFrequency;
        if (turn > 0.5f)
        {
            // Half a sine per gust, so each one dies away before the next blows elsewhere.
            float heading = _random.NextSingle() * MathF.Tau, tilt = _random.NextSingle() * MathF.Tau;
            float level = MathF.Cos(tilt);
            var direction = new Vector3(level * MathF.Sin(heading), MathF.Sin(tilt),
                MathF.Abs(MathF.Cos(heading) * 0.25f));
            _gustDirection = direction.LengthSquared() > 1e-6f ? Vector3.Normalize(direction) : Vector3.UnitZ;
            _gustFrequency = (1f + _random.NextSingle()) * GustFrequency;
            _gustAmplitude = (1f + _random.NextSingle()) * GustStrength;
            _gustPhase = turn = 0f;
        }
        return _gustDirection * (MathF.Sin(turn * MathF.Tau) * _gustAmplitude * seconds * 60f);
    }

    /// <summary>The motes in front of the eye and inside its view, at most <see cref="DrawLimit"/>.
    /// <c>Cell</c> is column + 5 * row of the 5 by 5 atlas.</summary>
    public int Collect(Vector3 forward, Vector3 right, Vector3 up, float tanX, float tanY, Span<Mote> motes)
    {
        if (!Active) return 0;
        tanX = MathF.Max(tanX, 1f);
        tanY = MathF.Max(tanY, 1f);
        int limit = Math.Min(motes.Length, DrawLimit), drawn = 0;
        for (int i = 0; i < Count && drawn < limit; i++)
        {
            Vector3 p = _offsets[i];
            float depth = Vector3.Dot(p, forward);
            if (depth <= 0f || MathF.Abs(Vector3.Dot(p, right)) >= depth * tanX ||
                MathF.Abs(Vector3.Dot(p, up)) >= depth * tanY) continue;
            int cell = Liquid == EyeLiquid.Magma ? 10 + (i & 3) : (i & 3) + ((i >> 2) & 1) * 5;
            motes[drawn++] = new Mote(p, _edges[i], cell);
        }
        return drawn;
    }
}
