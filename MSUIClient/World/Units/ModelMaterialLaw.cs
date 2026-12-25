using System.Numerics;
using System.Runtime.CompilerServices;
using MSUIClient.Formats;

namespace MSUIClient.World.Units;

/// <summary>
/// The material rules every model drawer shares: units, mounts, worn items, doodads,
/// gameobjects and spell models. The shaders carry the same arithmetic; the pure copies here
/// are what the clinical checks run.
/// </summary>
public static class ModelMaterialLaw
{
    // ── blending ────────────────────────────────────────────────────────────

    /// <summary>
    /// 0 = an ordinary batch, 1 = Mod (blend 5), 2 = Mod2x (blend 6). A modulate batch multiplies
    /// what is already on screen, so its texel is a factor and not a colour: it takes no light
    /// and no tint, and it fades and fogs toward the factor that changes nothing.
    /// </summary>
    public static int ModulateClass(int blend) => blend switch { 5 => 1, 6 => 2, _ => 0 };

    /// <summary>The factor that leaves the framebuffer alone: white for Mod, byte 128 for Mod2x.</summary>
    public static float ModulateIdentity(int modulateClass) => modulateClass == 2 ? 128f / 255f : 1f;

    /// <summary>
    /// The colour a batch hands to the blend equation, before fog. <paramref name="alpha"/> is the
    /// body's fade times the batch's authored alpha.
    /// </summary>
    public static Vector4 Output(int blend, Vector4 texel, Vector3 tint, Vector3 light, float alpha)
    {
        int modulate = ModulateClass(blend);
        var rgb = new Vector3(texel.X, texel.Y, texel.Z);
        if (modulate != 0)
            return new Vector4(Vector3.Lerp(new Vector3(ModulateIdentity(modulate)), rgb,
                Math.Clamp(alpha, 0f, 1f)), 1f);
        // An opaque material never reads its texture's alpha, not even while the body fades.
        return new Vector4(rgb * tint * light, blend == 0 ? alpha : texel.W * alpha);
    }

    /// <summary>
    /// The hovered or targeted lift: the scene's ambient joins the light sum and the sum still
    /// saturates. Light that already passed 1 (a bright lamp) is never pulled down by it.
    /// </summary>
    public static Vector3 Highlighted(Vector3 light, Vector3 lift)
        => Vector3.Max(light, Vector3.Min(light + lift, Vector3.One));

    // ── texture transforms ──────────────────────────────────────────────────

    /// <summary>
    /// One batch's texture transform as the shaders take it:
    /// uv' = uv + (Linear.xy · uv, Linear.zw · uv) + Offset. The default value changes nothing,
    /// which is also what an unset uniform reads as.
    /// </summary>
    public readonly record struct UvTransform(Vector4 Linear, Vector2 Offset)
    {
        public Vector2 Apply(Vector2 uv) => uv + Offset + new Vector2(
            Linear.X * uv.X + Linear.Y * uv.Y, Linear.Z * uv.X + Linear.W * uv.Y);
    }

    /// <summary>
    /// Translate, then scale, then rotate, both about the texture's centre. The rotation is the
    /// file's quaternion as stored: only its z and w turn a 2D coordinate.
    /// </summary>
    public static UvTransform Compose(Vector3 translation, Vector4 rotation, Vector3 scale)
    {
        if (!float.IsFinite(translation.X) || !float.IsFinite(translation.Y)) translation = Vector3.Zero;
        if (!float.IsFinite(rotation.Z) || !float.IsFinite(rotation.W)) rotation = Vector4.UnitW;
        if (!float.IsFinite(scale.X) || !float.IsFinite(scale.Y)) scale = Vector3.One;

        float cos = 1f - 2f * rotation.Z * rotation.Z;
        float sin = 2f * rotation.Z * rotation.W;
        float a = scale.X * cos, b = -scale.Y * sin;
        float c = scale.X * sin, d = scale.Y * cos;
        float x = translation.X - 0.5f, y = translation.Y - 0.5f;
        return new UvTransform(new Vector4(a - 1f, b, c, d - 1f),
            new Vector2(0.5f + a * x + b * y, 0.5f + c * x + d * y));
    }

    /// <summary>
    /// Sample a texture transform on one sequence's clock, or with a negative
    /// <paramref name="sequence"/> on the model's absolute timeline (animated scenery).
    /// </summary>
    public static UvTransform Sample(M2TextureTransform? transform, M2Model model, int sequence, float seconds)
    {
        if (transform is null) return default;
        bool absolute = sequence < 0;
        Vector3 translation = absolute
            ? M2TrackSampling.AbsoluteVector(transform.Translation, model, seconds, Vector3.Zero)
            : M2TrackSampling.Vector(transform.Translation, model, sequence, seconds, Vector3.Zero);
        // Nearly every transform only slides. That path stays exact and costs nothing extra.
        if (transform.Rotation.Keys.Count == 0 && transform.Scale.Keys.Count == 0)
            return float.IsFinite(translation.X) && float.IsFinite(translation.Y)
                ? new UvTransform(Vector4.Zero, new Vector2(translation.X, translation.Y))
                : default;
        Vector4 rotation = absolute
            ? M2TrackSampling.AbsoluteRaw4(transform.Rotation, model, seconds, Vector4.UnitW)
            : M2TrackSampling.Raw4(transform.Rotation, model, sequence, seconds, Vector4.UnitW);
        Vector3 scale = absolute
            ? M2TrackSampling.AbsoluteVector(transform.Scale, model, seconds, Vector3.One)
            : M2TrackSampling.Vector(transform.Scale, model, sequence, seconds, Vector3.One);
        return Compose(translation, rotation, scale);
    }

    /// <summary>The animated transform of one texture unit, or null when the file authors none.</summary>
    public static M2TextureTransform? TransformFor(M2Model model, M2Batch batch, int unit)
    {
        int index = unit == 0 ? model.GetTextureTransformForBatch(batch)
            : model.GetTextureTransformForBatchUnit(batch, unit);
        return index >= 0 && model.TextureTransforms[index].HasKeys ? model.TextureTransforms[index] : null;
    }

    // ── texture coordinates ─────────────────────────────────────────────────

    /// <summary>Where a texture unit's coordinates come from. The shaders take the same numbers.</summary>
    public const int CoordinateUv0 = 0, CoordinateUv1 = 1, CoordinateEnvironment = 2;

    public static int CoordinateSource(M2Model model, M2Batch batch, int unit)
        => model.UsesEnvironmentMapForBatchUnit(batch, unit) ? CoordinateEnvironment
            : model.GetTextureCoordinateForBatchUnit(batch, unit) == 1 ? CoordinateUv1
            : CoordinateUv0;

    /// <summary>
    /// GLSL for the coordinate step, shared by every model vertex shader that is built in code.
    /// attached.vert and doodad.vert carry the same body because they are files.
    /// </summary>
    public const string CoordinateGlsl = @"
uniform vec2 uUvOffset;    // texture unit 0: translation
uniform vec4 uUvLinear;    // texture unit 0: rotation and scale, minus identity
uniform vec2 uUvOffset2;
uniform vec4 uUvLinear2;
uniform int uUvSource;     // 0 = UV0, 1 = UV1, 2 = reflection
uniform int uUvSource2;
vec2 environmentUv(vec3 viewPosition, vec3 viewNormal){
    vec3 r = viewPosition - 2.0 * dot(viewPosition, viewNormal) * viewNormal;
    float len = length(r);
    return len > 0.000001 ? r.xy / len * 0.5 + vec2(0.5) : vec2(0.5);
}
vec2 modelUv(int source, vec2 uv0, vec2 uv1, vec2 offset, vec4 linear, vec2 reflection){
    if (source == 2) return reflection;
    vec2 uv = source == 1 ? uv1 : uv0;
    return uv + offset + vec2(dot(linear.xy, uv), dot(linear.zw, uv));
}
";

    // ── draw order ──────────────────────────────────────────────────────────

    private static readonly ConditionalWeakTable<M2Model, int[]> Orders = new();

    /// <summary>
    /// File indices of a model's batches in the order they are drawn: opaque and cutout first, as
    /// filed (the depth buffer settles them), then the blended ones by priority plane, material
    /// kind and layer. The file's own order only settles what is left.
    /// </summary>
    public static int[] DrawOrder(M2Model model) => Orders.GetValue(model, static m =>
    {
        int[] order = new int[m.Batches.Count];
        for (int i = 0; i < order.Length; i++) order[i] = i;
        // The index is the last key, so Array.Sort's instability cannot show.
        Array.Sort(order, (a, b) => CompareBatches(m, a, b));
        return order;
    });

    private static int CompareBatches(M2Model model, int left, int right)
    {
        M2Batch a = model.Batches[left], b = model.Batches[right];
        bool blendedA = BlendOf(model, a) >= 2, blendedB = BlendOf(model, b) >= 2;
        if (blendedA != blendedB) return blendedA ? 1 : -1;
        if (!blendedA) return left.CompareTo(right);
        int order = a.PriorityPlane.CompareTo(b.PriorityPlane);
        if (order == 0) order = MaterialKind(model, a).CompareTo(MaterialKind(model, b));
        if (order == 0) order = a.MaterialLayer.CompareTo(b.MaterialLayer);
        return order != 0 ? order : left.CompareTo(right);
    }

    private static int BlendOf(M2Model model, M2Batch batch)
        => batch.MaterialIndex < model.RenderFlags.Count
            ? model.RenderFlags[batch.MaterialIndex].BlendingMode : 0;

    /// <summary>
    /// The client's vertex-program number for a batch, which its transparent sort compares before
    /// the layer: fogged and lit states first, then how each texture unit gets its coordinates.
    /// Skinning would add the same amount to every batch of a skinned model and is left out.
    /// </summary>
    public static int MaterialKind(M2Model model, M2Batch batch)
    {
        ushort flags = batch.MaterialIndex < model.RenderFlags.Count
            ? model.RenderFlags[batch.MaterialIndex].Flags : (ushort)0;
        int state = ((flags & 0x2) == 0 ? 1 : 0) + ((flags & 0x1) == 0 ? 2 : 0);
        return 5 * (3 * (3 * state + Stage(0)) + Stage(1));

        int Stage(int unit) => unit >= batch.TextureCount ? 0
            : model.UsesEnvironmentMapForBatchUnit(batch, unit) ? 2
            : model.GetTextureTransformForBatchUnit(batch, unit) >= 0 ? 1 : 0;
    }

    /// <summary>
    /// Reorder a list built in file order, one entry per batch whose submesh exists, into draw
    /// order. A list of any other length is returned as it is.
    /// </summary>
    public static void ToDrawOrder<T>(M2Model model, List<T> perBatch)
    {
        var slot = new int[model.Batches.Count];
        int count = 0;
        for (int i = 0; i < slot.Length; i++)
            slot[i] = model.Batches[i].SubmeshIndex < model.Submeshes.Count ? count++ : -1;
        if (count != perBatch.Count) return;
        T[] filed = perBatch.ToArray();
        int next = 0;
        foreach (int index in DrawOrder(model))
            if (slot[index] >= 0) perBatch[next++] = filed[slot[index]];
    }

    // ── picking ─────────────────────────────────────────────────────────────

    private const byte NotSelectable = 0x08;

    /// <summary>
    /// Which submeshes the mouse may hit. A texture unit flagged 0x08 is scenery around the object
    /// (an aura disc, a cage's glow) and the ray passes through it; a submesh stays selectable when
    /// any unit without the flag draws it. Null for the many models that flag nothing.
    /// </summary>
    public static bool[]? SelectableSubmeshes(M2Model model) => Selectable.GetValue(model, static m =>
        new SelectableSet(FindSelectable(m))).Submeshes;

    private sealed record SelectableSet(bool[]? Submeshes);
    private static readonly ConditionalWeakTable<M2Model, SelectableSet> Selectable = new();

    private static bool[]? FindSelectable(M2Model model)
    {
        if (!model.Batches.Any(batch => (batch.Flags & NotSelectable) != 0)) return null;
        var selectable = new bool[model.Submeshes.Count];
        var drawn = new bool[selectable.Length];
        foreach (M2Batch batch in model.Batches)
        {
            if (batch.SubmeshIndex >= selectable.Length) continue;
            drawn[batch.SubmeshIndex] = true;
            if ((batch.Flags & NotSelectable) == 0) selectable[batch.SubmeshIndex] = true;
        }
        // A submesh no batch draws says nothing about selection: leave it to the caller.
        for (int i = 0; i < selectable.Length; i++) selectable[i] |= !drawn[i];
        return selectable;
    }
}
