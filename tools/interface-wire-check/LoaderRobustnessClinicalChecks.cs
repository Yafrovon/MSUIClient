using MSUIClient.Formats;

/// <summary>Edited game files whose sizes, padding or order differ from what Blizzard's tools wrote.</summary>
internal static class LoaderRobustnessClinicalChecks
{
    public static void Run()
    {
        Terrain();
        Pictures();
        Buildings();
        Archives();
    }

    private static void Terrain()
    {
        AdtTerrainReader.AdtResult plain = Parse(Tile(reversed: false, gap: 0, wrongSize: false, alphaTail: 0));
        AdtTerrainReader.AdtResult edited = Parse(Tile(reversed: true, gap: 12, wrongSize: true, alphaTail: 3000));
        foreach (AdtTerrainReader.AdtResult tile in (AdtTerrainReader.AdtResult[])[plain, edited])
        {
            Check(tile.Textures.SequenceEqual(["a.blp", "b.blp"]), "texture table");
            Check(tile.Chunks!.Length == 256 && tile.Chunks.All(c => c is not null), "256 terrain chunks");
            for (int i = 0; i < 256; i++)
            {
                AdtTerrainReader.McnkChunk chunk = tile.Chunks[i];
                Check(chunk.IndexX == i % 16 && chunk.IndexY == i / 16 && chunk.Heights?[0] == i, $"chunk {i}");
                Check(chunk.Layers.Length == 2 && chunk.Layers[1].AlphaMap is { Length: 4096 } map &&
                      map[0] == 0x55 && map[1] == 0xAA, $"blend map {i}");
            }
        }

        static AdtTerrainReader.AdtResult Parse(byte[] tile) =>
            AdtTerrainReader.Parse(tile) ?? throw new InvalidOperationException("loader: tile refused");
    }

    /// <summary>MVER, MHDR, MCIN, MTEX and 256 MCNK of two layers each, the second with a 4-bit map.</summary>
    private static byte[] Tile(bool reversed, int gap, bool wrongSize, int alphaTail)
    {
        var file = new MemoryStream();
        void Block(string magic, byte[] body, int? size = null)
        {
            file.Write(magic.Reverse().Select(c => (byte)c).ToArray());
            file.Write(BitConverter.GetBytes(size ?? body.Length));
            file.Write(body);
            if (magic is not ("MVER" or "MHDR")) file.Write(Enumerable.Repeat((byte)0xEE, gap).ToArray());
        }
        Block("MVER", BitConverter.GetBytes(18));
        int header = (int)file.Position + 8;
        Block("MHDR", new byte[64]);
        int index = (int)file.Position;
        Block("MCIN", new byte[4096]);
        int textures = (int)file.Position;
        Block("MTEX", "a.blp\0b.blp\0"u8.ToArray());
        var starts = new int[256];
        foreach (int i in reversed ? Enumerable.Range(0, 256).Reverse() : Enumerable.Range(0, 256))
        {
            byte[] chunk = new byte[128 + 8 + 145 * 4 + 8 + 32 + 8 + 2048 + alphaTail];
            void Int(int at, int value) => BitConverter.GetBytes(value).CopyTo(chunk, at);
            void Magic(int at, string name, int size)
            {
                for (int c = 0; c < 4; c++) chunk[at + c] = (byte)name[3 - c];
                Int(at + 4, size);
            }
            int heights = 128, layers = heights + 8 + 145 * 4, alpha = layers + 8 + 32;
            Int(0x04, i % 16); Int(0x08, i / 16); Int(0x0C, 2);
            Int(0x14, heights + 8); Int(0x1C, layers + 8); Int(0x24, alpha + 8); Int(0x28, 8 + 2048 + alphaTail);
            Magic(heights, "MCVT", 145 * 4);
            BitConverter.GetBytes((float)i).CopyTo(chunk, heights + 8);
            Magic(layers, "MCLY", 32);
            Int(layers + 8 + 16, 1); Int(layers + 8 + 20, 0x100);
            Magic(alpha, "MCAL", 2048 + alphaTail);
            for (int b = 0; b < 2048; b++) chunk[alpha + 8 + b] = 0xA5;
            starts[i] = (int)file.Position;
            Block("MCNK", chunk, wrongSize && i == 100 ? 40 : null);
        }
        byte[] tile = file.ToArray();
        BitConverter.GetBytes(index - header).CopyTo(tile, header + 4);
        BitConverter.GetBytes(textures - header).CopyTo(tile, header + 8);
        for (int i = 0; i < 256; i++) BitConverter.GetBytes(starts[i]).CopyTo(tile, index + 8 + i * 16);
        return tile;
    }

    private static void Pictures()
    {
        // 4x4, 8-bit palette with 8-bit alpha: 16 indices and 16 alphas, stored size saying 16.
        byte[] blp = new byte[148 + 1024 + 32];
        "BLP2"u8.CopyTo(blp);
        blp[4] = 1; blp[8] = 1; blp[9] = 8; blp[12] = 4; blp[16] = 4;
        BitConverter.GetBytes(148 + 1024).CopyTo(blp, 20);
        BitConverter.GetBytes(16).CopyTo(blp, 84);
        blp[148 + 4] = 10; blp[148 + 5] = 20; blp[148 + 6] = 30;
        for (int i = 0; i < 16; i++) { blp[1172 + i] = 1; blp[1188 + i] = (byte)(100 + i); }
        byte[] pixels = BlpDecoder.GetPixels(blp, 0, out int width, out int height);
        Check(width == 4 && height == 4 && pixels[0] == 10 && pixels[1] == 20 && pixels[2] == 30 &&
              pixels[3] == 100 && pixels[63] == 115, "a palettised level with a short stored size");
        pixels = BlpDecoder.GetPixels(blp[..^8], 0, out _, out _);
        Check(pixels[31] == 107 && pixels[63] == 0, "a palettised level cut off by the end of the file");
    }

    private static void Buildings()
    {
        var file = new MemoryStream();
        file.Write("REVM"u8); file.Write(BitConverter.GetBytes(4)); file.Write(BitConverter.GetBytes(17));
        file.Write("PGOM"u8); file.Write(BitConverter.GetBytes(68)); file.Write(new byte[68]);
        file.Write("TVOM"u8); file.Write(BitConverter.GetBytes(12));
        foreach (float value in (float[])[1, 2, 3]) file.Write(BitConverter.GetBytes(value));
        file.Write("IVOM"u8); file.Write(BitConverter.GetBytes(6)); file.Write(new byte[6]);
        Check(WmoReader.ParseGroup(file.ToArray())?.Vertices is [(1f, 2f, 3f)],
            "a building group whose stated size covers only its header");
    }

    private static void Archives()
    {
        string[] full = ["dbc.MPQ", "FONTS.mpq", "interface.MPQ", "misc.MPQ", "model.MPQ", "sound.MPQ", "terrain.MPQ",
            "texture.MPQ", "wmo.MPQ", "patch.MPQ"];
        MpqMount.RequireBaseArchives("Data", full);
        string message = "";
        try { MpqMount.RequireBaseArchives("Data", full.Where(n => n is not "wmo.MPQ" and not "model.MPQ")); }
        catch (InvalidDataException ex) { message = ex.Message; }
        Check(message.Contains("model.MPQ, wmo.MPQ", StringComparison.Ordinal), "missing archives are named");
    }

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException($"loader: {what}");
    }
}
