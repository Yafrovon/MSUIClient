using System.Runtime.InteropServices;

namespace MSUIClient.Engine.Movies;

/// <summary>
/// MPEG-4 Part 2 video through Windows' own decoder (Media Foundation's "Mpeg4s Decoder MFT",
/// mp4sdecd.dll): the movies' DivX pictures without a codec package. The COM objects are called
/// through their method tables, so nothing is registered and nothing has to be installed.
///
/// One instance belongs to one thread. <see cref="TryCreate"/> answers null with a reason on a
/// Windows without the media features.
/// </summary>
internal sealed unsafe class MpegVideoDecoder : IDisposable
{
    private static readonly Guid DecoderClass = new("5686a0d9-fe39-409f-9dff-3fdbc849f9f5");
    private static readonly Guid TransformInterface = new("bf94c121-5b05-4e6f-8000-ba598961414d");
    private static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    private static readonly Guid SubType = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    private static readonly Guid FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");
    private static readonly Guid FrameRate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
    private static readonly Guid PixelAspect = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
    private static readonly Guid Interlace = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
    private static readonly Guid Stride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
    private static readonly Guid Video = new("73646976-0000-0010-8000-00aa00389b71");

    private const int NeedMoreInput = unchecked((int)0xC00D6D72);
    private const int StreamChange = unchecked((int)0xC00D6D61);
    private const uint MessageDrain = 1, MessageBegin = 0x10000000, MessageStart = 0x10000003;

    private nint _transform;
    private bool _platform;
    private uint _outputBytes;
    private readonly int _width, _height;

    /// <summary>The picture's row length and the rows between its luma and chroma planes.</summary>
    public int LumaStride { get; private set; }
    public int LumaRows { get; private set; }

    /// <summary>The last picture, NV12: luma rows, then interleaved chroma at half height.</summary>
    public byte[] Picture { get; private set; } = [];

    /// <summary>Time stamp (100 ns) of <see cref="Picture"/>, as given to <see cref="Send"/>.</summary>
    public long PictureTime { get; private set; }

    private MpegVideoDecoder(int width, int height) => (_width, _height) = (width, height);

    public static MpegVideoDecoder? TryCreate(int width, int height, double framesPerSecond, out string error)
    {
        error = "this Windows has no MPEG-4 video decoder";
        if (!OperatingSystem.IsWindows()) return null;
        var decoder = new MpegVideoDecoder(width, height);
        try
        {
            if (decoder.Open(framesPerSecond, ref error)) return decoder;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            error = "this Windows is missing its media features";
        }
        decoder.Dispose();
        return null;
    }

    private bool Open(double framesPerSecond, ref string error)
    {
        // S_FALSE and "changed mode" both leave COM usable on this thread.
        _ = CoInitializeEx(0, 0);
        if (MFStartup(0x00020070, 1) < 0) return false;
        _platform = true;
        if (CoCreateInstance(DecoderClass, 0, 1, TransformInterface, out _transform) < 0) return false;

        // The same bit stream under its MPEG-4 names; the decoder takes at least one of them.
        foreach (string name in (string[])["M4S2", "MP4V", "MP4S", "DIVX", "DX50"])
        {
            if (!SetInput(name, framesPerSecond)) continue;
            if (!SetOutput()) continue;
            Message(MessageBegin);
            Message(MessageStart);
            return true;
        }
        error = "Windows' MPEG-4 decoder does not take this movie";
        return false;
    }

    private bool SetInput(string fourCc, double framesPerSecond)
    {
        if (MFCreateMediaType(out nint type) < 0) return false;
        try
        {
            SetGuid(type, MajorType, Video);
            SetGuid(type, SubType, FourCc(fourCc));
            SetWide(type, FrameSize, (uint)_width, (uint)_height);
            SetWide(type, FrameRate, (uint)Math.Round(framesPerSecond * 1000), 1000);
            SetWide(type, PixelAspect, 1, 1);
            SetInt(type, Interlace, 2);
            return ((delegate* unmanaged[Stdcall]<nint, uint, nint, uint, int>)Slot(_transform, 15))(
                _transform, 0, type, 0) >= 0;
        }
        finally { Marshal.Release(type); }
    }

    /// <summary>Take the decoder's NV12 output and read its row length. Also run again when the
    /// decoder reports a new picture layout.</summary>
    private bool SetOutput()
    {
        Guid nv12 = FourCc("NV12");
        for (uint index = 0; index < 64; index++)
        {
            nint type = 0;
            if (((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, int>)Slot(_transform, 14))(
                    _transform, 0, index, &type) < 0) return false;
            try
            {
                Guid subType;
                Guid key = SubType;
                if (((delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, int>)Slot(type, 10))(
                        type, &key, &subType) < 0 || subType != nv12) continue;
                if (((delegate* unmanaged[Stdcall]<nint, uint, nint, uint, int>)Slot(_transform, 16))(
                        _transform, 0, type, 0) < 0) return false;

                key = FrameSize;
                ulong size = 0;
                int rows = _height;
                if (((delegate* unmanaged[Stdcall]<nint, Guid*, ulong*, int>)Slot(type, 8))(
                        type, &key, &size) >= 0 && (uint)size >= _height) rows = (int)(uint)size;
                key = Stride;
                uint stride = 0;
                bool authored = ((delegate* unmanaged[Stdcall]<nint, Guid*, uint*, int>)Slot(type, 7))(
                    type, &key, &stride) >= 0;
                LumaStride = authored && (int)stride >= _width ? (int)stride : Math.Max(_width, (int)(size >> 32));
                LumaRows = rows;

                // MFT_OUTPUT_STREAM_INFO: flags, size, alignment.
                uint* info = stackalloc uint[3];
                ((delegate* unmanaged[Stdcall]<nint, uint, uint*, int>)Slot(_transform, 7))(_transform, 0, info);
                _outputBytes = Math.Max(info[1], (uint)(LumaStride * LumaRows * 3 / 2));
                Picture = new byte[LumaStride * LumaRows * 3 / 2];
                return true;
            }
            finally { Marshal.Release(type); }
        }
        return false;
    }

    /// <summary>Hand one compressed picture to the decoder. Take its pictures with
    /// <see cref="Receive"/> before the next one.</summary>
    public bool Send(ReadOnlySpan<byte> data, long time, long duration)
    {
        if (MFCreateMemoryBuffer((uint)data.Length, out nint buffer) < 0) return false;
        nint sample = 0;
        try
        {
            byte* target = null;
            if (((delegate* unmanaged[Stdcall]<nint, byte**, uint*, uint*, int>)Slot(buffer, 3))(
                    buffer, &target, null, null) < 0) return false;
            data.CopyTo(new Span<byte>(target, data.Length));
            ((delegate* unmanaged[Stdcall]<nint, int>)Slot(buffer, 4))(buffer);
            ((delegate* unmanaged[Stdcall]<nint, uint, int>)Slot(buffer, 6))(buffer, (uint)data.Length);
            if (MFCreateSample(out sample) < 0) return false;
            ((delegate* unmanaged[Stdcall]<nint, nint, int>)Slot(sample, 42))(sample, buffer);
            ((delegate* unmanaged[Stdcall]<nint, long, int>)Slot(sample, 36))(sample, time);
            ((delegate* unmanaged[Stdcall]<nint, long, int>)Slot(sample, 38))(sample, duration);
            return ((delegate* unmanaged[Stdcall]<nint, uint, nint, uint, int>)Slot(_transform, 24))(
                _transform, 0, sample, 0) >= 0;
        }
        finally
        {
            if (sample != 0) Marshal.Release(sample);
            Marshal.Release(buffer);
        }
    }

    /// <summary>The movie is over: let the decoder give out the pictures it still holds.</summary>
    public void Drain() => Message(MessageDrain);

    [StructLayout(LayoutKind.Sequential)]
    private struct OutputBuffer
    {
        public uint Stream;
        public nint Sample;
        public uint Status;
        public nint Events;
    }

    /// <summary>Take the next finished picture into <see cref="Picture"/>; false when there is none.</summary>
    public bool Receive()
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (MFCreateMemoryBuffer(_outputBytes, out nint buffer) < 0) return false;
            nint sample = 0;
            var output = new OutputBuffer();
            try
            {
                if (MFCreateSample(out sample) < 0) return false;
                ((delegate* unmanaged[Stdcall]<nint, nint, int>)Slot(sample, 42))(sample, buffer);
                output.Sample = sample;
                uint status;
                int result = ((delegate* unmanaged[Stdcall]<nint, uint, uint, OutputBuffer*, uint*, int>)
                    Slot(_transform, 25))(_transform, 0, 1, &output, &status);
                if (result == StreamChange)
                {
                    if (!SetOutput()) return false;
                    continue;
                }
                if (result < 0) return false;

                byte* source = null;
                uint length = 0;
                if (((delegate* unmanaged[Stdcall]<nint, byte**, uint*, uint*, int>)Slot(buffer, 3))(
                        buffer, &source, null, &length) < 0) return false;
                new ReadOnlySpan<byte>(source, (int)Math.Min(length, (uint)Picture.Length)).CopyTo(Picture);
                ((delegate* unmanaged[Stdcall]<nint, int>)Slot(buffer, 4))(buffer);
                long time = 0;
                ((delegate* unmanaged[Stdcall]<nint, long*, int>)Slot(sample, 35))(sample, &time);
                PictureTime = time;
                return length > 0;
            }
            finally
            {
                if (output.Events != 0) Marshal.Release(output.Events);
                if (sample != 0) Marshal.Release(sample);
                Marshal.Release(buffer);
            }
        }
        return false;
    }

    private void Message(uint message) =>
        ((delegate* unmanaged[Stdcall]<nint, uint, nuint, int>)Slot(_transform, 23))(_transform, message, 0);

    private static nint Slot(nint instance, int index) => (*(nint**)instance)[index];

    private static Guid FourCc(string name) => new(
        name[0] | name[1] << 8 | name[2] << 16 | name[3] << 24,
        0, 0x10, 0x80, 0, 0, 0xAA, 0, 0x38, 0x9B, 0x71);

    private static void SetGuid(nint type, Guid key, Guid value) =>
        ((delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, int>)Slot(type, 24))(type, &key, &value);

    private static void SetInt(nint type, Guid key, uint value) =>
        ((delegate* unmanaged[Stdcall]<nint, Guid*, uint, int>)Slot(type, 21))(type, &key, value);

    private static void SetWide(nint type, Guid key, uint high, uint low) =>
        ((delegate* unmanaged[Stdcall]<nint, Guid*, ulong, int>)Slot(type, 22))(
            type, &key, (ulong)high << 32 | low);

    public void Dispose()
    {
        if (_transform != 0) Marshal.Release(_transform);
        _transform = 0;
        if (_platform) MFShutdown();
        _platform = false;
    }

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(nint reserved, uint model);

    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(in Guid classId, nint outer, uint context, in Guid interfaceId,
        out nint instance);

    [DllImport("mfplat.dll")]
    private static extern int MFStartup(uint version, uint flags);

    [DllImport("mfplat.dll")]
    private static extern int MFShutdown();

    [DllImport("mfplat.dll")]
    private static extern int MFCreateMediaType(out nint type);

    [DllImport("mfplat.dll")]
    private static extern int MFCreateSample(out nint sample);

    [DllImport("mfplat.dll")]
    private static extern int MFCreateMemoryBuffer(uint size, out nint buffer);
}
