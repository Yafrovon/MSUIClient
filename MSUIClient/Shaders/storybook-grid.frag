#version 330 core

// Gather one painted pixel. Averaging everything under it would mix a leaf with
// the sky behind it. Pick the nearest surface that fills enough of the square
// and average only that one, so silhouettes come out stepped and clean.
layout(location = 0) out vec4 oColor;   // alpha keeps the renderers' material tag
layout(location = 1) out float oDepth;  // yards along the lens

uniform sampler2D uScene, uDepth;
uniform bool uHasDepth;
uniform vec2 uGrid, uPlanes;
uniform vec4 uLens;                     // curve, half width, margin, slide

// 0 averages evenly, 1 listens only to the samples that differ most. Ground and
// leaves get painted strokes later, so their own grain matters less.
const float KEEP = .8, KEEP_LOOSE = .35;

const int SIDE = 4, TAPS = SIDE * SIDE;

// StorybookLensLaw.Unbend
vec2 unbend(vec2 ndc)
{
    if (uLens.x <= 0.0) return ndc;
    float d = uLens.x;
    float k = ndc.x * uLens.y / (d + 1.0);
    k *= k;
    float c = (sqrt(max(0.0, k * k * d * d - (k + 1.0) * (k * d * d - 1.0))) - k * d) / (k + 1.0);
    c = max(c, .02);
    float s = (d + c) / ((d + 1.0) * c) / uLens.z;
    return vec2(ndc.x * s, (ndc.y + uLens.w) * s - uLens.w);
}

void main()
{
    ivec2 size = textureSize(uScene, 0);
    vec2 cell = floor(gl_FragCoord.xy);
    vec4 color[TAPS];
    float z[TAPS];
    bool taken[TAPS];
    for (int i = 0; i < TAPS; ++i)
    {
        vec2 at = (cell + (vec2(i % SIDE, i / SIDE) + .5) / float(SIDE)) / uGrid;
        ivec2 texel = clamp(ivec2((unbend(at * 2.0 - 1.0) * .5 + .5) * vec2(size)), ivec2(0), size - 1);
        color[i] = texelFetch(uScene, texel, 0);
        // The client's 0..1 projection fills the upper half of GL window depth.
        float ndc = uHasDepth ? texelFetch(uDepth, texel, 0).r * 2.0 - 1.0 : .5;
        z[i] = uPlanes.x * uPlanes.y / (uPlanes.y - ndc * (uPlanes.y - uPlanes.x));
        taken[i] = false;
    }

    // Front to back. A body or a thin rail may claim the square with less than
    // half of it, or swords, ropes and fences would come and go as they move.
    vec3 sum = vec3(0.0);
    float depth = 0.0, count = 0.0, tag = 0.0;
    bool mine[TAPS];
    for (int layer = 0; layer < 3; ++layer)
    {
        float front = 1e9;
        int first = -1;
        for (int i = 0; i < TAPS; ++i)
            if (!taken[i] && z[i] < front) { front = z[i]; first = i; }
        if (first < 0) break;
        float reach = front * 1.05 + .12;
        bool onGround = color[first].a < .3;
        sum = vec3(0.0); depth = 0.0; count = 0.0; tag = color[first].a;
        for (int i = 0; i < TAPS; ++i)
        {
            // Far ground is seen so flat that one square spans many yards of it.
            mine[i] = !taken[i] && (z[i] <= reach || onGround && color[i].a < .3);
            if (!mine[i]) continue;
            taken[i] = true;
            sum += color[i].rgb;
            depth += z[i];
            count += 1.0;
        }
        float need = tag > .76 ? 4.0 : tag > .3 && tag < .5 ? 6.0 : 8.0;
        if (count >= need) break;
    }
    // An even average turns buckles, eyes and mortar into mush. Samples that stand
    // out from it carry the detail, so they get the louder vote.
    vec3 mean = sum / count;
    float widest = 1e-4;
    for (int i = 0; i < TAPS; ++i) if (mine[i]) widest = max(widest, distance(color[i].rgb, mean));
    vec4 vote = vec4(0.0);
    for (int i = 0; i < TAPS; ++i)
        if (mine[i]) vote += vec4(color[i].rgb, 1.0) * mix(1.0, distance(color[i].rgb, mean) / widest, tag > .76 ? .65 : tag > .55 ? KEEP : KEEP_LOOSE);
    oColor = vec4(mix(mean, vote.rgb / max(vote.a, 1e-4), step(1e-3, widest)), tag);
    oDepth = depth / count;
}
