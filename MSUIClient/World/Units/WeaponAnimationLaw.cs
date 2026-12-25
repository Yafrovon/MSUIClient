namespace MSUIClient.World.Units;

/// <summary>One hand's item as the animation layer sees it: item class and subclass, plus what the
/// combat sounds and the ranged fallback need from the same item.</summary>
public readonly record struct HeldItem(byte Class, byte Subclass, byte Material = 0,
    int InventoryType = 0, uint DisplayId = 0)
{
    public bool Empty => Class == 0 && Subclass == 0 && InventoryType == 0 && DisplayId == 0;
    public bool IsWeapon => Class == WeaponAnimationLaw.WeaponClass;
}

/// <summary>What a unit carries in its main hand, off hand and ranged slot, and whether it is disarmed.</summary>
public readonly record struct HeldWeapons(HeldItem Main, HeldItem Off, HeldItem Ranged,
    bool Disarmed = false)
{
    /// <summary>Held slot (0 main, 1 off) a disarm takes away, or -1: the main hand's weapon, and the
    /// off hand's only when the main hand has none.</summary>
    public int DisarmedSlot => !Disarmed ? -1 : Main.IsWeapon ? 0 : Off.IsWeapon ? 1 : -1;

    public HeldItem LiveMain => DisarmedSlot == 0 ? default : Main;
    public HeldItem LiveOff => DisarmedSlot == 1 ? default : Off;
    public HeldItem Hand(bool offHand) => offHand ? LiveOff : LiveMain;
}

/// <summary>
/// Which AnimationData id a held weapon selects for a swing, a parry and the combat stance, as one
/// table for every unit: our own body, streamed players, driven bots and NPCs. Keyed by item class
/// and subclass, the way 1.12 picks them; the hands of a unit that holds no weapon are unarmed.
/// </summary>
public static class WeaponAnimationLaw
{
    public const byte WeaponClass = 2;
    public const uint UnitFlagDisarmed = 0x00200000;

    public const int NoAnimation = -1;
    public const int AttackUnarmed = 16, Attack1H = 17, Attack2H = 18, Attack2HLong = 19;
    public const int ParryUnarmed = 20, Parry1H = 21, Parry2H = 22, Parry2HLong = 23, ShieldBlock = 24;
    public const int ReadyUnarmed = 25, Ready1H = 26, Ready2H = 27, Ready2HLong = 28;
    public const int Dodge = 30, Attack1HPierce = 85, AttackOff = 87, AttackOffPierce = 88;
    public const int AttackUnarmedOff = 117, Special1H = 57, Special2H = 58, SpecialUnarmed = 118;

    private const byte Fist = 13, Dagger = 15;

    private enum Grip { None, OneHand, TwoHand, TwoHandLong, Fist, Dagger, Other }

    // Axe, mace and sword each have a one- and a two-handed subclass; polearm, staff, spear and
    // fishing pole share the long grip. Bows, guns, thrown, crossbows and wands are not melee grips.
    private static Grip GripOf(in HeldItem item) => !item.IsWeapon ? Grip.None : item.Subclass switch
    {
        0 or 4 or 7 or 11 or 14 => Grip.OneHand,
        1 or 5 or 8 or 12 => Grip.TwoHand,
        6 or 10 or 17 or 20 => Grip.TwoHandLong,
        Fist => Grip.Fist,
        Dagger => Grip.Dagger,
        _ => Grip.Other,
    };

    public static int Swing(in HeldItem main) => GripOf(main) switch
    {
        Grip.OneHand => Attack1H,
        Grip.TwoHand => Attack2H,
        Grip.TwoHandLong => Attack2HLong,
        Grip.Dagger => Attack1HPierce,
        _ => AttackUnarmed,
    };

    public static int OffHandSwing(in HeldItem off) => GripOf(off) switch
    {
        Grip.None => AttackUnarmedOff,
        Grip.Dagger => AttackOffPierce,
        _ => AttackOff,
    };

    public static int Swing(in HeldWeapons held, bool offHand) =>
        offHand ? OffHandSwing(held.LiveOff) : Swing(held.LiveMain);

    /// <summary>The combat stance. A fishing pole (20) has no stance of its own.</summary>
    public static int Ready(in HeldItem main) => GripOf(main) switch
    {
        Grip.OneHand or Grip.Fist or Grip.Dagger => Ready1H,
        Grip.TwoHand => Ready2H,
        Grip.TwoHandLong when main.Subclass != 20 => Ready2HLong,
        _ => ReadyUnarmed,
    };

    /// <summary>The parry, or none: a unit with nothing to parry with plays no clip.</summary>
    public static int Parry(in HeldItem main) => GripOf(main) switch
    {
        Grip.OneHand or Grip.Dagger => Parry1H,
        Grip.TwoHand => Parry2H,
        Grip.TwoHandLong when main.Subclass != 20 => Parry2HLong,
        Grip.Fist => ParryUnarmed,
        _ => NoAnimation,
    };

    /// <summary>The victim's defence clip for a VictimState (or a spell's miss reason): dodge and
    /// deflect, parry by weapon, block. Anything else is not a defence.</summary>
    public static int Defense(uint victimState, in HeldWeapons held) => victimState switch
    {
        2 or 8 => Dodge,
        3 => Parry(held.LiveMain),
        5 => ShieldBlock,
        _ => NoAnimation,
    };

    /// <summary>The armed special attacks become the unarmed one when both hands are empty.</summary>
    public static int Special(int animationId, in HeldWeapons held) =>
        animationId is Special1H or Special2H && !held.LiveMain.IsWeapon && !held.LiveOff.IsWeapon
            ? SpecialUnarmed : animationId;

    /// <summary>
    /// What to play when a model lacks the requested clip. Character models carry every id; a beast
    /// or an elemental usually ships AttackUnarmed alone, a few ship only an armed one. The nearest
    /// grip comes first, and a defence never falls through to an attack or to Stand.
    /// </summary>
    public static int[] Fallbacks(int animationId) => animationId switch
    {
        AttackUnarmed => [Attack1H, Attack2H, Attack2HLong, Attack1HPierce],
        Attack1H => [Attack1HPierce, AttackUnarmed, Attack2H, Attack2HLong],
        Attack2H => [Attack2HLong, Attack1H, AttackUnarmed, Attack1HPierce],
        Attack2HLong => [Attack2H, Attack1H, AttackUnarmed, Attack1HPierce],
        Attack1HPierce => [Attack1H, AttackUnarmed, Attack2H, Attack2HLong],
        AttackOff => [AttackOffPierce, AttackUnarmedOff, Attack1H, AttackUnarmed],
        AttackOffPierce => [AttackOff, AttackUnarmedOff, Attack1H, AttackUnarmed],
        AttackUnarmedOff => [AttackOff, AttackUnarmed, Attack1H],
        ParryUnarmed => [Parry1H, Parry2H, Parry2HLong],
        Parry1H => [ParryUnarmed, Parry2H, Parry2HLong],
        Parry2H => [Parry2HLong, Parry1H, ParryUnarmed],
        Parry2HLong => [Parry2H, Parry1H, ParryUnarmed],
        ShieldBlock => [ParryUnarmed, Parry1H],
        Ready1H or Ready2H or Ready2HLong => [ReadyUnarmed, 0],
        ReadyUnarmed => [Ready1H, Ready2H, Ready2HLong, 0],
        // A special attack on a model without one is an ordinary swing of the same grip.
        Special1H => [SpecialUnarmed, Attack1H, AttackUnarmed],
        Special2H => [SpecialUnarmed, Attack2H, Attack1H, AttackUnarmed],
        SpecialUnarmed => [AttackUnarmed, Attack1H],
        _ => [],
    };
}
