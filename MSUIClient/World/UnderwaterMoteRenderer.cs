using System.Numerics;
using MSUIClient.Engine;
using MSUIClient.Formats;
using Silk.NET.OpenGL;
using Shader = MSUIClient.Engine.Shader;
using Texture = MSUIClient.Engine.Texture;

namespace MSUIClient.World;

/// <summary>Draws <see cref="UnderwaterMoteField"/> as camera-facing specks, last in the world:
/// they test depth and write none. Water's are never fogged; magma's are.</summary>
public sealed class UnderwaterMoteRenderer(GL gl) : IDisposable
{
    private const string TexturePath = @"Textures\WaterPoop02.blp";
    private const float CellUv = 51f / 256f;
    private const int FloatsPerVertex = 5;

    private readonly UnderwaterMoteField _field = new();
    private readonly UnderwaterMoteField.Mote[] _visible =
        new UnderwaterMoteField.Mote[UnderwaterMoteField.DrawLimit];
    private readonly float[] _vertices =
        new float[UnderwaterMoteField.DrawLimit * 6 * FloatsPerVertex];
    private Shader? _shader;
    private Texture? _texture;
    private uint _vao, _vbo;
    private bool _unavailable;

    public int DrawnLastFrame { get; private set; }

    public unsafe void Render(Camera camera, EyeLiquid liquid, float seconds, string clientDataPath,
        Vector3 fogColor, float fogStart, float fogEnd)
    {
        DrawnLastFrame = 0;
        _field.Update(liquid, camera.Position, seconds);
        if (!_field.Active || _unavailable) return;
        if (_texture is null && !Load(clientDataPath)) return;

        Vector3 forward = camera.LensAxis;
        Vector3 right = Vector3.Cross(forward, Vector3.UnitZ);
        right = right.LengthSquared() > 1e-6f ? Vector3.Normalize(right) : Vector3.UnitX;
        Vector3 up = Vector3.Cross(right, forward);
        float tanY = MathF.Tan(camera.FieldOfViewDegrees * MathF.PI / 360f) * camera.LensMargin;
        int count = _field.Collect(forward, right, up, tanY * camera.AspectRatio,
            tanY * (1f + MathF.Abs(camera.LensSlide)), _visible);
        if (count == 0) return;

        int v = 0;
        void Corner(Vector3 p, float u, float t)
        {
            _vertices[v++] = p.X; _vertices[v++] = p.Y; _vertices[v++] = p.Z;
            _vertices[v++] = u; _vertices[v++] = t;
        }
        for (int i = 0; i < count; i++)
        {
            var mote = _visible[i];
            Vector3 r = right * (mote.Edge * 0.5f), u = up * (mote.Edge * 0.5f);
            float u0 = mote.Cell % 5 * CellUv, v0 = mote.Cell / 5 * CellUv;
            Vector3 p = mote.Offset;
            Corner(p - r - u, u0, v0 + CellUv); Corner(p + r - u, u0 + CellUv, v0 + CellUv);
            Corner(p + r + u, u0 + CellUv, v0); Corner(p - r - u, u0, v0 + CellUv);
            Corner(p + r + u, u0 + CellUv, v0); Corner(p - r + u, u0, v0);
        }

        gl.BindVertexArray(_vao);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        fixed (float* data = _vertices)
            gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(v * sizeof(float)), data,
                BufferUsageARB.StreamDraw);
        _shader!.Use();
        _shader.Set("uViewProjection", camera.RelativeViewProjection);
        _shader.Set("uTexture", 0);
        _shader.Set("uFogColor", fogColor);
        _shader.Set("uFog", liquid == EyeLiquid.Magma ? new Vector2(fogStart, fogEnd) : Vector2.Zero);
        _texture!.Bind(0);
        gl.Enable(EnableCap.DepthTest);
        gl.DepthMask(false);
        gl.Enable(EnableCap.Blend);
        gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        gl.Disable(EnableCap.CullFace);
        gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)(count * 6));
        gl.Enable(EnableCap.CullFace);
        gl.Disable(EnableCap.Blend);
        gl.DepthMask(true);
        gl.BindVertexArray(0);
        DrawnLastFrame = count;
    }

    private unsafe bool Load(string clientDataPath)
    {
        var pixels = AdtTerrainReader.ReadBlpPixels(clientDataPath, TexturePath);
        if (pixels is null)
        {
            Console.WriteLine($"[liquid] '{TexturePath}' not found - no specks under water");
            _unavailable = true;
            return false;
        }
        _texture = Texture.From2D(gl, pixels.Value.bgra, pixels.Value.width, pixels.Value.height,
            mipmaps: false, repeat: false);
        _shader = Shader.FromSource(gl, "underwater_motes", Vertex, Fragment);
        _vao = gl.GenVertexArray();
        _vbo = gl.GenBuffer();
        gl.BindVertexArray(_vao);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        const uint stride = FloatsPerVertex * sizeof(float);
        gl.EnableVertexAttribArray(0);
        gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, (void*)0);
        gl.EnableVertexAttribArray(1);
        gl.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, stride, (void*)(3 * sizeof(float)));
        gl.BindVertexArray(0);
        return true;
    }

    public void Dispose()
    {
        if (_vao != 0) gl.DeleteVertexArray(_vao);
        if (_vbo != 0) gl.DeleteBuffer(_vbo);
        _vao = _vbo = 0;
        _shader?.Dispose();
        _texture?.Dispose();
        _shader = null;
        _texture = null;
    }

    private const string Vertex = @"#version 330 core
layout (location = 0) in vec3 aPosition;   // relative to the eye
layout (location = 1) in vec2 aUv;
uniform mat4 uViewProjection;
out vec2 vUv;
out float vDistance;
void main()
{
    vUv = aUv;
    vDistance = length(aPosition);
    gl_Position = uViewProjection * vec4(aPosition, 1.0);
}";

    private const string Fragment = @"#version 330 core
in vec2 vUv;
in float vDistance;
uniform sampler2D uTexture;
uniform vec3 uFogColor;
uniform vec2 uFog;   // start, end; 0 0 = never fogged
out vec4 frag;
void main()
{
    vec4 texel = texture(uTexture, vUv);
    float fog = uFog.y <= 0.0 ? 0.0
        : clamp((vDistance - uFog.x) / max(uFog.y - uFog.x, 1.0), 0.0, 1.0);
    frag = vec4(mix(texel.rgb, uFogColor, fog), texel.a);
}";
}
