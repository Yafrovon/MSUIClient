#version 330 core

// Icons and portraits. Their pixels are already the right size, so only grade
// them like the painting: firmer seams, fewer tones, blue shadows, warm lights.
// Alpha is ordinary coverage here.
in vec2 vUv;
out vec4 frag;
uniform sampler2D uScene, uLow;
uniform float uStrength;

const vec3 Y = vec3(.213, .715, .072);

float grit(vec2 p)
{
    vec3 q = fract(p.xyx * vec3(.1031, .1030, .0973));
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z) - .5;
}

void main()
{
    ivec2 ij = ivec2(vUv * vec2(textureSize(uScene, 0)));
    vec4 src = texelFetch(uScene, ij, 0);
    float lum = dot(src.rgb, Y), low = dot(texture(uLow, vUv).rgb, Y);
    float tone = low + clamp((lum - low) * 1.45, -.22, .22);
    tone = mix(tone, tone * tone * (3.0 - 2.0 * tone), .35);
    float t = clamp(floor(sqrt(max(tone, 0.0)) * 16.0 + .5 + grit(vec2(ij)) * .5) / 16.0, 0.0, 1.0);
    t *= t;
    vec3 color = vec3(t) + (src.rgb - lum) * 1.10;
    color += mix(vec3(-.006, -.002, .014), vec3(.014, .006, -.012), smoothstep(.08, .55, t));
    frag = vec4(mix(src.rgb, clamp(color, 0.0, 1.0), uStrength), src.a);
}
