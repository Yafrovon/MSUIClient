#version 330 core

// Enlarge the painting without showing its squares. Two readings are blended:
// a sharp curve through sixteen painted pixels keeps detail crisp, and a fold
// along whichever diagonal agrees with itself turns stair steps into lines.
uniform sampler2D uPainting, uTags;  // the picture, and the painting whose alpha tells figures apart
uniform vec2 uOrigin;
uniform int uPixel;
uniform float uSoftPixels;
out vec4 frag;

const float FOLD = 0.5;
// Inside a figure buckles, seams and faces are one painted pixel wide. There the
// curve is steepened and some of the square kept. Its outer edge stays smooth.
const float BITE = 0.9, SQUARE = 0.2;
// Settling takes a little off strokes that are one pixel wide. This puts it back, but not
// where the step is large: that is an outline, and it was softened on purpose.
const float CRISP = 0.55, CRISP_BODY = 0.95;
const vec3 Y = vec3(.213, .715, .072);

vec3 at(ivec2 p) { return texelFetch(uPainting, clamp(p, ivec2(0), textureSize(uPainting, 0) - 1), 0).rgb; }

vec4 curve(float t)     // Catmull-Rom
{
    float a = t * t, b = a * t;
    return .5 * vec4(-b + 2.0 * a - t, 3.0 * b - 5.0 * a + 2.0, -3.0 * b + 4.0 * a + t, b - a);
}

void main()
{
    vec2 p = (gl_FragCoord.xy - uOrigin) / float(uPixel) - .5;
    ivec2 i = ivec2(floor(p));
    vec2 f = p - vec2(i);
    if (uPixel == 1)
    {
        vec3 c = at(i), n = at(i + ivec2(0,1)), s = at(i - ivec2(0,1)), e = at(i + ivec2(1,0)), w = at(i - ivec2(1,0));
        vec3 least = min(min(n, s), min(e, w)), most = max(max(n, s), max(e, w));
        float step1 = dot(max(most, c) - min(least, c), Y), light = dot(most, Y);
        float tag = texelFetch(uTags, clamp(i, ivec2(0), textureSize(uTags, 0) - 1), 0).a;
        float body = smoothstep(.76, .92, tag);
        // Keep every native sample. Modulate only the detail left by settling:
        // mortar and seams can carry more contrast than the flecks on soil.
        float hard = smoothstep(.50, .61, tag);
        float response = mix(.27, .80, hard) + .09 * body;
        float much = mix(CRISP, CRISP_BODY, body) * mix(1.0, response, uSoftPixels)
            * (1.0 - .8 * smoothstep(.12, .35, step1)) * smoothstep(.0, .04, light);
        vec3 room = (max(most, c) - min(least, c)) * .35;       // no halos
        vec3 crisp = clamp(c + (c - (n + s + e + w) * .25) * much, max(min(least, c) - room, 0.0), max(most, c) + room);
        frag = vec4(crisp, 1.0);
        return;
    }

    vec4 wx = curve(f.x), wy = curve(f.y);
    vec3 sharp = vec3(0.0);
    for (int v = 0; v < 4; ++v)
        for (int u = 0; u < 4; ++u)
            sharp += at(i + ivec2(u, v) - 1) * wx[u] * wy[v];
    vec3 a = at(i), b = at(i + ivec2(1,0)), c = at(i + ivec2(0,1)), d = at(i + ivec2(1,1));
    sharp = clamp(sharp, min(min(a, b), min(c, d)), max(max(a, b), max(c, d)));      // no bright rings

    vec3 fold;
    if (abs(dot(a - d, Y)) < abs(dot(b - c, Y)))
        fold = f.x > f.y ? a + (b - a) * f.x + (d - b) * f.y : a + (d - c) * f.x + (c - a) * f.y;
    else
        fold = f.x + f.y < 1.0 ? a + (b - a) * f.x + (c - a) * f.y : d + (c - d) * (1.0 - f.x) + (b - d) * (1.0 - f.y);
    vec3 soft = mix(sharp, fold, FOLD);
    float inside = 1.0;
    for (int k = 0; k < 4; ++k)
        inside = min(inside, smoothstep(.76, .92, texelFetch(uTags, clamp(i + ivec2(k & 1, k >> 1), ivec2(0), textureSize(uPainting, 0) - 1), 0).a));
    vec3 low = min(min(a, b), min(c, d)), high = max(max(a, b), max(c, d));
    vec3 keen = clamp(sharp + (sharp - (a + b + c + d) * .25) * BITE, low, high);
    keen = mix(keen, at(ivec2(floor(p + .5))), SQUARE * (1.0 - uSoftPixels));
    frag = vec4(mix(soft, keen, inside), 1.0);
}
