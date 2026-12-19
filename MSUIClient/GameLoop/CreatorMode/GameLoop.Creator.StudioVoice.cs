using System.Text.Json;
using ImGuiNET;
using MSUIClient.Creator.Voice;
using MSUIClient.Engine.UI;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private readonly VoiceDraft _voiceDraft = new();
    private bool _voicePanel;
    private string? _voiceSelection;
    private string _voiceFeedback = "";
    private string _voiceCall = "";
    private SpellVoiceTools.Result? _voiceProposal;
    private StudioVoiceLaw.Entry[] _voiceMatches = [];
    private (string Text, string? Selection, StudioPlan? Current) _voiceKey;

    private void ToggleStudioVoice()
    {
        _voicePanel = !_voicePanel;
        _studioPending = null;
        _creatorGroundPickArmed = false;
        _voiceSelection = null;
        _voiceFeedback = "";
        if (_voicePanel) _voiceDraft.Start();
        else
        {
            _voiceDraft.Stop();
            _voiceDraft.Clear();
            _voiceKey = default;
            _voiceProposal = null;
            _voiceMatches = [];
            _voiceCall = "";
        }
    }

    // A revised partial can change the suggestions, never the draft on stage.
    private void RefreshStudioVoice(StudioPlan? current)
    {
        var key = (_voiceDraft.Text, _voiceSelection, current);
        if (_voiceKey == key) return;
        _voiceKey = key;
        var text = _voiceDraft.Text.Trim();
        bool raw = text.StartsWith('{');
        _voiceMatches = raw ? [] : StudioVoiceLaw.Search(text);
        _voiceCall = text.Length == 0 || raw ? text :
            StudioVoiceLaw.Suggest(text,current,_voiceSelection).ToJsonString();
        _voiceProposal = _voiceCall.Length == 0 ? null : SpellVoiceTools.Invoke(_voiceCall,current);
    }

    private bool SendStudioVoice()
    {
        if (!_voicePanel || !_studioOpen || !_creatorWorldRequested) return false;
        var doc = _creatorSpell;
        var current = doc?.DesignId == _studioPlayingDesign ? doc?.Studio : null;
        RefreshStudioVoice(current);
        if (_voiceProposal is not { Ok: true } result) return false;

        bool editing = result.Proposal != null || result.Name is "undo" or "redo" or "replay";
        if (editing && doc != null && (current == null || CaptureCreatorDesign(doc)["studio"] == null))
        {
            _voiceFeedback = "This draft contains advanced edits. Keep it or choose a guided starter in Starters first.";
            return false;
        }

        // Local rehearsal resolves synchronously. Failed builds leave the words
        // intact for correction. BuildStudio restores its backup on failure.
        if (result.Proposal is { } plan)
        {
            if (plan == current) PlayStudio(doc!);
            else
            {
                // Stay in the open design, including its name and undo stack.
                if (!BuildStudio(plan, doc == null ? result.Starter : null)) return false;
                if (doc == null) _studioClean = null;
                FrameStudio();
            }
            _studioPage = 1;
        }
        else if (result.Name == "undo" && CanUndoDesign) UndoCreatorDesign();
        else if (result.Name == "redo" && CanRedoDesign) RedoCreatorDesign();
        else if (result.Name is "undo" or "redo")
        {
            _voiceFeedback = "Nothing to " + result.Name + ".";
            return false;
        }
        else if (result.Name == "replay") PlayStudio(doc!);
        var turn = _voiceDraft.Submit();
        if (turn == null) return false;
        _voiceSelection = null;
        _voiceFeedback = editing ? $"Last request   /   {result.Message}" :
            JsonSerializer.Serialize(result.Data ?? result.Message);
        _studioMessage = "";
        return true;
    }

    private void DrawStudioVoice(StudioPlan? current)
    {
        StudioHeading("Voice   /   Typed rehearsal");
        ImGui.TextWrapped("Type or paste a line, then check the match. The microphone is off.");
        if (current != null) ImGui.TextWrapped("On stage   /   " + SpellVoiceTools.Summary(current));
        string text = _voiceDraft.Text;
        float available = ImGui.GetContentRegionAvail().X;
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##utterance" + _voiceDraft.Id, "Describe a spell or a change...", ref text, VoiceDraft.Limit + 1);
        text ??= "";
        bool send = ImGui.IsItemActive() && ImGui.GetIO().KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.Enter,false);
        if (text != _voiceDraft.Text)
        {
            _voiceDraft.Replace(_voiceDraft.Id,text);
            _voiceSelection = null;
            _voiceFeedback = "";
        }

        // Keep the whole instruction visible when the edit field scrolls.
        if (!string.IsNullOrEmpty(text) && ImGui.CalcTextSize(text).X + 2 * ImGui.GetFontSize() > available)
            WrappedInput(text);
        RefreshStudioVoice(current);
        if (_voiceProposal is { } result)
        {
            if (result.Proposal != null)
                StudioHeading(result.Starter == null ? "Edit current spell" : "Based on " + result.Starter);
            ImGui.TextWrapped(result.Message);
            ImGui.BeginDisabled(!result.Ok);
            if (StudioButton(result.Proposal != null ? "Preview" : "Send",true) || send)
                if (SendStudioVoice()) { ImGui.EndDisabled(); return; }
            ImGui.EndDisabled();
            ImGui.SameLine();
            if (StudioButton("Clear",false))
            {
                _voiceDraft.Clear();
                _voiceSelection = null;
                _voiceFeedback = "";
                return;
            }
            if (ImGui.TreeNode("Tool call"))
            {
                WrappedInput(_voiceCall);
                ImGui.TreePop();
            }
        }
        if (_voiceFeedback.Length > 0 && (_voiceProposal == null || !_voiceFeedback.StartsWith("Last request")))
            WrappedInput(_voiceFeedback);

        if (_voiceDraft.Text.Trim().Length == 0)
        {
            StudioHeading("Try a description");
            Example("Growing sword", "A giant sword that grows as my character swings it towards the enemy");
            Example("Lightning", "Four bolts of lightning with crackle on impact");
            Example("Healing", "Cyan rain rising from the ground to heal an ally");
            if (current != null)
            {
                StudioHeading("Refine the current spell");
                if (current.Swing) Example("Change the swing", "Make it icy, swing horizontally and shatter on impact");
                Example("Change colour", "Make it purple");
                if (CanUndoDesign) Example("Undo", "Undo that");
            }
        }
        else if (_voiceMatches.Length > 0)
        {
            StudioHeading("Matching starters");
            ImGui.TextWrapped("Pick a base to override the suggestion. Preview applies the change.");
            foreach (var match in _voiceMatches)
            {
                if (StudioButton(match.Name, _voiceSelection == match.Name))
                    _voiceSelection = _voiceSelection == match.Name ? null : match.Name;
                ImGui.SameLine();
                ImGui.TextWrapped(match.Description);
            }
        }

        static void WrappedInput(string value)
        {
            ImGui.PushTextWrapPos(0);
            ImGui.TextUnformatted(value);
            ImGui.PopTextWrapPos();
        }

        void Example(string label,string sample)
        {
            if (StudioButton(label,false))
            {
                _voiceDraft.Replace(_voiceDraft.Id,sample);
                _voiceSelection = null;
                _voiceFeedback = "";
            }
            ImGui.SameLine();
            ImGui.TextWrapped(sample);
        }
    }
}
