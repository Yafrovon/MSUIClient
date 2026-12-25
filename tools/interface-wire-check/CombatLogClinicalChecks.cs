using System.Diagnostics;
using System.Numerics;
using System.Text.RegularExpressions;
using MSUIClient;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;
using Msg = MSUIClient.Engine.UI.ChatFrameLaw.MsgType;
using Unit = MSUIClient.Engine.UI.CombatLogUnit;

/// <summary>Runs the combat log on events and compares its lines with the sentences the player's
/// own GlobalStrings give, filled here by a second formatter.</summary>
internal static class CombatLogClinicalChecks
{
    private const ulong Me = 1, Friend = 2, Stranger = 3, Enemy = 4, Pet = 5;
    private const ulong Boar = 0xF130_0000_0100_0001, Wolf = 0xF130_0000_0200_0002;
    private const uint Bolt = 100, Strike = 101, Mend = 102, Hidden = 103, Totem = 104;

    private static Dictionary<string, string> _strings = [];

    public static void Run()
    {
        _strings = LoadStrings();
        Templates();
        TypesAndDefaults();
        Swings();
        Spells();
        PeriodicAndPower();
        Auras();
        Deaths();
        Others();
        Gates();
        History();
        TabMenu();
        Experience();
        Burst();
    }

    private static Dictionary<string, string> LoadStrings()
    {
        string data = Path.Combine(ClientConfig.FindRepoRoot(), "GameData", "Data");
        using var mpq = new MpqMount(data);
        string lua = System.Text.Encoding.UTF8.GetString(
            mpq.ReadFile(@"Interface\FrameXML\GlobalStrings.lua") ??
            throw new InvalidDataException("GlobalStrings.lua missing"));
        return Regex.Matches(lua, "^(\\w+) = \"((?:[^\"\\\\]|\\\\.)*)\";", RegexOptions.Multiline)
            .GroupBy(match => match.Groups[1].Value)
            .ToDictionary(group => group.Key,
                group => group.Last().Groups[2].Value.Replace("\\\"", "\""));
    }

    /// <summary>Every sentence that exists takes exactly the arguments the law hands it.</summary>
    private static void Templates()
    {
        var families = typeof(CombatLogLaw).GetFields()
            .Where(field => field.FieldType == typeof(CombatLogFamily))
            .Select(field => (CombatLogFamily)field.GetValue(null)!)
            .Concat(Enumerable.Range(0, 6).Select(kind => CombatLogLaw.Environmental((byte)kind)!)).ToArray();
        Check(families.Length > 70 && families.Select(family => family.Index).Distinct().Count() ==
            families.Length, "a combat sentence shares another's cache slot");
        var bad = new List<string>();
        foreach (CombatLogFamily family in families)
        {
            int found = 0;
            for (int variant = 0; variant < CombatLogFamily.Variants; variant++)
            {
                if (!_strings.TryGetValue(family.Key(variant), out string? text)) continue;
                found++;
                int wanted = Regex.Matches(text, "%(?:\\d+\\$)?[sd]").Count;
                if (wanted != family.Arguments(variant).Length)
                    bad.Add($"{family.Key(variant)}: '{text}' has {family.Arguments(variant).Length} values");
            }
            if (found == 0) bad.Add($"{family.Stem}: no such sentence");
        }
        Check(bad.Count == 0, "combat sentences do not fit their strings: " + string.Join("; ", bad));
    }

    private static void TypesAndDefaults()
    {
        Check(CombatLogLaw.Melee(Unit.Me, Unit.Creature, false) == Msg.CombatSelfHits &&
              CombatLogLaw.Melee(Unit.MyPet, Unit.Creature, true) == Msg.CombatPetMisses &&
              CombatLogLaw.Melee(Unit.Party, Unit.Creature, false) == Msg.CombatPartyHits &&
              CombatLogLaw.Melee(Unit.FriendlyPlayer, Unit.Creature, false) == Msg.CombatFriendlyPlayerHits &&
              CombatLogLaw.Melee(Unit.Party, Unit.Me, false) == Msg.CombatHostilePlayerHits &&
              CombatLogLaw.Melee(Unit.Creature, Unit.Me, true) == Msg.CombatCreatureVsSelfMisses &&
              CombatLogLaw.Melee(Unit.Creature, Unit.PartyPet, false) == Msg.CombatCreatureVsPartyHits &&
              CombatLogLaw.Melee(Unit.Creature, Unit.Creature, true) == Msg.CombatCreatureVsCreatureMisses,
            "a swing took another row's chat type");
        Check(CombatLogLaw.Spell(Unit.Me, Unit.Creature, true) == Msg.SpellSelfBuff &&
              CombatLogLaw.Spell(Unit.HostilePlayer, Unit.Me, false) == Msg.SpellHostilePlayerDamage &&
              CombatLogLaw.Spell(Unit.Creature, Unit.Creature, true) == Msg.SpellCreatureVsCreatureBuff &&
              CombatLogLaw.Periodic(Unit.Me, false) == Msg.SpellPeriodicSelfDamage &&
              CombatLogLaw.Periodic(Unit.HostilePet, true) == Msg.SpellPeriodicHostilePlayerBuffs &&
              CombatLogLaw.Periodic(Unit.Creature, true) == Msg.SpellPeriodicCreatureBuffs,
            "a spell or an aura took another row's chat type");
        Check(ChatFrameLaw.VisibleInTab(Msg.CombatSelfHits, 1) &&
              !ChatFrameLaw.VisibleInTab(Msg.CombatSelfHits, 0) &&
              ChatFrameLaw.VisibleInTab(Msg.CombatHostileDeath, 1) &&
              ChatFrameLaw.VisibleInTab(Msg.SpellPeriodicCreatureDamage, 1) &&
              !ChatFrameLaw.VisibleInTab(Msg.CombatPartyHits, 1) &&
              !ChatFrameLaw.VisibleInTab(Msg.SpellCreatureVsPartyDamage, 1) &&
              !ChatFrameLaw.VisibleInTab(Msg.SpellAuraGoneOther, 1) &&
              !ChatFrameLaw.VisibleInTab(Msg.SpellFailedLocalPlayer, 1),
            "the Combat Log tab does not start with 1.12's rows");
        Check(ChatFrameLaw.Color(Msg.CombatCreatureVsSelfHits) == 0xff2f2fffu &&
              ChatFrameLaw.Color(Msg.SpellSelfDamage) == 0xff00ffffu &&
              ChatFrameLaw.Color(Msg.CombatSelfHits) == 0xffffffffu,
            "combat lines lost their shipped colours");
        Check(ChatFrameLaw.IsCombatType(Msg.CombatPartyHits) && ChatFrameLaw.IsCombatType(Msg.CombatXpGain) &&
              !ChatFrameLaw.IsCombatType(Msg.Say), "/combatlog and /chatlog share a line");
    }

    private static CombatMeleeSwing Swing(ulong by, ulong on, uint damage, uint hit = 0, uint state = 1,
        uint absorb = 0, int resist = 0, uint blocked = 0, uint school = 0, uint spell = 0) =>
        new(by, on, hit, damage, state, absorb, resist, blocked, school, spell);

    private static void Swings()
    {
        Says(Swing(Me, Boar, 12), Msg.CombatSelfHits, "COMBATHITSELFOTHER", "Boar", 12);
        Says(Swing(Me, Boar, 24, 0x80), Msg.CombatSelfHits, "COMBATHITCRITSELFOTHER", "Boar", 24);
        Says(Swing(Boar, Me, 5), Msg.CombatCreatureVsSelfHits, "COMBATHITOTHERSELF", "Boar", 5);
        Says(Swing(Friend, Boar, 7, school: 2), Msg.CombatPartyHits, "COMBATHITSCHOOLOTHEROTHER",
            "Friend", "Boar", 7, _strings["SPELL_SCHOOL2_NAME"]);
        Says(Swing(Me, Boar, 0, 0x10), Msg.CombatSelfMisses, "MISSEDSELFOTHER", "Boar");
        Says(Swing(Boar, Me, 0, state: 2), Msg.CombatCreatureVsSelfMisses, "VSDODGEOTHERSELF", "Boar");
        Says(Swing(Boar, Me, 0, state: 3), Msg.CombatCreatureVsSelfMisses, "VSPARRYOTHERSELF", "Boar");
        Says(Swing(Boar, Me, 0, state: 5), Msg.CombatCreatureVsSelfMisses, "VSBLOCKOTHERSELF", "Boar");
        Says(Swing(Boar, Me, 0, 0x20, absorb: 9), Msg.CombatCreatureVsSelfMisses, "VSABSORBOTHERSELF", "Boar");
        Says(Swing(Me, Boar, 0, 0x40, resist: 9), Msg.CombatSelfMisses, "VSRESISTSELFOTHER", "Boar");
        Trailer(Swing(Me, Boar, 9, 0x4000), "GLANCING_TRAILER");
        Trailer(Swing(Boar, Me, 99, 0x8000), "CRUSHING_TRAILER");
        Trailer(Swing(Boar, Me, 9, absorb: 4), "ABSORB_TRAILER", 4);
        Trailer(Swing(Boar, Me, 9, blocked: 3), "BLOCK_TRAILER", 3);
        Trailer(Swing(Boar, Me, 9, resist: 2), "RESIST_TRAILER", 2);
        Trailer(Swing(Boar, Me, 9, resist: -2), "VULNERABLE_TRAILER", 2);
        // An ability's swing that was dodged is told by the ability's own miss line.
        Silent(Swing(Me, Boar, 0, state: 2, spell: Strike), "an ability's dodge was told twice");
    }

    private static void Trailer(CombatEvent happened, string key, params object[] values)
    {
        var world = new World();
        new CombatLogWriter(world).Post(happened);
        Check(world.Lines.Count == 1 && world.Lines[0].Text.EndsWith(Fill(key, values), StringComparison.Ordinal),
            $"{key} missing from '{world.Lines.FirstOrDefault().Text}'");
    }

    private static void Spells()
    {
        string fire = _strings["SPELL_SCHOOL2_NAME"];
        CombatSpellDamage Hit(ulong by, ulong on, uint damage, uint info = 0, uint absorb = 0,
            uint spell = Bolt, byte school = 2) =>
            new(by, on, spell, damage, school, absorb, 0, false, 0, info);
        Says(Hit(Me, Boar, 50), Msg.SpellSelfDamage, "SPELLLOGSCHOOLSELFOTHER", "Bolt", "Boar", 50, fire);
        Says(Hit(Me, Boar, 90, 2), Msg.SpellSelfDamage, "SPELLLOGCRITSCHOOLSELFOTHER", "Bolt", "Boar", 90, fire);
        Says(Hit(Me, Boar, 30, spell: Strike, school: 0), Msg.SpellSelfDamage, "SPELLLOGSELFOTHER",
            "Strike", "Boar", 30);
        Says(Hit(Boar, Me, 0, absorb: 20), Msg.SpellCreatureVsSelfDamage, "SPELLLOGABSORBOTHERSELF", "Boar", "Bolt");
        Silent(Hit(Me, Boar, 5, spell: Hidden), "a hidden spell was written");
        Silent(Hit(Me, Boar, 5, school: 9), "a school without a name was written");
        Says(new CombatHeal(Me, Friend, Mend, 200, false), Msg.SpellSelfBuff, "HEALEDSELFOTHER",
            "Mend", "Friend", 200);
        // 1.12's own quirk: a friend's spell on you has the hostile row, which the tab shows.
        Says(new CombatHeal(Friend, Me, Mend, 300, true), Msg.SpellHostilePlayerBuff, "HEALEDCRITOTHERSELF",
            "Friend", "Mend", 300);
        foreach ((byte code, string stem) in new (byte, string)[] { (1, "SPELLMISS"), (2, "SPELLRESIST"),
                     (3, "SPELLDODGED"), (4, "SPELLPARRIED"), (5, "SPELLBLOCKED"), (7, "SPELLIMMUNE") })
            Told(writer => writer.CastMisses(Me, Bolt, [new(Boar, code)]), Msg.SpellSelfDamage,
                stem + "SELFOTHER", "Bolt", "Boar");
        Told(writer => writer.CastStarts(Boar, Bolt, 2500), Msg.SpellCreatureVsCreatureDamage,
            "SPELLCASTOTHERSTART", "Boar", "Bolt");
        Told(writer => writer.CastFails(Me, Bolt, "Out of range."), Msg.SpellFailedLocalPlayer,
            "SPELLFAILCASTSELF", "Bolt", "Out of range");
    }

    private static void PeriodicAndPower()
    {
        string fire = _strings["SPELL_SCHOOL2_NAME"];
        Says(new CombatPeriodicAura(Me, Boar, Bolt, [new(CombatPeriodicKind.Damage, 15, 2)]),
            Msg.SpellPeriodicCreatureDamage, "PERIODICAURADAMAGESELFOTHER", "Boar", 15, fire, "Bolt");
        Says(new CombatPeriodicAura(Friend, Me, Mend, [new(CombatPeriodicKind.Heal, 40)]),
            Msg.SpellPeriodicSelfBuffs, "PERIODICAURAHEALOTHERSELF", 40, "Friend", "Mend");
        Says(new CombatEnergize(Me, Me, Mend, 1, 100), Msg.SpellSelfBuff, "POWERGAINSELFSELF",
            10, _strings["RAGE"], "Mend");
        Says(new CombatEnergize(Me, Me, Mend, 0, 100), Msg.SpellSelfBuff, "POWERGAINSELFSELF",
            100, _strings["MANA"], "Mend");
        Says(new CombatDamageShield(Me, Boar, 6, 2), Msg.SpellDamageShieldsOnSelf, "DAMAGESHIELDSELFOTHER",
            6, fire, "Boar");
        Says(new CombatEnvironmentalDamage(Me, 2, 120, 0, 0), Msg.CombatSelfHits,
            "VSENVIRONMENTALDAMAGE_FALLING_SELF", 120);
    }

    private static void Auras()
    {
        Told(writer => writer.Aura(Me, Mend, helpful: true, gone: false), Msg.SpellPeriodicSelfBuffs,
            "AURAADDEDSELFHELPFUL", "Mend");
        Told(writer => writer.Aura(Boar, Bolt, helpful: false, gone: false), Msg.SpellPeriodicCreatureDamage,
            "AURAADDEDOTHERHARMFUL", "Boar", "Bolt");
        Told(writer => writer.Aura(Me, Mend, helpful: true, gone: true), Msg.SpellAuraGoneSelf,
            "AURAREMOVEDSELF", "Mend");
        Told(writer => writer.Aura(Boar, Bolt, helpful: false, gone: true), Msg.SpellAuraGoneOther,
            "AURAREMOVEDOTHER", "Bolt", "Boar");
        Told(writer => writer.Aura(Boar, Bolt, helpful: false, gone: false, stacks: 3),
            Msg.SpellPeriodicCreatureDamage, "AURAAPPLICATIONADDEDOTHERHARMFUL", "Boar", "Bolt", 3);
        Says(new CombatDispel(Me, Friend, false, [Bolt]), Msg.SpellBreakAura, "AURADISPELOTHER", "Friend", "Bolt");
    }

    private static void Deaths()
    {
        Told(writer => writer.Death(Boar, 0, 1), Msg.CombatHostileDeath, "UNITDIESOTHER", "Boar");
        Told(writer => writer.Death(Me, 0, 1), Msg.CombatFriendlyDeath, "UNITDIESSELF");
        Told(writer => writer.Death(Friend, 0, 1), Msg.CombatFriendlyDeath, "UNITDIESOTHER", "Friend");
        Told(writer => writer.Death(Wolf, Totem, 1), Msg.CombatHostileDeath, "UNITDESTROYEDOTHER", "Wolf");
        Says(new CombatPartyKill(Me, Boar), Msg.CombatHostileDeath, "SELFKILLOTHER", "Boar");
        Says(new CombatPartyKill(Friend, Boar), Msg.CombatHostileDeath, "PARTYKILLOTHER", "Boar", "Friend");
        // The experience line already says it dies.
        var world = new World();
        var log = new CombatLogWriter(world);
        log.NoteAward(Boar, 10);
        log.Death(Boar, 0, 10.2);
        Check(world.Lines.Count == 0, "a kill with experience also wrote its death");
        log.Death(Boar, 0, 40);
        Check(world.Lines.Count == 1, "experience silenced a later death");
    }

    private static void Others()
    {
        Says(new CombatSpellExecution(Friend, Strike, [new(68, [new ExecuteInterrupt(Boar, Bolt)])]),
            Msg.SpellPartyDamage, "SPELLINTERRUPTOTHEROTHER", "Friend", "Boar", "Bolt");
        Says(new CombatSpellExecution(Me, Mend, [new(24, [new ExecuteItem(7)])]), Msg.SpellTradeskills,
            "TRADESKILL_LOG_FIRSTPERSON", "Item 7");
        Says(new CombatSpellExecution(Me, Bolt, [new(3, [])]), Msg.SpellSelfDamage, "SPELLTERSE_SELF", "Bolt");
        Says(new CombatEnchantment(Me, Friend, 7, 9, 0), Msg.SpellItemEnchantments,
            "ITEMENCHANTMENTADDOTHERSELF", "Friend", "Charm", "Item 7");
        Says(new CombatEnchantment(Me, 0, 7, 9, 0), Msg.SpellItemEnchantments,
            "ITEMENCHANTMENTREMOVESELF", "Charm", "Item 7");
        Told(writer => writer.Honor(Enemy, 40, "Knight"), Msg.CombatHonorGain, "COMBATLOG_HONORGAIN",
            "Enemy", "Knight", 40);
        Told(writer => writer.Honor(0, 200, ""), Msg.CombatHonorGain, "COMBATLOG_HONORAWARD", 200);
        Told(writer => writer.Notice(CombatLogLaw.EquipmentWorn), Msg.CombatMiscInfo, "DURABILITYDAMAGE_DEATH");
    }

    private static void Gates()
    {
        int Written(Action<World> arrange, CombatEvent happened)
        {
            var world = new World();
            arrange(world);
            new CombatLogWriter(world).Post(happened);
            return world.Lines.Count;
        }
        Check(Written(world => world.Far[Boar] = 200, Swing(Me, Boar, 5)) == 1, "my own hit was too far");
        Check(Written(world => (world.Far[Boar], world.Far[Wolf]) = (31, 31), Swing(Wolf, Boar, 5)) == 0 &&
              Written(world => (world.Far[Boar], world.Far[Wolf]) = (29, 200), Swing(Wolf, Boar, 5)) == 1,
            "two creatures' fight is not heard from 30 yards");
        Check(Written(world => (world.Far[Stranger], world.Far[Boar]) = (49, 200), Swing(Stranger, Boar, 5)) == 1 &&
              Written(world => (world.Far[Stranger], world.Far[Boar]) = (51, 200), Swing(Stranger, Boar, 5)) == 0,
            "a player's fight is not heard from 50 yards");
        Check(Written(world => world.Streamed.Remove(Boar), Swing(Me, Boar, 5)) == 0,
            "a target out of view was written");

        // A type nobody shows is dropped before anything but its two units is asked for.
        var quiet = new World { Shown = _ => false };
        var log = new CombatLogWriter(quiet);
        log.Post(Swing(Me, Boar, 5));
        log.Post(new CombatSpellDamage(Me, Boar, Bolt, 5, 2, 0, 0, false, 0, 0));
        log.Aura(Boar, Bolt, false, false);
        Check(quiet.Lines.Count == 0 && quiet.SpellsAsked == 0 && quiet.DistancesAsked == 0,
            "a filtered line still did its work");

        // Without a name the line waits; when the wait is over it is written with what is known.
        var nameless = new World { Nameless = true };
        CombatLogLine line = new(Msg.CombatSelfHits, CombatLogLaw.Hit, 1, Me, Boar, new() { Amount = 5 });
        Check(!nameless.Words.TryCompose(line, nameless, force: false, out _) &&
              nameless.Words.TryCompose(line, nameless, force: true, out string? text) &&
              text == Fill("COMBATHITSELFOTHER", "Unknown", 5), "a line did not wait for its name");
    }

    /// <summary>Each tab keeps its own 128 lines, and wraps a line once.</summary>
    private static void History()
    {
        var history = new ChatHistory(2, 128);
        history.Add("hello", Msg.Say, ChatFrameLaw.VisibleInTab);
        for (int i = 0; i < 1000; i++)
            history.Add($"line {i}", Msg.CombatSelfHits, ChatFrameLaw.VisibleInTab);
        Check(history.Count(0) == 1 && history.Texts(0).Single() == "hello" && history.Count(1) == 128 &&
              history.Texts(1).First() == "line 872", "the combat log pushed chat out of its own tab");
        int measured = 0;
        var rows = new List<UiTextMarkupLine>();
        int Read(float width) => history.Rows(1, 1f, width, type => ChatFrameLaw.VisibleInTab(type, 1),
            ChatFrameLaw.Color, text => { measured++; return text.Length * 6; }, rows);
        Check(Read(400) == 128 && rows.Count == 128 && Read(400) == 0, "unread rows miscounted");
        measured = 0;
        history.Add("one more", Msg.CombatSelfHits, ChatFrameLaw.VisibleInTab);
        Check(Read(400) == 1 && measured is > 0 and < 40, $"old lines were wrapped again ({measured} measures)");
        measured = 0;
        Read(200);
        Check(measured > 100, "a new width kept the old wrapping");
        history.Add("unseen", Msg.CombatPartyHits, ChatFrameLaw.VisibleInTab);
        Check(history.Count(1) == 128 && history.Texts(1).Last() == "one more", "a filtered line was stored");
    }

    /// <summary>Every type the combat log writes can be ticked, once, under a name of 1.12's.</summary>
    private static void TabMenu()
    {
        ChatTabMenuRow[] rows = ChatTabMenuUiLaw.Root.Where(row => row.LabelKey is not null)
            .SelectMany(row => ChatTabMenuUiLaw.Rows(row.Nested)).ToArray();
        Msg[] written = Enum.GetValues<Msg>().Where(CombatLogLaw.Owns).ToArray();
        Check(written.All(type => rows.Count(row => row.Type == type) == 1),
            "a combat type is missing from the tab menu");
        string[] unnamed = ChatTabMenuUiLaw.Root.Concat(rows)
            .Where(row => row.LabelKey is { } key && !_strings.ContainsKey(key))
            .Select(row => row.LabelKey!).ToArray();
        Check(unnamed.Length == 0, "tab menu names not in GlobalStrings: " + string.Join(", ", unnamed));
    }

    private static void Experience()
    {
        string Strings(string key, string fallback) => _strings.GetValueOrDefault(key, fallback);
        Check(ChatFrameLaw.FormatXpGain("Boar", 52, 17, 1f, Strings) ==
                  Fill("COMBATLOG_XPGAIN_EXHAUSTION1", "Boar", 52, "+17", "Rested") &&
              ChatFrameLaw.FormatXpGain("Boar", 120, 0, 1.25f, Strings) ==
                  Fill("COMBATLOG_XPGAIN_FIRSTPERSON_GROUP", "Boar", 120, 24) &&
              ChatFrameLaw.FormatXpGain("Boar", 50, 0, .5f, Strings) ==
                  Fill("COMBATLOG_XPGAIN_FIRSTPERSON_RAID", "Boar", 50, 50) &&
              ChatFrameLaw.FormatXpGain(null, 300, 0, 1f, Strings) ==
                  Fill("COMBATLOG_XPGAIN_FIRSTPERSON_UNNAMED", 300) &&
              ChatFrameLaw.FormatXpGain("Boar", 120, 10, 1.25f) ==
                  "Boar dies, you gain 120 experience. (+10 exp Rested bonus, +24 group bonus)",
            "experience lines lost their rested or group form");
    }

    /// <summary>A raid's worst second several times over: writing 5,000 mixed events.</summary>
    private static void Burst()
    {
        CombatEvent[] events = Enumerable.Range(1, 5000).Select(i => (i % 5) switch
        {
            0 => (CombatEvent)Swing(Me, Boar, (uint)i),
            1 => Swing(Stranger, Boar, (uint)i),
            2 => new CombatSpellDamage(Friend, Boar, Bolt, (uint)i, 2, 0, 0, false, 0, 0),
            3 => new CombatPeriodicAura(Me, Boar, Bolt, [new(CombatPeriodicKind.Damage, 15, 2)]),
            _ => new CombatHeal(Friend, Me, Mend, 200, false),
        }).ToArray();
        (double Ms, long Bytes, int Lines) Run(Func<Msg, bool> shown)
        {
            var world = new World { Shown = shown, History = new ChatHistory(2, 128) };
            var log = new CombatLogWriter(world);
            for (int i = 0; i < 200; i++) log.Post(events[i]);
            world.Written = 0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            var clock = Stopwatch.StartNew();
            foreach (CombatEvent happened in events) log.Post(happened);
            clock.Stop();
            return (clock.Elapsed.TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - before,
                world.Written);
        }
        Run(_ => true);
        var usual = Run(type => ChatFrameLaw.VisibleInTab(type, 1));
        var all = Run(_ => true);
        var none = Run(_ => false);
        Console.WriteLine($"  combat log, 5,000 events: default filters {usual.Ms:0.00} ms, " +
            $"{usual.Lines} lines, {usual.Bytes / 1024} KB; every filter on {all.Ms:0.00} ms, " +
            $"{all.Lines} lines, {all.Bytes / 1024} KB; all off {none.Ms:0.00} ms, {none.Bytes / 1024} KB");
        Check(none.Lines == 0 && none.Bytes < 4096 && all.Lines == 5000 && usual.Lines < all.Lines,
            "filtered combat events were not dropped early");
        // Generous on purpose: a slow, busy machine must not fail it, a regex per event must.
        Check(all.Ms < 100, $"5,000 combat events took {all.Ms:0.0} ms");
    }

    // ── Harness ─────────────────────────────────────────────────────────────────────────────

    private sealed class World : ICombatLogWorld, ICombatLogNames
    {
        public readonly List<(Msg Type, string Text)> Lines = [];
        public readonly Dictionary<ulong, float> Far = [];
        public readonly HashSet<ulong> Streamed = [Me, Friend, Stranger, Enemy, Pet, Boar, Wolf];
        public readonly CombatLogComposer Words = new(key => _strings.GetValueOrDefault(key));
        public Func<Msg, bool> Shown = _ => true;
        public ChatHistory? History;
        public bool Nameless;
        public int SpellsAsked, DistancesAsked, Written;

        private static readonly Dictionary<uint, CombatLogSpell> Book = new()
        {
            [Bolt] = new("Bolt", 0, 0, true, 5, [2]),
            [Strike] = new("Strike", 0x10, 0, true, 0, [31]),
            [Mend] = new("Mend", 0, 0, false, 0, [10]),
            [Hidden] = new("Hidden", 0x80, 0, true, 0, [2]),
            [Totem] = new("Totem", 0, 0, false, 0, [87]),
        };

        public Unit Classify(ulong guid) => guid switch
        {
            Me => Unit.Me, Friend => Unit.Party, Stranger => Unit.FriendlyPlayer,
            Enemy => Unit.HostilePlayer, Pet => Unit.MyPet, 0 => Unit.Unknown, _ => Unit.Creature,
        };
        public bool Holds(ulong guid) => Streamed.Contains(guid);
        public bool HoldsUnit(ulong guid) => Streamed.Contains(guid);
        public float DistanceSquared(ulong guid)
        {
            DistancesAsked++;
            return Far.TryGetValue(guid, out float yards) ? yards * yards : 25f;
        }
        public CombatLogSpell Spell(uint spellId)
        {
            SpellsAsked++;
            return Book.GetValueOrDefault(spellId, CombatLogSpell.Unknown);
        }
        public ulong OwnerOf(ulong guid) => 0;
        public string? OpenedName(ulong guid) => null;
        public string? EnchantmentName(uint enchantmentId) => "Charm";
        public bool Wanted(Msg type) => Shown(type);

        public void Write(in CombatLogLine line)
        {
            Check(Words.TryCompose(line, this, force: false, out string? text), "a known name was missing");
            if (text is null) return;
            Written++;
            if (History is null) Lines.Add((line.Type, text));
            else History.Add(text, line.Type, (type, tab) => tab == 1);
        }

        public bool TryUnit(ulong guid, bool force, out string name)
        {
            name = Nameless ? force ? "Unknown" : "" : guid switch
            {
                Me => "Hero", Friend => "Friend", Stranger => "Stranger", Enemy => "Enemy", Pet => "Pet",
                Boar => "Boar", Wolf => "Wolf", _ => "?",
            };
            return name.Length > 0;
        }
        public bool TryItem(uint entry, bool force, out string name) { name = $"Item {entry}"; return true; }
    }

    private static void Says(CombatEvent happened, Msg type, string key, params object[] values) =>
        Told(writer => writer.Post(happened), type, key, values);

    private static void Told(Action<CombatLogWriter> happen, Msg type, string key, params object[] values)
    {
        var world = new World();
        happen(new CombatLogWriter(world));
        string expected = Fill(key, values);
        Check(world.Lines.Count == 1 && world.Lines[0] == (type, expected),
            $"{key}: expected {type} '{expected}', got " +
            string.Join(" | ", world.Lines.Select(line => $"{line.Type} '{line.Text}'")));
    }

    private static void Silent(CombatEvent happened, string message)
    {
        var world = new World();
        new CombatLogWriter(world).Post(happened);
        Check(world.Lines.Count == 0, message);
    }

    private static string Fill(string key, params object[] values)
    {
        if (!_strings.TryGetValue(key, out string? text)) throw new InvalidDataException($"no string {key}");
        int next = 0;
        return Regex.Replace(text, "%%|%(?:(\\d+)\\$)?[sd]", match =>
        {
            if (match.Value == "%%") return "%";
            int index = match.Groups[1].Success ? int.Parse(match.Groups[1].Value) - 1 : next;
            next = index + 1;
            return values[index].ToString()!;
        });
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }
}
