using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using MSUIClient.Net;

/// <summary>
/// A login server and a world server on this machine, just complete enough to drive the real
/// NetworkClient through SRP6, the PIN step, the realm list, header encryption and character select.
/// </summary>
internal sealed class FakeLoginServers : IDisposable
{
    public const string Account = "CHECKER", Password = "FIXTURE";
    private static readonly byte[] ServerSalt = Enumerable.Range(0, 16).Select(i => (byte)(i * 7 + 3)).ToArray();

    private readonly TcpListener _realm = new(IPAddress.Loopback, 0), _world = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private byte[] _key = new byte[40];

    public byte[]? PinPositions;          // set: the login server demands this PIN
    public uint PinSeed = 0x12345678;
    public bool Survey;                   // answer the challenge with 0x0E, already authenticated
    public bool Mute;                     // accept connections and never answer
    public string[] Realms = ["Alpha"];
    public Func<WorldLink, Task> World = _ => Task.CompletedTask;
    public int Logons, WorldConnections;
    public Exception? Error;

    public int RealmPort => ((IPEndPoint)_realm.LocalEndpoint).Port;
    private int WorldPort => ((IPEndPoint)_world.LocalEndpoint).Port;

    public FakeLoginServers Start()
    {
        _realm.Start();
        _world.Start();
        _ = Accept(_realm, ServeRealm);
        _ = Accept(_world, ServeWorld);
        return this;
    }

    private async Task Accept(TcpListener listener, Func<NetworkStream, Task> serve)
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(_stop.Token); }
            catch { return; }
            _ = Task.Run(async () =>
            {
                using (client)
                {
                    client.NoDelay = true;
                    try { await serve(client.GetStream()); }
                    catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException
                        or OperationCanceledException) { }
                    catch (Exception ex) { Error = ex; }
                }
            });
        }
    }

    private async Task<byte[]> Read(Stream s, int count)
    {
        byte[] bytes = new byte[count];
        await s.ReadExactlyAsync(bytes, _stop.Token);
        return bytes;
    }

    private async Task ServeRealm(NetworkStream s)
    {
        if (Mute) { await Task.Delay(Timeout.Infinite, _stop.Token); return; }
        byte[] head = await Read(s, 4);
        await Read(s, BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(2)));
        Interlocked.Increment(ref Logons);
        if (Survey)
        {
            _key = new byte[40];
            await s.WriteAsync(new byte[] { 0, 0, 0x0E });
        }
        else await Srp(s);
        while (true)
        {
            byte[] ask = await Read(s, 5);
            if (ask[0] != 0x10) throw new InvalidDataException("expected a realm list request");
            var body = new MemoryStream();
            body.Write(new byte[4]);
            body.WriteByte((byte)Realms.Length);
            foreach (string realm in Realms)
            {
                body.Write(new byte[5]);
                body.Write(Encoding.ASCII.GetBytes($"{realm}\0127.0.0.1:{WorldPort}\0"));
                body.Write(BitConverter.GetBytes(1f));
                body.Write([1, 1, 0]);
            }
            body.Write(new byte[2]);
            await s.WriteAsync(new byte[] { 0x10, (byte)body.Length, (byte)(body.Length >> 8) });
            await s.WriteAsync(body.ToArray());
        }
    }

    private async Task Srp(NetworkStream s)
    {
        BigInteger n = Le(Srp6Client.LargeSafePrimeLE), g = Srp6Client.Generator;
        byte[] salt = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
        BigInteger x = Le(SHA1.HashData([.. salt, .. SHA1.HashData(Encoding.ASCII.GetBytes($"{Account}:{Password}"))]));
        BigInteger v = BigInteger.ModPow(g, x, n), b;
        byte[] publicKey;
        do
        {
            b = Le(RandomNumberGenerator.GetBytes(19));
            publicKey = Bytes32((3 * v + BigInteger.ModPow(g, b, n)) % n);
        } while (publicKey[31] == 0);
        await s.WriteAsync((byte[])[0, 0, 0, .. publicKey, 1, Srp6Client.Generator, 32, .. Srp6Client.LargeSafePrimeLE,
            .. salt, .. new byte[16], .. PinPositions is null ? (byte[])[0]
                : [1, .. BitConverter.GetBytes(PinSeed), .. ServerSalt]]);

        byte[] proof = await Read(s, 75);
        byte[] a = proof[1..33], m1 = proof[33..53];
        BigInteger u = Le(SHA1.HashData([.. a, .. publicKey]));
        byte[] shared = Bytes32(BigInteger.ModPow(Le(a) * BigInteger.ModPow(v, u, n) % n, b, n));
        byte[] even = SHA1.HashData(shared.Where((_, i) => i % 2 == 0).ToArray());
        byte[] odd = SHA1.HashData(shared.Where((_, i) => i % 2 == 1).ToArray());
        _key = Enumerable.Range(0, 40).Select(i => i % 2 == 0 ? even[i / 2] : odd[i / 2]).ToArray();
        byte[] xor = SHA1.HashData(Srp6Client.LargeSafePrimeLE)
            .Zip(SHA1.HashData([Srp6Client.Generator]), (l, r) => (byte)(l ^ r)).ToArray();
        byte[] expected = SHA1.HashData([.. xor, .. SHA1.HashData(Encoding.ASCII.GetBytes(Account)), .. salt,
            .. a, .. publicKey, .. _key]);
        bool good = expected.AsSpan().SequenceEqual(m1) && proof[74] == (PinPositions is null ? 0 : 1);
        if (PinPositions is not null && proof[74] == 1)
        {
            byte[] pin = await Read(s, 36);
            // Written out rather than taken from PinLoginLaw, so the two are checked against each other.
            byte[] inner = SHA1.HashData([.. ServerSalt, .. PinPositions.Select(p => (byte)('0' + p))]);
            good &= SHA1.HashData([.. pin[..16], .. inner]).AsSpan().SequenceEqual(pin.AsSpan(16));
        }
        if (!good) { await s.WriteAsync(new byte[] { 1, 4 }); return; }
        await s.WriteAsync((byte[])[1, 0, .. SHA1.HashData([.. a, .. m1, .. _key]), 0, 0, 0, 0]);
    }

    private async Task ServeWorld(NetworkStream s)
    {
        Interlocked.Increment(ref WorldConnections);
        var link = new WorldLink(s, _key, _stop.Token);
        await link.Send(Op.SMSG_AUTH_CHALLENGE, BitConverter.GetBytes(0x01020304u));
        if ((await link.Receive()).Opcode != Op.CMSG_AUTH_SESSION)
            throw new InvalidDataException("expected an auth session");
        link.Encrypt();
        await World(link);
    }

    internal sealed class WorldLink(NetworkStream stream, byte[] key, CancellationToken stop)
    {
        private readonly WorldHeaderCrypto _crypto = new(key);
        public void Encrypt() => _crypto.Enable();

        public async Task Send(Op opcode, params byte[] body)
        {
            byte[] packet = new byte[4 + body.Length];
            BinaryPrimitives.WriteUInt16BigEndian(packet, (ushort)(body.Length + 2));
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(2), (ushort)opcode);
            _crypto.EncryptInPlace(packet.AsSpan(0, 4));
            body.CopyTo(packet, 4);
            await stream.WriteAsync(packet, stop);
        }

        public async Task<(Op Opcode, byte[] Body)> Receive()
        {
            byte[] header = new byte[6];
            await stream.ReadExactlyAsync(header, stop);
            _crypto.DecryptInPlace(header);
            byte[] body = new byte[BinaryPrimitives.ReadUInt16BigEndian(header) - 4];
            await stream.ReadExactlyAsync(body, stop);
            return ((Op)BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(2)), body);
        }

        public async Task Expect(Op opcode)
        {
            while ((await Receive()).Opcode != opcode) { }
        }

        public Task Accept() => Send(Op.SMSG_AUTH_RESPONSE, 0x0C, 0, 0, 0, 0, 0, 0, 0, 0, 0);

        /// <summary>Accept the login and answer the roster request with one character, guid 7.</summary>
        public async Task ToCharacterSelect()
        {
            await Accept();
            await Expect(Op.CMSG_CHAR_ENUM);
            await Send(Op.SMSG_CHAR_ENUM, (byte[])[1, .. BitConverter.GetBytes(7ul), .. "Tester\0"u8,
                1, 1, 0, 0, 0, 0, 0, 0, 12, .. new byte[8 + 12 + 4 + 4 + 1 + 12 + 19 * 5 + 5]]);
        }

        public Task Idle() => Task.Delay(Timeout.Infinite, stop);
    }

    private static BigInteger Le(ReadOnlySpan<byte> bytes) => new(bytes, isUnsigned: true);
    private static byte[] Bytes32(BigInteger value)
    {
        byte[] bytes = value.ToByteArray(isUnsigned: true);
        Array.Resize(ref bytes, 32);
        return bytes;
    }

    public void Dispose()
    {
        _stop.Cancel();
        _realm.Stop();
        _world.Stop();
    }
}
