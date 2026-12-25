using MSUIClient;
using MSUIClient.Engine.UI;
using MSUIClient.Net;

/// <summary>Character sheet: weapon skill, relic slot, item cooldowns, honor rank; standing and war.</summary>
internal static class CharacterSheetClinicalChecks
{
    public static void Run()
    {
        Check(CharacterSheetLaw.WeaponSkill(300, 5, 10) == (315, 10) && CharacterSheetLaw.WeaponSkill(0, 5, 0) == (0, 0) &&
              CharacterSheetLaw.WeaponSkill(5, 0, -20) == (0, -5) &&
              CharacterSheetLaw.WeaponSkillLine(2, 7) == 43 && CharacterSheetLaw.WeaponSkillLine(2, 13) == 162 &&
              CharacterSheetLaw.WeaponSkillLine(2, 19) == 228 && CharacterSheetLaw.WeaponSkillLine(4, 6) == 0,
            "the Attack row prints the skill of the weapon in hand");
        var fields = new ObjectFields();
        fields.SetU32(ObjectFields.PLAYER_SKILL_INFO_1_1, 43);
        fields.SetU32((ushort)(ObjectFields.PLAYER_SKILL_INFO_1_1 + 1), 300 | 300u << 16);
        fields.SetU32((ushort)(ObjectFields.PLAYER_SKILL_INFO_1_1 + 2), 10 | 5u << 16);
        fields.SetU32(ObjectFields.PLAYER_FIELD_BYTES2, 0x0000_0180);
        Check(fields.PlayerSkillParts(43) == (300, 5, 10) && fields.PlayerSkillParts(44) == default &&
              fields.PlayerHonorProgress == 0x80,
            "skill bonuses: temporary in the low half, permanent in the high; honor bar in byte zero");

        Check(CharacterSheetLaw.HasRelicSlot(2) && CharacterSheetLaw.HasRelicSlot(7) && CharacterSheetLaw.HasRelicSlot(11) &&
              !CharacterSheetLaw.HasRelicSlot(3) && CharacterSheetLaw.ShowsRangedStats(3, true) &&
              !CharacterSheetLaw.ShowsRangedStats(3, false) && !CharacterSheetLaw.ShowsRangedStats(11, true) &&
              PaperDollUiLaw.FitsEquipmentSlot(28, CharacterSheetLaw.RangedSlot),
            "paladins, shamans and druids have a relic slot and no ranged stats");
        Check(CharacterSheetLaw.ShowsCooldown(9, 0, null) && CharacterSheetLaw.ShowsCooldown(9, -1, -1) &&
              !CharacterSheetLaw.ShowsCooldown(9, 3, 0) && !CharacterSheetLaw.ShowsCooldown(0, 0, null),
            "an item with no charge left shows no cooldown");
        Check(CharacterSheetLaw.RankNumber(0) == 0 && CharacterSheetLaw.RankNumber(5) == 1 && CharacterSheetLaw.RankNumber(18) == 14 &&
              CharacterSheetLaw.RankNumber(4) == -1 && CharacterSheetLaw.RankIcon(4) is null &&
              CharacterSheetLaw.RankIcon(14) == @"Interface\PvPRankBadges\PvPRank10",
            "stored honor rank 5 is Rank 1");

        const byte seen = ReputationFrameUiLaw.Visible, war = ReputationFrameUiLaw.AtWar;
        Check(ReputationFrameUiLaw.AfterStanding(seen, 2, 1) == (seen | war) &&
              ReputationFrameUiLaw.AfterStanding(seen | war, 2, 3) == seen &&
              ReputationFrameUiLaw.AfterStanding(seen | war, 3, 3) == (seen | war) &&
              ReputationFrameUiLaw.AfterStanding(seen | war, 0, 1) == (seen | war) &&
              ReputationFrameUiLaw.AfterStanding(seen, 3, 2) == seen,
            "falling to Hostile is war, a rise above it ends the war, and nothing else changes it");

        string root = ClientConfig.FindRepoRoot();
        using (var mpq = new MSUIClient.Formats.MpqMount(Path.Combine(root, "GameData", "Data")))
            Check(mpq.ReadFile(@"Interface\Paperdoll\UI-PaperDoll-Slot-Relic.blp") is not null &&
                  mpq.ReadFile(@"Interface\PvPRankBadges\PvPRank01.blp") is not null, "relic slot or rank badge art is missing");
        string Read(string file) => SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop", "Panels", file));
        string page = Read("GameLoop.CharacterPage.cs"), reputation = Read("GameLoop.Reputation.cs");
        Check(!page.Contains("\"Attack\", speed", StringComparison.Ordinal) &&
              !page.Contains("\"GameFontNormal\", \"Honor\"", StringComparison.Ordinal) &&
              page.Contains("DrawItemCooldown(dl, min, s, item, instance)", StringComparison.Ordinal) &&
              Read("GameLoop.CharacterSheet.cs").Contains("ActionsFor(ControlledGuid)", StringComparison.Ordinal),
            "the sheet must show skill, rank and worn cooldowns of the driven body");
        Check(reputation.Contains("if (opcode == Op.SMSG_INITIALIZE_FACTIONS) ResetReputationFolds();", StringComparison.Ordinal),
            "a reputation gain must not unfold the list");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
