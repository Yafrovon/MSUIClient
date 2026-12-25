using System.Numerics;

namespace MSUIClient.World.Sound;

/// <summary>The few things the pool asks of a mixer, so its decisions can be checked without one.</summary>
public interface ISceneryVoices
{
    /// <summary>Start a looping voice at silence; 0 when there is none to be had.</summary>
    long Start(uint kit);
    void SetMix(long voice, float gain, float pan);
    void Stop(long voice);
    bool IsLive(long voice);
    /// <summary>The voice is gone because its file cannot be played.</summary>
    bool FailedForGood(long voice);
}

/// <summary>
/// The looping sounds of placed objects: one voice per kit, at its nearest source, and only the
/// four loudest at a time. A street of twenty lamps is one hum.
///
/// The sources change as the player walks, and a naive nearest-N list would restart sounds on
/// every step. So a sounding kit keeps its place until another is clearly louder, starts a little
/// inside the distance where it ends, leaves over three seconds, and picks its old voice up again
/// when it returns within them.
/// </summary>
public sealed class SceneryLoopPool(ISceneryVoices voices, Func<uint, SceneryLoopPool.Kit?> kits)
{
    public readonly record struct Kit(float Volume, float MinDistance, float Cutoff);

    public const int MaxSounding = 4;
    /// <summary>Sounding and fading together. The rest of the mixer's scenery slots are for
    /// one-shots.</summary>
    public const int MaxVoices = 6;
    public const float StartWithin = .9f;
    public const float IncumbentAdvantage = 1.5f;
    public const float FadeInSeconds = 1f, FadeOutSeconds = 3f;
    /// <summary>After losing its voice to a more important sound a kit waits this long.</summary>
    public const double RetrySeconds = 2;
    private const float SnapDistance = 10f;
    private const float FollowPerSecond = 6f;

    private sealed class Channel
    {
        public long Voice;
        public Kit Kit;
        public Vector3 Position, Target;
        public float Envelope;
        public bool Leaving;
        public (int Gain, int Pan) Sent = (-1, 0);
    }

    private readonly Dictionary<uint, Channel> _channels = [];
    private readonly Dictionary<uint, double> _retryAt = [];
    private readonly HashSet<uint> _unplayable = [];
    private double _lastUpdate = -1;

    public int VoiceCount => _channels.Count;
    public IEnumerable<uint> Sounding => _channels.Where(pair => !pair.Value.Leaving).Select(pair => pair.Key);

    /// <summary>Choose what should sound from the nearest source of each kit in range.</summary>
    public void Choose(double now, Vector3 listener, IEnumerable<(uint Kit, Vector3 Position)> sources)
    {
        var ranked = new List<(uint Id, Vector3 Position, Kit Kit, float Score)>();
        foreach ((uint id, Vector3 position) in sources)
        {
            if (_unplayable.Contains(id) || kits(id) is not { } kit) continue;
            bool playing = _channels.TryGetValue(id, out Channel? channel) && !channel.Leaving;
            float reach = playing ? kit.Cutoff : kit.Cutoff * StartWithin;
            if (Vector3.DistanceSquared(position, listener) >= reach * reach) continue;
            if (channel is null && _retryAt.TryGetValue(id, out double retry) && now < retry) continue;
            float loudness = SpatialAudioLaw.Gain(kit.Volume, kit.MinDistance, kit.Cutoff, position, listener);
            ranked.Add((id, position, kit, playing ? loudness * IncumbentAdvantage : loudness));
        }
        ranked.Sort(static (a, b) => b.Score != a.Score ? b.Score.CompareTo(a.Score) : a.Id.CompareTo(b.Id));

        foreach (Channel channel in _channels.Values) channel.Leaving = true;
        for (int i = 0; i < ranked.Count && i < MaxSounding; i++)
        {
            var (id, position, kit, _) = ranked[i];
            if (_channels.TryGetValue(id, out Channel? channel))
            {
                channel.Leaving = false;
                channel.Kit = kit;
                channel.Target = position;
                if (Vector3.DistanceSquared(channel.Position, position) > SnapDistance * SnapDistance)
                    channel.Position = position;
                continue;
            }
            if (_channels.Count >= MaxVoices) continue;
            long voice = voices.Start(id);
            if (voice == 0) { _retryAt[id] = now + RetrySeconds; continue; }
            _retryAt.Remove(id);
            _channels[id] = new() { Voice = voice, Kit = kit, Position = position, Target = position };
        }
    }

    /// <summary>Every frame: fades, distance and direction.</summary>
    public void Update(double now, Vector3 listener, float listenerYaw, float amp)
    {
        float delta = _lastUpdate < 0 ? 0f : (float)Math.Clamp(now - _lastUpdate, 0, .25);
        _lastUpdate = now;
        List<uint>? done = null;
        foreach (var (id, channel) in _channels)
        {
            if (!voices.IsLive(channel.Voice))
            {
                if (voices.FailedForGood(channel.Voice)) _unplayable.Add(id);
                else _retryAt[id] = now + RetrySeconds;
                (done ??= []).Add(id);
                continue;
            }
            channel.Envelope = channel.Leaving
                ? channel.Envelope - delta / FadeOutSeconds
                : MathF.Min(1f, channel.Envelope + delta / FadeInSeconds);
            if (channel.Leaving && channel.Envelope <= 0f)
            {
                voices.Stop(channel.Voice);
                (done ??= []).Add(id);
                continue;
            }
            channel.Position = Vector3.Lerp(channel.Position, channel.Target,
                MathF.Min(1f, delta * FollowPerSecond));
            float gain = SpatialAudioLaw.Gain(channel.Kit.Volume, channel.Kit.MinDistance,
                channel.Kit.Cutoff, channel.Position, listener);
            gain *= channel.Envelope * amp;
            float pan = SpatialAudioLaw.Pan(channel.Position, listener, listenerYaw);
            var mix = ((int)(gain * 1000f), (int)(pan * 100f));
            if (mix == channel.Sent) continue;
            channel.Sent = mix;
            voices.SetMix(channel.Voice, gain, pan);
        }
        if (done is not null) foreach (uint id in done) _channels.Remove(id);
    }

    public void StopAll()
    {
        foreach (Channel channel in _channels.Values) voices.Stop(channel.Voice);
        _channels.Clear();
        _retryAt.Clear();
        _lastUpdate = -1;
    }
}
