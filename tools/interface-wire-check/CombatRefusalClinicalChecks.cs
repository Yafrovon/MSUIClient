using MSUIClient;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

/// <summary>
/// Casting, attacking and targeting as 1.12 answers them before anything is sent, run on the real
/// Spell.dbc rows. The rule behind all of it: an input the client does not know refuses nothing.
/// </summary>
internal static class CombatRefusalClinicalChecks
{
    public static void Run()
    {
        using var mpq = new MpqMount(Path.Combine(ClientConfig.FindRepoRoot(), "GameData", "Data"));
        SpellCatalog spells = SpellCatalog.Load(mpq) ?? throw new InvalidDataException("Spell DBC unavailable");
        SkillLineCatalog lines = SkillLineCatalog.Load(mpq) ?? throw new InvalidDataException("SkillLine DBC unavailable");
        SpellInfo Spell(uint id) => spells.TryGet(id, out SpellInfo spell)
            ? spell : throw new InvalidDataException($"spell {id} missing");

        CheckBarRanks(lines);
        CheckCooldowns(Spell);
        CheckPetOrders();
        CheckCasterState(Spell);
        CheckTargets(Spell);
        CheckUnitCursor(Spell);
        CheckRange(spells, Spell);
        CheckAttack();
        CheckWiring();
    }

    private static ActionSlot SpellSlot(uint id) => new(ActionSlot.Spell, id);

    private static void CheckBarRanks(SkillLineCatalog lines)
    {
        // One ability on two slots, and an item that happens to share its number.
        var actions = new PlayerActions();
        actions.SeedSpells([133]);
        actions.Set(0, SpellSlot(133));
        actions.Set(1, new ActionSlot(ActionSlot.Item, 133));
        actions.Set(70, SpellSlot(133));
        Check(actions.Supercede(133, 143).SequenceEqual([0, 70]) && actions[70] == SpellSlot(143) &&
              actions[1] == new ActionSlot(ActionSlot.Item, 133),
            "a trained rank must report every bar slot it rewrote, so they can be saved");
        Check(actions.Remove(143).SequenceEqual([0, 70]) && actions[0] is null,
            "a forgotten spell must report every bar slot it emptied");
        Check(actions.Supercede(116, 205).Count == 0, "a spell that is on no bar saves nothing");

        // The bar an older build left behind: the slot still holds Heroic Strike 1, the book knows 3.
        // Mana spells have no such chain, because every rank of them stays in the spellbook.
        Check(lines.NextAbilityRank(78) == 284 && lines.NextAbilityRank(284) == 285 && lines.NextAbilityRank(133) == 0,
            "SkillLineAbility.dbc must chain Heroic Strike 78 -> 284 -> 285 and leave Fireball unchained");
        actions = new PlayerActions();
        actions.SeedSpells([285, 116, 205]);
        actions.Set(3, SpellSlot(78));
        actions.Set(4, SpellSlot(116));   // a lower rank that is still known is the player's choice
        actions.Set(5, SpellSlot(1784));  // a chain nothing of which is known
        Check(actions.CorrectOutgrownRanks(lines.NextAbilityRank).SequenceEqual([3]) &&
              actions[3] == SpellSlot(285) && actions[4] == SpellSlot(116) && actions[5] == SpellSlot(1784),
            "only a slot whose own rank is gone moves, and only to a rank the spellbook knows");
        Check(actions.CorrectOutgrownRanks(lines.NextAbilityRank).Count == 0,
            "a second correction must change (and save) nothing");
        actions.SeedSpells([]);
        actions.Set(3, SpellSlot(78));
        Check(actions.CorrectOutgrownRanks(lines.NextAbilityRank).Count == 0,
            "an empty spellbook proves nothing about a bar");
    }

    private static void CheckCooldowns(Func<uint, SpellInfo> spell)
    {
        // Stealth (1784) logged out while hidden: category word bit 31 = waiting for its event.
        var body = new PacketWriter();
        body.WriteU8(0);
        body.WriteU16(1);
        body.WriteU16(1784);
        body.WriteU16(0);
        body.WriteU16(1);
        body.WriteU16(1784);
        body.WriteU16(0);
        body.WriteU16(0);
        body.WriteU32(10_000);
        body.WriteU32(PlayerActions.InitialCooldownHeld);
        var actions = new PlayerActions();
        actions.ApplyInitialSpells(body.ToArray(), 100);
        Check(actions.HasOnHoldRecord(1784), "a held login cooldown must wait for its event");
        actions.StartCooldownEvent(1784, 500);
        Check(!actions.HasOnHoldRecord(1784) && actions.IsOnCooldown(1784, 505) &&
              !actions.IsOnCooldown(1784, 511),
            "the held cooldown must run its ten seconds from the event, not from login");

        // Shadowform: the press, the cast, and minutes later the event sweeps the bar a second time.
        // Stealth carries no global cooldown, so its event starts none.
        SpellInfo form = spell(15473), other = spell(585);
        Check(form is { CooldownOnEvent: true, StartRecoveryMs: > 0 } &&
              form.StartRecoveryCategory == other.StartRecoveryCategory && spell(1784).StartRecoveryMs == 0,
            "Shadowform must be an event cooldown on the same global cooldown as Smite, and Stealth on none");
        double sweep = form.StartRecoveryMs / 1000.0;
        actions = new PlayerActions();
        actions.StartGlobalCooldown(form.Id, form, 100);
        actions.StartSpellCooldown(form.Id, form, 0, 100.1);
        Check(!actions.IsOnCooldown(other.Id, 0, other, 100 + sweep + .1),
            "the cast's own global cooldown must end by itself");
        actions.StartCooldownEvent(form.Id, 340);
        Check(actions.IsOnCooldown(other.Id, 0, other, 340 + sweep / 2) &&
              !actions.IsOnCooldown(other.Id, 0, other, 340 + sweep + .1),
            "the cooldown event must restart the global cooldown the cast carried");

        // A pet's cast fills its own store from its own SMSG_SPELL_GO.
        SpellInfo growl = spell(2649);
        var pet = new PlayerActions();
        pet.StartGlobalCooldown(growl.Id, growl, 10);
        pet.StartSpellCooldown(growl.Id, growl, 0, 10);
        Check(growl.RecoveryMs + growl.CategoryRecoveryMs > 0 && pet.IsOnCooldown(growl.Id, 0, growl, 12),
            "Growl must be recovering in the pet's store after the pet casts it");
    }

    private static void CheckPetOrders()
    {
        Check(PetActionBarUiLaw.Usable(0, (uint?)0) && !PetActionBarUiLaw.Usable(0, null),
            "a pet that is not in view takes no orders");
        Check(!PetActionBarUiLaw.Usable(0, (uint?)0x4_0000), "a stunned pet takes no orders");
    }

    private static void CheckCasterState(Func<uint, SpellInfo> spell)
    {
        const uint fireball = 133, holyLight = 635, stealth = 1784, divineShield = 642, forsaken = 7744;
        const uint autoShot = 75, wand = 5019, mount = 458, imp = 688, callPet = 883, ghostWolf = 2645, garrote = 703, backstab = 53, aimedShot = 19434;
        byte? Refuse(uint id, CasterState state) => CasterStateLaw.Refusal(spell(id), state);
        CasterState Cast(uint id) => new(CastTimeMs: spell(id).CastTimeMs);

        foreach (uint id in new[] { fireball, holyLight, stealth, divineShield, autoShot, wand, mount, imp, callPet, garrote })
            Check(Refuse(id, Cast(id)) is null, $"spell {id} was refused with nothing known to be in the way");

        CasterState casting = Cast(fireball);
        Check(Refuse(fireball, casting with { DeadOrGhost = true }) == CasterStateLaw.CasterDead,
            "a dead caster must be refused");
        Check(CasterStateLaw.DeadOrGhost(false, true, 0x10) && !CasterStateLaw.DeadOrGhost(false, false, 0x10) &&
              !CasterStateLaw.DeadOrGhost(false, true, 0), "a released player (1 health, ghost flag) is dead to a cast");
        Check(Refuse(fireball, casting with { Moving = true }) == CasterStateLaw.MovingRefusal &&
              Refuse(stealth, new(Moving: true)) is null && Refuse(autoShot, new(Moving: true, CastTimeMs: 500)) is null,
            "moving stops a cast-time spell, never an instant or an auto-repeat shot");
        Check(Refuse(fireball, casting with { StandState = 1 }) == CasterStateLaw.NotStanding &&
              Refuse(fireball, casting with { StandState = 7 }) is null,
            "a seated caster must stand up; the feign pose is not a seat");
        Check(Refuse(fireball, casting with { UnitFlags = CasterStateLaw.Silenced }) == 0x60 &&
              Refuse(autoShot, new(UnitFlags: CasterStateLaw.Silenced)) is null,
            "silence stops magic and nothing else");
        Check(Refuse(fireball, casting with { UnitFlags = CasterStateLaw.Stunned }) == 0x64 &&
              Refuse(fireball, casting with { UnitFlags = CasterStateLaw.Fleeing }) == 0x1E &&
              Refuse(divineShield, new(UnitFlags: CasterStateLaw.Stunned)) is null &&
              Refuse(forsaken, new(UnitFlags: CasterStateLaw.Fleeing)) is null,
            "crowd control stops a cast unless the spell is the way out of it");
        Check(Refuse(garrote, new(NotStealthed: true)) == CasterStateLaw.OnlyStealthed,
            "a stealth opener needs stealth");
        Check(Refuse(stealth, new(UnitFlags: CasterStateLaw.InCombat)) == CasterStateLaw.AffectingCombat,
            "Stealth cannot start in combat");
        Check(Refuse(mount, Cast(mount) with { Indoors = true }) is CasterStateLaw.NoMountsAllowed &&
              Refuse(ghostWolf, Cast(ghostWolf) with { Indoors = true }) is CasterStateLaw.OnlyOutdoors,
            "indoors: a mount and a travel form name their own refusals");
        Check(Refuse(callPet, Cast(callPet) with { HasPet = true }) == CasterStateLaw.AlreadyHaveSummon,
            "a hunter with his pet out cannot call it again");
        Check(CasterStateLaw.DemandsEquipment(spell(backstab)) &&
              CasterStateLaw.FitsEquipment(spell(backstab), 2, 15) && !CasterStateLaw.FitsEquipment(spell(backstab), 2, 7) &&
              Refuse(backstab, new(MissingEquipment: true)) is CasterStateLaw.MainHand or CasterStateLaw.EquippedItemClass,
            "Backstab wants a dagger");
        // The live core counts ammunition for effects 17 and 58 only (Spell::CheckItems), so Aimed Shot,
        // a normalized hit, is left for it to judge.
        Check(Refuse(autoShot, new(MissingAmmo: true)) == CasterStateLaw.NoAmmo &&
              Refuse(aimedShot, Cast(aimedShot) with { MissingAmmo = true }) is null &&
              Refuse(fireball, casting with { MissingAmmo = true }) is null,
            "only a shot the core counts ammunition for may be refused for the lack of it");
    }

    private static void CheckTargets(Func<uint, SpellInfo> spell)
    {
        const uint polymorph = 118, heal = 2050, resurrect = 2006;
        var enemy = new CastTargetCandidate(7, IsSelf: false, Friendly: false, Attackable: true, Dead: false);
        var friend = new CastTargetCandidate(8, IsSelf: false, Friendly: true, Attackable: false, Dead: false, PartyEligible: true);
        var self = new CastTargetCandidate(1, IsSelf: true, Friendly: true, Attackable: false, Dead: false);
        static uint Type(int id) => 1u << id - 1;
        CastTargetKind On(uint id, CastTargetCandidate target) =>
            CastTargetLaw.Resolve(spell(id), target, null, autoSelfCast: false).Kind;

        Check(On(polymorph, enemy with { CreatureTypeMask = Type(7) }) == CastTargetKind.Unit &&
              On(polymorph, enemy with { CreatureTypeMask = Type(6) }) == CastTargetKind.Refused &&
              On(polymorph, enemy) == CastTargetKind.Unit,
            "Polymorph takes a humanoid, refuses undead, and lets an unknown creature type through");
        Check(On(133, enemy with { NotTargetable = true }) == CastTargetKind.Refused,
            "a not-targetable unit cannot be aimed at");
        Check(On(133, enemy with { Dead = true }) == CastTargetKind.Refused &&
              On(heal, friend with { Dead = true }) == CastTargetKind.Refused,
            "neither a bolt nor a heal lands on the dead");
        Check(!CastTargetLaw.WorksOnDead(spell(heal)) && CastTargetLaw.WorksOnDead(spell(resurrect)),
            "a heal in progress ends when its target dies, a resurrection does not");
        Check(On(resurrect, friend with { Dead = true }) == CastTargetKind.Unit &&
              On(resurrect, friend) == CastTargetKind.Refused,
            "a resurrection wants a dead friend");
        var body = friend with { Dead = true, ReleasedCorpse = true };
        Check(On(resurrect, body) == CastTargetKind.Unit && On(resurrect, body with { Friendly = false }) == CastTargetKind.Refused &&
              On(heal, body) == CastTargetKind.Refused,
            "a released friendly body answers a resurrection and nothing else");

        // Auto Self Cast: on is what this client always did; off asks for the target instead.
        Check(CastTargetLaw.Resolve(spell(heal), enemy, self, SelfCastLaw.FallsBackToSelf(false, false, true)) is
                  { Reason: CastTargetReason.SelfFallback, Guid: 1 } &&
              CastTargetLaw.Resolve(spell(heal), enemy, self, SelfCastLaw.FallsBackToSelf(false, false, false)).Kind ==
                  CastTargetKind.Refused,
            "Auto Self Cast must decide whether a heal without a friendly target lands on the caster");
        Check(!SelfCastLaw.FallsBackToSelf(true, false, true) && SelfCastLaw.FallsBackToSelf(false, true, false),
            "a named unit never falls back, and the commander's card is not ruled by the option");
        Check(new GameSettings().Controls.AutoSelfCast, "Auto Self Cast must default to today's behaviour");

        // A group member out of view keeps the target and takes helpful spells nowhere else.
        Check(SelectionReleaseLaw.KeepsOutOfView(false, true) && !SelectionReleaseLaw.KeepsOutOfView(false, false) &&
              !SelectionReleaseLaw.KeepsOutOfView(true, true),
            "only a group member stays targeted out of view, and not in Command View");
        Check(SelectionReleaseLaw.WouldBindOutOfView(spell(heal), 8) &&
              !SelectionReleaseLaw.WouldBindOutOfView(spell(133), 8) &&
              !SelectionReleaseLaw.WouldBindOutOfView(spell(1784), 8),
            "a heal on a far member is out of range; a bolt and a self spell are not his business");
    }

    private static void CheckUnitCursor(Func<uint, SpellInfo> spell)
    {
        Check(CastTargetLaw.AsksForUnit(spell(2050)) && CastTargetLaw.AsksForUnit(spell(2006)) &&
              !CastTargetLaw.AsksForUnit(spell(133)) && !CastTargetLaw.AsksForUnit(spell(1784)) &&
              !CastTargetLaw.AsksForUnit(spell(10)),
            "a heal and a resurrection ask for a unit; a bolt, a self spell and a ground spell do not");
        Check(SelfCastLaw.AsksWithCursor(false, false, true) && !SelfCastLaw.AsksWithCursor(true, false, true) &&
              !SelfCastLaw.AsksWithCursor(false, true, true),
            "the unit cursor belongs to a press from the body with no unit named");
        Check(CastTargetLaw.AcceptsCorpse(spell(2006)) && !CastTargetLaw.AcceptsCorpse(spell(2050)),
            "only spells for the dead may point at a released body");

        const ulong corpse = 0xF101_0000_0000_0042;
        var reader = new PacketReader(WorldSession.BuildCastSpellOnCorpseBody(2006, corpse, 0x8000));
        Check(reader.ReadU32() == 2006 && reader.ReadU16() == 0x8000 && reader.ReadPackedGuid() == corpse &&
              reader.Remaining == 0, "a cast on a released body must carry the corpse mask and the corpse guid");
        reader = new PacketReader(WorldSession.BuildUseItemBody(255, 23, 0, corpse, null, 0x8000));
        reader.ReadU8(); reader.ReadU8(); reader.ReadU8();
        Check(reader.ReadU16() == 0x8000 && reader.ReadPackedGuid() == corpse,
            "an item used on a released body must carry the corpse mask");
        reader = new PacketReader(WorldSession.BuildUseItemBody(255, 23, 0, 8));
        reader.ReadU8(); reader.ReadU8(); reader.ReadU8();
        Check(reader.ReadU16() == 0x0002, "an item used on a unit must keep the unit mask");
    }

    private static void CheckRange(SpellCatalog spells, Func<uint, SpellInfo> spell)
    {
        SpellInfo fireball = spell(133), kick = spell(1766), strike = spell(78), autoShot = spell(75);
        SpellRangeRow Row(SpellInfo of) => spells.TryGetRange(of.RangeIndex, out SpellRangeRow row)
            ? row : throw new InvalidDataException($"range of {of.Id} missing");
        var still = new SpellRangeUnit(1.5f);
        var chasing = new SpellRangeUnit(1.5f, IsPlayer: true, ChasesAtRunSpeed: true);

        Check(SpellRangeLaw.Bounds(fireball, Row(fireball), still, still) is { } far &&
              Near(far.Max, Row(fireball).Max + 3f), "a ranged spell reaches its row plus both combat reaches");
        Check(SpellRangeLaw.Bounds(kick, Row(kick), still, still) is { } melee && Near(melee.Max, 5f) &&
              SpellRangeLaw.Bounds(kick, Row(kick), new(3f), new(3f)) is { } large &&
              Near(large.Max, 6f + SpellRangeLaw.MeleeReachAdd),
            "melee range is both reaches plus 1.3333, and never under five yards");
        Check(SpellRangeLaw.Bounds(kick, Row(kick), chasing, chasing) is { } run && Near(run.Max, 5f + SpellRangeLaw.MovingBonus) &&
              SpellRangeLaw.Bounds(kick, Row(kick), chasing, still) is { } alone && Near(alone.Max, 5f),
            "the running allowance needs both units running");
        Check(SpellRangeLaw.Bounds(strike, Row(strike), still, still) is { Max: SpellRangeLaw.OnNextSwingMax },
            "an on-next-swing ability is queued, not range checked at five yards");
        Check(SpellRangeLaw.Bounds(autoShot, Row(autoShot), chasing with { ChasesAtRunSpeed = false }, still, 0f) is { } zero &&
              SpellRangeLaw.Bounds(autoShot, Row(autoShot), chasing with { ChasesAtRunSpeed = false }, still) == zero,
            "an unknown or zero ranged modifier must not forbid the shot");
        Check(SpellRangeLaw.ChasesAtRunSpeed(0x1, 7f, 2.5f) && !SpellRangeLaw.ChasesAtRunSpeed(0x2, 4.5f, 2.5f) &&
              !SpellRangeLaw.ChasesAtRunSpeed(0x1, 2.5f, 2.5f), "walking or backing up is not a chase");

        static bool Near(float a, float b) => MathF.Abs(a - b) < .001f;
    }

    private static void CheckAttack()
    {
        Check(AttackStartLaw.ActorRefusal(false, 0, false) is null &&
              AttackStartLaw.ActorRefusal(true, 0, false) == "ERR_ATTACK_DEAD" &&
              AttackStartLaw.ActorRefusal(false, CasterStateLaw.Stunned, false) == "ERR_ATTACK_STUNNED" &&
              AttackStartLaw.ActorRefusal(false, 0, true) == "ERR_ATTACK_MOUNTED",
            "the Attack button must name why the body cannot attack");
        Check(AttackStartLaw.KeepsSelection(true, true, false, false) && !AttackStartLaw.KeepsSelection(true, true, false, true) &&
              !AttackStartLaw.KeepsSelection(true, true, true, false) && !AttackStartLaw.KeepsSelection(false, false, false, false),
            "Attack passes over a friend or yourself for the nearest enemy and keeps anything else");
        Check(AttackStartLaw.TargetRefusal(false, false) == AttackStartLaw.NothingToAttack &&
              AttackStartLaw.TargetRefusal(true, false) == AttackStartLaw.InvalidTarget &&
              AttackStartLaw.TargetRefusal(true, true) is null, "Attack must name an empty or unattackable pick");

        bool Acquires(ulong selection = 0, bool command = false, bool authors = true, bool dead = false,
            bool friendly = false) =>
            AttackStartLaw.AcquiresAttacker(selection, command, authors, dead, true, false, friendly);
        Check(Acquires() && !Acquires(selection: 5) && !Acquires(command: true) && !Acquires(authors: false) &&
              !Acquires(dead: true) && !Acquires(friendly: true),
            "an attacker fills an empty selection only, never in Command View or for a body you do not drive");
        Check(AttackStartLaw.StandsUpToAttack(1, 0, false, false, false) && !AttackStartLaw.StandsUpToAttack(0, 0, false, false, false) &&
              !AttackStartLaw.StandsUpToAttack(1, 0, true, false, false), "attacking stands a seated body up");
        Check(AttackStartLaw.SwingLeftBehind(20f, 1.5f, 1.5f) && !AttackStartLaw.SwingLeftBehind(19f, 1.5f, 1.5f),
            "the swing ends at four times the melee reach");

        var latch = new SwingRefusalLatch();
        latch.Refuse(SwingRefusal.OutOfRange, 10);
        Check(latch.Due(10, true) == SwingRefusal.OutOfRange && latch.Due(12, true) == SwingRefusal.None &&
              latch.Due(14, true) == SwingRefusal.OutOfRange && latch.Due(18, false) == SwingRefusal.None &&
              latch.Due(30, true) == SwingRefusal.None,
            "'too far away' must repeat every four seconds and stop with the attack");
    }

    // The seams the laws cannot see: who feeds them, and that Command View keeps its own paths.
    private static void CheckWiring()
    {
        string root = Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient", "GameLoop");
        string ranks = SourceText.Read(Path.Combine(root, "Hud", "GameLoop.OwnBarRanks.cs"));
        Check(ranks.Contains("OwnActions[slot]?.Packed", StringComparison.Ordinal) &&
              !ranks.Contains("_actions[", StringComparison.Ordinal),
            "only the session character's own bar may be saved, never a driven bot's");
        string bars = SourceText.Read(Path.Combine(root, "Hud", "GameLoop.ActionBars.cs"));
        Check(bars.Contains("if (!_freeView) { StartAttackCommand(); break; }", StringComparison.Ordinal),
            "the Attack button must keep the Command View path apart");
        string cursor = SourceText.Read(Path.Combine(root, "Combat", "GameLoop.UnitSpellTargeting.cs"));
        Check(!cursor.Contains("_net.PlayerGuid", StringComparison.Ordinal) && !cursor.Contains("_player.", StringComparison.Ordinal) &&
              cursor.Contains("if (_freeView || !BindingModifierHeld(GameBinding.SelfCastModifier)) return false;", StringComparison.Ordinal),
            "the unit cursor and the self-cast key act for the controlled body and stay out of Command View");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
