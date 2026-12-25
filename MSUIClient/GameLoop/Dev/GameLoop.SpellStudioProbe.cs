using System.Text.Json.Nodes;
using MSUIClient.Creator.Voice;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.World.Units;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private readonly string? _studioProbe = Environment.GetEnvironmentVariable("MSUI_STUDIO_PROBE");
    private int _studioStep = -1;
    private double _studioAt;
    private double _swingStarted;
    private int _studioSettle;
    // Bulk reels can omit per-frame gameplay JSON and clipboard updates.
    private readonly bool _studioReel = Environment.GetEnvironmentVariable("MSUI_STUDIO_REEL") == "1";
    // A reel can ask for longer takes, a fixed camera and a sound cue sheet keyed by frame.
    private static readonly int StudioTakeFrames =
        int.TryParse(Environment.GetEnvironmentVariable("MSUI_STUDIO_FRAMES"), out int n) && n is >= 24 and <= 600 ? n : 0;
    private StreamWriter? _studioCues;
    // Allow a focused retake without changing the shelf order or the user's outfit.
    private static readonly string[] StudioTomes =
        Environment.GetEnvironmentVariable("MSUI_STUDIO_TAKES")?.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            is { Length: > 0 } picks ? picks : ["Ivaldi", "Excalibur", "Fimbulvetr", "Totality", "Gleipnir", "Naglfar"];
    // One complete, data-only request per isolated offline render. The caller
    // supplies neither executable code nor a destination in the player's session.
    private readonly bool _studioRecipe = Environment.GetEnvironmentVariable("MSUI_STUDIO_RECIPE") == "1";
    private static readonly string[] StudioBasics = ["Infuse", "Live wire", "Thunderclap", "Stormfront", "Storm stitch", "Ice needle", "Hot coal", "Mending rain"];
    private static readonly string[] StudioShowcase = ["First light", "Cloud serpent", "Mirror script", "Ashwing", "Tide pool", "Ink tide"];

    private static readonly (string Name, string Class, string Race, string Gender)[] StudioTakes =
    [
        ("Starforge", "Hunter", "Dwarf", "Male"),
        ("Moonstring", "Hunter", "NightElf", "Female"),
        ("Dawnbreaker", "Paladin", "Human", "Male"),
        ("Stormcarver", "Shaman", "Troll", "Male"),
        ("Worldsplitter", "Warrior", "Orc", "Male"),
        ("Winter orrery", "Mage", "Gnome", "Female"),
        ("Eye of ruin", "Warlock", "Scourge", "Male"),
        ("Wildheart", "Druid", "NightElf", "Male"),
        ("Ascension", "Priest", "Human", "Female"),
        ("Midnight fan", "Rogue", "NightElf", "Female")
    ];

    // Change only this probe's renderer. Never write the user's Creator outfit.
    private void StudioPreviewActor(int index)
    {
        var take = StudioTakes[index];
        if (_character == null || !_character.Load(take.Race, take.Gender))
            throw new Exception("Could not load " + take.Race);
        var kit = new CharacterEquipment();
        foreach (var piece in CreatorTierSets.Sets[take.Class][index == 0 ? "T1" : "T2"])
            if (piece.InventoryType != 1) kit.Add(piece.Name, piece.DisplayId, piece.InventoryType);
        if (index == 0) kit.Add("Dwarven Hand Cannon", 28636, 26, 17, 2, 3);
        if (index == 1) kit.Add("Rhok'delar", 31338, 15, 17, 2, 2);
        _character.SkinId = _character.FaceId = 0;
        _character.HairStyleId = 2;
        _character.HairColorId = index == 1 ? 3 : 1;
        _character.FacialHairId = 1;
        _character.Equipment = kit;
        _character.SheathState = index < 2 ? (byte)2 : (byte)0;
        _character.Reload();
    }

    // Hover a real title-only result in each picker. Merely rendering the page
    // misses tooltip failures. Use the background mouse, never the desktop cursor.
    private static readonly (string Name, int Part, SpellStage? Stage)[] StudioArtCases =
    [
        ("First light", 0, SpellStage.Precast),
        ("First light", 1, SpellStage.Cast),
        ("First light", 2, SpellStage.Impact),
        ("Moonstorm", 2, null),
        ("Winter veil", 1, SpellStage.State)
    ];
    private bool _studioArtHovered;
    private void ProbeStudioArtCard()
    {
        if (_studioArtHovered) return;
        ImGuiNET.ImGui.SetScrollHereY(.5f);
        _liveGuiPointer = (ImGuiNET.ImGui.GetItemRectMin() + ImGuiNET.ImGui.GetItemRectMax()) / 2;
        _studioArtHovered = ImGuiNET.ImGui.IsItemHovered();
    }

    private void UpdateStudioArtProbe()
    {
        if (_studioStep > 0)
        {
            var previous = StudioArtCases[_studioStep - 1];
            string stage = previous.Stage?.ToString() ?? "Flight";
            if (!_studioArtHovered || _studioFilter is not { } filter || filter.Stage != previous.Stage)
                throw new Exception($"No {stage} art result hovered for {previous.Name}");
            Console.WriteLine($"[studio-probe] hovered {previous.Name} / {stage}");
            _studioArtHovered = false;
        }
        if (_studioStep == StudioArtCases.Length)
        {
            Console.WriteLine("[studio-probe] PASS art");
            _quitRequested = true;
            return;
        }
        if (_studioStep == 0) OpenSpellStudio();
        var test = StudioArtCases[_studioStep++];
        if (!BuildStudio(SpellStudioLaw.Starters.Single(s => s.Name == test.Name).Plan, test.Name))
            throw new Exception(test.Name + " " + _studioMessage);
        _studioPage = 2;
        _studioPart = test.Part;
        _studioAt = NowSeconds() + 1;
    }

    // Exercise the menu, both confirmation choices and a second world load without a socket.
    private void UpdateStudioLoginProbe()
    {
        if (_gl == null || NowSeconds() < _studioAt || _worldLoading || WaitingForStudioButton()) return;
        switch (_studioStep)
        {
            case -1:
                if (NowSeconds() < 1) return;
                if (!GlueFrontDoorActive || _config.Server.Enabled) throw new Exception("Use an isolated offline Creator.");
                EnterOfflineWorld();
                break;
            case 0:
                OpenSpellStudio();
                var starter = SpellStudioLaw.Starters.First(s => s.Name == "Ice needle");
                if (!BuildStudio(starter.Plan, starter.Name)) throw new Exception(_studioMessage);
                SetCreatorStageActive(true);
                OpenSettings();
                _modelButton = "Login";
                break;
            case 1: _modelButton = "Stay"; break;
            case 2:
                if (!CreatorInWorld || !_studioOpen || _creatorSpell == null) throw new Exception("Cancel lost draft.");
                OpenSettings();
                _modelButton = "Login";
                break;
            case 3: _modelButton = "Leave"; break;
            case 4:
                if (!GlueFrontDoorActive || _glue == null || _net != null || _creatorSpell != null ||
                    _creatorStageActive || _creatorLoopOn || _modelOpen || _creatorSpawns.Count != 0)
                    throw new Exception("Incomplete Creator teardown.");
                ArmGameplayDumpNamed("creator-login");
                break;
            case 5: EnterOfflineWorld(); break;
            case 6:
                if (!CreatorInWorld || !_worldLoadStarted || _net != null || _creatorPanel != CreatorPanel.None)
                    throw new Exception("Creator re-entry failed.");
                Console.WriteLine("[studio-probe] PASS creator login, cancel and re-entry");
                _quitRequested = true;
                break;
        }
        _studioStep++;
        _studioAt = NowSeconds() + .5;
    }

    // Isolated offline proof. Round trip through the actual session payload in memory.
    private void UpdateStudioProbe(ref float dt)
    {
        if (_studioProbe == "login")
        {
            try { UpdateStudioLoginProbe(); }
            catch (Exception ex) { Console.WriteLine($"[studio-probe] FAIL {ex}"); _quitRequested = true; }
            return;
        }
        if (_studioProbe is not ("archive" or "edit" or "1" or "art" or "model" or "voice" or "hammer" or "swing-reel" or "visions" or "side" or "signatures" or "watch" or "flights" or "watch-flights" or "proof" or "export" or "showcase" or "watch-showcase" or "watch-specs" or "tomes" or "watch-tomes" or "basics" or "watch-basics")
            || _gl == null || NowSeconds() < _studioAt) return;
        if (_studioStep < 0)
        {
            if (_worldLoadStarted || !CreatorLaunchActive || NowSeconds() < 1) return;
            EnterOfflineWorld();
            _studioStep++;
            _studioAt = NowSeconds() + 2;
            return;
        }
        if (_worldLoading || !_creatorWorldRequested || _spellEffects == null || _spellCatalog == null) return;
        try
        {
            if (_studioProbe == "edit") { UpdateStudioLiveEdit(); return; }
            if (_studioProbe == "art") { UpdateStudioArtProbe(); return; }
            if (_studioProbe == "model") { UpdateStudioModelProbe(ref dt); return; }
            var starters = SpellStudioLaw.Starters;
            // The stock-client test needs one normal workshop payload without a
            // second MSUI process consuming its test-live request. Export only.
            if (_studioProbe == "export")
            {
                var name = Environment.GetEnvironmentVariable("MSUI_STUDIO_STARTER");
                if (Environment.GetEnvironmentVariable("MSUI_STUDIO_EXPORT_ALL") == "1")
                {
                    if (_studioStep == 0) OpenSpellStudio();
                    var directory = Directory.CreateDirectory(Path.Combine(CreatorSessionDir, "studio-library"));
                    var item = starters[_studioStep];
                    var path = Path.Combine(directory.FullName, $"{_studioStep + 1:D3}.json");
                    if (File.Exists(path)) throw new IOException("Use a fresh library directory");
                    try
                    {
                        if (!BuildStudio(item.Plan, item.Name)) throw new Exception(_studioMessage);
                        var payload = BuildCreatorSpellEntry(_creatorSpell!, item.Name)
                            ?? throw new Exception(_creatorExportStatus);
                        File.WriteAllText(path, payload.ToJsonString());
                    }
                    catch (Exception ex)
                    {
                        File.WriteAllText(Path.ChangeExtension(path, ".error"), item.Name + Environment.NewLine + ex);
                    }
                    Console.WriteLine($"[studio-probe] {_studioStep + 1}/{starters.Length} {item.Name}");
                    if (++_studioStep == starters.Length)
                    {
                        int errors = directory.GetFiles("*.error").Length;
                        Console.WriteLine($"[studio-probe] {(errors == 0 ? "PASS" : "FAIL")} library export, {errors} errors");
                        _quitRequested = true;
                    }
                    return;
                }
                var starter = starters.Single(s => s.Name == name);
                OpenSpellStudio();
                if (!BuildStudio(starter.Plan, starter.Name)) throw new Exception(_studioMessage);
                var entry = BuildCreatorSpellEntry(_creatorSpell!, starter.Name) ?? throw new Exception(_creatorExportStatus);
                using var output = new StreamWriter(new FileStream(Path.Combine(CreatorSessionDir, "studio-entry.json"),
                    FileMode.CreateNew, FileAccess.Write));
                output.Write(entry.ToJsonString());
                Console.WriteLine($"[studio-probe] PASS exported {starter.Name}");
                _quitRequested = true;
                return;
            }
            // Watch uses the normal frame clock and loops each cast for six seconds.
            // Only the capture modes need fixed simulation steps and framebuffer reads.
            if (_studioProbe is "archive" or "swing-reel" or "visions" or "signatures" or "watch" or "flights" or "watch-flights" or "proof" or "showcase" or "watch-showcase" or "watch-specs" or "tomes" or "watch-tomes" or "basics" or "watch-basics")
            {
                bool watch = _studioProbe.StartsWith("watch", StringComparison.Ordinal);
                bool flights = _studioProbe is "flights" or "watch-flights";
                bool showcase = _studioProbe is "showcase" or "watch-showcase";
                bool specs = _studioProbe == "watch-specs";
                var book = _studioProbe switch
                {
                    "archive" or "tomes" or "watch-tomes" => StudioTomes,
                    "basics" or "watch-basics" => StudioBasics,
                    _ => null
                };
                int frames = showcase || book == StudioTomes ? 120 : book != null ? 96 : flights ? 84 : 60;
                if (StudioTakeFrames > 0 && book == StudioTomes) frames = StudioTakeFrames;
                bool visions = _studioProbe != "swing-reel";
                int takes = book?.Length ?? (showcase ? StudioShowcase.Length : specs ? SpellStudioLaw.Signatures.Length : flights ? SpellStudioLaw.Flights.Length :
                    _studioProbe switch { "swing-reel" => 2, "visions" => 3, _ => StudioTakes.Length });
                if (_studioStep >= takes * frames)
                {
                    Console.WriteLine("[studio-probe] PASS");
                    _quitRequested = true;
                    return;
                }
                if (!watch) dt = 1f / (_studioReel ? 24 : 30);
                if (!watch && visions && _studioStep > 0 && _studioStep % frames == 0 && _studioSettle < 55)
                {
                    if (_studioSettle++ == 0 && _creatorLoopOn) ToggleCreatorLoop();
                    return;
                }
                _studioSettle = 0;
                if (_studioStep == 0)
                {
                    OpenSpellStudio();
                    _uiHidden = true;
                    if (_studioReel && !watch && _audioMixer != null)
                    {
                        // Sounds play in real time while frames advance in fixed steps.
                        // Record each cue against the frame it belongs to and mix it offline.
                        _studioCues = new StreamWriter(Path.Combine(Environment.CurrentDirectory, "studio-cues.tsv")) { AutoFlush = true };
                        string sounds = Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory, "studio-sounds")).FullName;
                        _audioMixer.CaptureTap = (what, voice, r) =>
                        {
                            _studioCues.WriteLine(string.Join('\t', _studioStep, what, voice,
                                r.Category, r.Gain.ToString(System.Globalization.CultureInfo.InvariantCulture),
                                r.Pan.ToString(System.Globalization.CultureInfo.InvariantCulture), r.Looping ? 1 : 0,
                                r.PlaybackFrequency, r.Path));
                            // Keep a copy of each archive sound beside the sheet for the offline mix.
                            if (what != "play" || string.IsNullOrEmpty(r.Path)) return;
                            string copy = Path.Combine(sounds, r.Path.Replace('\\', '_').Replace('/', '_'));
                            if (!File.Exists(copy) && _mpq?.ReadFile(r.Path) is { Length: > 0 } bytes) File.WriteAllBytes(copy, bytes);
                        };
                    }
                }
                if (visions && _studioStep % frames == 0)
                {
                    if (watch && _creatorLoopOn) ToggleCreatorLoop();
                    int take = _studioStep / frames;
                    var sig = showcase ? SpellStudioLaw.Signatures.Single(x => x.Name == StudioShowcase[take])
                        : specs ? SpellStudioLaw.Signatures[take] : null;
                    if (!flights && book == null) StudioPreviewActor(sig == null ? take : sig.Name == "Moonstring" ? 1 :
                        Array.FindIndex(StudioTakes, t => t.Class == sig.Class));
                    if (_studioProbe == "archive")
                    {
                        // Deliberately omit the plan, AimPreviewSketch, Studio volleys
                        // and loose overrides. Read what actually shipped in the MPQ.
                        uint id = uint.Parse(StudioTomes[take], System.Globalization.CultureInfo.InvariantCulture);
                        var info = _spellCatalog.Spells.Single(x => x.Id == id);
                        SelectCreatorSpell(info);
                        var doc = _creatorSpell!;
                        if (doc.Studio != null || doc.Models.Count == 0)
                            throw new Exception($"No archived visual for {id}");
                        if (CreatorMissileTargetGuid() == 0) SpawnCreatorCreature("Practice target", 10912, 0, 11.6f);
                        SetCreatorClockPaused(false);
                        _creatorLoopPrecast = doc.Stages.Precast != 0;
                        _creatorLoopCast = doc.Stages.Cast != 0;
                        _creatorLoopImpactPhase = doc.Stages.Impact != 0;
                        _creatorLoopMissilePhase = !string.IsNullOrEmpty(doc.MissilePath);
                        _creatorLoopChannelHold = doc.Stages.Channel != 0;
                        _creatorLoopStateHold = doc.Stages.State != 0;
                        _creatorLoopAreaHold = false;
                        if (!_creatorLoopOn) ToggleCreatorLoop();
                        Console.WriteLine($"[studio-probe] {id} visual={info.VisualId} models={doc.Models.Count}");
                    }
                    else
                    {
                        var s = book != null ? starters.Single(x => x.Name == book[take]) : flights ? SpellStudioLaw.Flights[take] : starters.First(s => s.Name == (sig?.Name ?? StudioTakes[take].Name));
                        Console.WriteLine($"[studio-probe] {s.Name}");
                        if (_studioRecipe)
                        {
                            if (_studioProbe != "tomes" || !_studioReel || takes != 1 || File.Exists(CreatorSessionPath))
                                throw new Exception("Recipe previews require one isolated reel take.");
                            var request = File.ReadAllText(Path.Combine(CreatorSessionDir, "studio-request.json"));
                            var result = SpellVoiceTools.Invoke(request, null);
                            if (result.Proposal == null || result.Starter != s.Name)
                                throw new Exception("Invalid preview request: " + result.Message);
                            s.Plan = result.Proposal;
                        }
                        if (!BuildStudio(s.Plan, s.Name)) throw new Exception(_studioMessage);
                        if (_studioRecipe)
                        {
                            var entry = BuildCreatorSpellEntry(_creatorSpell!, s.Name) ?? throw new Exception(_creatorExportStatus);
                            var session = LoadCreatorSession();
                            session["spells"]!.AsArray().Add(entry);
                            using var output = new StreamWriter(new FileStream(CreatorSessionPath, FileMode.CreateNew, FileAccess.Write));
                            output.Write(session.ToJsonString());
                        }
                        if (_studioReel && s.Plan.AimRadius == 3 && Environment.GetEnvironmentVariable("MSUI_STUDIO_OFFSET") == s.Name
                            && _controller != null && _entities.TryGet(CreatorMissileTargetGuid(), out var dummy))
                        {
                            // Repeat the same shot on an empty spot beyond the dummy's hit radius.
                            float yaw = _controller.Yaw;
                            var spot = dummy.Position + 5f * new System.Numerics.Vector3(-MathF.Sin(yaw), MathF.Cos(yaw), 0);
                            if (_terrain?.SampleHeight(spot.X,spot.Y) is float height) spot.Z=height;
                            _creatorGroundPoint=spot;
                            Console.WriteLine($"[studio-probe] {s.Name} offset {System.Numerics.Vector3.Distance(dummy.Position,spot)} yd");
                        }
                        else if (_studioReel) _creatorGroundPoint=null;
                    }
                    FrameStudioReel(take);
                    if (watch)
                    {
                        _studioAt = NowSeconds() + 6;
                        _studioStep += frames;
                        return;
                    }
                }
                else if (!visions && _studioStep is 0 or 60)
                {
                    var h = starters.First(s => s.Name == "Stormcarver");
                    var swing = _studioStep == 0 ? h.Plan : h.Plan with { Path = World.Units.SpellFlightPath.Sweep };
                    if (!BuildStudio(swing, h.Name)) throw new Exception(_studioMessage);
                    FrameStudio();
                }
                string prefix = _studioProbe switch { "swing-reel" => "reel", "visions" => "vision",
                    "signatures" => "sig", "flights" => "flight", "showcase" => "show", "tomes" => "tome", "basics" => "basic", _ => "proof" };
                if (_studioReel && !watch)
                    ArmGameplayDumpNamed($"studio-reel-{_studioStep:D5}");
                else if (_studioProbe != "proof" || _studioStep % 60 is 12 or 20 or 26 or 33)
                    ArmGameplayDumpNamed($"studio-{prefix}{_studioStep:D3}");
                _studioStep++;
                return;
            }
            double wait = .32;
            switch (_studioStep)
            {
                case 0:
                    OpenSpellStudio();
                    if (_studioProbe == "hammer") _studioStep = 38;
                    if (_studioProbe == "side") _studioStep = 54;
                    if (_studioProbe == "voice") _studioStep = 68;
                    wait = 1;
                    break;
                case 1:
                    ArmGameplayDumpNamed("studio-start");
                    break;
                case 2:
                    foreach (var (name, _, p) in starters)
                    {
                        if (!BuildStudio(p, name)) throw new Exception(name + " " + _studioMessage);
                        var entry = BuildCreatorSpellEntry(_creatorSpell!, name);
                        if (entry?["design"]?["studio"] == null) throw new Exception(name + " missing design " + _creatorExportStatus);
                        string result = OpenCreatorSessionEntry(JsonNode.Parse(entry.ToJsonString())!.AsObject());
                        if (_creatorSpell?.Studio != p || result.Contains("missing") ||
                            BuildCreatorSpellEntry(_creatorSpell!, name)?["design"]?["studio"] == null)
                            throw new Exception(name + " " + result);
                        if (p.AimRadius != 0 && (_creatorSpell.Rules is not { Deferred:true } rules ||
                            !rules.GroundTargeted || rules.Points(1)!=(p.AimDamage,p.AimDamage) ||
                            SpellRuleTablesLoaded?.Radii[(uint)rules.GetInt("effectRadiusIndex1")].Yards!=p.AimRadius))
                            throw new Exception(name + " lost ground targeting, damage or radius");
                        if (p.Armour && InfusionLaw.Armour(CreatorComposedProcs(_creatorSpell.Composition[SpellStage.State])) != p.Palette)
                            throw new Exception(name + " lost the body contour");
                        if (p.Imbue || p.Strands != 0 || p.Ray.Active)
                        {
                            var stage = p.Imbue ? SpellStage.State : SpellStage.Cast;
                            var lanes = CreatorProcLanesJson(_creatorSpell.Composition[stage]);
                            if (lanes == null || lanes[0]?["type"]?.GetValue<int>() != (p.Imbue ? 8 : 12) ||
                                lanes[0]?["params"]?[1]?.GetValue<float>() != (p.Imbue ? 20.125f : p.Ray.Active ? 1 : p.Strands) ||
                                p.Ray.Active && lanes[0]?["params"]?[3]?.GetValue<float>() != p.Ray.Tag ||
                                !JsonNode.DeepEquals(entry["composition"]?[CreatorStageName(stage)]?["charProcs"], lanes))
                                throw new Exception(name + " changed its visual lanes");
                        }
                        Console.WriteLine("[studio-probe] " + result);
                    }
                    var first = starters[0];
                    if (!BuildStudio(first.Plan, first.Name) || !BuildStudio(first.Plan with { Fins = 6 }))
                        throw new Exception(_studioMessage);
                    UndoCreatorDesign();
                    if (_creatorSpell?.Studio?.Fins != 4) throw new Exception("undo");
                    RedoCreatorDesign();
                    if (_creatorSpell?.Studio?.Fins != 6) throw new Exception("redo");
                    UndoCreatorDesign();
                    FrameStudio();
                    _studioPage = 1;
                    wait = .85;
                    break;
                case 3: ArmGameplayDumpNamed("studio-sequence"); break;
                case 4: _studioPage = 2; _studioPart = 2; wait = .56; break;
                case 5: case 6: case 7:
                    ArmGameplayDumpNamed($"studio-orb{_studioStep}"); break;
                case 8: _studioPage = 3; _studioFine = true; break;
                case 9: ArmGameplayDumpNamed("studio-finish"); break;
                case 10: _studioFine = false; BuildStudio(starters[1].Plan, starters[1].Name); wait = .53; break;
                case 11: ArmGameplayDumpNamed("studio-smash"); break;
                case 12: ArmGameplayDumpNamed("studio-shockwave"); break;
                case 13: BuildStudio(starters[2].Plan, starters[2].Name); _studioPage = 1; wait = 1.65; break;
                case 14: ArmGameplayDumpNamed("studio-channel"); break;
                case 15: BuildStudio(starters[3].Plan, starters[3].Name); _studioPage = 2; wait = 2.08; break;
                case 16: ArmGameplayDumpNamed("studio-comet"); break;
                case 17:
                    BuildStudio(starters[0].Plan with { Core = 2, Satellite = 2, Palette = 2, Lightning = false }, "Fire");
                    wait = 2.15;
                    break;
                case 18: ArmGameplayDumpNamed("studio-fire"); break;
                case 19:
                    if (!BuildStudio(starters[0].Plan with { Core = 3, Fins = 6, Palette = 6 }, "Twilight"))
                        throw new Exception(_studioMessage);
                    wait = 2.12;
                    break;
                case 20: ArmGameplayDumpNamed("studio-dusk"); break;
                case 21: case 23:
                    _studioFine = true;
                    var dial = starters[0].Plan with { Intensity = _studioStep == 21 ? .5f : 1.4f };
                    if (!BuildStudio(dial)) throw new Exception(_studioMessage);
                    wait = 2.12;
                    break;
                case 22: ArmGameplayDumpNamed("studio-quiet"); break;
                case 24: ArmGameplayDumpNamed("studio-bright"); break;
                case 25:
                    _studioOpen = false;
                    _creatorSpell!.MissileScale = 1.4f;
                    CommitDesignIfChanged(_creatorSpell);
                    if (_creatorSpell.Studio != null) throw new Exception("Stale recipe after manual edit");
                    UndoCreatorDesign();
                    if (_creatorSpell?.Studio?.Intensity != 1.4f) throw new Exception("Restore recipe");
                    break;
                case 26:
                    OpenSpellStudio();
                    _studioPage = 0;
                    _studioShelf = 1;
                    break;
                case 27: ArmGameplayDumpNamed("studio-hunter"); break;
                case 28:
                    if (!BuildStudio(starters[8].Plan, starters[8].Name)) throw new Exception(_studioMessage);
                    _studioPage = 1;
                    wait = .39;
                    break;
                case 29: ArmGameplayDumpNamed("studio-hook"); wait = .25; break;
                case 30:
                    ArmGameplayDumpNamed("studio-return");
                    break;
                case 31:
                    var storm = starters.First(s => s.Name == "Frozen caldera");
                    if (!BuildStudio(storm.Plan, storm.Name)) throw new Exception(_studioMessage);
                    _creatorGroundPickArmed = true;
                    var screen = _window.FramebufferSize * new System.Numerics.Vector2(.65f, .585f);
                    if (!HandleCreatorGroundPickClick(new Engine.WorldMouseClick(Silk.NET.Input.MouseButton.Left, screen)) ||
                        _creatorGroundPoint == null || CreatorAreaPosition() != _creatorGroundPoint.Value)
                        throw new Exception("Pick a ground point");
                    wait = .34;
                    break;
                case 32: ArmGameplayDumpNamed("studio-frost"); wait = 1.45; break;
                case 33:
                    if (_studioChannel != 10) throw new Exception("Ground channel");
                    ArmGameplayDumpNamed("studio-storm");
                    break;
                case 34:
                    _creatorGroundPoint = null;
                    var lob = starters.First(s => s.Name == "Thunderhead");
                    if (!BuildStudio(lob.Plan, lob.Name)) throw new Exception(_studioMessage);
                    wait = 1.46;
                    break;
                case 35: ArmGameplayDumpNamed("studio-lob"); wait = 1.45; break;
                case 36:
                    if (_studioChannel != 16914) throw new Exception("Delayed ground channel");
                    ArmGameplayDumpNamed("studio-hurricane");
                    break;
                case 37:
                    var fire = starters.First(s => s.Name == "Infernal breach");
                    if (!BuildStudio(fire.Plan, fire.Name)) throw new Exception(_studioMessage);
                    wait = 1.48;
                    break;
                case 38:
                    if (_studioChannel != 5740) throw new Exception("Rain of Fire");
                    ArmGameplayDumpNamed("studio-rain");
                    break;
                case 39: case 47:
                    var hammer = starters.First(s => s.Name == "Stormcarver");
                    var plan = _studioStep == 39 ? hammer.Plan : hammer.Plan with { Path = World.Units.SpellFlightPath.Sweep };
                    if (!BuildStudio(plan, hammer.Name)) throw new Exception(_studioMessage);
                    FrameStudio();
                    _studioPage = 2;
                    _studioPart = 1;
                    _swingStarted = SpellClockNow;
                    wait = .01;
                    break;
                case >= 40 and <= 45:
                case >= 48 and <= 53:
                    // PNG readback can stall the frame. Wait for actual missile progress
                    // instead of sampling by wall time and missing the downswing.
                    int frame = (_studioStep - 40) % 8;
                    var fx = _spellEffects.Snapshot(403, SpellClockNow, SpellEffectUnitPose);
                    var head = fx.FirstOrDefault(f => f.Missile);
                    float[] marks = [.08f, .27f, .48f, .69f, .89f];
                    if (SpellClockNow - _swingStarted > 2.2) throw new Exception("Missing swing frame " + frame);
                    if (frame < 5 && (!head.Missile || head.Progress < marks[frame])) return;
                    if (frame == 5 && (!head.Missile || head.Progress < 1 || !fx.Any(f => f.Stage == "IMPACT"))) return;
                    Console.WriteLine($"[studio-probe] swing {_studioStep} t={SpellClockNow - _swingStarted:F2} progress={head.Progress:F2} position={head.Position}");
                    ArmGameplayDumpNamed($"studio-hammer{_studioStep}");
                    wait = frame == 5 ? .34 : .001;
                    break;
                case 46: case 54:
                    ArmGameplayDumpNamed($"studio-hammer{_studioStep}");
                    break;
                case 55 or 57 when _studioProbe is "1" or "side":
                    bool bow = _studioStep == 57;
                    var shot = starters.First(s => s.Name == (bow ? "Moonstring" : "Starforge"));
                    var right = shot.Plan with { Path = bow ? SpellFlightPath.BowRight : SpellFlightPath.ForgeRight };
                    if (!BuildStudio(right, shot.Name)) throw new Exception(_studioMessage);
                    FrameStudio();
                    _studioPage = 2;
                    _studioPart = 1;
                    wait = .4;
                    break;
                case 56 or 58:
                    ArmGameplayDumpNamed($"studio-right{_studioStep}");
                    break;
                case 59:
                    _studioPage = 0;
                    _studioShelf = 3;
                    break;
                case 60:
                    ArmGameplayDumpNamed("studio-signatures");
                    break;
                case 61:
                    _studioShelf = 4;
                    _studioBook = 1;
                    break;
                case 62: ArmGameplayDumpNamed("studio-tomes"); break;
                case 63:
                    _studioShelf = 5;
                    break;
                case 64: ArmGameplayDumpNamed("studio-basics"); break;
                case 65:
                    _studioHoldCharge = true;
                    var charge = starters.Single(s => s.Name == "Infuse");
                    if (!BuildStudio(charge.Plan, charge.Name)) throw new Exception(_studioMessage);
                    _studioPage = 1;
                    wait = .8;
                    break;
                case 66:
                    if (_character?.InfusionPalette != 0 || _studioPracticeTarget == 0 ||
                        _studioChargedUntil - SpellClockNow is < 17 or > 20) throw new Exception("Charge not armed");
                    ArmGameplayDumpNamed("studio-charge");
                    _studioStrikeAt = SpellClockNow;
                    wait = .84;
                    break;
                case 67:
                    if (_character?.InfusionPalette != null || _studioChargedUntil != 0)
                        throw new Exception("Charge not spent");
                    PlayStudio(_creatorSpell!);
                    wait = .75;
                    break;
                case 68:
                    if (_studioChargedUntil <= 0) throw new Exception("Charge not rearmed");
                    UpdateStudioInfusion(_studioChargedUntil);
                    if (_studioPracticeTarget != 0 || _character?.InfusionPalette != null || _creatorLoopOn)
                        throw new Exception("Charge did not expire");
                    break;
                case 69 when _studioProbe == "voice":
                    ToggleStudioVoice();
                    _voiceDraft.Replace(_voiceDraft.Id,"A giant sword that grows as my character swings it toward the enemy");
                    break;
                case 70 when _studioProbe == "voice":
                    if (_creatorSpell != null || _voiceProposal?.Starter != "Dawnbreaker")
                        throw new Exception("Unexpected result while transcribing");
                    ArmGameplayDumpNamed("studio-voice-draft");
                    break;
                case 71 when _studioProbe == "voice":
                    if (!SendStudioVoice() || _creatorSpell?.Studio is not { Blade:true, Size:1.9f })
                        throw new Exception("Initial voice build " + _studioMessage + _voiceFeedback);
                    _voiceDraft.Replace(_voiceDraft.Id,"Make it icy, swing horizontally and shatter on impact");
                    wait = .55;
                    break;
                case 72 when _studioProbe == "voice":
                    ArmGameplayDumpNamed("studio-voice-edit");
                    break;
                case 73 when _studioProbe == "voice":
                    if (!SendStudioVoice() || _creatorSpell?.Studio is not { Blade:true, Size:1.9f, Palette:4,
                        Burst:6, Path:SpellFlightPath.Sweep } || _designUndo.Count != 1)
                        throw new Exception("Voice patch did not apply in one step " + _studioMessage);
                    wait = .56;
                    break;
                case 74 when _studioProbe == "voice":
                    ArmGameplayDumpNamed("studio-voice-cast");
                    break;
                case 75 when _studioProbe == "voice":
                    var before = _creatorSpell!.Studio;
                    _voiceDraft.Replace(_voiceDraft.Id,"{\"name\":\"preview_spell\",\"arguments\":{\"strands\":\"4\"}}");
                    if (SendStudioVoice() || _creatorSpell.Studio != before || _voiceDraft.Text == "" || _designUndo.Count != 1)
                        throw new Exception("Incompatible patch changed the draft");
                    _voiceDraft.Replace(_voiceDraft.Id,"Undo that");
                    if (!SendStudioVoice() || _creatorSpell?.Studio !=
                        starters.Single(s => s.Name == "Dawnbreaker").Plan with { Size = 1.9f })
                        throw new Exception("Voice undo");
                    _voiceDraft.Replace(_voiceDraft.Id,"Redo");
                    if (!SendStudioVoice() || _creatorSpell?.Studio != before) throw new Exception("Voice redo");
                    ToggleStudioVoice();
                    break;
                default:
                    Console.WriteLine("[studio-probe] PASS");
                    _quitRequested = true;
                    return;
            }
            _studioAt = NowSeconds() + wait;
            _studioStep++;
        }
        catch (Exception e)
        {
            Console.WriteLine($"[studio-probe] FAIL {e}");
            _quitRequested = true;
        }
    }
}
