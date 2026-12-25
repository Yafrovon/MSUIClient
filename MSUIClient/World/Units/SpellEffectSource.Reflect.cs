using System.Numerics;
using MSUIClient.Formats;

namespace MSUIClient.World.Units;

public sealed partial class SpellEffectSource
{
    /// <summary>
    /// Fly a reflected projectile back from the point where it struck the reflector to its caster.
    /// It leaves at once and in a straight line: the body it leaves has made no cast.
    /// </summary>
    public void SpawnReturningMissile(ulong reflector, ulong caster, uint spell, string? path,
        ushort destinationAttachment, float speed, double now, Func<ulong, SpellUnitPose> unitPose,
        Action<ulong, uint, bool, byte> arrived, string? customTexture, Action? launched, Action? ended, float scale)
    {
        SpellUnitPose source = unitPose(reflector), home = unitPose(caster);
        if (!source.Found || !home.Found) return;
        Vector3 from = ResolveMissileDestination(source, destinationAttachment);
        Vector3 to = ResolveMissileDestination(home, destinationAttachment);
        double flight = SpellReflectLaw.FlightSeconds(Vector3.Distance(from, to), speed);
        if (flight <= 0) { arrived(caster, spell, false, 0); return; }
        Asset? asset = string.IsNullOrWhiteSpace(path) ? null : Load(path);
        _instances.Add(new Instance
        {
            Id = ++_nextId, Asset = asset, Unit = reflector, Spell = spell,
            Life = StageLife.SelfTerminating, Started = now, Ends = double.PositiveInfinity,
            Missile = true, Launched = true, LaunchedAt = now, ReleaseAt = now, LastMotionAt = now,
            Target = caster, DestinationAttachment = destinationAttachment,
            Position = from, Direction = to - from, LaunchOrigin = from, LaunchLine = to - from,
            Speed = speed, Remaining = flight, TravelSeconds = flight,
            Arrived = arrived, LaunchEvent = launched, EndEvent = ended,
            CustomTexture = customTexture, Scale = scale, Stage = "MISSILE",
            Playback = asset is null ? default : SpellEffectPlaybackLaw.Resolve(asset.Model, missile: true),
        });
        launched?.Invoke();
    }
}
