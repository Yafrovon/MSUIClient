namespace MSUIClient.Engine.UI;

/// <summary>What the character sheet reads off the shown body: weapon skill, relic slot, honor rank.</summary>
public static class CharacterSheetLaw
{
    public const int RangedSlot = 17;
    public const uint Unarmed = 162;
    private const uint WeaponClass = 2;

    // SkillLine.dbc ids by weapon subclass; 0 has no skill.
    private static readonly uint[] WeaponSkills =
        [44, 172, 45, 46, 54, 160, 229, 43, 55, 0, 136, 0, 0, Unarmed, 0, 173, 176, 253, 226, 228, 356];

    public static uint WeaponSkillLine(uint itemClass, uint subclass) =>
        itemClass == WeaponClass && subclass < WeaponSkills.Length ? WeaponSkills[subclass] : 0;

    /// <summary>The number the row prints and the bonus that colours it. The permanent bonus is part
    /// of the skill once it is trained, and a malus cannot take the total below zero.</summary>
    public static (int Total, int Bonus) WeaponSkill(int value, int permanent, int temporary)
    {
        int trained = value == 0 ? 0 : value + permanent;
        int bonus = trained + temporary < 0 ? -trained : temporary;
        return (trained + bonus, bonus);
    }

    /// <summary>Paladins, shamans and druids carry a relic where the others carry a bow.</summary>
    public static bool HasRelicSlot(byte playerClass) => playerClass is 2 or 7 or 11;

    public static bool ShowsRangedStats(byte playerClass, bool rangedWorn) =>
        rangedWorn && !HasRelicSlot(playerClass);

    /// <summary>A worn or carried item with no charge left shows no cooldown.</summary>
    public static bool ShowsCooldown(uint useSpell, int templateCharges, int? chargesLeft) =>
        useSpell != 0 && (templateCharges == 0 || chargesLeft != 0);

    /// <summary>The number shown for a stored honor rank: 5 is Rank 1, and 1 to 4 are the
    /// dishonorable ranks below zero.</summary>
    public static int RankNumber(byte rank) => rank switch
    {
        0 or > 18 => 0,
        >= 5 => rank - 4,
        _ => rank - 5,
    };

    public static string? RankIcon(byte rank) => RankNumber(rank) is > 0 and int number
        ? $@"Interface\PvPRankBadges\PvPRank{number:00}" : null;
}
