using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using MSUIClient.Engine.UI;

namespace MSUIClient.Creator.Sketch;

// A revision describes the complete change from a starter. Reapplying one never
// moves a part twice. No script, external model path or player session is input.
public sealed class StudioLiveDraft
{
    public string Starter { get; }
    public StudioPlan Plan { get; }
    private readonly Dictionary<string, List<JsonObject>> _edits = new();

    public StudioLiveDraft(JsonObject draft)
    {
        foreach (var key in draft.Select(k => k.Key))
            if (key is not ("starter" or "plan" or "cannon" or "edits"))
                throw new InvalidDataException($"Unknown draft key {key}.");
        Starter = draft["starter"]!.GetValue<string>();
        var basis = SpellStudioLaw.Starters.SingleOrDefault(s => s.Name == Starter).Plan
            ?? throw new InvalidDataException($"Unknown starter {Starter}.");
        Plan = draft["plan"] is { } plan ? Overlay(basis, plan.AsObject()) : basis;
        if (draft["cannon"] is { } cannon)
        {
            if (!Plan.RapidFire) throw new InvalidDataException("Cannon controls require Rapid Fire Cannon.");
            Plan = Plan with { Cannon = Overlay(Plan.Gun, cannon.AsObject()) };
            if (!Plan.Gun.Valid) throw new InvalidDataException("Check cannon placement, size, grip spacing, rounds (1–12) and rate (2–10).");
        }
        if (!SpellStudioLaw.Supported(Plan)) throw new InvalidDataException("Unsupported Studio settings.");
        if (draft["edits"] is not { } changes) return;
        if (changes.AsArray().Count > 256) throw new InvalidDataException("Too many piece edits.");
        foreach (var node in changes.AsArray())
        {
            var edit = node!.AsObject();
            string stage = edit["stage"]!.GetValue<string>();
            if (!_edits.TryGetValue(stage, out var list)) _edits[stage] = list = new();
            list.Add(edit);
        }
    }

    private static T Overlay<T>(T basis, JsonObject patch) where T : class
    {
        var node = JsonSerializer.SerializeToNode(basis, CreatorJson.Options)!.AsObject();
        foreach (var (key, value) in patch)
        {
            if (node[key] is not JsonValue || value is not JsonValue ||
                key is "source" or "flight" or "charge" or "hit" or "release" or "after")
                throw new InvalidDataException($"Unknown or protected setting {key}.");
            node[key] = value.DeepClone();
        }
        return node.Deserialize<T>(CreatorJson.Options)!;
    }

    public void Apply(SketchDoc sketch)
    {
        if (!_edits.Remove(sketch.Stage, out var changes)) return;
        foreach (var edit in changes)
        {
            var name = edit["name"]!.GetValue<string>();
            var matches = sketch.Pieces.Where(p => name.EndsWith('*')
                ? p.Name.StartsWith(name[..^1], StringComparison.Ordinal) : p.Name == name).ToArray();
            if (matches.Length == 0) throw new InvalidDataException($"No {sketch.Stage} piece called {name}.");
            if (edit["copy"] is { } copy)
            {
                var label = copy.GetValue<string>();
                if (matches.Length != 1 || sketch.Pieces.Count >= SketchWriter.MaxPieces ||
                    label.Length is < 1 or > 48 || label.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not (' ' or '-')) ||
                    sketch.Pieces.Any(p => p.Name == label))
                    throw new InvalidDataException("Copy one piece to a unique short name within the piece budget.");
                var extra = matches[0].Clone();
                extra.Name = label;
                sketch.Pieces.Add(extra);
                matches = [extra];
            }
            foreach (var piece in matches) Adjust(piece, edit);
        }
    }

    public void CheckStages()
    {
        if (_edits.Count > 0) throw new InvalidDataException($"No sketch for stage {_edits.Keys.First()}.");
    }

    private static void Adjust(SketchPiece part, JsonObject edit)
    {
        foreach (var (key, value) in edit)
        {
            float Number(float min, float max)
            {
                float n = value!.GetValue<float>();
                return n >= min && n <= max ? n : throw new InvalidDataException($"{key} outside {min} to {max}.");
            }
            Vector3 Vector(float min, float max)
            {
                var v = value.Deserialize<Vector3>(CreatorJson.Options);
                if (value is not JsonArray { Count: 3 } || !(v.X >= min && v.X <= max && v.Y >= min && v.Y <= max && v.Z >= min && v.Z <= max))
                    throw new InvalidDataException($"Expected three {key} values from {min} to {max}.");
                return v;
            }
            T Choice<T>() where T : struct, Enum =>
                Enum.TryParse<T>(value!.GetValue<string>(), out var option) && Enum.IsDefined(option)
                    ? option : throw new InvalidDataException($"Unknown {key}.");
            switch (key)
            {
                case "stage": case "name": case "copy": break;
                case "move":
                    var delta = Vector(-30, 30);
                    part.Place.Origin += delta;
                    for (int i = 0; i < part.Motion.Path.Count; ++i) part.Motion.Path[i] += delta;
                    break;
                case "scale": part.Place.Scale = Number(.001f, 20); break;
                case "width": part.Shape.Width = Number(.001f, 60); break;
                case "height": part.Shape.Height = Number(.001f, 60); break;
                case "colour": part.Look.Colour = Vector(0, 1); break;
                case "alpha": part.Look.Alpha = Number(0, 1); break;
                case "glow": part.Look.Glow = Number(0, 1); break;
                case "surface": part.Look.Surface = Choice<SketchSurface>(); break;
                case "blend": part.Look.Blend = Choice<SketchBlend>(); break;
                case "start": part.Motion.StartAt = Number(0, 30); break;
                case "duration": part.Motion.Duration = Number(.01f, 30); break;
                case "fadeIn": part.Motion.FadeIn = Number(0, 15); break;
                case "fadeOut": part.Motion.FadeOut = Number(0, 15); break;
                case "spin": part.Motion.SpinDegreesPerSecond = Number(-3600, 3600); break;
                case "growFrom": part.Motion.GrowFrom = Number(0, 20); break;
                case "growTo": part.Motion.GrowTo = Number(0, 20); break;
                case "trail": part.Extras.Trail.Length = Number(.01f, 5); break;
                case "sparks": part.Extras.Sparks.Rate = Number(0, 500); break;
                default: throw new InvalidDataException($"Unknown piece setting {key}.");
            }
        }
    }
}
