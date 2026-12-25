using System.Numerics;
using MSUIClient;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;
using Silk.NET.Input;

/// <summary>Action buttons, key labels, experience rail, party auras and pets, screen glow and
/// floating combat text: the laws run on real inputs, then the few places that must call them.</summary>
internal static class BarsAndFramesClinicalChecks
{
    private const ulong Me = 0x1234, Foe = 0xF130_0000_0000_0001ul;

    public static void Run()
    {
        ActionButtons();
        ExtraBars();
        KeyLabels();
        Rail();
        SpellbookTab();
        PartyAuras();
        PartyPets();
        ScreenGlow();
        CombatText();
        Reactive();
        SmallLaws();
        Wiring();
    }

    private static SpellInfo Spell(uint id = 1, string name = "Test", string rank = "Rank 1", uint attributes = 0,
        uint attributesEx = 0, uint attributesEx4 = 0) => new SpellInfo() with
    {
        Id = id, Name = name, Rank = rank, Attributes = attributes, AttributesEx = attributesEx,
        AttributesEx4 = attributesEx4, EffectIds = [2, 0, 0], AuraIds = [0, 0, 0], EquippedItemClass = -1,
    };

    private static void ActionButtons()
    {
        ButtonUsability Of(uint unitFlags, ActionButtonFacts facts, SpellInfo? spell = null, bool moving = false,
            bool dead = false) => ActionButtonLaw.SpellUsability(spell ?? Spell(),
            new CasterState(DeadOrGhost: dead, UnitFlags: unitFlags, Moving: moving), facts);
        var ready = new ActionButtonFacts(CanPay: true);
        Check(Of(0, ready) == ButtonUsability.Usable, "a castable spell is not bright");
        Check(Of(0, ready with { CanPay = false }) == ButtonUsability.NotEnoughPower, "no mana is not blue");
        Check(Of(0, ready with { CanPay = false, WrongForm = true }) == ButtonUsability.Unusable,
            "power outranks a real refusal");
        Check(Of(0, ready with { MissingReagent = true }) == ButtonUsability.Unusable &&
              Of(0, ready with { MissingTool = true }) == ButtonUsability.Unusable &&
              Of(0, ready with { NotReactive = true }) == ButtonUsability.Unusable, "a lacking fact is not grey");
        Check(Of(0, ready, dead: true) == ButtonUsability.Unusable, "the dead can cast");
        Check(Of(CasterStateLaw.Fleeing, ready) == ButtonUsability.Unusable, "fear does not grey the bar");
        Check(Of(0, ready, moving: true) == ButtonUsability.Usable, "every step blinks the bar");
        Check(Of(0, ready with { CooldownOnHold = true }) == ButtonUsability.Usable &&
              Of(0, ready with { CooldownOnHold = true }, Spell(attributes: 0x0200_0000)) == ButtonUsability.Unusable,
            "a held cooldown greys the wrong spells");
        Check(ActionButtonLaw.ItemUsability(0, false, null, false) == ButtonUsability.Unusable &&
              ActionButtonLaw.ItemUsability(0, true, null, false) == ButtonUsability.Usable &&
              ActionButtonLaw.ItemUsability(3, false, ButtonUsability.NotEnoughPower, false) ==
              ButtonUsability.NotEnoughPower, "item button usability drift");
        Check(ActionButtonLaw.CountWeight(0, null, 20) == 20 && ActionButtonLaw.CountWeight(-1, null, 5) == 5 &&
              ActionButtonLaw.CountWeight(3, 2, 1) == 2, "item button count drift");
        var screen = new Vector2(1600, 1200);
        Check(!ActionButtonLaw.DragStarted(Vector2.Zero, new(19, 0), screen) &&
              ActionButtonLaw.DragStarted(Vector2.Zero, new(20, 0), screen), "drag threshold is not 1% of the diagonal");
    }

    private static void ExtraBars()
    {
        Check(ActionBarToggleLaw.Visible(0, 0, false) && ActionBarToggleLaw.Visible(0, 1, false) &&
              ActionBarToggleLaw.Visible(0, 2, true) && !ActionBarToggleLaw.Visible(0, 3, false),
            "a character that never chose lost a bar he sees today");
        byte off = ActionBarToggleLaw.Toggle(0, 1, false, bar => bar == 2);
        Check(off == (ActionBarToggleLaw.Chosen | 0x1 | 0x4), $"switching one bar moved another ({off:X2})");
        byte none = off;
        for (int bar = 0; bar < 4; bar++) none = ActionBarToggleLaw.Toggle(none, bar, false, _ => true);
        Check(Enumerable.Range(0, 4).All(bar => !ActionBarToggleLaw.Visible(none, bar, true)),
            "four bars off is not kept");
        Check(ActionBarToggleLaw.ShowGrid(true, false) && ActionBarToggleLaw.ShowGrid(false, true) &&
              !ActionBarToggleLaw.ShowGrid(false, false), "empty wells drift");
    }

    private static void KeyLabels()
    {
        string Label(BindingChord chord) => BindingLabelLaw.Short(chord,
            token => token == "KEY_PAGEUP" ? "PgUp" : null, key => key == Key.Semicolon ? "ö" : null);
        Check(Label(new(Key.Number1, Shift: true)) == "s-1" && Label(new(Key.F, Control: true)) == "c-F" &&
              Label(new(Key.F, Alt: true)) == "a-F", "one modifier is not s-, c-, a-");
        Check(Label(new(Key.F, Control: true, Shift: true)) == BindingLabelLaw.ManyModifiers, "two modifiers are not a dot");
        Check(Label(new(Key.PageUp)) == "PgUp" && Label(new(Key.Semicolon)) == "ö" && Label(default) == "",
            "key names ignore GlobalStrings or the keyboard layout");
        Check(BindingLabelLaw.ForButton("", true, _ => 0) == BindingLabelLaw.ManyModifiers &&
              BindingLabelLaw.ForButton("", false, _ => 0) == "" &&
              BindingLabelLaw.ForButton("s-Num 1", false, text => text.Length * 9) == "s-Nu", "button label drift");

        BindingChord shipped = new(Key.R, Shift: true), other = new(Key.T);
        Check(BindingDefaultLaw.ForNewCommand(shipped, [new(shipped, default, other, default)]) == default,
            "a new command took a key the player gave away");
        Check(BindingDefaultLaw.ForNewCommand(shipped, [new(other, default, other, default)]) == shipped &&
              BindingDefaultLaw.ForNewCommand(shipped, [new(shipped, default, shipped, default)]) == shipped,
            "a free shipped key was not given");
    }

    private static void Rail()
    {
        Check(ExperienceRailLaw.Choose(59, false) == ExperienceRail.Experience &&
              ExperienceRailLaw.Choose(59, true) == ExperienceRail.ExperienceUnderReputation &&
              ExperienceRailLaw.Choose(60, true) == ExperienceRail.Reputation &&
              ExperienceRailLaw.Choose(60, false) == ExperienceRail.MaxLevel, "experience rail choice drift");
        Check(ExperienceRailLaw.Progress(3500, 3000, 9000) == (500, 6000, 500f / 6000) &&
              ExperienceRailLaw.Progress(-42001, -42000, -6000).Value == 0, "reputation rail progress drift");
        Check(ExperienceRailLaw.BarText("XP", 5, 400) == "XP 5 / 400" && ExperienceRailLaw.BarText("", 5, 9) == "5 / 9",
            "status bar text drift");
    }

    private static void SpellbookTab()
    {
        var flash = new SpellTabFlashLaw();
        flash.Learned(Me, 10);
        flash.Learned(Me, 11);
        Check(flash.Shown(Me, 100).Count == 2 && flash.Alpha(100.25) == .5f && flash.Alpha(100.5) == 1f &&
              flash.Alpha(100.75) == .5f, "new-spell pulse drift");
        flash.TabClicked(id => id == 10);
        Check(flash.Shown(Me, 101).Single() == 11, "clicking one tab silenced another");
        Check(flash.Shown(Me, 130).Count == 0, "the pulse outlives its thirty seconds");
        flash.Learned(Me, 12);
        Check(flash.Shown(Foe, 200).Count == 0, "another body shows this body's new spells");
    }

    private static PartyMemberStatsSnapshot Stats(uint mask, Action<PacketWriter> fields)
    {
        var writer = new PacketWriter(64);
        writer.WriteU8(1);
        writer.WriteU8(5);
        writer.WriteU32(mask);
        fields(writer);
        return PartyFramePacketLaw.ParseMemberStats(writer.ToArray()).Snapshot;
    }

    private static void PartyAuras()
    {
        PartyMemberStatsSnapshot full = Stats(0x600, writer =>
        {
            writer.WriteU32(0b1011);
            foreach (ushort spell in new ushort[] { 100, 101, 103 }) writer.WriteU16(spell);
            writer.WriteU16(0b1);
            writer.WriteU16(900);
        });
        // The live core sends the slots that changed: slot 1 ended, slot 2 is new, nothing harmful moved.
        PartyMemberStatsSnapshot delta = Stats(0x600, writer =>
        {
            writer.WriteU32(0b0110);
            writer.WriteU16(0);
            writer.WriteU16(202);
            writer.WriteU16(0);
        });
        PartyMemberStatsSnapshot merged = PartyFrameUiLaw.MergeStats(full, delta, false);
        Check(merged.Auras!.SequenceEqual(new ushort[] { 100, 202, 103 }) && merged.AuraSlots == 0b1101u &&
              merged.NegativeAuras!.SequenceEqual(new ushort[] { 900 }), "a changed aura slot wiped the others");
        PartyMemberStatsSnapshot cured = PartyFrameUiLaw.MergeStats(merged,
            Stats(0x400, writer => { writer.WriteU16(1); writer.WriteU16(0); }), false);
        Check(cured.NegativeAuras!.Length == 0 && cured.Auras!.Length == 3, "a cured debuff stays");
        Check(PartyFrameUiLaw.MergeStats(merged, delta, true) == delta, "a full record is not taken whole");

        var pet = new PartyMemberStatsSnapshot(PetGuid: Foe, PetNegativeAuras: [7], PetNegativeAuraSlots: 1);
        Check(PartyFrameUiLaw.MergeStats(pet, new(PetHealth: 5), false).PetNegativeAuras!.Single() == 7 &&
              PartyFrameUiLaw.MergeStats(pet, new(PetGuid: Foe + 1), false).PetNegativeAuras is null,
            "a new pet inherits the last one's auras");

        Check(PartyAuraLaw.DebuffMin(3, true).X + PartyAuraLaw.IconSize <= PartyFrameUiLaw.FrameWidth &&
              PartyAuraLaw.DebuffMin(0, false).Y + PartyAuraLaw.IconSize <= PartyFrameUiLaw.FrameHeight,
            "party debuffs leave the member frame");
        Check(PartyAuraLaw.PanelSize(9, 2) == new Vector2(151, 66) &&
              PartyAuraLaw.PanelIcon(8, false, 9) == new Vector2(9, 26) &&
              PartyAuraLaw.PanelIcon(0, true, 9) == new Vector2(9, 43), "party buff panel drift");
    }

    private static void PartyPets()
    {
        Check(PartyAuraLaw.ShowsPet(true, false, true, 5) && !PartyAuraLaw.ShowsPet(false, false, true, 5) &&
              !PartyAuraLaw.ShowsPet(true, true, true, 5) && !PartyAuraLaw.ShowsPet(true, false, false, 5) &&
              !PartyAuraLaw.ShowsPet(true, false, true, 0), "party pet visibility drift");
        bool[] none = new bool[4], second = [false, true, false, false];
        Check(Enumerable.Range(0, 4).All(i => PartyFrameUiLaw.FirstY + PartyAuraLaw.Stride(none, i, true) ==
              PartyFrameUiLaw.MemberY(i)), "a party without pets moved");
        Check(PartyAuraLaw.Stride(second, 1, false) == 63 && PartyAuraLaw.Stride(second, 2, false) == 142 &&
              PartyAuraLaw.Stride(second, 3, true) == 213, "a pet does not push the members below it");
        foreach (bool badge in new[] { false, true })
            Check(PartyAuraLaw.PetMin(badge).Y + PartyAuraLaw.PetSize.Y <=
                  PartyFrameUiLaw.PetlessStride + PartyAuraLaw.PetRise(badge), "a pet covers the next member");
    }

    private static void ScreenGlow()
    {
        Check(ScreenFlashLaw.LowHealth(20, 100, false) && !ScreenFlashLaw.LowHealth(21, 100, false) &&
              !ScreenFlashLaw.LowHealth(5, 100, true) && !ScreenFlashLaw.LowHealth(0, 0, false), "low health line drift");
        var flash = new ScreenFlashLaw();
        flash.Set(true, 10);
        Check(flash.Alpha(10.25) == .5f && flash.Alpha(10.5) == 1f && flash.Alpha(14.5) == 1f, "screen pulse drift");
        flash.Set(false, 14.6);
        Check(flash.Alpha(14.75) == .5f && flash.Alpha(15) == 0 && flash.Alpha(15.5) == 0, "the glow does not fade out");
        flash.Set(true, 20);
        flash.Clear();
        Check(flash.Alpha(20.5) == 0, "a cleared glow is still drawn");
    }

    private static void CombatText()
    {
        string Only(CombatEvent e, bool partial = true) =>
            string.Join("|", CombatFeedbackLaw.CenterText(e, Me, partial: partial).Select(cue => cue.Text));
        CombatSpellDamage Bolt(uint damage, uint absorb, int resist, uint blocked) =>
            new CombatSpellDamage(Foe, Me, 1, damage, 4, absorb, resist, false, blocked, 0);
        Check(Only(Bolt(80, 0, 20, 0)) == "-80 (20 resisted)" && Only(Bolt(80, 15, 0, 0)) == "-80 (15 absorbed)" &&
              Only(Bolt(80, 15, 20, 9)) == "-80 (20 resisted)" && Only(Bolt(80, 15, 0, 9)) == "-80 (9 blocked)",
            "partial amounts drift: " + Only(Bolt(80, 0, 20, 0)));
        Check(Only(Bolt(80, 0, -20, 0)) == "-80" && Only(Bolt(80, 0, 20, 0), partial: false) == "-80",
            "a vulnerability or a switched-off option shows a partial amount");
        Check(Only(Bolt(0, 40, 0, 0)) == "Absorb" && Only(Bolt(0, 0, 0, 0)) == "", "a hit of nothing reads as a miss");
        Check(Only(new CombatEnvironmentalDamage(Me, 2, 30, 10, 0)) == "-30 (10 absorbed)", "a fall hides its absorb");

        CombatPeriodicAura Tick(CombatPeriodicTick tick) => new(Foe, Me, 1, [tick]);
        Check(Only(Tick(new(CombatPeriodicKind.Damage, 12, 5, 3))) == "-12 (3 absorbed)", "periodic partial drift");
        Check(Only(Tick(new(CombatPeriodicKind.ManaLeech, 50, 0))) == "-50", "drained mana reads as a gain");
        Check(Only(new CombatEnergize(Me, Me, 1, 1, 200)) == "+20" && Only(new CombatEnergize(Me, Me, 1, 0, 200)) == "+200" &&
              Only(new CombatEnergize(Me, Me, 1, 4, 200)) == "", "power gain scale drift");
        Check(Only(new CombatSpellExecution(Foe, 1, [new(8, [new ExecuteDrain(Me, 70, 0, 1)])])) == "-70",
            "a direct mana drain is silent");
        Check(CombatTextLaw.MissWord(0) is null && CombatTextLaw.MissWord(1) == "Miss" &&
              CombatTextLaw.MissWord(8) == "Immune" && CombatTextLaw.MissWord(11) == "Reflect" &&
              CombatTextLaw.MissWord(12) is null, "miss word drift");
        Check(CombatFeedbackLaw.WorldText(new CombatSpellDamage(Me, Foe, 1, 0, 4, 0, 0, false, 12, 0), Me)
                  .Single().Text == "Block" &&
              CombatFeedbackLaw.WorldText(new CombatSpellDamage(Me, Foe, 1, 0, 4, 0, 0, false, 0, 0), Me).Count == 0,
            "a spell that did nothing reads as a miss over its target");
        Check(CombatTextLaw.PartialSuffix(0, 7, 0, (key, _) => key == "RESIST_TRAILER" ? " (%d widerstanden)" : "") ==
              " (7 widerstanden)", "the client's own language is ignored");
        Check(CombatTextLaw.Reputation("Darnassus", 25) == "(Darnassus +25)" &&
              CombatTextLaw.Reputation("Booty Bay", -5) == "(Booty Bay -5)", "reputation text drift");
    }

    private static void Reactive()
    {
        SpellInfo[] book =
        [
            Spell(1, "Overpower", "Rank 1", attributesEx4: 0x200), Spell(2, "Overpower", "Rank 2", attributesEx4: 0x200),
            Spell(3, "Heroic Strike"),
        ];
        var watch = new ReactiveSpellWatch();
        Check(watch.Refresh(Me, book, _ => true).Count == 0, "the first look announces what was already lit");
        watch.Refresh(Me, book, _ => false);
        Check(watch.Refresh(Me, book, spell => spell.Id != 1).SequenceEqual(["Overpower"]) &&
              watch.Refresh(Me, book, _ => true).Count == 0, "a reactive spell is announced twice or never");
        Check(watch.Refresh(Foe, book, _ => true).Count == 0, "changing the driven body announces its spells");
    }

    private static void SmallLaws()
    {
        Check(MacroBookLaw.FirstCastName("#show\n/say hi\n/cast Frostbolt(Rank 4)\n/cast Fireball") == "Frostbolt(Rank 4)" &&
              MacroBookLaw.FirstCastName("/target Bob") is null, "macro spell drift");
        Check(CastingBarUiLaw.ChannelText(0, "Drain Life", "Channeling") == "Channeling" &&
              CastingBarUiLaw.ChannelText(CastingBarUiLaw.ChannelShowsSpellName, "Fishing", "Channeling") == "Fishing",
            "channel caption drift");
        Check(!BuffUiLaw.HasCountdown(0xFFFF_FFFF) && !BuffUiLaw.HasCountdown(0) && BuffUiLaw.HasCountdown(5000),
            "an endless aura counts down");
        SpellInfo stance = default(SpellInfo) with { Attributes = 0x9050010, AttributesEx = 0x90000000 };
        Check(stance.HiddenFromAuraBar && !stance.HiddenClientSide &&
              (default(SpellInfo) with { Attributes = 0x80 }).HiddenFromAuraBar &&
              !(default(SpellInfo) with { Attributes = 0x50010, AttributesEx = 0x8000 }).HiddenFromAuraBar,
            "a warrior stance shows as a buff, or a druid form does not");
        Check(UnitFrameUiLaw.LeadsGroup(true, 1, 5, 0) && UnitFrameUiLaw.LeadsGroup(true, 0, 5, 5) &&
              !UnitFrameUiLaw.LeadsGroup(true, 0, 5, 6) && !UnitFrameUiLaw.LeadsGroup(false, 1, 5, 5) &&
              !UnitFrameUiLaw.LeadsGroup(true, 0, 0, 0), "leader crown drift");
        Check(TargetOfTargetUiLaw.Shown(true, Me, Foe, 10, 7) == 7 && TargetOfTargetUiLaw.Shown(false, Me, Foe, 10, 7) == 0 &&
              TargetOfTargetUiLaw.Shown(true, Me, Me, 10, 7) == 0 && TargetOfTargetUiLaw.Shown(true, Me, Foe, 0, 7) == 0 &&
              TargetOfTargetUiLaw.Shown(true, Me, Foe, 10, null) == 0, "target of target drift");
        for (int buffs = 0; buffs <= 5; buffs++)
            for (int debuffs = 0; debuffs <= 16; debuffs++)
                foreach (bool friendly in new[] { false, true })
                {
                    var seats = new HashSet<Vector2>();
                    float size = TargetAuraUiLaw.IconSize(debuffs, buffs, true);
                    for (int i = 0; i < buffs + debuffs; i++)
                    {
                        bool harmful = i >= buffs;
                        Vector2 min = TargetAuraUiLaw.IconMin(harmful, harmful ? i - buffs : i, debuffs, friendly, buffs, true);
                        Check(seats.Add(min) && (min.X + size <= TargetOfTargetUiLaw.Origin.X ||
                                                 min.Y >= TargetOfTargetUiLaw.Origin.Y + TargetOfTargetUiLaw.Size.Y),
                            $"target aura {i} of {buffs}+{debuffs} sits on another or under target-of-target");
                    }
                }
    }

    private static void Wiring()
    {
        string root = Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient", "GameLoop");
        string Source(params string[] path) => SourceText.Read(Path.Combine([root, .. path]));
        string feedback = Source("Combat", "GameLoop.CombatFeedback.cs");
        Check(feedback.Contains("DrawScreenFlash();", StringComparison.Ordinal) &&
              feedback.Contains("ObserveReactiveSpells();", StringComparison.Ordinal), "screen glow or reactive text is not run");
        Check(!Source("Hud", "GameLoop.ScreenFlash.cs").Contains("PlayerGuid", StringComparison.Ordinal) &&
              !Source("Hud", "GameLoop.ReputationBar.cs").Contains("_net.PlayerGuid", StringComparison.Ordinal),
            "the driven body's bars read the session body");
        string trade = Source("Panels", "GameLoop.Trade.cs");
        Check(trade.IndexOf("Settings.Controls.BlockTrades", StringComparison.Ordinal) is var block and > 0 &&
              block < trade.IndexOf("_net?.BeginTrade();", StringComparison.Ordinal), "Block Trades does not block");
        string settings = Source("Panels", "GameLoop.Settings.cs");
        foreach (string option in new[]
                 {
                     "AlwaysShowActionBars", "ShowFramerate", "StatusBarText", "ShowTargetOfTarget", "ShowPartyPets",
                     "BlockTrades", "ScreenEdgeFlash", "ShowPartialDamageText", "ShowReputationCombatText",
                     "ShowReactiveCombatText", "ProfanityFilter", "SpamFilter", "GuildMemberAlert", "DetailedLootRolls",
                     "AutoClearAfk", "AttackOnAssist",
                 })
            Check(settings.Contains($"s.Controls.{option} = ", StringComparison.Ordinal), $"option {option} has no checkbox");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException("bars and frames: " + message);
    }
}
