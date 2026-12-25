using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

// What the world unit tooltip says beyond name and level, all of it seen from the driven body.
public sealed partial class GameLoop
{
    private readonly PlayerNameRefusals _playerNameRefusals = new();
    private CreatureSpellDataCatalog? _creatureSpellData;
    private CreatureFamilyCatalog? _tooltipFamilies;

    private string? PlayerRankTitle(WorldEntity unit)
    {
        uint rank = unit.Fields.PlayerHonorRank;
        if (rank == 0) return null;
        var (race, _, sex, _) = unit.Fields.Bytes0;
        string key = $"PVP_RANK_{rank}_{(race is 1 or 3 or 4 or 7 ? 1 : 0)}";
        string title = InventoryGlobalString(key, "");
        return sex == 1 ? InventoryGlobalString(key + "_FEMALE", title) : title;
    }

    private int UnitTooltipNameReaction(WorldEntity unit, WorldEntity? viewer, int reaction)
    {
        bool controlled = (unit.Fields.UnitFlags & 0x8) != 0 || unit.IsPlayer;
        return UnitTooltipLaw.NameReaction(controlled, reaction,
            attacksUs: controlled && viewer is not null && CanActorAttack(viewer, unit.Guid),
            weAttack: controlled && CanAttack(unit),
            pvp: (unit.Fields.UnitFlags & WorldUnitPvpFlag) != 0);
    }

    private string? UnitTooltipFactionName(WorldEntity unit, CreatureQueryInfo? query)
    {
        if (query is not null && (query.TypeFlags & UnitTooltipLaw.TypeFlagNoFactionLine) != 0 ||
            _factions?.TryGet(unit.Fields.FactionTemplate, out FactionTemplateRow template) != true ||
            _factionCatalog?.TryGetById(template.Faction, out FactionInfo faction) != true ||
            !_entities.TryGet(ControlledGuid, out WorldEntity viewer)) return null;
        var (race, playerClass, _, _) = viewer.Fields.Bytes0;
        return faction.TooltipShowsFor(race, playerClass) ? faction.Name : null;
    }

    private string? UnitTooltipOwnerLine(WorldEntity unit, CreatureQueryInfo? query)
    {
        ulong? charmer = unit.Fields.CharmedBy;
        // An owner out of sight is not named at all.
        if ((charmer ?? unit.Fields.CreatedBy ?? unit.Fields.SummonedBy) is not { } guid ||
            guid == unit.Guid || !_entities.TryGet(guid, out WorldEntity owner) || !owner.IsUnit) return null;
        string name = owner.IsPlayer ? TooltipPlayerName(guid) ?? "" : ResolveCreatureOrPetName(owner, "");
        if (name.Length == 0) name = InventoryGlobalString("UNKNOWNOBJECT", "Unknown");
        uint effect = TooltipSpell(unit.Fields.CreatedBySpell)?.EffectIds is { Length: > 0 } effects ? effects[0] : 0;
        return UnitTooltipLaw.OwnerLine(UnitTooltipLaw.OwnerKey(charmer is not null, query?.CreatureType ?? 0, effect),
            name, InventoryGlobalString);
    }

    private string? PartyTooltipStatusLine(PartyMemberView member, bool pvp) =>
        PartyFrameUiLaw.TooltipStatusLine(member.Connected, member.Unit is not null,
            _partyStats.TryGetValue(member.Member.Guid, out PartyMemberStatsSnapshot stats) &&
            stats.Zone is > 0 and var zone ? _areas?.AreaName(zone) : null,
            pvp, InventoryGlobalString("PLAYER_OFFLINE", "Offline"));

    private string? UnitTooltipOfflineLine(WorldEntity unit)
    {
        if (!unit.IsPlayer || unit.Guid == LocalPlayerGuid) return null;
        foreach (PartyMember member in _partyMembers)
            if (member.Guid == unit.Guid)
            {
                _partyStats.TryGetValue(member.Guid, out PartyMemberStatsSnapshot stats);
                return PartyFrameUiLaw.Has(PartyFrameUiLaw.EffectiveStatus(member.Status, stats.Status),
                    PartyFrameUiLaw.Online) ? null : InventoryGlobalString("PLAYER_OFFLINE", "Offline");
            }
        return null;
    }

    /// <summary>A dead player this body could raise: at no health (a released ghost has some) and friendly.</summary>
    private string? UnitTooltipResurrectableLine(WorldEntity unit) =>
        unit.IsPlayer && unit.Fields.Health == 0 && unit.Fields.MaxHealth > 0 &&
        ReactionPlayerToward(unit) == FactionReaction.Friendly
            ? InventoryGlobalString("RESURRECTABLE", "Resurrectable") : null;

    private string? UnitTooltipStudiedLines(WorldEntity unit, CreatureQueryInfo? query)
    {
        if ((unit.Fields.DynamicFlags & UnitTooltipLaw.DynamicFlagStudied) == 0 || _mpq is null) return null;
        _tooltipFamilies ??= CreatureFamilyCatalog.Load(_mpq);
        string[]? abilities = null;
        if (query is { PetFamily: not 0 } && (query.TypeFlags & UnitTooltipLaw.TypeFlagTameable) != 0)
        {
            _creatureSpellData ??= CreatureSpellDataCatalog.Load(_mpq);
            abilities = [.. (_creatureSpellData?.Available(query.PetSpellList) ?? [])
                .Select(TooltipSpell).OfType<SpellInfo>()
                .Select(spell => spell.Rank.Length > 0 ? $"{spell.Name} ({spell.Rank})" : spell.Name)];
        }
        return string.Join('\n', UnitTooltipLaw.StudiedLines(unit.Fields,
            _tooltipFamilies?.Diet(query?.PetFamily ?? 0) ?? "", abilities, InventoryGlobalString));
    }

    /// <summary>The lock lines of the object under the cursor.</summary>
    private GameTooltipGameObjectLine[] GameObjectTooltipLines(WorldEntity go)
    {
        if (!_gameObjectTemplates.TryGetValue(go.Entry, out GameObjectTemplate? template) || template.LockId == 0)
            return [];
        GameObjectLockOutcome outcome = ResolveGameObjectLock(go, out GameObjectLockMatch? tried);
        return _locks is null ? [] : [.. LockTooltipLaw.ObjectLines(_locks.Slots(template.LockId),
            go.Fields.GameObjectState,
            (go.Fields.GameObjectFlags & WorldCursorUiLaw.GameObjectLocked) != 0, outcome, tried,
            TooltipItemName, _locks.TypeName, InventoryGlobalString)];
    }

    private void NoteRefusedPlayerName(ulong guid) =>
        _playerNameRefusals.Refuse(guid, _entities.TryGet(guid, out WorldEntity seen) ? seen : null);
}
