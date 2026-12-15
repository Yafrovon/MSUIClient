using System.Numerics;
using System.Text.Json.Nodes;
using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.World.Units;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private int _studioPage, _studioPart, _studioOffset;
    private string _studioSearch = "";
    private string? _studioReplace;
    private StudioPlan? _studioClean;
    private string? _studioPending;
    private int _studioShelf, _studioTheme;
    private bool _studioSlow;
    private bool _studioFine;
    private bool _studioFlights;
    private static readonly string[] StudioRouteNames = SpellStudioLaw.Routes.Select(r => r.Label).ToArray();
    private static readonly string[] StudioPaceNames = ["Auto", "Steady", "Speed up", "Slow down", "Bell curve", "Pounce"];
    private string? _studioDrag;
    private float _studioDragValue;
    private List<string>? _studioSaved;
    private (SpellStage? Stage, string Query, SpellCatalog Spells, SpellVisualCatalog Visuals)? _studioFilter;
    private SpellInfo[] _studioLooks = [];
    private static readonly string[] StudioSurfaceNames = Enum.GetNames<Creator.Sketch.SketchSurface>();

    private string StudioName(uint id) => id == 0 ? "Moon orb" :
        _spellCatalog?.TryGet(id, out var s) == true ? s.Name : "Unavailable";

    private static void StudioHeading(string title)
    {
        ImGui.Spacing();
        ImGui.TextColored(SpellIdeGold, title);
    }

    private static bool StudioButton(string label, bool selected, float width = 0)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, selected ? new Vector4(.44f,.30f,.13f,1) : new Vector4(.16f,.16f,.19f,1));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(.46f,.36f,.20f,1));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(.58f,.39f,.13f,1));
        bool click = ImGui.Button(label, new Vector2(width, ImGui.GetFrameHeight() * 1.18f));
        ImGui.PopStyleColor(3);
        return click;
    }

    private static int StudioRow(string id, int current, params string[] choices)
    {
        ImGui.PushID(id);
        float gap = ImGui.GetStyle().ItemSpacing.X;
        float w = ImGui.GetContentRegionAvail().X;
        int columns = choices.Length;
        float min = choices.Max(x => ImGui.CalcTextSize(x).X) + 16;
        while (columns > 1 && ((w + gap) / columns < min + gap || choices.Length % columns != 0)) columns--;
        int picked = current;
        for (int i = 0; i < choices.Length; i++)
        {
            if (i % columns != 0) ImGui.SameLine();
            if (StudioButton(choices[i], current == i, (w + gap) / columns - gap)) picked = i;
        }
        ImGui.PopID();
        return picked;
    }

    private bool StudioCard(string key, uint spell, string title, string detail, Vector3 accent, bool active = false,
        bool compact = false)
    {
        float f = ImGui.GetFontSize(), h = (detail.Length == 0 ? 1.94f : compact ? 2.61f : 3.35f) * f;
        bool click = ImGui.InvisibleButton("##" + key, new Vector2(ImGui.GetContentRegionAvail().X, h));
        var a = ImGui.GetItemRectMin();
        var b = ImGui.GetItemRectMax();
        bool hover = ImGui.IsItemHovered();
        var dl = ImGui.GetWindowDrawList();
        uint colour = ImGui.ColorConvertFloat4ToU32(new Vector4(accent, 1));
        dl.AddRectFilled(a, b, hover ? 0xff39343a : active ? 0xff253244 : 0xff211f20, 4);
        dl.AddRectFilled(a, new(a.X + 4, b.Y), colour, 2);
        if (hover || active) dl.AddRect(a, b, colour, 4);
        if (_spellCatalog?.TryGet(spell, out var s) == true && s.IconPath.Length > 0 &&
            _gameplayArt?.Handle(s.IconPath) is > 0 and var icon)
            dl.AddImageRounded((nint)icon, a + new Vector2(.55f,.3f) * f, a + new Vector2(h - .05f*f, h - .3f*f),
                new Vector2(.06f), new Vector2(.94f), 0xffffffff, 4);
        var at = a + new Vector2(h + f * .43f, (compact ? .21f : .48f) * f);
        dl.PushClipRect(a, b, true);
        dl.AddText(at, active ? VanillaGold : 0xffe2eafa, title);
        if (detail.Length > 0)
        {
            float scale = Math.Clamp((b.X - at.X - 8) / Math.Max(1, ImGui.CalcTextSize(detail).X), .8f, 1f);
            dl.AddText(ImGui.GetFont(), f * scale, at + new Vector2(0, (compact ? 1.13f : 1.31f)*f), 0xffb0b7c3, detail);
        }
        dl.PopClipRect();
        if (hover && ImGui.CalcTextSize(detail).X > b.X - at.X) ImGui.SetTooltip(detail);
        return click;
    }

    private void DrawSpellStudio()
    {
        if (_uiHidden) return;
        var display = ImGui.GetIO().DisplaySize;
        float width = Math.Min(display.X - 16, Math.Clamp(465 * CreatorTextScale, 370, MathF.Max(370, display.X * .4f)));
        _creatorSidebarRight = width + 8;
        if (BeginSpellIdeWindow("##spell-studio", new Vector2(8, 8), new Vector2(width, display.Y - 16),
            ImGuiCond.Always, ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove, .45f))
        {
            float f = ImGui.GetFontSize();
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(.42f, .39f) * f);
            ImGui.TextColored(SpellIdeGold, "SPELL STUDIO");
            ImGui.SameLine();
            if (ImGui.SmallButton("Advanced workshop"))
            {
                _creatorGroundPickArmed = false;
                _studioOpen = false;
                _spellIdeHidden = _spellIdeInspectorHidden = false;
                SpellIdeSelect(new SpellIdeSelection(SpellIdeKind.Spell));
            }
            ImGui.SameLine();
            if (ImGui.SmallButton("Close"))
            {
                _creatorGroundPickArmed = false;
                _studioOpen = false;
                _creatorPanel = CreatorPanel.None;
                if (_creatorLoopOn) ToggleCreatorLoop();
            }
            var doc = _creatorSpell;
            var p = doc?.Studio;
            if (doc?.DesignId != _studioPlayingDesign) p = null;
            if (p != null && doc != null)
            {
                int page = StudioRow("pages", _studioPage, "Starters", "Sequence", "Art", "Finish");
                if (page != _studioPage)
                {
                    _studioPending = null;
                    _studioFine = false;
                    _creatorGroundPickArmed = false;
                }
                _studioPage = page;
                string action = p.Swing ? "Swing" : p.Projected ? "Conjure" : p.Dash ? "Dash" : p.Ground ? "Land" : p.Ward ? "Shield" :
                    p.Projectile ? "Fly" : p.Source == 2050 ? "Heal" : "Strike";
                string opening = p.CastMs == 0 ? "Instant" : $"Gather {p.CastMs / 1000f:0.#}s";
                string after = p.After != 0 ? "  >  " + StudioName(p.After) : p.Linger ? "  >  Storm" : "";
                ImGui.TextColored(SpellIdeGold, $"{opening}  >  {action}{after}");
                if (_studioPage != 0)
                {
                    if (ImGui.GetWindowPos().X + ImGui.GetWindowWidth() - ImGui.GetItemRectMax().X >
                        ImGui.CalcTextSize("Fine tune").X + 2 * f) ImGui.SameLine();
                    if (ImGui.SmallButton(_studioFine ? "< Back" : "Fine tune"))
                    {
                        _studioFine = !_studioFine;
                        _creatorGroundPickArmed = false;
                    }
                }
                if (StudioButton(_creatorLoopOn ? "Stop" : "Play", _creatorLoopOn))
                {
                    if (_creatorLoopOn) ToggleCreatorLoop(); else PlayStudio(doc);
                }
                ImGui.SameLine();
                if (StudioButton("Replay", false)) PlayStudio(doc);
                ImGui.SameLine();
                ImGui.BeginDisabled(!CanUndoDesign);
                if (StudioButton("Undo", false)) UndoCreatorDesign();
                ImGui.EndDisabled();
                ImGui.SameLine();
                ImGui.BeginDisabled(!CanRedoDesign);
                if (StudioButton("Redo", false)) RedoCreatorDesign();
                ImGui.EndDisabled();
                ImGui.SameLine();
                if (StudioButton("Frame", false)) FrameStudio();
                if (ImGui.GetContentRegionAvail().X > 0 && ImGui.GetWindowWidth() - ImGui.GetItemRectMax().X > 90)
                    ImGui.SameLine();
                if (StudioButton("Slow", _studioSlow)) _studioSlow = !_studioSlow;
                ImGui.Separator();
            }
            else _studioPage = 0;
            if (_studioMessage.Length > 0) ImGui.TextWrapped(_studioMessage);
            ImGui.BeginChild($"##studio-page{_studioPage}-{_studioFine}", Vector2.Zero, false);
            if (_studioPage == 0 || p == null) DrawStudioStarters();
            else if (ReferenceEquals(doc, _creatorSpell))
            {
                var next = _studioFine ? DrawStudioDials(p) : _studioPage switch
                {
                    1 => DrawStudioSequence(p),
                    2 => DrawStudioArt(p),
                    _ => DrawStudioFinish(p)
                };
                if (next != p) BuildStudio(next);
                if (!_studioFine && _studioPage < 3)
                {
                    ImGui.Spacing();
                    if (StudioButton(_studioPage == 1 ? "Next   >   Choose the art" : "Next   >   Finish and save",
                        true, -1)) _studioPage++;
                }
            }
            ImGui.EndChild();
            ImGui.PopStyleVar();
        }
        EndSpellIdeWindow();
    }

    private void FrameStudio()
    {
        if (_window?.Camera is not { } cam) return;
        var spell = _creatorSpell?.Studio;
        cam.OrbitYaw = spell?.Swing == true && spell.Axe ? 1.22f : .94f;
        cam.Pitch = spell?.Swing == true ? .29f : .24f;
        cam.Distance = spell?.Swing == true ? (spell.Axe ? 15.5f : 12.5f) : 8.5f;
        if (spell is { Orb: true, Path: >= SpellFlightPath.Zigzag })
        {
            bool high = spell.Path == SpellFlightPath.Skyfall;
            cam.OrbitYaw = high || spell.Path == SpellFlightPath.Ricochet ? 1.19f : .94f;
            cam.Pitch = high ? .12f : spell.Path == SpellFlightPath.Zigzag ? .56f : .35f;
            cam.Distance = high ? 12.5f : 10.4f;
        }
        if (spell?.Projected == true && !SpellMissileLaw.IsHunter(spell.Path))
        {
            cam.OrbitYaw = spell.Path == SpellFlightPath.Wings ? .78f : .62f;
            cam.Pitch = .17f;
            cam.Distance = spell.Path == SpellFlightPath.Wings ? 11.95f : 10.9f;
        }
        else if (spell?.Projected == true && SpellMissileLaw.IsAbove(spell.Path))
        {
            cam.OrbitYaw = 1.45f;
            cam.Pitch = .21f;
            cam.Distance = spell.Bow ? 10.7f : 9.7f;
        }
        else if (spell?.Projected == true)
        {
            bool left = SpellMissileLaw.OnLeft(spell.Path);
            cam.OrbitYaw = left ? 1.46f : spell.Bow ? 1.26f : 1.47f;
            cam.Pitch = left ? .31f : spell.Bow ? .18f : -.08f;
            cam.Distance = left ? (spell.Bow ? 9.65f : 9.4f) : (spell.Bow ? 11.7f : 9.9f);
        }
    }

    // A slider drag is one edit. Don't tear down the running spell, compile a new M2
    // or push undo while the pointer is still moving.
    private float StudioDial(string name, float value, int min, int max)
    {
        float percent = _studioDrag == name ? _studioDragValue : value * 100;
        ImGui.PushID(name);
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X * .56f);
        if (ImGui.SliderFloat(name, ref percent, min, max, "%.0f%%", ImGuiSliderFlags.AlwaysClamp))
        {
            _studioDrag = name;
            _studioDragValue = percent;
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            value = Math.Clamp(percent, min, max) / 100;
            _studioDrag = null;
        }
        ImGui.PopID();
        return value;
    }

    private StudioPlan DrawStudioDials(StudioPlan p)
    {
        StudioHeading("Fine tune");
        ImGui.TextWrapped("Release a slider to replay. These controls change the look without changing damage or range.");
        StudioHeading("Whole spell");
        p = p with
        {
            Intensity = StudioDial("Intensity", p.Intensity, 25, 175),
            Scatter = StudioDial("Spark density", p.Scatter, 10, 200)
        };
        if (p.CustomFlight || p.Projected)
        {
            StudioHeading(p.Swing || p.Projected ? "Conjuration" : "In flight");
            p = p with { Halo = StudioDial("Glow", p.Halo, 0, 200) };
            if (p.Orb && p.Path != SpellFlightPath.Straight)
            {
                string label = p.Path switch
                {
                    SpellFlightPath.Skyfall or SpellFlightPath.Lob => "Arc height",
                    SpellFlightPath.Ricochet => "Bounce height",
                    SpellFlightPath.Slingshot => "Sling radius",
                    SpellFlightPath.Convergence => "Split width",
                    _ => "Bend width"
                };
                p = p with { Bend = (int)MathF.Round(100 * StudioDial(label, p.Bend / 100f, 40, 160)) };
            }
            if (p.Orb && (p.Pace == SpellFlightPace.Auto ? SpellMissileLaw.DefaultPace(p.Path) : p.Pace) != SpellFlightPace.Steady)
                p = p with { Strength = (int)MathF.Round(100 * StudioDial("Timing effect", p.Strength / 100f, 0, 100)) };
            if (p.Orb && p.Fins > 0) p = p with { Orbit = StudioDial("Orbit width", p.Orbit, 60, 175) };
            if (p.CustomFlight && p.Trail) p = p with { Wake = StudioDial("Trail length", p.Wake, 40, 180) };
        }
        if (!p.Ward && p.Burst != 0)
        {
            StudioHeading("On impact");
            p = p with
            {
                Reach = StudioDial("Burst width", p.Reach, 50, 190),
                Afterglow = StudioDial("Fade time", p.Afterglow, 50, 175)
            };
        }
        ImGui.Spacing();
        if (StudioButton("Reset these sliders", false, -1)) p = p.ResetDials();
        if (StudioButton("Back to the spell", true, -1)) _studioFine = false;
        StudioHeading("Individual pieces");
        ImGui.TextWrapped("Advanced workshop opens the same spell. Save a guided copy before making detailed edits.");
        if (StudioButton("Open advanced workshop", false, -1))
        {
            _studioOpen = false;
            _spellIdeHidden = _spellIdeInspectorHidden = false;
            _sketchOpen = p.CustomFlight || p.Projected || p.Burst != 0;
            _sketchStage = p.CustomFlight || p.Projected ? SpellStage.Cast : SpellStage.Impact;
            _sketchSelected = 0;
            _sketchSlot = 2;
        }
        return p;
    }

    private bool StudioCanSwitch(string name, bool clicked)
    {
        if (clicked)
        {
            if (_creatorSpell == null || (_creatorSpell.Studio is { } plan && plan == _studioClean &&
                _studioPlayingDesign == _creatorSpell.DesignId && CaptureCreatorDesign(_creatorSpell)["studio"] != null))
                return true;
            _studioPending = name;
        }
        if (_studioPending != name) return false;
        ImGui.TextWrapped("Opening this spell will discard the current draft and its undo history.");
        if (StudioButton("Keep draft", false)) _studioPending = null;
        ImGui.SameLine();
        return StudioButton("Discard and open", true);
    }

    private void DrawStudioStarters()
    {
        int shelf = StudioRow("shelf", _studioShelf, "Featured", "By class", "My spells", "Signatures");
        if (shelf != _studioShelf) _studioPending = null;
        _studioShelf = shelf;
        if (_studioShelf == 2)
        {
            StudioHeading("Saved in this session");
            _studioSaved ??= (LoadCreatorSession()["spells"] as JsonArray)?
                .Where(s => s?["design"]?["studio"] != null)
                .Select(s => s!["tempName"]!.GetValue<string>()).ToList() ?? [];
            if (_studioSaved.Count == 0) ImGui.TextWrapped("Save a design on Finish to find it here.");
            foreach (string name in _studioSaved)
            {
                if (!StudioCanSwitch(name, StudioButton(name, false, -1))) continue;
                var spells = LoadCreatorSession()["spells"]!.AsArray();
                int index = IndexOfSessionSpell(spells, name);
                if (index >= 0 && spells[index] is JsonObject entry)
                {
                    _studioMessage = OpenCreatorSessionEntry(entry);
                    if (_creatorSpell is { Studio: not null } doc)
                    {
                        _studioClean = doc.Studio;
                        PlayStudio(doc);
                        FrameStudio();
                        _studioPage = 1;
                        _studioMessage = "";
                    }
                }
                break;
            }
            return;
        }
        var starters = SpellStudioLaw.Highlights;
        if (_studioShelf == 3)
        {
            ImGui.TextWrapped("For Moonstring, choose By class > Hunter.");
            starters = SpellStudioLaw.Signatures;
        }
        else if (_studioShelf == 1)
        {
            StudioHeading("Choose a class style");
            int theme = StudioRow("theme", _studioTheme, SpellStudioLaw.Themes);
            if (theme != _studioTheme) _studioPending = null;
            _studioTheme = theme;
            ImGui.TextWrapped("These are themes. Sequence shows the actual spell rules and targeting.");
            starters = SpellStudioLaw.ByClass[SpellStudioLaw.Themes[theme]];
        }
        else
        {
            bool flights = StudioRow("featured", _studioFlights ? 1 : 0, "Essentials", "New flights") == 1;
            if (flights != _studioFlights) _studioPending = null;
            _studioFlights = flights;
            if (flights) starters = SpellStudioLaw.Flights;
            ImGui.TextWrapped(flights ? "Choose a cast. Mix its path and timing under Sequence. Each shot hits once."
                : "Each plays in the world. Change how it works, borrow art from another spell or shape your own.");
        }
        if (_creatorSpell != null) ImGui.TextDisabled("A new starter replaces the open draft.");
        for (int i = 0; i < starters.Length; i++)
        {
            var (name, detail, plan) = starters[i];
            string title = _studioShelf == 3 ? $"{SpellStudioLaw.Themes[i]}   /   {name}" : name;
            if (!StudioCanSwitch(name, StudioCard(name, plan.Ward ? plan.Hit : plan.Ground && plan.Channel ? plan.After : plan.Release,
                title, detail, SpellStudioLaw.Colours[plan.Palette].Main, compact: _studioShelf == 3))) continue;
            if (BuildStudio(plan, name))
            {
                _studioPage = 1;
                _studioPart = _studioOffset = 0;
                _studioSearch = "";
                FrameStudio();
            }
            break;
        }
    }

    private StudioPlan DrawStudioSequence(StudioPlan p)
    {
        StudioHeading("How does it reach the target?");
        uint[] sources = [403, 1906, 13900, 585, 2050, 324];
        int delivery = StudioRow("delivery", Array.IndexOf(sources, p.Source), "Bolt", "Dash", "Ground", "Strike", "Heal", "Ward");
        if (sources[delivery] != p.Source)
        {
            var next = SpellStudioLaw.Starters.First(s => s.Plan.Source == sources[delivery]).Plan;
            return next with { Palette = p.Palette, Fins = p.Fins, Spin = p.Spin, Trail = p.Trail,
                Lightning = p.Lightning, Size = p.Size, HitSize = p.HitSize, Core = p.Core, Satellite = p.Satellite,
                Intensity = p.Intensity, Scatter = p.Scatter, Halo = p.Halo, Orbit = p.Orbit,
                Wake = p.Wake, Reach = p.Reach, Afterglow = p.Afterglow, Blade = p.Blade, Axe = p.Axe,
                Pace = p.Pace, Bend = p.Bend, Strength = p.Strength,
                Path = SpellMissileLaw.IsProjection(p.Path) ? SpellFlightPath.Straight : p.Path };
        }
        ImGui.TextWrapped(p.Source switch
        {
            403 when p.Swing => "The grip stays in your hand as the conjuration grows to reach one enemy.",
            403 when p.Projected => "A conjuration fires at one enemy. Choose its shot in Art > Flight.",
            403 when p.Knives => "Five shadow blades spread, twist and converge on a single hit.",
            403 => "A damaging bolt flies to one enemy.",
            1906 => "Rush up to one enemy and hit them. The preview resets your position after each dash.",
            13900 => "Choose a spot to blast nearby enemies. Right-click to cancel placement.",
            585 => "Strike one enemy without a projectile.",
            2050 => "Restore health to a friendly target.",
            _ => "Lightning Shield on yourself. Choose its appearance in Art."
        });
        if (p.Ground)
        {
            if (StudioButton(_creatorGroundPickArmed ? "Click the ground  /  Cancel" : "Pick a spot", _creatorGroundPickArmed))
                _creatorGroundPickArmed = !_creatorGroundPickArmed;
            ImGui.SameLine();
            if (StudioButton("Reset spot", false))
            {
                _creatorGroundPoint = null;
                if (_creatorSpell != null) PlayStudio(_creatorSpell);
            }
            p = p with { Place = StudioRow("aim", p.Place ? 0 : 1, "Blast in place", "Send a bolt") == 0 };
        }
        if (!p.Dash && !p.Ward)
        {
            StudioHeading("Wind-up");
            int[] times = [0, 1000, 1500, 2500];
            int ms = times[StudioRow("wind", Array.IndexOf(times, p.CastMs), "Instant", "1 sec", "1.5 sec", "2.5 sec")];
            p = p with { CastMs = ms, Charge = p.Charge == 0 && ms > 0 ? (p.Source == 403 ? 403u : 585u) : p.Charge };
        }
        if (p.Projectile)
        {
            StudioHeading(p.Swing ? "Swing speed" : "Travel");
            int[] speeds = [5, 8, 14, 24];
            p = p with { Speed = speeds[StudioRow("speed", Array.IndexOf(speeds, p.Speed),
                p.Swing ? ["Slow", "Heavy", "Swift", "Fast"] : ["Float", "Glide", "Swift", "Fast"])] };
            if (p.Swing) p = StudioSwing(p);
            else if (p.Projected) p = StudioSide(p);
            else if (p.Knives) ImGui.TextWrapped("The fan closes as the blades reach the target.");
            else if (p.Orb)
            {
                StudioHeading("Flight path");
                var routes = SpellStudioLaw.Routes;
                var route = routes[StudioRow("path", Array.FindIndex(routes, r => r.Path == p.Path), StudioRouteNames)];
                p = p with { Path = route.Path };
                ImGui.TextWrapped(route.Hint);
                StudioHeading("Flight timing");
                p = p with { Pace = (SpellFlightPace)StudioRow("pace", (int)p.Pace, StudioPaceNames) };
                string timing = p.Pace == SpellFlightPace.Auto ? $"Auto uses {StudioPaceNames[(int)SpellMissileLaw.DefaultPace(p.Path)]}. " : "";
                ImGui.TextWrapped(timing + "Path and timing change the look. Travel sets the hit time.");
            }
            else ImGui.TextWrapped("For curved flight, choose Art > Flight > Orb.");
        }
        if (p.CanFollow)
        {
            StudioHeading("Cast on arrival");
            uint[] ids = SpellStudioLaw.FollowUps;
            int i = StudioRow("follow", Array.IndexOf(ids, p.After), "None", "Earth Shock", "Fire Blast", "Frost Shock", "Drain Life", "Mind Flay");
            p = p with { After = ids[i] };
            ImGui.TextWrapped(p.Channel ? "Starts a channel on the enemy after the hit. Preview shows the channel pose and timing." :
                p.After == 0 ? (p.Dash ? "Keep the charge's normal slow." : "End on impact.") :
                "Trigger an instant spell on the same enemy." + (p.Dash ? " This replaces the slow." : ""));
        }
        if (p.Ground)
        {
            StudioHeading("After the blast");
            int kind = StudioRow("field", p.Channel ? 2 : p.Linger ? 1 : 0, "End", "Storm (6s)", "Channel");
            uint after = 0;
            if (kind == 2)
            {
                var channels = SpellStudioLaw.GroundChannels;
                after = channels[StudioRow("weather", Math.Max(0, Array.IndexOf(channels, p.After)), "Blizzard", "Rain of Fire", "Hurricane")];
                ImGui.TextWrapped("Channel at the same spot, even if it is empty.");
            }
            p = p with { Linger = kind == 1, After = after };
        }
        StudioHeading("Gameplay");
        ImGui.TextWrapped($"Based on {StudioName(p.Source)}. Art and colour leave its spell school and targeting intact. Changing delivery loads matching defaults.");
        return p;
    }

    private static StudioPlan StudioSide(StudioPlan p)
    {
        if (!SpellMissileLaw.IsHunter(p.Path)) return p;
        StudioHeading("Where does it appear?");
        int position = StudioRow("side", SpellMissileLaw.IsAbove(p.Path) ? 0 : SpellMissileLaw.OnLeft(p.Path) ? 1 : 2,
            "Above & behind", "Left", "Right");
        if (position == 0) return p with { Path = p.Bow ? SpellFlightPath.BowAbove : SpellFlightPath.ForgeAbove };
        bool left = position == 1;
        return p with { Path = p.Bow ? (left ? SpellFlightPath.BowLeft : SpellFlightPath.BowRight)
            : (left ? SpellFlightPath.ForgeLeft : SpellFlightPath.ForgeRight) };
    }

    private static StudioPlan StudioSwing(StudioPlan p)
    {
        StudioHeading("Swing");
        int side = StudioRow("swing", p.Path == SpellFlightPath.Sweep ? 1 : 0, "Overhead", "Side sweep");
        return p with { Path = side == 0 ? SpellFlightPath.Overhead : SpellFlightPath.Sweep };
    }

    private StudioPlan DrawStudioArt(StudioPlan p)
    {
        var parts = new List<(string Label, SpellStage? Stage, uint Donor)>();
        if (p.CastMs > 0) parts.Add(("Gather", SpellStage.Precast, p.Charge));
        parts.Add(("Release", SpellStage.Cast, p.Release));
        if (p.Projectile) parts.Add(("Flight", null, p.Flight));
        parts.Add(p.Ward ? ("Aura", SpellStage.State, p.Hit) : ("Hit", SpellStage.Impact, p.Hit));
        StudioHeading("Choose a moment");
        int before = _studioPart;
        _studioPart = StudioRow("part", Math.Min(_studioPart, parts.Count - 1), parts.Select(a => a.Label).ToArray());
        if (_studioPart != before) _studioSearch = "";
        var (_, stage, donor) = parts[_studioPart];
        if (stage != null || !p.CustomFlight) StudioHeading($"Now playing   /   {StudioName(donor)}");
        if (stage == null)
        {
            int current = p.Swing ? (p.Axe ? 3 : p.Blade ? 2 : 1) : p.Knives ? 4 : p.Orb ? 0 :
                !p.Projected ? 11 : p.Path switch
                {
                    SpellFlightPath.Orrery => 7, SpellFlightPath.Watcher => 8,
                    SpellFlightPath.Antlers => 9, SpellFlightPath.Wings => 10,
                    _ => p.Bow ? 6 : 5
                };
            int form = StudioRow("form", current, "Orb", "Hammer", "Blade", "Axe", "Knives", "Giant gun",
                "Moonbow", "Orrery", "Eye", "Antlers", "Wings", "Bolt only");
            if (form != current)
            {
                (uint shot, SpellFlightPath path) = form switch
                {
                    0 => (0u, SpellFlightPath.Straight),
                    1 or 2 or 3 => (0u, p.Swing ? p.Path : SpellFlightPath.Overhead),
                    4 => (0u, SpellFlightPath.Knives),
                    5 => (133u, SpellFlightPath.ForgeAbove),
                    6 => (3044u, SpellFlightPath.BowAbove),
                    7 => (116u, SpellFlightPath.Orrery),
                    8 => (686u, SpellFlightPath.Watcher),
                    9 => (5176u, SpellFlightPath.Antlers),
                    10 => (2812u, SpellFlightPath.Wings),
                    _ => (p.Flight == 0 ? 6353u : p.Flight, SpellFlightPath.Straight)
                };
                p = p with { Flight = shot, Path = path, Blade = form == 2, Axe = form == 3 };
            }
            if (p.Projected) p = StudioSide(p);
            if (p.Swing) p = StudioSwing(p);
            if (p.Orb)
            {
                StudioHeading("Core");
                p = p with { Core = StudioRow("core", p.Core, "Lightning", "Ice", "Magma", "Twilight") };
                StudioHeading("Orbit");
                p = p with { Satellite = StudioRow("orbit", p.Satellite, "Half moons", "Stars", "Shards") };
                p = p with { Fins = StudioRow("fins", p.Fins / 2, "None", "Two", "Four", "Six") * 2 };
                if (p.Fins > 0)
                {
                    int[] turns = [-1, 0, 1, 2];
                    p = p with { Spin = turns[StudioRow("spin", Array.IndexOf(turns, p.Spin), "Reverse", "Still", "Spin", "Whirl")] };
                }
            }
            if (p.CustomFlight)
            {
                bool arcs = p.Lightning, trail = p.Trail;
                ImGui.Checkbox("Crackling arcs", ref arcs);
                ImGui.SameLine();
                ImGui.Checkbox("Light trail", ref trail);
                p = p with { Lightning = arcs, Trail = trail };
            }
        }
        StudioHeading(stage == null && p.Projected ? "Choose what it fires" : "Borrow a look from the game");
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##find", "Search by spell name", ref _studioSearch, 80);
        if (_spellCatalog is not { } spells || _spellVisualCatalog is not { } visuals) return p;
        var filter = (stage, _studioSearch, spells, visuals);
        if (_studioFilter != filter)
        {
            _studioLooks = SpellStudioLaw.Browse(spells, visuals, stage, _studioSearch.Trim()).ToArray();
            _studioFilter = filter;
            _studioOffset = 0;
        }
        int count = stage == null ? 3 : Math.Clamp((int)((ImGui.GetContentRegionAvail().Y - 6 * ImGui.GetFrameHeight()) /
            (2.33f * ImGui.GetFontSize())), 3, 9);
        _studioOffset = _studioOffset / count * count;
        if (_studioLooks.Length == 0) ImGui.TextWrapped("No matching art for this moment. Try another name.");
        for (int i = _studioOffset; i < Math.Min(_studioLooks.Length, _studioOffset + count); i++)
        {
            var s = _studioLooks[i];
            if (!StudioCard($"look{i}", s.Id, s.Name, "", SpellStudioLaw.Colours[p.Palette].Main, donor == s.Id)) continue;
            p = stage switch
            {
                SpellStage.Precast => p with { Charge = s.Id },
                SpellStage.Cast => p with { Release = s.Id },
                null => p with { Flight = s.Id },
                _ => p with { Hit = s.Id }
            };
        }
        if (_studioLooks.Length > count)
        {
            if (StudioButton("Previous", false)) _studioOffset = Math.Max(0, _studioOffset - count);
            ImGui.SameLine();
            ImGui.TextDisabled($"{_studioOffset / count + 1} / {(_studioLooks.Length + count - 1) / count}");
            ImGui.SameLine();
            if (StudioButton("More", false) && _studioOffset + count < _studioLooks.Length) _studioOffset += count;
        }
        return p;
    }

    private StudioPlan DrawStudioFinish(StudioPlan p)
    {
        StudioHeading("Colour");
        var colours = SpellStudioLaw.Colours;
        for (int i = 0; i < colours.Length; i++)
        {
            if (i % 2 != 0) ImGui.SameLine();
            float w = (ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ItemSpacing.X) * .5f;
            ImGui.PushID(i);
            var pos = ImGui.GetCursorScreenPos();
            if (StudioButton("    " + colours[i].Name, p.Palette == i, i % 2 == 0 ? w : -1)) p = p with { Palette = i };
            var dl = ImGui.GetWindowDrawList();
            var centre = pos + new Vector2(1, .59f) * ImGui.GetFrameHeight();
            dl.AddCircleFilled(centre, ImGui.GetFontSize() * .48f, ImGui.ColorConvertFloat4ToU32(new Vector4(colours[i].Main, 1)));
            dl.AddCircleFilled(centre, ImGui.GetFontSize() * .23f, ImGui.ColorConvertFloat4ToU32(new Vector4(colours[i].Light, 1)));
            ImGui.PopID();
        }
        float[] sizes = [.7f, 1, 1.4f, 1.9f];
        if (p.Projectile)
        {
            StudioHeading(p.Swing ? (p.Axe ? "Axe width" : p.Blade ? "Blade width" : "Hammer width") : "Projectile size");
            p = p with { Size = sizes[StudioRow("size", Array.IndexOf(sizes, p.Size), "Small", "Normal", "Large", "Huge")] };
        }
        if (!p.Ward)
        {
            StudioHeading("Extra layer on impact");
            p = p with { Burst = StudioRow("burst", p.Burst, "None", "Smash", "Sparks", "Spiral") };
            bool shake = p.Shake;
            ImGui.Checkbox("Shake the camera on impact", ref shake);
            p = p with { Shake = shake };
        }
        StudioHeading(p.Ward ? "Aura size" : "Impact size");
        p = p with { HitSize = sizes[StudioRow("hit", Array.IndexOf(sizes, p.HitSize), "Small", "Normal", "Large", "Huge")] };
        StudioHeading("Keep this spell");
        ImGui.SetNextItemWidth(-1);
        ImGui.InputText("##name", _creatorSessionNameBuf, (uint)_creatorSessionNameBuf.Length);
        string name = BufToString(_creatorSessionNameBuf).Trim();
        bool exists = CreatorSessionEntries().Any(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (_studioReplace != name) _studioReplace = null;
        ImGui.BeginDisabled(name.Length == 0);
        if (StudioButton(exists ? _studioReplace == name ? "Confirm replacement" : "Replace saved spell" : "Save to session", true, -1))
        {
            if (exists && _studioReplace != name) _studioReplace = name;
            else
            {
                _studioReplace = null;
                AddCreatorSpellToSession(_creatorSpell!, name);
                bool saved = _creatorExportStatus.StartsWith("Added") || _creatorExportStatus.StartsWith("Replaced");
                if (saved) _studioClean = p;
                _studioMessage = saved ? $"Saved '{name}' in your local session." : _creatorExportStatus;
            }
        }
        ImGui.EndDisabled();
        ImGui.TextWrapped("Reopen from Starters > My spells. The advanced workshop lets you edit individual pieces or test live.");
        return p;
    }
}
