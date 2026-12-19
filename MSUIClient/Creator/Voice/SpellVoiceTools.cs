using System.Text.Json;
using System.Text.Json.Nodes;
using MSUIClient.Engine.UI;
using MSUIClient.World.Units;

namespace MSUIClient.Creator.Voice;

// The interpreter returns data. Only the Creator panel may commit a preview
// after checking its draft identity and running the ordinary Studio builder.
public static class SpellVoiceTools
{
    public sealed record Result(string Name, string Message, StudioPlan? Proposal = null, string? Starter = null,
        object? Data = null, bool Ok = true);

    private static readonly float[] Sizes = [.7f, 1, 1.4f, 1.9f];
    private static readonly string[] SizeNames = ["Small", "Normal", "Large", "Huge", "Thinner", "Thicker", "Double"];

    // Discovery for the model adapter. These enums are the union across recipes.
    // Invoke applies the narrower set for the selected recipe on every call.
    public static JsonArray Definitions()
    {
        var definitions = new JsonArray();
        void Define(string name, string description, bool starter = false, bool patch = false)
        {
            var fields = new JsonObject();
            var required = new JsonArray();
            if (name == "search_spells")
            {
                fields["query"] = new JsonObject { ["type"] = "string" };
                required.Add("query");
            }
            if (starter) fields["starter"] = new JsonObject
            {
                ["type"] = "string",
                ["description"] = "Exact Name from search_spells. Omit to keep the current recipe and its edits."
            };
            if (patch)
            {
                foreach (var group in StudioVoiceLaw.Entries.SelectMany(e => Choices(e.Plan)).GroupBy(x => x.Key))
                    fields[group.Key] = new JsonObject
                    {
                        ["type"] = "string",
                        ["enum"] = JsonSerializer.SerializeToNode(group.SelectMany(x => x.Value).Distinct().ToArray())
                    };
            }
            definitions.Add(new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = name, ["description"] = description,
                    ["parameters"] = new JsonObject
                    {
                        ["type"] = "object", ["properties"] = fields, ["required"] = required,
                        ["additionalProperties"] = false
                    }
                }
            });
        }
        Define("get_context", "Read the current guided spell.");
        Define("search_spells", "Find up to five starters from a phrase, class, spec or FE8 title.");
        Define("inspect_spell", "Read a recipe and its controls.", true);
        Define("get_capabilities", "Read the exact allowed fields and values for this recipe.", true);
        Define("validate_spell", "Check a complete proposed change without changing the draft.", true, true);
        Define("preview_spell", "Propose one preview using only supported fields. Include all changes together.", true, true);
        Define("replay", "Request playback of the current spell.");
        Define("undo", "Request undo of the last design edit.");
        Define("redo", "Request redo of an undone design edit.");
        return definitions;
    }

    public static Dictionary<string,string[]> Choices(StudioPlan p)
    {
        var choices = new Dictionary<string,string[]>
        {
            ["colour"] = SpellStudioLaw.Colours.Take(p.Imbue ? 7 : SpellStudioLaw.Colours.Length)
                .Select(c => p.Imbue && c.Name == "Original" ? "Auto" : c.Name).ToArray()
        };
        if (p.Projectile) choices["size"] = SizeNames;
        if (p.Swing) choices["motion"] = ["Overhead","Sweep"];
        if (p.Routed)
        {
            choices["motion"] = SpellStudioLaw.Routes.Select(r => r.Path.ToString()).ToArray();
            choices["form"] = SpellStudioLaw.FormNames;
        }
        if (p.CastMs > 0) choices["gather"] = SpellStudioLaw.GatherNames;
        if (!p.Ward)
        {
            choices["impact"] = SpellStudioLaw.LandingNames;
            choices["shake"] = ["On","Off"];
        }
        // A weapon attack is made in reach. Strands join a caster and a distant target.
        if (p.Source == 585 && !p.Melee) choices["strands"] = ["0","2","3","4"];
        return choices;
    }

    public static string Summary(StudioPlan p)
    {
        string colour = p.Imbue && p.Palette == 0 ? "Auto" : SpellStudioLaw.Colours[p.Palette].Name;
        var parts = new List<string> { colour, StudioVoiceLaw.Delivery(p) };
        if (p.Routed) parts.Add(p.Form.ToString());
        if (p.Swing || p.Routed) parts.Add(p.Path.ToString());
        if (p.Projectile) parts.Add(SizeNames[Array.IndexOf(Sizes, p.Size)]);
        if (p.AimRadius != 0) parts.Add($"{p.AimRadius} yd on arrival");
        if (p.Strands > 0) parts.Add($"{p.Strands} strands");
        if (p.CastMs > 0 && p.Gather != StudioGather.None) parts.Add(p.Gather + " gather");
        if (!p.Ward && p.Burst != 0) parts.Add(SpellStudioLaw.LandingNames[p.Burst] + " impact");
        if (p.Shake && !p.Ward) parts.Add("shake");
        return string.Join(" / ", parts);
    }

    public static object Describe(StudioPlan p) => new
    {
        summary = Summary(p), delivery = StudioVoiceLaw.Delivery(p),
        source = p.Source, castMs = p.CastMs, after = p.After,
        attachment = p.Armour ? "body, helmet and shoulders" : p.Ray.Active ? p.Gather + " focus to target at release" :
            p.Swing ? "hand to target, growing during swing" : p.Imbue ? "equipped main hand" : null,
        options = Choices(p)
    };

    public static Result Invoke(string input, StudioPlan? current)
    {
        static Result Error(string message) => new("error",message,Ok:false);
        if (input.Length > 4096) return Error("Tool call is too long.");
        try
        {
            using var doc = JsonDocument.Parse(input, new JsonDocumentOptions { MaxDepth = 3 });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 2 ||
                !root.TryGetProperty("name",out var n) || n.ValueKind != JsonValueKind.String ||
                !root.TryGetProperty("arguments",out var a) || a.ValueKind != JsonValueKind.Object)
                return Error("Expected a tool name and arguments object.");
            var args = new Dictionary<string,string>();
            foreach (var property in a.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.String ||
                    !args.TryAdd(property.Name,property.Value.GetString()!))
                    return Error("Supply each argument once as a string.");
            }
            var name = n.GetString()!;
            if (name == "search_spells" && args.Count == 1 && args.TryGetValue("query", out var query))
            {
                var matches = StudioVoiceLaw.Search(query).Select(e => new
                {
                    e.Name,e.Description,e.Delivery,e.Class,e.Spec,e.Book,e.Fe8,e.Cues
                }).ToArray();
                return new(name,$"{matches.Length} matches",Data:matches);
            }
            if (name == "get_context" && args.Count == 0)
                return new(name,current == null ? "No guided spell." : Summary(current),
                    Data:current == null ? null : Describe(current));
            if (name is "undo" or "redo" or "replay" && args.Count == 0)
                return current == null ? Error("Open a guided spell first.") : new(name,name);
            if (name is not ("preview_spell" or "validate_spell" or "inspect_spell" or "get_capabilities"))
                return Error("Unknown tool or unexpected arguments.");

            StudioPlan? p = current;
            string? starter = null;
            if (args.Remove("starter",out var requested))
            {
                var entry = StudioVoiceLaw.Entries.FirstOrDefault(e => e.Name == requested);
                if (entry == null) return Error("Unknown starter. Use search_spells for the exact name.");
                starter = entry.Name;
                p = entry.Plan;
            }
            if (p == null) return Error("Choose a starter or describe a spell first.");
            var choices = Choices(p);
            if (name is "inspect_spell" or "get_capabilities")
            {
                if (args.Count != 0) return Error("This tool accepts only an optional starter.");
                return new(name,Summary(p),Data:name == "inspect_spell" ? Describe(p) : choices);
            }
            if (args.Count == 0 && starter == null) return Error("No supported changes found.");
            // Validate every field against the base recipe before constructing one edit.
            foreach (var (key,value) in args)
            {
                if (!choices.TryGetValue(key,out var allowed))
                    return Error($"The current spell does not support '{key}'.");
                int i = Array.IndexOf(allowed,value);
                if (i < 0) return Error($"Choose {key} from {string.Join(", ",allowed)}.");
                p = key switch
                {
                    "size" => p with { Size = Scale(p.Size,i) },
                    "colour" => p with { Palette = i },
                    "impact" => p with { Burst = i },
                    "motion" => p with { Path = Enum.Parse<SpellFlightPath>(value) },
                    "form" => p with { Form = Enum.Parse<StudioForm>(value) },
                    "gather" => p with { Gather = Enum.Parse<StudioGather>(value) },
                    "strands" => p with { Strands = int.Parse(value) },
                    "shake" => p with { Shake = value == "On" },
                    _ => throw new InvalidOperationException(key)
                };
            }
            if (!SpellStudioLaw.Supported(p)) return Error("Studio cannot represent this combination.");
            return new(name,Summary(p),name == "preview_spell" ? p : null,starter,Describe(p));
        }
        catch (JsonException) { return Error("Invalid JSON tool call."); }
    }

    private static float Scale(float size,int choice) => choice switch
    {
        4 => Sizes[Math.Max(0,Array.IndexOf(Sizes,size)-1)],
        5 => Sizes[Math.Min(3,Array.IndexOf(Sizes,size)+1)],
        6 => Sizes.MinBy(x => Math.Abs(2*size-x)),
        _ => Sizes[choice]
    };
}
