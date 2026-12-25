namespace MSUIClient.Engine.UI;

/// <summary>LOOT_BIND and USE_BIND: the plain Okay/Cancel popups that ask before an item binds.</summary>
public static class BindConfirmUiLaw
{
    public const string LootType = "LOOT_BIND";
    public const string UseType = "USE_BIND";

    public static bool IsType(string type) => type is LootType or UseType;

    public static string TextKey(string type) => type == UseType ? "USE_NO_DROP" : "LOOT_NO_DROP";
    public static string FallbackText(string type) => type == UseType
        ? "Using this item will bind it to you." : "Looting this item will bind it to you.";

    public static StaticPopupCoordinatorLaw.Definition Definition(string type) => new(
        type, HideOnEscape: true, HasAccept: true, HasCancel: true, HasOnHide: true, Exclusive: true);

    public static (int Slot, StaticPopupCoordinatorLaw.Instance Instance)? Visible(
        StaticPopupCoordinatorLaw.Slots slots)
    {
        if (slots.First is { } first && IsType(first.Definition.Type)) return (1, first);
        if (slots.Second is { } second && IsType(second.Definition.Type)) return (2, second);
        return null;
    }
}
