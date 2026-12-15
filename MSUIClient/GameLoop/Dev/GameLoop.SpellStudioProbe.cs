using System.Text.Json.Nodes;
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

    // Isolated offline proof. Round trip through the actual session payload in memory.
    private void UpdateStudioProbe(ref float dt)
    {
        if (_studioProbe is not ("1" or "hammer" or "swing-reel" or "visions" or "side" or "signatures" or "watch" or "flights" or "watch-flights" or "proof" or "export")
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
            var starters = SpellStudioLaw.Starters;
            // The stock-client test needs one normal workshop payload without a
            // second MSUI process consuming its test-live request. Export only.
            if (_studioProbe == "export")
            {
                var name = Environment.GetEnvironmentVariable("MSUI_STUDIO_STARTER");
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
            if (_studioProbe is "swing-reel" or "visions" or "signatures" or "watch" or "flights" or "watch-flights" or "proof")
            {
                bool watch = _studioProbe is "watch" or "watch-flights";
                bool flights = _studioProbe is "flights" or "watch-flights";
                int frames = flights ? 84 : 60;
                bool visions = _studioProbe != "swing-reel";
                int takes = flights ? SpellStudioLaw.Flights.Length :
                    _studioProbe switch { "swing-reel" => 2, "visions" => 3, _ => StudioTakes.Length };
                if (_studioStep >= takes * frames)
                {
                    Console.WriteLine("[studio-probe] PASS");
                    _quitRequested = true;
                    return;
                }
                if (!watch) dt = 1f / 30;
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
                }
                if (visions && _studioStep % frames == 0)
                {
                    if (watch && _creatorLoopOn) ToggleCreatorLoop();
                    int take = _studioStep / frames;
                    if (!flights) StudioPreviewActor(take);
                    var s = flights ? SpellStudioLaw.Flights[take] : starters.First(s => s.Name == StudioTakes[take].Name);
                    Console.WriteLine($"[studio-probe] {s.Name}");
                    if (!BuildStudio(s.Plan, s.Name)) throw new Exception(_studioMessage);
                    FrameStudio();
                    if (watch)
                    {
                        _studioAt = NowSeconds() + 6;
                        _studioStep += frames;
                        return;
                    }
                }
                else if (_studioStep is 0 or 60)
                {
                    var h = starters.First(s => s.Name == "Stormcarver");
                    var swing = _studioStep == 0 ? h.Plan : h.Plan with { Path = World.Units.SpellFlightPath.Sweep };
                    if (!BuildStudio(swing, h.Name)) throw new Exception(_studioMessage);
                    FrameStudio();
                }
                string prefix = _studioProbe switch { "swing-reel" => "reel", "visions" => "vision",
                    "signatures" => "sig", "flights" => "flight", _ => "proof" };
                if (_studioProbe != "proof" || _studioStep % 60 is 12 or 20 or 26 or 33)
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
