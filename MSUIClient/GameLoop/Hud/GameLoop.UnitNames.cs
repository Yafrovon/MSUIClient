using System.Numerics;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>
/// What a unit is called and in which colour, for the overhead names and the nameplates, and the one
/// answer to whether a unit may be a target. Rules in UnitNameLaw.
/// </summary>
public sealed partial class GameLoop
{
    private const int UnitNameCardLimit = 1024;
    private readonly Dictionary<ulong, UnitNameCard> _unitNameCards = [];
    private readonly Dictionary<ulong, double> _plateHurtUntil = [];
    private readonly List<PlateCandidate> _plateCandidates = [];
    private string? _unknownUnitName;
    private string? _rankedNameTemplate;

    private bool _enemyNameplatesVisible
    {
        get => Settings.Controls.ShowEnemyNameplates;
        set { Settings.Controls.ShowEnemyNameplates = value; SettingsFile?.Save(); }
    }

    private bool _friendlyNameplatesVisible
    {
        get => Settings.Controls.ShowFriendlyNameplates;
        set { Settings.Controls.ShowFriendlyNameplates = value; SettingsFile?.Save(); }
    }

    /// <summary>1.12's IsSelectable, asked by the pick, Tab, assist and every other selection.</summary>
    private bool UnitSelectable(WorldEntity unit)
    {
        uint flags = unit.Fields.UnitFlags;
        if ((flags & UnitNameLaw.NotSelectable) == 0 || !unit.IsUnit) return true;
        return UnitNameLaw.Selectable(flags,
            OwnBody(unit.Fields.CreatedBy) || OwnBody(unit.Fields.SummonedBy) || OwnBody(unit.Fields.CharmedBy),
            OwnBody(unit.Guid) || unit.Guid == _petGuid || InKnownGroup(unit.Guid));

        bool OwnBody(ulong? guid) => guid is > 0 && (guid == ControlledGuid || guid == LocalPlayerGuid);
    }

    /// <summary>The unit's lines for this frame. Allocates only when one of them changed.</summary>
    private UnitNameCard NameCardOf(WorldEntity unit)
    {
        EnsureUnitNameRequested(unit);
        if (!_unitNameCards.TryGetValue(unit.Guid, out UnitNameCard? card))
        {
            if (_unitNameCards.Count >= UnitNameCardLimit) _unitNameCards.Clear();
            _unitNameCards[unit.Guid] = card = new UnitNameCard();
        }

        string unknown = _unknownUnitName ??= InventoryGlobalText("UNKNOWNOBJECT", "Unknown");
        string template = _rankedNameTemplate ??= InventoryGlobalText("UNIT_PVP_NAME", "%s %s");
        if (!unit.IsPlayer)
        {
            string? subname = _creatureQueryRecords.TryGetValue(unit.Entry, out CreatureQueryInfo? creatureInfo)
                ? creatureInfo?.Subname : null;
            card.Update(new UnitNameInputs(ResolveCreatureOrPetName(unit, unknown), false, 0, null, subname), template);
            return card;
        }

        string name = _playerNames.GetValueOrDefault(unit.Guid, unknown);
        card.Update(new UnitNameInputs(name, true, unit.Fields.PlayerFlags, NameRankTitle(unit, card),
            Settings.Controls.ShowPlayerGuildNames ? NamedGuildOf(unit.Fields.PlayerGuildId) : null), template);
        return card;
    }

    private string? NameRankTitle(WorldEntity unit, UnitNameCard card)
    {
        byte rank = unit.Fields.PlayerHonorRank;
        if (rank == 0 || !Settings.Controls.ShowPlayerTitles) return null;
        var (race, _, sex, _) = unit.Fields.Bytes0;
        uint key = rank | (uint)race << 8 | (uint)sex << 16;
        if (key == card.RankKey) return card.RankTitle;
        card.RankKey = key;
        return card.RankTitle = race == 0 ? null : ItemHonorRankName(rank, unit);
    }

    /// <summary>A guild's name from the store every guild answer fills, asked for once per guild.</summary>
    private string? NamedGuildOf(uint guildId)
    {
        if (guildId == 0) return null;
        if (_guildNamesById.TryGetValue(guildId, out string? name)) return name;
        if (_guildIdentityQueried.Add(guildId) && _net?.GuildQuery(guildId) != true)
            _guildIdentityQueried.Remove(guildId);
        return null;
    }

    private Vector3 UnitNameRgb(WorldEntity unit, UnitNameCard card, FactionReaction reaction, double now)
    {
        if (_attackTargetGuid == unit.Guid)
            return NameplateUiLaw.SelectionRgb(reaction, unit.IsPlayer, unit.IsDead,
                combatFlash: true, MovementInfo.ClientUptimeMs());
        if (now >= card.TintUntil)
        {
            card.Tint = UnitNameTintOf(unit, reaction);
            card.TintUntil = now + UnitNameLaw.TintRefreshSeconds;
        }
        return UnitNameLaw.Rgb(card.Tint);
    }

    /// <summary>Relations are the driven body's: its enemies are red whoever is logged in.</summary>
    private UnitNameTint UnitNameTintOf(WorldEntity unit, FactionReaction reaction)
    {
        if (!unit.IsPlayer && (unit.Fields.UnitFlags & UnitNameLaw.PlayerControlled) == 0)
            return UnitNameLaw.CreatureTint(reaction, reaction == FactionReaction.Neutral && UnitIsUnfriendly(unit), unit.IsDead);
        if (!_entities.TryGet(ControlledGuid, out WorldEntity actor)) return UnitNameTint.Player;
        ulong owner = unit.Fields.CharmedBy ?? unit.Fields.CreatedBy ?? 0;
        uint? ownerFlags = owner != 0 && _entities.TryGet(owner, out WorldEntity held) && held.IsUnit
            ? held.Fields.UnitFlags : null;
        return UnitNameLaw.PlayerTint(NameRelationAttacks(unit, actor), NameRelationAttacks(actor, unit),
            UnitNameLaw.IsPvp(unit.Fields.UnitFlags, ownerFlags), InOwnParty(unit.Guid));
    }

    /// <summary>May <paramref name="from"/> attack <paramref name="to"/>, for the colour alone: a dead
    /// enemy player keeps the colour he had alive.</summary>
    private bool NameRelationAttacks(WorldEntity from, WorldEntity to)
    {
        if (from.Guid == to.Guid || (to.Fields.UnitFlags & AttackDisqualifiers) != 0 ||
            ReactionBetween(from, to) == FactionReaction.Friendly) return false;
        ulong a = ReactionPlayerOwner(from), b = ReactionPlayerOwner(to);
        if (a == 0 || b == 0) return true;
        return a != b && _entities.TryGet(a, out WorldEntity ownerA) && _entities.TryGet(b, out WorldEntity ownerB) &&
            PlayerCombatLaw.AttackEnabled(ownerA.Fields, ownerB.Fields);
    }

    private bool UnitIsUnfriendly(WorldEntity unit)
    {
        if (_factions?.TryGet(unit.Fields.FactionTemplate, out FactionTemplateRow row) != true ||
            !_entities.TryGet(ControlledGuid, out WorldEntity actor)) return false;
        var body = actor.Fields.Bytes0;
        return TryCurrentReputationRank(ControlledGuid, row.Faction, body.Race, body.Class, out byte rank) && rank == 2;
    }

    /// <summary>The driven body and the others in its own party: a raid's other groups are not party.</summary>
    private bool InOwnParty(ulong guid)
    {
        if (guid == ControlledGuid) return true;
        if (!_partyInGroup) return false;
        if (guid == LocalPlayerGuid) return true;
        foreach (PartyMember member in _partyMembers)
            if (member.Guid == guid) return (member.Subgroup & 0x7f) == (_partyOwnFlags & 0x7f);
        return false;
    }

    private bool PlateSuppressedFor(WorldEntity unit, FactionReaction reaction) =>
        reaction == FactionReaction.Friendly && unit.IsCreature &&
        _creatureQueryRecords.TryGetValue(unit.Entry, out CreatureQueryInfo? record) && record is not null &&
        UnitNameLaw.PlateSuppressed(reaction, record.CreatureType);

    /// <summary>Damage turns the name on a unit's plate red. Only a plate that is up can flash.</summary>
    private void ObservePlateDamage(CombatEvent value)
    {
        ulong hurt = CombatFeedbackLaw.DamagedUnit(value);
        if (hurt == 0) return;
        foreach ((_, ulong guid) in _vplateHits)
        {
            if (guid != hurt) continue;
            if (_plateHurtUntil.Count > 256) _plateHurtUntil.Clear();
            _plateHurtUntil[hurt] = NowSeconds() + UnitNameLaw.PlateFlashSeconds;
            return;
        }
    }

    private bool PlateFlashes(ulong guid, double now)
    {
        if (!_plateHurtUntil.TryGetValue(guid, out double until)) return false;
        if (now < until) return true;
        _plateHurtUntil.Remove(guid);
        return false;
    }

    private void ResetUnitNames()
    {
        _unitNameCards.Clear();
        _plateHurtUntil.Clear();
    }
}
