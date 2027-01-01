#version 330 core

// MSUI Client - character fragment shader.
//
// This began as wmo.frag with character alpha preservation. Character models
// also use the legacy Model2 directional-light response below; applying the
// WMO hard-Lambert response to them makes side-facing bodies much too dark.
//
// wmo.frag ends with `FragColor = vec4(mix(lit, uFogColor, fog), 1.0)`, which
// is right for a building - every wall is opaque and anything cut out was
// already discarded. It is wrong for a character, because a character has
// genuinely BLENDED geometry: hair cards, eyelashes, eye glow. Forcing alpha to
// one means the blend equation has nothing to work with, so those surfaces
// draw solid and fight whatever is behind them.
//
// ASCII ONLY - see character.vert.

in vec3 vWorldPos;
in vec3 vNormal;
in vec2 vUV;
in vec2 vUV2;

uniform sampler2D uTexture;
uniform float uBookPigment;
uniform sampler2D uTexture2;
uniform int   uHasTexture;
uniform int   uHasTexture2;
uniform int   uSteadyModulatedGlow;

// Alpha below which a fragment is thrown away. Set PER BATCH: zero for a
// texture with no alpha channel, a real cut for alpha-keyed geometry, and zero
// again for blended geometry, which composites rather than cutting.
uniform float uAlphaCutoff;

uniform vec3  uCameraPos;
uniform vec3  uSunDirection;   // points TOWARD the sun, normalised
uniform vec3  uSunColor;
uniform float uSunIntensity;
uniform vec3  uAmbientColor;
uniform float uAmbientIntensity;
uniform float uShadowWrap;      // nonzero only for the separately tuned glue-booth preview
uniform float uFogStart;
uniform float uFogEnd;
uniform vec3  uFogColor;
uniform float uBodyAlpha;
uniform vec3  uBodyTint;
uniform int   uUnlit;
// The hover and target lift: the scene ambient, or zero (ModelMaterialLaw.Highlighted).
uniform vec3  uHighlight;
// 1 for blend 0, whose texture alpha is never read: a fading body fades evenly.
uniform int   uOpaque;
// 1 Mod, 2 Mod2x: the texel multiplies the screen, unlit and untinted, and fades toward the
// factor that changes nothing (ModelMaterialLaw.Output). 0 for everything else.
uniform int   uModulate;

// Interior light of the room the model stands in (World/Wmo/InteriorUnitLight.cs):
// rgb = MOCV / 255 of the floor under its feet, a = interior weight, 0 = daylight
// (GL's default, so a booth or portrait that never sets it is untouched).
// uBakedLightScale is the walls' VertexColorScale, so a unit matches the room.
uniform vec4  uInteriorLight;
uniform float uBakedLightScale;
// UnitGroundShadeLaw: x is the unit's own sun scale minus 1, y how much of the daylight rule
// applies. Unset is (0, 0): the scene's sun as it is, plus the constant lift.
uniform vec2  uGroundShade;
// A room lights a model from everywhere at once (the floor colour is the room's
// baked radiance), with a little shape kept from the sun-direction response.
const float InteriorFloorFill = 0.75;
const float InteriorKey = 0.35;
// 0 scene fog; 1 black (additive); 2 white (modulate); 3 neutral gray (2x);
// 4 explicitly unfogged.
uniform int   uFogPolicy;

uniform int uPointLightCount;
uniform vec3 uPointLightPos[8];
uniform vec3 uPointLightColor[8];

vec3 carriedPointLight(vec3 normal, vec3 worldPos)
{
    float d0 = 1e30, d1 = 1e30, d2 = 1e30;
    vec3 v0 = vec3(0.0), v1 = vec3(0.0), v2 = vec3(0.0);
    vec3 c0 = vec3(0.0), c1 = vec3(0.0), c2 = vec3(0.0);
    for (int i = 0; i < 8; i++)
    {
        if (i >= uPointLightCount) break;
        vec3 delta = uPointLightPos[i] - worldPos;
        float ds = dot(delta, delta);
        if (ds < d0) { d2=d1; v2=v1; c2=c1; d1=d0; v1=v0; c1=c0; d0=ds; v0=delta; c0=uPointLightColor[i]; }
        else if (ds < d1) { d2=d1; v2=v1; c2=c1; d1=ds; v1=delta; c1=uPointLightColor[i]; }
        else if (ds < d2) { d2=ds; v2=delta; c2=uPointLightColor[i]; }
    }
    vec3 sum = vec3(0.0);
    if (d0 < 1e29) { float d=sqrt(d0); sum += c0 * max(dot(normal, v0/max(d,0.001)),0.0) / max(0.7*d + 0.03*d*d, 0.001); }
    if (d1 < 1e29) { float d=sqrt(d1); sum += c1 * max(dot(normal, v1/max(d,0.001)),0.0) / max(0.7*d + 0.03*d*d, 0.001); }
    if (d2 < 1e29) { float d=sqrt(d2); sum += c2 * max(dot(normal, v2/max(d,0.001)),0.0) / max(0.7*d + 0.03*d*d, 0.001); }
    return sum;
}

// WoW's Model2 light is the low-order spherical-harmonic response used by the
// 1.12 reference renderer, not max(N.L, 0). It preserves the lit-face peak but
// keeps room-coloured directional light on surfaces around the terminator.
float model2SunResponse(float mu)
{
    return (4.0 / 17.0) * (0.375 + 2.0 * mu + 1.875 * mu * mu);
}

const float WorldModelSelfFill = 0.25;

out vec4 FragColor;
uniform vec4 uShell;
uniform vec2 uArmour;
uniform float uShellWidth;

// Pigment follows the skinned mesh through its texture coordinates.
// Filter each scale out once its marks would be smaller than a pixel.
float pigment(vec2 uv, float footprint, float frequency)
{
    vec2 p = uv * frequency;
    vec2 i = floor(p);
    vec4 x = i.x + vec4(0,1,0,1);
    vec4 y = i.y + vec4(0,0,1,1);
    vec4 h = fract(x * .1031 + y * .11369);
    h = fract((h * (h + 31.32)) * (h + 13.13));
    vec2 f = smoothstep(.08,.92,fract(p));
    vec2 row = mix(h.xz,h.yw,f.x);
    return (mix(row.x,row.y,f.y) - .5) * (1.0 - smoothstep(.45,1.12,frequency * footprint));
}

void main()
{
    float footprint = max(length(dFdx(vUV)), length(dFdy(vUV)));
    vec4 albedo = uHasTexture == 1
        ? texture(uTexture, vUV)
        : vec4(0.62, 0.60, 0.56, 1.0);
    // WoW TextureCount=2 batches are one fixed-function MODULATE pass, not
    // two framebuffer draws. The Warglaive's blend-4 UV0+UV1 form keeps the
    // UV0 energy as a steady glow and layers the modulated UV1 wave over it.
    if (uHasTexture2 == 1)
    {
        vec4 stage2 = texture(uTexture2, vUV2);
        if (uSteadyModulatedGlow == 1)
        {
            vec4 wave = albedo * stage2;
            albedo.rgb += wave.rgb;
            albedo.a = max(albedo.a, wave.a);
        }
        else
        {
            albedo *= stage2;
        }
    }

    if (uAlphaCutoff > 0.0 && albedo.a < uAlphaCutoff) discard;

    vec3 normal = normalize(vNormal);
    if (uShell.a > 0.0)
    {
        float edge = 1.0 - abs(dot(normal, normalize(uCameraPos - vWorldPos)));
        if (uArmour.y > 0.) {
            float z = vWorldPos.z - uArmour.x;
            float wave = pow(.5+.5*cos(3.25*z-5.1*uArmour.y+normal.x*.8),9.);
            float spec = pow(max(0.,dot(normal,normalize(vec3(.5,-.2,1.)))),6.);
            float rim = smoothstep(.24,.96,edge);
            vec3 hot = mix(uShell.rgb,vec3(1.,.98,.87),.84);
            vec3 steel = uShell.rgb*(.065+.16*spec+.26*wave+.79*rim) + hot*(.68*rim*rim+.22*wave*spec);
            FragColor = vec4(steel, uShell.a*(uShellWidth>.035 ? .29 : 1.));
            return;
        }
        FragColor = vec4(uShell.rgb * (0.52 + 1.35 * edge * edge), uShell.a);
        return;
    }

    // Use the rasterized face side. Flipping toward the orbit camera makes a
    // fixed directional light change as the camera moves around the model.
    if (!gl_FrontFacing) normal = -normal;

    float mu = dot(normal, uSunDirection);
    // Keep the signed-off glue-booth wrap independent. In-world characters and
    // their attached equipment set zero and follow the Model2 response.
    float sunResponse = uShadowWrap > 0.0001
        ? clamp((mu + uShadowWrap) / (1.0 + uShadowWrap), 0.0, 1.0)
        : model2SunResponse(mu);
    vec3 light = vec3(1.0);
    // Generated coordinates only change where a texture is sampled. The
    // renderer supplies the final lighting policy separately through uUnlit.
    if (uUnlit == 0)
    {
        // The 1.12 model path carries a base contribution independent of the
        // room surface exposure. Keep that practical separation here so a
        // readable body does not require overexposing the surrounding WMO.
        // In daylight the unit's own sun strength does that job instead.
        float selfFill = uShadowWrap <= 0.0001 ? WorldModelSelfFill : 0.0;
        light = uAmbientColor * uAmbientIntensity
            + uSunColor * sunResponse * uSunIntensity * (1.0 + uGroundShade.x)
            + vec3(selfFill * (1.0 - uGroundShade.y));
        light = mix(light, min(light, vec3(1.0)), uGroundShade.y);
        if (uInteriorLight.a > 0.0)
        {
            vec3 room = uInteriorLight.rgb * uBakedLightScale
                * (InteriorFloorFill + InteriorKey * sunResponse) + vec3(selfFill);
            light = mix(light, room, uInteriorLight.a);
        }
        light += carriedPointLight(normal, vWorldPos);
        // The 1.12 Model2 lane saturates the complete instance tint/light sum
        // before multiplying the texture. Leaving the upper side unbounded
        // lets booth key light + self-fill + carried lights turn pale weapon
        // textures into the neon sheet seen in the failed Warglaive capture.
        light = clamp(light, vec3(0.0), vec3(1.0));
    }
    light *= uBodyTint;
    light = max(light, min(light + uHighlight, vec3(1.0)));
    vec3 lit = albedo.rgb * light;
    if (uBookPigment > 0.0 && uUnlit == 0 && uOpaque == 1 && uHasTexture != 0 && uHasTexture2 == 0)
    {
        float coarse = pigment(vUV, footprint, 75.0);
        float fine = pigment(vUV, footprint, 208.0);
        float luma = dot(lit, vec3(.213,.715,.072));
        float dye = smoothstep(.08,.30,length(lit - luma));
        float fold = smoothstep(.13,.68,mu + coarse * .18);
        vec3 cloth = mix(lit, vec3(luma), .18 * dye);
        cloth *= mix(vec3(.84,.84,.94),vec3(1.13,1.07,.96),fold);
        cloth += (.20 * coarse + .26 * fine) * min(luma + .025, .29) * vec3(1.07,1.,.91);
        lit = mix(lit, max(cloth,0.0), uBookPigment * (.36 + .64 * dye));
    }

    float dist = distance(uCameraPos, vWorldPos);
    float fog = uFogPolicy == 4 ? 0.0
        : clamp((dist - uFogStart) / max(uFogEnd - uFogStart, 1.0), 0.0, 1.0);
    vec3 fogTarget = uFogColor;
    if (uFogPolicy == 1) fogTarget = vec3(0.0);
    else if (uFogPolicy == 2) fogTarget = vec3(1.0);
    else if (uFogPolicy == 3) fogTarget = vec3(0.50196078);

    if (uModulate != 0)
    {
        vec3 neutral = vec3(uModulate == 2 ? 0.50196078 : 1.0);
        vec3 factor = mix(neutral, albedo.rgb, clamp(uBodyAlpha, 0.0, 1.0));
        FragColor = vec4(mix(factor, fogTarget, fog), 1.0);
        return;
    }

    // The one divergence from wmo.frag. Opaque batches carry alpha 1 anyway, so
    // this costs the opaque pass nothing and gives the blended pass something
    // to composite with.
    FragColor = vec4(mix(lit, fogTarget, fog), uOpaque == 1 ? uBodyAlpha : albedo.a * uBodyAlpha);
}
