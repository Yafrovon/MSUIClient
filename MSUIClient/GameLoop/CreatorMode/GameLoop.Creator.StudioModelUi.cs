using System.Numerics;
using System.Text.Json;
using ImGuiNET;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private bool ModelAction(string label, bool active = false, float width = 0)
    {
        bool click = StudioButton(label, active, width);
        ObserveModelButton(label, click);
        return click;
    }

    private void DrawStudioModel()
    {
        TickStudioModel();
        ImGui.SameLine();
        ImGui.BeginDisabled(_modelStop != null);
        if (ImGui.SmallButton(_modelSetup ? "Designer" : "Configure")) _modelSetup = !_modelSetup;
        ImGui.EndDisabled();
        ImGui.Separator();
        if (_modelStatus.Length > 0)
            ImGui.TextWrapped(_modelStatus + (_modelStop != null ? $"   {(int)(NowSeconds()-_modelStarted)}s" : ""));
        if (_modelStop != null && ModelAction("Stop", false, -1)) StopStudioModel("Stopped.");
        ImGui.BeginChild("##model-workshop", Vector2.Zero, false);
        try
        {
            if (_modelSetup) DrawModelSettings();
            else DrawModelPrompt();
        }
        catch (Exception ex) { StopStudioModel("Error: " + ex.Message); }
        finally { ImGui.EndChild(); }
    }

    private void DrawModelSettings()
    {
        static string Field(string label, string value)
        {
            ImGui.TextUnformatted(label);
            ImGui.SetNextItemWidth(-1);
            ImGui.InputText("##"+label, ref value, 512);
            return value.Trim();
        }
        var o = _modelOptions;
        ImGui.BeginDisabled(_modelStop != null);
        try
        {
            StudioHeading("OpenAI-compatible chat");
            if (ModelAction("Use HomeAI (Qwen4 Vision)"))
            {
                var preset = LocalModel.HomeAiVision();
                o.Endpoint = preset.Endpoint;
                o.Model = preset.Model;
                o.KeyVariable = o.KeyFile = "";
                o.DisableThinking = preset.DisableThinking;
                o.Vision = preset.Vision;
                o.TimeoutSeconds = preset.TimeoutSeconds;
                _modelStatus = "HomeAI selected. Test the loaded model before saving.";
            }
            if (o.Endpoint.TrimEnd('/') == LocalModel.HomeAiEndpoint)
                ImGui.TextWrapped("HomeAI receives prompts and vision frames over unencrypted LAN HTTP. Leave both key fields blank.");
            o.Endpoint = Field("API base URL (include /v1)", o.Endpoint);
            o.Model = Field("Model ID", o.Model);
            ImGui.TextWrapped("Authentication is optional. Choose one key source. Never paste the key here.");
            o.KeyVariable = Field("Key environment variable", o.KeyVariable);
            o.KeyFile = Field("Or key file path", o.KeyFile);
            int seconds = o.TimeoutSeconds, takes = o.Takes;
            float temp = o.Temperature;
            bool vision = o.Vision, off = o.DisableThinking;
            ImGui.SliderInt("Timeout (s)", ref seconds, 10, 900);
            ImGui.SliderFloat("Temperature", ref temp, 0, 2, "%.2f");
            ImGui.Checkbox("Request thinking off (Qwen)", ref off);
            bool sculpt = o.Sculpt;
            ImGui.Checkbox("Build projectiles from shapes", ref sculpt);
            o.Sculpt = sculpt;
            bool streams = o.HandStreams;
            ImGui.Checkbox("Connect hands to charging shapes", ref streams);
            o.HandStreams = streams;
            ImGui.Checkbox("Vision review", ref vision);
            if (vision)
            {
                ImGui.SliderInt("Takes", ref takes, 1, 4);
                ImGui.TextWrapped("Per request. A full review uses 12 frames. A single phase uses only its four frames.");
            }
            o.TimeoutSeconds = seconds; o.Temperature = temp; o.DisableThinking = off;
            o.Vision = vision; o.Takes = takes;
            if (ModelAction("Test connection"))
            {
                o.Validate();
                _modelStatus = o.Vision ? "Checking vision with a color chart" : "Checking connection";
                _modelStop = new();
                _modelStarted = NowSeconds();
                var ct = _modelStop.Token;
                var copy = o with { };
                _modelTest = Task.Run(() => copy.TestConnection(ct), ct);
            }
            ImGui.SameLine();
            if (ModelAction("Save settings", true))
            {
                o.Validate();
                File.WriteAllText(ModelConfigPath, JsonSerializer.Serialize(o,new JsonSerializerOptions { WriteIndented = true }));
                _modelStatus = "Settings saved.";
                _modelSetup = false;
            }
            ImGui.TextWrapped(ModelConfigPath);
        }
        finally { ImGui.EndDisabled(); }
    }

    private void DrawModelPrompt()
    {
        var o = _modelOptions;
        bool busy = _modelStop != null;
        StudioHeading(string.IsNullOrWhiteSpace(o.Model) ? "Set a model ID in Configure" : o.Model);
        if (o.Endpoint.Length > 0) ImGui.TextWrapped(o.Endpoint);
        ImGui.TextDisabled(o.Vision ? $"Vision on   /   {o.Takes} automatic " + (o.Takes == 1 ? "take" : "takes") : "Text only   /   one take");
        bool hasTake = _modelTakes.Count != 0;
        ImGui.BeginDisabled(busy);
        try
        {
            if (hasTake && _modelTakes[_modelSelected].Spell.Sculpture != null && !IsModelRecipe)
            {
                StudioHeading("Change only");
                foreach (var phase in Enum.GetValues<StudioPhase>())
                {
                    if (phase is StudioPhase.Charge or StudioPhase.Impact) ImGui.SameLine();
                    if (ModelAction(phase == StudioPhase.All ? "Whole spell" : phase.ToString(), _modelPhase == phase))
                    {
                        if (_modelPhase != phase) _modelActions.Clear();
                        _modelPhase = phase;
                    }
                }
                if (_modelPhase != StudioPhase.All)
                {
                    ImGui.TextWrapped($"Only {_modelPhase} can change. Other phases and the name are locked.");
                    if (ImGui.TreeNode("Limit changes further"))
                    {
                        foreach (var action in Creator.ModelAction.For(_modelPhase))
                        {
                            bool allow = _modelActions.Contains(action.Id);
                            if (ImGui.Checkbox(action.Label,ref allow))
                            {
                                if (allow) _modelActions.Add(action.Id);
                                else _modelActions.Remove(action.Id);
                            }
                        }
                        if (ImGui.SmallButton("Allow entire phase")) _modelActions.Clear();
                        ImGui.TreePop();
                    }
                    if (_modelActions.Count != 0)
                        ImGui.TextWrapped("Only " + string.Join(", ",Creator.ModelAction.For(_modelPhase)
                            .Where(x => _modelActions.Contains(x.Id)).Select(x => x.Label)));
                }
            }
            StudioHeading(busy ? "Current brief" : hasTake ? "What should change?" : "Describe your spell");
            if (!busy)
            {
                ImGui.SetNextItemWidth(-1);
                ImGui.InputTextWithHint("##model-brief","Type a brief or paste a recipe", ref _modelBrief,4096);
            }
            if (_modelBrief.Length > 0 && !IsModelRecipe && (busy || ImGui.CalcTextSize(_modelBrief).X > ImGui.GetContentRegionAvail().X))
            {
                ImGui.PushTextWrapPos(0);
                ImGui.TextUnformatted(_modelBrief);
                ImGui.PopTextWrapPos();
            }
            ImGui.BeginDisabled(string.IsNullOrWhiteSpace(_modelBrief));
            bool send = ModelAction(IsModelRecipe ? "Preview recipe" : hasTake ? "Refine selected take" : "Create spell",true,-1);
            ImGui.EndDisabled();
            if (send) { StartStudioModel(); return; }
            if (_modelTakes.Count >= 4) ImGui.TextWrapped("The next edit replaces the oldest unselected take.");
            if (!hasTake)
            {
                ImGui.TextWrapped("Design a missile, ground effect, strike, heal or ward. Preview here before saving. Back discards proposals.");
                return;
            }
            for (int i = 0; i < _modelTakes.Count; i++)
            {
                if (i > 0) ImGui.SameLine();
                if (ModelAction($"Take {i+1}", _modelSelected == i) && i != _modelSelected)
                {
                    PreviewModelSpell(_modelTakes[i].Spell);
                    _modelSelected = i;
                    if (_modelTakes[i].Spell.Sculpture == null) { _modelPhase = StudioPhase.All; _modelActions.Clear(); }
                }
            }
            var take = _modelTakes[_modelSelected];
            var s = take.Spell;
            if (ModelAction("Keep draft",true)) { FinishStudioModel(true); return; }
            ImGui.SameLine();
            if (ModelAction("Discard")) { FinishStudioModel(false); return; }
            ImGui.SameLine();
            if (ModelAction("Replay") && _creatorSpell != null) PlayStudio(_creatorSpell);
            StudioHeading(s.Name);
            ImGui.TextWrapped($"{s.Delivery} / {s.Palette} / {s.CastMs/1000f:0.#}s / {s.Impact}");
            if (s.Sculpture is { } sc)
            {
                ImGui.TextWrapped($"{sc.School} / {sc.Points().Length} starting shapes > {s.Paths.Length} x {sc.Look(StudioPhase.Flight).Body}");
                ImGui.TextWrapped(sc.MoveAfter == 1 ? "Grows in place until release." :
                    sc.MoveAfter > 0 ? "Grows first, then moves to the launch point." : "Moves during growth.");
                if (take.Changes.Length > 0) ImGui.TextWrapped($"Changed {take.Phase} / {take.Changes}");
                s.Continuity(StudioPhase.Impact,out bool unexplained);
                if (unexplained) ImGui.TextWrapped("Check impact colour. It introduces a different hue without a reason.");
                else if (!string.IsNullOrWhiteSpace(s.ContrastReason)) ImGui.TextWrapped("Colour change / " + s.ContrastReason);
            }
            else if (s.Delivery is "Unit" or "Ground")
                ImGui.TextWrapped($"{s.Core} > {s.Paths.Length} x {s.Form} / {s.Pace}");
            if (ModelAction("Copy recipe")) ImGui.SetClipboardText(s.Recipe());
            ImGui.TextWrapped("Keep opens Finish. Back discards these takes.");
            StudioHeading(take.Phase == StudioPhase.All ? "Design" : $"{take.Phase} edit");
            ImGui.TextWrapped(take.Phase == StudioPhase.All ? s.Intent : take.History.Split('\n').Last());
            if (take.Review.Length > 0) { StudioHeading("Frame review"); ImGui.TextWrapped(take.Review); }
        }
        finally { ImGui.EndDisabled(); }
    }
}
