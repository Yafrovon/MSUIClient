using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using ImGuiNET;
using MSUIClient.Creator;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using Silk.NET.OpenGL;
using SkiaSharp;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private LocalModel _modelOptions = new();
    private bool _modelOpen, _modelSetup, _modelLoaded;
    private string _modelBrief = "", _modelStatus = "";
    private CancellationTokenSource? _modelStop;
    private Task<ModelSpell>? _modelAnswer;
    private Task<string>? _modelReview, _modelTest;
    private double _modelStarted, _modelCast, _modelLanding;
    private string? _modelExpected;
    private CreatorSpellDoc? _modelDoc;
    private sealed record ModelTake(ModelSpell Spell, byte[]? Sheet = null, string Review = "",
        string History = "", StudioPhase Phase = StudioPhase.All, string Changes = "");
    private StudioPhase _modelPhase;
    private readonly HashSet<string> _modelActions = new();
    private bool _modelCaptureBeforeEdit;
    private int _modelPass;
    private string _modelHistory = "";
    private readonly List<ModelTake> _modelTakes = new();
    private int _modelSelected;
    private SKBitmap? _modelSheet;
    private int _modelFrame;
    private readonly double[] _modelTimes = new double[12];
    private sealed record ModelBackup(DesignSnapshot? Snapshot, DesignSnapshot[] Undo, DesignSnapshot[] Redo,
        string Name, StudioPlan? Clean, bool Playing);
    private ModelBackup? _modelBackup;
    private string ModelConfigPath => Path.Combine(Path.GetDirectoryName(SettingsFile!.FilePath)!, "local-model.json");

    private void OpenStudioModel()
    {
        if (_voicePanel) ToggleStudioVoice();
        _modelOpen = true;
        _studioPending = null;
        _creatorGroundPickArmed = false;
        if (_modelLoaded) return;
        _modelLoaded = true;
        _modelSetup = true;
        try
        {
            if (!File.Exists(ModelConfigPath)) return;
            var options = JsonSerializer.Deserialize<LocalModel>(File.ReadAllText(ModelConfigPath)) ?? throw new JsonException();
            options.Validate();
            _modelOptions = options;
            _modelSetup = false;
        }
        catch (Exception ex) { _modelStatus = "Check your model settings. " + ex.Message; }
    }

    private void StopStudioModel(string message)
    {
        _modelCaptureBeforeEdit = false;
        _modelStop?.Cancel();
        _modelStop?.Dispose();
        _modelStop = null;
        _modelAnswer = null;
        _modelReview = _modelTest = null;
        _modelSheet?.Dispose();
        _modelSheet = null;
        _modelStatus = message;
    }

    private void FinishStudioModel(bool keep)
    {
        StopStudioModel("");
        if (_modelBackup is { } backup && _modelTakes.Count != 0 && !keep && ModelCurrent())
        {
            if (_creatorLoopOn) ToggleCreatorLoop();
            if (backup.Snapshot is { } before)
                ApplyCreatorDesign(JsonNode.Parse(before.Json)!.AsObject(), before.Imports, before.Audio);
            else { ClearCreatorSpellOverrides(); _creatorSpell = null; }
            _designUndo.Clear(); _designUndo.AddRange(backup.Undo);
            _designRedo.Clear(); _designRedo.AddRange(backup.Redo);
            _designCommittedDoc = _creatorSpell;
            _designCommitted = _creatorSpell is { } doc ? CaptureDesignSnapshot(doc) : null;
            WbSetBuf(_creatorSessionNameBuf, backup.Name);
            _studioClean = backup.Clean;
            _studioPlayingDesign = null;
            if (backup.Playing && _creatorSpell?.Studio != null) PlayStudio(_creatorSpell);
        }
        if (keep && _modelTakes.Count > 0) _studioPage = 3;
        _modelOpen = false;
        _modelBackup = null;
        _modelDoc = null;
        _modelExpected = null;
        _modelTakes.Clear();
        _modelSelected = 0;
        _modelPhase = StudioPhase.All;
        _modelActions.Clear();
        _modelHistory = "";
        _modelBrief = "";
    }

    private void RememberModelDesign()
    {
        _modelDoc = _creatorSpell;
        _modelExpected = _creatorSpell == null ? null : CaptureCreatorDesign(_creatorSpell).ToJsonString();
    }

    private bool ModelCurrent() => ReferenceEquals(_modelDoc, _creatorSpell) &&
        (_creatorSpell == null || CaptureCreatorDesign(_creatorSpell).ToJsonString() == _modelExpected);

    private static byte[] PhaseFrames(byte[] sheet, StudioPhase phase)
    {
        if (phase == StudioPhase.All) return sheet;
        using var source = SKBitmap.Decode(sheet);
        using var row = new SKBitmap();
        int height = source.Height/3;
        if (!source.ExtractSubset(row, SKRectI.Create(0, ((int)phase-1)*height, source.Width, height)))
            throw new InvalidOperationException("Could not isolate preview frames.");
        using var data = row.Encode(SKEncodedImageFormat.Jpeg,94);
        return data.ToArray();
    }

    private void AddModelTake(ModelTake take)
    {
        // Keep four proposals for comparison, always preserving the one being refined.
        if (_modelTakes.Count == 4) _modelTakes.RemoveAt(_modelSelected == 0 ? 1 : 0);
        _modelSelected = _modelTakes.Count;
        _modelTakes.Add(take);
    }

    private void RequestModelTake(ModelSpell? previous, string feedback, byte[]? sheet)
    {
        var brief = _modelHistory;
        var phase = _modelPhase;
        var frames = sheet == null ? null : PhaseFrames(sheet,phase);
        var options = _modelOptions with { };
        var ct = _modelStop!.Token;
        _modelStatus = previous == null ? "Designing the first take" :
            phase == StudioPhase.All ? "Revising the design" : $"Revising {phase} only";
        var actions = _modelActions.ToArray();
        _modelAnswer = Task.Run(() => ModelSpell.Compose(options, brief, previous, feedback, frames, ct, phase, actions), ct);
    }

    private bool IsModelRecipe => _modelBrief.TrimStart().StartsWith('{');

    private void StartStudioModel()
    {
        if (!IsModelRecipe) _modelOptions.Validate();
        if (_modelBackup == null)
        {
            if (_creatorSpell != null && ReferenceEquals(_creatorSpell,_designCommittedDoc)) CommitDesignIfChanged(_creatorSpell);
            _modelBackup = new(_creatorSpell == null ? null : CaptureDesignSnapshot(_creatorSpell),
                _designUndo.ToArray(), _designRedo.ToArray(), BufToString(_creatorSessionNameBuf),
                _studioClean, _creatorSpell != null && _creatorSpell.DesignId == _studioPlayingDesign);
            RememberModelDesign();
        }
        else if (!ModelCurrent()) throw new InvalidOperationException("The design changed. Reopen Model before sending.");
        if (IsModelRecipe)
        {
            var imported = ModelSpell.Parse(_modelBrief);
            PreviewModelSpell(imported);
            _modelPhase = StudioPhase.All;
            _modelActions.Clear();
            AddModelTake(new(imported));
            _modelBrief = "";
            _modelStatus = "Recipe previewed locally.";
            return;
        }
        _modelStop = new();
        _modelStarted = NowSeconds();
        var last = _modelTakes.Count > 0 ? _modelTakes[_modelSelected] : null;
        if (last?.Spell.Sculpture == null) _modelPhase = StudioPhase.All;
        _modelPass = 0;
        string history = last?.History ?? "";
        _modelHistory = history.Length == 0 ? _modelBrief :
            history + $"\nLatest player edit ({_modelPhase}): " + _modelBrief;
        if (_modelHistory.Length > 8000)
            _modelHistory = _modelHistory[..3000] + "\n…\n" + _modelHistory[^4900..];
        if (last != null && last.Sheet == null && _modelOptions.Vision)
        {
            _modelCaptureBeforeEdit = true;
            PlayStudio(_creatorSpell!);
            FrameStudio();
            StartModelFrames();
            return;
        }
        // A fresh user correction takes precedence over the previous critic.
        RequestModelTake(last?.Spell, "", _modelOptions.Vision ? last?.Sheet : null);
    }

    private void StartModelFrames()
    {
        _modelStatus = "Watching the cast";
        _modelFrame = 0;
        _modelCast = _modelLanding = double.MaxValue;
        _modelSheet = new SKBitmap(1600,675);
        _modelSheet.Erase(SKColors.Black);
    }

    private void PreviewModelSpell(ModelSpell spell)
    {
        if (!ModelCurrent()) throw new InvalidOperationException("Design changed. Discarding the late reply.");
        if (!BuildStudio(spell.Plan()))
        {
            RememberModelDesign(); // BuildStudio may have restored a new instance of the last draft.
            throw new InvalidOperationException(_studioMessage);
        }
        WbSetBuf(_creatorSessionNameBuf, spell.Name);
        FrameStudio();
        RememberModelDesign();
    }

    // Polled on the render thread. A stopped task never has a callback into the editor.
    private void TickStudioModel()
    {
        if (_modelStop == null) return;
        try
        {
            if (_modelTest is { IsCompleted: true })
            {
                _modelTest.GetAwaiter().GetResult();
                StopStudioModel("Connected. The model answered.");
            }
            else if (_modelAnswer is { IsCompleted: true })
            {
                var spell = _modelAnswer.GetAwaiter().GetResult();
                _modelAnswer = null;
                if (_modelTakes.Count != 0 && ReferenceEquals(spell, _modelTakes[_modelSelected].Spell))
                {
                    StopStudioModel("No new design proposed. Review the current take.");
                    return;
                }
                PreviewModelSpell(spell);
                string changed = _modelPhase == StudioPhase.All ? "" :
                    Creator.ModelAction.Changed(_modelTakes[_modelSelected].Spell,spell,_modelPhase);
                AddModelTake(new(spell,History:_modelHistory,Phase:_modelPhase,Changes:changed));
                _modelPass++;
                if (!_modelOptions.Vision) { _modelBrief = ""; StopStudioModel("Preview ready."); return; }
                StartModelFrames();
            }
            else if (_modelSheet != null) CaptureModelPreview();
            else if (_modelReview is { IsCompleted: true })
            {
                string review = _modelReview.GetAwaiter().GetResult();
                _modelReview = null;
                var take = _modelTakes[_modelSelected];
                _modelTakes[_modelSelected] = take with { Review = review };
                if (_modelPass >= _modelOptions.Takes || review.Contains("Decision: KEEP", StringComparison.OrdinalIgnoreCase))
                {
                    _modelBrief = "";
                    StopStudioModel(review.Contains("Decision: KEEP", StringComparison.OrdinalIgnoreCase)
                        ? "Reviewer suggests keeping this take." : "Review complete. Check the feedback before keeping.");
                }
                else RequestModelTake(take.Spell, review, take.Sheet);
            }
        }
        catch (OperationCanceledException) { StopStudioModel("Model request timed out. Your brief is still here."); }
        catch (Exception ex) { StopStudioModel("Error: " + ex.Message); }
    }

    // Read only the client backbuffer before ImGui is composited. Nothing is written to disk.
    private unsafe void CaptureModelPreview()
    {
        if (!_creatorLoopOn || _gl == null || !ReferenceEquals(_creatorSpell, _modelDoc))
            throw new InvalidOperationException("Preview interrupted.");
        double now = SpellClockNow;
        if (_modelCast == double.MaxValue)
        {
            if (_creatorLoopCastAt == double.MaxValue && _creatorLoopImpactAt == double.MaxValue) return;
            _modelCast = _creatorLoopCastAt == double.MaxValue ? now : _creatorLoopCastAt;
        }
        if (_creatorLoopImpactAt < double.MaxValue) _modelLanding = _creatorLoopImpactAt;
        var recipe = _modelTakes[_modelSelected].Spell;
        double wind = recipe.CastMs / 1000d;
        double at = _modelFrame switch
        {
            0 => _modelCast - .84*wind,
            1 => _modelCast - .52*wind,
            2 => _modelCast - .28*wind,
            3 => _modelCast - .06*wind,
            < 8 => _modelCast + (_modelLanding - _modelCast) * (.08 + .26*(_modelFrame-4)),
            8 => _modelLanding + .04,
            9 => _modelLanding + .21,
            10 => _modelLanding + .44,
            _ => _modelLanding + .81
        };
        if (recipe.Sculpture is { Pulses: > 0 } s && _modelLanding < double.MaxValue)
        {
            // Show the actual release and final wave even on a slow collapse.
            float tempo = recipe.Afterglow;
            double last = _modelLanding+s.WaveTime(s.Pulses-1,tempo)+.27f*tempo;
            BumpCreatorLoopEnd(last+.25);
            at = _modelFrame switch
            {
                9 => _modelLanding+Math.Max(.085f,s.FocusTime(tempo)),
                10 => _modelLanding+s.WaveTime(0,tempo)+.14f*tempo,
                11 => last,
                _ => at
            };
        }
        if (now < at) return;
        int w = (int)_window.FramebufferSize.X, h = (int)_window.FramebufferSize.Y;
        if (w < 2 || h < 2) return;
        using var pixels = new SKBitmap(w,h,SKColorType.Rgba8888,SKAlphaType.Opaque);
        _gl.ReadPixels(0,0,(uint)w,(uint)h,PixelFormat.Rgba,PixelType.UnsignedByte,pixels.GetPixels().ToPointer());
        using (var canvas = new SKCanvas(_modelSheet!))
        {
            // Mix wide frames with close views. Keep a wide shot at both ends of each
            // row so high arcs, long trails and outlying particles are still visible.
            bool close = _modelFrame % 4 is 1 or 2;
            float scale = Math.Min(400f/w,225f/h) * (close ? 2.25f : 1.38f);
            float centreX = close && _modelFrame >= 8 && _modelTakes[_modelSelected].Spell.Delivery is "Unit" or "Ground"
                ? .61f : .5f;
            float centreY = !close ? .5f : _modelFrame >= 8 ? .44f : .55f;
            int x = 400*(_modelFrame%4), y = 225*(_modelFrame/4);
            canvas.ClipRect(new SKRect(x,y,x+400,y+225));
            canvas.Translate(x+200,y+112.5f);
            canvas.Scale(scale,-scale);
            using var image = SKImage.FromBitmap(pixels);
            canvas.DrawImage(image,-w*centreX,-h*centreY,new SKSamplingOptions(SKFilterMode.Linear));
        }
        _modelTimes[_modelFrame] = now-_modelCast+wind;
        if (++_modelFrame < _modelTimes.Length) return;
        if (!ModelCurrent()) throw new InvalidOperationException("Design changed. Skipped review.");
        using var data = _modelSheet!.Encode(SKEncodedImageFormat.Jpeg,94);
        var sheet = data.ToArray();
        _modelSheet.Dispose();
        _modelSheet = null;
        _modelTakes[_modelSelected] = _modelTakes[_modelSelected] with { Sheet = sheet };
        var spell = _modelTakes[_modelSelected].Spell;
        if (_modelCaptureBeforeEdit)
        {
            _modelCaptureBeforeEdit = false;
            RequestModelTake(spell, "", sheet);
            return;
        }
        _modelStatus = "Checking the visuals, name and brief";
        var options = _modelOptions with { };
        var ct = _modelStop!.Token;
        var brief = _modelHistory;
        var phase = _modelPhase;
        var frames = PhaseFrames(sheet,phase);
        var samples = phase == StudioPhase.All ? _modelTimes : _modelTimes.Skip(((int)phase-1)*4).Take(4);
        var times = string.Join(", ",samples.Select(t => t.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)));
        _modelReview = Task.Run(() => spell.Review(options,brief,times,frames,ct,phase),ct);
    }
}
