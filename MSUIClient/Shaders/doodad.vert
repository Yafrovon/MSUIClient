#version 330 core

// MSUI Client - M2 doodad vertex shader.
//
// FORKED FROM wmo.vert ON PURPOSE. Doodads used to load wmo.vert/wmo.frag
// directly, which meant any change made for props risked changing how building
// walls light. The interior wall lighting is baked MOCV and is correct; it must
// not move. This pair exists so the two can diverge safely.
//
// Vertices arrive in M2 model space. The instance matrix (or uModel) carries
// the whole placement into WoW world space (X north, Y west, Z up), so lighting
// and fog match terrain exactly as they do for buildings.
//
// Both matrices are uploaded with transpose = false. System.Numerics stores
// row-major, GL reads those bytes as column-major, and that flip is the one
// GLSL wants - so M * vec4(pos, 1.0) is correct here.
//
// ASCII ONLY. Some GLSL compilers abort with a bogus "pre-mature EOF" on any
// non-ASCII byte, even inside a comment.

layout (location = 0) in vec3 aPosition;
layout (location = 1) in vec3 aNormal;
layout (location = 2) in vec2 aUV;
layout (location = 3) in vec4 aInstanceRow0;
layout (location = 4) in vec4 aInstanceRow1;
layout (location = 5) in vec4 aInstanceRow2;
layout (location = 6) in vec4 aInstanceRow3;

// PER-INSTANCE BAKED INTERIOR LIGHT.
//   rgb = MODD.color / 255, the light Blizzard baked into this one placement
//         when the WMO was authored. Same scale as raw MOCV, so it goes through
//         the same uVertexColorScale the walls use and a barrel ends up lit
//         like the floor it stands on.
//   a   = how much DAYLIGHT to use instead. 0 = fully interior, 1 = fully
//         exterior, values between fade a prop standing in a doorway.
//
// The default value of a disabled vertex attribute is (0, 0, 0, 1), which is
// exactly "no baked light, full daylight" - so a doodad that never gets an
// interior light assigned renders precisely as it did before this shader
// existed. That default is load-bearing: terrain doodads never set it.
layout (location = 7) in vec4 aInstanceLight;

// Per-instance appear-fade START time, in the same seconds as uNow. <= 0 means
// "no fade / already resident" (the GL default for a disabled attribute is 0,
// which is exactly opaque). Set to the spawn time for a model streamed in while
// the world is visible, so it eases in instead of popping. See model_fade.rs.
layout (location = 8) in float aAppearStart;

// Per-instance hover highlight: 1 for the server gameobject under the mouse
// (uHighlightColor in doodad.frag is its strength), 0 for everything else. The GL default for a disabled
// attribute is 0, so static terrain doodads never brighten.
layout (location = 9) in float aHighlight;
layout (location = 10) in vec2 aUV1;

uniform mat4 uViewProjection;
uniform mat4 uModel;
uniform mat4 uModelViewProjection;
uniform int  uUseInstancing;
uniform vec4 uWorldClipPlane;
// Quest Tabletop board cut, planes 1-3 (World/TabletopViewTransform.cs); ignored unless the
// tabletop enables GL_CLIP_DISTANCE1..3.
uniform vec4 uBoardClip1;
uniform vec4 uBoardClip2;
uniform vec4 uBoardClip3;

// Same payload as aInstanceLight, for the non-instanced draw path.
uniform vec4 uInstanceLight;
// Same payload as aAppearStart, for the non-instanced draw path.
uniform float uAppearStart;
// Same payload as aHighlight, for the non-instanced draw path.
uniform float uHighlight;

// Per-BATCH animated UV translation (M2 texture transform), set every draw by
// DoodadRenderer - zero for the static majority. This is the scrolling-lava /
// waterfall machinery: the Blackrock lavafalls are static wedges whose texture
// slides ~1 V per 3.333 s loop. Applied as a plain add, the same convention
// the glue scene uses for the identical M2 tracks; the textures repeat, so
// whole-number wraps are seamless.
uniform vec2 uUvOffset;

// The rest of the texture coordinates (ModelMaterialLaw.CoordinateGlsl, the same functions the
// unit and spell shaders use): rotation and scale minus identity, the second texture unit, and
// where each unit's coordinates come from - 0 UV0, 1 UV1, 2 a reflection in view space.
uniform vec4 uUvLinear;
uniform vec2 uUvOffset2;
uniform vec4 uUvLinear2;
uniform int  uUvSource;
uniform int  uUvSource2;
uniform mat4 uView;

vec2 environmentUv(vec3 viewPosition, vec3 viewNormal)
{
    vec3 r = viewPosition - 2.0 * dot(viewPosition, viewNormal) * viewNormal;
    float len = length(r);
    return len > 0.000001 ? r.xy / len * 0.5 + vec2(0.5) : vec2(0.5);
}

vec2 modelUv(int source, vec2 uv0, vec2 uv1, vec2 offset, vec4 linear, vec2 reflection)
{
    if (source == 2) return reflection;
    vec2 uv = source == 1 ? uv1 : uv0;
    return uv + offset + vec2(dot(linear.xy, uv), dot(linear.zw, uv));
}

out vec3 vWorldPos;
out vec3 vNormal;
out vec2 vUV;
out vec2 vUV2;
out vec4 vLight;
out float vAppearStart;
out float vHighlight;    // 0..1, with the room-fog flag (2) taken off
out float vRoomFog;      // 1: this prop stands in the camera's rooms (DoodadRenderer.InRoomFogOn)

// Daylight on a prop, per vertex: 1.12's soft model response to the sun (it wraps a little past
// the terminator, unlike a hard N.L) times the batch colour, saturated once and interpolated.
// Both faces of a leaf light from the authored normal. Same uniforms as doodad.frag.
uniform int   uVertexLit;
uniform vec3  uSunDirection;
uniform vec3  uSunColor;
uniform float uSunIntensity;
uniform vec3  uAmbientColor;
uniform float uAmbientIntensity;
uniform int   uBatchTintOn;
uniform vec4  uBatchTint;
out vec3 vSunLit;

void main()
{
    // System.Numerics rows arrive as four vertex attributes. A GLSL mat4
    // constructor treats them as columns, which performs the same row-to-column
    // flip as the existing uniform upload path.
    mat4 model = uUseInstancing == 1
        ? mat4(aInstanceRow0, aInstanceRow1, aInstanceRow2, aInstanceRow3)
        : uModel;
    vec4 world = model * vec4(aPosition, 1.0);

    vWorldPos = world.xyz;

    // Doodad placements DO carry scale (MDDF and MODD both scale uniformly),
    // but a uniform scale leaves directions unchanged once renormalised, so the
    // inverse-transpose is still unnecessary here.
    vNormal = normalize(mat3(model) * aNormal);

    vec2 reflection = uUvSource == 2 || uUvSource2 == 2
        ? environmentUv((uView * world).xyz, normalize(mat3(uView) * vNormal))
        : vec2(0.5);
    vUV = modelUv(uUvSource, aUV, aUV1, uUvOffset, uUvLinear, reflection);
    vUV2 = modelUv(uUvSource2, aUV, aUV1, uUvOffset2, uUvLinear2, reflection);
    vLight = uUseInstancing == 1 ? aInstanceLight : uInstanceLight;
    vAppearStart = uUseInstancing == 1 ? aAppearStart : uAppearStart;
    vHighlight = uUseInstancing == 1 ? aHighlight : uHighlight;
    vRoomFog = vHighlight > 1.5 ? 1.0 : 0.0;
    vHighlight -= 2.0 * vRoomFog;

    vSunLit = vec3(0.0);
    if (uVertexLit == 1)
    {
        float mu = dot(vNormal, uSunDirection);
        float response = (4.0 / 17.0) * (0.375 + 2.0 * mu + 1.875 * mu * mu);
        vec3 sum = uAmbientColor * uAmbientIntensity + uSunColor * uSunIntensity * response;
        vSunLit = clamp(sum * (uBatchTintOn == 1 ? uBatchTint.rgb : vec3(1.0)), vec3(0.0), vec3(1.0));
    }

    gl_ClipDistance[0] = dot(uWorldClipPlane, world);
    gl_ClipDistance[1] = dot(uBoardClip1, world);
    gl_ClipDistance[2] = dot(uBoardClip2, world);
    gl_ClipDistance[3] = dot(uBoardClip3, world);
    gl_Position = uUseInstancing == 1
        ? uViewProjection * world
        : uModelViewProjection * vec4(aPosition, 1.0);
}
