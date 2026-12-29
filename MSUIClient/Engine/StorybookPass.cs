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
    private readonly Shader _gather, _paint, _show;
    private readonly long _started = System.Diagnostics.Stopwatch.GetTimestamp();
    private readonly uint _brushes;
    /// <summary>The study's height. Its brushwork is shown this large.</summary>
    private const float StudyRows = 1086f;
    private uint _gridFbo, _gridColor, _gridDepth, _paintFbo, _paintTex;

    public float Strength { get; set; } = 1f;
    /// <summary>Brush marks and dither. 0 leaves flat, clean pixels.</summary>
    public float Texture { get; set; } = 1f;
    /// <summary>Mip levels to sharpen the scene's textures by. The gather pass averages them down again.</summary>
    public float DetailBias { get; set; } = -.5f;
    /// <summary>Screen pixels per painted pixel. 0 picks the whole number nearest <see cref="Rows"/>.</summary>
    public int Pixel { get; set; }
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
        _show = Load("storybook-show");
        _brushes = Brushes(gl, Path.Combine(shaderDir, "storybook-brushes.png"));

        Shader Load(string name) => Shader.FromSource(gl, name, vertex,
            File.ReadAllText(Path.Combine(shaderDir, name + ".frag")));
    }

    public static int PixelFor(int height, int chosen) =>
        chosen > 0 ? Math.Min(chosen, 8) : Math.Clamp((int)MathF.Round(height / Rows), 1, 8);

    public void Render(uint scene, uint depth, bool depthLive, Camera camera, uint target,
        int x, int y, int w, int h)
    {
        int pixel = PixelFor(h, Pixel);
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
        _paint.Set("uNight", NightFraction);
        _paint.Set("uStrength", Math.Clamp(Strength, 0f, 1f));
        _paint.Set("uTexture", MathF.Max(Texture, 0f));
        _paint.Set("uTime", (float)System.Diagnostics.Stopwatch.GetElapsedTime(_started).TotalSeconds);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);

        // A draw, not a blit: the window framebuffer can be multisampled.
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, target);
        _gl.Viewport(x, y, (uint)w, (uint)h);
        _show.Use();
        Bind(0, _paintTex);
        _show.Set("uPainting", 0);
        _show.Set("uOrigin", new Vector2(x, y));
        _show.Set("uPixel", pixel);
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
    }

    private unsafe uint Target(InternalFormat format, PixelFormat pixels, PixelType type)
    {
        uint texture = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, texture);
        _gl.TexImage2D(TextureTarget.Texture2D, 0, format, (uint)Size.Width, (uint)Size.Height, 0,
            pixels, type, (void*)null);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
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
        _gridFbo = _paintFbo = _gridColor = _gridDepth = _paintTex = 0;
        Size = default;
    }

    public void Dispose()
    {
        Release();
        _gl.DeleteTexture(_brushes);
        _gather.Dispose();
        _paint.Dispose();
        _show.Dispose();
    }
}
