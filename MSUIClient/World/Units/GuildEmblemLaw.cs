using MSUIClient.Formats;

namespace MSUIClient.World.Units;

/// <summary>
/// The five numbers of a guild's tabard design: their ranges, how they arrive, how they key a cached look,
/// and which worn tabards take them. Only a tabard whose ItemDisplayInfo row carries the guild-emblem flag is
/// repainted; a faction tabard keeps its own art whatever guild its wearer is in.
/// </summary>
public static class GuildEmblemLaw
{
    /// <summary>How many choices each slot has: emblem, its colour, border, its colour, background.
    /// Every one of these has its two textures in the 1.12 archives.</summary>
    public static readonly uint[] Counts = [170, 17, 6, 17, 51];

    /// <summary>The visible-item slot of a tabard, and its column in a streamed player's display row.</summary>
    public const int VisibleSlot = 18;
    public const int AppearanceColumn = 9;

    public static uint[] Values(CharacterEquipment.GuildEmblemDesign design) =>
        [design.Style, design.Color, design.BorderStyle, design.BorderColor, design.BackgroundColor];

    public static bool InRange(IReadOnlyList<uint> values)
    {
        if (values.Count != Counts.Length) return false;
        for (int i = 0; i < Counts.Length; i++)
            if (values[i] >= Counts[i]) return false;
        return true;
    }

    /// <summary>A guild that never designed a tabard sends -1 in every slot: it has no emblem, and its members'
    /// tabards keep their plain art. So does a design outside the archive's textures.</summary>
    public static CharacterEquipment.GuildEmblemDesign? FromWire(IReadOnlyList<uint> values) =>
        InRange(values)
            ? new(values[0], values[1], values[2], values[3], values[4])
            : null;

    /// <summary>One number per design; 0 is "no emblem".</summary>
    public static ulong Pack(CharacterEquipment.GuildEmblemDesign? design) => design is not { } d ? 0 :
        1UL << 40 | (ulong)d.BackgroundColor << 32 | (ulong)d.BorderColor << 24 |
        (ulong)d.BorderStyle << 16 | (ulong)d.Color << 8 | d.Style;

    public static CharacterEquipment.GuildEmblemDesign? Unpack(ulong key) => key == 0 ? null :
        new((uint)(key & 0xff), (uint)(key >> 8 & 0xff), (uint)(key >> 16 & 0xff),
            (uint)(key >> 24 & 0xff), (uint)(key >> 32 & 0xff));

    /// <summary>One step of a designer arrow; both ends wrap.</summary>
    public static uint Cycle(int slot, uint value, bool next)
    {
        uint count = Counts[slot];
        return (Math.Min(value, count - 1) + (next ? 1 : count - 1)) % count;
    }

    /// <summary>
    /// The emblem a worn tabard shows, or 0. The resolver is asked only for a wearer who has a guild AND wears a
    /// tabard that takes the emblem, so a crowd without guild tabards costs no question to the server.
    /// </summary>
    public static ulong WornKey(uint tabardDisplay, uint guildId, ItemDisplayTable? displays,
        Func<uint, CharacterEquipment.GuildEmblemDesign?>? resolver) =>
        guildId == 0 || resolver is null || tabardDisplay == 0 ||
        displays?.Find(tabardDisplay)?.TakesGuildEmblem != true
            ? 0 : Pack(resolver(guildId));

    /// <summary>Put the wearer's guild emblem on a player look. Anything else comes back unchanged, key included.</summary>
    public static CreatureModelInfo Dress(in CreatureModelInfo info, uint guildId, ItemDisplayTable? displays,
        Func<uint, CharacterEquipment.GuildEmblemDesign?>? resolver)
    {
        if (!info.IsPlayerAppearance || info.ExtEquipment.Length <= AppearanceColumn) return info;
        ulong key = WornKey(info.ExtEquipment[AppearanceColumn], guildId, displays, resolver);
        return key == info.ExtGuildEmblem ? info : info with { ExtGuildEmblem = key };
    }

    /// <summary>What the emblem adds to a cached look's key. Empty for everyone without one.</summary>
    public static string KeySuffix(in CreatureModelInfo info) =>
        info.ExtGuildEmblem == 0 ? "" : $"/guild{info.ExtGuildEmblem:X}";
}
