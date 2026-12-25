using System.Numerics;

namespace MSUIClient.Engine.UI;

/// <summary>
/// Buffs, debuffs and pets on the party frames: the aura lists of the group packets, which name only
/// the slots that changed, and the 1.12 seats around a 128x53 PartyMemberFrame.
/// </summary>
public static class PartyAuraLaw
{
    public const int FrameDebuffs = 4, PanelBuffs = 16, PanelDebuffs = 8, PanelColumns = 8;
    public const float IconSize = 15, IconStep = 17;

    /// <summary>
    /// One aura list after an update. Bit n of the slot mask says the list carries slot n, spells in
    /// slot order, 0 for a slot that became empty. Without a mask the list is the whole truth.
    /// </summary>
    public static (ushort[]? Spells, uint? Slots) Merge(ushort[]? before, uint? beforeSlots,
        ushort[]? changed, uint? changedSlots)
    {
        if (changed is null) return (before, beforeSlots);
        if (changedSlots is not { } slots) return (changed, null);
        var bySlot = new SortedDictionary<int, ushort>();
        Put(bySlot, before, beforeSlots ?? 0);
        Put(bySlot, changed, slots);
        uint kept = 0;
        foreach (int slot in bySlot.Keys) kept |= 1u << slot;
        return (bySlot.Values.ToArray(), kept);
    }

    private static void Put(SortedDictionary<int, ushort> bySlot, ushort[]? spells, uint slots)
    {
        for (int slot = 0, next = 0; slot < 32 && next < (spells?.Length ?? 0); slot++)
        {
            if ((slots & 1u << slot) == 0) continue;
            ushort spell = spells![next++];
            if (spell == 0) bySlot.Remove(slot);
            else bySlot[slot] = spell;
        }
    }

    // The RTS option's role badge sits on the portrait's lower right corner; everything moves off it.
    public static Vector2 DebuffMin(int index, bool roleBadge) => new((roleBadge ? 54 : 48) + index * IconStep, 32);

    public static readonly Vector2 PetSize = new(64, 26);
    public static readonly Vector2 PetPortraitMin = new(3, 3), PetHealthMin = new(23, 6), PetHealthSize = new(35, 4);
    public const float PetPortraitSize = 18;
    public static Vector2 PetMin(bool roleBadge) => new(23, roleBadge ? 51 : 43);
    public static Vector2 PetDebuffMin(int index) => new(24 + index * IconStep, 16);
    /// <summary>How far a member's pet pushes the members below it down.</summary>
    public static float PetRise(bool roleBadge) => roleBadge ? 24 : 16;

    /// <summary>A pet is shown for a member who is here and has one; the Command View keeps its own stack.</summary>
    public static bool ShowsPet(bool enabled, bool commandView, bool connected, ulong pet) =>
        enabled && !commandView && connected && pet != 0;

    public static float Stride(IReadOnlyList<bool> pets, int index, bool roleBadge)
    {
        float y = PartyFrameUiLaw.PetlessStride * index;
        for (int i = 0; i < index && i < pets.Count; i++)
            if (pets[i]) y += PetRise(roleBadge);
        return y;
    }

    // PartyMemberBuffTooltip: buffs in rows of eight, the debuffs from the next row on.
    public static readonly Vector2 PanelMin = new(47, 30);
    public static Vector2 PanelIcon(int index, bool harmful, int buffs) => new(
        9 + index % PanelColumns * IconStep,
        9 + (index / PanelColumns + (harmful ? Rows(buffs) : 0)) * IconStep);
    public static Vector2 PanelSize(int buffs, int debuffs) => new(
        Math.Min(PanelColumns, Math.Max(buffs, debuffs)) * IconStep + 15,
        (Rows(buffs) + Rows(debuffs)) * IconStep + 15);
    private static int Rows(int icons) => (icons + PanelColumns - 1) / PanelColumns;
}
