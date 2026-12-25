using MSUIClient.Net;
using MsgType = MSUIClient.Engine.UI.ChatFrameLaw.MsgType;
using Unit = MSUIClient.Engine.UI.CombatLogUnit;

namespace MSUIClient.Engine.UI;

/// <summary>What the combat log asks of the world around the player's body.</summary>
public interface ICombatLogWorld
{
    Unit Classify(ulong guid);
    /// <summary>The object is streamed; <see cref="HoldsUnit"/> is for a creature or player.</summary>
    bool Holds(ulong guid);
    bool HoldsUnit(ulong guid);
    /// <summary>From the acting body, in square yards; 0 when either place is unknown.</summary>
    float DistanceSquared(ulong guid);
    CombatLogSpell Spell(uint spellId);
    /// <summary>The player a pet belongs to, or 0.</summary>
    ulong OwnerOf(ulong guid);
    /// <summary>The name of a chest, door or lockbox a lock spell opened, if its record is here.</summary>
    string? OpenedName(ulong guid);
    string? EnchantmentName(uint enchantmentId);
    /// <summary>Some chat tab shows this type. Everything else is dropped before any work.</summary>
    bool Wanted(MsgType type);
    void Write(in CombatLogLine line);
}

/// <summary>
/// Turns decoded combat packets into combat-log lines, with 1.12's types, ranges and sentences.
/// The order of the tests is the cost: who, which type, is it shown, is it near, and only then the
/// spell and the words.
/// </summary>
public sealed class CombatLogWriter(ICombatLogWorld world)
{
    private readonly record struct End(ulong Guid, Unit Unit);

    private readonly Dictionary<ulong, double> _awarded = [];

    private End Of(ulong guid) => new(guid, world.Classify(guid));

    private bool Near(End end, float? range = null) =>
        CombatLogLaw.Within(range is null && end.Unit <= Unit.MyPet ? 0f : world.DistanceSquared(end.Guid),
            range ?? CombatLogLaw.Range(end.Unit));

    /// <summary>A line between two units needs the target streamed and either of them near.</summary>
    private bool Reaches(MsgType type, End source, End target) =>
        world.Wanted(type) && world.Holds(target.Guid) && (Near(source) || Near(target));

    /// <summary>A line about one unit needs that unit streamed and near.</summary>
    private bool Reaches(MsgType type, End unit) =>
        world.Wanted(type) && world.HoldsUnit(unit.Guid) && Near(unit);

    private static int Variant(End subject, End target) =>
        (subject.Unit == Unit.Me ? 0 : 2) + (target.Unit == Unit.Me ? 0 : 1);

    private void Write(MsgType type, CombatLogFamily family, End subject, End target,
        in CombatLogFills fills) =>
        world.Write(new(type, family, Variant(subject, target), subject.Guid, target.Guid, fills));

    private static MsgType SpellType(End caster, End target, CombatLogSpell spell) =>
        CombatLogLaw.Spell(caster.Unit, target.Unit, !spell.Harmful);

    public void Post(CombatEvent combat)
    {
        switch (combat)
        {
            case CombatMeleeSwing swing: Swing(swing); break;
            case CombatSpellDamage hit: SpellDamage(hit); break;
            case CombatPeriodicAura aura: Periodic(aura); break;
            case CombatHeal heal: Heal(heal); break;
            case CombatEnergize gain:
                PowerGain(Of(gain.Caster), Of(gain.Target), gain.SpellId, gain.PowerType, gain.Amount,
                    periodic: false);
                break;
            case CombatDamageShield shield: Shield(shield); break;
            case CombatEnvironmentalDamage damage: Environment(damage); break;
            case CombatSpellMiss miss: LogMiss(miss); break;
            case CombatSpellOutcome outcome: Outcome(outcome); break;
            case CombatDispel dispel: Dispel(dispel); break;
            case CombatInstantKill kill: InstantKill(kill); break;
            case CombatPartyKill kill: PartyKill(kill); break;
            case CombatEnchantment enchantment: Enchantment(enchantment); break;
            case CombatSpellExecution execution: Execute(execution); break;
        }
    }

    // ── Hits ────────────────────────────────────────────────────────────────────────────────

    private void Swing(CombatMeleeSwing swing)
    {
        if (CombatLogLaw.Swing(swing.HitInfo, swing.VictimState, swing.Damage, swing.School,
                swing.SpellId) is not { } family) return;
        End attacker = Of(swing.Attacker), victim = Of(swing.Victim);
        bool landed = CombatLogLaw.Landed(family);
        MsgType type = CombatLogLaw.Melee(attacker.Unit, victim.Unit, !landed);
        if (!Reaches(type, attacker, victim)) return;
        var fills = new CombatLogFills();
        if (landed)
        {
            fills.Amount = swing.Damage;
            fills.School = swing.School == 0 ? -1 : (int)Math.Min(swing.School, 255);
            fills.Absorbed = swing.Absorb;
            fills.Resisted = swing.Resist;
            fills.Blocked = swing.Blocked;
            fills.Glancing = (swing.HitInfo & CombatLogLaw.HitGlancing) != 0;
            fills.Crushing = (swing.HitInfo & CombatLogLaw.HitCrushing) != 0;
        }
        Write(type, family, attacker, victim, fills);
    }

    private void SpellDamage(CombatSpellDamage hit)
    {
        End attacker = Of(hit.Attacker), victim = Of(hit.Target);
        if ((hit.HitInfo & 0x8) != 0)
        {
            Spoken(CombatLogLaw.Spell(attacker.Unit, victim.Unit,
                    attacker.Unit == Unit.Me && victim.Unit != Unit.Me),
                CombatLogLaw.SpellSplit, attacker, victim, hit.SpellId, new() { Amount = hit.Damage });
            return;
        }
        if (hit.Periodic)
        {
            PeriodicDamage(attacker, victim, hit.SpellId, hit.Damage, hit.School, hit.Absorb, hit.Resist);
            return;
        }
        MsgType type = CombatLogLaw.Spell(attacker.Unit, victim.Unit, buff: false);
        if (hit.Damage == 0)
        {
            if (hit.Absorb != 0)
                Spoken(type, CombatLogLaw.SpellAbsorbed, attacker, victim, hit.SpellId,
                    new() { School = hit.School });
            else if (hit.Blocked != 0)
                Miss(attacker, victim, hit.SpellId, 5, shield: false);
            else if (hit.Resist != 0)
                Spoken(type, CombatLogLaw.SpellResisted, attacker, victim, hit.SpellId,
                    new() { School = hit.School });
            return;
        }
        bool critical = (hit.HitInfo & 0x2) != 0;
        Spoken(type, hit.School == 0
                ? critical ? CombatLogLaw.SpellCrit : CombatLogLaw.SpellHit
                : critical ? CombatLogLaw.SpellCritSchool : CombatLogLaw.SpellHitSchool,
            attacker, victim, hit.SpellId, new()
            {
                Amount = hit.Damage, School = hit.School, Absorbed = hit.Absorb,
                Resisted = hit.Resist, Blocked = hit.Blocked,
            });
    }

    /// <summary>A line that names the spell: gate first, then the spell's record.</summary>
    private void Spoken(MsgType type, CombatLogFamily family, End subject, End target, uint spellId,
        CombatLogFills fills)
    {
        if (!Reaches(type, subject, target)) return;
        CombatLogSpell spell = world.Spell(spellId);
        if (!spell.Logged) return;
        fills.Spell = spell.Name;
        Write(type, family, subject, target, fills);
    }

    private void Periodic(CombatPeriodicAura aura)
    {
        End caster = Of(aura.Caster), target = Of(aura.Target);
        for (int i = 0; i < aura.Ticks.Count; i++) // indexed: no enumerator for each packet
        {
            CombatPeriodicTick tick = aura.Ticks[i];
            switch (tick.Kind)
            {
                case CombatPeriodicKind.Damage:
                    PeriodicDamage(caster, target, aura.SpellId, tick.Amount, tick.SchoolOrPower,
                        tick.Absorb, tick.Resist);
                    break;
                case CombatPeriodicKind.Heal:
                    Spoken(CombatLogLaw.Periodic(target.Unit, buff: true), CombatLogLaw.PeriodicHeal,
                        caster, target, aura.SpellId, new() { Amount = tick.Amount });
                    break;
                case CombatPeriodicKind.Energize:
                    PowerGain(caster, target, aura.SpellId, tick.SchoolOrPower, tick.Amount,
                        periodic: true);
                    break;
                case CombatPeriodicKind.ManaLeech:
                    // 1.12 scales a leeched tick down twice; only mana, whose scale is 1, shows no
                    // difference.
                    Drain(caster, target, aura.SpellId, tick.SchoolOrPower,
                        tick.Amount / (uint)CombatLogLaw.PowerScale(tick.SchoolOrPower),
                        tick.Multiplier, periodic: true);
                    break;
            }
        }
    }

    private void PeriodicDamage(End caster, End target, uint spellId, uint damage, uint school,
        uint absorbed, int resisted)
    {
        MsgType type = CombatLogLaw.Periodic(target.Unit, buff: false);
        int named = (int)Math.Min(school, 255);
        if (damage > 0)
            Spoken(type, CombatLogLaw.PeriodicDamage, caster, target, spellId, new()
            {
                Amount = damage, School = named, Absorbed = absorbed, Resisted = resisted,
            });
        else if (absorbed != 0 || resisted != 0)
            Spoken(type, absorbed != 0 ? CombatLogLaw.SpellAbsorbed : CombatLogLaw.SpellResisted,
                caster, target, spellId, new() { School = named });
    }

    private void Shield(CombatDamageShield shield)
    {
        if (shield.Damage == 0) return;
        End bearer = Of(shield.Victim), struck = Of(shield.Attacker);
        MsgType type = CombatLogLaw.DamageShield(bearer.Unit);
        if (Reaches(type, bearer, struck))
            Write(type, CombatLogLaw.Shield, bearer, struck, new()
            {
                Amount = shield.Damage, School = (int)Math.Min(shield.School, 255),
            });
    }

    private void Environment(CombatEnvironmentalDamage damage)
    {
        if ((damage.Damage == 0 && damage.Absorb == 0 && damage.Resist == 0) ||
            CombatLogLaw.Environmental(damage.DamageType) is not { } family) return;
        End victim = Of(damage.Victim);
        MsgType type = CombatLogLaw.Melee(victim.Unit, victim.Unit, miss: false);
        if (Reaches(type, victim))
            Write(type, family, victim, victim, new()
            {
                Amount = damage.Damage, Absorbed = damage.Absorb, Resisted = damage.Resist,
            });
    }

    // ── Misses ──────────────────────────────────────────────────────────────────────────────

    private void Miss(End caster, End target, uint spellId, byte code, bool shield)
    {
        if (CombatLogLaw.SpellMiss(code) is not { } family) return;
        // Harmful or not picks the row, so the spell is read before the gate; the read is cached.
        MsgType type = shield ? CombatLogLaw.DamageShield(caster.Unit)
            : SpellType(caster, target, world.Spell(spellId));
        Spoken(type, family, caster, target, spellId, new());
    }

    private void LogMiss(CombatSpellMiss miss)
    {
        End caster = Of(miss.Caster);
        foreach (CombatMiss entry in miss.Misses)
            Miss(caster, Of(entry.Target), miss.SpellId, entry.MissInfo, shield: true);
    }

    /// <summary>The misses a landed cast lists. A reflected spell also tells what became of it on
    /// its caster.</summary>
    public void CastMisses(ulong casterGuid, uint spellId, SpellGoMiss[] misses)
    {
        if (misses.Length == 0) return;
        End caster = Of(casterGuid);
        foreach (SpellGoMiss miss in misses)
        {
            Miss(caster, Of(miss.Guid), spellId, miss.Reason, shield: false);
            if (miss.Reason == CombatLogLaw.MissReflect && miss.ReflectionReason is byte back)
                Miss(caster, caster, spellId, back, shield: false);
        }
    }

    private void Outcome(CombatSpellOutcome outcome)
    {
        End caster = Of(outcome.Caster), target = Of(outcome.Target);
        Spoken(CombatLogLaw.Spell(caster.Unit, target.Unit,
                !outcome.Immune && !world.Spell(outcome.SpellId).Harmful),
            outcome.Immune ? CombatLogLaw.SpellImmunity : CombatLogLaw.ProcResisted,
            caster, target, outcome.SpellId, new());
    }

    // ── Healing and power ───────────────────────────────────────────────────────────────────

    private void Heal(CombatHeal heal)
    {
        End healer = Of(heal.Healer), target = Of(heal.Target);
        Spoken(CombatLogLaw.Spell(healer.Unit, target.Unit, buff: true),
            heal.Critical ? CombatLogLaw.HealedCrit : CombatLogLaw.Healed, healer, target,
            heal.SpellId, new() { Amount = heal.Amount });
    }

    private void PowerGain(End caster, End target, uint spellId, uint power, uint amount, bool periodic)
        => Spoken(periodic ? CombatLogLaw.Periodic(caster.Unit, buff: true)
                : CombatLogLaw.Spell(caster.Unit, target.Unit, buff: true),
            CombatLogLaw.PowerGain, caster, target, spellId,
            new() { Amount = amount / CombatLogLaw.PowerScale(power), Power = power });

    private void Drain(End caster, End target, uint spellId, uint power, uint amount,
        float multiplier, bool periodic)
    {
        (long drained, long gained) = CombatLogLaw.Drain(power, amount, multiplier);
        if (drained == 0) return;
        if (power == 4 && world.OwnerOf(target.Guid) is ulong owner and not 0)
        {
            End hunter = Of(owner);
            if (Reaches(MsgType.CombatMiscInfo, target))
                Write(MsgType.CombatMiscInfo, CombatLogLaw.HappinessDrain, hunter, target,
                    new() { Amount = drained });
            return;
        }
        bool buff = !world.Spell(spellId).Harmful;
        Spoken(periodic ? CombatLogLaw.Periodic(caster.Unit, buff)
                : CombatLogLaw.Spell(caster.Unit, target.Unit, buff),
            CombatLogLaw.Leeches(multiplier) ? CombatLogLaw.PowerLeech : CombatLogLaw.PowerDrain,
            caster, target, spellId, new() { Amount = drained, SecondAmount = gained, Power = power });
    }

    // ── Auras ───────────────────────────────────────────────────────────────────────────────

    /// <summary>One aura gained, worn off, or grown by a charge.</summary>
    public void Aura(ulong bearerGuid, uint spellId, bool helpful, bool gone, int stacks = 0)
    {
        End bearer = Of(bearerGuid);
        MsgType type = gone ? CombatLogLaw.AuraGone(bearer.Unit)
            : CombatLogLaw.Periodic(bearer.Unit, helpful);
        if (!Reaches(type, bearer)) return;
        CombatLogSpell spell = world.Spell(spellId);
        if (!spell.Logged || spell.Passive || (stacks > 0 && spell.StackAmount <= 1)) return;
        CombatLogFamily family = gone ? CombatLogLaw.AuraRemoved
            : stacks > 0 ? helpful ? CombatLogLaw.AuraStackHelpful : CombatLogLaw.AuraStackHarmful
            : helpful ? CombatLogLaw.AuraHelpful : CombatLogLaw.AuraHarmful;
        Write(type, family, bearer, bearer, new() { Spell = spell.Name, Amount = stacks });
    }

    private void Dispel(CombatDispel dispel)
    {
        End caster = Of(dispel.Caster), bearer = Of(dispel.Target);
        if (!dispel.Failed && !Reaches(MsgType.SpellBreakAura, bearer)) return;
        foreach (uint spellId in dispel.Spells)
        {
            CombatLogSpell spell = world.Spell(spellId);
            if (dispel.Failed)
                Spoken(SpellType(caster, bearer, spell), CombatLogLaw.DispelFailed, caster, bearer,
                    spellId, new());
            else if (spell.Logged)
                Write(MsgType.SpellBreakAura, CombatLogLaw.AuraDispelled, bearer, bearer,
                    new() { Spell = spell.Name });
        }
    }

    private void Enchantment(CombatEnchantment enchantment)
    {
        if (world.EnchantmentName(enchantment.EnchantmentId) is not { Length: > 0 } name) return;
        End caster = Of(enchantment.Caster), owner = Of(enchantment.Owner);
        var fills = new CombatLogFills { Spell = name, Item = enchantment.ItemEntry };
        if (enchantment.Caster == 0)
        {
            if (Reaches(MsgType.SpellItemEnchantments, owner))
                Write(MsgType.SpellItemEnchantments, CombatLogLaw.EnchantFaded, owner, owner, fills);
            return;
        }
        MsgType type = enchantment.Affiliation == 0 ? MsgType.SpellItemEnchantments
            : CombatLogLaw.Spell(caster.Unit, owner.Unit, buff: true);
        if (Reaches(type, caster, owner)) Write(type, CombatLogLaw.EnchantAdded, caster, owner, fills);
    }

    // ── Deaths ──────────────────────────────────────────────────────────────────────────────

    /// <summary>Experience for a kill already says who died; its death line is left out once.</summary>
    public void NoteAward(ulong victim, double now) => _awarded[victim] = now + 10;

    public void Death(ulong deadGuid, uint createdBySpell, double now)
    {
        if (_awarded.Remove(deadGuid, out double until) && now < until) return;
        End dead = Of(deadGuid);
        MsgType type = CombatLogLaw.Death(dead.Unit);
        if (!world.Wanted(type) || !Near(dead, CombatLogLaw.DeathRange)) return;
        bool made = createdBySpell != 0 && dead.Unit != Unit.Me &&
            world.Spell(createdBySpell).MakesObject;
        Write(type, made ? CombatLogLaw.Destroyed : CombatLogLaw.Dies, dead, dead, new());
    }

    private void PartyKill(CombatPartyKill kill)
    {
        End killer = Of(kill.Killer), victim = Of(kill.Target);
        CombatLogFamily? family = killer.Unit switch
        {
            Unit.Me => CombatLogLaw.SlainByMe,
            Unit.Party => CombatLogLaw.SlainByParty,
            _ => null,
        };
        MsgType type = CombatLogLaw.Death(victim.Unit);
        if (family is null || !world.Wanted(type) || !world.Holds(victim.Guid) ||
            !(Near(killer, CombatLogLaw.DeathRange) || Near(victim, CombatLogLaw.DeathRange))) return;
        Write(type, family, victim, killer, new());
    }

    private void InstantKill(CombatInstantKill kill)
    {
        End victim = Of(kill.Target);
        MsgType type = CombatLogLaw.Spell(victim.Unit, victim.Unit, buff: false);
        if (world.HoldsUnit(kill.Target))
            Spoken(type, CombatLogLaw.KilledBySpell, victim, victim, kill.SpellId, new());
    }

    // ── Casts ───────────────────────────────────────────────────────────────────────────────

    /// <summary>Somebody else starts a cast that takes time.</summary>
    public void CastStarts(ulong casterGuid, uint spellId, uint castTimeMs)
    {
        if (castTimeMs == 0) return;
        End caster = Of(casterGuid);
        if (caster.Unit == Unit.Me) return;
        CombatLogSpell spell = world.Spell(spellId);
        MsgType type = SpellType(caster, caster, spell);
        if (!Reaches(type, caster) || !spell.Logged) return;
        Write(type, spell.Ability ? CombatLogLaw.BeginsPerform : CombatLogLaw.BeginsCast, caster,
            caster, new() { Spell = spell.Name });
    }

    /// <summary>The acting body's cast was refused; <paramref name="reason"/> is the shown text.</summary>
    public void CastFails(ulong casterGuid, uint spellId, string reason)
    {
        if (reason.Length == 0 || !world.Wanted(MsgType.SpellFailedLocalPlayer)) return;
        End caster = Of(casterGuid);
        CombatLogSpell spell = world.Spell(spellId);
        if (!spell.Logged) return;
        Write(MsgType.SpellFailedLocalPlayer,
            spell.Ability ? CombatLogLaw.FailsPerform : CombatLogLaw.FailsCast, caster, caster,
            new() { Spell = spell.Name, Text = reason.TrimEnd('.') });
    }

    private void Cast(End caster, uint spellId, ulong targetGuid)
    {
        CombatLogSpell spell = world.Spell(spellId);
        if (!spell.Logged || !spell.CastLogged) return;
        End target = targetGuid == 0 ? caster : Of(targetGuid);
        MsgType type = SpellType(caster, target, spell);
        if (targetGuid == 0 ? !Reaches(type, caster) : !Reaches(type, caster, target)) return;
        Write(type, targetGuid == 0
                ? spell.Ability ? CombatLogLaw.PerformsAlone : CombatLogLaw.CastsAlone
                : spell.Ability ? CombatLogLaw.Performs : CombatLogLaw.Casts,
            caster, target, new() { Spell = spell.Name });
    }

    private void Execute(CombatSpellExecution execution)
    {
        End caster = Of(execution.Caster);
        uint spellId = execution.SpellId;
        if (execution.Effects is [{ EffectId: 3, Results.Length: 0 }]) { Cast(caster, spellId, 0); return; }
        foreach (SpellExecuteEffect effect in execution.Effects)
            foreach (SpellExecuteResult result in effect.Results)
                switch (result)
                {
                    case ExecuteDrain drain:
                        Drain(caster, Of(drain.Guid), spellId, drain.Power, drain.Amount,
                            drain.Multiplier, periodic: false);
                        break;
                    case ExecuteExtraAttacks extra when extra.Count > 0:
                        ExtraAttacks(Of(extra.Guid), spellId, extra.Count);
                        break;
                    case ExecuteExtraAttacks: break;
                    case ExecuteItem item:
                        if (Reaches(MsgType.SpellTradeskills, caster))
                            Write(MsgType.SpellTradeskills, effect.EffectId == 101
                                    ? CombatLogLaw.FeedsPet : CombatLogLaw.Creates,
                                caster, caster, new() { Item = item.Entry });
                        break;
                    case ExecuteInterrupt interrupt:
                        End stopped = Of(interrupt.Guid);
                        Spoken(CombatLogLaw.Spell(caster.Unit, stopped.Unit, buff: false),
                            CombatLogLaw.Interrupts, caster, stopped, interrupt.SpellId, new());
                        break;
                    case ExecuteDurability damage: Durability(caster, spellId, damage); break;
                    case ExecuteTarget target: ExecuteOn(caster, spellId, effect.EffectId, target.Guid); break;
                    default: Cast(caster, spellId, 0); break;
                }
    }

    private void ExtraAttacks(End unit, uint spellId, uint count)
    {
        if (world.HoldsUnit(unit.Guid))
            Spoken(SpellType(unit, unit, world.Spell(spellId)),
                count == 1 ? CombatLogLaw.ExtraAttack : CombatLogLaw.ExtraAttacks, unit, unit, spellId,
                new() { Amount = count });
    }

    private void Durability(End caster, uint spellId, ExecuteDurability damage)
    {
        End target = Of(damage.Guid);
        bool all = damage.ItemEntry < 0 && damage.Unknown < 0;
        if (!all && damage.ItemEntry < 0) return;
        Spoken(CombatLogLaw.Spell(caster.Unit, target.Unit, buff: false),
            all ? CombatLogLaw.DamagesAllItems : CombatLogLaw.DamagesItem, caster, target, spellId,
            new() { Item = all ? 0 : (uint)damage.ItemEntry });
    }

    private void ExecuteOn(End caster, uint spellId, uint effect, ulong target)
    {
        switch (effect)
        {
            case 102:
                End pet = Of(target);
                if (Reaches(MsgType.CombatMiscInfo, caster, pet))
                    Write(MsgType.CombatMiscInfo, CombatLogLaw.DismissesPet, caster, pet, new());
                break;
            case 1:
                if (target != caster.Guid) Cast(caster, spellId, target);
                break;
            case 33 or 59:
                CombatLogSpell spell = world.Spell(spellId);
                MsgType type = SpellType(caster, caster, spell);
                if (Reaches(type, caster) && spell.Logged && world.OpenedName(target) is { } opened)
                    Write(type, CombatLogLaw.OpensLock, caster, caster,
                        new() { Spell = spell.Name, Text = opened });
                break;
            // Resurrecting, dispelling, threat, distracting and taunting name their target.
            case 18 or 38 or 63 or 69 or 79 or 91 or 108 or 113 or 114 or 116 or 125 or 126:
                Cast(caster, spellId, target);
                break;
            default:
                Cast(caster, spellId, 0);
                break;
        }
    }

    // ── The player's own ────────────────────────────────────────────────────────────────────

    /// <summary>Honor points for a kill, an award without one, or a dishonorable kill.</summary>
    public void Honor(ulong victim, int honor, string rank)
    {
        if (!world.Wanted(MsgType.CombatHonorGain)) return;
        CombatLogFamily family = victim == 0 ? CombatLogLaw.HonorAward
            : honor > 0 ? CombatLogLaw.HonorKill : CombatLogLaw.DishonorKill;
        world.Write(new(MsgType.CombatHonorGain, family, 3, victim, 0,
            new() { Amount = honor, Text = rank }));
    }

    /// <summary>A line with nobody in it: worn equipment, a pet's loyalty.</summary>
    public void Notice(CombatLogFamily family)
    {
        if (world.Wanted(MsgType.CombatMiscInfo))
            world.Write(new(MsgType.CombatMiscInfo, family, 3, 0, 0, new()));
    }

    public void Reset() => _awarded.Clear();
}
