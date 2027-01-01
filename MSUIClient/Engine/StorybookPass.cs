using System.Numerics;
using Silk.NET.OpenGL;

namespace MSUIClient.Engine;

/// <summary>
/// Redraws the finished scene as a painting with the brushwork of the study it is modelled on.
///
///   gather   storybook-grid.frag   One painted pixel looks at the scene pixels under it, picks ONE
///                                  surface and averages only that, so an edge never turns to mush.
///                                  The curved lens (<see cref="StorybookLensLaw"/>) is bent here.
///   paint    storybook.frag        Light, colour and sky. Scraps of the study's own paint lie on every
///                                  surface, held by seeds that never move in the world. People are
///                                  graded, not painted over.
///   settle   storybook-settle.frag Lays the paintings of the last frames over each other: smooth edges.
///   present  storybook-show.frag   Enlarges without visible squares, sharper inside figures.
///
/// The caller owns GL state: <see cref="PainterlyPass.Apply"/> saves and restores it.
/// </summary>
public sealed class StorybookPass : IDisposable
{
    /// <summary>Paint on roughly this many rows: every screen pixel up to 1440p. The dabs carry the painted
    /// look and have their own size, so the picture does not have to be coarse for it.</summary>
    public const float Rows = 1440f;

    private readonly GL _gl;
    private readonly Shader _gather, _paint, _settle, _show;
    private readonly long _started = System.Diagnostics.Stopwatch.GetTimestamp();
    private readonly uint _brushes;
    /// <summary>The study's height. Its brushwork is shown this large.</summary>
    private const float StudyRows = 1086f;
    private uint _gridFbo, _gridColor, _gridDepth, _paintFbo, _paintTex;
    // Two settled pictures take turns: the last one is read while the new one is written.
    private readonly uint[] _settledFbo = new uint[2], _settledTex = new uint[2];
    private int _frame;
    private (Matrix4x4 ToWorld, Vector3 Eye, Vector4 Lens, float HalfHeight)? _past;

    public float Strength { get; set; } = 1f;
    /// <summary>Brush marks and dither. 0 leaves flat, clean pixels.</summary>
    public float Texture { get; set; } = 1f;
    /// <summary>Mip levels to sharpen the scene's textures by. The gather pass averages them down again.</summary>
    public float DetailBias { get; set; } = -.5f;
    /// <summary>Screen pixels per painted pixel. 0 picks the whole number nearest <see cref="Rows"/>.</summary>
    public int Pixel { get; set; }
    /// <summary>Smooth edges, see <see cref="StorybookSettleLaw"/>.</summary>
    public bool Smooth { get; set; } = true;
    public StorybookStyle Style { get; set; } = new();
    private RenderingTrial? _trial;
    internal RenderingTrial? Trial
    {
        get => _trial;
        set
        {
            if (ReferenceEquals(_trial, value)) return;
            _trial = value;
            _past = null; // Do not blend the previous choice over this one.
        }
    }
    public Vector3 Ambient { get; set; }
    public float Storm { get; set; }
    public bool FixedClock { get; set; }
    public float EffectiveBias => DetailBias * (1f - StorybookStyle.Amount(Style.Finish));
    public Vector3 SunDirection { get; set; }
    public Vector3 SkyMiddle { get; set; }
    public float NightFraction { get; set; }
    /// <summary>0 in a building or cave, where no sun falls.</summary>
    public float Outdoors { get; set; } = 1f;
    /// <summary>See <see cref="StorybookHourLaw"/>.</summary>
    public Vector3 Relight { get; set; } = Vector3.One;
    public Vector3 Mood { get; set; } = Vector3.One;
    /// <summary>The painting's size in painted pixels, for captures.</summary>
    public (int Width, int Height) Size { get; private set; }

    public StorybookPass(GL gl, string shaderDir, string vertex)
    {
        _gl = gl;
        _gather = Load("storybook-grid");
        _paint = Load("storybook");
        _settle = Load("storybook-settle");
        _show = Load("storybook-show");
        _brushes = Brushes(gl, Path.Combine(shaderDir, "storybook-brushes.png"));

        Shader Load(string name) => Shader.FromSource(gl, name, vertex,
            File.ReadAllText(Path.Combine(shaderDir, name + ".frag")));
    }

    /// <summary>The lens offset for the frame about to be drawn.</summary>
    public Vector2 NextJitter(Vector2 frame) => Smooth && frame.X > 0f && frame.Y > 0f
        ? StorybookSettleLaw.Within(++_frame) * 2f / frame : Vector2.Zero;

    public static int PixelFor(int height, int chosen) =>
        chosen > 0 ? Math.Min(chosen, 8) : Math.Clamp((int)MathF.Round(height / Rows), 1, 8);

    public void Render(uint scene, uint depth, bool depthLive, Camera camera, uint target,
        int x, int y, int w, int h)
    {
        int quality = Math.Clamp(Style.Quality, 0, 2);
        int pixel = PixelFor(h, Pixel);
        if (quality == 0 && Pixel == 0) pixel = Math.Max(2, pixel);
        Ensure((w + pixel - 1) / pixel, (h + pixel - 1) / pixel);
        // The last column and row may be cut off by the window. Their squares stay whole.
        var grid = new Vector2(w / (float)pixel, h / (float)pixel);
        var planes = new Vector2(camera.NearPlane, camera.FarPlane);
        var lens = new Vector4(camera.LensCurve, camera.LensHalfWidth, camera.LensMargin, camera.LensSlide);

        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _gridFbo);
        _gl.Viewport(0, 0, (uint)Size.Width, (uint)Size.Height);
        _gather.Use();
        Bind(0, scene); Bind(1, depth);
        _gather.Set("uScene", 0);
        _gather.Set("uDepth", 1);
        _gather.Set("uHasDepth", depthLive ? 1 : 0);
        _gather.Set("uGrid", grid);
        _gather.Set("uPlanes", planes);
        _gather.Set("uLens", lens);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);

        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _paintFbo);
        _paint.Use();
        Bind(0, _gridColor); Bind(1, _gridDepth);
        _gl.ActiveTexture(TextureUnit.Texture2);
        _gl.BindTexture(TextureTarget.Texture2DArray, _brushes);
        _paint.Set("uBrushes", 2);
        _paint.Set("uBrush", h / (pixel * StudyRows));
        _paint.Set("uOutdoors", Outdoors);
        _paint.Set("uRelight", Relight);
        _paint.Set("uMood", Mood);
        _paint.Set("uGridColor", 0);
        _paint.Set("uGridDepth", 1);
        _paint.Set("uHasDepth", depthLive ? 1 : 0);
        _paint.Set("uGrid", grid);
        _paint.Set("uFar", camera.FarPlane);
        _paint.Set("uLens", lens);
        // Rays from linear view depth, relative to the eye so large map coordinates keep their precision.
        Matrix4x4.Invert(camera.RelativeView, out Matrix4x4 toWorld);
        _paint.Set("uViewToWorld", toWorld);
        _paint.Set("uEye", camera.Position + toWorld.Translation);
        _paint.Set("uHalfHeight", camera.LensHalfWidth / camera.AspectRatio);
        _paint.Set("uSun", SunDirection);
        _paint.Set("uSky", SkyMiddle);
        _paint.Set("uAmbient", Ambient);
        _paint.Set("uStorm", Storm);
        _paint.Set("uQuality", quality);
        _paint.Set("uAtmosphere", StorybookStyle.Amount(Style.Air));
        _paint.Set("uContact", StorybookStyle.Amount(Style.Contact));
        _paint.Set("uLighting", StorybookStyle.Amount(Style.Light));
        _paint.Set("uLandscape", StorybookStyle.Amount(Style.Terrain));
        _paint.Set("uLeaves", StorybookStyle.Amount(Style.Foliage));
        _paint.Set("uMasonry", StorybookStyle.Amount(Style.Masonry));
        _paint.Set("uFigures", StorybookStyle.Amount(Style.Figures));
        _paint.Set("uPalette", StorybookStyle.Amount(Style.Palette));
        float softPixels = StorybookStyle.Amount(Style.SoftPixels);
        _paint.Set("uSoftPixels", softPixels);
        _paint.Set("uScenery", StorybookStyle.Amount(Style.Scenery));
        _paint.Set("uSunShadows", StorybookStyle.Amount(Style.SunShadows));
        _paint.Set("uFinish", StorybookStyle.Amount(Style.Finish));
        _paint.Set("uNight", NightFraction);
        _paint.Set("uStrength", Trial != null ? 1f : Math.Clamp(Strength, 0f, 1f));
        _paint.Set("uTexture", Trial?.Brush ?? MathF.Max(Texture, 0f));
        _paint.Set("uTrialTint", Trial?.Tint ?? 0f);
        _paint.Set("uTime", FixedClock ? 0f : (float)System.Diagnostics.Stopwatch.GetElapsedTime(_started).TotalSeconds);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);

        uint picture = _paintTex;
        Vector3 eye = camera.Position + toWorld.Translation;
        float halfHeight = camera.LensHalfWidth / camera.AspectRatio;
        if (Smooth)
        {
            var past = _past ?? (toWorld, eye, lens, halfHeight);
            bool fresh = _past is null || Vector3.Distance(eye, past.Eye) > StorybookSettleLaw.Leap;
            int next = _frame & 1;
            _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _settledFbo[next]);
            _settle.Use();
            Bind(0, _paintTex); Bind(1, _gridDepth); Bind(2, _settledTex[next ^ 1]);
            _settle.Set("uPainting", 0);
            _settle.Set("uDepth", 1);
            _settle.Set("uPast", 2);
            _settle.Set("uGrid", grid);
            _settle.Set("uLens", lens);
            _settle.Set("uPastLens", past.Lens);
            _settle.Set("uHalfHeight", halfHeight);
            _settle.Set("uPastHalfHeight", past.HalfHeight);
            _settle.Set("uFar", camera.FarPlane);
            _settle.Set("uViewToWorld", toWorld);
            _settle.Set("uPastViewToWorld", past.ToWorld);
            _settle.Set("uMoved", eye - past.Eye);
            _settle.Set("uShare", fresh ? 1f : StorybookSettleLaw.Share);
            _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
            picture = _settledTex[next];
            _past = (toWorld, eye, lens, halfHeight);
        }
        else _past = null;

        // A draw, not a blit: the window framebuffer can be multisampled.
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, target);
        _gl.Viewport(x, y, (uint)w, (uint)h);
        _show.Use();
        Bind(0, picture); Bind(1, _paintTex);
        _show.Set("uPainting", 0);
        _show.Set("uTags", 1);
        _show.Set("uOrigin", new Vector2(x, y));
        _show.Set("uPixel", pixel);
        _show.Set("uSoftPixels", softPixels * (Trial != null ? 1f : StorybookStyle.Amount(Strength)));
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
    }

    /// <summary>The sheet from tools/storybook/brushes.py as one layer per tile, so each can repeat.</summary>
    private static unsafe uint Brushes(GL gl, string path)
    {
        const int tile = 128;
        using var sheet = SkiaSharp.SKBitmap.Decode(path, new SkiaSharp.SKImageInfo(tile * 8, tile * 2,
            SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Unpremul))
            ?? throw new FileNotFoundException("no brushwork for Storybook", path);
        uint texture = gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture2DArray, texture);
        gl.TexImage3D(TextureTarget.Texture2DArray, 0, InternalFormat.Rgba8, tile, tile, 16, 0,
            PixelFormat.Rgba, PixelType.UnsignedByte, (void*)null);
        gl.PixelStore(PixelStoreParameter.UnpackRowLength, sheet.Width);
        byte* pixels = (byte*)sheet.GetPixels();
        for (int layer = 0; layer < 16; layer++)
            gl.TexSubImage3D(TextureTarget.Texture2DArray, 0, 0, 0, layer, tile, tile, 1, PixelFormat.Rgba,
                PixelType.UnsignedByte, pixels + 4 * (layer % 8 * tile + layer / 8 * tile * sheet.Width));
        gl.PixelStore(PixelStoreParameter.UnpackRowLength, 0);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)GLEnum.Linear);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapS, (int)GLEnum.Repeat);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapT, (int)GLEnum.Repeat);
        gl.BindTexture(TextureTarget.Texture2DArray, 0);
        return texture;
    }

    private void Bind(int unit, uint texture)
    {
        _gl.ActiveTexture(TextureUnit.Texture0 + unit);
        _gl.BindTexture(TextureTarget.Texture2D, texture);
    }

    private void Ensure(int w, int h)
    {
        if (_gridFbo != 0 && Size == (w, h)) return;
        Release();
        Size = (w, h);
        _gridColor = Target(InternalFormat.Rgba8, PixelFormat.Rgba, PixelType.UnsignedByte);
        _gridDepth = Target(InternalFormat.R32f, PixelFormat.Red, PixelType.Float);
        _paintTex = Target(InternalFormat.Rgba8, PixelFormat.Rgba, PixelType.UnsignedByte);
        _gridFbo = Frame(_gridColor, _gridDepth);
        _paintFbo = Frame(_paintTex);
        for (int i = 0; i < 2; i++)
        {
            // Eight bits cannot hold a twelfth of a small difference: the picture would never finish settling.
            _settledTex[i] = Target(InternalFormat.Rgba16f, PixelFormat.Rgba, PixelType.Float, GLEnum.Linear);
            _settledFbo[i] = Frame(_settledTex[i]);
        }
        _past = null;
    }

    /// <summary>Offline ground alignment only, after the frame has finished.
    /// A ray test against the terrain alone also hits ground BEHIND a person
    /// or grass. A correlation window has to see that ground in both views.</summary>
    internal unsafe bool TryStudyGround(Vector2 pixel, int radius, out float viewDepth)
    {
        viewDepth = 0;
        int x = (int)pixel.X, y = Size.Height - 1 - (int)pixel.Y;
        if (_gridFbo == 0 || radius is < 0 or > 32 ||
            x < radius || y < radius || x + radius >= Size.Width || y + radius >= Size.Height) return false;
        int previous;
        _gl.GetInteger(GLEnum.ReadFramebufferBinding, &previous);
        _gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, _gridFbo);
        try
        {
            float depth;
            _gl.ReadBuffer(ReadBufferMode.ColorAttachment1);
            _gl.ReadPixels(x, y, 1, 1, PixelFormat.Red, PixelType.Float, &depth);
            if (!float.IsFinite(depth) || depth <= 0) return false;
            int side = radius * 2 + 1;
            byte* rgba = stackalloc byte[side * side * 4];
            _gl.ReadBuffer(ReadBufferMode.ColorAttachment0);
            _gl.ReadPixels(x - radius, y - radius, (uint)side, (uint)side, PixelFormat.Rgba, PixelType.UnsignedByte, rgba);
            // Terrain tags occupy .08 to .22, cutout grass has exactly .08.
            // Require a clear patch rather than following a nearer card.
            for (int i = 3; i < side * side * 4; i += 4)
                if (rgba[i] is < 22 or > 57) return false;
            viewDepth = depth;
            return true;
        }
        finally
        {
            _gl.ReadBuffer(ReadBufferMode.ColorAttachment0);
            _gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, (uint)previous);
        }
    }

    private unsafe uint Target(InternalFormat format, PixelFormat pixels, PixelType type, GLEnum filter = GLEnum.Nearest)
    {
        uint texture = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, texture);
        _gl.TexImage2D(TextureTarget.Texture2D, 0, format, (uint)Size.Width, (uint)Size.Height, 0,
            pixels, type, (void*)null);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)filter);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)filter);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
        return texture;
    }

    private uint Frame(params uint[] textures)
    {
        uint fbo = _gl.GenFramebuffer();
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
        Span<GLEnum> buffers = stackalloc GLEnum[textures.Length];
        for (int i = 0; i < textures.Length; i++)
        {
            buffers[i] = GLEnum.ColorAttachment0 + i;
            _gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0 + i,
                TextureTarget.Texture2D, textures[i], 0);
        }
        _gl.DrawBuffers(buffers);
        var status = _gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer);
        if (status != GLEnum.FramebufferComplete) Console.WriteLine($"[storybook] framebuffer incomplete: {status}");
        return fbo;
    }

    /// <summary>Give the targets back while the mode is off.</summary>
    public void Release()
    {
        if (_gridFbo == 0) return;
        _gl.DeleteFramebuffer(_gridFbo);
        _gl.DeleteFramebuffer(_paintFbo);
        _gl.DeleteTexture(_gridColor);
        _gl.DeleteTexture(_gridDepth);
        _gl.DeleteTexture(_paintTex);
        for (int i = 0; i < 2; i++)
        {
            _gl.DeleteFramebuffer(_settledFbo[i]);
            _gl.DeleteTexture(_settledTex[i]);
        }
        _past = null;
        _gridFbo = _paintFbo = _gridColor = _gridDepth = _paintTex = 0;
        Size = default;
    }

    public void Dispose()
    {
        Release();
        _gl.DeleteTexture(_brushes);
        _gather.Dispose();
        _paint.Dispose();
        _settle.Dispose();
        _show.Dispose();
    }
}
