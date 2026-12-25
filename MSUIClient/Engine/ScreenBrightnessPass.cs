using Silk.NET.OpenGL;

namespace MSUIClient.Engine;

/// <summary>
/// The last pass of the frame: world and interface together through the brightness ramp
/// (<see cref="ScreenBrightnessLaw"/>). At the neutral setting it touches nothing.
/// </summary>
public sealed class ScreenBrightnessPass(GL gl) : IDisposable
{
    private Shader? _shader;
    private uint _vao, _fbo, _texture;
    private int _width, _height;

    public unsafe void Apply(float brightness, int width, int height)
    {
        if (!ScreenBrightnessLaw.Runs(brightness) || width <= 0 || height <= 0) return;

        if (_shader is null)
        {
            _shader = Shader.FromSource(gl, "screen_brightness", Vertex, Fragment);
            _vao = gl.GenVertexArray();
        }
        if (width != _width || height != _height) Resize(width, height);

        gl.Disable(EnableCap.ScissorTest);
        gl.Disable(EnableCap.DepthTest);
        gl.Disable(EnableCap.CullFace);
        gl.Disable(EnableCap.Blend);
        bool srgb = gl.IsEnabled(EnableCap.FramebufferSrgb);
        gl.Disable(EnableCap.FramebufferSrgb);

        // Also resolves a multisampled window.
        gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, 0);
        gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, _fbo);
        gl.BlitFramebuffer(0, 0, width, height, 0, 0, width, height,
            ClearBufferMask.ColorBufferBit, BlitFramebufferFilter.Nearest);
        gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);

        gl.Viewport(0, 0, (uint)width, (uint)height);
        gl.BindVertexArray(_vao);
        _shader.Use();
        gl.ActiveTexture(TextureUnit.Texture0);
        gl.BindTexture(TextureTarget.Texture2D, _texture);
        _shader.Set("uFrame", 0);
        _shader.Set("uExponent", ScreenBrightnessLaw.Exponent(brightness));
        gl.DrawArrays(PrimitiveType.Triangles, 0, 3);

        gl.BindTexture(TextureTarget.Texture2D, 0);
        gl.BindVertexArray(0);
        gl.Enable(EnableCap.CullFace);
        gl.Enable(EnableCap.DepthTest);
        if (srgb) gl.Enable(EnableCap.FramebufferSrgb);
    }

    private unsafe void Resize(int width, int height)
    {
        Release();
        _width = width;
        _height = height;
        _texture = gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture2D, _texture);
        gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba8, (uint)width, (uint)height, 0,
            PixelFormat.Rgba, PixelType.UnsignedByte, (void*)null);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
        gl.BindTexture(TextureTarget.Texture2D, 0);
        _fbo = gl.GenFramebuffer();
        gl.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo);
        gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0,
            TextureTarget.Texture2D, _texture, 0);
        gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
    }

    private void Release()
    {
        if (_fbo != 0) gl.DeleteFramebuffer(_fbo);
        if (_texture != 0) gl.DeleteTexture(_texture);
        _fbo = _texture = 0;
    }

    public void Dispose()
    {
        Release();
        if (_vao != 0) gl.DeleteVertexArray(_vao);
        _vao = 0;
        _shader?.Dispose();
        _shader = null;
    }

    private const string Vertex = @"#version 330 core
void main()
{
    vec2 uv = vec2((gl_VertexID << 1) & 2, gl_VertexID & 2);
    gl_Position = vec4(uv * 2.0 - 1.0, 0.0, 1.0);
}";

    private const string Fragment = @"#version 330 core
uniform sampler2D uFrame;
uniform float uExponent;
out vec4 frag;
void main()
{
    vec4 c = texelFetch(uFrame, ivec2(gl_FragCoord.xy), 0);
    frag = vec4(pow(max(c.rgb, vec3(1e-6)), vec3(uExponent)), c.a);
}";
}
