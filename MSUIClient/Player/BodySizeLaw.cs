namespace MSUIClient.Player;

/// <summary>A body's collision size in yards: half its width, its height and the ledge it steps onto.</summary>
public readonly record struct BodySize(float HalfWidth, float Height, float Step)
{
    public bool Valid => float.IsFinite(HalfWidth) && float.IsFinite(Height) && float.IsFinite(Step) &&
        HalfWidth > 0.05f && Height > 0.2f && Step > 0.05f;
}

/// <summary>
/// 1.12 body size. CreatureModelData carries a width and a height for every model; the unit's scale
/// field multiplies both, and the step height is that scale over the display's own, so every race
/// steps one yard and a body made larger or smaller by an aura steps more or less.
///
/// The model is the unit's NATIVE display: a druid in cat form or a player turned into a sheep keeps
/// its own width, and changes size only as far as the form changes the scale. Riding changes nothing.
/// </summary>
public static class BodySizeLaw
{
    /// <summary>The size of a unit whose model has no collision box.</summary>
    public const float DefaultHalfWidth = 1f / 3f;
    public const float DefaultHeight = 2.0277777f;
    public const float DefaultStep = 1f;

    /// <summary>The largest body the solver takes. World bosses are wider than any door in the game.</summary>
    public const float MaxHalfWidth = 3f;

    public static BodySize For(float modelWidth, float modelHeight, float unitScale, float displayScale)
    {
        if (!(displayScale > 0f) || !float.IsFinite(displayScale)) displayScale = 1f;
        if (!(unitScale > 0f) || !float.IsFinite(unitScale)) unitScale = displayScale;
        float scale = MathF.Max(unitScale, displayScale);
        bool sized = modelWidth > 0f && float.IsFinite(modelWidth);
        float half = sized ? modelWidth * scale * 0.5f : DefaultHalfWidth;
        float height = (modelHeight > 0f && float.IsFinite(modelHeight) ? modelHeight : DefaultHeight) * scale;
        return new BodySize(MathF.Min(half, MaxHalfWidth), height, sized ? scale / displayScale : DefaultStep);
    }
}
