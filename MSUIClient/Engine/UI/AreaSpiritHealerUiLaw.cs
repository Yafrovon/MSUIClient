using System.Numerics;

namespace MSUIClient.Engine.UI;

public static class AreaSpiritHealerUiLaw
{
    public const string PopupType = "AREA_SPIRIT_HEAL";
    public const uint WaitingAura = 2584;
    public const float PickupRange = 20f;
    /// <summary>A guide once picked up is kept a little beyond the distance that finds one.</summary>
    public const float KeepRange = 22f;

    /// <summary>
    /// The guide a ghost belongs to: the one it has while that is in reach, else one that is near
    /// enough, else none (0). The caller asks for the wave time when the answer is a new guide.
    /// </summary>
    public static ulong Guide(ulong held, IEnumerable<(ulong Guid, float DistanceSquared)> guides)
    {
        ulong near = 0;
        foreach ((ulong guid, float distanceSquared) in guides)
        {
            if (guid == held && distanceSquared <= KeepRange * KeepRange) return held;
            if (distanceSquared <= PickupRange * PickupRange) near = guid;
        }
        return near;
    }

    public static StaticPopupCoordinatorLaw.Definition Definition(uint remainingMilliseconds) => new(
        PopupType, WhileDead: true, HideOnEscape: true, HasAccept: true,
        HasOnShow: true, HasOnHide: true, TimeoutSeconds: remainingMilliseconds / 1000d);

    // The active shipped dialog has only button1=Cancel; the old two-button entry is commented out.
    public static Vector2 ButtonMin(float textHeight) => new(
        (StaticPopupCoordinatorLaw.BaseWidth - StaticPopupCoordinatorLaw.ButtonWidth) / 2,
        DuelFrameUiLaw.PopupButtonTop(textHeight));

    public static (int Amount, bool Minutes) Countdown(double seconds) => seconds < 60
        ? ((int)Math.Ceiling(Math.Max(0, seconds)), false)
        : ((int)Math.Ceiling(seconds / 60), true);
}
