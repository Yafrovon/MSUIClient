using System.Numerics;
using MSUIClient.Net;

namespace MSUIClient.Engine.UI;

/// <summary>Which pet the stable shows, how it is named, and the seats around its picture.</summary>
public static class StablePetUiLaw
{
    public const float PaneHeight = 176f;
    public const float IconSize = 18f;
    public const string FamilyIconFallback = @"Interface\Icons\INV_Misc_QuestionMark";
    public static readonly Vector2 RotateSize = new(35f, 35f);
    public static readonly Vector2 FoodSize = new(24f, 23f);

    /// <summary>The chosen pet while it is still here, else the one at your side, else the first stabled.</summary>
    public static uint Shown(StableList list, uint selected)
    {
        if (selected != 0 && list.Pets.Any(pet => pet.PetNumber == selected)) return selected;
        if (list.Active is { } active) return active.PetNumber;
        return list.Pets.Length > 0 ? list.Pets[0].PetNumber : 0;
    }

    /// <summary>A pet out in the world shows its own body, one in the stable its kind's.</summary>
    public static int DisplayId(in StabledPet pet, uint livePetNumber, int liveDisplay, uint templateDisplay) =>
        pet.IsActive && livePetNumber == pet.PetNumber && liveDisplay > 0 ? liveDisplay : (int)templateDisplay;

    public static string InfoLine(in StabledPet pet, string levelTemplate, string? family)
    {
        string line = $"{pet.Name} {levelTemplate.Replace("%d", pet.Level.ToString())}";
        return string.IsNullOrWhiteSpace(family) ? line : $"{line} {family.Trim()}";
    }

    public static string Loyalty(in StabledPet pet) =>
        PetPaperDollUiLaw.LoyaltyName((byte)Math.Min(pet.Loyalty, byte.MaxValue));
}
