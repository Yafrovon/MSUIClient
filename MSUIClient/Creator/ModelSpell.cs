using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.World.Units;

namespace MSUIClient.Creator;

// All model output is data. No asset paths, raw rules, tool execution or session operations.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModelSpell
{
    public required string Name { get; init; }
    public required string Intent { get; init; }
    public required string Delivery { get; init; }
    public required string Palette { get; init; }
    public required int CastMs { get; init; }
    public required string Impact { get; init; }
    public string Gather { get; init; } = "None";
    public string Form { get; init; } = "Orb";
    public string Core { get; init; } = "Sphere";
    public float Diameter { get; init; } = 1;
    public int Rings { get; init; }
    public int Sparks { get; init; }
    public required int[] Origin { get; init; }
    public required int[][] Paths { get; init; }
    public string Pace { get; init; } = "Steady";
    public int Speed { get; init; } = 8;
    public int Bend { get; init; } = 100;
    public float Size { get; init; } = 1;
    public float HitSize { get; init; } = 1;
    public float Trail { get; init; } = 1;
    public float Glow { get; init; } = 1;
    public float Scatter { get; init; } = 1;
    public float Afterglow { get; init; } = 1;
    public bool Shake { get; init; }
    public bool SoloLanding { get; init; }
    public string? ContrastReason { get; init; }
    public StudioSculpture? Sculpture { get; init; }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Lazy<JsonElement> SunStudy = new(() =>
    {
        using var stream = typeof(ModelSpell).Assembly.GetManifestResourceStream("MSUIClient.Spells.CapturedSun")!;
        return JsonSerializer.Deserialize<JsonElement>(stream);
    });

    public static string ComponentHint(string brief)
    {
        var study = SunStudy.Value;
        var words = " " + System.Text.RegularExpressions.Regex.Replace(brief.ToLowerInvariant(), @"[^a-z]+"," ") + " ";
        if (!study.GetProperty("terms").EnumerateArray().Any(t=>words.Contains(" "+t.GetString()+" "))) return "";
        return "\nOptional sphere reference, only if it suits the request. Adapt individual values. " +
            "The player takes priority. Use only permitted fields. " + study.GetProperty("description").GetString() +
            "\nStarting values within sculpture: " + study.GetProperty("values") + "\nVisual meaning: " + study.GetProperty("meaning");
    }
    public string Recipe() => JsonSerializer.Serialize(this, Json);
    public static ModelSpell Parse(string answer)
    {
        string json = answer.Trim().Trim('`').Trim();
        if (json.StartsWith("json",StringComparison.OrdinalIgnoreCase)) json = json[4..];
        return JsonSerializer.Deserialize<ModelSpell>(json, Json) ?? throw new JsonException("Missing recipe.");
    }

    public StudioPlan Plan()
    {
        if (string.IsNullOrWhiteSpace(Name) || System.Text.Encoding.UTF8.GetByteCount(Name) > 47 || Name.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(Intent) || Intent.Length > 480 || Intent.Contains('\0') ||
            ContrastReason is { Length: > 240 } || ContrastReason?.Any(char.IsControl) == true)
            throw new ArgumentException("Supply a short name and design description.");
        uint source = Delivery switch { "Unit" => 403, "Ground" => 13900, "Strike" => 585, "Heal" => 2050,
            "Ward" => 324, _ => throw new ArgumentException(Sculpture != null
                ? "delivery must be exactly \"Unit\" or \"Ground\"."
                : "delivery must be Unit, Ground, Strike, Heal or Ward.") };
        int palette = Array.FindIndex(SpellStudioLaw.Colours, c => c.Name == Palette);
        int impact = Array.IndexOf(SpellStudioLaw.LandingNames, Impact);
        if (palette < 1 || impact < 0) throw new ArgumentException("Select an exact palette and impact.");
        if (Origin is not [>= -4 and <= 4, >= 1 and <= 8] || Paths is not { Length: >= 1 and <= 6 } ||
            Paths.Any(p => p is not [>= -4 and <= 4, >= 0 and <= 8]) ||
            Paths.Select(p => (p[0],p[1])).Distinct().Count() != Paths.Length)
            throw new ArgumentException("Use one valid origin and 1-6 distinct paths. Check numeric limits.");
        static string Pair(int[] p) => string.Concat((char)('4'+p[0]),(char)('0'+p[1]));
        var focus = new StudioFormation(Pair(Origin) + string.Concat(Paths.Select(Pair)), Core, Diameter, Rings, Sparks);
        if (!focus.Valid) throw new ArgumentException("Check core, diameter, rings and sparks.");
        static T Choice<T>(string text) where T:struct, Enum =>
            Enum.TryParse<T>(text,out var value) && value.ToString() == text && Enum.IsDefined(value)
            ? value : throw new ArgumentException($"Unknown {typeof(T).Name}.");
        uint art = palette switch { 2 or 7 => 133, 3 => 5176, 4 => 116, 5 => 585, 6 => 686, _ => 403 };
        uint hit = palette switch { 2 or 7 => 8050, 3 => 5176, 4 => 116, 5 => 585, 6 => 8092, _ => 8042 };
        if (source == 2050) { art = 635; hit = 2060; }
        if (source == 324) { art = 116; hit = 11426; }
        var plan = new StudioPlan(source, art, art, 0, hit, CastMs: CastMs, Speed: Speed, Palette: palette,
            Lightning: false, Burst: impact, Size: Size, HitSize: HitSize, Shake: Shake,
            Intensity: Glow, Scatter: Scatter, Wake: Trail, Afterglow: Afterglow,
            Bend: Bend, Pace: Choice<SpellFlightPace>(Pace), Form: Choice<StudioForm>(Form),
            Gather: Choice<StudioGather>(Gather), AimRadius: source == 13900 ? 5 : 0)
            { Formation = source is 403 or 13900 ? focus : null, SoloLanding = SoloLanding, Sculpture = Sculpture };
        if (Sculpture != null && !Sculpture.Valid()) throw new ArgumentException("Check the sculpture fields, colors and bounds.");
        if (!SpellStudioLaw.Supported(plan)) throw new ArgumentException("Unsupported combination. Check sizes, time and speed.");
        return plan;
    }

    private static string Instructions => $$"""
        You are the visual designer in Spell Studio. Invent a distinctive, signature-quality spell.
        Infer delivery from the brief. Design for depth, anticipation, secondary motion, legible silhouettes,
        rhythmic timing, and a layered impact. Make your own choices. Return only ONE JSON object.
        Use these exact keys and case-sensitive values. All dimensions below are numeric, no units in JSON.
        name: short original name (47 UTF-8 bytes max), intent: two short sentences describing visible choices or revisions.
        delivery: Unit (hostile homing projectile), Ground (projectile to a location), Strike (instant enemy hit),
        Heal (ally), Ward (personal shield). palette: Storm, Ember, Venom, Glacier, Sun, Dusk or Rose.
        castMs: 0,1000,1500,2500 (Ward requires 0). gather: optional additional caster effect, one of
        None, Halos, Shafts, Cathedral, Infall, Petals, Palms, Wings, Undertow, Blossom, Forge, Clock, Swarm, Mantle, Vortex, Shroud, Pinions.
        For projectiles design a shared charging focus and custom flight. For other deliveries still supply origin and paths, ignored.
        origin: [forward,height] in half yards from caster feet. Integer forward -4 to 4 (negative behind), height 1 to 8.
        core: Sphere, Crystal or Halo. diameter: 0.4 to 2.4 yards. rings: 0 to 5 spinning bands. sparks: 0 to 36 spiral motes.
        paths: array of 1-6 DISTINCT [side,lift] integer pairs, one per missile. All launch at origin and converge.
        Each pair controls that missile's peak offset from the line in half yards. side -4 to 4 (positive left, negative right).
        lift 0 to 8 (positive up). bend: 40-160 percent of this spread.
        speed: 5,8,14,24 yards/sec. pace: Steady, Accelerate, Brake, Bell or Pounce.
        form: {{string.Join(", ",SpellStudioLaw.Forms.Select(f => f.Form+" ("+f.Hint+")"))}}. Use just the name.
        size and hitSize: each 0.7,1,1.4 or 1.9. Multiple missiles shrink automatically.
        trail: length multiplier 0.4-1.8. glow: intensity 0.25-1.75. scatter: density 0.1-2. afterglow: 0.5-1.75. shake: boolean.
        impact: {{string.Join(", ",SpellStudioLaw.LandingNames)}}.
        """;

    private const string SculptInstructions = """
        You design original animated game magic. Translate the player's own description into one complete JSON object.
        There are no existing spells to select. Compose in space, time, materials and movement. Keep the requested
        silhouette readable and the name, colors, theme and ending coherent. All keys below are case-sensitive.
        Design a recognizable silhouette at a distance. Distinguish the inside, moving surface and surrounding air.
        Use deep colored shadows, a contrasting second hue and selective highlights. Too many overlapping bright
        parts turn white. Use negative space. Accessories must support the specific subject rather than generic noise.
        Avoid recurring motifs not asked for. Distinguish what charges from what travels and what remains.
        Carry a recognizable material, dominant hue and motion into the landing. Use the same family for EVERY extra
        layer including fragments. A new hue needs a visible narrative reason or an explicit player request.
        Only for an intentional break, add top-level contrastReason explaining what transforms and why.
        Top-level fields:
        name short (under 40 ASCII characters), intent (two short sentences).
        delivery: exactly "Unit" (a homing missile) or "Ground" (a location). Infer this from the player's description.
        castMs 1000,1500,2500 or 10000. palette (hand magic only): Storm, Ember, Venom, Glacier, Sun, Dusk or Rose.
        origin: [forward,height] integer half-yards from feet where charge finishes and flight begins. forward -4 to 4, height 1..8.
        Height 1..4 is within the player's body height. At forward zero this overlaps the player.
        Height 5..8 ranges from just over the head to twice player height. Allow room for the entire object.
        diameter: 0.4..2.4 yards for each growing shape before combining. diameter times merge cannot exceed 5.
        paths: array of 1..6 distinct integer [side,lift] pairs in half yards, one per outgoing missile. Positive side is left.
        These are independent counts. Seeds are visible before release. Each path creates a full copy AFTER combining.
        side -4..4, lift 0..8, relative to direct line. All arrive together. bend 40..160 percent.
        speed 5,8,14 or 24 yards/sec. pace Steady, Accelerate, Brake, Bell or Pounce. trail 0.4..1.8.
        hitSize 0.7,1,1.4 or 1.9. afterglow 0.5..1.75. shake true/false. impact "None" (built from your geometry).
        sculpture: a nested JSON object with these fields:
          seeds: ONE string of distinct starting points in YARDS, a semicolon between points. Each point has 3 comma-separated
          numbers forward,left,height from caster's feet, no brackets. 1..6 points. Coordinates -4..5, height 0..5.
          Positive forward is in front. Negative forward is behind. arc -2..3 yards extra lift. twist -2..2 turns on the way.
          moveAfter: fraction 0..1 spent growing in place before moving. For ONE source use 1 to grow at origin
          without moving, unless the player asks it to travel while charging. For several sources use 0..0.8.
          Distinguish internal motion from moving the whole object. Avoid unrequested drift or orbit.
          merge 0.5..4 final diameter as a multiple of one seed. Leave the space between hands and shapes clear.
          school one of Physical,Holy,Fire,Nature,Frost,Shadow,Arcane.
          shadow, mid, light, edge: four different six-digit hex RGB colors from deep shadow to contrasting highlights.
          body, accent, debris: each independently Sphere,Torus,Cone,Crescent,Crystal,Blade,Star,Disc or Beam.
          inside: Vortex, Sparks, Veins or Heart for moving interiors in Sphere and Crystal, Plain for empty forms.
          Solar for stellar spheres only. Optional radiance 0.1..1.5 and prominences 0..8 control light and plasma loops. outerVariation 0..1 fades the outer currents and arches. outerFlow 0..1 makes them deform and roll like fluid even without rotation.
          outerRadius 0.65..1.3 scales the resting radius of the two outer layers and the arch positions. To pull the orange rim inward while keeping lively movement, reduce outerRadius alone.
          Optional coreSparks 0..160 peak per second. White additive points radiate unevenly from the centre. Default off.
          Optional plasmaFlow for spheres. Crawl follows the surface, Stream snakes into the air. Both are connected white plasma. Default None.
          Optional whitePulse for spheres. 0 off, 0.5..3 seconds per white heartbeat at the centre. pulseStrength 0.05..1 caps brightness. pulseVariation 0..1 varies timing and brightness.
          Optional marks for spheres. Crust for broken dark plates, Spots for recessed sunspots. Default None. markOpacity 0.05..1. spotVariation 0..1 makes groups of Spots fade independently.
          shell: outer opacity 0.15..1. trails: 0..5 flowing strands behind each projectile.
          scatter: Burst, Ring, Fall, Rise or Implode for how debris moves.
          echo: Expand or Collapse continues the arriving form and material at contact, None releases it immediately.
          pulses: 0 by default. For a radiant detonation, 1..4 builds a brilliant core and releases that many translucent spherical waves after contact or collapse.
          body is the primary volume, aspect 0.2..4 is height/width. spin -720..720 degrees per second.
          copies 0..16 rotating accents, tilt -180..180 degrees. debris scatters on impact in count 0..32 pieces,
          radius 0.3..4 yards, lift 0..5 yards.
          Optional: for an extra detail, include ONE nested object called layer1 inside sculpture. Omit if unneeded.
          No other keys are permitted. Allowed fields inside layer1:
          phase "Charge", "Flight" or "Impact"; shape from the body list; colour hex RGB;
          width and height in yards 0.02..5, offsets forward, left, up each -4..4 yards relative to caster feet,
          missile centre, or impact ground respectively. pitch and roll degrees -360..360; spin degrees/s -720..720.
          repeat 1..12 radial copies around vertical (flight: around flight axis). For Charge and Impact use rise -4..4 yards,
          grow 0.05..4 final scale; for Impact duration 0.2..3 seconds.
        Return one compact JSON object under 1000 tokens, no markdown. Use numbers, not strings, for numeric values.
        """;

    // Whitelist only independent fields. Origin, diameter and merge define the shared
    // handoff. Changing them requires an explicit whole-spell edit.
    private static (string Look, string Sculpture, string Spell) Keys(StudioPhase phase)
    {
        const string colours = "shadow mid light edge spin tilt scale";
        const string form = colours + " body accent copies aspect inside shell radiance prominences outerVariation outerFlow outerRadius coreSparks plasmaFlow whitePulse pulseStrength pulseVariation marks markOpacity spotVariation";
        return phase switch
        {
            StudioPhase.Charge => (form + " twist", "seeds arc moveAfter", "castMs"),
            StudioPhase.Flight => (form, "trails", "speed pace trail paths bend"),
            StudioPhase.Impact => (colours + " twist", "debris count radius lift scatter echo pulses", "hitSize afterglow shake"),
            _ => throw new ArgumentException("Select one phase.")
        };
    }

    public string PhaseDescription(StudioPhase phase)
    {
        var s = Sculpture ?? throw new ArgumentException("Choose a shape-based projectile.");
        var output = new JsonObject();
        void Copy(object source, string names)
        {
            var node = JsonSerializer.SerializeToNode(source,Json)!;
            foreach (string key in names.Split(' ')) output[key] = node[key]!.DeepClone();
        }
        var keys = Keys(phase);
        Copy(s.Look(phase),keys.Look);
        Copy(s,keys.Sculpture);
        Copy(this,keys.Spell);
        output["detail"] = CurrentDetail(s,phase).Value is { } extra ? JsonSerializer.SerializeToNode(extra,Json) : "None";
        return output.ToJsonString();
    }

    private static (string Key, StudioDetail? Value) CurrentDetail(StudioSculpture s, StudioPhase phase)
    {
        string key = JsonNamingPolicy.CamelCase.ConvertName(phase+"Detail");
        if (s.Detail(phase) is { } current) return (key,current);
        if (s.Layer1?.Phase == phase.ToString()) return ("layer1",s.Layer1);
        if (s.Layer2?.Phase == phase.ToString()) return ("layer2",s.Layer2);
        if (s.Layer3?.Phase == phase.ToString()) return ("layer3",s.Layer3);
        return (key,null);
    }

    public ModelSpell EditPhase(StudioPhase phase, string answer, string[]? actions = null)
    {
        var s = Sculpture ?? throw new ArgumentException("Choose a shape-based projectile.");
        var keys = Keys(phase);
        string raw = answer.Trim().Trim('`').Trim();
        if (raw.StartsWith("json",StringComparison.OrdinalIgnoreCase)) raw = raw[4..];
        using var patch = JsonDocument.Parse(raw);
        if (patch.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("Expected a flat object.");
        var spell = JsonSerializer.SerializeToNode(this,Json)!;
        var sculpture = spell["sculpture"]!;
        var look = JsonSerializer.SerializeToNode(s.Look(phase),Json)!;
        var seen = new HashSet<string>();
        var allowed = ModelAction.Select(phase,actions).SelectMany(a => a.Fields.Split(' ')).ToHashSet();
        foreach (var field in patch.RootElement.EnumerateObject())
        {
            string key = field.Name;
            if (field.Value.ValueKind == JsonValueKind.Null || !seen.Add(key))
                throw new JsonException("Use each field once with a non-null value.");
            if (key == "contrastReason" && allowed.Contains("shadow"))
            {
                spell[key] = JsonNode.Parse(field.Value.GetRawText());
                continue;
            }
            if (!allowed.Contains(key)) throw new JsonException($"'{key}' is locked. Edit only the listed fields.");
            if (key == "detail")
            {
                string property = CurrentDetail(s,phase).Key;
                if (field.Value.ValueKind == JsonValueKind.String && field.Value.GetString() == "None")
                    sculpture[property] = null;
                else
                {
                    if (JsonNode.Parse(field.Value.GetRawText()) is not JsonObject detail)
                        throw new JsonException("detail must be an object or None.");
                    detail["phase"] = phase.ToString();
                    sculpture[property] = detail;
                }
                continue;
            }
            var target = keys.Look.Split(' ').Contains(key) ? look
                : keys.Sculpture.Split(' ').Contains(key) ? sculpture
                : keys.Spell.Split(' ').Contains(key) ? spell
                : throw new JsonException($"'{key}' is locked or unknown. Edit only the listed fields.");
            target[key] = JsonNode.Parse(field.Value.GetRawText());
        }
        var art = look.Deserialize<StudioLook>(Json)!;
        if (art.Marks=="None" && seen.Contains("markOpacity") && !seen.Contains("marks"))
            throw new JsonException("Choose Crust or Spots before adjusting patch opacity.");
        if (art.Marks!="Spots" && seen.Contains("spotVariation") && !seen.Contains("marks"))
            throw new JsonException("Choose Spots before varying the shadows.");
        if (art.WhitePulse==0 && !seen.Contains("whitePulse") && (seen.Contains("pulseVariation") || seen.Contains("pulseStrength")))
            throw new JsonException("Enable the white pulse before adjusting its brightness or rhythm.");
        if (art.Inside != "Solar" && (seen.Contains("radiance") || seen.Contains("prominences") || seen.Contains("outerVariation") || seen.Contains("outerFlow") || seen.Contains("outerRadius")))
            throw new JsonException("Solar controls require a Solar interior.");
        if (phase == StudioPhase.Flight && s.Echo!="None" && s.EchoLook==null)
            sculpture["echoLook"] = JsonSerializer.SerializeToNode(s.Look(StudioPhase.Flight),Json);
        if (phase == StudioPhase.Impact && seen.Contains("echo")) sculpture["echoLook"] = null;
        if (art != s.Look(phase)) sculpture[JsonNamingPolicy.CamelCase.ConvertName(phase+"Look")] = look;
        var result = spell.Deserialize<ModelSpell>(Json)!;
        result.Plan();
        if (result.PhaseDescription(phase) == PhaseDescription(phase))
            throw new ArgumentException("No change. Edit at least one visible property.");
        return result;
    }

    // The incoming design is read-only context. A secondary colour in the impact
    // material can be completely unrelated even when its four base colours match.
    public string Continuity(StudioPhase phase) => Continuity(phase,out _);

    public string Continuity(StudioPhase phase, out bool unexplained)
    {
        unexplained = false;
        if (Sculpture is not { } s) return "";
        var source = s.Look(phase == StudioPhase.Flight ? StudioPhase.Charge : StudioPhase.Flight);
        var destination = s.Look(phase == StudioPhase.All ? StudioPhase.Impact : phase);
        string[] palette = [source.Shadow,source.Mid,source.Light,source.Edge];
        var target = phase == StudioPhase.All ? StudioPhase.Impact : phase;
        var colours = new List<string> { destination.Shadow,destination.Mid,destination.Light,destination.Edge };
        foreach (var layer in new[] { s.Layer1,s.Layer2,s.Layer3,s.Detail(target) })
            if (layer?.Phase == target.ToString()) colours.Add(layer.Colour);
        string label = phase == StudioPhase.Flight ? "Charge" : "Flight";
        string context = $"{label} reference: {source.Body}, {source.Inside} interior, " +
            $"combined width {Diameter*s.Merge*source.Scale:0.##} yards, aspect {source.Aspect}, " +
            (source.Copies == 0 ? "no orbiting accents, " : $"{source.Copies} {source.Accent} accents, ") +
            $"colours from shadows to highlights {string.Join(", ",palette)}. ";
        var unmatched = colours.Distinct().Where(c => DistantHue(c,palette)).ToArray();
        unexplained = unmatched.Length > 0 && string.IsNullOrWhiteSpace(ContrastReason);
        if (unmatched.Length > 0)
            context += $"Check contrast in {target}: {string.Join(", ",unmatched)} outside the reference hues. " +
                (string.IsNullOrWhiteSpace(ContrastReason) ? "No reason recorded. " : $"Proposed reason: {ContrastReason}. ");
        return context;
    }

    private static bool DistantHue(string colour,string[] palette)
    {
        // A warning for saturated, visibly different hues only. Brightness changes,
        // near-whites and dark neutrals are ordinary parts of the same material.
        static double? Hue(string text)
        {
            var c = StudioSculpture.Colour(text);
            float high = Math.Max(c.X,Math.Max(c.Y,c.Z)), low = Math.Min(c.X,Math.Min(c.Y,c.Z));
            if (high < .15f || high-low < .22f*high) return null;
            return Math.Atan2(Math.Sqrt(3)*(c.Y-c.Z),2*c.X-c.Y-c.Z);
        }
        if (Hue(colour) is not double hue) return false;
        return !palette.Any(p => Hue(p) is double reference && Math.Cos(hue-reference) >= .5);
    }

    private async Task<ModelSpell> RefinePhase(LocalModel model, StudioPhase phase, string brief,
        string review, byte[]? sheet, CancellationToken token, string[]? actions)
    {
        var selected = ModelAction.Select(phase,actions);
        string choices = string.Join("\n",selected.Select(x => $"{x.Label} [{x.Fields}] {x.Guidance}"));
        string system = $"Edit only {phase}. Output a small flat JSON object of changed fields only, no prose and no wrapper. " +
            "The latest player request takes priority over all previous requests and reviews. " +
            "Preserve the visible identity the player likes, even if it differs from the original description or name. " +
            "When matching a stage, carry its palette, scale, texture and motion through contact. Check detail colours too. " +
            "If deliberately transforming colours, explain the visible reason in contrastReason when colours are editable. " +
            "Choose the smallest set of actions that satisfies it. Leave everything else alone. " +
            "Changing an interior or how something spins does not imply moving the object across the scene. " +
            "Shapes: Sphere,Torus,Cone,Crescent,Crystal,Blade,Star,Disc,Beam. Only keys in square brackets are editable.\n" + choices +
            (phase == StudioPhase.Impact ? "" : ComponentHint(brief));
        string request = $"Player: {brief}\nSpell: {Name}\nCurrent {phase}: {PhaseDescription(phase)}\n" +
            $"Read-only continuity reference: {Continuity(phase)}\n" +
            (phase == StudioPhase.Charge ? $"Fixed release at {Origin[0]*.5f} yards forward, {Origin[1]*.5f} high. " : "") +
            (sheet == null ? "" : "Four frames from this phase only. The middle two are close-ups. ") + review;
        string correction = "";
        for (int attempt=0; ; attempt++)
        {
            string answer = await model.Chat(system,request+correction,sheet,token);
            try
            {
                var next = EditPhase(phase,answer,actions);
                var context = next.Continuity(phase,out bool unexplained);
                if (attempt < 2 && phase == StudioPhase.Impact && selected.Any(a=>a.Id=="colours") &&
                    selected.Any(a=>a.Id=="detail") && unexplained)
                    throw new ArgumentException(context+" Match the incoming colours or explain a deliberate transformation.");
                return next;
            }
            catch (Exception ex) when (attempt < 2 && ex is ArgumentException or JsonException)
            {
                correction = $"\nRejected: {ex.Message} Return only changed fields from Current {phase}.";
            }
        }
    }

    private string ReviewFacts(StudioPhase phase)
    {
        var s = Sculpture!;
        var look = s.Look(phase);
        string motion = phase switch
        {
            StudioPhase.Charge when s.MoveAfter == 1 =>
                $"One fixed object grows at the launch point until {CastMs*.00087f:0.##} seconds. No travel before release.",
            StudioPhase.Charge => $"{s.Points().Length} starting objects. Travel starts at " +
                $"{CastMs*.00079f*s.MoveAfter:0.##} seconds. They combine before release at {CastMs*.001f:0.##} seconds.",
            StudioPhase.Flight => $"{Paths.Length} outgoing projectiles with {s.Trails} trailing strands per projectile.",
            _ => $"{s.Count} {s.Debris} fragments. Motion {s.Scatter}. Incoming shape at contact: {s.Echo}. Spherical light waves after contact: {s.Pulses}."
        };
        return motion + (phase == StudioPhase.Impact ? "" :
            $" Main shape {look.Body} with {look.Inside} interior. Peak radial sparks per second: {look.CoreSparks}. Surface plasma: {look.PlasmaFlow}. Decorative accents are not additional objects.");
    }

    public async Task<string> Review(LocalModel model, string brief, string times, byte[] sheet, CancellationToken token,
        StudioPhase phase = StudioPhase.All)
    {
        if (phase != StudioPhase.All)
            return await model.Chat("Independently inspect just this part of a game spell. No other phases are shown. " +
                "Four frames in order, middle two zoomed in. Do not mistake zoom for growth. Give concrete visual evidence. " +
                "Check silhouette, internal movement, depth, colour contrast and clutter. Do not invent missing requirements.",
                $"Player brief and edits: {brief}\nSelected phase: {phase} of {Name}, at {times} seconds. " +
                $"Actual authored behavior: {ReviewFacts(phase)} {Continuity(phase)} Distinguish what was built from what was readable. " +
                "Only this phase is visible. Do not claim that later events never happen, or demand changes to other phases. " +
                "Check whether the requested change preserves the approved look. Do not revive a rejected concept. " +
                "Judge whether the latest change succeeds. Only recommend changes to this phase. Under 90 words. " +
                "End with Decision: KEEP, REVISE or UNCERTAIN.", sheet,token);
        // The first reader has no prompt, recipe, name or intended colours to bias it.
        string observation = await model.Chat("Report only visible spell effects. Ignore scenery and character clothing.",
            "Read the grid left to right. Row one is wind-up, row two travel, row three impact. " +
            "The middle two pictures of each row are close-ups. Count distinct bright centers in each close-up. " +
            "For each row give visible counts, positions, shapes and dominant AND stray colors. " +
            "Check the last two frames for unrelated effects. Mark uncertain details. Under 90 words.", sheet, token);
        token.ThrowIfCancellationRequested();
        string critique = await model.Chat(
            "You are the final visual reviewer. Judge the images, not what the designer hoped to achieve. " +
            "Question the independent observations if contradicted by the pictures. No praise or scenery commentary.",
            $"Player request: {brief}\nProposed name: {Name}\nIndependent observations: {observation}\n" +
            Continuity(phase) +
            $"Authored facts (check visibility separately): {Delivery}, {CastMs}ms wind-up. " +
            (Delivery is "Unit" or "Ground" ?
                $"After charging, {Paths.Length} separate projectiles launch from {Origin[0]*.5f} yards forward (negative means behind), {Origin[1]*.5f} yards high. Caster height about 2 yards. " : "") +
            (Sculpture is { } sc ? (sc.MoveAfter == 1 ? "One shape growing at the launch point. " :
                $"{sc.Points().Length} seeds at (forward,left,height) in yards: {sc.Seeds}. ") +
                $"Hand streams enabled: {sc.Feed}. Final diameter {sc.Merge} times one seed. {sc.School}. " +
                (sc.MoveAfter == 1 ? "The charge is stationary. " : "The charge moves to the launch point. ") : "") +
            "Columns 2 and 3 are close-ups. Camera zoom is not spell growth. " +
            "The player request defines success. Authored facts describe this attempt, never extra requirements. " +
            "Do not demand a count the player did not request or undo an intentional change between stages. " +
            $"Frames 1-12 in reading order, seconds from cast start: {times}. " +
            "Give four short lines: Brief (what is missing or obscured, including counts and motion), " +
            "Continuity (compare the colors and motifs of wind-up, travel and final impact, flag stray particles), " +
            "Name (does its meaning fit what you can actually see?), Decision (KEEP, REVISE or UNCERTAIN and why). " +
            "Cite frame numbers. Do not infer motion you cannot verify. Separate poor readability from missing geometry. " +
            "Check the meaning of the whole name, not just its color. Do not count grass as a spell effect. " +
            "Compare the requested and authored counts before and after release independently, even if shapes overlap. " +
            "Check for flat surfaces, washed-out highlights, generic repeated decoration and clutter. " +
            "Judge whether any contrast is motivated. Preserve distinctive, unexpected results the player values. " +
            "Any mismatch requires a specific fix. Under 130 words.",
            sheet, token);
        return "First look\n" + observation + "\n\nAgainst the brief\n" + critique;
    }

    public static async Task<ModelSpell> Compose(LocalModel model, string brief, ModelSpell? previous,
        string feedback, byte[]? sheet, CancellationToken token, StudioPhase phase = StudioPhase.All, string[]? actions = null)
    {
        if (phase != StudioPhase.All)
            return await (previous ?? throw new ArgumentException("Choose a draft first."))
                .RefinePhase(model, phase, brief, feedback, sheet, token,actions);
        bool sculpt = previous == null ? model.Sculpt : previous.Sculpture != null;
        string request = "Creative brief: " + brief + (sculpt ? ComponentHint(brief) : "");
        if (previous != null) request += "\nPrior design: " + previous.Recipe() +
            "\nPreserve successful features. Address the review with visible changes. If the name doesn't fit, rename it. " +
            "Return the complete revised design. " + feedback;
        string correction = "";
        for (int attempt = 0; ; attempt++)
        {
            var answer = await model.Chat(sculpt ? SculptInstructions : Instructions, request + correction, sheet, token);
            try
            {
                var spell = Parse(answer) with { SoloLanding = true };
                if (sculpt && spell.Sculpture == null) throw new ArgumentException("Supply the nested sculpture object.");
                if (spell.Sculpture is { } design)
                    spell = spell with { Sculpture = design with { Feed = model.HandStreams } };
                spell.Plan();
                var context = spell.Continuity(phase,out bool unexplained);
                if (attempt < 2 && unexplained)
                    throw new ArgumentException(context+" Match the impact or supply a deliberate contrastReason.");
                if (previous?.Plan() == spell.Plan())
                {
                    if (attempt < 2) throw new ArgumentException("Renaming or rewording is not a visual edit. Change the actual shapes, colors, placement or timing to address the review.");
                    return previous;
                }
                return spell;
            }
            catch (Exception ex) when (attempt < 2 && ex is ArgumentException or JsonException)
            {
                correction = "\nYour invalid answer: " + answer +
                    "\nCorrect this error and return the full JSON object: " + ex.Message;
            }
        }
    }
}
