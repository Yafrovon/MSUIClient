using System.Numerics;
using MSUIClient.Engine;
using MSUIClient.Formats;
using Silk.NET.OpenGL;
using Shader = MSUIClient.Engine.Shader;
using Texture = MSUIClient.Engine.Texture;

namespace MSUIClient.World;

/// <summary>
/// The drawn stars, sun and moon, and the sun's and moon's glare. The discs belong to the sky:
/// they go between its gradient and its clouds, and the world paints over them. The glare is
/// drawn after the world and dims with how much of the disc the world leaves uncovered, which a
/// pair of occlusion queries answers one frame late.
/// </summary>
public sealed class CelestialRenderer : IDisposable
{
    private const string StarModel = @"Environments\Stars\Stars.m2";

    private readonly GL _gl;
    private readonly SkyboxRenderer _stars;
    private readonly Flare _sun = new(), _moon = new();
    private Shader? _shader;
    private Texture? _sunDisc, _sunGlare, _moonDisc, _moonGlare;
    private uint _vao;

    private sealed class Flare
    {
        public float Level, VisibleShare = 1f;
        public uint Visible, Total;
        public bool Pending;
    }

    public bool Enabled { get; set; } = true;
    public string Status { get; private set; } = "not loaded";
    public float SunGlareLevel => _sun.Level;
    public float MoonGlareLevel => _moon.Level;

    public CelestialRenderer(GL gl, ClientConfig config)
    {
        _gl = gl;
        _stars = new SkyboxRenderer(gl, config);
    }

    public void Load(MpqMount mpq, string clientDataPath, string shaderDir)
    {
        Texture? Read(string path)
        {
            var p = AdtTerrainReader.ReadBlpPixels(clientDataPath, path);
            return p is null ? null
                : Texture.From2D(_gl, p.Value.bgra, p.Value.width, p.Value.height, mipmaps: true, repeat: false);
        }
        _stars.LoadShaders(shaderDir);
        _stars.SetModel(mpq, StarModel);
        _sunDisc = Read(@"Textures\sunCenter.blp");
        _sunGlare = Read(@"Textures\sunGlare.blp");
        _moonDisc = Read(@"Textures\moon.blp");
        _moonGlare = Read(@"Textures\moonglare.blp");
        _shader = Shader.FromSource(_gl, "celestial", Vertex, Fragment);
        _vao = _gl.GenVertexArray();
        foreach (Flare flare in new[] { _sun, _moon })
        {
            flare.Visible = _gl.GenQuery();
            flare.Total = _gl.GenQuery();
        }
        Status = $"stars {(_stars.HasModel ? "yes" : "missing")}, sun {(_sunDisc is null ? "missing" : "yes")}, " +
                 $"moon {(_moonDisc is null ? "missing" : "yes")}";
        Console.WriteLine($"[sky] {Status}");
    }

    /// <summary>Over the sky's gradient and under its clouds. Depth is already off.</summary>
    public void RenderBodies(Camera camera, float hours, float storm, Vector3 tint)
    {
        if (!Enabled || _shader is null) return;
        float stars = CelestialLaw.StarAlpha(hours);
        if (stars > 0f)
        {
            _stars.Opacity = stars;
            _stars.Render(camera);
        }
        float alpha = CelestialLaw.StormAlpha(storm);
        _gl.Disable(EnableCap.DepthTest);
        _gl.DepthMask(false);
        Disc(camera, _sunDisc, CelestialLaw.SunDirection(hours), CelestialLaw.SunSize(hours), tint, alpha);
        Disc(camera, _moonDisc, CelestialLaw.MoonDirection(hours), CelestialLaw.MoonSize(hours), tint, alpha);
    }

    private void Disc(Camera camera, Texture? texture, Vector3 direction, float size, Vector3 tint, float alpha)
    {
        if (texture is null || direction.Z + size <= 0f || alpha <= 0f) return;
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        Quad(camera, texture, direction, 1f, size, new Vector4(tint, alpha), horizon: true);
        _gl.Disable(EnableCap.Blend);
    }

    /// <summary>After the whole world. <paramref name="open"/> is false inside a building.</summary>
    public void RenderGlare(Camera camera, float hours, float storm, Vector3 tint, CloudField? clouds,
        bool open, float seconds)
    {
        if (!Enabled || _shader is null) return;
        Glare(camera, _sun, _sunGlare, CelestialLaw.SunDirection(hours), CelestialLaw.SunSize(hours),
            CelestialLaw.SunFlareStrength(hours), moon: false);
        Glare(camera, _moon, _moonGlare, CelestialLaw.MoonDirection(hours), CelestialLaw.MoonSize(hours),
            CelestialLaw.MoonFlareStrength(hours), moon: true);

        void Glare(Camera view, Flare flare, Texture? texture, Vector3 direction, float discSize,
            float strength, bool moon)
        {
            // The cloud tile is Y up.
            float cloud = clouds is { Primed: true }
                ? clouds.Coverage(new Vector3(direction.X, direction.Z, direction.Y) * CelestialLaw.GlareDistance)
                : 0f;
            bool candidate = open && texture is not null && strength > 0f && direction.Z > 0f;
            if (candidate) Measure(view, flare, direction, discSize);
            float target = candidate
                ? CelestialLaw.GlareTarget(strength, direction.Z, cloud, moon, flare.VisibleShare) : 0f;
            flare.Level = CelestialLaw.Slew(flare.Level, target,
                moon ? CelestialLaw.MoonRise : CelestialLaw.SunRise, seconds);
            if (flare.Level <= 0.002f || texture is null) return;

            float facing = CelestialLaw.Facing(view.Forward, direction);
            float size = moon ? CelestialLaw.MoonGlareSize(hours) : 3f + 17f * facing;
            float alpha = (moon ? 0.1f + 0.9f * facing : 0.5f + 0.5f * facing) *
                          flare.Level * CelestialLaw.StormAlpha(storm);
            _gl.Disable(EnableCap.DepthTest);
            _gl.DepthMask(false);
            _gl.Enable(EnableCap.Blend);
            _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.One);
            Quad(view, texture, direction, CelestialLaw.GlareDistance, size, new Vector4(tint, alpha), horizon: false);
            _gl.Disable(EnableCap.Blend);
            _gl.DepthMask(true);
            _gl.Enable(EnableCap.DepthTest);
        }
    }

    /// <summary>
    /// Counts the disc's samples twice, against the world and without it. The answer arrives a
    /// frame or two later and is never waited for. A disc outside the picture keeps its last share.
    /// </summary>
    private void Measure(Camera camera, Flare flare, Vector3 direction, float size)
    {
        if (flare.Pending)
        {
            _gl.GetQueryObject(flare.Total, QueryObjectParameterName.ResultAvailable, out uint ready);
            if (ready == 0) return;
            _gl.GetQueryObject(flare.Visible, QueryObjectParameterName.Result, out uint visible);
            _gl.GetQueryObject(flare.Total, QueryObjectParameterName.Result, out uint total);
            if (total > 0) flare.VisibleShare = Math.Clamp(visible / (float)total, 0f, 1f);
        }
        _gl.ColorMask(false, false, false, false);
        _gl.DepthMask(false);
        _gl.Enable(EnableCap.DepthTest);
        _gl.BeginQuery(QueryTarget.SamplesPassed, flare.Visible);
        Quad(camera, null, direction, 1f, size, Vector4.One, horizon: false);
        _gl.EndQuery(QueryTarget.SamplesPassed);
        _gl.Disable(EnableCap.DepthTest);
        _gl.BeginQuery(QueryTarget.SamplesPassed, flare.Total);
        Quad(camera, null, direction, 1f, size, Vector4.One, horizon: false);
        _gl.EndQuery(QueryTarget.SamplesPassed);
        _gl.ColorMask(true, true, true, true);
        _gl.DepthMask(true);
        _gl.Enable(EnableCap.DepthTest);
        flare.Pending = true;
    }

    private void Quad(Camera camera, Texture? texture, Vector3 direction, float distance, float size,
        Vector4 color, bool horizon)
    {
        Vector3 right = Vector3.Cross(direction, Vector3.UnitZ);
        right = right.LengthSquared() > 1e-6f ? Vector3.Normalize(right) : Vector3.UnitX;
        Vector3 up = Vector3.Cross(right, direction);
        _shader!.Use();
        _shader.Set("uViewProjection", camera.RelativeViewProjection);
        _shader.Set("uCentre", direction * distance);
        _shader.Set("uRight", right * (size * 0.5f));
        _shader.Set("uUp", up * (size * 0.5f));
        _shader.Set("uColor", color);
        _shader.Set("uHorizon", horizon ? 1f : 0f);
        _shader.Set("uTextured", texture is null ? 0f : 1f);
        _shader.Set("uTexture", 0);
        texture?.Bind(0);
        _gl.Disable(EnableCap.CullFace);
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.TriangleStrip, 0, 4);
        _gl.BindVertexArray(0);
        _gl.Enable(EnableCap.CullFace);
    }

    public void Dispose()
    {
        _stars.Dispose();
        _sunDisc?.Dispose(); _sunGlare?.Dispose(); _moonDisc?.Dispose(); _moonGlare?.Dispose();
        foreach (Flare flare in new[] { _sun, _moon })
        {
            if (flare.Visible != 0) _gl.DeleteQuery(flare.Visible);
            if (flare.Total != 0) _gl.DeleteQuery(flare.Total);
            flare.Visible = flare.Total = 0;
        }
        if (_vao != 0) _gl.DeleteVertexArray(_vao);
        _vao = 0;
        _shader?.Dispose();
        _shader = null;
    }

    // Pinned just inside the far plane, so the depth test asks only "is anything in front?".
    private const string Vertex = @"#version 330 core
uniform mat4 uViewProjection;
uniform vec3 uCentre;
uniform vec3 uRight;
uniform vec3 uUp;
out vec2 vUv;
out vec3 vDirection;
void main()
{
    vec2 corner = vec2(float(gl_VertexID & 1), float(gl_VertexID >> 1));
    vUv = vec2(corner.x, 1.0 - corner.y);
    vec3 position = uCentre + uRight * (corner.x * 2.0 - 1.0) + uUp * (corner.y * 2.0 - 1.0);
    vDirection = position;
    vec4 clip = uViewProjection * vec4(position, 1.0);
    gl_Position = vec4(clip.xy, clip.w * 0.99999, clip.w);
}";

    private const string Fragment = @"#version 330 core
in vec2 vUv;
in vec3 vDirection;
uniform sampler2D uTexture;
uniform float uTextured;
uniform vec4 uColor;
uniform float uHorizon;   // 1 = fade to nothing at the horizon
out vec4 frag;
void main()
{
    vec4 c = uTextured > 0.5 ? texture(uTexture, vUv) * uColor : uColor;
    if (uHorizon > 0.5) c.a *= clamp(30.0 * normalize(vDirection).z, 0.0, 1.0);
    frag = c;
}";
}
