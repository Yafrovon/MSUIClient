using SkiaSharp;
using System.Numerics;
using static System.MathF;

namespace MSUIClient.Creator.Sketch;

// Greyscale masks stay editable through the normal colour, blend and UV tracks. These are
// baked into local BLPs so the same materials work in the world without a special shader.
public enum SketchSurface
{
    Plain, Plasma, Corona, Veil, Edge, Wake, Starburst, Fracture, Wave, Smoke, Spark, Runestone, ThunderSigil,
    Feather, Leaf, Cleaver, Iris, Flame, Sundial, Helix, Slipstream, Silk, Flute, Accretion, Bronze,
    // Set-piece materials (appended): opaque shading for the sculpted signatures.
    Stud, Ivory, Mint, Masonry, Bark, Carving, Plank, Folio, Pawprint, Web,
    Pressure, Photosphere, Granulation, Prominence, PlasmaCrawl, PlasmaStream,
    Crust, Sunspots, SunspotsA, SunspotsB, SunspotsC, HonedSteel, AirSheath, AirCurl, Machined,
    // Painted prop materials (appended): a lit side, a shaded side and a hue that shifts between them.
    Forged, Bone,
    // Card Master (appended): printed cards with their own colours, cut out with round corners,
    // and a striped gaming chip. Tint the cards white.
    CardBackRed, CardBackViolet, CardBackGreen, CardSpade, CardDiamond, CardCourt, CardTrump, CardJoker, Chip,
    // What a conjured card is made of (appended): a torn scrap with a burning edge, and a glow in the shape of a card.
    CardShred, CardAura
}

public static class StudioSurfaces
{
    internal static bool IsSpot(SketchSurface surface) =>
        surface is SketchSurface.Sunspots or SketchSurface.SunspotsA or SketchSurface.SunspotsB or SketchSurface.SunspotsC;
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

    // Both studies use the same irregularly spaced groups. Evaluate in each
    // group's tangent plane to avoid stretched marks at the poles or UV seam.
    private readonly record struct Patch(Vector3 Axis,Vector3 Right,Vector3 Up,float Radius,int Id);
    private static readonly Patch[] Patches = Enumerable.Range(0,19).Select(i =>
    {
        float z = (i+.5f)*2/19-1, h = Sqrt(1-z*z), a = 2.4f*i+.48f*Hash(i,4);
        var axis = new Vector3(h*Cos(a),h*Sin(a),z);
        var east = new Vector3(-Sin(a),Cos(a),0);
        float angle = Tau*Hash(i,17);
        Vector3 right = east*Cos(angle)+Vector3.Cross(axis,east)*Sin(angle);
        return new Patch(axis,right,Vector3.Cross(axis,right),.12f+.17f*Hash(i,7),i);
    }).ToArray();

    // At a grazing angle the near lip hides part of each cooler depression.
    // This is a displacement of the actual sphere, independent of the camera.
    internal static float SpotDepth(Vector3 direction)
    {
        float depth=0;
        foreach (var patch in Patches)
        {
            float d=2*(1-Vector3.Dot(direction,patch.Axis))/(patch.Radius*patch.Radius);
            if (d>=1.9f) continue;
            depth=Max(depth,.42f*patch.Radius*Smooth(Saturate(1-d/1.9f)));
        }
        return depth;
    }

    private static SKColor SolarMarks(float u,float v,SketchSurface surface)
    {
        bool rock = surface==SketchSurface.Crust;
        int group = (int)surface-(int)SketchSurface.SunspotsA;
        float a = Tau*u, b = PI*v;
        Vector3 dir = new(Sin(b)*Cos(a),Sin(b)*Sin(a),Cos(b));
        float best=0, value=0;
        foreach (var patch in Patches)
        {
            // Same locations on every pass. Only the group's opacity clock changes.
            if (group>=0 && patch.Id%3!=group) continue;
            if (Vector3.Dot(dir,patch.Axis)<.77f) continue;
            float x=Vector3.Dot(dir,patch.Right)/patch.Radius;
            float y=Vector3.Dot(dir,patch.Up)/patch.Radius;
            if (Abs(x)>2.05f || Abs(y)>1.5f) continue;
            float grain=Cloud(6*x+patch.Id,6*y)-.5f;
            float opacity,tint;
            if (rock)
            {
                // Cool islands form along a turbulent front. Gaps follow the
                // boundaries of differently sized cells inside each island.
                int id = patch.Id*53;
                float turbulence = Cloud(1.6f*x+id,2.1f*y)-.5f;
                float warp = grain*.22f+turbulence*.54f;
                float px = 1.65f*x+id+warp, py = 2.45f*y-warp;
                float first=10,second=10,facet=0;
                int ix=(int)Floor(px),iy=(int)Floor(py);
                for(int cx=ix-1;cx<=ix+1;cx++)
                for(int cy=iy-1;cy<=iy+1;cy++)
                {
                    float dx=px-cx-Hash(cx,cy),dy=py-cy-Hash(cx,cy+47);
                    float dist=dx*dx+dy*dy;
                    if(dist<first) { second=first; first=dist; facet=Hash(cx+71,cy); }
                    else second=Min(dist,second);
                }
                float gap=Sqrt(second)-Sqrt(first);
                float coast=1-Sqrt(.53f*x*x+1.36f*y*y)+1.4f*turbulence+.61f*grain;
                float cooled=Smooth(Saturate((coast+.32f*(facet-.5f))*3.4f));
                float edge=Smooth(Saturate((gap-.015f)*9));
                opacity=cooled*(.31f+.69f*edge)*(.56f+.37f*facet);
                tint=.76f-.48f*facet+.35f*grain+.4f*(1-edge)+.24f*(1-cooled);
            }
            else
            {
                // Turbulent penumbra with a shaded wall on one side and
                // bright, radial tongues of surrounding plasma on the other.
                float phase=Tau*Hash(patch.Id,53);
                float px=x+.22f*Sin(3*y+phase)+.28f*grain;
                float py=y*(1.15f+.26f*Sin(phase))+.13f*Cos(5*x-phase);
                float depth=Sqrt(px*px+py*py);
                float angle=Atan2(py,px)+.58f*depth;
                float tongues=Pow(.5f+.5f*Cos(17*angle+1.6f*Sin(5*angle+phase)+3*grain),4);
                float d=depth+.14f*Sin(3*angle+phase)*depth+.33f*grain+.23f*tongues;
                float wall=Saturate(.5f-.42f*px+.38f*py);
                float shade=Smooth(Saturate((1.34f-d)*.84f));
                opacity=shade*(.72f+.28f*wall+.19f*grain)*(.82f+.18f*Hash(patch.Id,28));
                tint=.23f+.58f*(1-shade)+.38f*(1-wall)+.3f*grain;
            }
            if (opacity>best) { best=opacity; value=tint; }
        }
        byte intensity=(byte)Round(255*Saturate(value));
        return new SKColor(intensity,intensity,intensity,(byte)Round(255*Saturate(best)));
    }

    public static SKBitmap Render(SketchSurface surface)
    {
        int n = surface is SketchSurface.Fracture or SketchSurface.Wave or SketchSurface.Accretion or SketchSurface.Pressure
                or SketchSurface.Photosphere or SketchSurface.Granulation or SketchSurface.PlasmaCrawl or SketchSurface.PlasmaStream
                or SketchSurface.Crust || IsSpot(surface) ? 512 :
                surface == SketchSurface.Spark ? 128 : 256;
        var bitmap = new SKBitmap(new SKImageInfo(n, n, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        var pixels = new SKColor[n * n];
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float u = (i + .5f) / n, v = (j + .5f) / n;
                if (surface == SketchSurface.Crust || IsSpot(surface))
                {
                    pixels[j*n+i] = SolarMarks(u,v,surface);
                    continue;
                }
                float x = 2*u - 1, y = 1 - 2*v;
                if (IsCard(surface))
                {
                    pixels[j*n+i] = CardArt(surface, x/.6f, y/.6f);
                    continue;
                }
                if (surface == SketchSurface.CardShred)
                {
                    // A scrap torn from a card: a ragged outline, a little print, and an edge that is burning up.
                    float turn = Atan2(y, x), reach = Sqrt(x*x + y*y);
                    float outline = .56f + .17f*Sin(3*turn + 1) + .1f*Sin(5*turn + 2.3f) + .12f*(Cloud(3*x + 9, 3*y) - .5f);
                    float within = outline - reach;
                    float ember = Saturate(1 - within*7);
                    var paper = new Vector3(1, .97f, .89f) * (.9f + .14f*Cloud(8*x, 8*y));
                    paper = Vector3.Lerp(paper, new Vector3(.14f, .12f, .18f), Saturate((.07f - Abs(y + .5f*x - .08f))*30) * Saturate(within*8));
                    var hot = Vector3.Lerp(paper, new Vector3(1, .96f, .8f), ember);
                    byte Channel(float c) => (byte)Round(255 * Saturate(c));
                    pixels[j*n+i] = new SKColor(Channel(hot.X), Channel(hot.Y), Channel(hot.Z),
                        Channel(Saturate(within*26) * (.62f + .38f*ember)));
                    continue;
                }
                float r = Sqrt(x*x + y*y);
                float opacity = Mask(surface, u, v, x, y, r);
                // Materials on solid shells carry their shading in RGB.
                byte a = (byte)Round(255 * Saturate(opacity));
                // A plank or a page is a cut-out: shading and outline together.
                pixels[j*n + i] = surface is SketchSurface.Plank or SketchSurface.Folio
                    ? new SKColor(a, a, a, (byte)Round(255 * Saturate(surface == SketchSurface.Folio
                        ? (.6f - Max(Abs(x), Abs(y)))*40
                        : (.78f*Pow(Saturate(1 - Pow(Abs(y), 2.2f)), .6f) - Abs(x))*22)))
                    : Painted(surface) ? Paint(surface, Saturate(opacity), u, v)
                    : Opaque(surface) ? new SKColor(a, a, a, 255) : new SKColor(255, 255, 255, a);
            }
        bitmap.Pixels = pixels;
        return bitmap;
    }

    // These carry their shading in RGB on an opaque texture. The rest are alpha masks.
    public static bool Opaque(SketchSurface surface) => surface is SketchSurface.Plasma or SketchSurface.Runestone
        or SketchSurface.Bronze or SketchSurface.HonedSteel or SketchSurface.Machined or (>= SketchSurface.Ivory and <= SketchSurface.Folio)
        or SketchSurface.Forged or SketchSurface.Bone or SketchSurface.Chip || IsCard(surface);

    internal static bool IsCard(SketchSurface surface) => surface is >= SketchSurface.CardBackRed and <= SketchSurface.CardJoker;

    // A printed card in the middle of the quad, like a page. Units: the card spans -1..1 both
    // ways in texture space and is drawn five wide by seven tall, so cx is the true horizontal.
    private static SKColor CardArt(SketchSurface surface, float px, float py)
    {
        float cx = px*5/7;
        // Rounded corners, in true proportions.
        float qx = Max(Abs(cx) - (5/7f - .13f), 0), qy = Max(Abs(py) - (1 - .13f), 0);
        float edge = .13f - Sqrt(qx*qx + qy*qy);
        byte alpha = (byte)Round(255 * Saturate(edge*46));
        var ivory = new Vector3(1, .97f, .89f);
        var gold = new Vector3(1, .78f, .3f);
        var ink = new Vector3(.1f, .09f, .13f);
        var red = new Vector3(.8f, .07f, .1f);
        float inset = Min(5/7f - Abs(cx), 1 - Abs(py));
        float r = Sqrt(cx*cx + py*py), angle = Atan2(py, cx);
        float grain = Cloud(9*cx, 9*py);
        Vector3 c;
        static float Step(float v) => Math.Clamp(v*60, 0, 1);
        // Suits. A spade is a point, two lobes and a stem. A diamond is a lozenge.
        static float Spade(float x, float y, float s)
        {
            x /= s; y /= s;
            float point = Min(y + .12f, (.5f - y)*.66f - Abs(x));
            float lobes = .2f - Sqrt((Abs(x) - .17f)*(Abs(x) - .17f) + (y + .1f)*(y + .1f));
            float stem = Min(-.12f - y + .02f, Min(y + .5f, .05f + (-.14f - y)*.3f - Abs(x)));
            return Max(Max(point, lobes), stem)*s;
        }
        static float Lozenge(float x, float y, float s) => (1 - Abs(x)/(.3f*s) - Abs(y)/(.43f*s))*.2f*s;
        if (surface is SketchSurface.CardBackRed or SketchSurface.CardBackViolet or SketchSurface.CardBackGreen)
        {
            var hue = surface == SketchSurface.CardBackRed ? new Vector3(.74f, .07f, .13f)
                : surface == SketchSurface.CardBackViolet ? new Vector3(.3f, .13f, .64f) : new Vector3(.06f, .43f, .25f);
            // A lattice of small lozenges, a gilt rule and a medallion with eight rays.
            float a = cx*6 + py*6, b = cx*6 - py*6;
            float lattice = Bell(Min(Abs(a - Round(a)), Abs(b - Round(b)))*11);
            float cell = (Floor(a) + Floor(b)) % 2 == 0 ? .82f : 1.08f;
            c = hue * cell * (.82f + .3f*grain) + .34f*lattice*Vector3.Lerp(hue, Vector3.One, .5f);
            float medal = Saturate((.36f - r)*30);
            float rays = Pow(.5f + .5f*Cos(8*angle), 3);
            c = Vector3.Lerp(c, hue*.42f, medal);
            c = Vector3.Lerp(c, gold, medal * Saturate(Bell((r - .3f)*26) + .9f*rays*Saturate((.26f - r)*14) + Bell(r*16)));
            c = Vector3.Lerp(c, gold, Bell((inset - .17f)*60));
            c = Vector3.Lerp(c, ivory, Step(.11f - inset));
        }
        else if (surface == SketchSurface.CardTrump)
        {
            // A night field inside a double gilt frame, with a sixteen-pointed star.
            var night = Vector3.Lerp(new(.07f, .04f, .2f), new(.34f, .13f, .6f), Saturate(1 - r*1.1f));
            float rays = Pow(.5f + .5f*Cos(8*angle), 5) * Saturate((.62f - r)*5) + Pow(.5f + .5f*Cos(8*angle + PI), 9) * Saturate((.4f - r)*7);
            float speck = Saturate((Hash((int)Floor(cx*23 + 60), (int)Floor(py*23 + 60)) - .93f)*30);
            c = night + .5f*speck*ivory;
            c = Vector3.Lerp(c, gold, Saturate(rays + Saturate((.13f - r)*30)));
            c = Vector3.Lerp(c, ivory, Saturate((.07f - r)*40));
            c = Vector3.Lerp(c, gold, Saturate(Bell((inset - .1f)*55) + Bell((inset - .19f)*80)));
            c = Vector3.Lerp(c, gold*.8f, Step(.045f - inset));
            float cartouche = Min(.17f - Abs(cx), .06f - Abs(Abs(py) - .78f));
            c = Vector3.Lerp(c, gold, Step(cartouche));
        }
        else
        {
            c = ivory * (.93f + .1f*grain);
            if (surface == SketchSurface.CardCourt)
            {
                // Two mirrored half figures: a gilt crown over a red and blue robe.
                float sy = py < 0 ? -py : py, sx = py < 0 ? -cx : cx;
                var blue = new Vector3(.13f, .22f, .62f);
                float panel = Min(.54f - Abs(cx), .8f - Abs(py));
                float robe = Min(panel, sy - .04f);
                var cloth = (Floor((sx + sy)*7) % 2 == 0) ? red : blue;
                c = Vector3.Lerp(c, cloth, Step(robe));
                float crown = Min(sy - .5f, .78f - sy - .34f*Abs(Abs(sx*4.2f) % 1 - .5f)) ;
                crown = Min(crown, .36f - Abs(sx));
                c = Vector3.Lerp(c, gold, Step(crown));
                float face = .15f - Sqrt(sx*sx + (sy - .36f)*(sy - .36f));
                c = Vector3.Lerp(c, ivory*.97f, Step(face));
                c = Vector3.Lerp(c, ink, Step(Min(panel, .012f - Abs(py))));
                c = Vector3.Lerp(c, ink, Bell((panel - .0f)*70)*Step(panel + .02f));
            }
            else if (surface == SketchSurface.CardJoker)
            {
                // Harlequin lozenges and a gilt star.
                float a = cx*3.2f + py*2.3f, b = cx*3.2f - py*2.3f;
                var motley = (Floor(a) + Floor(b)) % 2 == 0 ? red : new Vector3(.06f, .5f, .28f);
                float field = Min(.56f - Abs(cx), .84f - Abs(py));
                c = Vector3.Lerp(c, motley, Step(field));
                c = Vector3.Lerp(c, ink, Step(field) * Bell(Min(Abs(a - Round(a)), Abs(b - Round(b)))*16));
                float star = .12f + .2f*Pow(.5f + .5f*Cos(5*angle + PI/2), 2.4f) - r;
                c = Vector3.Lerp(c, gold, Step(star));
                c = Vector3.Lerp(c, ink, Bell(star*60)*Step(star + .03f));
            }
            else
            {
                bool spade = surface == SketchSurface.CardSpade;
                var pip = spade ? ink : red;
                float mark = spade ? Spade(cx, py, 1.05f) : Lozenge(cx, py, 1.05f);
                // One index pip in each of two opposite corners.
                foreach (int corner in (int[])[-1, 1])
                {
                    float ox = cx + corner*.5f, oy = py - corner*.74f;
                    mark = Max(mark, spade ? Spade(ox, corner > 0 ? oy : -oy, .3f) : Lozenge(ox, oy, .3f));
                }
                c = Vector3.Lerp(c, pip, Step(mark));
            }
            c = Vector3.Lerp(c, ink*2.2f, .55f*Bell((inset - .07f)*90));
        }
        // A conjured card: the stock is ghostly, and whatever is printed or gilded on it is solid.
        // Measure how far the pixel has moved from its plain stock and let that carry the opacity.
        bool printed = surface is SketchSurface.CardSpade or SketchSurface.CardDiamond or SketchSurface.CardCourt or SketchSurface.CardJoker;
        var stock = printed ? ivory
            : surface == SketchSurface.CardTrump ? new Vector3(.2f, .09f, .4f)
            : surface == SketchSurface.CardBackRed ? new Vector3(.74f, .07f, .13f)
            : surface == SketchSurface.CardBackViolet ? new Vector3(.3f, .13f, .64f) : new Vector3(.06f, .43f, .25f);
        float inked = Saturate((c - stock).Length() * (printed ? 2.4f : 1.9f) - .12f);
        float border = Saturate((.12f - inset) * 14);
        float body = printed ? .56f : .7f;
        float solid = body + (1 - body) * Max(inked, border);
        // A bright gilt rim all round, so the edge of a see-through card still reads.
        c = Vector3.Lerp(c, Vector3.Lerp(gold, Vector3.One, .35f), Saturate((.05f - inset) * 30));
        byte Byte(float v) => (byte)Round(255 * Saturate(v));
        return new SKColor(Byte(c.X), Byte(c.Y), Byte(c.Z), (byte)Round(alpha * solid));
    }

    // A grey ramp times one tint gives a prop a single hue from shadow to highlight.
    // These carry a second hue in the texture: the tint still chooses the material's colour.
    private static bool Painted(SketchSurface surface) => surface is SketchSurface.Forged or SketchSurface.Bone;

    private static SKColor Paint(SketchSurface surface, float value, float u, float v)
    {
        float a = Tau*u;
        Vector3 rgb;
        if (surface == SketchSurface.Forged)
        {
            // Cold in the hollows, with warm scale where the iron has rusted.
            float rust = Smooth(Saturate((Cloud(2.6f*Cos(a) + 6*v, 2.6f*Sin(a) - 3*v) - .5f)*5));
            var cold = Vector3.Lerp(new(.8f,.92f,1.12f), Vector3.One, Smooth(Saturate(value*1.6f)));
            rgb = value * Vector3.Lerp(cold, new(1.34f,.86f,.58f), .62f*rust*(1 - Saturate(value*1.25f - .35f)));
        }
        else
        {
            // Old bone: amber in the pores and the shaded side, chalk white on the ridge.
            float warm = 1 - Smooth(Saturate(value*1.45f - .2f));
            rgb = value * Vector3.Lerp(Vector3.One, new(1.12f,.84f,.56f), .78f*warm);
        }
        byte Byte(float c) => (byte)Round(255 * Saturate(c));
        return new SKColor(Byte(rgb.X), Byte(rgb.Y), Byte(rgb.Z), 255);
    }

    private static float Mask(SketchSurface surface, float u, float v, float x, float y, float r)
    {
        if (surface == SketchSurface.CardAura)
        {
            // The light a conjured card stands in: brightest on its outline, falling off both ways.
            // Same quad as the card, so the card sits in the middle six tenths.
            float cardX = x/.6f*5/7, cardY = y/.6f;
            float outX = Max(Abs(cardX) - (5/7f - .13f), 0), outY = Max(Abs(cardY) - (1 - .13f), 0);
            float inside = Min(5/7f - Abs(cardX), 1 - Abs(cardY));
            float beyond = Sqrt(outX*outX + outY*outY) - .13f;
            float fade = Saturate((.98f - Max(Abs(x), Abs(y)))*8);
            return fade * (beyond > 0 ? .9f*Exp(-beyond*5.5f) : .9f*Exp(-inside*9) + .1f);
        }
        if (surface == SketchSurface.Chip)
        {
            // A gaming chip on a cylinder. The caps carry an inlay ring and eight edge
            // inserts. The side samples the rows beyond the rim and repeats the inserts.
            float insert = Pow(.5f + .5f*Cos(8*Atan2(y, x)), 5) > .32f ? 1 : 0;
            if (r > 1) return (Pow(.5f + .5f*Cos(8*Tau*u), 5) > .32f ? 1 : .42f) * (.86f + .14f*Sin(PI*v));
            float ring = Bell((r - .58f)*26);
            float rim = Saturate((r - .74f)*30);
            return .44f + .5f*ring + rim*(insert > 0 ? .5f : -.04f) + .22f*Bell(r*5) + .06f*Cloud(7*x, 7*y);
        }
        if (surface == SketchSurface.Forged)
        {
            // Hammered iron around a bar: one lit flank, a hard specular line,
            // dimples from the hammer and bright wear on the two ends.
            float a = Tau*u;
            float lit = .5f + .5f*Cos(a - 1.1f);
            float dimple = Cloud(3.4f*Cos(a) + 17*v, 3.4f*Sin(a) + 5*v);
            float scale = Smooth(Saturate((Cloud(2.6f*Cos(a) + 6*v, 2.6f*Sin(a) - 3*v) - .5f)*5));
            float end = Min(v, 1 - v);
            return .13f + .33f*Pow(lit, 1.4f) + .46f*Pow(lit, 18) + .16f*(dimple - .5f)
                + .12f*scale*(1 - lit) + .3f*Bell((end - .035f)*38) + .1f*Bell((Cos(a + .9f) - .2f)*7);
        }
        if (surface == SketchSurface.Bone)
        {
            // Fine grain along the length, a lit ridge down one side and a soft
            // bounce on the far edge of the shade. The ends stay clean: a rib is
            // several segments end to end and must not show its joints.
            float a = Tau*u;
            float lit = .5f + .5f*Cos(a - .9f);
            float grain = Cloud(2.2f*Cos(a) + 2*v, 2.2f*Sin(a) + 26*v);
            return .4f + .44f*Pow(lit, 1.15f) + .2f*Pow(lit, 9) + .12f*(grain - .5f)
                + .1f*Bell((Cos(a + 2.2f) - .55f)*6);
        }
        if (surface == SketchSurface.Machined)
        {
            float shine=.5f+.5f*Cos(Tau*3*u+.08f*Sin(7*v));
            float lip=Min(v,1-v);
            float cut=Bell((lip-.09f)*120);
            return (.14f+.45f*shine+.39f*Pow(shine,14)+.13f*Noise(u*9,v*118))*(1-.83f*cut)
                + .47f*Bell((lip-.066f)*93)+.32f*Bell(lip*44);
        }
        if (surface == SketchSurface.AirCurl)
        {
            // A fine rolling lip, a softer second fold and broken vapour between them.
            // V wraps along the current. The mesh itself tapers the ends.
            float phase = Tau*v;
            float fold = x-.16f*Sin(phase)-.06f*Sin(3*phase+2*x);
            float wisp = .5f+.25f*Cos(15*x+phase)+.25f*Sin(31*x-2*phase);
            return (1-x*x)*(.76f*Bell(15*(fold-.21f))+.27f*Bell(21*(fold+.22f))
                + (.09f+.29f*wisp*wisp)*Bell(1.7f*fold));
        }
        if (surface == SketchSurface.AirSheath)
        {
            // Periodic along the flow. Narrow slip lines roll over the near
            // face and disappear behind the steel on their way to the tail.
            float a = Tau*u, b = Tau*v;
            float ripple = Sin(2*b+3*a)+.46f*Sin(5*b-4*a);
            float rim = Sin(a+.047f*ripple);
            float stream = Sin(5*a+.42f*Sin(b+2*a)+.27f*Cos(3*b-a));
            float haze = .5f+.25f*Sin(7*a+2*b)+.25f*Cos(11*a-3*b);
            return .038f + .17f*Bell(3*rim) + (.59f+.19f*Cos(3*b))*Bell(10*rim)
                + .23f*haze*Bell(6*stream) + .11f*haze*haze + .13f*Bell(6*Cos(a+.11f*ripple));
        }
        if (surface == SketchSurface.HonedSteel)
        {
            // The UV diamond follows the actual shoulders. Reserve silver for the bevel
            // and keep one plane in shade on either side of the knife.
            float span = Min(v / .78f, (1-v) / .22f);
            float bevel = span - Abs(x);
            float glint = Bell((v-.43f+.18f*x)*10);
            return (x < 0 ? .18f : .43f) + .11f*Cloud(56*x, 7*v) + .18f*glint
                + .19f*Bell(65*x) + .55f*Smooth(Saturate((.105f-bevel)*21));
        }
        if (surface is SketchSurface.PlasmaCrawl or SketchSurface.PlasmaStream)
        {
            // V advances down the strand. A repeating waveform moves the hot
            // spine across its width, with soft shoulders and a fainter fork.
            float t = Tau*v;
            float wave = .38f*Sin(3*t+.57f*Sin(5*t))+.17f*Sin(7*t+Cos(2*t))+.066f*Sin(17*t);
            float branch = wave+.23f*Sin(4*t)+.12f*Sin(11*t);
            float pulse = Smooth(Saturate(.38f+.48f*Sin(t)+.34f*Cos(3*t+.7f)+.21f*Sin(7*t)));
            float delta = x-wave;
            float filament = Bell(delta*(17-7*pulse))+.42f*Bell(delta*4.8f)+.13f*Bell(delta*2.7f);
            return Saturate((1-Abs(x))*6)*(.035f+.965f*pulse)*
                (filament+.48f*Bell((x-branch)*19)*(.5f+.5f*Cos(5*t)));
        }
        if (surface == SketchSurface.Prominence)
        {
            // Strands run along a bent tube. Avoid seams at either end of the UV wrap.
            float t = Tau*u, cross = Tau*v;
            float strands = .5f+.5f*Cos(5*cross+2*Sin(4*t)+Sin(7*cross+3*t));
            float surge = .5f+.5f*Sin(2*t+1.4f*Sin(3*t+cross));
            return (.05f+.95f*Pow(strands,4))*(.16f+.84f*surge);
        }
        if (surface is SketchSurface.Photosphere or SketchSurface.Granulation)
        {
            // Project onto the unit sphere before sampling, including at the seam.
            float a = Tau*u, b = PI*v;
            float sx = Sin(b)*Cos(a), sy = Sin(b)*Sin(a), sz = Cos(b);
            float p = sx+.61f*sz, q = sy-.41f*sz;
            float belt = Cloud(3*p,4*q);
            float boil = Cloud(9*p+3*belt,10*q-4*belt);
            float grains = Cloud(31*sx+17*sz+4*boil,34*sy-20*sz+5*boil);
            // Transparent troughs connect adjacent layers. A positive opacity floor
            // on even a single globe draws a hard circle at its silhouette.
            float density = .58f*belt+.32f*boil+.1f*grains;
            if (surface == SketchSurface.Photosphere)
                return Smooth(Saturate((density-.34f)*3.4f));
            float seam = boil+.13f*(grains-.5f)-.53f;
            return (.66f*Bell(28*seam)+.53f*Bell(9*seam))*Smooth(Saturate((belt-.32f)*3.3f));
        }
        if (surface == SketchSurface.Pressure)
        {
            // Sample on the unit sphere so longitude wraps and both poles converge.
            // The low bright lip marks the ground crossing. Broken currents on
            // the dome let the eye follow the near and far sides independently.
            float latitude = PI*v, longitude = Tau*u;
            float dx = Sin(latitude)*Cos(longitude), dy = Sin(latitude)*Sin(longitude), dz = Cos(latitude);
            float clouds = Cloud(3*dx+2*dz,3*dy-dz);
            float lip = dz-.12f*(clouds-.5f);
            float sweep = dz+.19f*dx-.2f*dy+.25f*(clouds-.5f);
            float arcs = Pow(.5f+.5f*Cos(19*sweep),18);
            float wisps = Cloud(9*dy+5*dz,8*dx-4*dz);
            return .045f+.18f*clouds + .64f*Bell(32*lip) + .25f*Bell(8*lip)
                + (.33f*Bell(6*sweep)+arcs)*Saturate(2.6f*(wisps-.38f));
        }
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
