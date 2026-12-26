#version 330 core

uniform sampler2D uPainting;
uniform vec2 uOrigin;
uniform int uPixel;
out vec4 frag;

void main()
{
    frag = texelFetch(uPainting, ivec2(gl_FragCoord.xy - uOrigin) / uPixel, 0);
}
