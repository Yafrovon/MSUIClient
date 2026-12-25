using System.Buffers;
using System.IO.Compression;
using System.Numerics;

namespace MSUIClient.Net;

// SMSG_UPDATE_OBJECT / SMSG_COMPRESSED_UPDATE_OBJECT decode, ported from
// benilla-protocol update_object/{mod,movement}.rs. The object list: a count +
// has-transport byte, then each entry's update-type, packed guid, optional
// movement block and sparse descriptor fields.

public enum ObjectTypeId : byte
{
    Object = 0, Item = 1, Container = 2, Unit = 3,
    Player = 4, GameObject = 5, DynamicObject = 6, Corpse = 7,
}

public enum UpdateKind : byte
{
    Values = 0, Movement = 1, CreateObject = 2, CreateObject2 = 3, OutOfRange = 4, Near = 5,
}

/// <summary>The pose (and, for a LIVING block, movement speeds) an update entry carries.</summary>
public sealed class MovementBlock
{
    public MovementInfo? Living; // complete create/movement state, including jump and pitch
    public Vector3? Position;
    public float Orientation;
    public float[]? Speeds;   // [walk, run, run_back, swim, swim_back, turn_rate]; null for non-living
    public TransportPose? Transport; // rider-local pose from a LIVING ON_TRANSPORT tail
    public uint? TransportProgress;  // transport GO path-domain clock (UPDATE_FLAG_TRANSPORT)
    public CreateSpline? Spline;
    public ulong? MeleeTarget; // UPDATEFLAG_MELEE_ATTACKING carries the current victim

    // MovementBlock update_flag bits.
    private const byte TRANSPORT = 0x02, MELEE_ATTACKING = 0x04, HIGH_GUID = 0x08, ALL = 0x10, LIVING = 0x20, HAS_POSITION = 0x40;
    // Movement flags (in a LIVING block's inner flags word).
    private const uint MF_ON_TRANSPORT = 0x02000000, MF_SWIMMING = 0x200000, MF_JUMPING = 0x2000,
                       MF_SPLINE_ENABLED = 0x400000, MF_SPLINE_ELEVATION = 0x04000000;
    private const uint SPLINE_FINAL_POINT = 0x10000, SPLINE_FINAL_TARGET = 0x20000, SPLINE_FINAL_ANGLE = 0x40000;
    private const byte SELF = 0x01;

    /// <summary>UPDATEFLAG_SELF: the server says this create is the receiving session's own body.</summary>
    public bool IsSelf;

    public static MovementBlock Read(PacketReader r)
    {
        byte updateFlag = r.ReadU8();
        var mb = new MovementBlock { IsSelf = (updateFlag & SELF) != 0 };

        if ((updateFlag & LIVING) != 0)
        {
            MovementInfo living = MovementInfo.Read(r);
            mb.Living = living;
            uint flags = living.Flags;
            mb.Position = living.Position;
            mb.Orientation = living.Orientation;
            mb.Transport = living.Transport;

            var s = new float[6];
            for (int i = 0; i < 6; i++) s[i] = r.ReadF32();
            mb.Speeds = s;

            if ((flags & MF_SPLINE_ENABLED) != 0)
            {
                uint sf = r.ReadU32();
                MonsterMoveFacing facing = MonsterMoveFacing.None;
                // Three separate reads in the 1.12 client's order; the last one set wins. VMaNGOS
                // never sets more than one (MoveSplineFlag::EnableFacing* clears the others).
                if ((sf & SPLINE_FINAL_POINT) != 0) facing = MonsterMoveFacing.ToSpot(r.ReadVector3());
                if ((sf & SPLINE_FINAL_TARGET) != 0) facing = MonsterMoveFacing.ToTarget(r.ReadU64());
                if ((sf & SPLINE_FINAL_ANGLE) != 0) facing = MonsterMoveFacing.ToAngle(r.ReadF32());
                uint timePassedMs = r.ReadU32();
                uint durationMs = r.ReadU32();
                uint id = r.ReadU32();
                uint nodes = r.ReadU32();
                var pathNodes = new List<Vector3>((int)Math.Min(nodes, (uint)(r.Remaining / 12)));
                for (uint n = 0; n < nodes; n++) pathNodes.Add(r.ReadVector3());
                r.ReadVector3();                             // duplicated final destination

                // vmangos' raw control array is [phantom, p0, ..., pn, tail]. Only the
                // inner range is walkable; fewer than four controls cannot hold a path.
                bool cyclic = (sf & 0x10_0000) != 0;
                if (pathNodes.Count >= (cyclic ? 5 : 4))
                    mb.Spline = new CreateSpline(
                        pathNodes.GetRange(1, pathNodes.Count - (cyclic ? 3 : 2)).ToArray(),
                        id, timePassedMs, durationMs,
                        Flying: (sf & 0x200) != 0,
                        Cyclic: cyclic, Facing: facing, Falling: (sf & 2) != 0);
            }
        }
        else if ((updateFlag & HAS_POSITION) != 0)
        {
            mb.Position = r.ReadVector3();
            mb.Orientation = r.ReadF32();
        }

        if ((updateFlag & HIGH_GUID) != 0) r.ReadU32();
        if ((updateFlag & ALL) != 0) r.ReadU32();
        if ((updateFlag & MELEE_ATTACKING) != 0) mb.MeleeTarget = r.ReadPackedGuid();
        if ((updateFlag & TRANSPORT) != 0) mb.TransportProgress = r.ReadU32();

        return mb;
    }
}

/// <summary>A spline already in progress when a unit's create block enters interest range.</summary>
public sealed record CreateSpline(
    Vector3[] Path, uint Id, uint TimePassedMs, uint DurationMs, bool Flying, bool Cyclic,
    MonsterMoveFacing Facing = default, bool Falling = false);

public sealed class ObjectUpdate
{
    public UpdateKind Kind;
    public ulong Guid;
    public ObjectTypeId Type;         // create only
    public MovementBlock? Movement;   // movement / create
    public ObjectFields? Fields;      // values / create
    public List<ulong>? Guids;        // out-of-range / near
}

/// <summary>
/// Reusable segmented destination for login-burst parses. A normal List grows
/// one contiguous reference array onto the LOH once a burst crosses roughly
/// ten thousand entries; fixed 4K chunks stay small and are retained for the
/// next packet.
/// </summary>
public sealed class ObjectUpdateBuffer
{
    private const int ChunkSize = 4_096;
    private readonly List<ObjectUpdate[]> _chunks = [];
    public int Count { get; private set; }

    /// <summary>
    /// Why the parse stopped early, or null for a whole packet. The blocks before the damage are in
    /// the buffer and are good; blocks carry no length, so the ones after it cannot be found.
    /// </summary>
    public string? Fault { get; internal set; }

    public ObjectUpdateBuffer(int capacity = 0) => EnsureCapacity(capacity);

    public ObjectUpdate this[int index]
    {
        get
        {
            if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
            return _chunks[index / ChunkSize][index % ChunkSize];
        }
    }

    public void Add(ObjectUpdate update)
    {
        EnsureCapacity(Count + 1);
        _chunks[Count / ChunkSize][Count % ChunkSize] = update;
        Count++;
    }

    public void Clear()
    {
        int remaining = Count;
        for (int chunk = 0; remaining > 0; chunk++)
        {
            int used = Math.Min(remaining, ChunkSize);
            Array.Clear(_chunks[chunk], 0, used);
            remaining -= used;
        }
        Count = 0;
        Fault = null;
    }

    public void EnsureCapacity(int capacity)
    {
        int requiredChunks = (capacity + ChunkSize - 1) / ChunkSize;
        while (_chunks.Count < requiredChunks) _chunks.Add(new ObjectUpdate[ChunkSize]);
    }
}

public static class UpdateObjectParser
{
    public static ObjectUpdateBuffer Parse(byte[] body, ObjectUpdateBuffer? destination = null)
        => Parse(body, 0, body.Length, destination);

    private static ObjectUpdateBuffer Parse(
        byte[] body, int offset, int length, ObjectUpdateBuffer? destination)
    {
        var r = new PacketReader(body, offset, length);
        uint count = r.ReadU32();
        r.ReadU8();                    // has_transport (ignored)
        // The count is only a hint for the capacity: the body cannot hold more blocks than this.
        int hint = (int)Math.Min(count, (uint)(r.Remaining / SmallestBlockBytes));
        var list = destination ?? new ObjectUpdateBuffer(Math.Min(hint, 10_000));
        list.Clear();
        list.EnsureCapacity(hint);
        for (uint i = 0; i < count; i++)
        {
            int blockStart = r.Position;
            try
            {
                if (ReadBlock(r, list)) continue;
                list.Fault = $"unknown update type in block {i + 1}/{count} at byte {blockStart - offset}";
            }
            catch (Exception ex) when (ex is EndOfStreamException or InvalidDataException or
                                       ArgumentException or IndexOutOfRangeException)
            {
                list.Fault = $"block {i + 1}/{count} at byte {blockStart - offset}: {ex.Message}";
            }
            return list;
        }
        return list;
    }

    /// <summary>Type byte, packed guid mask and an empty field mask: no block is shorter.</summary>
    private const int SmallestBlockBytes = 3;

    /// <summary>One block into the list. False: a type we do not know, so the rest is not aligned.</summary>
    private static bool ReadBlock(PacketReader r, ObjectUpdateBuffer list)
    {
            var kind = (UpdateKind)r.ReadU8();
            switch (kind)
            {
                case UpdateKind.Values:
                    list.Add(new ObjectUpdate { Kind = kind, Guid = r.ReadPackedGuid(), Fields = ObjectFields.Read(r) });
                    break;
                case UpdateKind.Movement:
                    list.Add(new ObjectUpdate { Kind = kind, Guid = r.ReadPackedGuid(), Movement = MovementBlock.Read(r) });
                    break;
                case UpdateKind.CreateObject:
                case UpdateKind.CreateObject2:
                {
                    ulong guid = r.ReadPackedGuid();
                    var type = (ObjectTypeId)r.ReadU8();
                    var mb = MovementBlock.Read(r);
                    var fields = ObjectFields.Read(r).AsCreated();
                    list.Add(new ObjectUpdate { Kind = kind, Guid = guid, Type = type, Movement = mb, Fields = fields });
                    break;
                }
                case UpdateKind.OutOfRange:
                case UpdateKind.Near:
                    list.Add(new ObjectUpdate { Kind = kind, Guids = ReadGuidList(r) });
                    break;
                default:
                    return false;
            }
            return true;
    }

    /// <summary>
    /// The largest inflated update we accept. The core splits its update packets long before this; a
    /// bigger claim is a damaged size word and must not decide how much memory we ask for.
    /// </summary>
    public const int MaxInflatedBytes = 16 * 1024 * 1024;

    /// <summary>
    /// A packet at or under this many (inflated) bytes parses in well under a millisecond, so the
    /// network pump reads and applies it in place instead of waiting a frame for the worker.
    /// </summary>
    public const int InlineBytes = 32 * 1024;

    /// <summary>Whether the pump may parse this body on the game thread (<see cref="InlineBytes"/>).</summary>
    public static bool ParsesInline(byte[] body, bool compressed)
    {
        if (!compressed) return body.Length <= InlineBytes;
        return body.Length >= 4 && body.Length <= InlineBytes &&
            BitConverter.ToUInt32(body, 0) <= InlineBytes;
    }

    public static ObjectUpdateBuffer ParseCompressed(
        byte[] body, ObjectUpdateBuffer? destination = null)
    {
        var r = new PacketReader(body);
        int decompressedSize = (int)r.ReadU32();
        if (decompressedSize is <= 0 or > MaxInflatedBytes)
            throw new InvalidDataException($"invalid object-update size {(uint)decompressedSize}");

        byte[] scratch = ArrayPool<byte>.Shared.Rent(decompressedSize);
        try
        {
            int written = Inflate(body, r.Position, r.Remaining, scratch, decompressedSize, out string? damage);
            if (written < 5) throw new InvalidDataException(damage ?? "object-update is empty");
            ObjectUpdateBuffer list = Parse(scratch, 0, written, destination);
            // A damaged stream still gives every block that inflated before the damage.
            if (damage is not null) list.Fault = damage + (list.Fault is null ? "" : "; " + list.Fault);
            return list;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
        }
    }

    private static List<ulong> ReadGuidList(PacketReader r)
    {
        uint count = r.ReadU32();
        var guids = new List<ulong>((int)Math.Min(count, (uint)r.Remaining));
        for (uint i = 0; i < count; i++) guids.Add(r.ReadPackedGuid());
        return guids;
    }

    private static int Inflate(
        byte[] compressed, int offset, int length, byte[] destination, int expectedSize, out string? damage)
    {
        damage = null;
        using var input = new MemoryStream(compressed, offset, length, writable: false);
        using var z = new ZLibStream(input, CompressionMode.Decompress);
        int written = 0;
        while (written < expectedSize)
        {
            int read;
            try { read = z.Read(destination, written, expectedSize - written); }
            catch (InvalidDataException ex)
            {
                damage = $"object-update stream damaged after {written} of {expectedSize} byte(s): {ex.Message}";
                return written;
            }
            if (read == 0) break;
            written += read;
        }
        if (written != expectedSize)
            damage = $"object-update inflated to {written} byte(s), expected {expectedSize}";
        return written;
    }
}
