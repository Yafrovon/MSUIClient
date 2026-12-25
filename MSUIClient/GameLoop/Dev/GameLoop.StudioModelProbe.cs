using ImGuiNET;
using System.Text.Json.Nodes;
using MSUIClient.Creator.Sketch;
using MSUIClient.Engine.UI;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private string? _modelButton, _modelLastStatus;
    private bool _modelReplay;
    private StudioPhase _probeEdit;
    private double _probeEditDeadline;
    private JsonNode? _probeRequest;
    private int _probeEditIndex;
    private void QueuePhaseEdit(JsonNode request)
    {
        _probeRequest = request;
        _probeEdit = Enum.Parse<StudioPhase>(request["phase"]!.GetValue<string>());
        if (_probeEdit == StudioPhase.All || ++_probeEditIndex > 3) throw new Exception("Expected up to three phase edits.");
        _modelBrief = request["brief"]!.GetValue<string>();
        _modelButton = _probeEdit.ToString();
        _studioStep = 12;
    }
    private int _modelClickPhase, _modelWaitFrames;
    private void ObserveModelButton(string label, bool clicked)
    {
        if (_studioProbe is not ("model" or "login") || label != _modelButton) return;
        float top = ImGui.GetWindowPos().Y;
        if (!ImGui.IsItemVisible() || ImGui.GetItemRectMin().Y < top ||
            ImGui.GetItemRectMax().Y > top+ImGui.GetWindowHeight())
        {
            ImGui.SetScrollHereY(.5f);
            _modelClickPhase = 0;
            _liveGuiDown = false;
            return;
        }
        _liveGuiPointer = (ImGui.GetItemRectMin()+ImGui.GetItemRectMax())/2;
        if (clicked) { _modelButton = null; _modelClickPhase = 0; _liveGuiDown = false; }
        else if (_modelClickPhase == 0) _modelClickPhase = 1;
    }

    private bool WaitingForStudioButton()
    {
        if (_modelButton != null)
        {
            if (++_modelWaitFrames > 180) throw new Exception("Missing button " + _modelButton);
            if (_modelClickPhase > 0) _liveGuiDown = ++_modelClickPhase % 5 == 3;
            return true;
        }
        _modelWaitFrames = 0;
        return false;
    }

    private void UpdateStudioModelProbe(ref float dt)
    {
        if (WaitingForStudioButton()) return;
        if (_modelStatus != _modelLastStatus)
        {
            Console.WriteLine("[studio-probe] " + _modelStatus);
            _modelLastStatus = _modelStatus;
        }
        if (_modelStatus.StartsWith("Error:") || _modelStatus.Contains("timed out")) throw new Exception(_modelStatus);
        dt = 1/24f;
        // Yield the GPU while the isolated background QA client waits on local inference.
        if (_modelAnswer != null || _modelTest != null || _modelReview != null) Thread.Sleep(120);
        switch (_studioStep)
        {
            case 0:
                if (File.Exists(CreatorSessionPath)) throw new Exception("Use an isolated session.");
                OpenSpellStudio();
                _modelButton = "Model";
                break;
            case 1:
                if (!_modelOpen || _modelSetup) throw new Exception("Configure local-model.json first.");
                _modelBrief = File.ReadAllText("brief.txt");
                if (IsModelRecipe)
                {
                    _modelReplay = true;
                    _modelButton = "Preview recipe";
                    _studioStep = 19;
                    break;
                }
                _modelSetup = true;
                _modelButton = "Test connection";
                break;
            case 2:
                if (_modelStop != null) return;
                _modelButton = "Save settings";
                break;
            case 3:
                _modelButton = "Create spell";
                break;
            case 4:
                foreach (var (take,index) in _modelTakes.Select((t,i) => (t,i+1)))
                {
                    string prefix = $"take-{index}";
                    if (!File.Exists(prefix+".json")) File.WriteAllText(prefix+".json", take.Spell.Recipe());
                    if (take.Sheet != null && !File.Exists(prefix+".jpg")) File.WriteAllBytes(prefix+".jpg",take.Sheet);
                    if (take.Review.Length > 0 && !File.Exists(prefix+".txt")) File.WriteAllText(prefix+".txt",take.Review);
                }
                if (_modelStop != null) return;
                if (_modelReplay && _modelTakes.Count < 4 && File.Exists($"compare-{_modelTakes.Count+1}.json"))
                {
                    _modelBrief = File.ReadAllText($"compare-{_modelTakes.Count+1}.json");
                    _modelButton = "Preview recipe";
                    return;
                }
                if (Environment.GetEnvironmentVariable("MSUI_STUDIO_REFINE") == "1")
                {
                    if (_probeEdit == StudioPhase.All)
                    {
                        if (_modelTakes.Count != 1 || !_modelReplay && _modelTakes[0].Sheet == null)
                            throw new Exception("Need a first take with vision.");
                        if (_probeEditDeadline == 0)
                        {
                            Console.WriteLine("[studio-probe] Awaiting phase request");
                            _probeEditDeadline = NowSeconds()+300;
                        }
                        if (!File.Exists("refine.json"))
                        {
                            if (NowSeconds()>_probeEditDeadline) throw new Exception("No follow-up received.");
                            Thread.Sleep(150);
                            return;
                        }
                        QueuePhaseEdit(JsonNode.Parse(File.ReadAllText("refine.json"))!);
                        return;
                    }
                    if (_modelTakes.Count != _probeEditIndex+1 || _modelTakes[^1].Phase != _probeEdit) throw new Exception("Missing refinement.");
                    var first = _modelTakes[^2].Spell.Plan();
                    var second = _modelTakes[^1].Spell.Plan();
                    if (first.Sculpture!.Feed || second.Sculpture!.Feed) throw new Exception("Unexpected hand streams.");
                    foreach (var phase in new[] {StudioPhase.Charge, StudioPhase.Flight, StudioPhase.Impact})
                    {
                        string RenderPlan(StudioPlan p) => SketchJson.Serialize(phase switch
                        {
                            StudioPhase.Charge => StudioSketch.Gather(p),
                            StudioPhase.Flight => StudioSketch.Flight(p), _ => StudioSketch.Landing(p)
                        });
                        bool same = RenderPlan(first) == RenderPlan(second);
                        if (phase != _probeEdit && !same) throw new Exception($"Changed locked phase {phase}.");
                        Console.WriteLine($"[studio-probe] {phase} geometry {(same ? "unchanged" : "changed")}");
                    }
                    if (_probeRequest?["then"] is { } next)
                    {
                        QueuePhaseEdit(next);
                        return;
                    }
                }
                else if (_modelTakes.Count == 0 || !_modelReplay && _modelTakes.Count != (_modelOptions.Vision ? _modelOptions.Takes : 1)
                    && !_modelStatus.StartsWith("No new design") && !_modelStatus.StartsWith("Reviewer suggests")) throw new Exception("Missing takes.");
                ArmGameplayDumpNamed("workshop");
                break;
            case 5:
                _modelButton = "Keep draft";
                break;
            case 6:
                var doc = _creatorSpell!;
                if (_modelOpen || doc.Studio == null || _studioPage != 3) throw new Exception("Draft not accepted.");
                var entry = BuildCreatorSpellEntry(doc, BufToString(_creatorSessionNameBuf)) ?? throw new Exception(_creatorExportStatus);
                if (entry["design"]?["studio"] == null) throw new Exception("Missing Studio recipe.");
                var session = LoadCreatorSession();
                session["spells"]!.AsArray().Add(entry);
                using (var file = new StreamWriter(new FileStream(CreatorSessionPath,FileMode.CreateNew)))
                    file.Write(session.ToJsonString());
                string reopened = OpenCreatorSessionEntry(LoadCreatorSession()["spells"]![0]!.AsObject());
                if (_creatorSpell?.Studio != doc.Studio || !reopened.StartsWith("Reopened"))
                    throw new Exception("Session round trip: " + reopened);
                Console.WriteLine("[studio-probe] " + reopened);
                _uiHidden = true;
                if (_creatorLoopOn) ToggleCreatorLoop();
                _studioAt = NowSeconds()+.8;
                break;
            case 7:
                PlayStudio(_creatorSpell!);
                FrameStudioReel(0);
                _studioStep = 29;
                break;
            case 12:
                if (_modelPhase != _probeEdit) throw new Exception("Phase selection failed.");
                _modelActions.Clear();
                var locks = _probeRequest?["actions"];
                if (locks is JsonArray allowed)
                    foreach (var item in allowed) _modelActions.Add(item!.GetValue<string>());
                _modelButton = "Refine selected take";
                _studioStep = 3;
                break;
            case 20:
                _modelButton = "Discard";
                break;
            case 21:
                if (_modelOpen || _creatorSpell?.Studio?.Formation != null) throw new Exception("Discard failed.");
                _modelButton = "Model";
                break;
            case 22:
                _modelBrief = File.ReadAllText("brief.txt");
                _modelButton = "Preview recipe";
                _studioStep = 3;
                break;
            default:
                if (_studioStep-30 >= (StudioTakeFrames > 0 ? StudioTakeFrames : 144))
                {
                    Console.WriteLine("[studio-probe] PASS model workshop");
                    _quitRequested = true;
                    return;
                }
                ArmGameplayDumpNamed($"studio-reel-{_studioStep-30:D5}");
                break;
        }
        _studioStep++;
    }

    private void FrameStudioReel(int take)
    {
        FrameStudio();
        if (_window?.Camera is not { } camera) return;
        if (Environment.GetEnvironmentVariable("MSUI_STUDIO_SIDE") == "1") camera.OrbitYaw = 1.46f;
        // One "yaw,pitch,distance" for the reel, or one per take separated by '|'.
        if (Environment.GetEnvironmentVariable("MSUI_STUDIO_CAM")?.Split('|') is { Length: > 0 } views &&
            views[Math.Min(take, views.Length - 1)].Split(',') is { Length: 3 } view &&
            view.Select(v => float.TryParse(v, System.Globalization.CultureInfo.InvariantCulture, out float f) ? f : float.NaN)
                .ToArray() is var cam && cam.All(float.IsFinite))
        {
            camera.OrbitYaw = cam[0];
            camera.Pitch = cam[1];
            camera.Distance = cam[2];
        }
    }
}
