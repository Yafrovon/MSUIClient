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
uniform vec3 uAmbient;
uniform int uQuality;
uniform float uAtmosphere, uStorm, uContact, uLighting, uLandscape;
uniform float uSoftPixels, uSunShadows, uScenery;
uniform float uLeaves, uMasonry, uFigures, uPalette, uFinish, uTrialTint;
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
// scene's own pixels is as large as the slope, and walls get streaks. The bent lens
// spreads towards the sides, and a step sideways there also moves up or down: leave
// that out and flat ground near the picture's sides comes out as a cliff.
vec3 planeAt(ivec2 ij, vec3 lens, float s, float z)
{
    float ignored;
    vec2 across = (lensRay(vec2(ij) + vec2(1.5, .5), ignored) - lensRay(vec2(ij) + vec2(-.5, .5), ignored)).xy * .5;
    float up = 2.0 * uHalfHeight * s / uGrid.y;
    float iz = 1.0 / z;
    vec2 d1 = vec2(1.0 / depthAt(ij + ivec2(3,0)), 1.0 / depthAt(ij + ivec2(0,3))) - iz;
    vec2 d2 = iz - vec2(1.0 / depthAt(ij - ivec2(3,0)), 1.0 / depthAt(ij - ivec2(0,3)));
    vec2 step3 = mix(d1, d2, lessThan(abs(d2), abs(d1))) / 3.0, slope;
    slope.y = step3.y / up;
    slope.x = (step3.x - slope.y * across.y) / across.x;
    return mat3(uViewToWorld) * vec3(slope, -(iz - dot(slope, lens.xy)));
}


// A point in view space to its pixel on the bent picture.
vec2 projectView(vec3 v)
{
    vec2 t = v.xy / max(-v.z, .01);
    float k = 1.0;
    if (uLens.x > 0.0)
    {
        float c = inversesqrt(1.0 + t.x * t.x);
        k = (uLens.x + 1.0) * c / (uLens.x + c);
    }
    return (vec2(t.x * k / uLens.y, t.y * k / uHalfHeight - uLens.w) * .5 + .5) * uGrid;
}

vec2 onPicture(vec3 rel) { return projectView(rel * mat3(uViewToWorld)); }

// Trace the yard-scale gap from the receiving surface towards the same sun
// as the scene. Project each step through the curved lens, and require a
// nearby blocker rather than darkening everything behind a silhouette.
float sunlightBlocked(vec3 p, float yard, float facing, float receiver)
{
    if (!uHasDepth || facing <= .04 || uSun.z < .05 || receiver <= .0) return 0.0;
    int steps = uQuality == 2 ? 24 : uQuality == 1 ? 15 : 9;
    float span = mix(3.65, 8.5, smoothstep(.014, .10, yard));
    float bias = .020 + 1.4 * yard;
    vec3 origin = p * mat3(uViewToWorld);
    vec3 toSun = uSun * mat3(uViewToWorld);
    float blocked = 0.0;
    float figureCoverage = 0.0;
    for (int i = 1; i <= steps; ++i)
    {
        float t = float(i) / float(steps);
        float distance = span * t * (.58 + .42 * t);
        vec3 q = origin + toSun * distance;
        float test = -q.z;
        if (test <= .05) break;
        vec2 screen = projectView(q);
        vec2 margin = min(screen, uGrid - screen);
        float border = min(margin.x, margin.y);
        if (border < 0.0) break;
        ivec2 ij = ivec2(screen);
        float gap = test - depthAt(ij);
        if (gap > bias)
        {
            float tag = colorAt(ij).a;
            float thin = 1.0 - smoothstep(.082,.105,tag);
            float thick = mix(.53, 1.38, smoothstep(.5,.62,tag) * (1.0 - smoothstep(.74,.83,tag)));
            thick = mix(thick, .14, thin) + yard * 2.6;
            float hit = smoothstep(bias, bias + .055 + yard, gap) * (1.0 - smoothstep(.47 * thick, thick, gap));
            float along = (1.0 - smoothstep(.58, 1.0, t)) * smoothstep(.0, 12.0, border);
            // A sword or a loose strap may only cross a single ray step.
            // Integrate coverage along the ray so those narrow cast shadows
            // don't appear once per step as a row of parallel stripes.
            if (tag > .76)
            {
                float spanPerStep = span * (.58 + .84 * t) / float(steps);
                figureCoverage += hit * along * min(spanPerStep, .23);
                blocked = max(blocked, smoothstep(.08, .37, figureCoverage));
            }
            else blocked = max(blocked, hit * along * (1.0 - .56 * thin));
            if (blocked > .98) break;
        }
    }
    return blocked * smoothstep(.04, .50, facing) * receiver;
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
    // Scale each mark with its material. Preserve the irregular centres on
    // the surface and let the brush texture blend between native samples.
    float scale = mix(1.0, material == LEAVES ? .92 : material == EARTH ? 1.04 : .96, uSoftPixels);
    float size = mix(uBrush, min(uBrush, 1.24), uSoftPixels) / scale;
    vec2 at = (pixel - onPicture(seed.xyz)) / size / 128.0;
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
    float daylight = clearDay * (1.0 - .75 * glare) * (1.0 - uPalette * uStorm);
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
    // Small changes in the cloud boundary read as tufts at full size.
    // Keep the broad transition in the dimmer haze near the horizon.
    float tuft = noise(p * 122.0) - .5;
    float edge = uSoftPixels * smoothstep(.03, .18, elevation);
    float width = mix(.16, .098, edge);
    float body = smoothstep(-width, width, mass + .062 * tuft * edge * min(1.0, uTexture));
    float tone = .52 + 1.15 * lit + .22 * smoothstep(.05, .50, mass) - .22 * smoothstep(.18, .02, elevation);
    tone += (noise(vec3(pixel / uBrush * .40, 7.0)) - .5) * .16 * uTexture;
    tone = floor(clamp(tone, 0.0, 1.0) * 8.0 + .5) / 8.0;
    vec3 cloud = tone < .5 ? mix(vec3(.395,.470,.625), vec3(.610,.655,.745), tone * 2.0)
                           : mix(vec3(.610,.655,.745), vec3(.820,.830,.840), tone * 2.0 - 1.0);
    vec3 sky = mix(blue, cloud, body * .94);
    sky *= 1.0 + (noise(vec3(pixel / uBrush * .55, 2.0)) - .5) * .10 * uTexture;
    sky = mix(sky, vec3(dot(sky, Y)), .15 * uPalette);
    // A dark broken underside picks the cloud out of the blue even when a
    // single band of sun catches the crown.
    float underside = smoothstep(.0, .23, -lit) * body;
    sky *= 1.0 - vec3(.23,.18,.12) * uScenery * underside;
    sky += uScenery * (1.0 - body) * vec3(-.024,-.012,.024);
    if (uSoftPixels > 0.0)
    {
        // The sky has no world surface. Keep its flecks on the dome.
        float fleck = noise(dir * (.74 * uGrid.y / max(1.0, 2.0 * uHalfHeight * uBrush)) + 13.0) - .5;
        sky += vec3(.092,.092,.081) * fleck * uSoftPixels * min(1.0, uTexture);
    }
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

// Contrast lost, chroma lost, fraction of air. Each smooth segment
// adds the difference from the preceding distance stop in world yards.
vec3 perspective(float d)
{
    return vec3(.05,.03,.03) * smoothstep(20., 40., d)
         + vec3(.10,.07,.07) * smoothstep(40., 80., d)
         + vec3(.15,.10,.12) * smoothstep(80.,150., d)
         + vec3(.20,.15,.18) * smoothstep(150.,300.,d)
         + vec3(.15,.10,.15) * smoothstep(300.,500.,d);
}

// Before the hour tint. Keep the light's hue here but don't apply night twice.
vec3 airLight()
{
    vec3 sky = mix(uSky, uAmbient, .43);
    float light = dot(sky, Y);
    vec3 chroma = (sky - light) / max(.25, light);
    float day = (1.0 - uNight) * (1.0 - .65 * uStorm);
    vec3 base = vec3(clamp(.30 + .27 * light, .32, .49)) + .10 * clamp(chroma, -.65, .65);
    return base + day * vec3(-.024, .004, .040);
}

// ---------------------------------------------------------------- main

// Keep the silhouette of the distant land in several washes of rock,
// wooded foothills and light. The upper haze uses the sky that actually
// lies behind the ridge, including the same clouds on both sides of it.
vec3 paintRange(vec3 base, vec3 stand, vec3 ray, vec3 skyLight, float key, out float bank)
{
    vec3 dir = normalize(ray);
    float ridge = noise(stand * vec3(.026,.026,.008)) - .5;
    float spur = noise(stand * vec3(.097,.097,.040) + ridge) - .5;
    float crag = noise(stand * vec3(.38,.38,.17) + 2.0 * spur) - .5;
    float fleck = noise(stand * vec3(.86,.86,.46) + 1.6 * crag) - .5;
    float facets = .62 * ridge + .43 * spur + .35 * crag + .35 * fleck;
    // A continuous band along the horizon avoids islands of suspended
    // rock when small outcrops peek through. Keep only a light ragged edge.
    vec2 bearing = normalize(dir.xy + 1e-6);
    float fold = noise(vec3(bearing * 13.0, 2.0)) - .5;
    float notch = noise(vec3(bearing * 42.0, 17.0)) - .5;
    float tooth = noise(vec3(bearing * 182.0, 5.0)) - .5;
    float rise = dir.z + .080 * fold + .039 * notch + .012 * tooth
        + .035 * (.62 * ridge + .43 * spur + .22 * crag);
    float rock = smoothstep(.032, .128, rise);
    vec3 grove = mix(base, vec3(.155,.180,.148), .64) + facets * vec3(.26,.25,.12);
    vec3 granite = mix(base, vec3(.291,.303,.340), .66) + vec3(.36,.33,.29) * facets;
    granite += vec3(.22,.20,.164) * smoothstep(.10,.37,facets + .19 * (key - .55));
    vec3 slopes = mix(grove, granite, rock);
    vec3 far = mix(slopes, skyLight, .20 + .30 * smoothstep(.044,.145,rise));
    bank = smoothstep(.128,.141,rise) * smoothstep(.15,.4,dot(uSky,Y))
        * smoothstep(.02,.20,uSky.b - uSky.r);
    return mix(base, far, .88);
}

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
    int radius = uQuality < 2 ? 1 : 2;
    for (int v = -radius; v <= radius; ++v)
        for (int u = -radius; u <= radius; ++u)
        {
            if (u == 0 && v == 0) continue;
            ivec2 at = ij + ivec2(u, v) * stride;
            float r2 = float(u * u + v * v);
            float w = exp(-r2 * .22) * step(abs(depthAt(at) - z), slack * sqrt(r2) * float(stride));
            vec4 sampleColor = colorAt(at);
            vec3 close = sampleColor.rgb * uRelight;
            // Bilateral guidance: do not borrow sky at a parapet, a bright
            // tabard on a path, or lettering and decoration from the next face.
            float range = dot(close - lit, close - lit);
            float alike = (1.0 - smoothstep(.065, .17, abs(sampleColor.a - src.a))) / (1.0 + 16.0 * range);
            w *= mix(1.0, alike, uFinish);
            around += close * w; weight += w;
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
    float airMix = uHasDepth ? uAtmosphere * uOutdoors : 0.0;
    vec3 loss = perspective(length(p));
    float retreat = airMix * loss.x;

    float crevice = 0.0, occlusion = 0.0, soilWeight = 0.0;
    vec3 bounce = vec3(0.0);
    vec2 spoke = vec2(1.0, 0.0);
    for (int i = 0; i < 8; ++i)
    {
        vec2 to = pixel + round(spoke * (i % 2 == 0 ? 4.0 : 11.0) * uBrush);
        vec3 delta = rayAt(to) * depthAt(ivec2(to)) - p;
        float len = max(length(delta), 1e-4);
        crevice += max(0.0, dot(normal, delta) / len - .15) * (1.0 - smoothstep(.03, .16, len / z));
        // Local contact in *yards*. Reject an unrelated surface many yards
        // in front, and never draw a dark fringe across the sky.
        float near = 1.0 - smoothstep(.18, mix(1.35, .50, body), len);
        occlusion += near * max(0.0, dot(normal, delta) / len - .14);
        if (body > .5 && uFigures > 0.0)
        {
            vec4 neighbour = colorAt(ivec2(to));
            float earth = near * (1.0 - smoothstep(.24,.32,neighbour.a));
            bounce += neighbour.rgb * earth;
            soilWeight += earth;
        }
        spoke = mat2(.7071, .7071, -.7071, .7071) * spoke;
    }
    crevice = min(crevice * .20, .5);
    float contact = uContact * min(.24, .14 * occlusion);

    float yard = 2.0 * uHalfHeight / uGrid.y * z;       // yards across one pixel
    float low = dot(around, Y), fine = dot(lit, Y) - low;
    float greenness = smoothstep(.015, .085, around.g - around.b) * smoothstep(-.075, .0, around.g - around.r);
    float tuft = ground * (1.0 - smoothstep(.082, .093, src.a));
    float grass = ground * greenness;
    float canopy = prop * greenness * smoothstep(-.050, -.005, around.g - around.r);
    float timber = prop * (1.0 - canopy) * smoothstep(.02, .10, around.r - around.b);
    float soil = ground * (1.0 - greenness) * smoothstep(.025, .10, around.r - around.b);
    // The same dark flecks that read as gravel on a path turn bright
    // sand and snow into salt-and-pepper noise. Use the ungraded ground.
    float paleGround = ground * max(smoothstep(.43,.67,low),
        smoothstep(.02,.13,around.b - around.r) * smoothstep(.16,.39,low));
    float roadRamp = soil * (1.0 - .55 * smoothstep(.17, .34, around.r - around.b));
    float tile = roof * max(smoothstep(.004, .055, src.r - src.g) * smoothstep(-.03, .02, src.r - src.b), .55 * smoothstep(.0, .05, src.b - src.r));

    // --- light ------------------------------------------------------------
    // The study is lit by one low, warm sun: faces towards it are cream, the rest slate.
    float key = mix(.55, smoothstep(-.25, .75, facing), uOutdoors);
    // Tufts carry the darkest tag of all, but stand in the light.
    float shade = ground * clamp((.22 - src.a) / .14, 0.0, 1.0) * smoothstep(.085, .10, src.a);
    // Masonry and far hills are laid in flat: one tone to a face, and the brushwork on top of it.
    // The client's soot and grooves, and the round shading of its hills, only show through a little.
    // Window glass is no darker than the soot, but much bluer than any wall. It stays deep.
    float pane = uOutdoors * stone * (1.0 - roof) * smoothstep(.24, .40, (around.b - around.r) / max(low, .02)) * (1.0 - smoothstep(.27, .36, low));
    float calm = uOutdoors * stone * mix(.45, 1.0, smoothstep(.015, .050, yard * uBrush)) * (1.0 - pane) * (1.0 - .45 * uNight);
    // By night the hills stay a dark shape against the sky.
    float hill = uOutdoors * ground * smoothstep(90.0, 220.0, z) * (1.0 - .75 * uNight);
    float tone = low;
    tone = mix(tone, .36 * pow(max(low, .001) / .36, .85), calm * smoothstep(.05, .15, low));
    // Hills: light and wooded stretches that run down the slope.
    vec3 stand = uEye + p;
    float stretch = noise(vec3(stand.xy * .034, stand.z * .011 + 4.0)) * .6 + noise(vec3(stand.xy * .10, stand.z * .035 + 8.0)) * .4 - .5;
    tone = mix(tone, .31 * pow(max(low, .001) / .31, .35) * (1.0 + .8 * stretch), hill);
    tone *= 1.0 - .50 * pane;
    float broad = smoothstep(.36, .66, key);
    tone *= mix(1.0, mix(.55, 1.60, key) + calm * mix(.38, -.12, key), stone);
    tone *= mix(1.0, mix(.55, 1.30, key), prop);
    float cliff = ground * smoothstep(.80, .55, normal.z);
    tone *= mix(1.0, mix(mix(.62, 1.30, key), mix(.86, 1.18, broad), hill), cliff);
    tone *= 1.0 - .50 * shade;
    tone += tuft * uLeaves * .036;
    tone *= 1.0 - crevice * (.95 - .35 * body);
    float day = uOutdoors * (1.0 - uNight) * (1.0 - uStorm * .75);
    tone *= 1.0 + uLighting * day * ground * (.22 * (facing - .53)) * (1.0 - hill);
    tone *= 1.0 + uMasonry * stone * day * (1.0 - roof) * (.08 + .13 * key - .24 * max(-normal.z,0.0));
    tone *= 1.0 - .23 * pane * uMasonry;

    // --- figures ----------------------------------------------------------
    // Nothing is painted over people. They keep every buckle and get real blacks.
    if (body > .5)
    {
        float t = low / (1.0 + 1.35 * max(low - .16, 0.0)) + clamp(fine * 1.7, -.30, .24);
        t *= .60 + .66 * smoothstep(.03, .42, t);
        t *= 1.0 - .38 * (1.0 - smoothstep(.15, .75, -dot(normal, normalize(ray))));
        t = max(t * (1.0 - crevice * .6) + (facing - .35) * .05, 0.0);
        // A matte shoulder to highlights, retaining the small light rims
        // of a buckle. Restrict this response to lit, low-chroma highlights.
        float metal = (1.0 - smoothstep(.07, .26, length(lit - dot(lit,Y)))) * smoothstep(.25,.56,low);
        float bevel = metal * smoothstep(.03,.18,fine) * max(.0, facing);
        float soft = t / (1.0 + .46 * max(t - .46, .0));
        soft *= (1.0 - .32 * crevice) * (.96 + day * .15 * (key - .52));
        tone = mix(t, soft + .044 * bevel, uFigures);
    }

    // --- brushwork ---------------------------------------------------------
    vec3 dabs = vec3(1.0);
    vec4 seed = vec4(0.0);
    float marks = (1.0 - .56 * retreat) * uTexture * (1.0 - body) * (1.0 - .6 * smoothstep(170.0, 520.0, z));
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
        // Keep large stones and tufts but remove the uniformly sharp grit.
        float quiet = ground * uLandscape * (1.0 - hill);
        structure *= (1.0 - .5 * retreat) * (1.0 - .50 * quiet);
        marks *= (1.0 - .32 * quiet - .15 * canopy * uLeaves) * (1.0 - .12 * uFinish);
        float chip = mix(.44, .36, ground) + .32 * grass + .24 * canopy;
        marks *= 1.0 + chip * uSoftPixels * (1.0 - retreat) * (1.0 - hill);
        marks *= 1.0 - .46 * uSoftPixels * paleGround;
        tone = max(tone + clamp(fine * structure * (1.0 - max(.35 * calm, .75 * hill)), -.16, .16), 0.0);
        float dark = 1.0 - smoothstep(.06, .24, tone + .08 * (seed.w - .5));
        dabs = pow(brush(material, dark, seed, pixel), vec3(marks * (material == SLATE ? .85 * mix(.5, 1.0, far) : material == WOOD ? .40 : material == GRASS ? 1.30 : material == STONE ? mix(.75, .55, calm) : material == ROCK ? (stone > .5 ? .8 : mix(2.0, 1.5, hill)) : 1.0)));

        // How bright the material is for what it is, 0..1.2, and the study's colour for that.
        float patches = noise(vec3((uEye + p).xy * .35, 3.0)) * .6 + noise(vec3((uEye + p).xy * 1.3, 9.0)) * .4 - .5;
        t = pow(clamp(tone, 0.0, 1.2), .62);
        vec3 own = max(vec3(tone) + (lit - dot(lit, Y)) * mix(.7, 1.05, smoothstep(.02, .3, tone)), 0.0);
        t *= 1.0 + patches * ground * mix(.45, .25, uLandscape);
        float is = material == GRASS ? max(grass, .6 * ground) : material == LEAVES ? canopy : material == EARTH ? roadRamp
            : material == SLATE ? tile : stone > .5 ? stone * (1.0 - .85 * pane) * (1.0 - smoothstep(.05, .20, length(lit - dot(lit, Y)))) : material == WOOD ? timber * .7 : 0.0;
        vec3 paint = material == GRASS ? tint(t * 1.86, vec3(.200,.192,.068), vec3(.405,.375,.135), vec3(.68,.61,.26))
            : material == LEAVES ? tint(t * 1.30, vec3(.088,.104,.036), vec3(.200,.226,.078), vec3(.46,.47,.18))
            : material == EARTH ? tint(t * 1.76, vec3(.262,.204,.100), vec3(.425,.342,.182), vec3(.70,.59,.38))
            : material == SLATE ? tint(t * 1.10, vec3(.085,.115,.255), vec3(.180,.232,.440), vec3(.42,.48,.70))
            : material == WOOD ? tint(t * 1.05, vec3(.125,.095,.045), vec3(.285,.215,.115), vec3(.55,.44,.28))
            : tint(t * 1.16, vec3(.170,.178,.205), vec3(.480,.450,.400), vec3(.92,.86,.74));
        if (material == LEAVES && uLeaves > 0.0)
        {
            // Clusters follow the canopy, not a screen pattern. Lift leaf
            // interiors but leave timber and the gaps between leaves alone.
            float crown = noise(stand * vec3(.64,.64,.95));
            float tips = noise(stand * 2.8 + 19.0);
            float warm = smoothstep(.38,.83,.68 * crown + .32 * tips);
            float sun = .29 + .49 * key + .27 * (crown - .5) + .13 * (tips - .5);
            vec3 leaf = mix(vec3(.104,.151,.075),vec3(.30,.33,.118),smoothstep(.30,.88,sun));
            leaf += vec3(.084,.047,-.002) * warm;
            leaf *= clamp(.74 + 2.0 * (tone - .085),.54,1.32);
            paint = mix(paint, leaf, .78 * uLeaves);
        }
        if (material == SLATE)
            paint = mix(paint, tint(t, vec3(.067,.097,.170),vec3(.164,.236,.363),vec3(.41,.49,.63)),uMasonry);
        if (stone > .5 && roof < .1 && uMasonry > 0.0)
        {
            // Follow the actual mortar and courses. Pool moss at damp
            // occluded joints rather than using a fixed altitude.
            float joint = smoothstep(.023,.105,-fine);
            float worn = smoothstep(.025,.13,fine);
            float damp = smoothstep(.28,.74,noise(stand * .51)) * smoothstep(.04,.24,crevice) * uOutdoors;
            vec3 weather = (1.0 + .10 * worn - .19 * joint) * mix(vec3(1.0),vec3(.72,.82,.57),damp);
            paint *= mix(vec3(1.0),weather,uMasonry);
            own *= mix(vec3(1.0),weather,uMasonry * .50);
        }
        painted = mix(own, paint, is * .92) * mix(vec3(dot(dabs, Y)), dabs, .35 + .65 * is);
        // Give the larger shapes a value range of their own. Let small
        // highlights stand up on pale earth and picked-out masonry.
        float broken = clamp((low - .28) * .40, -.055, .065);
        float scale = 1.0 + day * uSoftPixels * (1.0 - retreat)
            * (ground * (.19 * soil - .12 * grass + .48 * patches) + .7 * stone * broken);
        painted *= mix(scale, 1.0, .8 * paleGround);
        painted += vec3(.96,.94,.86) * uSoftPixels * stone * clamp(.54 * fine, -.045, .067);
    }
    else painted += mix(vec3(-.006, -.002, .016), vec3(.012, .006, -.010), smoothstep(.08, .55, tone));

    if (body > .5 && soilWeight > .0)
    {
        vec3 groundTint = bounce / soilWeight;
        painted += uFigures * clamp(groundTint - dot(groundTint,Y), -.15,.15) * .13;
    }
    // Group the small marks into a few larger masses of light and shade.
    // Broad illumination follows the landscape and the sun, never the eye.
    float composition = uScenery * day;
    if (composition > .0)
    {
        float grain = dot(dabs, Y) - 1.0;
        if (ground > .5 && hill < .5)
        {
            vec3 toCloud = vec3(stand.xy + (180.0 - stand.z) * uSun.xy / max(.3, uSun.z), 3.);
            float broken = noise(toCloud * .074) * .61 + noise(stand * .31) * .27 + .12 * seed.w;
            float pool = smoothstep(.38,.61,broken);
            float lit = mix(.79, 1.073, pool);
            lit = mix(lit, 1.065 + .12 * pool, .84 * soil);
            lit = mix(lit, .96 + .06 * pool, .83 * paleGround);
            painted *= mix(vec3(1.), mix(vec3(.90,.96,1.055),vec3(1.06,1.01,.91),pool) * lit,
                composition * (1.0 - hill));
            painted *= 1.0 + composition * (grass * vec3(.025,.008,-.10) + soil * vec3(.035,-.006,-.055));
            painted += vec3(.063,.058,.040) * composition * smoothstep(.11,.35,grain)
                * (grass * pool + soil * .86);
        }
        if (body > .5)
        {
            // Tie the figure's lit edges to the same warm light as the
            // scenery. Keep tiny specular points and a broad matte shadow.
            float metal = smoothstep(.24,.55,low) * (1.0 - smoothstep(.042,.20,length(lit - dot(lit,Y))));
            float trim = smoothstep(.03,.15,fine) * smoothstep(.12,.65,key);
            vec3 inked = painted * mix(vec3(.81,.81,.88), vec3(1.10,1.05,.96), smoothstep(.32,.66,key));
            inked += vec3(.080,.066,.046) * trim + vec3(.055,.06,.06) * metal;
            painted = mix(painted, inked, composition * uFigures);
        }
        if (canopy > .05)
        {
            float crown = .55 * noise(stand * .82) + .28 * noise(stand * 2.9) + .17 * seed.w;
            float leaf = smoothstep(.40,.68,crown + .12 * grain + .18 * (key - .5));
            vec3 shade = painted * vec3(.66,.68,.60);
            vec3 golden = painted * vec3(1.38,1.28,.90) + vec3(.149,.127,.041);
            painted = mix(painted, mix(shade, golden, leaf), canopy * composition);
        }
        if (stone > .5)
        {
            float chip = clamp(fine * .80 + grain * .23, -.10, .16);
            vec3 plaster = painted * vec3(1.025,1.02,.98) + vec3(chip * .73);
            plaster = mix(plaster, vec3(.345,.328,.306), .085);
            vec3 slate = mix(painted, vec3(.062,.085,.214) + (dot(painted,Y) - .11) * vec3(.72,.85,1.23),.75);
            slate += (chip + .08 * (seed.w - .5)) * vec3(.48,.58,.84);
            vec3 patina = mix(plaster, slate, roof * (.42 + .58 * tile));
            patina *= mix(vec3(.76,.81,.95),vec3(1.13,1.08,.98),smoothstep(.18,.68,key));
            painted = mix(painted, patina, composition * (1.0 - .74 * pane));
        }
    }
    if (uSunShadows > 0.0 && day > .01)
    {
        float receive = (1.0 - smoothstep(58.0, 125.0, z)) * (1.0 - .86 * body) * (1.0 - .58 * tuft);
        float cast = sunlightBlocked(p, yard, facing, receive) * uSunShadows * day;
        painted *= 1.0 - vec3(.47,.42,.31) * cast * (1.0 - .55 * shade);
    }
    painted *= 1.0 - contact * vec3(1.0,.91,.74);
    painted *= mix(vec3(1),vec3(.95,.98,1.06),shade * ground * uLighting);

    // --- air -------------------------------------------------------------
    float air = .30 * smoothstep(38.0, 130.0, z) + .42 * smoothstep(110.0, 420.0, z);
    air *= mix(1.0, .55, stone * (1.0 - smoothstep(150.0, 400.0, z)));
    vec3 haze = mix(mix(vec3(.315, .350, .410), vec3(.372, .398, .478), hill), clamp(uSky * .70, 0.0, .8), .18);
    vec3 relief = mix(vec3(.72, .70, .66), vec3(.86, .80, .70), hill) * (dot(painted, Y) - .27);
    vec3 skyLight = airLight();
    vec3 distant = mix(painted, vec3(dot(painted, Y)), loss.y);
    // Compress into a dark middle value before adding sky colour. Keep the
    // silhouette against the bright horizon even at maximum range.
    // Air itself already costs contrast. Charge only the remainder here.
    distant = mix(distant, vec3(.255), (loss.x - loss.z) / (1.0 - loss.z));
    distant = mix(distant, skyLight, loss.z);
    painted = mix(painted, vec3(dot(painted, Y)), .75 * air);
    painted = mix(painted, haze + relief + (painted - dot(painted, Y)) * .16, air);

    // Reserve the strongest separation for the very distant backdrop.
    // Keep middle-distance masonry legible against it.
    painted = mix(painted, distant, airMix * (1.0 - composition * (stone * .56 + prop * .23) * (1.0 - smoothstep(115.,230.,z))));
    float range = composition * uAtmosphere * ground * smoothstep(170.,315.,length(p)) * smoothstep(-.11,.04,normalize(ray).z);
    float bank = 0.0;
    if (range > .0)
        painted = mix(painted, paintRange(painted, stand, ray, skyLight, key, bank), range);
    air = mix(air, loss.x * 1.3, airMix);

    // --- ink -------------------------------------------------------------
    float top = edges.z * (1.0 - max(edges.x, edges.y) * .5);
    float rim = stone * top * smoothstep(.10, .24, low);
    painted *= 1.0 - edge * (1.0 - .77 * tuft * uLeaves) * (1.0 - .42 * uFinish) * (1.0 - rim) * mix(.62, .0, body) * mix(1.0, .5, canopy) * (1.0 - .8 * air);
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
        if (rimmed.a > 0.0) painted = mix(painted, rimmed.rgb / rimmed.a * .16 + vec3(.020, .014, .030), min(rimmed.a, 1.0) * mix(.9, .32, uFigures) * (1.0 - retreat));
    }

    float luma = max(.0, dot(painted,Y));
    float shadow = 1.0 - smoothstep(.05,.34,luma);
    vec3 graded = mix(painted,vec3(luma), .07 + .13 * grass + .08 * canopy);
    graded += shadow * vec3(.009,.012,.020);
    graded *= mix(vec3(.935,.973,1.034),vec3(1.024,1.0,.967), smoothstep(.10,.50,luma));
    graded += vec3(.009,.019,.013) * grass;
    vec3 high = max(vec3(0.0),graded - .69);
    graded -= high * high / (.52 + high);
    painted = mix(painted,graded,uPalette * (1.0 - .55 * uNight));
    // Deep ink below the half-tones unifies figures, ground and masonry.
    float ink = (1.0 - smoothstep(.035,.355,luma)) * (1.0 - retreat);
    painted -= composition * ink * mix(1.0,.55,body) * min(painted * .32, vec3(.026,.028,.036));
    // Optional spring and amber trials. Work in the existing material masks
    // so fresh greens stop at the verge and the effect follows the sun.
    if (uTrialTint != 0.0)
    {
        float leaf = max(grass, canopy);
        float lit = smoothstep(.035,.48,luma);
        vec3 spring = mix(vec3(.018,.056,.062), vec3(.080,.108,.046), lit);
        spring += leaf * vec3(-.018,.069,.020) * (.38 + lit);
        vec3 amber = mix(vec3(.045,.015,.042),vec3(.175,.063,-.043),lit);
        amber += leaf * vec3(.055,.013,-.008) * lit;
        vec3 chroma = painted - dot(painted, Y);
        vec3 glaze = uTrialTint > 0.0 ? spring : amber;
        painted += (glaze + .20 * chroma) * day * (1.0 - retreat) * (1.0 - .72 * body);
    }
    // A stable broken value ramp. No screen-space or animated random source.
    if (uFinish > 0.0 && body < .5 && uTexture > .0)
    {
        float grain = (seed.w - .5) * .004 * (1.0 - retreat);
        float y = dot(painted,Y);
        float quant = floor(y * 64.0 + .5 + .35 * (seed.w - .5)) / 64.0 - y;
        painted += (grain + .17 * quant) * uFinish * min(uTexture,1.0) * smoothstep(.02,.14,y);
    }

    // --- hour ------------------------------------------------------------
    painted = mix(painted, vec3(dot(painted, Y)), uNight * mix(.50, .22, body));
    float pale = max(dot(painted, Y) - .42, 0.0);
    painted *= 1.0 - .55 * uNight * pale / (pale + .40);
    painted *= uMood * mix(1.0, 1.18, body * uNight);
    // Match the dome after all pigment and hour adjustments. Fading towards
    // sky before grading leaves an outline of the original ridge.
    if (range * bank > .0)
        painted = mix(painted, paintSky(ray, skyLight, pixel), range * bank);
    vec3 flame = src.rgb + (src.rgb - dot(src.rgb, Y)) * .7;
    painted = mix(painted, max(flame, 0.0) * 1.12, glow);
    painted += halo(ij, z) * (1.0 - glow);
    frag = vec4(mix(src.rgb, clamp(painted, 0.0, 1.0), uStrength), src.a);
}
