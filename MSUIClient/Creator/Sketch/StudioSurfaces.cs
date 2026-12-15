using SkiaSharp;
using static System.MathF;

namespace MSUIClient.Creator.Sketch;

// Greyscale masks stay editable through the normal colour, blend and UV tracks. These are
// baked into local BLPs so the same materials work in the world without a special shader.
public enum SketchSurface
{
    Plain, Plasma, Corona, Veil, Edge, Wake, Starburst, Fracture, Wave, Smoke, Spark, Runestone, ThunderSigil,
    Feather, Leaf, Cleaver, Iris
}

public static class StudioSurfaces
{
    private static float Saturate(float v) => Math.Clamp(v, 0, 1);
    private static float Bell(float v) => Exp(-v * v);
    private static float Smooth(float x) => x * x * (3 - 2 * x);
    private static float Hash(int x, int y)
    {
        uint h = unchecked((uint)x * 0x9e3779b9u + (uint)y * 0x27d4eb2du);
        h = unchecked((h ^ h >> 16) * 0x7feb352du);
        h = unchecked((h ^ h >> 15) * 0x846ca68bu);
        return (h ^ h >> 16) / (float)uint.MaxValue;
    }

    private static float Noise(float x, float y)
    {
        int i = (int)Floor(x), j = (int)Floor(y);
        float u = Smooth(x - i), v = Smooth(y - j);
        return (1 - v) * ((1 - u) * Hash(i, j) + u * Hash(i + 1, j))
             + v * ((1 - u) * Hash(i, j + 1) + u * Hash(i + 1, j + 1));
    }

    private static float Cloud(float x, float y) =>
        .5f * Noise(x, y) + .27f * Noise(2*x - y, 2*y + x) +
        .15f * Noise(4*x + 2*y, 4*y - 2*x) + .08f * Noise(11*x, 11*y);

    public static SKBitmap Render(SketchSurface surface)
    {
        int n = surface is SketchSurface.Fracture or SketchSurface.Wave ? 512 :
                surface == SketchSurface.Spark ? 128 : 256;
        var bitmap = new SKBitmap(new SKImageInfo(n, n, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        var pixels = new SKColor[n * n];
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float u = (i + .5f) / n, v = (j + .5f) / n;
                float x = 2*u - 1, y = 1 - 2*v;
                float r = Sqrt(x*x + y*y);
                float opacity = Mask(surface, u, v, x, y, r);
                // Plasma wraps a solid sphere. The other masks are cut out by alpha.
                byte a = (byte)Round(255 * Saturate(opacity));
                pixels[j*n + i] = surface is SketchSurface.Plasma or SketchSurface.Runestone
                    ? new SKColor(a, a, a, 255) : new SKColor(255, 255, 255, a);
            }
        bitmap.Pixels = pixels;
        return bitmap;
    }

    private static float Mask(SketchSurface surface, float u, float v, float x, float y, float r)
    {
        if (surface is SketchSurface.Feather or SketchSurface.Leaf)
        {
            bool leaf = surface == SketchSurface.Leaf;
            float vein = x - (leaf ? 0 : .17f*(1-y*y));
            float rib = y - Abs(vein)*.59f;
            float grain = Cloud(7*vein, 60*rib);
            float width = Pow(Saturate(1-y*y), leaf ? .8f : .55f) * (leaf ? .93f : .63f+.18f*y);
            float d = width - Abs(vein) - (leaf ? .04f : .18f)*grain;
            float barb = Pow(Abs(Sin(rib * (leaf ? 11 : 34) + grain)), 12);
            return Saturate(d*28) * (.22f + grain*.4f + .42f*barb + .52f*Bell(d*15) + Bell(vein*21));
        }
        if (surface == SketchSurface.Cleaver)
        {
            float lip = x + .83f - .46f*y*y;
            float back = .84f - x - 1.12f*Pow(Abs(y), .53f);
            float cut = Saturate(Min(lip,back)*54) * Saturate((1-Abs(y))*28);
            return cut * (.32f + .22f*Cloud(12*x,10*y) + .82f*Bell((lip-.12f)*11) +
                .56f*Bell((lip-.32f)*58) + .48f*Bell(back*18));
        }
        if (surface == SketchSurface.Iris)
        {
            float slit = Abs(x) - .155f*Saturate(1-1.27f*y*y);
            float a = Atan2(y,x);
            float fibres = Cloud(30*Cos(a),30*Sin(a)+r);
            return Saturate((.98f-r)*22) * Saturate(slit*38) *
                (.18f + .85f*fibres + Bell(slit*16) + .7f*Bell((r-.83f)*28));
        }
        if (surface == SketchSurface.Runestone)
        {
            float rim = Max(Abs(x), Abs(y)), grain = Cloud(8*x, 8*y);
            float chisel = Abs(Abs(x) + Abs(y) - .84f);
            return .13f + grain * .32f + .29f * Saturate((rim - .7f)*6) +
                .29f * Bell((rim - .62f)*60) + .38f * Bell(chisel*44) + .16f * y;
        }
        if (surface == SketchSurface.ThunderSigil)
        {
            float diamond = Abs(x) + Abs(y);
            float bolt = Abs(x - .78f*y + (y > 0 ? .155f : -.155f));
            float mark = Max(Bell(bolt*11) * Saturate((.54f - Abs(y))*20),
                Bell(y*17) * Saturate((.22f - Abs(x))*25));
            return mark + .84f * Bell((diamond - .71f)*29) + .36f * Bell((diamond - .84f)*46)
                + .27f * Bell(r*2) + .75f * Bell((Abs(x) - .68f)*11) * Bell(y*10);
        }
        if (surface == SketchSurface.Plasma)
        {
            // Periodic around the meridian. Distort ridges with a coarser moving liquid.
            float a = Tau*u + .55f*Sin(11*v), s = Sin(PI*v);
            float px = 2.6f*s*Cos(a), py = 2.6f*s*Sin(a) + 5*v;
            float f = Cloud(px, py);
            float vein = Cloud(px + 2*f, py - 2*f) - .49f;
            return .045f + .5f*f*f + .6f*Bell(vein*25) + .24f*Bell(vein*9);
        }
        if (surface == SketchSurface.Wake)
        {
            // The head is at +X. The tail breaks into separate tapering filaments.
            float w = .04f + .6f*Pow(u, .6f);
            float t = (y + .14f*Sin(11*u)*(1-u)) / w;
            float f = Cloud(5*u, 9*t + 1.8f*Sin(u*13));
            float thread = Sin(18*t + 12*u + 7*f);
            return Smooth(Saturate((1-u)*7))*Pow(u, .92f)*Bell(t*1.08f) *
                (.13f + 1.55f*f*f + .68f*Pow(Abs(thread), 16));
        }
        if (r >= .99f) return 0;
        float edge = Saturate((.99f - r)*6);
        if (surface == SketchSurface.Spark)
            return edge * (.8f*Bell(r*4) + .3f*Bell(r*1.8f));
        if (surface == SketchSurface.Starburst)
            return edge * (.75f*Bell(y*54)*Exp(-3*Abs(x)) + .44f*Bell(x*46)*Exp(-7*Abs(y))
                + .83f*Bell(r*6) + .18f*Bell(r*2.5f));
        float angle = Atan2(y, x);
        float noise = Cloud(4*x, 4*y);
        float warp = noise - .5f;
        switch (surface)
        {
            case SketchSurface.Corona:
            {
                float rim = r - .52f - .08f*warp;
                float ray = Cloud(11*Cos(angle) + 3*r, 11*Sin(angle) - r);
                return edge * (.23f*Bell(rim*5) + Bell(rim*53)*(.42f + ray) +
                    .7f*Pow(ray, 2)*Bell((rim - .08f)*6) + .1f*Bell(r*2));
            }
            case SketchSurface.Veil:
                return edge * Saturate((.8f - r + .35f*warp)*4) * (.51f + noise);
            case SketchSurface.Edge:
            {
                // Taper at both tips. Two ridges, a hard lip and a ragged swept inner edge.
                float t = y / .79f;
                float taper = Saturate(1 - t*t);
                float d = (x + .49f - .81f*t*t + .03f*warp) / (.024f + .26f*taper);
                return edge * Saturate(taper*5) * (.95f*Bell(d*6) + .46f*Bell(d*1.8f)
                    + Bell((d - .56f + .67f*warp)*5)*noise + .19f*Bell((d - .4f)*.73f));
            }
            case SketchSurface.Smoke:
                return edge * Bell(r*1.69f) * Saturate((noise - .27f)*3.6f);
            case SketchSurface.Wave:
            {
                float band = r - .59f - .14f*warp;
                float spokes = Noise(Cos(angle)*55, Sin(angle)*55);
                return edge * (.95f*Bell(band*53) + .5f*Bell(band*12) + .55f*Bell((band+.09f)*72)
                    + Bell((band - .1f)*8)*Pow(spokes, 4)) * (.18f + 1.45f*noise);
            }
            case SketchSurface.Fracture:
            {
                // Warp radial Voronoi boundaries into forked fissures, widest near the hit.
                float a = angle + .38f*warp + .12f*(Cloud(22*x, 22*y) - .5f);
                float px = Cos(a) * (1.4f + r*2.8f), py = Sin(a) * (1.4f + r*2.8f);
                int ix = (int)Floor(px), iy = (int)Floor(py);
                float near = 100, next = 100;
                for (int i = ix-1; i <= ix+1; i++)
                    for (int j = iy-1; j <= iy+1; j++)
                    {
                        float dx = px-i-Hash(i,j), dy = py-j-Hash(j,i+31);
                        float dist = dx*dx + dy*dy;
                        if (dist < near) { next = near; near = dist; }
                        else if (dist < next) next = dist;
                    }
                float gap = Sqrt(next) - Sqrt(near);
                return edge * Saturate((.79f - r + .36f*warp)*4) *
                    (Bell(gap*20) + .41f*Bell(gap*5) + .2f*Bell(r*3));
            }
            default: return 0;
        }
    }
}
