using System.Globalization;
using System.Numerics;
using System.Text.Json.Serialization;

namespace MSUIClient.Engine.UI;

public enum StudioPhase { All, Charge, Flight, Impact }

// A local paint and geometry override. The shared sculpture remains the source for
// untouched stages, including recipes created before individual edits existed.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StudioLook(string Shadow, string Mid, string Light, string Edge,
    string Body, string Accent, float Aspect, float Spin, int Copies, float Tilt,
    string Inside, float Shell, float Scale, float Twist, float Radiance = 1, int Prominences = 5, int CoreSparks = 0,
    string PlasmaFlow = "None", float WhitePulse = 0, string Marks = "None", float MarkOpacity = .82f,
    float PulseStrength = 1, float PulseVariation = 0, float SpotVariation = 0, float OuterVariation = 0, float OuterFlow = 0,
    float OuterRadius = 1)
{
    internal bool Valid()
    {
        StudioSculpture.Colour(Shadow);
        StudioSculpture.Colour(Mid);
        StudioSculpture.Colour(Light);
        StudioSculpture.Colour(Edge);
        return StudioSculpture.Shapes.Contains(Body) && StudioSculpture.Shapes.Contains(Accent) &&
            (Inside is "Plain" or "Vortex" or "Sparks" or "Veins" or "Heart" ||
                Inside == "Solar" && Body == "Sphere") &&
            Radiance is >= .1f and <= 1.5f && Prominences is >= 0 and <= 8 && CoreSparks is >= 0 and <= 160 &&
            (PlasmaFlow == "None" || Body=="Sphere" && PlasmaFlow is "Crawl" or "Stream") &&
            (WhitePulse==0 || Body=="Sphere" && WhitePulse is >= .5f and <= 3f) &&
            PulseStrength is >= .05f and <= 1 && PulseVariation is >= 0 and <= 1 &&
            SpotVariation is >= 0 and <= 1 && OuterVariation is >= 0 and <= 1 && OuterFlow is >= 0 and <= 1 &&
            OuterRadius is >= .65f and <= 1.3f &&
            (Marks=="None" || Body=="Sphere" && Marks is "Crust" or "Spots") && MarkOpacity is >= .05f and <= 1 &&
            Shell is >= .15f and <= 1 && Scale is >= .4f and <= 1.8f &&
            Aspect is >= .2f and <= 4 && Spin is >= -720 and <= 720 && Copies is >= 0 and <= 16 &&
            Tilt is >= -180 and <= 180 && Twist is >= -2 and <= 2;
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StudioDetail
{
    public required string Phase { get; init; }
    public required string Shape { get; init; }
    public required string Colour { get; init; }
    public float Width { get; init; } = .2f;
    public float Height { get; init; } = .5f;
    public float Forward { get; init; }
    public float Left { get; init; }
    public float Up { get; init; }
    public float Pitch { get; init; }
    public float Roll { get; init; }
    public float Spin { get; init; }
    public int Repeat { get; init; } = 1;
    public float Grow { get; init; } = 1;
    public float Duration { get; init; } = 1;
    public float Rise { get; init; }

    internal bool Valid()
    {
        StudioSculpture.Colour(Colour);
        return Phase is "Flight" or "Impact" or "Charge" && StudioSculpture.Shapes.Contains(Shape) &&
            Width is >= .02f and <= 5 && Height is >= .02f and <= 5 && Repeat is >= 1 and <= 12 &&
            Forward is >= -4 and <= 4 && Left is >= -4 and <= 4 && Up is >= -4 and <= 4 &&
            Pitch is >= -360 and <= 360 && Roll is >= -360 and <= 360 && Spin is >= -720 and <= 720 &&
            Grow is >= .05f and <= 4 && Duration is >= .2f and <= 3 && Rise is >= -4 and <= 4;
    }
}

// A compact, value-comparable layout for the three independently compiled Sketch stages.
// Coordinates are in the caster frame, in yards. No names refer to spells or assets.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StudioSculpture
{
    public required string Seeds { get; init; }
    public required string Body { get; init; }
    public required string Accent { get; init; }
    public required string Debris { get; init; }
    public required string Shadow { get; init; }
    public required string Mid { get; init; }
    public required string Light { get; init; }
    public required string Edge { get; init; }
    public required string School { get; init; }
    public float Arc { get; init; }
    // Fraction of the gather reserved for growing in place. 1 = fixed at release.
    public float MoveAfter { get; init; }
    public float Twist { get; init; }
    public float Merge { get; init; } = 1;
    public float Aspect { get; init; } = 1;
    public float Spin { get; init; }
    public int Copies { get; init; }
    public float Tilt { get; init; }
    public float Radius { get; init; } = 1;
    public float Lift { get; init; } = 1;
    public int Count { get; init; } = 8;
    public bool Feed { get; init; }
    public string Inside { get; init; } = "Plain";
    public float Radiance { get; init; } = 1;
    public int Prominences { get; init; } = 5;
    public int CoreSparks { get; init; }
    public string PlasmaFlow { get; init; } = "None";
    public float WhitePulse { get; init; }
    public float PulseStrength { get; init; } = 1;
    public float PulseVariation { get; init; }
    public float SpotVariation { get; init; }
    public float OuterVariation { get; init; }
    public float OuterFlow { get; init; }
    public float OuterRadius { get; init; } = 1;
    public string Marks { get; init; } = "None";
    public float MarkOpacity { get; init; } = .82f;
    public float Shell { get; init; } = 1;
    public int Trails { get; init; } = 5;
    public string Scatter { get; init; } = "Burst";
    public string Echo { get; init; } = "None";
    public int Pulses { get; init; }
    internal float FocusTime(float tempo) => Echo=="Collapse" || Scatter=="Implode" ? .33f*tempo : 0;
    internal float WaveTime(int index, float tempo) => FocusTime(tempo)+.14f+index*.225f*tempo;
    public StudioLook? EchoLook { get; init; }
    public StudioLook? ChargeLook { get; init; }
    public StudioLook? FlightLook { get; init; }
    public StudioLook? ImpactLook { get; init; }

    public StudioLook Look(StudioPhase stage) => (stage switch
    {
        StudioPhase.Charge => ChargeLook, StudioPhase.Flight => FlightLook,
        StudioPhase.Impact => ImpactLook, _ => null
    }) ?? new(Shadow, Mid, Light, Edge, Body, Accent, Aspect, Spin, Copies, Tilt, Inside, Shell, 1, Twist,
        Radiance, Prominences, CoreSparks, PlasmaFlow, WhitePulse, Marks, MarkOpacity, PulseStrength, PulseVariation, SpotVariation, OuterVariation, OuterFlow, OuterRadius);

    internal StudioSculpture Painted(StudioLook v) => this with
    {
        Shadow=v.Shadow, Mid=v.Mid, Light=v.Light, Edge=v.Edge, Body=v.Body, Accent=v.Accent,
        Aspect=v.Aspect, Spin=v.Spin, Copies=v.Copies, Tilt=v.Tilt, Inside=v.Inside, Shell=v.Shell, Twist=v.Twist,
        Radiance=v.Radiance, Prominences=v.Prominences, CoreSparks=v.CoreSparks, PlasmaFlow=v.PlasmaFlow, WhitePulse=v.WhitePulse,
        Marks=v.Marks, MarkOpacity=v.MarkOpacity, PulseStrength=v.PulseStrength,
        PulseVariation=v.PulseVariation, SpotVariation=v.SpotVariation, OuterVariation=v.OuterVariation, OuterFlow=v.OuterFlow,
        OuterRadius=v.OuterRadius
    };
    public StudioDetail? Layer1 { get; init; }
    public StudioDetail? Layer2 { get; init; }
    public StudioDetail? Layer3 { get; init; }
    public StudioDetail? ChargeDetail { get; init; }
    public StudioDetail? FlightDetail { get; init; }
    public StudioDetail? ImpactDetail { get; init; }

    public StudioDetail? Detail(StudioPhase stage) => stage switch
    {
        StudioPhase.Charge => ChargeDetail, StudioPhase.Flight => FlightDetail,
        StudioPhase.Impact => ImpactDetail, _ => null
    };

    internal static readonly string[] Schools = ["Physical","Holy","Fire","Nature","Frost","Shadow","Arcane"];
    internal static readonly string[] Shapes = ["Sphere","Torus","Cone","Crescent","Crystal","Blade","Star","Disc","Beam"];
    public static Vector3 Colour(string hex)
    {
        if (hex?.TrimStart('#') is not { Length: 6 } rgb ||
            !uint.TryParse(rgb,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out uint c))
            throw new ArgumentException("Expected a six-digit RGB colour.");
        return new Vector3(c>>16,(c>>8)&255,c&255)/255;
    }

    public Vector3[] Points()
    {
        static float Number(string x) => float.TryParse(x, NumberStyles.Float,CultureInfo.InvariantCulture,out float f)
            && f is >= -4 and <= 5 ? f : throw new ArgumentException("Seed coordinates out of bounds.");
        if (Seeds is not { Length: >0 and <= 180 }) throw new ArgumentException("Provide starting positions.");
        var points = Seeds.Split(';',StringSplitOptions.RemoveEmptyEntries).Select(s =>
        {
            var p = s.Split(',');
            if (p.Length != 3) throw new ArgumentException("Expected three numbers per point.");
            return new Vector3(Number(p[0]),Number(p[1]),Number(p[2]));
        }).ToArray();
        if (points.Length is <1 or >6 || points.Distinct().Count()!=points.Length || points.Any(v => v.Z < 0))
            throw new ArgumentException("Use one to six distinct seed positions above ground.");
        return points;
    }

    public bool Valid()
    {
        try
        {
            Points();
            if (!Look(StudioPhase.All).Valid() || ChargeLook?.Valid() == false ||
                FlightLook?.Valid() == false || ImpactLook?.Valid() == false || EchoLook?.Valid() == false) return false;
            if (Layer1?.Valid() == false || Layer2?.Valid() == false || Layer3?.Valid() == false) return false;
            if (ChargeDetail != null && (ChargeDetail.Phase != "Charge" || !ChargeDetail.Valid()) ||
                FlightDetail != null && (FlightDetail.Phase != "Flight" || !FlightDetail.Valid()) ||
                ImpactDetail != null && (ImpactDetail.Phase != "Impact" || !ImpactDetail.Valid())) return false;
        }
        catch (ArgumentException) { return false; }
        return Schools.Contains(School) && Shapes.Contains(Debris) &&
            Trails is >= 0 and <= 5 && Scatter is "Burst" or "Ring" or "Fall" or "Rise" or "Implode" &&
            Echo is "None" or "Expand" or "Collapse" && Pulses is >= 0 and <= 4 &&
            Arc is >= -2 and <= 3 && MoveAfter is >= 0 and <= 1 &&
            (MoveAfter != 1 || Points().Length == 1) && Merge is >= .5f and <= 4 &&
            Radius is >= .3f and <= 4 && Lift is >= 0 and <= 5 && Count is >= 0 and <= 32;
    }
}
