#version 330 core

// Every frame looks at the scene from a slightly different point inside the pixel
// (StorybookSettleLaw). This lays the new painting over the ones before it, so an
// edge gets the share of wall and sky it really has instead of a stair of whole
// pixels. A place in the world is looked up where it stood on the last picture.
layout(location = 0) out vec4 oSettled;     // alpha: yards along the lens

uniform sampler2D uPainting, uDepth, uPast;
uniform vec2 uGrid;
uniform vec4 uLens, uPastLens;              // curve, half width, margin, slide
uniform float uHalfHeight, uPastHalfHeight, uFar;
uniform mat4 uViewToWorld, uPastViewToWorld;
uniform vec3 uMoved;                        // this eye less the last one
uniform float uShare;                       // of the new painting, 1 starts afresh

ivec2 last;
vec4 paintAt(ivec2 p) { return texelFetch(uPainting, clamp(p, ivec2(0), last), 0); }
float depthAt(ivec2 p) { return texelFetch(uDepth, clamp(p, ivec2(0), last), 0).r; }

vec3 rayAt(vec2 pixel)
{
    vec2 ndc = pixel / uGrid * 2.0 - 1.0;
    float s = 1.0;
    if (uLens.x > 0.0)
    {
        float d = uLens.x, k = ndc.x * uLens.y / (d + 1.0);
        k *= k;
        float c = (sqrt(max(0.0, k * k * d * d - (k + 1.0) * (k * d * d - 1.0))) - k * d) / (k + 1.0);
        c = max(c, .02);
        s = (d + c) / ((d + 1.0) * c);
    }
    return mat3(uViewToWorld) * vec3(ndc.x * uLens.y * s, (ndc.y + uLens.w) * uHalfHeight * s, -1.0);
}

vec2 onPast(vec3 rel)
{
    vec3 v = rel * mat3(uPastViewToWorld);
    if (v.z > -.05) return vec2(-1e4);
    vec2 t = v.xy / -v.z;
    float k = 1.0;
    if (uPastLens.x > 0.0)
    {
        float c = inversesqrt(1.0 + t.x * t.x);
        k = (uPastLens.x + 1.0) * c / (uPastLens.x + c);
    }
    return (vec2(t.x * k / uPastLens.y, t.y * k / uPastHalfHeight - uPastLens.w) * .5 + .5) * uGrid;
}

// Between pixels, along a curve that keeps detail sharp. Plain blending would blur a
// little more with every frame of a run. Nine readings, four of them left out: they weigh nothing.
vec4 past(vec2 at)
{
    vec2 size = vec2(last + 1), mid = floor(at - .5) + .5, f = at - mid;
    vec2 w0 = f * (-.5 + f * (1.0 - .5 * f)), w1 = 1.0 + f * f * (-2.5 + 1.5 * f);
    vec2 w2 = f * (.5 + f * (2.0 - 1.5 * f)), w3 = f * f * (-.5 + .5 * f), w12 = w1 + w2;
    vec2 a = (mid - 1.0) / size, b = (mid + w2 / w12) / size, c = (mid + 2.0) / size;
    vec4 sum = textureLod(uPast, b, 0.0) * w12.x * w12.y
        + textureLod(uPast, vec2(b.x, a.y), 0.0) * w12.x * w0.y + textureLod(uPast, vec2(b.x, c.y), 0.0) * w12.x * w3.y
        + textureLod(uPast, vec2(a.x, b.y), 0.0) * w0.x * w12.y + textureLod(uPast, vec2(c.x, b.y), 0.0) * w3.x * w12.y;
    return sum / (w12.x * w12.y + w12.x * (w0.y + w3.y) + w12.y * (w0.x + w3.x));
}

vec3 toBox(vec3 c) { return vec3(dot(c, vec3(.25, .5, .25)), (c.r - c.b) * .5, dot(c, vec3(-.25, .5, -.25))); }

void main()
{
    last = textureSize(uPainting, 0) - 1;
    ivec2 ij = ivec2(gl_FragCoord.xy);
    vec4 now = paintAt(ij);
    float z = depthAt(ij);
    if (uShare >= 1.0) { oSettled = vec4(now.rgb, z); return; }

    // What stood here lately has to look like something around here now, or it has gone.
    vec3 mean = vec3(0.0), square = vec3(0.0);
    float front = z, back = z, body = 0.0, tags = 0.0;
    for (int v = -1; v <= 1; ++v)
        for (int u = -1; u <= 1; ++u)
        {
            vec4 c = paintAt(ij + ivec2(u, v));
            vec3 q = toBox(c.rgb);
            mean += q; square += q * q;
            float there = depthAt(ij + ivec2(u, v));
            front = min(front, there);      // an edge moves with what is in front
            back = max(back, there);
            tags = max(tags, abs(c.a - now.a));
            body = max(body, step(.80, c.a));
        }
    mean /= 9.0;
    vec3 spread = sqrt(max(square / 9.0 - mean * mean, 0.0));

    vec2 pixel = vec2(ij) + .5;
    vec3 ray = rayAt(pixel);
    vec2 at = onPast(front > uFar * .985 ? ray : ray * front + uMoved);
    float travel = distance(at, pixel);
    vec4 old = past(at);
    if (body > .5 && travel > .3)
    {
        // The one you follow stands still on the picture while the world goes by.
        vec4 still = past(pixel);
        if (distance(toBox(still.rgb), mean) < distance(toBox(old.rgb), mean)) { old = still; travel = 0.0; }
    }
    bool gone = any(lessThan(at, vec2(.5))) || any(greaterThan(at, uGrid - .5));
    // Uncovered ground: the last picture has something else much nearer here.
    gone = gone || old.a < front * .90 - .4 && body < .5;

    // A thin rail is only there in some of the frames. Hold on to it while nothing moves.
    float loose = mix(2.4, 1.1, clamp(travel * 2.0 + body * .6, 0.0, 1.0));
    vec3 box = toBox(old.rgb), away = (box - mean) / max(spread * loose, vec3(.004));
    float most = max(max(abs(away.x), abs(away.y)), abs(away.z));
    if (most > 1.0) box = mean + (box - mean) / most;
    vec3 kept = vec3(box.x + box.y - box.z, box.x + box.z, box.x - box.y - box.z);
    // On the move only outlines need the older pictures. A surface keeps its strokes crisp
    // by taking more of the new one.
    float outline = max(smoothstep(.03, .08, (back - front) / front - .1 / front), smoothstep(.03, .10, tags));
    float share = gone ? 1.0 : mix(uShare, max(uShare, mix(.40, .16, outline)), clamp(travel * 2.0, 0.0, 1.0));
    oSettled = vec4(max(mix(kept, now.rgb, share), 0.0), z);
}
