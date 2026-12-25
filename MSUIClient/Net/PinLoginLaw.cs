using System.Buffers.Binary;
using System.Security.Cryptography;

namespace MSUIClient.Net;

/// <summary>
/// The 1.12 PIN step of the realmd logon. The server's seed scrambles a ten-key pad; the client
/// answers with a salted hash of the POSITIONS pressed, never of the digits. A PIN is never logged,
/// stored or kept after the proof is built.
/// </summary>
public static class PinLoginLaw
{
    public const byte SecurityFlag = 0x01;
    public const int MinimumDigits = 4;
    public const int MaximumDigits = 10;

    /// <summary>The digit shown at each of the ten positions.</summary>
    public static byte[] Grid(uint seed)
    {
        List<byte> left = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9];
        var grid = new byte[10];
        for (int i = 0; i < grid.Length; i++)
        {
            uint count = (uint)left.Count;
            int take = (int)(seed % count);
            seed /= count;
            grid[i] = left[take];
            left.RemoveAt(take);
        }
        return grid;
    }

    /// <summary>The position that shows a digit, for a player who types instead of clicking.</summary>
    public static byte PositionOf(ReadOnlySpan<byte> grid, byte digit) => (byte)grid.IndexOf(digit);

    public static bool Acceptable(int digits) => digits is >= MinimumDigits and <= MaximumDigits;

    /// <summary>SHA1(clientSalt | SHA1(serverSalt | positions as ASCII digits)).</summary>
    public static byte[] Hash(ReadOnlySpan<byte> serverSalt, ReadOnlySpan<byte> positions,
        ReadOnlySpan<byte> clientSalt)
    {
        byte[] inner = new byte[serverSalt.Length + positions.Length];
        serverSalt.CopyTo(inner);
        for (int i = 0; i < positions.Length; i++) inner[serverSalt.Length + i] = (byte)('0' + positions[i]);
        byte[] outer = new byte[clientSalt.Length + 20];
        clientSalt.CopyTo(outer);
        SHA1.HashData(inner, outer.AsSpan(clientSalt.Length));
        CryptographicOperations.ZeroMemory(inner);
        return SHA1.HashData(outer);
    }

    /// <summary>The logon proof with the PIN block in place of its trailing "no security" byte.</summary>
    public static byte[] AppendTo(ReadOnlySpan<byte> proof, ReadOnlySpan<byte> clientSalt,
        ReadOnlySpan<byte> hash)
    {
        if (clientSalt.Length != 16 || hash.Length != 20)
            throw new ArgumentException("PIN proof needs a 16-byte salt and a 20-byte hash");
        byte[] packet = new byte[proof.Length + 36];
        proof.CopyTo(packet);
        packet[proof.Length - 1] = SecurityFlag;
        clientSalt.CopyTo(packet.AsSpan(proof.Length));
        hash.CopyTo(packet.AsSpan(proof.Length + 16));
        return packet;
    }

    public static uint Seed(ReadOnlySpan<byte> wire) => BinaryPrimitives.ReadUInt32LittleEndian(wire);
}
