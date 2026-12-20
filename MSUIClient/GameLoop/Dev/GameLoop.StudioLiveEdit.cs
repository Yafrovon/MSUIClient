using System.Text.Json;
using System.Text.Json.Nodes;
using MSUIClient.Creator;
using MSUIClient.Creator.Sketch;

namespace MSUIClient;

// Opt-in, local and offline only. An edit restarts the cast, never the client.
// No networking or model service. The UI thread owns both Sketch compilation and playback.
public sealed partial class GameLoop
{
    private int _liveRevision;
    private string? _liveStarter, _liveBaseline;
    private double _livePictureAt = double.MaxValue;
    private int _liveFrames;
    private double _liveInterval;
    private static readonly string LiveFolder = Path.Combine(CreatorSessionDir, "live");

    private static void LiveWrite(string file, JsonNode payload)
    {
        string path = Path.Combine(LiveFolder, file);
        File.WriteAllText(path + ".tmp", payload.ToJsonString());
        File.Move(path + ".tmp", path, true);
    }

    private void ApplyLiveRevision(JsonObject draft)
    {
        var next = new StudioLiveDraft(draft);
        bool changing = next.Starter != _liveStarter;
        if (!BuildStudio(next.Plan, changing ? next.Starter : null, next))
            throw new InvalidDataException(_studioMessage);
        if (changing)
        {
            _studioPage = 1;
            _studioPart = _studioOffset = 0;
            FrameStudioReel(0);
        }
        var doc = _creatorSpell!;
        _liveStarter = next.Starter;
        _liveBaseline = CaptureCreatorDesign(doc).ToJsonString();
        _livePictureAt = double.MaxValue;
        int revision = ++_liveRevision;
        var sketches = new JsonObject();
        foreach (var sketch in doc.Sketches.Values)
            if (sketch.Pieces.Count > 0) sketches[sketch.Stage] = SketchJson.ToJson(sketch);
        var state = new JsonObject
        {
            ["pid"] = Environment.ProcessId, ["revision"] = revision, ["draft"] = draft.DeepClone(),
            ["plan"] = JsonSerializer.SerializeToNode(next.Plan, CreatorJson.Options),
            ["cannon"] = next.Plan.RapidFire ? JsonSerializer.SerializeToNode(next.Plan.Gun, CreatorJson.Options) : null
        };
        LiveWrite($"draft-{revision}.json", draft);
        LiveWrite("sketches.json", sketches);
        LiveWrite("state.json", state);
        Console.WriteLine($"[studio-edit] playing #{revision} {_liveStarter} pid={Environment.ProcessId}");
    }

    private void UpdateStudioLiveEdit()
    {
        if (_studioStep == 0)
        {
            if (_config.Server.Enabled || !_studioReel || File.Exists(CreatorSessionPath) || Directory.Exists(LiveFolder))
                throw new InvalidOperationException("Use a fresh offline edit folder.");
            Directory.CreateDirectory(LiveFolder);
            OpenSpellStudio();
            _uiHidden = true;
            ApplyLiveRevision(new JsonObject { ["starter"] = StudioTomes.Single() });
            _studioStep++;
            return;
        }

        if (NowSeconds() >= _livePictureAt)
        {
            _livePictureAt = --_liveFrames > 0 ? NowSeconds() + _liveInterval : double.MaxValue;
            ArmGameplayDumpNamed($"studio-reel-live-{_liveRevision}");
        }
        _studioAt = Math.Min(NowSeconds() + .10, _livePictureAt);
        string request = Path.Combine(LiveFolder, "request.json");
        if (!File.Exists(request)) return;

        string? token = null;
        string? error = null;
        try
        {
            if (new FileInfo(request).Length > 65536) throw new InvalidDataException("Edit exceeds 64 KiB.");
            var call = JsonNode.Parse(File.ReadAllText(request))!.AsObject();
            token = call["token"]!.GetValue<string>();
            if (call["revision"]!.GetValue<int>() != _liveRevision)
                throw new InvalidDataException("Stale revision. Read the current draft first.");
            if (!_studioOpen || _creatorSpell is not { Studio: not null } doc ||
                _sketchRebuildPending || CaptureCreatorDesign(doc).ToJsonString() != _liveBaseline)
                throw new InvalidOperationException("Studio changed locally. Restore the last preview before sending edits.");
            switch (call["action"]!.GetValue<string>())
            {
                case "apply":
                    ApplyLiveRevision(call["draft"]!.AsObject());
                    break;
                case "view":
                    var view = call["view"]!.AsArray().Select(v => v!.GetValue<float>()).ToArray();
                    if (view is not [>= -7 and <= 7, >= -1.5f and <= 1.5f, >= 1 and <= 60] ||
                        _window?.Camera is not { } camera) throw new InvalidDataException("Invalid camera.");
                    (camera.OrbitYaw, camera.Pitch, camera.Distance) = (view[0], view[1], view[2]);
                    break;
                case "picture":
                    float delay = call["seconds"]!.GetValue<float>();
                    int count = call["count"]?.GetValue<int>() ?? 1;
                    double interval = call["interval"]?.GetValue<double>() ?? .1;
                    if (!(delay >= 0 && delay <= 20) || count is < 1 or > 48 || !(interval >= .03 && interval <= 2))
                        throw new InvalidDataException("Invalid picture timing or count.");
                    _liveFrames = count;
                    _liveInterval = interval;
                    _livePictureAt = NowSeconds() + delay;
                    _studioAt = Math.Min(_studioAt, _livePictureAt);
                    break;
                case "export":
                    var entry = BuildCreatorSpellEntry(doc, _liveStarter!) ?? throw new InvalidDataException(_creatorExportStatus);
                    LiveWrite($"entry-{_liveRevision}.json", entry);
                    break;
                default: throw new InvalidDataException("Unknown Studio action.");
            }
        }
        catch (Exception ex)
        {
            error = ex.Message;
            Console.WriteLine($"[studio-edit] rejected: {error}");
        }

        try
        {
            LiveWrite("reply.json", new JsonObject { ["token"] = token, ["revision"] = _liveRevision, ["error"] = error });
            File.Move(request, Path.Combine(LiveFolder, "previous.json"), true);
        }
        catch (IOException ex)
        {
            Console.WriteLine($"[studio-edit] file busy: {ex.Message}");
        }
    }
}
