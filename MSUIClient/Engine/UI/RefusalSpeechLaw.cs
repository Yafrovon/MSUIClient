namespace MSUIClient.Engine.UI;

/// <summary>
/// What the character says when the client or the server refuses something ("Not enough mana").
/// A refusal is identified by its message key or its cast result, never by the text on screen, so
/// the voice follows whatever language and wording the archives carry. The line numbers are the
/// second column of VocalUISounds.dbc; a key without a line stays silent.
/// </summary>
public static class RefusalSpeechLaw
{
    /// <summary>VocalUISounds.dbc numbers its lines below this.</summary>
    public const int LineCount = 0x44;

    private static readonly Dictionary<string, byte> Lines = new(StringComparer.Ordinal)
    {
        ["ERR_INV_FULL"] = 0x00,
        ["ERR_NOAMMO_S"] = 0x01,
        ["ERR_CANT_EQUIP_LEVEL_I"] = 0x02,
        ["ERR_CANT_EQUIP_EVER"] = 0x03,
        ["ERR_DROP_BOUND_ITEM"] = 0x04,
        ["ERR_ITEM_COOLDOWN"] = 0x05,
        ["ERR_FOOD_COOLDOWN"] = 0x07,
        ["ERR_OUT_OF_RANGE"] = 0x0a,
        ["ERR_INVALID_ATTACK_TARGET"] = 0x0b,
        ["ERR_SPELL_COOLDOWN"] = 0x0c,
        ["ERR_SPELL_ALREADY_KNOWN_S"] = 0x0d,
        ["ERR_OUT_OF_MANA"] = 0x0f,
        ["ERR_BANKSLOT_INSUFFICIENT_FUNDS"] = 0x16,
        ["ERR_NOT_A_BAG"] = 0x19,
        ["ERR_BAG_IN_BAG"] = 0x1a,
        ["ERR_WRONG_SLOT"] = 0x1b,
        ["ERR_AMMO_ONLY"] = 0x1c,
        ["ERR_WRONG_BAG_TYPE_SUBCLASS"] = 0x1c,
        ["ERR_BAG_FULL"] = 0x1d,
        ["ERR_ITEM_MAX_COUNT"] = 0x1e,
        ["ERR_LOOT_DIDNT_KILL"] = 0x1f,
        ["ERR_LOOT_BAD_FACING"] = 0x20,
        ["ERR_LOOT_LOCKED"] = 0x21,
        ["ERR_LOOT_TOO_FAR"] = 0x23,
        ["ERR_NO_ATTACK_TARGET"] = 0x26,
        ["ERR_NOT_ENOUGH_MONEY"] = 0x28,
        ["ERR_GUILDEMBLEM_NOTENOUGHMONEY"] = 0x28,
        ["ERR_CANT_EQUIP_SKILL"] = 0x29,
        ["ERR_2HANDED_EQUIPPED"] = 0x2a,
        ["ERR_NOT_EQUIPPABLE"] = 0x2c,
        ["ERR_GENERIC_NO_TARGET"] = 0x2d,
        ["ERR_SPELL_OUT_OF_RANGE"] = 0x2e,
        ["ERR_POTION_COOLDOWN"] = 0x2f,
        ["ERR_PROFICIENCY_NEEDED"] = 0x30,
        ["ERR_MUST_EQUIP_ITEM"] = 0x31,
        ["ERR_ABILITY_COOLDOWN"] = 0x32,
        ["ERR_CANT_USE_ITEM"] = 0x33,
        ["ERR_INVALID_ITEM_TARGET"] = 0x33,
        ["ERR_CHEST_IN_USE"] = 0x34,
        ["ERR_TAXINOTENOUGHMONEY"] = 0x36,
        ["ERR_USE_TOO_FAR"] = 0x39,
        ["ERR_TRADE_BOUND_ITEM"] = 0x3b,
        ["ERR_TRADE_QUEST_ITEM"] = 0x3b,
        ["ERR_MAIL_QUEST_ITEM"] = 0x3b,
        ["ERR_MAIL_BOUND_ITEM"] = 0x3b,
        ["ERR_AUCTION_QUEST_ITEM"] = 0x3b,
        ["ERR_AUCTION_BOUND_ITEM"] = 0x3b,
        ["ERR_ITEM_LOCKED"] = 0x3d,
        ["ERR_USE_LOCKED"] = 0x3d,
        ["ERR_DOOR_LOCKED"] = 0x3d,
        ["ERR_BUTTON_LOCKED"] = 0x3d,
        ["ERR_OUT_OF_RAGE"] = 0x3f,
        ["ERR_OUT_OF_ENERGY"] = 0x40,
    };

    public static bool TryLine(string? key, out byte line)
    {
        line = 0;
        return key is not null && Lines.TryGetValue(key, out line);
    }

    /// <summary>The facts of the refused spell the choice of line depends on.</summary>
    public readonly record struct SpellFacts(
        uint Attributes, uint Category, uint PowerType, uint Targets);

    private const uint IsAbility = 0x10;
    private const uint TargetsItem = 0x10;
    private static bool IsFood(uint category) => category is 10 or 11;
    private static bool IsPotion(uint category) => category is 4 or 9;

    /// <summary>
    /// The message key behind a refused cast. Reasons arrive as the server's SPELL_FAILED_* name or
    /// as our own gate's LOCAL_* name for the same refusal; anything else says nothing.
    /// </summary>
    public static string? SpellKey(string reason, SpellFacts? spell, bool pet, bool hasTarget)
    {
        if (reason.StartsWith("LOCAL_", StringComparison.Ordinal)) reason = reason[6..];
        if (reason.StartsWith("SPELL_FAILED_", StringComparison.Ordinal)) reason = reason[13..];
        SpellFacts facts = spell ?? default;
        switch (reason)
        {
            case "NOT_READY" or "COOLDOWN":
                if (!pet && IsFood(facts.Category)) return "ERR_FOOD_COOLDOWN";
                if (!pet && IsPotion(facts.Category)) return "ERR_POTION_COOLDOWN";
                return (facts.Attributes & IsAbility) != 0
                    ? "ERR_ABILITY_COOLDOWN" : "ERR_SPELL_COOLDOWN";
            case "NO_POWER" when spell is not null:
                return facts.PowerType switch
                {
                    0 => "ERR_OUT_OF_MANA",
                    1 => "ERR_OUT_OF_RAGE",
                    3 => "ERR_OUT_OF_ENERGY",
                    _ => null,
                };
        }
        if (pet) return null;
        return reason switch
        {
            "ITEM_NOT_READY" or "ITEM_COOLDOWN" =>
                IsPotion(facts.Category) ? "ERR_POTION_COOLDOWN" : "ERR_ITEM_COOLDOWN",
            "BAD_IMPLICIT_TARGETS" => "ERR_GENERIC_NO_TARGET",
            "NoValidUnit" => hasTarget ? null : "ERR_GENERIC_NO_TARGET",
            "OUT_OF_RANGE" or "OutOfRange" => "ERR_SPELL_OUT_OF_RANGE",
            "NEED_AMMO" => "ERR_NOAMMO_S",
            "BAD_TARGETS" => (facts.Targets & TargetsItem) != 0 ? "ERR_INVALID_ITEM_TARGET" : null,
            "INVALID_ITEM_TARGET" or "ITEM_TARGET" => "ERR_INVALID_ITEM_TARGET",
            _ => null,
        };
    }

    /// <summary>SMSG_BUY_FAILED reason to message key; 1.12 speaks the money refusal only.</summary>
    public static string? VendorBuyKey(byte reason) => reason == 2 ? "ERR_NOT_ENOUGH_MONEY" : null;

    /// <summary>SMSG_ACTIVATETAXIREPLY code to message key.</summary>
    public static string? TaxiKey(uint code) => code == 3 ? "ERR_TAXINOTENOUGHMONEY" : null;

    /// <summary>
    /// A line starts only when the option is on and nothing is being said: held-down keys repeat a
    /// refusal many times a second and must not pile up or restart the voice.
    /// </summary>
    public static bool MaySpeak(bool enabled, bool worldReady, bool alreadySpeaking) =>
        enabled && worldReady && !alreadySpeaking;
}
