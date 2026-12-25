using MSUIClient.Net;
using MSUIClient.World.Units;

namespace MSUIClient;

/// <summary>
/// Guild tabard designs by guild id. A body names its guild (PLAYER_GUILDID), the design comes with the guild's
/// query answer, and the answer lands after the body: every surface that shows a body looks the design up here,
/// so each one repaints once when it arrives.
/// </summary>
public sealed partial class GameLoop
{
    /// <summary>Packed designs (GuildEmblemLaw.Pack); 0 is a guild that never designed one.</summary>
    private readonly Dictionary<uint, ulong> _guildEmblems = [];

    /// <summary>Guild ids belong to one realm, so a logout forgets them. A map change keeps them on the bodies and
    /// only asks again (ResetGuild clears the asked list), which is when a changed design is picked up.</summary>
    private void ResetGuildEmblems() => _guildEmblems.Clear();

    private void RequestGuildIdentity(uint guildId)
    {
        if (guildId == 0 || !_guildIdentityQueried.Add(guildId)) return;
        if (_net?.GuildQuery(guildId) != true) _guildIdentityQueried.Remove(guildId);
    }

    private CharacterEquipment.GuildEmblemDesign? GuildEmblemOf(uint guildId)
    {
        if (guildId == 0) return null;
        RequestGuildIdentity(guildId);
        return GuildEmblemLaw.Unpack(_guildEmblems.GetValueOrDefault(guildId));
    }

    private void StoreGuildEmblem(uint guildId, uint[] values)
    {
        ulong key = GuildEmblemLaw.Pack(GuildEmblemLaw.FromWire(values));
        bool changed = _guildEmblems.GetValueOrDefault(guildId) != key;
        _guildEmblems[guildId] = key;
        if (!changed) return;
        if (_dressUpOpen && ShownBodyGuildId() == guildId) RebuildDressUpLook();
        SeedTabardDesignFromGuild(guildId);
        EmitInterface("guild", "emblem", key == 0 ? "NONE" : "KNOWN", 0,
            $"guild={guildId};values={string.Join('/', values)}");
    }

    private uint ShownBodyGuildId() =>
        _entities.TryGet(ControlledGuid, out WorldEntity body) && body.IsPlayer ? body.Fields.PlayerGuildId : 0;

    /// <summary>The design this player's worn tabard shows, or null without a guild tabard, guild or design.</summary>
    private CharacterEquipment.GuildEmblemDesign? WornGuildEmblem(WorldEntity body)
    {
        uint entry = body.Fields.PlayerVisibleItemEntry(GuildEmblemLaw.VisibleSlot);
        if (entry == 0 || _items is null || !_items.TryGet(entry, out ItemTemplate? tabard) || tabard is null)
            return null;
        return GuildEmblemLaw.Unpack(GuildEmblemLaw.WornKey(tabard.DisplayInfoId, body.Fields.PlayerGuildId,
            _itemDisplays, GuildEmblemOf));
    }

    /// <summary>
    /// Keep the driven body's emblem (the session character or a possessed bot) on what its guild and tabard say
    /// now. Every kit builder already asks for it; this catches the answer that lands after the kit was built, and
    /// a guild joined or left while the tabard is on.
    /// </summary>
    private void SyncShownGuildEmblem()
    {
        if (_net is not { IsInWorld: true } || _controlledBodyPending ||
            _character is not { Loaded: true, AppearanceReady: true } ||
            !_entities.TryGet(ControlledGuid, out WorldEntity body) || !body.IsPlayer) return;
        CharacterEquipment.GuildEmblemDesign? wanted = _tabardDesign ?? WornGuildEmblem(body);
        if (_character.Equipment.GuildEmblem == wanted) return;
        _character.Equipment.GuildEmblem = wanted;
        _character.ApplyEquipment();
        _playerPortraitDirty = true;
        _paperDollDirty = true;
    }

    /// <summary>What the emblem adds to the key of a portrait or inspect doll baked from a streamed body.</summary>
    private ulong GuildEmblemSignature(WorldEntity unit) =>
        unchecked((_creatures?.WornGuildEmblemKey(unit) ?? 0) * 1099511628211ul);
}
