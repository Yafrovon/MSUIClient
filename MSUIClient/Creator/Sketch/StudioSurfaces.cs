using SkiaSharp;
using static System.MathF;

namespace MSUIClient.Creator.Sketch;

// Greyscale masks stay editable through the normal colour, blend and UV tracks. These are
// baked into local BLPs so the same materials work in the world without a special shader.
public enum SketchSurface
{
    Plain, Plasma, Corona, Veil, Edge, Wake, Starburst, Fracture, Wave, Smoke, Spark, Runestone, ThunderSigil,
    Feather, Leaf, Cleaver, Iris, Flame, Sundial, Helix, Slipstream, Silk, Flute, Accretion, Bronze,
    // Set-piece materials (appended): opaque shading for the sculpted signatures.
    Stud, Ivory, Mint, Masonry, Bark, Carving, Plank, Folio, Pawprint, Web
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
        int n = surface is SketchSurface.Fracture or SketchSurface.Wave or SketchSurface.Accretion ? 512 :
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
                // Materials on solid shells carry their shading in RGB.
                byte a = (byte)Round(255 * Saturate(opacity));
                // A plank or a page is a cut-out: shading and outline together.
                pixels[j*n + i] = surface is SketchSurface.Plank or SketchSurface.Folio
                    ? new SKColor(a, a, a, (byte)Round(255 * Saturate(surface == SketchSurface.Folio
                        ? (.6f - Max(Abs(x), Abs(y)))*40
                        : (.78f*Pow(Saturate(1 - Pow(Abs(y), 2.2f)), .6f) - Abs(x))*22)))
                    : Opaque(surface) ? new SKColor(a, a, a, 255) : new SKColor(255, 255, 255, a);
            }
        bitmap.Pixels = pixels;
        return bitmap;
    }

    // These carry their shading in RGB on an opaque texture. The rest are alpha masks.
    public static bool Opaque(SketchSurface surface) => surface is SketchSurface.Plasma or SketchSurface.Runestone
        or SketchSurface.Bronze or (>= SketchSurface.Ivory and <= SketchSurface.Folio);

    private static float Mask(SketchSurface surface, float u, float v, float x, float y, float r)
    {
        if (surface == SketchSurface.Plank)
        {
            // A feather cut from a board: grain along its length, a raised quill,
            // slanted barb cuts and a bevel that darkens toward the edge.
            float inside = .78f*Pow(Saturate(1 - Pow(Abs(y), 2.2f)), .6f) - Abs(x);
            float barbs = Pow(Abs(Sin(17*(y + .6f*Abs(x)))), 7);
            return .58f + .17f*Cloud(30*x, 2.6f*y) + .2f*Bell(x*13) - .22f*barbs*Saturate(Abs(x)*9)
                - .3f*Saturate(1 - inside*7);
        }
        if (surface == SketchSurface.Folio)
        {
            // A parchment leaf inside the middle of the quad: ruled lines of broken
            // script, a wide margin and a gilt rule round the edge.
            float px = x / .6f, py = y / .6f;
            float line = py*9 - Floor(py*9);
            float word = Hash((int)Floor(px*13 + 40), (int)Floor(py*9 + 40));
            float script = Bell((line - .5f)*5) * Saturate((.78f - Abs(px))*12) * Saturate((.82f - Abs(py))*12)
                * (word > .22f ? 1 : 0);
            return .8f + .1f*Cloud(5*x, 5*y) - .42f*script + .16f*Bell((Max(Abs(px), Abs(py)) - .92f)*30);
        }
        if (surface == SketchSurface.Pawprint)
        {
            // One broad pad and four toes.
            float pad = 1 - Sqrt(Pow(x/.46f, 2) + Pow((y + .26f)/.36f, 2));
            float toes = -1;
            foreach (var (tx, ty) in new[] { (-.54f, .16f), (-.2f, .5f), (.2f, .5f), (.54f, .16f) })
                toes = Max(toes, 1 - Sqrt(Pow((x - tx)/.17f, 2) + Pow((y - ty)/.23f, 2)));
            return Saturate(Max(pad, toes)*5);
        }
        if (surface == SketchSurface.Web)
        {
            // Twelve spokes and sagging rings between them.
            if (r >= .98f) return 0;
            float a = Atan2(y, x);
            float spokes = Pow(Abs(Cos(6*a)), 60);
            float sag = r*8 - .32f*Abs(Sin(6*a));
            float rings = Bell((sag - Floor(sag) - .5f)*7) * Saturate((r - .1f)*9);
            return Saturate((.98f - r)*9) * (.85f*spokes + .6f*rings + .5f*Bell(r*9));
        }
        if (surface == SketchSurface.Ivory)
        {
            // Polished bone: fine grain, a worn edge and a soft top light.
            float rim = Max(Abs(x), Abs(y));
            return .8f + .1f*Cloud(3*x, 15*y) - .3f*Saturate((rim - .8f)*5) + .07f*y;
        }
        if (surface == SketchSurface.Mint)
        {
            // A struck coin: raised rim, beaded border and a five-point star. The
            // cylinder side only samples the outer rows, which become the milled edge.
            if (r > 1) return .62f + .3f*Pow(Abs(Sin(60*PI*u)), 2);
            float star = Saturate((.36f + .15f*Cos(5*Atan2(x, y)) - r)*14);
            float beads = Bell((r - .72f)*26) * Pow(Abs(Cos(14*Atan2(y, x))), 4);
            return .46f + .09f*Cloud(6*x, 6*y) + .4f*Bell((r - .9f)*13) + .36f*star + .3f*beads;
        }
        if (surface == SketchSurface.Masonry)
        {
            // Eight courses of ten stones, every other course shifted half a stone.
            // Ten whole stones keep the seam invisible around a tower.
            float row = v*8;
            int course = (int)Floor(row);
            float col = u*10 + (course % 2)*.5f;
            int stone = ((int)Floor(col) % 10 + 10) % 10;
            float fx = col - Floor(col), fy = row - course;
            float joint = Min(Min(fx, 1 - fx)*2.2f, Min(fy, 1 - fy)*1.5f);
            float face = .42f + .26f*Hash(stone, course) + .14f*Cloud(22*u + course, 19*v);
            return .13f + (face - .13f)*Saturate(joint*9) + .1f*Bell((joint - .12f)*14);
        }
        if (surface == SketchSurface.Bark)
        {
            // Long furrows that wander around the trunk. Periodic in u.
            float a = Tau*u;
            float px = 2.2f*Cos(a), py = 2.2f*Sin(a);
            float drift = Cloud(px + 2.1f*v, py + 2.1f*v);
            float furrow = Pow(Abs(Sin(7*a + 5.5f*drift + 1.6f*v)), .55f);
            return .26f + .5f*furrow*(.55f + .45f*Cloud(3*px, 3*py + 9*v)) + .14f*Bell((furrow - .95f)*9);
        }
        if (surface == SketchSurface.Carving)
        {
            // Two carved faces around a log, front and back, cut into upright grain.
            // Painted rings round the eyes, a row of teeth and a band at each end stand
            // out pale. The pupils, the brow and the mouth are cut dark.
            float s = 2*(u*2 + .5f - Floor(u*2 + .5f)) - 1;
            float h = 1 - 2*v;
            float wood = .5f + .17f*Cloud(34*s, 2.4f*h) + .05f*Cloud(9*s, 30*h);
            float side = Abs(s);
            float eye = Sqrt(Pow((side - .43f)/.25f, 2) + Pow((h - .26f)/.18f, 2));
            float brow = Bell((h - .57f - .13f*side)*13) * Saturate((.86f - side)*9);
            float ridge = Bell(s*8) * Saturate((h + .22f)*7) * Saturate((.45f - h)*7);
            float mouth = Saturate((.66f - side)*12) * Saturate((.15f - Abs(h + .46f))*16);
            float teeth = mouth * Pow(Abs(Sin(s*15)), 5);
            float lips = Saturate((.7f - side)*12) * Bell((Abs(h + .46f) - .17f)*26);
            float bands = Bell((Abs(h) - .9f)*15);
            return wood + .42f*Bell((eye - 1)*6) - .42f*Bell(eye*2.4f) - .3f*brow + .16f*ridge
                - .34f*mouth + .72f*teeth - .2f*lips + .3f*bands - .16f*Bell((eye - 1.5f)*5);
        }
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
        if (surface == SketchSurface.Bronze)
        {
            float azimuth=Tau*u;
            float sheen=.5f+.5f*Cos(3*azimuth+.38f*Sin(7*v));
            float engraving=Bell((v-.69f-.042f*Abs(Sin(12*azimuth)))*132);
            return .095f+.18f*sheen+.46f*Pow(sheen,14)+.12f*Cloud(8*x,34*y)+
                .31f*engraving+.52f*Bell((v-.18f)*41)+.64f*Bell((v-.91f)*64);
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
        if (surface == SketchSurface.Slipstream)
        {
            // Periodic around the cylinder. A broken specular line, a broad shaded
            // belly and a second thread stay together as the UVs scroll.
            float a=Tau*u;
            float bend=Sin(PI*(u+v*1.43f+.053f*Sin(3*a+v*8)));
            float d=Abs(bend);
            float veins=.47f+.53f*Cloud(4*Cos(a)+v*3,5*Sin(a)+v*8);
            return Saturate(v*9)*Saturate((1-v)*9)*veins*
                (.41f*Bell(d*4.8f)+.84f*Bell((d-.07f)*41)+.5f*Bell((d-.29f)*58));
        }
        if (surface == SketchSurface.Silk)
        {
            float hem=Abs(x+.18f*Sin(7*v)) / (.11f+.68f*Pow(v,.76f));
            float folds=.5f+.5f*Cos(x*29+Sin(v*11)+.6f*Sin(38*x));
            return Saturate(8*(1-hem))*Saturate(9*v)*Saturate((1-v)*8)*
                (.21f+.4f*folds+.6f*Bell((hem-.87f)*22))*(.74f+.4f*Cloud(7*x,4*y));
        }
        if (surface == SketchSurface.Flute)
        {
            float s=Sin(Tau*u+1.33f*v);
            return (.21f+.47f*Pow(.5f+.5f*s,3)+.7f*Bell((s-.59f)*12))*
                Saturate(10*v)*Saturate(9*(1-v));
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
        if (surface == SketchSurface.Helix)
        {
            float band = Sin(PI*(u+v*2.18f));
            return Saturate(v*10)*Saturate((1-v)*10)*
                (Bell(band*18)+.55f*Bell(band*5)+.52f*Bell((Abs(band)-.18f)*38));
        }
        if (surface == SketchSurface.Flame)
        {
            float h = 1-v;
            float f = Cloud(4*x+2*h, 3*h);
            float tongue = x + .36f*Sin(8*h+3*f)*h + .55f*(f-.5f);
            float w = Abs(tongue) / (.06f + .88f*Pow(v, .8f));
            float lick = Saturate(2.8f*f + .4f - h - w);
            return lick * Saturate(v*7) * Saturate(h*9) * Saturate(6*(1-Abs(x))) *
                (.45f + .48f*Bell((w-.45f)*6) + .3f*Bell(w*4));
        }
        if (r >= .99f) return 0;
        if (surface == SketchSurface.Stud) return Saturate((.84f - r)*11);
        float edge = Saturate((.99f - r)*6);
        if (surface == SketchSurface.Spark)
            return edge * (.8f*Bell(r*4) + .3f*Bell(r*1.8f));
        if (surface == SketchSurface.Starburst)
            return edge * (.75f*Bell(y*54)*Exp(-3*Abs(x)) + .44f*Bell(x*46)*Exp(-7*Abs(y))
                + .83f*Bell(r*6) + .18f*Bell(r*2.5f));
        float angle = Atan2(y, x);
        if (surface == SketchSurface.Accretion)
        {
            // Stretched knots on eccentric spirals. Leave a clean hole in the
            // middle so the light can pass in front of a genuinely dark body.
            float a=angle-5*r;
            float knot=Cloud(3*Cos(a)+18*r,3*Sin(a)+17*r);
            float curving=r+.036f*Sin(3*a)+.031f*(knot-.5f);
            float streaks=Pow(.5f+.5f*Cos(117*curving+3*angle),5);
            return edge*Saturate((r-.29f)*32)*(.3f+knot)*(
                .76f*Bell((curving-.43f)*15)+.88f*Bell((curving-.61f)*84)+
                .47f*Bell((curving-.83f)*115)+streaks*Bell((r-.59f)*3));
        }
        if (surface == SketchSurface.Sundial)
        {
            float tooth = Abs(Sin(12*angle));
            float blade = Saturate((.93f-r-.51f*tooth)*50)*Saturate((r-.735f)*90);
            return blade + Bell((r-.712f)*107) + .64f*Bell((r-.664f)*142)
                + .42f*Bell((r-.69f)*14) + .7f*Bell((r-.624f)*73)*Pow(Abs(Cos(48*angle)),8);
        }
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
