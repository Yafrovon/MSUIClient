using MSUIClient;
using System.Diagnostics;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;
using MSUIClient.World;

/// <summary>Overhead names: who may be selected, the 1.12 name colours, guild and title lines, and
/// what a crowd of names costs per frame.</summary>
internal static class UnitNameClinicalChecks
{
    public static void Run()
    {
        const uint flagged = UnitNameLaw.NotSelectable;
        Check(UnitNameLaw.Selectable(0, false, false) && !UnitNameLaw.Selectable(flagged, false, false) &&
              UnitNameLaw.Selectable(flagged, ownedByUs: true, false) &&
              UnitNameLaw.Selectable(flagged, false, ourBody: true),
            "a flagged unit is no target, unless it is ours");

        Check(UnitNameLaw.PlayerTint(true, true, true, false) == UnitNameTint.Hostile &&
              UnitNameLaw.PlayerTint(true, false, true, false) == UnitNameTint.Player &&
              UnitNameLaw.PlayerTint(false, true, false, false) == UnitNameTint.Neutral &&
              UnitNameLaw.PlayerTint(false, false, true, false) == UnitNameTint.Friendly &&
              UnitNameLaw.PlayerTint(false, false, false, false) == UnitNameTint.Player &&
              UnitNameLaw.PlayerTint(false, false, false, true) == UnitNameTint.Party &&
              UnitNameLaw.PlayerTint(false, false, true, true) == UnitNameTint.PartyPvp,
            "player name colours must follow attack relation, PvP flag and party");
        Check(UnitNameLaw.CreatureTint(FactionReaction.Hostile, false, dead: true) == UnitNameTint.Dead &&
              UnitNameLaw.CreatureTint(FactionReaction.Neutral, unfriendly: true, false) == UnitNameTint.Unfriendly &&
              UnitNameLaw.CreatureTint(FactionReaction.Neutral, false, false) == UnitNameTint.Neutral &&
              UnitNameLaw.IsPvp(0, UnitNameLaw.Pvp) && !UnitNameLaw.IsPvp(UnitNameLaw.Pvp, 0) &&
              !UnitNameLaw.IsPvp(UnitNameLaw.ImmuneToPlayer, UnitNameLaw.Pvp) && UnitNameLaw.IsPvp(UnitNameLaw.Pvp, null),
            "creature name colours, and a pet's PvP state is its owner's");
        Check(UnitNameLaw.PlateSuppressed(FactionReaction.Friendly, UnitNameLaw.TotemCreatureType) &&
              !UnitNameLaw.PlateSuppressed(FactionReaction.Hostile, UnitNameLaw.TotemCreatureType) &&
              !UnitNameLaw.PlateSuppressed(FactionReaction.Friendly, 7),
            "only our side's totems go without a plate");

        var card = new UnitNameCard();
        string[] lines = card.Update(new("Thrall", true, 0, "Knight", "Frost Guard"), "%s %s");
        Check(lines.SequenceEqual(["Knight Thrall", "<Frost Guard>"]) &&
              card.Update(new("Thrall", true, 0, null, null), "%s %s").SequenceEqual(["Thrall"]) &&
              UnitNameLaw.RankedName("%s the %s", "A", "B") == "A the B" && card.Level(60) == "60",
            "a player's name carries the rank title, and the guild on its own line");

        Check(CombatFeedbackLaw.DamagedUnit(new CombatDamageShield(1, 2, 5, 0)) == 2 &&
              CombatFeedbackLaw.DamagedUnit(new CombatDamageShield(1, 2, 0, 0)) == 0 &&
              CombatFeedbackLaw.DamagedUnit(new CombatPeriodicAura(1, 7, 9,
                  [new(CombatPeriodicKind.Damage, 30)])) == 7 &&
              CombatFeedbackLaw.DamagedUnit(new CombatPeriodicAura(1, 7, 9, [])) == 0,
            "a plate flashes for the unit that lost health, and only then");

        Measure();

        string root = ClientConfig.FindRepoRoot();
        string Read(params string[] path) => SourceText.Read(Path.Combine([root, "MSUIClient", .. path]));
        string names = Read("GameLoop", "Hud", "GameLoop.UnitNames.cs");
        string bindings = Read("GameLoop", "Panels", "GameLoop.Bindings.cs");
        string bars = Read("GameLoop", "Hud", "GameLoop.ActionBars.cs");
        string targeting = Read("GameLoop", "Combat", "GameLoop.Targeting.cs");
        Check(new[] { bindings, bars, targeting, Read("GameLoop", "Hud", "GameLoop.Nameplates.cs") }
                  .All(source => source.Contains("UnitSelectable(", StringComparison.Ordinal)),
            "hover, Tab, names and automatic targets must share one selectable rule");
        Check(names.Contains("_guildIdentityQueried.Add(guildId)", StringComparison.Ordinal) &&
              names.Contains("_guildNamesById.TryGetValue", StringComparison.Ordinal),
            "an unknown guild is asked for once, into the store the guild frame uses");
        Check(names.Contains("_entities.TryGet(ControlledGuid", StringComparison.Ordinal) &&
              !names.Contains("_net.PlayerGuid", StringComparison.Ordinal),
            "name colours are the driven body's relations");
        Check(names.Contains("NowSeconds() + UnitNameLaw.PlateFlashSeconds", StringComparison.Ordinal) &&
              Read("GameLoop", "Combat", "GameLoop.AttackStart.cs").Contains("ObservePlateDamage(value)", StringComparison.Ordinal),
            "damage must reach the plate's flash timer");
        Check(targeting.Contains("SelectionRingLaw.TargetRgb", StringComparison.Ordinal),
            "the ground rings keep their own colours");
    }

    /// <summary>Forty raid members and sixty creatures, 600 frames, against the lines built anew.</summary>
    private static void Measure()
    {
        const int units = 100, frames = 600;
        var inputs = new UnitNameInputs[units];
        var cards = new UnitNameCard[units];
        for (int i = 0; i < units; i++)
        {
            inputs[i] = i < 40 ? new($"Raider{i}", true, i == 3 ? 0x2u : 0u, "Knight", "Frost Guard")
                : new($"Creature {i}", false, 0, null, i % 3 == 0 ? "Vendor" : null);
            cards[i] = new UnitNameCard();
        }
        (double Ms, long Bytes) Time(Func<int, string[]> lines)
        {
            for (int i = 0; i < units; i++) lines(i);
            long before = GC.GetAllocatedBytesForCurrentThread();
            var clock = Stopwatch.StartNew();
            for (int frame = 0; frame < frames; frame++)
                for (int i = 0; i < units; i++) lines(i);
            return (clock.Elapsed.TotalMilliseconds / frames, (GC.GetAllocatedBytesForCurrentThread() - before) / frames);
        }
        var built = Time(i => NameplateUiLaw.CreatureSubnameLine(true, inputs[i].Below) is { } below
            ? [NameplateUiLaw.NameLine(inputs[i].Name, inputs[i].IsPlayer, inputs[i].PlayerFlags), below]
            : [NameplateUiLaw.NameLine(inputs[i].Name, inputs[i].IsPlayer, inputs[i].PlayerFlags)]);
        var kept = Time(i => cards[i].Update(inputs[i], "%s %s"));
        Console.WriteLine($"  names for 40 players + 60 creatures, per frame: built anew {built.Ms * 1000:0.0} us, " +
            $"{built.Bytes} bytes; kept {kept.Ms * 1000:0.0} us, {kept.Bytes} bytes");
        Check(built.Bytes > 0 && kept.Bytes == 0, "unchanged names must not allocate");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
