using System.Numerics;
using MSUIClient.Formats;

namespace MSUIClient.Engine.UI;

/// <summary>The colour class 1.12 gives an overhead name. The ground rings keep their own palette
/// (<see cref="SelectionRingLaw"/>); only names use this one.</summary>
public enum UnitNameTint
{
    Hostile,
    Unfriendly,
    Neutral,
    Friendly,
    Player,
    Dead,
    Party,
    PartyPvp,
}

/// <summary>Who a name belongs to, what it says and which colour it takes.</summary>
public static class UnitNameLaw
{
    /// <summary>UNIT_FLAG_PLAYER_CONTROLLED: players, their pets and summons, charmed units.</summary>
    public const uint PlayerControlled = 0x8;
    public const uint ImmuneToPlayer = 0x100;
    public const uint Pvp = 0x1000;
    public const uint NotSelectable = 0x02000000;

    /// <summary>CreatureType.dbc: Totem.</summary>
    public const uint TotemCreatureType = 11;

    /// <summary>How long a plate's name stays red after its unit is hurt.</summary>
    public const double PlateFlashSeconds = 5.0;
    public static readonly Vector3 PlateFlashRgb = new(1f, 0f, 0f);

    /// <summary>The relation is computed at this pace; lines and flashes are not delayed by it.</summary>
    public const double TintRefreshSeconds = 0.1;

    /// <summary>
    /// A flagged unit is no target, except for whoever it belongs to: 1.12 lets you select your own
    /// flagged totem or trap. Our own bodies (session character, driven bot, companions, pet) never
    /// lose their selection to the flag, because the Command View orders them through it.
    /// </summary>
    public static bool Selectable(uint unitFlags, bool ownedByUs, bool ourBody) =>
        (unitFlags & NotSelectable) == 0 || ownedByUs || ourBody;

    /// <summary>Colour of a unit a player controls: whether it may attack us and we it, then PvP.</summary>
    public static UnitNameTint PlayerTint(bool attacksUs, bool attackable, bool pvp, bool inParty) =>
        (attacksUs, attackable, pvp, inParty) switch
        {
            (true, true, _, _) => UnitNameTint.Hostile,
            (true, false, _, _) => UnitNameTint.Player,
            (false, true, _, _) => UnitNameTint.Neutral,
            (false, false, true, true) => UnitNameTint.PartyPvp,
            (false, false, true, false) => UnitNameTint.Friendly,
            (false, false, false, true) => UnitNameTint.Party,
            _ => UnitNameTint.Player,
        };

    /// <summary>Colour of any other unit: its standing toward us, grey once dead.</summary>
    public static UnitNameTint CreatureTint(FactionReaction reaction, bool unfriendly, bool dead) =>
        dead ? UnitNameTint.Dead
        : reaction == FactionReaction.Hostile ? UnitNameTint.Hostile
        : unfriendly ? UnitNameTint.Unfriendly
        : reaction == FactionReaction.Friendly ? UnitNameTint.Friendly
        : UnitNameTint.Neutral;

    /// <summary>A pet or summon has its owner's PvP state unless it is immune to players.</summary>
    public static bool IsPvp(uint unitFlags, uint? ownerFlags) => ownerFlags is { } owner
        ? (unitFlags & ImmuneToPlayer) == 0 && (owner & Pvp) != 0
        : (unitFlags & Pvp) != 0;

    public static Vector3 Rgb(UnitNameTint tint) => tint switch
    {
        UnitNameTint.Hostile => new Vector3(1f, 0f, 0f),
        UnitNameTint.Unfriendly => new Vector3(1f, 128f / 255f, 0f),
        UnitNameTint.Friendly => new Vector3(0f, 1f, 0f),
        UnitNameTint.Player => new Vector3(96f / 255f, 96f / 255f, 1f),
        UnitNameTint.Dead => new Vector3(127f / 255f),
        UnitNameTint.Party => new Vector3(170f / 255f, 170f / 255f, 1f),
        UnitNameTint.PartyPvp => new Vector3(170f / 255f, 1f, 170f / 255f),
        _ => new Vector3(1f, 1f, 0f),
    };

    /// <summary>UNIT_PVP_NAME: the first %s is the rank, the second the name.</summary>
    public static string RankedName(string template, string rank, string name)
    {
        int first = template.IndexOf("%s", StringComparison.Ordinal);
        int second = first < 0 ? -1 : template.IndexOf("%s", first + 2, StringComparison.Ordinal);
        return second < 0 || rank.Length == 0 ? name : string.Concat(
            template[..first] + rank, template[(first + 2)..second] + name, template[(second + 2)..]);
    }

    /// <summary>1.12 hangs no plate on a totem of your own side.</summary>
    public static bool PlateSuppressed(FactionReaction reaction, uint creatureType) =>
        creatureType == TotemCreatureType && reaction == FactionReaction.Friendly;
}

/// <summary>What one unit's name needs; two equal inputs draw the same lines. <c>Below</c> is the bare
/// guild of a player or subname of a creature.</summary>
public readonly record struct UnitNameInputs(
    string Name, bool IsPlayer, uint PlayerFlags, string? RankTitle, string? Below);

/// <summary>
/// One unit's name lines, kept until something in them changes. Every visible unit asks each frame
/// (forty raid members and their enemies), so an unchanged name must cost no allocation.
/// </summary>
public sealed class UnitNameCard
{
    private UnitNameInputs _inputs;
    private uint _level = uint.MaxValue;

    public string[] Lines { get; private set; } = [];
    public string LevelText { get; private set; } = "";
    public UnitNameTint Tint;
    public double TintUntil;

    /// <summary>The rank title behind the last <see cref="RankKey"/>, resolved once per change.</summary>
    public string? RankTitle;
    public uint RankKey;

    public string[] Update(in UnitNameInputs inputs, string rankTemplate)
    {
        if (Lines.Length != 0 && inputs == _inputs) return Lines;
        _inputs = inputs;
        string name = inputs.RankTitle is { Length: > 0 } title
            ? UnitNameLaw.RankedName(rankTemplate, title, inputs.Name) : inputs.Name;
        string first = NameplateUiLaw.NameLine(name, inputs.IsPlayer, inputs.PlayerFlags);
        Lines = NameplateUiLaw.CreatureSubnameLine(true, inputs.Below) is { } second
            ? [first, second] : [first];
        return Lines;
    }

    public string Level(uint level)
    {
        if (level == _level) return LevelText;
        _level = level;
        return LevelText = level.ToString();
    }
}
