using System.Buffers.Binary;

namespace MSUIClient.Engine.Movies;

/// <summary>
/// The 1.12 opening movies' container: an AVI with one MPEG-4 video stream and one MP3 stream.
/// The video chunks are kept as ranges into the file, the audio chunks are joined into one MP3.
/// Only what those files use is read: a RIFF, its header list, its <c>movi</c> list and, when it is
/// there, the <c>idx1</c> index (a file without one is walked chunk by chunk).
/// </summary>
public sealed class AviFile
{
    public byte[] Bytes { get; private init; } = [];
    public int Width { get; private init; }
    public int Height { get; private init; }
    /// <summary>The codec's four letters as the file spells them ("DXGM" in the shipped movies).</summary>
    public string Codec { get; private init; } = "";
    public double FramesPerSecond { get; private init; }
    /// <summary>Video chunks in order. An empty one repeats the picture before it.</summary>
    public IReadOnlyList<(int Offset, int Length)> Frames { get; private init; } = [];
    public byte[] Audio { get; private init; } = [];
    /// <summary>wFormatTag of the audio stream: 0x55 is MP3, 0 is no audio.</summary>
    public int AudioFormat { get; private init; }

    public double DurationSeconds => Frames.Count / FramesPerSecond;

    private const uint Riff = 0x46464952, Avi = 0x20495641, List = 0x5453494C, Hdrl = 0x6C726468,
        Strl = 0x6C727473, Strh = 0x68727473, Strf = 0x66727473, Movi = 0x69766F6D, Rec = 0x20636572,
        Idx1 = 0x31786469, Vids = 0x73646976, Auds = 0x73647561;

    /// <summary>Read the movie, or null with <paramref name="error"/> naming what is wrong.</summary>
    public static AviFile? Parse(byte[] file, out string error)
    {
        error = "";
        if (file.Length < 12 || U32(file, 0) != Riff || U32(file, 8) != Avi)
        {
            error = "the file is not an AVI movie";
            return null;
        }

        int streams = 0, video = -1, audio = -1, width = 0, height = 0, audioFormat = 0;
        double rate = 0;
        string codec = "";
        int moviAt = 0, moviEnd = 0, indexAt = 0, indexEnd = 0;
        foreach (var top in Chunks(file, 12, file.Length))
        {
            if (top.Id == List && top.Length >= 4 && U32(file, top.Offset) == Hdrl)
            {
                foreach (var stream in Chunks(file, top.Offset + 4, top.End))
                {
                    if (stream.Id != List || stream.Length < 4 || U32(file, stream.Offset) != Strl) continue;
                    int number = streams++;
                    uint kind = 0;
                    foreach (var part in Chunks(file, stream.Offset + 4, stream.End))
                    {
                        if (part.Id == Strh && part.Length >= 36)
                        {
                            kind = U32(file, part.Offset);
                            uint scale = U32(file, part.Offset + 20), ticks = U32(file, part.Offset + 24);
                            if (kind == Vids && video < 0 && scale > 0) rate = ticks / (double)scale;
                        }
                        else if (part.Id == Strf && kind == Vids && video < 0 && part.Length >= 20)
                        {
                            video = number;
                            width = (int)U32(file, part.Offset + 4);
                            height = Math.Abs((int)U32(file, part.Offset + 8));
                            codec = System.Text.Encoding.ASCII.GetString(file, part.Offset + 16, 4);
                        }
                        else if (part.Id == Strf && kind == Auds && audio < 0 && part.Length >= 2)
                        {
                            audio = number;
                            audioFormat = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(part.Offset));
                        }
                    }
                }
            }
            else if (top.Id == List && top.Length >= 4 && U32(file, top.Offset) == Movi)
                (moviAt, moviEnd) = (top.Offset, top.End);
            else if (top.Id == Idx1)
                (indexAt, indexEnd) = (top.Offset, top.End);
        }

        if (video < 0 || moviEnd == 0) error = "the movie has no picture";
        else if (width is < 16 or > 4096 || height is < 16 or > 4096 || (width & 1) != 0 || (height & 1) != 0)
            error = $"the movie has an impossible size ({width} x {height})";
        else if (!(rate is > 1 and < 240)) error = "the movie has no usable frame rate";
        if (error.Length > 0) return null;

        var frames = new List<(int, int)>();
        var sound = new List<(int Offset, int Length)>();
        void Take(uint id, int offset, int length)
        {
            int number = StreamNumber(id);
            if (number == video) frames.Add((offset, length));
            else if (number == audio && audio >= 0) sound.Add((offset, length));
        }

        if (!TakeIndex(file, indexAt, indexEnd, moviAt, moviEnd, Take))
        {
            frames.Clear();
            sound.Clear();
            TakeWalk(file, moviAt + 4, moviEnd, Take);
        }
        if (frames.Count == 0)
        {
            error = "the movie has no picture";
            return null;
        }

        var mp3 = new byte[sound.Sum(c => c.Length)];
        int at = 0;
        foreach (var (offset, length) in sound)
        {
            Buffer.BlockCopy(file, offset, mp3, at, length);
            at += length;
        }
        return new AviFile
        {
            Bytes = file, Width = width, Height = height, Codec = codec, FramesPerSecond = rate,
            Frames = frames, Audio = mp3, AudioFormat = mp3.Length > 0 ? audioFormat : 0,
        };
    }

    /// <summary>Read idx1. Its offsets count from the movi list or from the file: the first entry says
    /// which. False when there is no index or an entry points at no such chunk.</summary>
    private static bool TakeIndex(byte[] file, int at, int end, int moviAt, int moviEnd,
        Action<uint, int, int> take)
    {
        if (end - at < 16) return false;
        int origin = -1;
        for (; at + 16 <= end; at += 16)
        {
            uint id = U32(file, at);
            if (StreamNumber(id) < 0) continue;
            long offset = U32(file, at + 8), length = U32(file, at + 12);
            if (origin < 0)
                origin = Matches(file, moviAt + offset, id, moviEnd) ? moviAt
                    : Matches(file, offset, id, moviEnd) ? 0 : -1;
            if (origin < 0 || !Matches(file, origin + offset, id, moviEnd) ||
                origin + offset + 8 + length > moviEnd) return false;
            take(id, (int)(origin + offset + 8), (int)length);
        }
        return origin >= 0;
    }

    private static bool Matches(byte[] file, long at, uint id, int end) =>
        at >= 0 && at + 8 <= end && U32(file, (int)at) == id;

    private static void TakeWalk(byte[] file, int from, int end, Action<uint, int, int> take)
    {
        foreach (var chunk in Chunks(file, from, end))
            if (chunk.Id == List && chunk.Length >= 4 && U32(file, chunk.Offset) == Rec)
                TakeWalk(file, chunk.Offset + 4, chunk.End, take);
            else take(chunk.Id, chunk.Offset, chunk.Length);
    }

    /// <summary>"01dc" is stream 1's picture, "00wb" is stream 0's sound; -1 for any other chunk.</summary>
    private static int StreamNumber(uint id)
    {
        int high = (int)(id & 0xFF) - '0', low = (int)(id >> 8 & 0xFF) - '0';
        char a = (char)(id >> 16 & 0xFF), b = (char)(id >> 24);
        return high is >= 0 and <= 9 && low is >= 0 and <= 9 &&
               (a, b) is ('d', 'c') or ('d', 'b') or ('w', 'b') ? high * 10 + low : -1;
    }

    private readonly record struct Chunk(uint Id, int Offset, int Length)
    {
        public int End => Offset + Length;
    }

    private static IEnumerable<Chunk> Chunks(byte[] file, int at, int end)
    {
        end = Math.Min(end, file.Length);
        while (at + 8 <= end)
        {
            uint size = U32(file, at + 4);
            // A cut-off file: what is left of the last chunk still counts.
            int length = (int)Math.Min(size, (uint)(end - at - 8));
            yield return new Chunk(U32(file, at), at + 8, length);
            at += 8 + length + (length & 1);
        }
    }

    private static uint U32(byte[] file, int at) => BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(at));
}
