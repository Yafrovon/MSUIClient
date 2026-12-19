using System.Numerics;
using MSUIClient.Formats;

namespace MSUIClient.World.Units;

// A zero-duration trail lane carries the shell colour on the state kit.
// Other clients see a zero-length trail. No spell id, name or model is reserved.
public static class InfusionLaw
{
    public const double Lifetime = 20;
    private static readonly uint[] Colours = [0, 0x309bff, 0xff491b, 0x49ef65, 0x54f7ff, 0xffbf38, 0xb445ff, 0xff234a];

    // Distinct from the next-hit weapon aura. A contour never forces a draw
    // or consumes a charge. Original uses a pale blue steel finish.
    public static SpellVisualCharProc ArmourMarker(int palette) => new(8, [Colours[palette], 20.25f, 0, 0]);
    public static int? Armour(IReadOnlyList<SpellVisualCharProc> procs)
    {
        for (int i=0; i<procs.Count; i++)
            if (procs[i].Type == 8 && procs[i].Parameters is [var rgb, 20.25f, 0, 0])
                for (int p=0; p<Colours.Length; p++)
                    if (Colours[p]==rgb) return p;
        return null;
    }

    public static Vector3 ArmourTint(int palette) =>
        palette == 0 ? new(.43f,.69f,1f) : Tint(palette,0);

    public static SpellVisualCharProc Marker(int palette) => new(8, [Colours[palette], 20.125f, 0, 0]);
    public static int? Palette(IReadOnlyList<SpellVisualCharProc> procs)
    {
        for (int lane = 0; lane < procs.Count; lane++)
        {
            var proc = procs[lane];
            if (proc.Type == 8 && proc.Parameters is [var rgb, 20.125f, 0, 0])
                for (int i = 0; i <= 6; i++)
                    if (rgb == Colours[i]) return i;
        }
        return null;
    }

    public static Vector3 Tint(int palette, uint display)
    {
        uint packed = Colours[palette == 0 ? 1 + (int)(display % 6) : palette];
        return new Vector3(packed >> 16, (packed >> 8) & 255, packed & 255) / 255;
    }
}
