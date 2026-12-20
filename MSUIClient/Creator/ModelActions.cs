using System.Text.Json;
using MSUIClient.Engine.UI;

namespace MSUIClient.Creator;

// This is both the player's choice of permissions and the model's vocabulary.
// The phase editor checks the same keys before it touches a recipe.
public sealed record ModelAction(string Id, string Label, string Fields, string Guidance)
{
    private static readonly ModelAction Colours = new("colours","Colours","shadow mid light edge",
        "shadow, mid, light, edge are hex RGB. Preserve dark tones to avoid white glare.");
    private static readonly ModelAction Size = new("size","Size","scale","scale 0.4..1.8.");
    private static readonly ModelAction Shape = new("shape","Shape","body aspect",
        "body is a shape. aspect height/width 0.2..4.");
    private static readonly ModelAction Interior = new("interior","Inside","inside shell",
        "inside Vortex, Sparks, Veins or Heart animates a Sphere or Crystal, Solar for a stellar Sphere, Plain for no core. shell opacity 0.15..1.");
    private static readonly ModelAction Solar = new("solar","Solar light and loops","radiance prominences outerVariation outerFlow outerRadius",
        "Only for inside Solar. radiance 0.1..1.5 brightens the core and its spill. prominences 0..8 counts arcs of plasma that rise and return. outerVariation 0..1 varies opacity. outerFlow 0..1 bends and stretches the outer material. outerRadius 0.65..1.3 places it closer to or farther from the centre without changing the flow setting.");
    private static readonly ModelAction Specks = new("particles","Core particles","coreSparks",
        "coreSparks 0..160 peak particles per second. White-hot points leave the centre in all directions at uneven speeds. Zero switches them off.");
    private static readonly ModelAction Filaments = new("plasma","Surface plasma","plasmaFlow",
        "Sphere only. plasmaFlow Crawl sends connected white filaments over the surface and back into it. Stream snakes out into the air. None switches them off.");
    private static readonly ModelAction Pulse = new("pulse","White core","whitePulse pulseStrength pulseVariation",
        "Sphere only. whitePulse 0 disables the white centre, 0.5..3 is seconds per beat. pulseStrength 0.05..1 caps brightness. pulseVariation 0..1 makes the beat less regular in timing and intensity.");
    private static readonly ModelAction Marks = new("marks","Dark patches","marks markOpacity spotVariation",
        "Sphere only. marks Crust creates broken dark plates, Spots makes recessed sunspots. None removes them. markOpacity 0.05..1 controls darkness. spotVariation 0..1 lets groups of Spots fade and deepen independently.");
    private static readonly ModelAction Spin = new("spin","Spin","spin","spin -720..720 degrees per second, rotation in place.");
    private static readonly ModelAction Accent = new("surround","Around it","accent copies tilt",
        "accent is a shape. copies 0..16 rotating accents, tilt -180..180 degrees.");
    private static readonly ModelAction Detail = new("detail","Extra detail","detail",
        "detail adds one independent ornament. Object with shape, colour (hex RGB), width and height in yards 0.02..5, " +
        "forward,left,up offsets -4..4 in yards from the stage origin, pitch and roll -360..360 degrees, " +
        "spin -720..720 degrees/s, repeat 1..12 radial copies, rise -4..4, grow 0.05..4, duration 0.2..3 for impact. " +
        "To remove this extra detail use the string None.");
    private static readonly ModelAction[] Charge = [
        new("placement","Starts","seeds","seeds is one string of 1..6 unique forward,left,height triples separated by semicolons. " +
            "Each number -4..5 yards, height 0..5. Negative forward is behind. A stationary source uses the release point."),
        new("movement","Growth and travel","moveAfter arc twist","moveAfter is the fraction spent growing before moving. " +
            "1 holds a single shape at the release point for the entire charge. For moving starts use 0..0.8. " +
            "arc -2..3 extra yards of lift and twist -2..2 turns move the whole object. They do not animate its interior."),
        new("duration","Cast time","castMs","castMs 1000,1500,2500 or 10000."),
        Colours, Shape, Interior, Solar, Specks, Filaments, Pulse, Marks, Spin, Accent, Size, Detail];
    private static readonly ModelAction[] Flight = [
        new("routes","Number and paths","paths bend","paths 1..6 distinct integer pairs [side -4..4,lift 0..8], one per outgoing projectile. bend 40..160."),
        new("speed","Speed","speed pace","speed 5,8,14 or 24, pace Steady,Accelerate,Brake,Bell or Pounce."),
        new("wake","Trails","trail trails","trail length 0.4..1.8, trails 0..5 strands."),
        Colours, Shape, Interior, Solar, Specks, Filaments, Pulse, Marks, Spin, Accent, Size, Detail];
    private static readonly ModelAction[] Impact = [
        new("echo","Arriving shape","echo","echo Expand continues the arriving shape outward. Collapse pulls the entire arriving shape and its fragments sharply inward. None omits the shape."),
        new("release","Light waves","pulses","pulses 0 leaves the ending alone. 1..4 concentrates energy into a brilliant sustained core, then sends that many translucent spherical waves outward. Follows the implosion if present."),
        new("fragments","Fragments","debris count scale tilt","debris is a shape. count 0..32, scale 0.4..1.8 for each fragment, tilt -180..180 degrees."),
        new("spread","Movement","scatter radius lift twist","scatter Burst, Ring, Fall, Rise or Implode (inward). radius 0.3..4, lift 0..5. twist -2..2 turns."),
        new("duration","Fade","afterglow","afterglow 0.5..1.75."),
        new("size","Burst size","hitSize","hitSize 0.7,1,1.4 or 1.9."),
        new("shake","Camera","shake","shake boolean."),
        Colours, Spin, Detail];

    public static IReadOnlyList<ModelAction> For(StudioPhase stage) => stage switch
    {
        StudioPhase.Charge => Charge, StudioPhase.Flight => Flight, StudioPhase.Impact => Impact,
        _ => Array.Empty<ModelAction>()
    };

    public static ModelAction[] Select(StudioPhase phase, string[]? ids)
    {
        var all = For(phase);
        if (ids == null || ids.Length == 0) return all.ToArray();
        var chosen = all.Where(a => ids.Contains(a.Id)).ToArray();
        if (chosen.Length != ids.Distinct().Count()) throw new ArgumentException("Unknown action for this phase.");
        return chosen;
    }

    public static string Changed(ModelSpell from, ModelSpell to, StudioPhase phase)
    {
        using var a = JsonDocument.Parse(from.PhaseDescription(phase));
        using var b = JsonDocument.Parse(to.PhaseDescription(phase));
        return string.Join(", ",For(phase).Where(item => item.Fields.Split(' ').Any(key =>
            a.RootElement.GetProperty(key).GetRawText() != b.RootElement.GetProperty(key).GetRawText())).Select(x => x.Label));
    }
}
