using System.Numerics;
using MSUIClient.Formats;

namespace MSUIClient.World.Units;

public enum SpellFlightPath
{
    Straight, HookLeft, HookRight, Lob, Weave, Corkscrew, Overhead, Sweep,
    ForgeRight, ForgeLeft, BowRight, BowLeft,
    ForgeAbove, BowAbove, Orrery, Watcher, Antlers, Wings, Knives
}

/// <summary>
/// Pure vanilla missile decisions: release marker/finish fallback, fixed GO-time deadline,
/// arrive-on-time homing, and the roll-free parsed-model-to-world flight frame.
/// </summary>
public static class SpellMissileLaw
{
    public const float MissingAnimationWaitSeconds = .25f;
    public static readonly string[] ReleaseIdentifiers = ["$CSL", "$CSR", "$CST", "$BWR"];
    public static readonly string[] MarkerFallbacks = ["$CSL", "$CSR", "$CST"];

    public readonly record struct Release(float DelaySeconds, bool StrictlyAfterDelay,
        bool UsesMarker, ushort Bone, Vector3 Position, string Identifier);

    public readonly record struct Motion(Vector3 Position, Vector3 Direction,
        double RemainingSeconds, bool Arrived);

    // The M2 internal name survives renaming the model file during publication.
    // Older clients still fly this ordinary missile along the original line.
    public static SpellFlightPath AuthoredPath(string? modelName) => modelName switch
    {
        "sketch_cast_HookLeft" => SpellFlightPath.HookLeft,
        "sketch_cast_HookRight" => SpellFlightPath.HookRight,
        "sketch_cast_Lob" => SpellFlightPath.Lob,
        "sketch_cast_Weave" => SpellFlightPath.Weave,
        "sketch_cast_Corkscrew" => SpellFlightPath.Corkscrew,
        "sketch_cast_Overhead" => SpellFlightPath.Overhead,
        "sketch_cast_Sweep" => SpellFlightPath.Sweep,
        "sketch_cast_ForgeRight" => SpellFlightPath.ForgeRight,
        "sketch_cast_ForgeLeft" => SpellFlightPath.ForgeLeft,
        "sketch_cast_BowRight" => SpellFlightPath.BowRight,
        "sketch_cast_BowLeft" => SpellFlightPath.BowLeft,
        "sketch_cast_ForgeAbove" or RifleCast => SpellFlightPath.ForgeAbove,
        "sketch_cast_BowAbove" => SpellFlightPath.BowAbove,
        "sketch_cast_Orrery" => SpellFlightPath.Orrery,
        "sketch_cast_Watcher" => SpellFlightPath.Watcher,
        "sketch_cast_Antlers" => SpellFlightPath.Antlers,
        "sketch_cast_Wings" => SpellFlightPath.Wings,
        "sketch_cast_Knives" => SpellFlightPath.Knives,
        _ => SpellFlightPath.Straight
    };

    public static bool IsSwing(SpellFlightPath path) => path is SpellFlightPath.Overhead or SpellFlightPath.Sweep;

    public static bool IsProjection(SpellFlightPath path) => IsHunter(path) || path is SpellFlightPath.Orrery or
        SpellFlightPath.Watcher or SpellFlightPath.Antlers or SpellFlightPath.Wings;
    public static bool IsHunter(SpellFlightPath path) => IsBow(path) || path is SpellFlightPath.ForgeRight or
        SpellFlightPath.ForgeLeft or SpellFlightPath.ForgeAbove;
    public static bool IsBow(SpellFlightPath path) => path is SpellFlightPath.BowLeft or SpellFlightPath.BowRight or SpellFlightPath.BowAbove;
    public static bool IsAbove(SpellFlightPath path) => path is SpellFlightPath.ForgeAbove or SpellFlightPath.BowAbove;
    public static bool OnLeft(SpellFlightPath path) => path is SpellFlightPath.BowLeft or SpellFlightPath.ForgeLeft;
    public const float ProjectionBeat = .52f;
    // Build 5875 releases at the end of AttackRifle on our reference caster.
    // The named clip lets MSUI compress this extra wind-up without retiming old designs.
    public const string RifleCast = "sketch_cast_ForgeAbove_Rifle";
    public const string RifleMissile = "sketch_missile_ForgeAbove_v1";
    public const string BowMissile = "sketch_missile_BowAbove_v1";
    public const float RifleBeat = 1f;

    // MSUI already launches from the aimed muzzle. Restore the donor's loop
    // before building the animator or the baked launch would be applied twice.
    public static void UseLiveOrigin(M2Model model, byte[]? data = null)
    {
        if (model.Bones.Count == 0) return;
        // Source and endpoint are both available here. Replace only the
        // constant stock aim, leaving the animated pieces under it intact.
        if (IsHunter(AuthoredPath(model.Name)) && model.Bones[0].Rotation.Keys.Count == 1)
            model.Bones[0].Rotation = new();
        bool bow = model.Name == BowMissile && model.Bones.Count == 7;
        if (model.Sequences.Count != 1 || (!bow && model.Name != RifleMissile)) return;
        if (bow)
        {
            // HunterMissile keeps the original InFlight record after Stand.
            // Only expose it for this tagged clone, never for ordinary M2s.
            if (data is not { Length: >= 324 }) return;
            uint seq = BitConverter.ToUInt32(data, 32);
            if (seq < 324 || seq > data.Length - 136 ||
                BitConverter.ToUInt32(data, (int)seq + 68) != SpellEffectPlaybackLaw.InFlightAnimationId) return;
            model.Sequences.Clear();
            M2Reader.ParseSequences(data, 2, seq, model);
            model.Bones[0].Flags = 0;
            for (int i = 1; i <= 5; i++) model.Bones[i].ParentBone = -1;
        }
        model.Bones[0].Translation = new();
        var clip = model.Sequences[0];
        clip.EndTimestamp = clip.StartTimestamp + (bow ? 167u : 1000u);
        clip.Flags = 0;
    }
    // Fast or short casts compress the wind-up. The flash and bowstring
    // still release with the projectile, then fade at their normal rate.
    public static double ProjectionDelay(double duration) => Math.Clamp(duration * .72, 0, ProjectionBeat);
    public static double ProjectionAge(double age, double delay, string? clip = null)
    {
        double beat = clip == RifleCast ? RifleBeat : ProjectionBeat;
        return age < delay ? age / delay * beat : beat + (age - delay);
    }
    public static float ProjectionTip(SpellFlightPath path) => IsHunter(path) ? (IsBow(path) ? 1.55f : 3.65f) : .54f;

    // A vanilla cast kit has no target transform. Sight the static model and
    // the missile against the SAME point in caster-local Z-up coordinates.
    public const float StockAimRange = 14;
    public static readonly Vector3 StockAimTarget = new(StockAimRange, 0, .85f);
    public static Quaternion StockAim(SpellFlightPath path)
    {
        if (!IsHunter(path)) return Quaternion.Identity;
        var line = StockAimTarget - ProjectionOffset(path);
        return Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.Atan2(line.Y, line.X)) *
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-line.Z, new Vector2(line.X, line.Y).Length()));
    }

    // Unaimed offset in the M2 file frame (forward, left, up).
    public static Vector3 ProjectionOffset(SpellFlightPath path)
    {
        bool behind = IsAbove(path) || !IsHunter(path);
        float height = path switch
        {
            SpellFlightPath.ForgeAbove => 3.23f,
            SpellFlightPath.BowAbove => 3.65f,
            SpellFlightPath.Wings => 3.06f,
            SpellFlightPath.Antlers => 3.39f,
            SpellFlightPath.Watcher or SpellFlightPath.Orrery => 4.07f,
            _ => IsBow(path) ? 3.15f : 2.54f
        };
        float offset = behind ? (IsBow(path) ? -1.02f : -.52f) : IsBow(path) ? 1.25f : .92f;
        return new(offset, behind ? 0 : OnLeft(path) ? 1.65f : -1.65f, height);
    }

    // The cast and its light bolt share this coordinate frame. The silhouette
    // stays with the actor during the wind-up, then fades at the release point.
    public static Matrix4x4 ProjectionFrame(SpellFlightPath path, Vector3 feet, Vector3 target, float scale = 1)
    {
        var line = target - feet;
        line.Z = 0;
        var forward = line.LengthSquared() > .001f ? Vector3.Normalize(line) : Vector3.UnitX;
        var offset = ProjectionOffset(path);
        // Pull the shape back at close range so the shot never flies backwards.
        float forwardOffset = Math.Min(offset.X, line.Length() - ProjectionTip(path) * scale);
        var centre = feet + forward * forwardOffset + Vector3.Cross(Vector3.UnitZ, forward) * offset.Y + Vector3.UnitZ * offset.Z;
        return FlightTransform(centre, target - centre);
    }

    // Reusable two-point rig: contact at local zero, grip at -Y after M2 parsing.
    // Solve the full pose from the live sockets, never from a projectile position.
    public const float SwingGrip = 3.25f;
    public static Matrix4x4 SwingFrame(SpellFlightPath path, Vector3 hand, Vector3 target,
        float progress, float size)
    {
        float t = Math.Clamp(progress, 0, 1);
        static float Smooth(float x)
        {
            x = Math.Clamp(x, 0, 1);
            return x * x * (3 - 2 * x);
        }
        var forward = target - hand;
        float range = forward.Length();
        forward = range > .001f ? forward / range : Vector3.UnitX;
        var side = Vector3.Cross(MathF.Abs(forward.Z) < .99f ? Vector3.UnitZ : Vector3.UnitY, forward);
        side = Vector3.Normalize(side);
        bool sweep = path == SpellFlightPath.Sweep;
        var vertical = Vector3.Cross(forward, side);
        var axis = sweep ? Vector3.Normalize(vertical - side * 1.55f) : vertical;
        float lift = Smooth(t / .28f);
        float strike = Math.Clamp((t - .23f) / .77f, 0, 1);
        float turn = (.38f - .50f * lift) * (1 - strike) + MathF.PI * .5f * strike * strike;
        var up = axis * MathF.Cos(turn) + forward * MathF.Sin(turn);
        var front = forward * MathF.Cos(turn) - axis * MathF.Sin(turn);
        float seed = MathF.Min(.68f, .24f * range);
        float reach = seed + (range - seed) * Smooth(t);
        var centre = hand + up * reach;
        var right = Vector3.Cross(front, up);
        float grow = reach / SwingGrip;
        return Matrix4x4.CreateScale(grow * size, grow, grow * size) * new Matrix4x4(
            front.X, front.Y, front.Z, 0,
            up.X, up.Y, up.Z, 0,
            right.X, right.Y, right.Z, 0,
            centre.X, centre.Y, centre.Z, 1);
    }

    // Displace only the render frame. Homing and the server arrival deadline
    // still use the centre line. Both endpoints meet it exactly.
    public static Matrix4x4 CurvedFrame(SpellFlightPath path, Vector3 position, Vector3 direction,
        Vector3 launchLine, float progress)
    {
        float distance = launchLine.Length();
        if (distance < .01f || path == SpellFlightPath.Straight) return FlightTransform(position, direction);
        if (path == SpellFlightPath.Knives)
        {
            // A single missile deadline drives the whole fan, including short and long casts.
            float tFan = Math.Clamp(progress, 0, 1);
            float spread = .13f + .87f * MathF.Sin(MathF.PI * tFan);
            return Matrix4x4.CreateScale(1, spread, spread) *
                Matrix4x4.CreateRotationX(tFan * MathF.Tau) *
                FlightTransform(position + Vector3.UnitZ * (.55f * 4*tFan*(1-tFan)), direction);
        }
        var lateral = Vector3.Cross(Vector3.UnitZ, launchLine);
        lateral = lateral.LengthSquared() < .0001f ? Vector3.UnitY : Vector3.Normalize(lateral);
        float width = MathF.Min(distance * .37f, 6);
        Vector3 Offset(float t)
        {
            float arch = 4 * t * (1 - t);
            float angle = MathF.Tau * t;
            var up = Vector3.UnitZ;
            return width * arch * (path switch
            {
                SpellFlightPath.HookLeft => lateral + .26f * up,
                SpellFlightPath.HookRight => -lateral + .26f * up,
                SpellFlightPath.Lob => 1.28f * up,
                SpellFlightPath.Weave => .69f * MathF.Sin(angle) * lateral + .25f * up,
                SpellFlightPath.Corkscrew => .51f * (MathF.Sin(angle) * lateral + (1 - MathF.Cos(angle)) * up),
                _ => Vector3.Zero
            });
        }
        float t = Math.Clamp(progress, 0, 1);
        float left = MathF.Max(0, t - .002f), right = MathF.Min(1, t + .002f);
        var tangent = direction.LengthSquared() > .0001f ? Vector3.Normalize(direction) * distance : launchLine;
        return FlightTransform(position + Offset(t), tangent + (Offset(right) - Offset(left)) / (right - left));
    }

    /// <summary>
    /// A playing cast one-shot releases at its first authored release event. With no such event,
    /// its animation-finish edge flushes through the CSL/CSR/CST marker cascade. No requested
    /// animation launches immediately; a requested animation absent from this model uses the
    /// reference-port's 250 ms never-started backstop.
    /// </summary>
    public static Release ResolveRelease(M2Model? model, ushort? animationId)
    {
        if (model is null)
        {
            float unavailableDelay = animationId is { } unavailable && unavailable != 0
                ? MissingAnimationWaitSeconds : 0f;
            return new Release(unavailableDelay, unavailableDelay > 0f,
                false, 0, default, "");
        }

        int sequenceIndex = animationId is { } id && id != 0
            ? model.TryFindSequenceIndexByAnimationId(id) : -1;
        if (sequenceIndex >= 0)
        {
            M2Sequence sequence = model.Sequences[sequenceIndex];
            var fired = model.Events.SelectMany(e => e.Times
                    .Where(t => t >= sequence.StartTimestamp && t <= sequence.EndTimestamp)
                    .Select(t => (Event: e, Time: t)))
                .Where(x => ReleaseIdentifiers.Contains(x.Event.Identifier,
                    StringComparer.Ordinal))
                .OrderBy(x => x.Time)
                .FirstOrDefault();
            if (fired.Event is not null)
                return new Release(Math.Max(0f,
                        (fired.Time - sequence.StartTimestamp) / 1000f),
                    false, true, fired.Event.Bone, fired.Event.Position,
                    fired.Event.Identifier);

            float span = Math.Max(0f,
                (sequence.EndTimestamp - sequence.StartTimestamp) / 1000f);
            return Cascade(model, span);
        }

        float delay = animationId is { } requested && requested != 0
            ? MissingAnimationWaitSeconds : 0f;
        return Cascade(model, delay, delay > 0f);
    }

    private static Release Cascade(M2Model model, float delay, bool strictlyAfterDelay = false)
    {
        foreach (string identifier in MarkerFallbacks)
            if (model.Events.FirstOrDefault(e => e.Identifier == identifier) is { } marker)
                return new Release(delay, strictlyAfterDelay, true, marker.Bone,
                    marker.Position, identifier);
        return new Release(delay, strictlyAfterDelay, false, 0, default, "");
    }

    public static double RemainingAtRelease(float distance, float speed, double queuedSeconds)
        => speed > 0f && float.IsFinite(distance) && float.IsFinite(speed)
            ? distance / speed - Math.Max(0, queuedSeconds)
            : 0;

    /// <summary>Consume real elapsed time; missile movement is not particle simulation.</summary>
    public static Motion Advance(Vector3 position, Vector3 destination, Vector3 direction,
        double remainingSeconds, double elapsedSeconds)
    {
        double dt = double.IsFinite(elapsedSeconds) ? Math.Max(0, elapsedSeconds) : 0;
        if (remainingSeconds <= dt)
            return new Motion(position, direction, remainingSeconds, Arrived: true);
        if (dt == 0)
            return new Motion(position, direction, remainingSeconds, Arrived: false);

        Vector3 gap = destination - position;
        Vector3 next = position + gap * (float)(dt / remainingSeconds);
        return new Motion(next, gap.LengthSquared() > 1e-8f ? gap : direction,
            remainingSeconds - dt, Arrived: false);
    }

    /// <summary>
    /// MSUI M2 data is parsed into Y-up model space. Authored +X points down the flight path,
    /// parsed +Y remains world-up-ish, and parsed +Z completes the roll-free right-handed frame.
    /// </summary>
    public static Matrix4x4 FlightTransform(Vector3 position, Vector3 direction)
    {
        Vector3 forward = direction.LengthSquared() > 1e-8f
            ? Vector3.Normalize(direction) : Vector3.UnitX;
        Vector3 referenceUp = MathF.Abs(Vector3.Dot(forward, Vector3.UnitZ)) > .98f
            ? Vector3.UnitY : Vector3.UnitZ;
        Vector3 side = Vector3.Normalize(Vector3.Cross(referenceUp, forward));
        Vector3 up = Vector3.Normalize(Vector3.Cross(forward, side));
        Vector3 parsedZ = -side;
        return new Matrix4x4(
            forward.X, forward.Y, forward.Z, 0f,
            up.X, up.Y, up.Z, 0f,
            parsedZ.X, parsedZ.Y, parsedZ.Z, 0f,
            position.X, position.Y, position.Z, 1f);
    }
}
