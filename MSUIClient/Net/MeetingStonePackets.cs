namespace MSUIClient.Net;

/// <summary>The bodies of the 1.12 meeting stone packets.</summary>
public static class MeetingStonePackets
{
    public static byte[] Join(ulong stone)
    {
        var w = new PacketWriter(); w.WriteU64(stone); return w.ToArray();
    }

    public static (uint Area, byte Status) ParseSetQueue(byte[] body)
    { var r = Exact(body, 5); return (r.ReadU32(), r.ReadU8()); }

    public static ulong ParseMemberAdded(byte[] body) => Exact(body, 8).ReadU64();

    public static byte ParseJoinFailed(byte[] body) => Exact(body, 1).ReadU8();

    public static void RequireEmpty(byte[] body) => Exact(body, 0);

    private static PacketReader Exact(byte[] body, int bytes) => body.Length == bytes ? new(body)
        : throw new InvalidDataException($"meeting stone packet expected {bytes} bytes, got {body.Length}");
}
