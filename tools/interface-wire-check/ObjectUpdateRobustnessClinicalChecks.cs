using System.IO.Compression;
using System.Numerics;
using MSUIClient;
using MSUIClient.Net;

/// <summary>Damaged SMSG_UPDATE_OBJECT bodies: bounded memory, and what came before the damage survives.</summary>
internal static class ObjectUpdateRobustnessClinicalChecks
{
    public static void Run()
    {
        // A lying block count asked for gigabytes.
        long before = GC.GetAllocatedBytesForCurrentThread();
        ObjectUpdateBuffer lying = UpdateObjectParser.Parse(Packet(0xFFFF_FFFF, w => Values(w, 1, 42)));
        long spent = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(lying.Count == 1 && lying[0].Fields?.Entry == 42 && lying.Fault is not null && spent < 1_000_000,
            $"a damaged block count allocated {spent} bytes or lost the good block");

        // One bad block: the ones before it stay, the reason is told, and the next packet starts clean.
        var buffer = new ObjectUpdateBuffer(4);
        UpdateObjectParser.Parse(Packet(3, w =>
        {
            Values(w, 1, 42);
            w.WriteU8((byte)UpdateKind.Values);
            w.WritePackedGuid(2);
            w.WriteU8(200);        // 200 mask words that are not there
        }), buffer);
        Check(buffer.Count == 1 && buffer.Fault?.Contains("block 2/3", StringComparison.Ordinal) == true,
            "a damaged second block lost the first one or was not reported");
        UpdateObjectParser.Parse(Packet(1, w => { w.WriteU8(77); w.WriteU32(0); }), buffer);
        Check(buffer.Count == 0 && buffer.Fault?.Contains("unknown", StringComparison.Ordinal) == true,
            "an unknown block type must be reported");
        UpdateObjectParser.Parse(Packet(1, w => Values(w, 1, 42)), buffer);
        Check(buffer.Count == 1 && buffer.Fault is null, "a whole packet still carried the last fault");

        // Out-of-range list with a lying count.
        lying = UpdateObjectParser.Parse(Packet(1, w =>
        {
            w.WriteU8((byte)UpdateKind.OutOfRange);
            w.WriteU32(0x7FFF_FFFF);
            w.WritePackedGuid(9);
        }));
        Check(lying.Count == 0 && lying.Fault is not null, "a damaged guid list was accepted");

        // The size word of a compressed packet decided the buffer size on its own.
        byte[] raw = Packet(2, w => { Values(w, 1, 42); Values(w, 2, 43); });
        byte[] body = Compress(raw, raw.Length);
        Check(UpdateObjectParser.ParseCompressed(body) is { Count: 2, Fault: null }, "a good compressed update failed");
        BitConverter.TryWriteBytes(body, 0x7FFF_FFFF);
        Throws(() => UpdateObjectParser.ParseCompressed(body), "a 2 GB size word was believed");
        // A stream shorter than announced still gives its blocks.
        Check(UpdateObjectParser.ParseCompressed(Compress(raw, raw.Length + 40)) is { Count: 2, Fault: not null },
            "a short compressed stream lost its blocks");

        // Monster move: a lying point count is refused without a large list.
        var move = new PacketWriter();
        move.WritePackedGuid(1);
        move.WriteVector3(Vector3.Zero);
        move.WriteU32(1);
        move.WriteU8(0);
        move.WriteU32(0);
        move.WriteU32(500);
        move.WriteU32(0xFFFF);
        move.WriteVector3(Vector3.One);
        before = GC.GetAllocatedBytesForCurrentThread();
        Throws(() => _ = MonsterMoveParser.Parse(move.ToArray()) ??
            throw new InvalidDataException("dropped"), "a damaged point count was accepted");
        Check(GC.GetAllocatedBytesForCurrentThread() - before < 100_000, "a damaged point count allocated a large path");

        // Small packets take the short way in; a large one, or one that says it is large, goes to the worker.
        Check(UpdateObjectParser.ParsesInline(raw, compressed: false) &&
              UpdateObjectParser.ParsesInline(Compress(raw, raw.Length), compressed: true) &&
              !UpdateObjectParser.ParsesInline(body, compressed: true) &&
              !UpdateObjectParser.ParsesInline(new byte[UpdateObjectParser.InlineBytes + 1], compressed: false) &&
              !UpdateObjectParser.ParsesInline([1, 2], compressed: true),
            "the inline/worker split is wrong");

        CheckFacingOrder();

        string pump = SourceText.Read(Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient", "GameLoop",
            "Scene", "GameLoop.Net.cs"));
        Check(pump.Contains("BeginObjectUpdate(body, packetOpcode == Op.SMSG_COMPRESSED_UPDATE_OBJECT", StringComparison.Ordinal) &&
              pump.Contains("if (parseStarted || worldBoundaryReached || _pendingObjectUpdates is not null) break;",
                  StringComparison.Ordinal),
            "the pump must take several small updates in one frame and never pass blocks that still wait");
    }

    /// <summary>Create-time final facing: every set flag has its own payload, or the rest of the block shifts.</summary>
    private static void CheckFacingOrder()
    {
        foreach (uint flag in new uint[] { 0x10000, 0x20000, 0x40000, 0x70000 })
        {
            ObjectUpdateBuffer list = UpdateObjectParser.Parse(Packet(1, w =>
            {
                w.WriteU8((byte)UpdateKind.CreateObject);
                w.WritePackedGuid(5);
                w.WriteU8((byte)ObjectTypeId.Unit);
                w.WriteU8(0x21);                         // living, and our own body
                w.WriteU32((uint)MovementFlags.SplineEnabled);
                w.WriteU32(1);
                w.WriteVector3(Vector3.Zero);
                w.WriteF32(0);
                w.WriteF32(0);
                for (int i = 0; i < 6; i++) w.WriteF32(1);
                w.WriteU32(flag);
                if ((flag & 0x10000) != 0) w.WriteVector3(new Vector3(1, 2, 3));
                if ((flag & 0x20000) != 0) w.WriteU64(99);
                if ((flag & 0x40000) != 0) w.WriteF32(1.5f);
                w.WriteU32(100);
                w.WriteU32(1_000);
                w.WriteU32(6);
                w.WriteU32(4);
                for (int i = 0; i < 5; i++) w.WriteVector3(new Vector3(i, 0, 0));
                w.WriteU8(0);
            }));
            MonsterMoveFacingKind want = flag switch
            {
                0x10000 => MonsterMoveFacingKind.Spot, 0x20000 => MonsterMoveFacingKind.Target,
                _ => MonsterMoveFacingKind.Angle,
            };
            Check(list.Fault is null && list.Count == 1 && list[0].Movement is { IsSelf: true, Spline: { } path } &&
                  path.Facing.Kind == want && path.Id == 6,
                $"create spline facing flags 0x{flag:X} are read wrongly ({list.Fault})");
        }
    }

    private static byte[] Packet(uint count, Action<PacketWriter> blocks)
    {
        var writer = new PacketWriter();
        writer.WriteU32(count);
        writer.WriteU8(0);
        blocks(writer);
        return writer.ToArray();
    }

    private static void Values(PacketWriter writer, ulong guid, uint entry)
    {
        writer.WriteU8((byte)UpdateKind.Values);
        writer.WritePackedGuid(guid);
        writer.WriteU8(1);
        writer.WriteU32(1u << ObjectFields.OBJECT_ENTRY);
        writer.WriteU32(entry);
    }

    private static byte[] Compress(byte[] raw, int announced)
    {
        using var stream = new MemoryStream();
        stream.Write(BitConverter.GetBytes(announced));
        using (var zlib = new ZLibStream(stream, CompressionLevel.Fastest, leaveOpen: true)) zlib.Write(raw);
        return stream.ToArray();
    }

    private static void Throws(Action action, string message)
    {
        try { action(); }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException) { return; }
        throw new InvalidDataException(message);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
