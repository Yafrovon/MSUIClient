#version 330 core

// Paint the gathered scene. Every fragment here IS one painted pixel, so every
// decision (ramp step, dab, ink line) lands on the same grid and stays crisp.
// Works in the client's display-referred colours.
out vec4 frag;

uniform sampler2D uGridColor, uGridDepth;
uniform bool uHasDepth;
uniform vec2 uGrid;
uniform vec4 uLens;             // curve, half width, margin, slide
uniform float uHalfHeight, uFar;
uniform mat4 uViewToWorld;
uniform vec3 uEye, uSun, uSky;
uniform float uNight, uStrength, uTexture, uTime;
uniform vec3 uRelight;          // this place's noon light over its light now
uniform vec3 uMood;             // what the painting is multiplied by at this hour
uniform sampler2D uRoots;       // StorybookRootsLaw

const vec3 Y = vec3(.213, .715, .072);
ivec2 gridSize;

vec4 colorAt(ivec2 p) { return texelFetch(uGridColor, clamp(p, ivec2(0), gridSize - 1), 0); }
float depthAt(ivec2 p) { return texelFetch(uGridDepth, clamp(p, ivec2(0), gridSize - 1), 0).r; }

float hash(vec2 p)
{
    vec3 q = fract(p.xyx * vec3(.1031, .1030, .0973));
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

vec4 hash4(vec3 p)
{
    vec4 q = fract(p.xyzx * vec4(.1031, .1030, .0973, .1099));
    q += dot(q, q.wzxy + 33.33);
    return fract((q.xxyz + q.yzzw) * q.zywx);
}

// Straight-lens ray through a painted pixel in lens space, one yard deep.
vec3 lensRay(vec2 pixel, out float s)
{
    vec2 ndc = pixel / uGrid * 2.0 - 1.0;
    s = 1.0;
    if (uLens.x > 0.0)
    {
        float d = uLens.x, k = ndc.x * uLens.y / (d + 1.0);
        k *= k;
        float c = (sqrt(max(0.0, k * k * d * d - (k + 1.0) * (k * d * d - 1.0))) - k * d) / (k + 1.0);
        c = max(c, .02);
        s = (d + c) / ((d + 1.0) * c);
    }
    return vec3(ndc.x * uLens.y * s, (ndc.y + uLens.w) * uHalfHeight * s, -1.0);
}

vec3 rayAt(vec2 pixel) { float s; return mat3(uViewToWorld) * lensRay(pixel, s); }

// ---------------------------------------------------------------- marks

// Solid dabs of paint stuck to the surface: nearest of a jittered grid of
// points. x = this dab's own value, y = another, z = distance to its middle.
vec3 dab(vec3 p)
{
    vec3 cell = floor(p), best = vec3(0.0, 0.0, 9.0);
    vec3 f = p - cell;
    for (int i = 0; i < 27; ++i)
    {
        vec3 o = vec3(i % 3, (i / 3) % 3, i / 9) - 1.0;
        vec4 h = hash4(cell + o);
        vec3 r = o + .15 + .7 * h.xyz - f;
        float d = dot(r, r);
        if (d < best.z) best = vec3(h.w, fract(h.x * 7.31 + h.y * 3.7), d);
    }
    return best;
}

// Dabs keep a steady size on the picture but may not slide over the world, so
// their size moves in octaves. A fixed threshold per dab swaps one size for the
// next without ever blending two.
vec3 dabs(vec3 p, float size)
{
    float o = log2(max(size, .01));
    float base = floor(o);
    // Each size keeps its own pattern. Were it tied to near and wide instead, the
    // pattern would jump where one becomes the other: a line that follows the eye.
    vec3 near = dab(p * exp2(-base) + mod(base, 8.0) * 17.0);
    vec3 wide = dab(p * exp2(-base - 1.0) + mod(base + 1.0, 8.0) * 17.0);
    return wide.y < smoothstep(.25, .95, fract(o)) ? wide : near;
}

// The plane a surface lies in, as N with dot(N, point) = 1. 1/z is linear across the
// picture on any plane. Three pixels each way: over one pixel the rounding of the
// scene's own pixels is as large as the slope, and walls get streaks.
vec3 planeAt(ivec2 ij, vec3 lens, float s, float z)
{
    vec2 perPixel = vec2(2.0 * uLens.y, 2.0 * uHalfHeight) * s / uGrid;
    float iz = 1.0 / z;
    vec2 d1 = vec2(1.0 / depthAt(ij + ivec2(3,0)), 1.0 / depthAt(ij + ivec2(0,3))) - iz;
    vec2 d2 = iz - vec2(1.0 / depthAt(ij - ivec2(3,0)), 1.0 / depthAt(ij - ivec2(0,3)));
    vec2 slope = mix(d1, d2, lessThan(abs(d2), abs(d1))) / (3.0 * perPixel);
    return mat3(uViewToWorld) * vec3(slope, -(iz - dot(slope, lens.xy)));
}

// Blades of grass and pebbles, drawn one by one. Each grows from a root that never
// moves in the world. Roots are nested (StorybookRootsLaw): every wider grid keeps
// one root in four, so walking closer only lets new strokes grow between the old
// ones. A clump of neighbours snaps to the painted pixels as one piece. Snapping
// each stroke alone makes them jitter against each other at every step.
const float CLUMP = 4.0;        // grid cells across
const float APART = 2.9;        // painted pixels between roots, at the finest

vec2 onPicture(vec2 spot, vec3 plane)
{
    vec2 rel = spot - uEye.xy;
    vec3 seen = vec3(rel, (1.0 - dot(plane.xy, rel)) / plane.z) * mat3(uViewToWorld);
    return seen.z > -.05 ? vec2(1e4) : seen.xy / -seen.z;
}

// Returns light relative to the ground's own, this stroke's lot, and what it is:
// 0 bare ground, 1 blade, 2 pebble.
vec3 strokes(vec3 lens, float s, vec3 p, vec3 plane, float yard, float grassy)
{
    vec2 perPixel = vec2(2.0 * uLens.y, 2.0 * uHalfHeight) * s / uGrid;
    if (abs(plane.z) < .5 * length(plane)) plane = vec3(0.0, 0.0, 1.0 / min(p.z, -.05));

    float slant = clamp(-normalize(p).z, .06, 1.0);
    float level = log2(APART * yard / sqrt(slant));
    float base = floor(level), grown = level - base, cell = exp2(base);
    float tall = 3.0 + 5.0 * sqrt(slant);
    // Whatever covers this pixel stands below it on the picture: look towards the eye.
    vec2 toEye = -normalize(p.xy + 1e-5);
    vec2 world = uEye.xy + p.xy;
    ivec2 middle = ivec2(floor((world + toEye * cell * 1.5) / cell));

    vec3 best = vec3(0.0);
    float front = 1e9;
    for (int v = -3; v <= 3; ++v)
        for (int u = -3; u <= 3; ++u)
        {
            ivec2 at = middle + ivec2(u, v);
            vec4 root = texelFetch(uRoots, at & 511, 0);
            vec2 spot = (vec2(at) + root.xy) * cell;
            vec4 lot = hash4(vec3(floor(spot * 64.0 + .5), 7.0) * .37);
            float grow = root.z > .5 ? 1.0 : 1.0 - smoothstep(lot.x * .55, lot.x * .55 + .45, grown);
            if (grow < .12) continue;
            vec2 clump = (floor(vec2(at) / CLUMP) + .5) * CLUMP * cell;
            vec2 whole = onPicture(clump, plane);
            vec2 off = floor((whole - lens.xy) / perPixel + .5)
                     + floor((onPicture(spot, plane) - whole) / perPixel + .5);
            // off is where the root sits, seen from this pixel.
            float up = -off.y, side = -off.x;
            if (lot.y < grassy)
            {
                float high = floor(tall * grow * (.55 + .75 * lot.z) + .5);
                if (up < 0.0 || up > high || off.y - lot.w * .5 > front) continue;
                float t = up / max(high, 1.0);
                float lean = floor((lot.w - .5) * 2.4 * t * t * high * .5 + .5);
                float wide = root.z > .5 && grown > .5 && t < .55 ? 1.0 : 0.0;
                if (side < lean || side > lean + wide) continue;
                front = off.y - lot.w * .5;
                best = vec3(mix(.62, 1.42, t) * (.80 + .40 * fract(lot.x * 7.0)), lot.x, 1.0);
            }
            else
            {
                float halfWide = floor((1.0 + 2.4 * lot.z) * grow * (.7 + .3 * slant) + .5);
                float high = lot.z > .6 && slant > .4 ? 1.0 : 0.0;
                if (abs(side) > halfWide || up < -1.0 || up > high) continue;
                if (off.y + 40.0 > front) continue;         // blades overlap pebbles
                front = off.y + 40.0;
                float light = up < 0.0 ? .66 : (up == high ? 1.22 : 1.04) * (.82 + .42 * fract(lot.x * 7.0));
                best = vec3(light, lot.x, 2.0);
            }
        }
    return best;
}

float noise(vec3 p)
{
    vec3 i = floor(p), f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    vec4 a = vec4(hash4(i).x, hash4(i + vec3(1,0,0)).x, hash4(i + vec3(0,1,0)).x, hash4(i + vec3(1,1,0)).x);
    vec4 b = vec4(hash4(i + vec3(0,0,1)).x, hash4(i + vec3(1,0,1)).x, hash4(i + vec3(0,1,1)).x, hash4(i + vec3(1,1,1)).x);
    a = mix(a, b, f.z);
    return mix(mix(a.x, a.y, f.x), mix(a.z, a.w, f.x), f.y);
}

// ---------------------------------------------------------------- colour

vec3 ramp(float t, vec3 a, vec3 b, vec3 c, vec3 d, vec3 e, vec4 at)
{
    if (t < at.x) return mix(a, b, t / at.x);
    if (t < at.y) return mix(b, c, (t - at.x) / (at.y - at.x));
    if (t < at.z) return mix(c, d, (t - at.y) / (at.z - at.y));
    return mix(d, e, clamp((t - at.z) / (at.w - at.z), 0.0, 1.0));
}

// Measured from the study. Used only where the scene already has that hue.
vec3 meadow(float t)
{
    return ramp(t, vec3(.012,.014,.002), vec3(.125,.142,.028), vec3(.268,.292,.072),
                   vec3(.455,.452,.140), vec3(.80,.75,.40), vec4(.13, .275, .435, .75));
}
vec3 leaves(float t)
{
    return ramp(t, vec3(.012,.018,.005), vec3(.070,.082,.016), vec3(.190,.215,.050),
                   vec3(.375,.400,.125), vec3(.72,.72,.34), vec4(.075, .20, .375, .70));
}
vec3 earth(float t)
{
    return ramp(t, vec3(.030,.020,.010), vec3(.255,.182,.075), vec3(.418,.314,.172),
                   vec3(.585,.468,.312), vec3(.86,.75,.60), vec4(.19, .325, .48, .76));
}
vec3 masonry(float t)
{
    return ramp(t, vec3(.030,.035,.060), vec3(.190,.195,.225), vec3(.400,.378,.350),
                   vec3(.610,.580,.530), vec3(.88,.86,.80), vec4(.195, .38, .585, .86));
}
vec3 slate(float t)
{
    return ramp(t, vec3(.012,.025,.090), vec3(.095,.135,.300), vec3(.175,.230,.465),
                   vec3(.330,.400,.660), vec3(.70,.74,.86), vec4(.135, .23, .405, .74));
}

// ---------------------------------------------------------------- sky

// Heaps of cloud standing on the horizon, built on a cylinder around the eye.
// Round lumps at three sizes give the cauliflower edge. A second look a little
// nearer the light says which side of each lump is bright.
float cloudMass(vec3 p, float height)
{
    float big = noise(p * vec3(1.15, 1.15, 1.5));
    float lump = 1.0 - sqrt(dab(p * vec3(2.6, 2.6, 3.6) + 3.0).z);
    float curl = 1.0 - sqrt(dab(p * vec3(6.4, 6.4, 8.2) + 23.0).z);
    float knot = 1.0 - sqrt(dab(p * vec3(15.0, 15.0, 18.0) + 41.0).z);
    float tuft = noise(p * 46.0);
    float cover = .34 * smoothstep(.0, .14, height) - 1.10 * smoothstep(.26, .80, height);
    return big * 1.25 + lump * .62 + curl * .30 + knot * .15 + tuft * .10 - 1.46 + cover;
}

vec3 paintSky(vec3 ray, vec3 source, vec2 pixel)
{
    vec3 dir = normalize(ray);
    float lum = dot(source, Y);
    // Judge the whole dome by the zone's middle band. Coloured skies, storms,
    // dusk and night keep the client's own picture.
    float clearDay = smoothstep(.15, .40, dot(uSky, Y)) * smoothstep(.02, .20, uSky.b - uSky.r);
    float glare = smoothstep(.9945, .9992, dot(dir, uSun));
    float daylight = clearDay * (1.0 - .75 * glare);
    if (daylight <= 0.0) return source;

    float h = max(dir.z, 0.0);
    float turn = uTime * .0006;
    vec2 side = normalize(dir.xy);
    side = mat2(cos(turn), sin(turn), -sin(turn), cos(turn)) * side;
    float elevation = asin(clamp(h, 0.0, 1.0));
    vec3 p = vec3(side * 2.35, elevation * 2.9);
    float mass = cloudMass(p, elevation);
    vec3 toLight = normalize(vec3(normalize(uSun.xy + 1e-4) * .55, .85));
    float lit = mass - cloudMass(p + toLight * .11, elevation + .038);

    vec3 blue = mix(vec3(.430,.565,.755), vec3(.190,.360,.650), smoothstep(0.0, .22, elevation));
    blue = mix(blue, vec3(.105,.270,.590), smoothstep(.18, .75, elevation));
    float body = smoothstep(-.02, .11, mass);
    float tone = .52 + 1.15 * lit + .22 * smoothstep(.05, .50, mass) - .22 * smoothstep(.18, .02, elevation);
    tone += (hash(pixel) - .5) * .10 * uTexture;
    tone = floor(clamp(tone, 0.0, 1.0) * 8.0 + .5) / 8.0;
    vec3 cloud = tone < .5 ? mix(vec3(.395,.470,.625), vec3(.610,.655,.745), tone * 2.0)
                           : mix(vec3(.610,.655,.745), vec3(.905,.905,.890), tone * 2.0 - 1.0);
    vec3 sky = mix(blue, cloud, body * .94);
    sky += (hash(pixel + 91.0) - .5) * .030 * uTexture;
    return mix(source, sky, daylight);
}

// Warm and brighter than the moon could make it. Gold and skin are warm too, so
// a body has to be far brighter before it counts as a light.
float glowing(vec4 scene)
{
    vec3 c = scene.rgb * uRelight;
    float warm = max(c.r - c.b, 0.0) * step(scene.a, .76);
    return smoothstep(.95, 1.7, dot(c, Y) + .35 * warm) * smoothstep(1.02, 1.25, dot(uRelight, Y));
}

// Lamps and lit windows spill a little light into the dark around them.
vec3 halo(ivec2 ij, float z)
{
    vec3 sum = vec3(0.0);
    if (uNight < .02 && dot(uRelight, Y) < 1.15) return sum;
    vec2 spoke = vec2(1.0, 0.0);
    for (int i = 0; i < 36; ++i)
    {
        float r = i % 3 == 0 ? 3.0 : i % 3 == 1 ? 8.0 : 15.0;
        ivec2 at = ij + ivec2(round(spoke * r));
        vec3 c = colorAt(at).rgb;
        // What it lights stands about as far away, or behind it.
        float bright = glowing(colorAt(at)) * step(depthAt(at), z * 1.08 + 1.0);
        sum += c * bright * (r < 4.0 ? .050 : r < 9.0 ? .026 : .013);
        spoke = mat2(.8660, .5, -.5, .8660) * spoke;    // thirty degrees
    }
    return sum;
}

// ---------------------------------------------------------------- main

void main()
{
    gridSize = textureSize(uGridColor, 0);
    ivec2 ij = ivec2(gl_FragCoord.xy);
    vec2 pixel = vec2(ij) + .5;
    vec4 src = colorAt(ij);
    float z = depthAt(ij);
    float s;
    vec3 lens = lensRay(pixel, s);
    vec3 ray = mat3(uViewToWorld) * lens;
    bool isSky = uHasDepth && z > uFar * .985;
    if (isSky)
    {
        frag = vec4(mix(src.rgb, paintSky(ray, src.rgb, pixel), uStrength), src.a);
        return;
    }

    // Material tags written by the renderers. See uStyleWeight in the scene shaders.
    float body = smoothstep(.76, .92, src.a);
    float ground = 1.0 - smoothstep(.26, .34, src.a);
    float prop = 1.0 - smoothstep(.03, .07, abs(src.a - .42));
    float roof = 1.0 - smoothstep(.015, .035, abs(src.a - .72));
    float stone = max(roof, 1.0 - smoothstep(.03, .06, abs(src.a - .62)));

    // Paint every hour from the light of noon and put the hour back at the end.
    // Painting the dark itself leaves four or five steps to do everything with.
    // Nothing lit by the sky can come out brighter than white here, so what does
    // is a lamp, a window or a spell, and keeps its own colour.
    float glow = glowing(src);
    vec3 lit = src.rgb * uRelight;

    // Neighbourhood on the same surface, and the silhouette against others.
    vec3 around = src.rgb * 1.2;
    float weight = 1.2;
    vec3 tight = vec3(0.0);
    float tightWeight = 0.0;
    float slack = z * .035 + .12;
    for (int v = -2; v <= 2; ++v)
        for (int u = -2; u <= 2; ++u)
        {
            if (u == 0 && v == 0) continue;
            ivec2 at = ij + ivec2(u, v);
            float r2 = float(u * u + v * v);
            float w = exp(-r2 * .22) * step(abs(depthAt(at) - z), slack * sqrt(r2));
            vec3 c = colorAt(at).rgb;
            around += c * w; weight += w;
            if (r2 < 1.5) { tight += c * w; tightWeight += w; }
        }
    around = around / weight * uRelight;
    tight = tightWeight > 0.0 ? tight / tightWeight * uRelight : lit;

    // How far each neighbour drops away BEHIND the plane this surface lies in. A
    // plain depth step also fires on ground seen edge-on, as lines that run with you.
    vec4 next = vec4(depthAt(ij + ivec2(1,0)), depthAt(ij - ivec2(1,0)),
                     depthAt(ij + ivec2(0,1)), depthAt(ij - ivec2(0,1)));
    vec4 behind = next - z;
    vec4 planar = 2.0 / z - 1.0 / next.yxwz;
    vec4 expected = mix(vec4(1e6), 1.0 / max(planar, vec4(1e-6)), greaterThan(planar, vec4(1e-6)));
    float gap = mix(z * .075 + .30, z * .03 + .12, body);
    vec4 beyond = next - max(vec4(z), mix(min(expected, vec4(z * 3.0)), vec4(z), body));
    vec4 edges = smoothstep(vec4(gap), vec4(gap * 2.2), beyond);
    float edge = max(max(edges.x, edges.y), max(edges.z, edges.w));

    // Surface facing, from the nearer-matching side of each step in depth.
    vec3 p = ray * z;
    vec3 px = abs(behind.x) < abs(behind.y) ? rayAt(pixel + vec2(1,0)) * (z + behind.x) - p
                                            : p - rayAt(pixel - vec2(1,0)) * (z + behind.y);
    vec3 py = abs(behind.z) < abs(behind.w) ? rayAt(pixel + vec2(0,1)) * (z + behind.z) - p
                                            : p - rayAt(pixel - vec2(0,1)) * (z + behind.w);
    vec3 plane = planeAt(ij, lens, s, z);
    // Bodies are too small for the long measure, everything else is too flat for the short one.
    vec3 normal = body > .5 ? normalize(cross(px, py) + 1e-9) : -normalize(plane);
    float facing = dot(normal, uSun);

    // Crevices: how much nearby geometry rises above this surface.
    float crevice = 0.0;
    vec2 spoke = vec2(1.0, 0.0);
    for (int i = 0; i < 8; ++i)
    {
        vec2 to = pixel + round(spoke * (i % 2 == 0 ? 2.0 : 6.0));
        vec3 delta = rayAt(to) * depthAt(ivec2(to)) - p;
        float len = max(length(delta), 1e-4);
        crevice += max(0.0, dot(normal, delta) / len - .15) * (1.0 - smoothstep(.03, .16, len / z));
        spoke = mat2(.7071, .7071, -.7071, .7071) * spoke;
    }
    crevice = min(crevice * .20, .5);

    float yard = 2.0 * uHalfHeight / uGrid.y * z;   // yards across one painted pixel
    float greenness = smoothstep(.015, .085, around.g - around.b) * smoothstep(-.075, .0, around.g - around.r);
    float grass = ground * greenness;
    // Mossy bark is not foliage. Only clearly green props take the leaf ramp.
    float canopy = prop * greenness * smoothstep(-.012, .030, around.g - around.r);
    float timber = prop * (1.0 - canopy) * smoothstep(.02, .10, around.r - around.b);
    float soil = ground * (1.0 - greenness) * smoothstep(.025, .10, around.r - around.b);
    // Westfall stays orange. The road ramp is for ground without a strong colour of its own.
    float roadRamp = soil * (1.0 - .55 * smoothstep(.17, .34, around.r - around.b));

    // --- tone ------------------------------------------------------------
    // Structure is the difference from the neighbourhood, exaggerated until a
    // seam or a leaf is worth a whole step. The clamp stops bright rings.
    float low = dot(around, Y);
    float fine = dot(lit, Y) - low;
    float crisp = dot(lit - tight, Y);
    float gain = 1.25 + .35 * stone + .55 * body - .75 * ground - .45 * canopy;
    float line = .45 + .55 * body + .15 * stone - .45 * max(ground, canopy);
    // Pale armour and cloth sit near white in the scene. Bring the broad light
    // down first, so buckles, folds and trim still have somewhere to go.
    float broad = mix(low, low / (1.0 + 1.35 * max(low - .16, 0.0)), body);
    float tone = broad + clamp(fine * gain + crisp * line, mix(-.20, -.30, body), .20);
    // Broad light reads flatter than the scene's, so shapes come from marks.
    tone += stone * .035 * smoothstep(.10, .35, low);
    tone = mix(tone, tone * 1.18 + .045 * smoothstep(.04, .22, low), ground);
    // A small figure needs real blacks and a few hot edges to read at all.
    tone = mix(tone, tone * (.56 + .72 * smoothstep(.03, .42, tone)), body);
    // Bodies turn dark towards their sides, which rounds them.
    tone *= 1.0 - .38 * body * (1.0 - smoothstep(.15, .75, -dot(normal, normalize(ray))));
    tone += (facing - .35) * (.05 * body + .075 * stone + .045 * prop + .05 * ground);
    float shade = ground * clamp((.22 - src.a) / .14, 0.0, 1.0);
    tone *= 1.0 - .42 * shade;
    tone *= 1.0 - crevice * (.95 - .35 * body);

    // --- marks -----------------------------------------------------------
    vec3 world = uEye + p;
    float marks = uTexture * (1.0 - smoothstep(170.0, 420.0, z));
    float grain = 0.0;                              // breaks up the steps of the ramp
    vec3 stroke = vec3(0.0);
    if (marks > 0.0 && ground > .5)
    {
        float reach = marks * (1.0 - .45 * smoothstep(12.0, 45.0, z)) * (1.0 - smoothstep(70.0, 190.0, z));
        // Snow and bare rock are smooth. Only grass and earth are made of pieces.
        reach *= mix(.30, 1.0, max(max(grass, soil), smoothstep(.25, .05, low)));
        stroke = strokes(lens, s, p, plane, yard, grass * 1.15 - .05);
        // Worn and lush patches a few yards wide, the same from every distance.
        float patches = noise(vec3(world.xy * .35, 3.0)) * .6 + noise(vec3(world.xy * 1.3, 9.0)) * .4 - .5;
        float light = stroke.z == 0.0 ? mix(.80, .60, grass) : stroke.x;
        tone *= 1.0 + (light - 1.0) * min(reach, 1.3) * mix(.85, 1.0, grass);
        tone *= 1.0 + .22 * grass;
        tone *= 1.0 + patches * marks * mix(.30, .50, grass);
        grain = (stroke.y - .5) * .5;
    }
    else if (marks > 0.0 && body < .5)
    {
        float size = yard * (canopy > .4 ? 3.4 : 2.8);
        // Wood has a grain: its dabs are drawn out upwards into strokes.
        vec3 spot = timber > .25 ? world * vec3(1.0, 1.0, .22) : world;
        vec3 a = dabs(spot, size);
        vec3 b = dabs(spot * 1.02 + 5.0, size * 4.6);
        float own = a.x - .5, wide = b.x - .5;
        float light = smoothstep(.05, .30, low);
        // Leaves: dark masses, a few clusters catching the sun, one bright leaf in each.
        float cluster = smoothstep(-.12, .40, wide + .30 * own + .25 * (facing - .2));
        float leaf = smoothstep(.45, .90, a.x) * (1.0 - smoothstep(.12, .40, a.z));
        float leafLight = smoothstep(.02, .16, low);
        tone += canopy * marks * leafLight * (.07 * own - .030 + .085 * cluster + .27 * leaf * (.18 + cluster));
        // Stone and bark: chips and cracks. Indoors the walls are close and even, and
        // full strength turns them to speckle.
        float pit = smoothstep(.07, .01, a.x), chip = smoothstep(.70, .98, a.x);
        float close = 1.0 - smoothstep(.012, .045, yard);
        tone += (stone + prop * (1.0 - canopy)) * marks * light * (1.0 - .45 * close * stone)
            * (.085 * own + .075 * wide + .05 * chip - .025 * pit);
        grain = (a.y - .5) * .5;
    }

    // --- ramps -----------------------------------------------------------
    float steps = mix(15.0, 19.0, body);
    float t = clamp((floor(sqrt(max(tone, 0.0)) * steps + .5 + grain)) / steps, 0.0, 1.0);
    t *= t;
    vec3 chroma = (lit - dot(lit, Y)) * mix(1.0, broad / max(low, 1e-3), .8);
    vec3 painted = max(vec3(t) + chroma * mix(1.06 - .16 * stone, 1.34, body) * mix(.75, 1.15, smoothstep(.02, .30, t)), 0.0);
    // Shadows lean blue, lights lean warm. The classic pixel-art hue shift.
    painted += mix(vec3(-.006, -.002, .016), vec3(.018, .008, -.016), smoothstep(.08, .55, t))
        * (1.0 - .7 * body) * smoothstep(.0, .06, t);
    float strong = length(chroma);
    painted = mix(painted, meadow(t), .84 * grass);
    painted = mix(painted, leaves(t), .84 * canopy);
    painted = mix(painted, earth(t), max(.82 * roadRamp, .55 * timber));
    painted = mix(painted, masonry(t), .72 * stone * (1.0 - roof) * (1.0 - smoothstep(.05, .20, strong)));
    // Red tiles become the study's slate blue. Tagged roofs only: faction
    // colours, armour and brick stay red.
    float tile = roof * smoothstep(.004, .055, src.r - src.g) * smoothstep(-.03, .02, src.r - src.b);
    painted = mix(painted, slate(t * 1.12), max(tile, .55 * roof * smoothstep(.0, .05, src.b - src.r)) * .95);
    // One blade in five is dry.
    if (stroke.z == 1.0) painted = mix(painted, painted * vec3(1.22, 1.02, .62), .75 * step(.80, stroke.y) * marks);

    // --- air -------------------------------------------------------------
    // Stage scenery: each plane further back is paler, bluer and flatter. It
    // starts early, so the middle distance already belongs to the background.
    float air = .30 * smoothstep(38.0, 130.0, z) + .50 * smoothstep(110.0, 420.0, z);
    air *= mix(1.0, .55, stone * (1.0 - smoothstep(150.0, 400.0, z)));
    vec3 haze = mix(vec3(.285, .305, .345), clamp(uSky * .70, 0.0, .8), .18);
    vec3 relief = vec3(.62, .60, .56) * (dot(painted, Y) - .27);
    painted = mix(painted, vec3(dot(painted, Y)), .75 * air);
    painted = mix(painted, haze + relief + (painted - dot(painted, Y)) * .16, air);

    // --- ink -------------------------------------------------------------
    // One painted pixel, on the nearer surface. Undersides and sides take the
    // line. A stone or roof edge against the light keeps a pale rim instead.
    float top = edges.z * (1.0 - max(edges.x, edges.y) * .5);
    float rim = stone * top * smoothstep(.10, .24, low);
    float ink = edge * (1.0 - rim) * mix(.58, .90, body) * mix(1.0, .62, canopy) * (1.0 - .8 * air);
    painted *= 1.0 - ink;
    painted = mix(painted, vec3(.78, .75, .69), rim * .55 * (1.0 - air));

    // --- hour ------------------------------------------------------------
    // Units keep a little more light than the land, so they are never lost in it.
    // Moonlight takes most of the colour out of grass and earth, less out of cloth.
    painted = mix(painted, vec3(dot(painted, Y)), uNight * mix(.50, .22, body));
    // Pale walls and snow would shine like day.
    float pale = max(dot(painted, Y) - .42, 0.0);
    painted *= 1.0 - .55 * uNight * pale / (pale + .40);
    painted *= uMood * mix(1.0, 1.18, body * uNight);
    vec3 flame = src.rgb + (src.rgb - dot(src.rgb, Y)) * .7;
    painted = mix(painted, max(flame, 0.0) * 1.12, glow);
    painted += halo(ij, z) * (1.0 - glow);

    frag = vec4(mix(src.rgb, clamp(painted, 0.0, 1.0), uStrength), src.a);
}
