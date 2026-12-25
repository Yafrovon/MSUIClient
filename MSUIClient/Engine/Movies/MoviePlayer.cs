using System.Collections.Concurrent;

namespace MSUIClient.Engine.Movies;

/// <summary>
/// Plays one opening movie file: reading and decoding run on their own thread, a few pictures ahead of
/// the clock, and the game thread takes the one that is due. The clock belongs to the caller, who starts
/// it together with <see cref="Sound"/>. The thread ends by itself with the movie, on an error, or on
/// <see cref="Dispose"/>.
/// </summary>
public sealed class MoviePlayer : IDisposable
{
    private const int PicturesAhead = 6;

    private sealed record Picture(double Time, byte[] Rgba);

    private readonly ConcurrentQueue<Picture> _ready = new();
    private readonly ConcurrentBag<byte[]> _spare = [];
    private readonly SemaphoreSlim _room = new(PicturesAhead);
    private readonly CancellationTokenSource _stop = new();
    private readonly string _path;
    private readonly Func<byte[], byte[]?> _decodeSound;
    private volatile bool _opened, _finished;
    private volatile string? _error;

    /// <param name="decodeSound">Turns the movie's MP3 into a WAV, or null when it cannot.</param>
    public MoviePlayer(string path, Func<byte[], byte[]?> decodeSound)
    {
        (_path, _decodeSound) = (path, decodeSound);
        new Thread(Run) { IsBackground = true, Name = "movie" }.Start();
    }

    public int Width { get; private set; }
    public int Height { get; private set; }
    public double DurationSeconds { get; private set; }
    /// <summary>The whole sound track as a WAV, once <see cref="Ready"/>; null for a silent movie.</summary>
    public byte[]? Sound { get; private set; }
    /// <summary>The first pictures and the sound are there: the clock may start.</summary>
    public bool Ready => _opened && _error is null;
    /// <summary>Why the movie cannot be played, or null.</summary>
    public string? Error => _error;

    /// <summary>The movie is over at this clock time.</summary>
    public bool Over(double clock) =>
        Ready && (clock >= DurationSeconds + 0.5 || _finished && _ready.IsEmpty && clock >= DurationSeconds);

    /// <summary>The newest picture due at <paramref name="clock"/>, or null to keep the last one. Give it
    /// back with <see cref="Return"/>.</summary>
    public byte[]? Take(double clock)
    {
        byte[]? due = null;
        while (_ready.TryPeek(out Picture? next) && next.Time <= clock && _ready.TryDequeue(out next))
        {
            if (due is not null) Return(due);
            due = next.Rgba;
            _room.Release();
        }
        return due;
    }

    public void Return(byte[] rgba) => _spare.Add(rgba);

    private void Run()
    {
        try
        {
            CancellationToken stop = _stop.Token;
            AviFile? movie = AviFile.Parse(File.ReadAllBytes(_path), out string error);
            if (movie is null) { _error = error; return; }
            stop.ThrowIfCancellationRequested();
            using MpegVideoDecoder? decoder = MpegVideoDecoder.TryCreate(
                movie.Width, movie.Height, movie.FramesPerSecond, out error);
            if (decoder is null) { _error = error; return; }
            (Width, Height, DurationSeconds) = (movie.Width, movie.Height, movie.DurationSeconds);
            Task<byte[]?> sound = movie.AudioFormat == 0x55
                ? Task.Run(() => _decodeSound(movie.Audio)) : Task.FromResult<byte[]?>(null);

            int shown = 0, failed = 0;
            void TakePictures()
            {
                while (decoder.Receive())
                {
                    _room.Wait(stop);
                    if (!_spare.TryTake(out byte[]? rgba)) rgba = new byte[Width * Height * 4];
                    ToRgba(decoder.Picture, decoder.LumaStride, decoder.LumaRows, Width, Height, rgba);
                    _ready.Enqueue(new Picture(decoder.PictureTime / 1e7, rgba));
                    if (shown++ > 0) continue;
                    Sound = sound.GetAwaiter().GetResult();
                    _opened = true;
                }
            }

            for (int i = 0; i < movie.Frames.Count; i++)
            {
                stop.ThrowIfCancellationRequested();
                (int offset, int length) = movie.Frames[i];
                if (length == 0) continue;
                if (!decoder.Send(movie.Bytes.AsSpan(offset, length),
                        (long)(i * 1e7 / movie.FramesPerSecond), (long)(1e7 / movie.FramesPerSecond))) failed++;
                TakePictures();
                // A stream the decoder accepts but cannot read must not end in minutes of black.
                if (shown == 0 && i >= 100) break;
            }
            decoder.Drain();
            TakePictures();
            if (shown == 0) _error = "its pictures cannot be decoded";
            else if (failed > 0) Console.WriteLine($"[movie] {failed} picture(s) could not be decoded");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Console.WriteLine($"[movie] {Path.GetFileName(_path)}: {ex.Message}");
            _error = "the file cannot be read";
        }
        finally { _finished = true; }
    }

    /// <summary>NV12 with the TV range (16 to 235) of MPEG-4 to RGBA.</summary>
    public static void ToRgba(byte[] nv12, int stride, int rows, int width, int height, byte[] rgba)
    {
        int chroma = stride * rows, at = 0;
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> luma = nv12.AsSpan(y * stride, width);
            ReadOnlySpan<byte> colour = nv12.AsSpan(chroma + (y >> 1) * stride, width);
            Span<byte> line = rgba.AsSpan(at, width * 4);
            at += width * 4;
            for (int x = 0; x + 1 < width; x += 2)
            {
                int u = colour[x] - 128, v = colour[x + 1] - 128;
                int red = 409 * v + 128, green = -100 * u - 208 * v + 128, blue = 516 * u + 128;
                for (int i = 0; i < 2; i++)
                {
                    int bright = 298 * (luma[x + i] - 16), o = (x + i) * 4;
                    line[o] = Clamp(bright + red);
                    line[o + 1] = Clamp(bright + green);
                    line[o + 2] = Clamp(bright + blue);
                    line[o + 3] = 255;
                }
            }
        }
    }

    private static byte Clamp(int value) => (byte)Math.Clamp(value >> 8, 0, 255);

    public void Dispose() => _stop.Cancel();
}
