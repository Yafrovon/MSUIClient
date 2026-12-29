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
uniform sampler2DArray uBrushes; // tools/storybook/brushes.py: eight materials in light, then in shade
uniform float uBrush;            // picture pixels per pixel of the study
uniform float uOutdoors;         // 0 in a building or cave, where no sun falls

const vec3 Y = vec3(.213, .715, .072);
ivec2 gridSize;

vec4 colorAt(ivec2 p) { return texelFetch(uGridColor, clamp(p, ivec2(0), gridSize - 1), 0); }
float depthAt(ivec2 p) { return texelFetch(uGridDepth, clamp(p, ivec2(0), gridSize - 1), 0).r; }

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

float noise(vec3 p)
{
    vec3 i = floor(p), f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    vec4 a = vec4(hash4(i).x, hash4(i + vec3(1,0,0)).x, hash4(i + vec3(0,1,0)).x, hash4(i + vec3(1,1,0)).x);
    vec4 b = vec4(hash4(i + vec3(0,0,1)).x, hash4(i + vec3(1,0,1)).x, hash4(i + vec3(0,1,1)).x, hash4(i + vec3(1,1,1)).x);
    a = mix(a, b, f.z);
    return mix(mix(a.x, a.y, f.x), mix(a.z, a.w, f.x), f.y);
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


// World point, relative to the eye, to its pixel on the bent picture.
vec2 onPicture(vec3 rel)
{
    vec3 v = rel * mat3(uViewToWorld);
    vec2 t = v.xy / max(-v.z, .01);
    float k = 1.0;
    if (uLens.x > 0.0)
    {
        float c = inversesqrt(1.0 + t.x * t.x);
        k = (uLens.x + 1.0) * c / (uLens.x + c);
    }
    return (vec2(t.x * k / uLens.y, t.y * k / uHalfHeight - uLens.w) * .5 + .5) * uGrid;
}

const int GRASS = 0, EARTH = 1, LEAVES = 2, STONE = 3, SLATE = 4, WOOD = 5, THATCH = 6, ROCK = 7;

// Brushwork out of the study, after "StyleBlit" (Sykora et al. 2019). The surface is
// covered with seeds that never move. Around each lies a scrap of the study, facing the
// viewer and as large as it was painted, and it travels with its seed. The scraps keep
// their size on the picture, so nearer ground gets more seeds: sizes go in octaves, and
// each seed of the wide pattern takes over at its own moment.
vec4 scrap(vec3 p, float yard, float size)
{
    float level = log2(max(size * yard, .004)), base = floor(level), grown = level - base;
    vec4 found = vec4(0.0);
    for (int o = 1; o >= 0; --o)
    {
        float cell = exp2(base + float(o));
        vec3 q = (uEye + p) / cell + mod(base + float(o), 8.0) * 17.0, corner = floor(q - .5);
        float near = 1e9;
        vec3 seed = vec3(0.0);
        vec4 lot = vec4(0.0);
        for (int i = 0; i < 8; ++i)
        {
            vec3 c = corner + vec3(i & 1, (i >> 1) & 1, i >> 2);
            vec4 h = hash4(c);
            vec3 r = c + .2 + .6 * h.xyz - q;
            float d = dot(r, r);
            if (d < near) { near = d; seed = r; lot = h; }
        }
        found = vec4(p + seed * cell, lot.w);
        if (o == 1 && fract(lot.w * 7.31 + lot.x * 3.7) < smoothstep(.1, .9, grown)) break;
    }
    return found;
}

vec3 brush(int material, float shade, vec4 seed, vec2 pixel)
{
    vec2 at = (pixel - onPicture(seed.xyz)) / uBrush / 128.0;
    float lot = seed.w;
    if (fract(lot * 31.0) < .5) at.x = -at.x;
    at += fract(lot * vec2(53.0, 97.0));
    float layer = float(material) + (shade > fract(lot * 13.0) ? 8.0 : 0.0);
    vec3 e = textureLod(uBrushes, vec3(at, layer), 0.0).rgb;
    return e * e * 4.0;
}

// ---------------------------------------------------------------- colour

// The study's own colour for a material, from nothing over shade and light to a hot edge.
// The mean of the dabs, so it is darker than the material looks.
vec3 tint(float t, vec3 shade, vec3 light, vec3 hot)
{
    return t < .35 ? shade * t / .35 : t < .70 ? mix(shade, light, (t - .35) / .35) : mix(light, hot, min((t - .70) / .5, 1.0));
}

// ---------------------------------------------------------------- sky

// Heaps of cloud standing on the horizon, built on a cylinder around the eye.
// Round lumps at three sizes give the cauliflower edge. A second look a little
// nearer the light says which side of each lump is bright.
float cloudMass(vec3 p, float height)
{
    float big = noise(p * vec3(.95, .95, 2.1) + 5.0) * .8 + noise(p * vec3(.8, .8, 6.5) + 11.0) * .45;
    float lump = 1.0 - sqrt(dab(p * vec3(2.6, 2.6, 3.6) + 3.0).z);
    float curl = 1.0 - sqrt(dab(p * vec3(6.4, 6.4, 8.2) + 23.0).z);
    float knot = 1.0 - sqrt(dab(p * vec3(15.0, 15.0, 18.0) + 41.0).z);
    float tuft = noise(p * 46.0);
    float cover = .30 * smoothstep(.0, .14, height) - .95 * smoothstep(.34, .90, height);
    return big * 1.25 + lump * .55 + curl * .32 + knot * .13 + tuft * .07 - 1.70 + cover;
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
    float body = smoothstep(-.16, .16, mass);
    float tone = .52 + 1.15 * lit + .22 * smoothstep(.05, .50, mass) - .22 * smoothstep(.18, .02, elevation);
    tone += (noise(vec3(pixel / uBrush * .40, 7.0)) - .5) * .16 * uTexture;
    tone = floor(clamp(tone, 0.0, 1.0) * 8.0 + .5) / 8.0;
    vec3 cloud = tone < .5 ? mix(vec3(.395,.470,.625), vec3(.610,.655,.745), tone * 2.0)
                           : mix(vec3(.610,.655,.745), vec3(.820,.830,.840), tone * 2.0 - 1.0);
    vec3 sky = mix(blue, cloud, body * .94);
    sky *= 1.0 + (noise(vec3(pixel / uBrush * .55, 2.0)) - .5) * .10 * uTexture;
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
        float r = i % 3 == 0 ? 3.0 : i % 3 == 1 ? 8.0 : 15.0, wide = 2.0 * uBrush;
        ivec2 at = ij + ivec2(round(spoke * r * wide));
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
    float z = depthAt(ij), s;
    vec3 lens = lensRay(pixel, s), ray = mat3(uViewToWorld) * lens;
    if (uHasDepth && z > uFar * .985)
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

    // Every hour is painted from the light of noon. The hour goes on at the end.
    float glow = glowing(src);
    vec3 lit = src.rgb * uRelight;

    vec3 around = lit * 1.2;
    float weight = 1.2, slack = z * .035 + .12;
    int stride = uBrush > 1.6 ? 3 : 2;
    for (int v = -2; v <= 2; ++v)
        for (int u = -2; u <= 2; ++u)
        {
            if (u == 0 && v == 0) continue;
            ivec2 at = ij + ivec2(u, v) * stride;
            float r2 = float(u * u + v * v);
            float w = exp(-r2 * .22) * step(abs(depthAt(at) - z), slack * sqrt(r2) * float(stride));
            around += colorAt(at).rgb * uRelight * w; weight += w;
        }
    around /= weight;

    // How far each neighbour drops away BEHIND the plane this surface lies in.
    vec4 next = vec4(depthAt(ij + ivec2(1,0)), depthAt(ij - ivec2(1,0)), depthAt(ij + ivec2(0,1)), depthAt(ij - ivec2(0,1)));
    vec4 behind = next - z;
    vec4 planar = 2.0 / z - 1.0 / next.yxwz;
    vec4 expected = mix(vec4(1e6), 1.0 / max(planar, vec4(1e-6)), greaterThan(planar, vec4(1e-6)));
    float gap = mix(z * .075 + .30, z * .03 + .12, body);
    vec4 beyond = next - max(vec4(z), mix(min(expected, vec4(z * 3.0)), vec4(z), body));
    vec4 edges = smoothstep(vec4(gap), vec4(gap * 2.2), beyond);
    float edge = max(max(edges.x, edges.y), max(edges.z, edges.w));

    vec3 p = ray * z, plane = planeAt(ij, lens, s, z);
    vec3 px = abs(behind.x) < abs(behind.y) ? rayAt(pixel + vec2(1,0)) * (z + behind.x) - p : p - rayAt(pixel - vec2(1,0)) * (z + behind.y);
    vec3 py = abs(behind.z) < abs(behind.w) ? rayAt(pixel + vec2(0,1)) * (z + behind.z) - p : p - rayAt(pixel - vec2(0,1)) * (z + behind.w);
    vec3 normal = body > .5 ? normalize(cross(px, py) + 1e-9) : -normalize(plane);
    float facing = dot(normal, uSun);

    float crevice = 0.0;
    vec2 spoke = vec2(1.0, 0.0);
    for (int i = 0; i < 8; ++i)
    {
        vec2 to = pixel + round(spoke * (i % 2 == 0 ? 4.0 : 11.0) * uBrush);
        vec3 delta = rayAt(to) * depthAt(ivec2(to)) - p;
        float len = max(length(delta), 1e-4);
        crevice += max(0.0, dot(normal, delta) / len - .15) * (1.0 - smoothstep(.03, .16, len / z));
        spoke = mat2(.7071, .7071, -.7071, .7071) * spoke;
    }
    crevice = min(crevice * .20, .5);

    float yard = 2.0 * uHalfHeight / uGrid.y * z;       // yards across one pixel
    float low = dot(around, Y), fine = dot(lit, Y) - low;
    float greenness = smoothstep(.015, .085, around.g - around.b) * smoothstep(-.075, .0, around.g - around.r);
    float grass = ground * greenness;
    float canopy = prop * greenness * smoothstep(-.050, -.005, around.g - around.r);
    float timber = prop * (1.0 - canopy) * smoothstep(.02, .10, around.r - around.b);
    float soil = ground * (1.0 - greenness) * smoothstep(.025, .10, around.r - around.b);
    float roadRamp = soil * (1.0 - .55 * smoothstep(.17, .34, around.r - around.b));
    float tile = roof * max(smoothstep(.004, .055, src.r - src.g) * smoothstep(-.03, .02, src.r - src.b), .55 * smoothstep(.0, .05, src.b - src.r));

    // --- light ------------------------------------------------------------
    // The study is lit by one low, warm sun: faces towards it are cream, the rest slate.
    float key = mix(.55, smoothstep(-.25, .75, facing), uOutdoors);
    // Tufts carry the darkest tag of all, but stand in the light.
    float shade = ground * clamp((.22 - src.a) / .14, 0.0, 1.0) * smoothstep(.085, .10, src.a);
    float tone = low;
    tone *= mix(1.0, mix(.55, 1.60, key), stone);
    tone *= mix(1.0, mix(.55, 1.30, key), prop);
    float cliff = ground * smoothstep(.80, .55, normal.z);
    tone *= mix(1.0, mix(.62, 1.30, key), cliff);
    tone *= 1.0 - .50 * shade;
    tone *= 1.0 - crevice * (.95 - .35 * body);

    // --- figures ----------------------------------------------------------
    // Nothing is painted over people. They keep every buckle and get real blacks.
    if (body > .5)
    {
        float t = low / (1.0 + 1.35 * max(low - .16, 0.0)) + clamp(fine * 1.7, -.30, .24);
        t *= .60 + .66 * smoothstep(.03, .42, t);
        t *= 1.0 - .38 * (1.0 - smoothstep(.15, .75, -dot(normal, normalize(ray))));
        t = max(t * (1.0 - crevice * .6) + (facing - .35) * .05, 0.0);
        tone = t;
    }

    // --- brushwork ---------------------------------------------------------
    vec3 dabs = vec3(1.0);
    vec4 seed = vec4(0.0);
    float marks = uTexture * (1.0 - body) * (1.0 - .6 * smoothstep(170.0, 520.0, z));
    float t = 0.0;
    vec3 painted = max(vec3(tone) + (lit - dot(lit, Y)) * mix(1.0, 1.25, body), 0.0);
    if (body < .5)
    {
        seed = scrap(p, yard, 26.0 * uBrush);
        float lot = fract(seed.w * 17.0);
        // One material for a whole scrap: tufts reach into the road, not a blend of both.
        // Close up the client's own stonework has the detail. The study's chips are for walls far off.
        float far = smoothstep(.030, .075, yard * uBrush);
        float steep = ground * smoothstep(.72, .5, normal.z);
        int material = canopy > .30 ? LEAVES : stone > .5 ? (tile > .3 ? SLATE : far > lot ? STONE : ROCK) : prop > .5 ? WOOD
            : steep > lot ? ROCK : greenness > .25 + .5 * lot ? GRASS : EARTH;
        float structure = material == LEAVES ? .45 : material == GRASS ? .7 : 1.25;
        tone = max(tone + clamp(fine * structure, -.16, .16), 0.0);
        float dark = 1.0 - smoothstep(.06, .24, tone + .08 * (seed.w - .5));
        dabs = pow(brush(material, dark, seed, pixel), vec3(marks * (material == SLATE ? .85 * mix(.5, 1.0, far) : material == WOOD ? .40 : material == GRASS ? 1.30 : material == STONE ? .75 : material == ROCK ? (stone > .5 ? .8 : 2.0) : 1.0)));

        // How bright the material is for what it is, 0..1.2, and the study's colour for that.
        float patches = noise(vec3((uEye + p).xy * .35, 3.0)) * .6 + noise(vec3((uEye + p).xy * 1.3, 9.0)) * .4 - .5;
        t = pow(clamp(tone, 0.0, 1.2), .62);
        vec3 own = max(vec3(tone) + (lit - dot(lit, Y)) * mix(.7, 1.05, smoothstep(.02, .3, tone)), 0.0);
        t *= 1.0 + patches * .45 * ground;
        float is = material == GRASS ? max(grass, .6 * ground) : material == LEAVES ? canopy : material == EARTH ? roadRamp
            : material == SLATE ? tile : stone > .5 ? stone * (1.0 - smoothstep(.05, .20, length(lit - dot(lit, Y)))) : material == WOOD ? timber * .7 : 0.0;
        vec3 paint = material == GRASS ? tint(t * 1.86, vec3(.200,.192,.068), vec3(.405,.375,.135), vec3(.68,.61,.26))
            : material == LEAVES ? tint(t * 1.30, vec3(.088,.104,.036), vec3(.200,.226,.078), vec3(.46,.47,.18))
            : material == EARTH ? tint(t * 1.76, vec3(.262,.204,.100), vec3(.425,.342,.182), vec3(.70,.59,.38))
            : material == SLATE ? tint(t * 1.10, vec3(.085,.115,.255), vec3(.180,.232,.440), vec3(.42,.48,.70))
            : material == WOOD ? tint(t * 1.05, vec3(.125,.095,.045), vec3(.285,.215,.115), vec3(.55,.44,.28))
            : tint(t * 1.16, vec3(.170,.178,.205), vec3(.480,.450,.400), vec3(.92,.86,.74));
        painted = mix(own, paint, is * .92) * mix(vec3(dot(dabs, Y)), dabs, .35 + .65 * is);
    }
    else painted += mix(vec3(-.006, -.002, .016), vec3(.012, .006, -.010), smoothstep(.08, .55, tone));

    // --- air -------------------------------------------------------------
    float air = .30 * smoothstep(38.0, 130.0, z) + .42 * smoothstep(110.0, 420.0, z);
    air *= mix(1.0, .55, stone * (1.0 - smoothstep(150.0, 400.0, z)));
    vec3 haze = mix(vec3(.315, .350, .410), clamp(uSky * .70, 0.0, .8), .18);
    vec3 relief = vec3(.72, .70, .66) * (dot(painted, Y) - .27);
    painted = mix(painted, vec3(dot(painted, Y)), .75 * air);
    painted = mix(painted, haze + relief + (painted - dot(painted, Y)) * .16, air);

    // --- ink -------------------------------------------------------------
    float top = edges.z * (1.0 - max(edges.x, edges.y) * .5);
    float rim = stone * top * smoothstep(.10, .24, low);
    painted *= 1.0 - edge * (1.0 - rim) * mix(.62, .0, body) * mix(1.0, .5, canopy) * (1.0 - .8 * air);
    painted = mix(painted, vec3(.86, .82, .72), rim * .6 * (1.0 - air));
    if (body < .5)
    {
        // A dark line beside a figure, in its own colour, so it takes nothing away from it.
        vec4 rimmed = vec4(0.0);
        for (int i = 0; i < 8; ++i)
        {
            ivec2 at = ij + ivec2(round(spoke * (i < 4 ? 1.0 : 2.0) * max(uBrush, 1.0)));
            vec4 c = colorAt(at);
            if (c.a > .80 && depthAt(at) < z * .985 - .05) rimmed += vec4(c.rgb * uRelight, 1.0) * (i < 4 ? 1.0 : .45);
            spoke = i == 3 ? mat2(.7071, .7071, -.7071, .7071) * spoke : vec2(-spoke.y, spoke.x);
        }
        if (rimmed.a > 0.0) painted = mix(painted, rimmed.rgb / rimmed.a * .16 + vec3(.020, .014, .030), min(rimmed.a, 1.0) * .9);
    }

    // --- hour ------------------------------------------------------------
    painted = mix(painted, vec3(dot(painted, Y)), uNight * mix(.50, .22, body));
    float pale = max(dot(painted, Y) - .42, 0.0);
    painted *= 1.0 - .55 * uNight * pale / (pale + .40);
    painted *= uMood * mix(1.0, 1.18, body * uNight);
    vec3 flame = src.rgb + (src.rgb - dot(src.rgb, Y)) * .7;
    painted = mix(painted, max(flame, 0.0) * 1.12, glow);
    painted += halo(ij, z) * (1.0 - glow);
    frag = vec4(mix(src.rgb, clamp(painted, 0.0, 1.0), uStrength), src.a);
}
