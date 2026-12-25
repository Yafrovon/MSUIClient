using System.Numerics;

namespace MSUIClient.Formats;

/// <summary>One shot of an in-world cinematic: a camera model planted in the world, with its
/// narration (a SoundEntries id, 0 for none).</summary>
public readonly record struct CinematicShot(
    uint CameraId, string ModelPath, uint SoundId, Vector3 Origin, float Facing);

/// <summary>
/// CinematicSequences.dbc and CinematicCamera.dbc: the sequence id the server names, and the shots it
/// is made of. A sequence row is id, sound, then up to eight camera ids (the first 0 ends the list). A
/// camera row is id, model, sound, origin x/y/z and facing in radians. The model column says .mdx, the
/// archives hold .m2.
/// </summary>
public sealed class CinematicCatalog
{
    public const string SequencesPath = @"DBFilesClient\CinematicSequences.dbc";
    public const string CamerasPath = @"DBFilesClient\CinematicCamera.dbc";
    private readonly Dictionary<uint, CinematicShot[]> _sequences = [];

    public int Count => _sequences.Count;
    public IEnumerable<uint> Ids => _sequences.Keys;

    /// <summary>The shots of a sequence in playing order; empty for an id with nothing to play.</summary>
    public IReadOnlyList<CinematicShot> Shots(uint sequenceId) =>
        _sequences.TryGetValue(sequenceId, out CinematicShot[]? shots) ? shots : [];

    public static CinematicCatalog? Load(MpqMount mpq) =>
        mpq.ReadFile(SequencesPath) is { } sequences && mpq.ReadFile(CamerasPath) is { } cameras
            ? Parse(sequences, cameras) : null;

    public static CinematicCatalog? Parse(byte[] sequences, byte[] cameras)
    {
        DbcFile? sequenceTable = DbcFile.Parse(sequences), cameraTable = DbcFile.Parse(cameras);
        if (sequenceTable is null || sequenceTable.FieldCount < 10 ||
            cameraTable is null || cameraTable.FieldCount < 7) return null;

        var byId = new Dictionary<uint, CinematicShot>();
        for (int row = 0; row < cameraTable.RecordCount; row++)
        {
            uint id = cameraTable.GetUInt(row, 0);
            string model = cameraTable.GetString(row, 1);
            if (id == 0 || model.Length == 0) continue;
            byId[id] = new CinematicShot(id, Path.ChangeExtension(model, ".m2"), cameraTable.GetUInt(row, 2),
                new Vector3(cameraTable.GetFloat(row, 3), cameraTable.GetFloat(row, 4),
                    cameraTable.GetFloat(row, 5)),
                cameraTable.GetFloat(row, 6));
        }

        var result = new CinematicCatalog();
        for (int row = 0; row < sequenceTable.RecordCount; row++)
        {
            var shots = new List<CinematicShot>();
            for (int slot = 0; slot < 8; slot++)
            {
                uint camera = sequenceTable.GetUInt(row, 2 + slot);
                if (camera == 0) break;
                if (byId.TryGetValue(camera, out CinematicShot shot)) shots.Add(shot);
            }
            if (shots.Count > 0) result._sequences[sequenceTable.GetUInt(row, 0)] = [.. shots];
        }
        return result;
    }
}
