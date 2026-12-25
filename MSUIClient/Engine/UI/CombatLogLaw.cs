using MsgType = MSUIClient.Engine.UI.ChatFrameLaw.MsgType;

namespace MSUIClient.Engine.UI;

/// <summary>What a unit is to the body the player acts with. The combat log words, types, filters
/// and range-gates its lines by it.</summary>
public enum CombatLogUnit : byte
{
    Me, MyPet, Party, PartyPet, FriendlyPlayer, FriendlyPet, HostilePlayer, HostilePet, Creature,
    Unknown,
}

/// <summary>What fills a template's next argument.</summary>
public enum CombatLogSlot : byte
{
    Subject, Object, Spell, Amount, School, Power, SecondAmount, SecondPower, Text, Item,
}

/// <summary>How a sentence's GlobalStrings key ends: by who does it and to whom, by one unit, or
/// not at all.</summary>
public enum CombatLogKeying : byte { Pair, One, Fixed }

/// <summary>One sentence of the 1.12 combat log: its key's stem and what its arguments are. A
/// "you" endpoint has no argument, because the player's own template already says "you".</summary>
public sealed class CombatLogFamily
{
    public const int Variants = 4;
    private static int _count;

    public CombatLogFamily(string stem, CombatLogKeying keying, params CombatLogSlot[] slots)
    {
        Stem = stem;
        Keying = keying;
        Slots = slots;
        Index = _count++;
    }

    public string Stem { get; }
    public CombatLogKeying Keying { get; }
    public CombatLogSlot[] Slots { get; }
    public int Index { get; }
    public string Me { get; init; } = "SELF";
    public string Other { get; init; } = "OTHER";
    public string Tail { get; init; } = "";

    /// <summary>0 self/self, 1 self/other, 2 other/self, 3 other/other.</summary>
    public string Key(int variant) => Keying switch
    {
        CombatLogKeying.Fixed => Stem,
        CombatLogKeying.One => Stem + (variant < 2 ? Me : Other) + Tail,
        _ => Stem + (variant < 2 ? Me : Other) + ((variant & 1) == 0 ? Me : Other) + Tail,
    };

    /// <summary>The arguments one variant's template takes, in order.</summary>
    public CombatLogSlot[] Arguments(int variant) => Keying == CombatLogKeying.Fixed ? Slots :
        [.. Slots.Where(slot => slot switch
        {
            CombatLogSlot.Subject => variant >= 2,
            CombatLogSlot.Object => Keying == CombatLogKeying.One || (variant & 1) != 0,
            _ => true,
        })];
}

/// <summary>
/// The 1.12 combat log's rules: which chat type a line has, who is near enough to be written, which
/// sentence an outcome takes. The sentences themselves are the player's own GlobalStrings.
/// </summary>
public static class CombatLogLaw
{
    // ── Chat types ──────────────────────────────────────────────────────────────────────────

    /// <summary>The types the combat log writes. Money, experience and reputation have lines of
    /// their own and only share the tab.</summary>
    public static bool Owns(MsgType type) => type == MsgType.CombatMiscInfo ||
        type is >= MsgType.CombatSelfHits and <= MsgType.CombatHonorGain;

    /// <summary>Lines that are always about the logged-in character, whichever body is driven.</summary>
    public static bool AboutSession(in CombatLogLine line) =>
        line.Type == MsgType.CombatHonorGain || line.Family == EquipmentWorn;

    /// <summary>The rows the shipped Combat Log window starts with. What a party, a bystander or a
    /// creature does to others is off until its filter is ticked.</summary>
    public static bool ShownByDefault(MsgType type) => Owns(type) && type is not (
        MsgType.CombatPartyHits or MsgType.CombatPartyMisses or
        MsgType.CombatFriendlyPlayerHits or MsgType.CombatFriendlyPlayerMisses or
        MsgType.CombatCreatureVsPartyHits or MsgType.CombatCreatureVsPartyMisses or
        MsgType.CombatCreatureVsCreatureHits or MsgType.CombatCreatureVsCreatureMisses or
        MsgType.SpellPartyDamage or MsgType.SpellPartyBuff or
        MsgType.SpellFriendlyPlayerDamage or MsgType.SpellFriendlyPlayerBuff or
        MsgType.SpellCreatureVsPartyDamage or MsgType.SpellCreatureVsPartyBuff or
        MsgType.SpellCreatureVsCreatureDamage or MsgType.SpellCreatureVsCreatureBuff or
        MsgType.SpellDamageShieldsOnOthers or
        MsgType.SpellAuraGoneParty or MsgType.SpellAuraGoneOther or
        MsgType.SpellPeriodicPartyDamage or MsgType.SpellPeriodicPartyBuffs or
        MsgType.SpellPeriodicFriendlyPlayerDamage or MsgType.SpellPeriodicFriendlyPlayerBuffs or
        MsgType.SpellFailedLocalPlayer);

    /// <summary>The shipped colour of a type, as red, green and blue.</summary>
    public static (int R, int G, int B) Color(MsgType type) => type switch
    {
        MsgType.SpellSelfDamage or MsgType.SpellSelfBuff => (255, 255, 0),
        MsgType.CombatCreatureVsSelfHits or MsgType.CombatCreatureVsSelfMisses => (255, 47, 47),
        MsgType.SpellCreatureVsSelfDamage => (202, 76, 217),
        MsgType.CombatHonorGain => (224, 202, 10),
        MsgType.CombatMiscInfo => (128, 128, 255),
        _ => (255, 255, 255),
    };

    private static bool Mine(CombatLogUnit unit) => unit <= CombatLogUnit.PartyPet;

    /// <summary>The row of an attacker and a victim, 0 to 7. A party member or another friend who
    /// hits you or yours counts as hostile: that is a duel or a mind control. In 1.12 that goes for
    /// his heals and buffs on you too, and it is why the default filters show them.</summary>
    private static int Row(CombatLogUnit attacker, CombatLogUnit victim) => attacker switch
    {
        CombatLogUnit.Me => 0,
        CombatLogUnit.MyPet => 1,
        CombatLogUnit.Party => Mine(victim) ? 4 : 2,
        CombatLogUnit.PartyPet => 2,
        CombatLogUnit.FriendlyPlayer => Mine(victim) ? 4 : 3,
        CombatLogUnit.FriendlyPet => 3,
        CombatLogUnit.HostilePlayer or CombatLogUnit.HostilePet => 4,
        _ => victim switch
        {
            CombatLogUnit.Me or CombatLogUnit.MyPet => 5,
            CombatLogUnit.Party or CombatLogUnit.PartyPet => 6,
            _ => 7,
        },
    };

    public static MsgType Melee(CombatLogUnit attacker, CombatLogUnit victim, bool miss) =>
        (MsgType)((int)MsgType.CombatSelfHits + 2 * Row(attacker, victim) + (miss ? 1 : 0));

    public static MsgType Spell(CombatLogUnit caster, CombatLogUnit target, bool buff) =>
        (MsgType)((int)MsgType.SpellSelfDamage + 2 * Row(caster, target) + (buff ? 1 : 0));

    /// <summary>Damage and healing over time go by the unit they are on, power by its caster.</summary>
    public static MsgType Periodic(CombatLogUnit unit, bool buff) =>
        (MsgType)((int)MsgType.SpellPeriodicSelfDamage +
            2 * (unit == CombatLogUnit.Unknown ? 4 : (int)unit / 2) + (buff ? 1 : 0));

    public static MsgType AuraGone(CombatLogUnit bearer) => ((int)bearer / 2) switch
    {
        0 => MsgType.SpellAuraGoneSelf,
        1 => MsgType.SpellAuraGoneParty,
        _ => MsgType.SpellAuraGoneOther,
    };

    public static MsgType Death(CombatLogUnit dead) => dead <= CombatLogUnit.FriendlyPet
        ? MsgType.CombatFriendlyDeath : MsgType.CombatHostileDeath;

    public static MsgType DamageShield(CombatLogUnit bearer) => bearer <= CombatLogUnit.MyPet
        ? MsgType.SpellDamageShieldsOnSelf : MsgType.SpellDamageShieldsOnOthers;

    // ── Range ───────────────────────────────────────────────────────────────────────────────

    public const float DeathRange = 60f;

    /// <summary>How far away a unit may be and still be written, in yards.</summary>
    public static float Range(CombatLogUnit unit) => unit switch
    {
        CombatLogUnit.Me or CombatLogUnit.MyPet => float.PositiveInfinity,
        CombatLogUnit.Creature => 30f,
        CombatLogUnit.Unknown => 0f,
        _ => 50f,
    };

    public static bool Within(float distanceSquared, float range) =>
        float.IsPositiveInfinity(range) || distanceSquared < range * range;

    // ── Sentences ───────────────────────────────────────────────────────────────────────────

    private static CombatLogFamily Pair(string stem, params CombatLogSlot[] slots) =>
        new(stem, CombatLogKeying.Pair, slots);
    private static CombatLogFamily One(string stem, params CombatLogSlot[] slots) =>
        new(stem, CombatLogKeying.One, slots);
    private static CombatLogFamily Fixed(string stem, params CombatLogSlot[] slots) =>
        new(stem, CombatLogKeying.Fixed, slots);

    private const CombatLogSlot S = CombatLogSlot.Subject, O = CombatLogSlot.Object,
        Sp = CombatLogSlot.Spell, N = CombatLogSlot.Amount, Sc = CombatLogSlot.School,
        P = CombatLogSlot.Power, N2 = CombatLogSlot.SecondAmount, P2 = CombatLogSlot.SecondPower,
        T = CombatLogSlot.Text, I = CombatLogSlot.Item;

    public static readonly CombatLogFamily
        Hit = Pair("COMBATHIT", S, O, N), HitCrit = Pair("COMBATHITCRIT", S, O, N),
        HitSchool = Pair("COMBATHITSCHOOL", S, O, N, Sc),
        HitCritSchool = Pair("COMBATHITCRITSCHOOL", S, O, N, Sc),
        Missed = Pair("MISSED", S, O), Dodge = Pair("VSDODGE", S, O), Parry = Pair("VSPARRY", S, O),
        Block = Pair("VSBLOCK", S, O), Absorb = Pair("VSABSORB", S, O),
        Resist = Pair("VSRESIST", S, O), Immune = Pair("VSIMMUNE", S, O),
        Evade = Pair("VSEVADE", S, O), Deflect = Pair("VSDEFLECT", S, O);

    public static readonly CombatLogFamily
        SpellHit = Pair("SPELLLOG", S, Sp, O, N), SpellCrit = Pair("SPELLLOGCRIT", S, Sp, O, N),
        SpellHitSchool = Pair("SPELLLOGSCHOOL", S, Sp, O, N, Sc),
        SpellCritSchool = Pair("SPELLLOGCRITSCHOOL", S, Sp, O, N, Sc),
        SpellSplit = Pair("SPELLSPLITDAMAGE", S, Sp, O, N),
        SpellMissed = Pair("SPELLMISS", S, Sp, O), SpellResisted = Pair("SPELLRESIST", S, Sp, O),
        SpellDodged = Pair("SPELLDODGED", S, Sp, O), SpellParried = Pair("SPELLPARRIED", S, Sp, O),
        SpellBlocked = Pair("SPELLBLOCKED", S, Sp, O), SpellEvaded = Pair("SPELLEVADED", S, Sp, O),
        SpellImmune = Pair("SPELLIMMUNE", S, Sp, O),
        SpellDeflected = Pair("SPELLDEFLECTED", S, Sp, O),
        SpellReflected = Pair("SPELLREFLECT", S, Sp, O),
        SpellAbsorbed = Pair("SPELLLOGABSORB", S, Sp, O);

    public static readonly CombatLogFamily
        Healed = Pair("HEALED", S, Sp, O, N), HealedCrit = Pair("HEALEDCRIT", S, Sp, O, N),
        PowerGain = Pair("POWERGAIN", O, N, P, S, Sp),
        PeriodicDamage = Pair("PERIODICAURADAMAGE", O, N, Sc, S, Sp),
        PeriodicHeal = Pair("PERIODICAURAHEAL", O, N, S, Sp),
        PowerLeech = Pair("SPELLPOWERLEECH", S, Sp, N, P, O, S, N2, P2),
        PowerDrain = Pair("SPELLPOWERDRAIN", S, Sp, N, P, O),
        HappinessDrain = One("SPELLHAPPINESSDRAIN", S, O, N),
        Shield = Pair("DAMAGESHIELD", S, N, Sc, O);

    public static readonly CombatLogFamily
        Dies = One("UNITDIES", S), Destroyed = Fixed("UNITDESTROYEDOTHER", S),
        SlainByMe = Fixed("SELFKILLOTHER", S), SlainByParty = Fixed("PARTYKILLOTHER", S, O),
        KilledBySpell = One("INSTAKILL", S, Sp);

    public static readonly CombatLogFamily
        AuraHarmful = new("AURAADDED", CombatLogKeying.One, S, Sp) { Tail = "HARMFUL" },
        AuraHelpful = new("AURAADDED", CombatLogKeying.One, S, Sp) { Tail = "HELPFUL" },
        AuraStackHarmful = new("AURAAPPLICATIONADDED", CombatLogKeying.One, S, Sp, N)
            { Tail = "HARMFUL" },
        AuraStackHelpful = new("AURAAPPLICATIONADDED", CombatLogKeying.One, S, Sp, N)
            { Tail = "HELPFUL" },
        AuraRemoved = One("AURAREMOVED", Sp, S), AuraDispelled = One("AURADISPEL", S, Sp),
        DispelFailed = Pair("DISPELFAILED", S, O, Sp),
        ProcResisted = Pair("PROCRESIST", O, S, Sp), SpellImmunity = Pair("IMMUNESPELL", O, S, Sp);

    public static readonly CombatLogFamily
        EnchantAdded = Pair("ITEMENCHANTMENTADD", S, Sp, O, I),
        EnchantFaded = One("ITEMENCHANTMENTREMOVE", Sp, S, I),
        Creates = new("TRADESKILL_LOG", CombatLogKeying.One, S, I)
            { Me = "_FIRSTPERSON", Other = "_THIRDPERSON" },
        FeedsPet = new("FEEDPET_LOG", CombatLogKeying.One, S, I)
            { Me = "_FIRSTPERSON", Other = "_THIRDPERSON" },
        Interrupts = Pair("SPELLINTERRUPT", S, O, Sp),
        ExtraAttacks = One("SPELLEXTRAATTACKS", S, N, Sp),
        ExtraAttack = new("SPELLEXTRAATTACKS", CombatLogKeying.One, S, N, Sp)
            { Tail = "_SINGULAR" },
        DamagesItem = Pair("SPELLDURABILITYDAMAGE", S, Sp, O, I),
        DamagesAllItems = Pair("SPELLDURABILITYDAMAGEALL", S, Sp, O),
        DismissesPet = One("SPELLDISMISSPET", S, O),
        OpensLock = new("OPEN_LOCK", CombatLogKeying.One, S, Sp, T)
            { Me = "_SELF", Other = "_OTHER" };

    public static readonly CombatLogFamily
        Casts = Pair("SIMPLECAST", S, Sp, O), Performs = Pair("SIMPLEPERFORM", S, Sp, O),
        CastsAlone = new("SPELLTERSE", CombatLogKeying.One, S, Sp)
            { Me = "_SELF", Other = "_OTHER" },
        PerformsAlone = new("SPELLTERSEPERFORM", CombatLogKeying.One, S, Sp)
            { Me = "_SELF", Other = "_OTHER" },
        BeginsCast = Fixed("SPELLCASTOTHERSTART", S, Sp),
        BeginsPerform = Fixed("SPELLPERFORMOTHERSTART", S, Sp),
        FailsCast = One("SPELLFAILCAST", S, Sp, T), FailsPerform = One("SPELLFAILPERFORM", S, Sp, T);

    public static readonly CombatLogFamily
        EquipmentWorn = Fixed("DURABILITYDAMAGE_DEATH"),
        LoyaltyGain = Fixed("PET_LOYALTY_GAIN"), LoyaltyLoss = Fixed("PET_LOYALTY_LOSS"),
        HonorAward = Fixed("COMBATLOG_HONORAWARD", N),
        HonorKill = Fixed("COMBATLOG_HONORGAIN", S, T, N),
        DishonorKill = Fixed("COMBATLOG_DISHONORGAIN", S);

    private static CombatLogFamily Environment(string kind) =>
        new("VSENVIRONMENTALDAMAGE_" + kind, CombatLogKeying.One, S, N)
            { Me = "_SELF", Other = "_OTHER" };
    private static readonly CombatLogFamily[] Environments =
        [Environment("FATIGUE"), Environment("DROWNING"), Environment("FALLING"),
         Environment("LAVA"), Environment("SLIME"), Environment("FIRE")];

    /// <summary>The sentence of an environmental damage type, or null for one 1.12 has none for.</summary>
    public static CombatLogFamily? Environmental(byte damageType) =>
        damageType < Environments.Length ? Environments[damageType] : null;

    // ── Outcomes ────────────────────────────────────────────────────────────────────────────

    public const uint HitMiss = 0x10, HitAbsorb = 0x20, HitResist = 0x40, HitCritical = 0x80,
        HitGlancing = 0x4000, HitCrushing = 0x8000;

    /// <summary>The sentence of a swing, or null when it writes none. A swing that carried an
    /// ability and did not land plainly is told by the ability's own line.</summary>
    public static CombatLogFamily? Swing(uint hitInfo, uint victimState, uint damage, uint school,
        uint spellId)
    {
        if (spellId != 0 && victimState != 1) return null;
        if ((hitInfo & HitMiss) != 0) return Missed;
        if (victimState == 5) return Block;
        if (damage == 0 && (hitInfo & HitAbsorb) != 0) return Absorb;
        if (damage == 0 && (hitInfo & HitResist) != 0) return Resist;
        bool critical = (hitInfo & HitCritical) != 0;
        return victimState switch
        {
            1 when damage > 0 => school == 0 ? critical ? HitCrit : Hit
                : critical ? HitCritSchool : HitSchool,
            2 => Dodge,
            3 => Parry,
            6 => Evade,
            7 => Immune,
            8 => Deflect,
            _ => null,
        };
    }

    public static bool Landed(CombatLogFamily family) =>
        family == Hit || family == HitCrit || family == HitSchool || family == HitCritSchool;

    public const byte MissReflect = 11;

    /// <summary>The sentence of a spell's miss code; 0 is a hit and has none.</summary>
    public static CombatLogFamily? SpellMiss(byte code) => code switch
    {
        0 => null,
        2 => SpellResisted,
        3 => SpellDodged,
        4 => SpellParried,
        5 => SpellBlocked,
        6 => SpellEvaded,
        7 or 8 => SpellImmune,
        9 => SpellDeflected,
        MissReflect => SpellReflected,
        _ => SpellMissed,
    };

    /// <summary>Power on the wire per point shown: rage and pet happiness are sent scaled.</summary>
    public static int PowerScale(uint power) => power switch { 1 => 10, 4 => 1000, _ => 1 };

    /// <summary>What a drain took and what its caster gained, in shown points.</summary>
    public static (long Drained, long Gained) Drain(uint power, uint amount, float multiplier)
    {
        int scale = PowerScale(power);
        return (amount / scale, (long)MathF.Floor(amount * multiplier) / scale);
    }

    /// <summary>A drain with a multiplier gives its caster something.</summary>
    public static bool Leeches(float multiplier) => MathF.Abs(multiplier) >= 1f / 4_194_304f;

    public static string? PowerKey(uint power) => power switch
    {
        0 => "MANA", 1 => "RAGE", 2 => "FOCUS", 3 => "ENERGY", 4 => "HAPPINESS", _ => null,
    };
}

/// <summary>What the combat log needs to know of a spell, read once per spell.</summary>
public sealed class CombatLogSpell(string name, uint attributes, uint attributesEx4, bool harmful,
    uint stackAmount, uint[]? effects)
{
    /// <summary>A spell no record is known for: it writes no line of its own.</summary>
    public static readonly CombatLogSpell Unknown = new("", 0, 0, true, 0, null);

    public string Name { get; } = name;
    public bool Harmful { get; } = harmful;
    public uint StackAmount { get; } = stackAmount;
    public bool Logged { get; } = name.Length > 0 && (attributes & 0x180) == 0;
    public bool Ability { get; } = (attributes & 0x10) != 0;
    public bool Passive { get; } = (attributes & 0x40) != 0;
    /// <summary>Teaching, opening a lock and the marked spells have no "casts" line.</summary>
    public bool CastLogged { get; } = (attributesEx4 & 1) == 0 &&
        effects?.Any(effect => effect is 33 or 36 or 59) != true;
    /// <summary>A totem, an object or a guardian of this spell is destroyed, it does not die.</summary>
    public bool MakesObject { get; } = effects is { Length: > 0 } &&
        effects[0] is 50 or 74 or (>= 87 and <= 90) or (>= 104 and <= 107);
}
