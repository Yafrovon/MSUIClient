namespace MSUIClient.Engine;

/// <summary>
/// Where Storybook's blades of grass and pebbles stand. Every grid cell holds one root, and of the
/// four cells inside a cell twice as wide exactly one passes its root on to it. Strokes keep about
/// the same size on screen, so their grid gets finer as the eye comes closer. Because the grids share
/// roots, the strokes already there stay put and new ones grow in between them: nothing swaps, slides
/// or leaves a line across the ground.
///
/// One table serves every grid. It repeats after <see cref="Size"/> cells.
/// Per cell: root x and y inside the cell (0..1), 1 when the wider grid keeps this root, unused.
/// </summary>
public static class StorybookRootsLaw
{
    public const int Size = 512;
    private const int Period = Size / 2;

    public static float[] Build()
    {
        var random = new Random(5875);
        var heir = new int[Period * Period];
        for (int i = 0; i < heir.Length; i++) heir[i] = random.Next(4);

        // A cell's root is its heir's root seen at half the scale. Following that rule from any
        // start halves the error each round, so this settles on the one table that obeys it.
        var root = new (double X, double Y)[heir.Length];
        Array.Fill(root, (.5, .5));
        for (int round = 0; round < 40; round++)
        {
            var next = new (double X, double Y)[root.Length];
            for (int y = 0; y < Period; y++)
                for (int x = 0; x < Period; x++)
                {
                    int h = heir[y * Period + x], hx = h & 1, hy = h >> 1;
                    var inner = root[(2 * y + hy) % Period * Period + (2 * x + hx) % Period];
                    next[y * Period + x] = ((hx + inner.X) / 2, (hy + inner.Y) / 2);
                }
            root = next;
        }

        var table = new float[Size * Size * 4];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                var (rx, ry) = root[y % Period * Period + x % Period];
                bool kept = heir[y / 2 * Period + x / 2] == ((x & 1) | (y & 1) << 1);
                int at = (y * Size + x) * 4;
                table[at] = (float)rx;
                table[at + 1] = (float)ry;
                table[at + 2] = kept ? 1f : 0f;
            }
        return table;
    }
}
