using System.Numerics;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient.Engine.UI;

/// <summary>What a spell's button needs to know besides <see cref="CasterState"/>.</summary>
public readonly record struct ActionButtonFacts(
    bool MissingReagent = false,
    bool MissingTool = false,
    bool WrongForm = false,
    bool NotReactive = false,
    bool CooldownOnHold = false,
    bool CanPay = true);

/// <summary>
/// The action button's own decisions: grey, blue or bright, whether a count is shown, whether range
/// is asked at all, and when a press turns into a drag.
/// </summary>
public static class ActionButtonLaw
{
    // UNIT_FIELD_FLAGS the 1.12 button reads: in combat, confused, fleeing. A stun, a silence and a
    // pacify refuse the press but never grey the bar.
    private const uint ButtonUnitFlags =
        CasterStateLaw.InCombat | CasterStateLaw.Confused | CasterStateLaw.Fleeing;

    private const uint TradeSkillEffect = 47;

    /// <summary>
    /// The part of the caster's state a button shows. 1.12 leaves movement, sitting, being indoors
    /// and an existing pet to the press; greying on them would blink the bar with every step.
    /// </summary>
    public static CasterState ButtonState(in CasterState caster) => caster with
    {
        UnitFlags = caster.UnitFlags & ButtonUnitFlags,
        StandState = 0, Moving = false, Indoors = false, HasPet = false, HasCharm = false,
    };

    /// <summary>Same rules as the press (<see cref="CasterStateLaw"/>), power last: only a spell
    /// that lacks nothing else shows the blue "not enough mana" tint.</summary>
    public static ButtonUsability SpellUsability(in SpellInfo spell, in CasterState caster,
        in ActionButtonFacts facts)
    {
        if (spell.EffectIds?.FirstOrDefault() == TradeSkillEffect) return ButtonUsability.Usable;
        if (CasterStateLaw.Refusal(spell, ButtonState(caster)) is not null ||
            facts.MissingReagent || facts.MissingTool || facts.WrongForm || facts.NotReactive ||
            facts.CooldownOnHold && spell.CooldownOnEvent) return ButtonUsability.Unusable;
        return facts.CanPay ? ButtonUsability.Usable : ButtonUsability.NotEnoughPower;
    }

    /// <summary>An item button: none left (and none worn) is grey, else the on-use spell decides.</summary>
    public static ButtonUsability ItemUsability(int count, bool worn, ButtonUsability? onUseSpell,
        bool controlLost) =>
        count <= 0 && !worn ? ButtonUsability.Unusable
            : onUseSpell ?? (controlLost ? ButtonUsability.Unusable : ButtonUsability.Usable);

    /// <summary>One copy's share of the button's count: its charges when the template has a finite
    /// number of them (neither 0 nor -1), else its stack.</summary>
    public static int CountWeight(int templateCharges0, int? instanceCharges, uint stack) =>
        MultiActionBarUiLaw.RequiresLiveCharges(templateCharges0)
            ? Math.Abs(instanceCharges ?? templateCharges0)
            : (int)Math.Max(1, stack);

    /// <summary>
    /// Whether the selection may colour the key at all: a heal held over an enemy, or an attack over
    /// a friend or a corpse, has no range to show.
    /// </summary>
    public static bool RangeApplies(in SpellInfo spell, in CastTargetCandidate target) =>
        CastTargetLaw.Resolve(spell, target, null, autoSelfCast: false).Kind == CastTargetKind.Unit;

    /// <summary>1.12 starts a drag after one percent of the screen diagonal, at any UI scale.</summary>
    public static bool DragStarted(Vector2 press, Vector2 mouse, Vector2 display)
    {
        float distance = display.Length() * .01f;
        return distance > 0f && Vector2.DistanceSquared(press, mouse) >= distance * distance;
    }
}
