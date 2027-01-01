namespace MSUIClient.Engine;

/// <summary>World-only previews. Save their stable IDs, never copy these recipes into
/// the player's display options. Cycling leaves the active camera and HUD alone.</summary>
public sealed record RenderingTrial(string Id, string Title, StorybookStyle Style,
    float Brush = 1f, float Tint = 0f)
{
    // Keep the three isolated Northshire studies available beside two brighter palettes.
    private static readonly RenderingTrial[] Choices =
    [
        new("blue-hills", "Blue hills", Isolated(air: 1)),
        new("woodland", "Woodland ink", Isolated(foliage: 1)),
        new("soft-edges", "Soft edges", Isolated(finish: 1)),
        new("spring", "Spring meadow", new() { SoftPixels = 0, Scenery = 0, SunShadows = 0, Light = .32f, Palette = .22f, Contact = .64f,
            Masonry = .45f, Air = .84f }, Brush: .26f, Tint: 1f),
        new("amber", "Amber light", new() { SoftPixels = 0, Scenery = 0, SunShadows = 0, Light = .64f, Palette = .4f, Figures = .64f,
            Terrain = .68f, Foliage = .48f, Finish = .85f }, Brush: .56f, Tint: -1f),
    ];

    private static StorybookStyle Isolated(float air = 0, float foliage = 0, float finish = 0)
    {
        var style = StorybookStyle.Original();
        (style.Air, style.Foliage, style.Finish) = (air, foliage, finish);
        return style;
    }

    public static readonly string[] Titles = Array.ConvertAll(Choices, choice => choice.Title);
    public static int Index(string id)
    {
        for (int i = 0; i < Choices.Length; i++)
            if (Choices[i].Id == id) return i;
        return 0;
    }

    public static RenderingTrial At(int index) => Choices[(index % Choices.Length + Choices.Length) % Choices.Length];
    public static RenderingTrial? Active(GameSettings.DisplaySettings display) =>
        display.RenderingTrials ? At(Index(display.RenderingTrialId)) : null;
}
