using MSUIClient;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;
using Law = MSUIClient.Engine.UI.RefusalSpeechLaw;

/// <summary>The spoken refusals: which refusal says which line, in whose voice, one at a time.</summary>
internal static class RefusalSpeechClinicalChecks
{
    public static void Run()
    {
        Check(Law.TryLine("ERR_OUT_OF_MANA", out byte mana) && mana == 0x0f &&
              Law.TryLine("ERR_INV_FULL", out byte full) && full == 0 &&
              Law.TryLine("ERR_NOT_ENOUGH_MONEY", out byte money) && money == 0x28 &&
              Law.TryLine("ERR_CANT_EQUIP_LEVEL_I", out byte level) && level == 2 &&
              !Law.TryLine("ERR_BADATTACKPOS", out _) && !Law.TryLine("You are dead.", out _) &&
              !Law.TryLine(null, out _),
            "refusal keys and VocalUISounds lines drifted, or a text is taken for a key");

        var spell = new Law.SpellFacts(0, 0, 0, 0);
        string? Mine(byte reason, Law.SpellFacts facts, bool target = true) =>
            Law.SpellKey(SpellCastResultNames.Name(reason), facts, pet: false, target);
        string? Gate(string reason, Law.SpellFacts facts, bool target = true) =>
            Law.SpellKey(reason, facts, pet: false, target);
        Check(Mine(0x4D, spell) == "ERR_OUT_OF_MANA" &&
              Mine(0x4D, spell with { PowerType = 1 }) == "ERR_OUT_OF_RAGE" &&
              Mine(0x4D, spell with { PowerType = 3 }) == "ERR_OUT_OF_ENERGY" &&
              Mine(0x4D, spell with { PowerType = 2 }) is null &&
              Mine(0x4D, spell with { PowerType = uint.MaxValue - 1 }) is null &&
              Gate("LOCAL_NO_POWER", spell) == "ERR_OUT_OF_MANA" &&
              Law.SpellKey("LOCAL_NO_POWER", null, false, true) is null,
            "not enough mana, rage or energy says the wrong line");
        Check(Mine(0x3C, spell) == "ERR_SPELL_COOLDOWN" &&
              Mine(0x3C, spell with { Attributes = 0x10 }) == "ERR_ABILITY_COOLDOWN" &&
              Mine(0x3C, spell with { Category = 11 }) == "ERR_FOOD_COOLDOWN" &&
              Mine(0x3C, spell with { Category = 4 }) == "ERR_POTION_COOLDOWN" &&
              Mine(0x28, spell) == "ERR_ITEM_COOLDOWN" &&
              Gate("LOCAL_COOLDOWN", spell with { Attributes = 0x10 }) == "ERR_ABILITY_COOLDOWN" &&
              Gate("LOCAL_ITEM_COOLDOWN", spell with { Category = 4 }) == "ERR_POTION_COOLDOWN",
            "a cooldown says the wrong line");
        Check(Mine(0x59, spell) == "ERR_SPELL_OUT_OF_RANGE" &&
              Gate($"LOCAL_{CastTargetReason.OutOfRange}", spell) == "ERR_SPELL_OUT_OF_RANGE" &&
              Gate($"LOCAL_{CastTargetReason.TooClose}", spell) is null &&
              Mine(0x09, spell) == "ERR_GENERIC_NO_TARGET" &&
              Gate(CastTargetReason.NoValidUnit.ToString(), spell, target: false) == "ERR_GENERIC_NO_TARGET" &&
              Gate(CastTargetReason.NoValidUnit.ToString(), spell) is null &&
              Mine(0x2F, spell) == "ERR_NOAMMO_S" &&
              Mine(0x0A, spell with { Targets = 0x10 }) == "ERR_INVALID_ITEM_TARGET" &&
              Mine(0x0A, spell) is null && Mine(0x23, spell) is null && Mine(0x2A, spell) is null,
            "range, target, ammo or a silent reason says the wrong line");
        // Our own gate may report a server reason under its own prefix.
        Check(Gate("LOCAL_" + SpellCastResultNames.Name(0x2F), spell) == "ERR_NOAMMO_S",
            "a local gate's server reason lost its voice");
        Check(Law.SpellKey(SpellCastResultNames.Name(0x59), spell, pet: true, true) is null &&
              Law.SpellKey(SpellCastResultNames.Name(0x3C), spell with { Category = 11 }, pet: true, true)
                  == "ERR_SPELL_COOLDOWN",
            "a pet's refusal speaks only for cooldown and power");
        Check(Law.VendorBuyKey(2) == "ERR_NOT_ENOUGH_MONEY" && Law.VendorBuyKey(7) is null &&
              Law.TaxiKey(3) == "ERR_TAXINOTENOUGHMONEY" && Law.TaxiKey(8) is null,
            "vendor or flight master refusals say the wrong line");
        Check(Law.MaySpeak(true, true, false) && !Law.MaySpeak(true, true, true) &&
              !Law.MaySpeak(false, true, false) && !Law.MaySpeak(true, false, false) &&
              new GameSettings.AudioSettings().EnableErrorSpeech,
            "refusals must speak by default, one at a time, and obey the option");
        Check(OptionsSearchUiLaw.Find("error speech").Any(group => group.Page == OptionsSearchPage.Sound) &&
              OptionsSearchUiLaw.Find("background").Any(group => group.Page == OptionsSearchPage.Sound),
            "the new sound options cannot be found by searching");

        VocalUiSoundCatalog rows = VocalUiSoundCatalog.FromRows(
            (0x0f, 1, 100, 200), (0x0f, 1, 101, 201), (0x0f, 2, 0, uint.MaxValue));
        Check(rows.TryGet(0x0f, 1, 0, out uint man) && man == 100 &&
              rows.TryGet(0x0f, 1, 1, out uint woman) && woman == 200 &&
              !rows.TryGet(0x0f, 2, 0, out _) && !rows.TryGet(0x0f, 2, 1, out _),
            "race, sex, first-row or no-sound lookup drifted");

        string root = ClientConfig.FindRepoRoot();
        string Panel(string file) => SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop", "Panels", file));
        string speech = Panel("GameLoop.RefusalSpeech.cs");
        Check(Panel("GameLoop.Loot.cs").Contains("SpeakRefusal(text, key);", StringComparison.Ordinal) &&
              speech.Contains("_entities.TryGet(ControlledGuid, out WorldEntity body)", StringComparison.Ordinal) &&
              speech.Contains("_audioMixer.IsLive(_refusalVoice)", StringComparison.Ordinal) &&
              !speech.Contains("PlayerGuid", StringComparison.Ordinal) &&
              Panel("GameLoop.Inventory.cs").Contains("return NoteRefusalKey(format, key);", StringComparison.Ordinal),
            "refusal speech is unwired or speaks for someone other than the driven body");

        if (ScenerySoundClinicalChecks.OpenArchives() is not { } mpq) return;
        VocalUiSoundCatalog catalog = VocalUiSoundCatalog.Load(mpq)
            ?? throw new InvalidDataException("VocalUISounds.dbc missing");
        SoundEntriesCatalog kits = SoundEntriesCatalog.Load(mpq)!;
        foreach (string key in new[] { "ERR_OUT_OF_MANA", "ERR_OUT_OF_RAGE", "ERR_SPELL_COOLDOWN",
                     "ERR_ABILITY_COOLDOWN", "ERR_SPELL_OUT_OF_RANGE", "ERR_INV_FULL", "ERR_NOT_ENOUGH_MONEY" })
        {
            Law.TryLine(key, out byte line);
            for (uint race = 1; race <= 8; race++)
                for (int sex = 0; sex < 2; sex++)
                    Check(catalog.TryGet(line, race, sex, out uint kit) && kits.TryGet(kit, out SoundEntry entry) &&
                          !entry.Looping && entry.Variants.Any(variant => mpq.ReadFile(variant.Path) is not null),
                        $"{key} has no voice for race {race} sex {sex}");
        }
        // The "annoyed" columns are empty promises in this build; should an archive ever fill
        // them, this says so.
        DbcFile table = DbcFile.Parse(mpq.ReadFile(VocalUiSoundCatalog.MpqPath)!)!;
        int annoyed = Enumerable.Range(0, table.RecordCount)
            .Count(row => kits.TryGet(table.GetUInt(row, 5), out _) || kits.TryGet(table.GetUInt(row, 6), out _));
        Check(annoyed == 0, $"{annoyed} annoyed line(s) now exist and are not played");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
