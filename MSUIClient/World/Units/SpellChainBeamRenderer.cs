using System.Numerics;
using MSUIClient.Engine;
using MSUIClient.Formats;
using Silk.NET.OpenGL;
using Shader = MSUIClient.Engine.Shader;
using Texture = MSUIClient.Engine.Texture;

namespace MSUIClient.World.Units;

/// <summary>
/// Depth-tested additive renderer for the reference client's LightningObject/CLightning lane.
/// Beam geometry is world-horizontal, spindle-tapered, re-jittered and advected every frame.
/// </summary>
public sealed class SpellChainBeamRenderer : IDisposable
{
    private sealed class Strand
    {
        public readonly List<Vector3> Points = [];
        public uint Random;
    }

    private sealed class BeamState
    {
        public readonly Dictionary<(int Hop, int Strand), Strand> Strands = [];
        public double LastNow;
        public float Phase;
    }

    private readonly GL _gl;
    private readonly MpqMount _mpq;
    private readonly Dictionary<long, BeamState> _states = [];
    private readonly Dictionary<string, Texture?> _textures =
        new(StringComparer.OrdinalIgnoreCase);
    private Shader? _shader;
    private uint _vao, _vbo, _ebo;
    private readonly List<Vector3> _fresh = [];

    public int BeamsDrawnLastFrame { get; private set; }
    public int StrandsDrawnLastFrame { get; private set; }
    public float FarClip { get; set; } = 777f;

    public SpellChainBeamRenderer(GL gl, MpqMount mpq)
    {
        _gl = gl;
        _mpq = mpq;
    }

    public unsafe void LoadShaders()
    {
        _shader = Shader.FromSource(_gl, "spell-chain-beam", VertexSource, FragmentSource);
        _vao = _gl.GenVertexArray();
        _vbo = _gl.GenBuffer();
        _ebo = _gl.GenBuffer();
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        const uint stride = 9 * sizeof(float);
        _gl.EnableVertexAttribArray(0);
        _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, (void*)0);
        _gl.EnableVertexAttribArray(1);
        _gl.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, stride,
            (void*)(3 * sizeof(float)));
        _gl.EnableVertexAttribArray(2);
        _gl.VertexAttribPointer(2, 4, VertexAttribPointerType.Float, false, stride,
            (void*)(5 * sizeof(float)));
        _gl.BindVertexArray(0);
    }

    public unsafe void Render(Camera camera, double now,
        IReadOnlyList<SpellChainBeamInstance> beams,
        Func<ulong, SpellUnitPose> unitPose, SpellEffectSource? effects = null)
    {
        BeamsDrawnLastFrame = 0;
        StrandsDrawnLastFrame = 0;
        if (_shader is null) return;

        var live = new HashSet<long>(beams.Select(beam => beam.Id));
        foreach (long stale in _states.Keys.Where(id => !live.Contains(id)).ToArray())
            _states.Remove(stale);

        _shader.Use();
        _shader.Set("uViewProjection", camera.RelativeViewProjection);
        _shader.Set("uView", camera.RelativeView);
        _shader.Set("uTexture", 0);
        _shader.Set("uFocus", 0);
        _shader.Set("uFarClip", FarClip);
        _gl.BindVertexArray(_vao);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.One);
        _gl.Enable(EnableCap.DepthTest);
        _gl.DepthMask(false);
        _gl.Disable(EnableCap.CullFace);

        foreach (SpellChainBeamInstance beam in beams)
        {
            if (ResolveTexture(beam.Effect.Texture) is not { } texture) continue;
            if (!_states.TryGetValue(beam.Id, out BeamState? state))
                _states[beam.Id] = state = new BeamState { LastNow = now };
            float dt = (float)Math.Clamp(now - state.LastNow, 0, .1);
            state.LastNow = now;
            float period = beam.Effect.ScrollPeriodSeconds;
            if (float.IsFinite(period) && period != 0f)
                state.Phase = (state.Phase + dt) % period;
            else
                state.Phase = 0f;
            float uScroll = period != 0f && float.IsFinite(period)
                ? -(state.Phase / period) : 0f;

            var nodes = new ulong[beam.Targets.Count + 1];
            nodes[0] = beam.Caster;
            for (int i = 0; i < beam.Targets.Count; i++) nodes[i + 1] = beam.Targets[i];
            bool drewBeam = false;
            for (int hop = 0; hop < beam.Targets.Count; hop++)
            {
                if (!SpellChainBeamLaw.HopVisible(beam, hop, now))
                {
                    ClearHop(state, hop);
                    continue;
                }
                SpellUnitPose fromPose = unitPose(nodes[hop]);
                SpellUnitPose toPose = unitPose(nodes[hop + 1]);
                if (!fromPose.Found || !toPose.Found)
                {
                    ClearHop(state, hop);
                    continue;
                }
                Vector3 from = hop == 0 ? CasterPoint(fromPose) :
                    DestinationPoint(fromPose, beam.DestinationAttachment);
                Vector3 to = DestinationPoint(toPose, beam.DestinationAttachment);
                if (beam.Ray.Active)
                {
                    // Match the Base attachment carrying the animated precast and
                    // its recoil. The shot occupies a single hit on the cast clock.
                    var root = fromPose.UnitTransform;
                    if (fromPose.Model != null && SpellAttachment.Resolve(fromPose.Model, 0x13) is { } foot)
                        root = SpellAttachment.World(fromPose.Model, foot, root, fromPose.BoneMatrix);
                    from = SpellChainBeamLaw.RayPoint(beam.Ray,root);
                    float age = (float)((now-beam.Started)*1000/beam.Effect.BoltLifeMs);
                    DrawRay(camera, texture, from, to, beam.Ray, age);
                    StrandsDrawnLastFrame++;
                    drewBeam = true;
                    continue;
                }
                for (int strandIndex = 0; strandIndex < beam.StrandCount; strandIndex++)
                {
                    var key = (hop, strandIndex);
                    if (!state.Strands.TryGetValue(key, out Strand? strand))
                    {
                        strand = new Strand
                        {
                            Random = unchecked((uint)(beam.Id * 0x9E3779B9L) ^
                                (uint)(hop * 0x85EBCA6B) ^ (uint)(strandIndex * 0xC2B2AE35))
                        };
                        state.Strands[key] = strand;
                    }
                    SpellChainBeamLaw.FreshPolyline(from, to, beam.Effect.NoiseScale,
                        ref strand.Random, _fresh, beam.Effect.AverageSegmentLength);
                    if (beam.Discharge)
                    {
                        // Leave both anchors fixed. The arcs fan out in the middle
                        // and contract towards one another as the current dies.
                        float age = (float)((now - beam.Started) / (beam.Expires - beam.Started));
                        float spread = Math.Min(1, Vector3.Distance(from, to) / 7) * (1 - .64f * age);
                        float height = (strandIndex - (beam.StrandCount - 1) * .5f) * .77f;
                        for (int j = 1; j < _fresh.Count - 1; j++)
                            _fresh[j] += Vector3.UnitZ * (height * spread * MathF.Sin(MathF.PI * j / (_fresh.Count - 1)));
                    }
                    SpellChainBeamLaw.Advect(strand.Points, _fresh);
                    DrawStrand(camera, texture, strand.Points,
                        Math.Max(0f, beam.Effect.HalfWidth), uScroll);
                    StrandsDrawnLastFrame++;
                    drewBeam = true;
                }
                // The beam keeps its own colour. The spell's colour winds around it.
                if (beam.Coil > 0 && beam.Coil <= Engine.UI.SpellStudioLaw.Colours.Length)
                    DrawCoil(camera, texture, from, to, beam.Coil - 1, now, beam.Effect.HalfWidth);
            }
            if (drewBeam) BeamsDrawnLastFrame++;
        }

        if (effects != null)
        {
            _shader.Set("uFocus",6);
            foreach (var (hand,end,colour,age) in effects.ChargeStreams(now,unitPose))
            {
                var line = end-hand;
                var across = Vector3.Cross(line,camera.Position-hand);
                if (across.LengthSquared() < 1e-8f || line.LengthSquared() < .01f) continue;
                across = Vector3.Normalize(across)*.105f;
                WriteVertex(_rayVertices,0,across,0,0);
                WriteVertex(_rayVertices,9,-across,0,1);
                WriteVertex(_rayVertices,18,line+across,1,0);
                WriteVertex(_rayVertices,27,line-across,1,1);
                _shader.Set("uRay",new Vector4(colour,age));
                Submit(camera,null,hand,_rayVertices,RayIndices);
                StrandsDrawnLastFrame++;
            }
            _shader.Set("uFocus",0);
        }
        _gl.Enable(EnableCap.CullFace);
        _gl.DepthMask(true);
        _gl.Disable(EnableCap.Blend);
        _gl.BindVertexArray(0);
    }

    private static void ClearHop(BeamState state, int hop)
    {
        foreach (var pair in state.Strands)
            if (pair.Key.Hop == hop)
                pair.Value.Points.Clear();
    }

    private unsafe void DrawStrand(Camera camera, Texture texture,
        IReadOnlyList<Vector3> points, float halfWidth, float uScroll)
    {
        if (points.Count < 2) return;
        int pairs = points.Count;
        var perpendiculars = new Vector3[pairs - 1];
        for (int i = 0; i + 1 < pairs; i++)
        {
            Vector3 d = points[i + 1] - points[i];
            Vector3 p = new(-d.Y, d.X, 0f);
            perpendiculars[i] = p.Length() > SpellChainBeamLaw.PerpendicularEpsilon
                ? Vector3.Normalize(p) : p;
        }
        Vector3 anchor = (points[0] + points[^1]) * .5f;
        var vertices = new float[pairs * 18];
        for (int i = 0; i < pairs; i++)
        {
            Vector3 top, bottom;
            float vTop, vBottom;
            if (i == 0 || i == pairs - 1)
            {
                top = bottom = points[i];
                vTop = vBottom = .5f;
            }
            else
            {
                Vector3 axis = (perpendiculars[i - 1] + perpendiculars[i]) *
                    (.5f * halfWidth);
                top = points[i] + axis;
                bottom = points[i] - axis;
                vTop = 0f;
                vBottom = 1f;
            }
            float u = i / (float)(pairs - 1) + uScroll;
            WriteVertex(vertices, i * 18, top - anchor, u, vTop);
            WriteVertex(vertices, i * 18 + 9, bottom - anchor, u, vBottom);
        }
        Submit(camera,texture,anchor,vertices,BuildIndices(pairs));
    }

    private const int CoilSteps = 160, CoilMotes = 48;
    private static readonly uint[] CoilIndices = BuildIndices(CoilSteps + 1);
    private static readonly uint[] MoteIndices = BuildQuadIndices(CoilMotes);
    private readonly float[] _coilVertices = new float[(CoilSteps + 1) * 18];
    private readonly float[] _moteVertices = new float[CoilMotes * 36];

    // One strand in the spell's own colour, wound close around the beam and no wider or
    // brighter than it, so the beam stays the subject. The helix swells from nothing at
    // both ends and its pattern runs from the target back to the caster. Blending is
    // additive, so nothing hides anything by itself: each vertex carries how far it sits
    // beside the beam and whether it is on the far side, and the shader drops the strand
    // where it crosses behind. Small motes slide from the strand into the beam.
    private void DrawCoil(Camera camera, Texture texture, Vector3 from, Vector3 to, int palette, double now,
        float beamHalfWidth)
    {
        Vector3 axis = to - from;
        float length = axis.Length();
        if (length < .5f) return;
        Vector3 along = axis / length;
        Vector3 u = Vector3.Normalize(Vector3.Cross(along, MathF.Abs(along.Z) > .9f ? Vector3.UnitX : Vector3.UnitZ));
        Vector3 v = Vector3.Cross(along, u);
        float width = Math.Clamp(beamHalfWidth, .03f, .09f);
        float turns = MathF.Max(3, length / 1.1f), drift = (float)(now * .85 % 1);
        Vector3 Radial(float t)
        {
            float angle = MathF.Tau * (turns * t + drift);
            float radius = (.1f + width) * MathF.Pow(MathF.Sin(MathF.PI * t), .55f);
            return radius * (MathF.Cos(angle) * u + MathF.Sin(angle) * v);
        }
        Vector3 ToEye(Vector3 local)
        {
            Vector3 d = camera.Position - (from + local);
            return d.LengthSquared() > 1e-9f ? Vector3.Normalize(d) : Vector3.UnitZ;
        }
        for (int i = 0; i <= CoilSteps; i++)
        {
            float t = i / (float)CoilSteps;
            Vector3 radial = Radial(t), point = axis * t + radial;
            Vector3 tangent = axis * .004f + Radial(MathF.Min(1, t + .002f)) - Radial(MathF.Max(0, t - .002f));
            Vector3 eye = ToEye(axis * t);
            Vector3 side = Vector3.Cross(along, eye);
            side = side.LengthSquared() > 1e-9f ? Vector3.Normalize(side) : Vector3.Zero;
            Vector3 across = Vector3.Cross(tangent, eye);
            across = across.LengthSquared() > 1e-12f ? Vector3.Normalize(across) * width : Vector3.Zero;
            float nearer = Vector3.Dot(radial, eye);
            WriteVertex(_coilVertices, i * 18, point + across, t, 0, Vector3.Dot(radial + across, side), nearer);
            WriteVertex(_coilVertices, i * 18 + 9, point - across, t, 1, Vector3.Dot(radial - across, side), nearer);
        }
        Vector3 colour = Engine.UI.SpellStudioLaw.Colours[palette].Main;
        _shader!.Set("uFocus", 4);
        // Only the beam's bright core hides the strand, not the whole of its soft quad.
        _shader.Set("uCoil", MathF.Min(width, .035f));
        _shader.Set("uRay", new Vector4(colour, .6f));
        Submit(camera, texture, from, _coilVertices, CoilIndices);
        StrandsDrawnLastFrame++;

        // Each mote keeps a station along the beam and rides the strand's turning radius
        // inward, so it leaves the strand, closes on the beam and is gone when it arrives.
        int motes = Math.Clamp((int)(length * 4.4f), 8, CoilMotes);
        Array.Clear(_moteVertices);
        for (int k = 0; k < motes; k++)
        {
            float seed = Fraction(MathF.Sin(k * 12.9898f) * 43758.547f);
            float phase = Fraction((float)(now * (.8 + .6 * seed) % 1000) + seed * 9.7f);
            float t = .07f + .86f * Fraction(seed * 7.31f + k * .618f) - .02f * phase;
            Vector3 centre = axis * t + Radial(t) * MathF.Pow(1 - phase, 1.5f);
            Vector3 eye = ToEye(centre);
            Vector3 right = Vector3.Cross(eye, along);
            right = right.LengthSquared() > 1e-9f ? Vector3.Normalize(right) : Vector3.Zero;
            Vector3 up = Vector3.Cross(right, eye);
            float size = .06f + .045f * Fraction(seed * 3.77f);
            float alpha = MathF.Min(1, phase * 9) * (1 - phase * phase) * .9f;
            int o = k * 36;
            WriteVertex(_moteVertices, o, centre - right * size - up * size, 0, 0, phase, alpha);
            WriteVertex(_moteVertices, o + 9, centre + right * size - up * size, 1, 0, phase, alpha);
            WriteVertex(_moteVertices, o + 18, centre - right * size + up * size, 0, 1, phase, alpha);
            WriteVertex(_moteVertices, o + 27, centre + right * size + up * size, 1, 1, phase, alpha);
        }
        _shader.Set("uFocus", 5);
        Submit(camera, texture, from, _moteVertices, MoteIndices);
        _shader.Set("uFocus", 0);
    }

    private static float Fraction(float x) => x - MathF.Floor(x);

    private static uint[] BuildQuadIndices(int quads)
    {
        var indices = new uint[quads * 6];
        for (uint q = 0; q < (uint)quads; q++)
        {
            uint b = q * 4;
            uint[] one = [b, b + 1, b + 2, b + 1, b + 3, b + 2];
            one.CopyTo(indices, (int)q * 6);
        }
        return indices;
    }

    private static readonly uint[] RayIndices = BuildIndices(2);
    private readonly float[] _rayVertices = new float[36];

    private void DrawRay(Camera camera, Texture texture, Vector3 from, Vector3 to, SpellRay ray, float age)
    {
        Vector3 axis = to-from, across = Vector3.Cross(axis,camera.Position-from);
        if (across.LengthSquared() < 1e-9f) return;
        across = Vector3.Normalize(across) * (ray.Focus == RayFocus.Furnace ? .84f : .68f);
        // Roughly two frames to touch the destination. The afterimage shrinks
        // back to a filament while the target bloom expands.
        float reach = Math.Clamp(age * 6.4f, .02f, 1);
        WriteVertex(_rayVertices, 0, across, 0, 0);
        WriteVertex(_rayVertices, 9, -across, 0, 1);
        WriteVertex(_rayVertices, 18, axis*reach+across, reach, 0);
        WriteVertex(_rayVertices, 27, axis*reach-across, reach, 1);
        _shader!.Set("uFocus", (int)ray.Focus);
        _shader.Set("uRay",new Vector4(Engine.UI.SpellStudioLaw.Colours[ray.Palette].Main,age));
        Submit(camera,texture,from,_rayVertices,RayIndices);
        _shader.Set("uFocus", 0);
    }

    private unsafe void Submit(Camera camera, Texture? texture, Vector3 anchor, float[] vertices, uint[] indices)
    {
        texture?.Bind(0);
        _shader!.Set("uAnchor", anchor - camera.Position);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        fixed (float* p = vertices)
            _gl.BufferData(BufferTargetARB.ArrayBuffer,
                (nuint)(vertices.Length * sizeof(float)), p, BufferUsageARB.StreamDraw);
        _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        fixed (uint* p = indices)
            _gl.BufferData(BufferTargetARB.ElementArrayBuffer,
                (nuint)(indices.Length * sizeof(uint)), p, BufferUsageARB.StreamDraw);
        _gl.DrawElements(PrimitiveType.Triangles, (uint)indices.Length,
            DrawElementsType.UnsignedInt, (void*)0);
    }

    private static Vector3 CasterPoint(in SpellUnitPose pose)
    {
        if (pose.Model?.Events.FirstOrDefault(e => e.Identifier == "$CSL") is { } marker)
            return ModelPoint(pose, marker.Bone, marker.Position);
        float height = pose.Model?.Sequences.FirstOrDefault(s => s.AnimationId == 0)
            ?.BoundsZExtent ?? pose.Model?.Sequences.FirstOrDefault()?.BoundsZExtent ?? 0f;
        float scale = new Vector3(pose.UnitTransform.M11, pose.UnitTransform.M12,
            pose.UnitTransform.M13).Length();
        return pose.Position + Vector3.UnitZ * (height * scale * .75f);
    }

    private static Vector3 DestinationPoint(in SpellUnitPose pose, ushort requested)
    {
        if (pose.Model is null) return pose.Position;
        SpellAttachment.Point? point = requested != SpellVisualCatalog.NoMissileAttachment
            ? SpellAttachment.ResolveExact(pose.Model, requested) : null;
        point ??= SpellAttachment.ResolveExact(pose.Model, 0x22);
        if (point is null) return pose.Position;
        Matrix4x4 world = SpellAttachment.World(pose.Model, point.Value,
            pose.UnitTransform, pose.BoneMatrix);
        return new Vector3(world.M41, world.M42, world.M43);
    }

    private static Vector3 ModelPoint(in SpellUnitPose pose, ushort bone, Vector3 local)
    {
        if (pose.BoneMatrix(bone) is not { } model) return pose.Position;
        Vector3 pivot = pose.Model is { } m && bone < m.Bones.Count
            ? m.Bones[bone].Pivot : Vector3.Zero;
        Matrix4x4 world = Matrix4x4.CreateTranslation(local - pivot) * model * pose.UnitTransform;
        return new Vector3(world.M41, world.M42, world.M43);
    }

    private Texture? ResolveTexture(string rawPath)
    {
        string path = rawPath.Replace('/', Path.DirectorySeparatorChar);
        if (path.Length == 0) return null;
        if (_textures.TryGetValue(path, out Texture? cached)) return cached;
        byte[]? bytes = _mpq.ReadFile(path);
        if (bytes is null) return _textures[path] = null;
        try
        {
            byte[] pixels = BlpDecoder.GetPixels(bytes, 0, out int width, out int height);
            return _textures[path] = Texture.From2D(_gl, pixels, width, height,
                mipmaps: true, repeat: true);
        }
        catch
        {
            return _textures[path] = null;
        }
    }

    private static uint[] BuildIndices(int pairs)
    {
        var indices = new uint[(pairs - 1) * 6];
        for (uint pair = 0; pair + 1 < (uint)pairs; pair++)
        {
            uint b = pair * 2;
            int o = (int)pair * 6;
            indices[o] = b;
            indices[o + 1] = b + 1;
            indices[o + 2] = b + 2;
            indices[o + 3] = b + 1;
            indices[o + 4] = b + 3;
            indices[o + 5] = b + 2;
        }
        return indices;
    }

    private static void WriteVertex(float[] vertices, int offset, Vector3 point,
        float u, float v, float first, float second)
    {
        WriteVertex(vertices, offset, point, u, v);
        vertices[offset + 5] = first;
        vertices[offset + 6] = second;
    }

    private static void WriteVertex(float[] vertices, int offset, Vector3 point,
        float u, float v)
    {
        vertices[offset] = point.X;
        vertices[offset + 1] = point.Y;
        vertices[offset + 2] = point.Z;
        vertices[offset + 3] = u;
        vertices[offset + 4] = v;
        vertices[offset + 5] = 1f;
        vertices[offset + 6] = 1f;
        vertices[offset + 7] = 1f;
        vertices[offset + 8] = 1f;
    }

    public void Dispose()
    {
        foreach (Texture? texture in _textures.Values) texture?.Dispose();
        if (_ebo != 0) _gl.DeleteBuffer(_ebo);
        if (_vbo != 0) _gl.DeleteBuffer(_vbo);
        if (_vao != 0) _gl.DeleteVertexArray(_vao);
        _shader?.Dispose();
    }

    private const string VertexSource = @"#version 330 core
layout(location=0) in vec3 aPosition;
layout(location=1) in vec2 aUV;
layout(location=2) in vec4 aColor;
uniform mat4 uViewProjection;
uniform mat4 uView;
uniform vec3 uAnchor;
out vec2 vUV;
out vec4 vColor;
out float vEyeDepth;
void main(){ vec3 p=aPosition+uAnchor; vUV=aUV; vColor=aColor; vEyeDepth=-(uView*vec4(p,1.0)).z; gl_Position=uViewProjection*vec4(p,1.0); }";

    private const string FragmentSource = @"#version 330 core
in vec2 vUV;
in vec4 vColor;
in float vEyeDepth;
uniform sampler2D uTexture;
uniform int uFocus;
uniform vec4 uRay;
uniform float uCoil;
uniform float uFarClip;
out vec4 FragColor;
float glow(float d) { return exp(-d*d); }
void main(){
    if(uFarClip>0.0 && vEyeDepth>uFarClip) discard;
    if(uFocus==6){
        float u=vUV.x, y=vUV.y*2.-1., t=uRay.w;
        float pulse=pow(.5+.5*cos(16.*u-12.*t),8.);
        float d=y-.14*sin(23.*u-9.*t)*sin(3.14159*u);
        float power=smoothstep(0.,.6,t)*(.5+.5*pulse);
        vec3 colour=uRay.rgb*glow(d*2.)+mix(uRay.rgb,vec3(1.),.52)*glow(d*9.);
        FragColor=vec4(colour,power*.71);
        return;
    }
    if(uFocus==4){
        // vColor.r is how far this point sits beside the beam, vColor.g how much nearer
        // the eye than the beam it is. On the far side the strand gives way to the beam.
        float d=vUV.y*2.-1.;
        float ends=smoothstep(0.,.07,vUV.x)*smoothstep(1.,.93,vUV.x);
        float behind=smoothstep(0.,.035,-vColor.g);
        float beside=smoothstep(uCoil*.6,uCoil*1.7,abs(vColor.r));
        FragColor=vec4(uRay.rgb,uRay.w*ends*glow(d*2.2)*mix(1.,beside*.8,behind));
        return;
    }
    if(uFocus==5){
        // A mote: vColor.r runs from 0 at the strand to 1 at the beam, vColor.g is its strength.
        float r=length(vUV*2.-1.);
        FragColor=vec4(mix(uRay.rgb,vec3(1.),vColor.r*.55),vColor.g*glow(r*2.3)*step(r,1.));
        return;
    }
    if(uFocus!=0){
        float x=vUV.x, t=uRay.w, y=vUV.y*2.-1.;
        float span=sin(3.14159*x), decay=1.-smoothstep(.25,1.,t);
        float width=.12+.88*decay;
        float p=28.*x-34.*t;
        float d=y/width;
        float core, aura;
        if(uFocus==1){
            float fire=sin(p)+.52*sin(p*2.7)+.33*cos(57.*x+18.*t);
            float r=d/(1.+.14*fire);
            core=glow(r*7.)+.45*glow(r*16.);
            aura=1.23*glow(r*3.3)+.43*glow(d*1.95)
                 +.56*glow((abs(d)-.33*span-.057*fire)*32.);
        } else if(uFocus==2){
            float fan=.42*span*decay;
            core=glow(d*21.)+.88*glow((abs(d)-fan)*46.);
            aura=glow(d*6.)+.53*glow((abs(d)-fan)*9.)+.8*glow((abs(d)-fan*.63)*66.);
        } else {
            float wave=.54*span*sin(x*12.-t*12.);
            core=.42*glow(d*34.)+glow((abs(d)-abs(wave))*19.);
            aura=.77*glow(d*2.55)+.8*glow((abs(d)-abs(wave))*6.)+.8*glow((d+.67*wave)*37.);
        }
        FragColor=vec4(uRay.rgb*aura+vec3(1.,.97,.92)*core,decay*(1.-smoothstep(.87,1.,abs(y))));
        return;
    }
    FragColor=texture(uTexture,vUV)*vColor;
    if(FragColor.a < (1.0/255.0)) discard;
}";
}
