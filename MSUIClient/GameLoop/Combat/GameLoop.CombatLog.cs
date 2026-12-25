using System.Numerics;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;
using MsgType = MSUIClient.Engine.UI.ChatFrameLaw.MsgType;

namespace MSUIClient;

/// <summary>
/// The Combat Log tab's feed: it answers CombatLogWriter's questions about the world and puts the
/// finished lines in chat. "You" is the body the player acts with, so a driven companion's fight is
/// told from his side.
/// </summary>
public sealed partial class GameLoop
{
    /// <summary>Held lines past this are written with "Unknown" instead of waiting for a name.</summary>
    private const int MaxHeldCombatLines = 64;
    private const double CombatLogUnitSeconds = 0.5;

    private CombatLogHost? _combatLogHost;
    private CombatLogWriter? _combatLogWriter;
    private CombatLogComposer? _combatLogComposer;
    private readonly Dictionary<uint, CombatLogSpell> _combatLogSpells = [];
    private readonly Dictionary<ulong, CombatLogUnit> _combatLogUnits = [];
    private double _combatLogUnitsUntil;
    private ulong _combatLogUnitsFor;
    private int _combatLinesHeld;

    private CombatLogWriter? CombatLog => _net is null ? null
        : _combatLogWriter ??= new(_combatLogHost ??= new(this));

    private void ResetCombatLog()
    {
        _combatLogWriter?.Reset();
        _combatLogUnits.Clear();
        _combatLinesHeld = 0;
    }

    // ── Units ───────────────────────────────────────────────────────────────────────────────

    /// <summary>What a unit is to the acting body, remembered for half a second: a raid's events
    /// ask about the same few units hundreds of times.</summary>
    private CombatLogUnit ClassifyCombatLogUnit(ulong guid)
    {
        double now = NowSeconds();
        if (now >= _combatLogUnitsUntil || _combatLogUnitsFor != ControlledGuid)
        {
            _combatLogUnits.Clear();
            _combatLogUnitsUntil = now + CombatLogUnitSeconds;
            _combatLogUnitsFor = ControlledGuid;
        }
        if (_combatLogUnits.TryGetValue(guid, out CombatLogUnit unit)) return unit;
        unit = ReadCombatLogUnit(guid);
        if (unit != CombatLogUnit.Unknown) _combatLogUnits[guid] = unit;
        return unit;
    }

    private CombatLogUnit ReadCombatLogUnit(ulong guid)
    {
        if (guid == 0) return CombatLogUnit.Unknown;
        if (guid == ControlledGuid) return CombatLogUnit.Me;
        if (!_entities.TryGet(ControlledGuid, out WorldEntity me) ||
            !_entities.TryGet(guid, out WorldEntity unit)) return CombatLogUnit.Unknown;
        if (unit.IsPlayer) return ReadCombatLogPlayer(me, unit);
        ulong owner = (unit.IsGameObject ? unit.Fields.GameObjectCreatedBy
            : unit.Fields.CharmedBy ?? unit.Fields.CreatedBy) ?? 0;
        if (owner == 0 || owner == guid) return CombatLogUnit.Creature;
        if (owner == ControlledGuid) return CombatLogUnit.MyPet;
        if (InActorSubgroup(owner)) return CombatLogUnit.PartyPet;
        return _entities.TryGet(owner, out WorldEntity player) && player.IsPlayer
            ? ReadCombatLogPlayer(me, player) + 1 : CombatLogUnit.Creature;
    }

    private CombatLogUnit ReadCombatLogPlayer(WorldEntity me, WorldEntity player) =>
        CombatLogHostile(me, player) ? CombatLogUnit.HostilePlayer
        : InActorSubgroup(player.Guid) ? CombatLogUnit.Party : CombatLogUnit.FriendlyPlayer;

    /// <summary>Each could attack the other, whether or not either is alive.</summary>
    private bool CombatLogHostile(WorldEntity a, WorldEntity b) => a.IsPlayer &&
        ReactionBetween(a, b) != FactionReaction.Friendly &&
        ReactionBetween(b, a) != FactionReaction.Friendly &&
        PlayerCombatLaw.AttackEnabled(a.Fields, b.Fields) &&
        PlayerCombatLaw.AttackEnabled(b.Fields, a.Fields);

    /// <summary>In the acting body's own group of five, which in a raid is his subgroup.</summary>
    private bool InActorSubgroup(ulong guid) => _partyInGroup &&
        GroupSubgroupOf(guid) is int theirs and >= 0 && theirs == GroupSubgroupOf(ControlledGuid);

    private int GroupSubgroupOf(ulong guid)
    {
        if (guid == LocalPlayerGuid) return _partyOwnFlags & 0x7f;
        foreach (PartyMember member in _partyMembers)
            if (member.Guid == guid) return member.Subgroup & 0x7f;
        return -1;
    }

    private CombatLogSpell CombatLogSpellOf(uint spellId)
    {
        if (_combatLogSpells.TryGetValue(spellId, out CombatLogSpell? known)) return known;
        if (ChatSpell(spellId) is not { } spell)
            return _spellCatalog is null ? CombatLogSpell.Unknown
                : _combatLogSpells[spellId] = CombatLogSpell.Unknown;
        return _combatLogSpells[spellId] = new(spell.Name, spell.Attributes, spell.AttributesEx4,
            IsHarmfulSpell(spellId), spell.StackAmount, spell.EffectIds);
    }

    // ── Writing ─────────────────────────────────────────────────────────────────────────────

    private CombatLogComposer CombatLogWords => _combatLogComposer ??=
        new(key => InventoryGlobalString(key, "") is { Length: > 0 } text ? text : null);

    private void WriteCombatLogLine(in CombatLogLine line)
    {
        if (TryWriteCombatLogLine(line, _combatLinesHeld >= MaxHeldCombatLines)) return;
        HoldCombatLogLine(line);
    }

    private bool TryWriteCombatLogLine(in CombatLogLine line, bool force)
    {
        if (!CombatLogWords.TryCompose(line, _combatLogHost!, force, out string? text)) return false;
        if (text is { Length: > 0 })
            StoreChatLine((CombatLogLaw.AboutSession(line) ? SessionPrefix() : "") + text, line.Type);
        return true;
    }

    // Apart from WriteCombatLogLine, so that only a line that waits pays for the closure.
    private void HoldCombatLogLine(CombatLogLine line)
    {
        _combatLinesHeld++;
        _pendingChat.PostOrHold(force =>
        {
            if (!TryWriteCombatLogLine(line, force)) return false;
            _combatLinesHeld--;
            return true;
        }, NowSeconds());
    }

    // ── Object updates: deaths, auras, a pet's loyalty ──────────────────────────────────────

    private readonly record struct CombatLogBefore(bool Lived, uint Bytes1);

    private static CombatLogBefore CaptureCombatLog(ObjectUpdate update, WorldEntity? unit) =>
        update.Kind == UpdateKind.Values && unit is { IsUnit: true }
            ? new(unit.Fields.MaxHealth > 0 && !unit.IsDead,
                unit.Fields.GetU32(ObjectFields.UNIT_FIELD_BYTES_1) ?? 0)
            : default;

    /// <summary>A unit's changed fields as lines. Only a unit already in view counts: what comes
    /// into view dead or enchanted has no news to tell.</summary>
    private void PostCombatLogUpdate(ObjectUpdate update, CombatLogBefore before,
        Dictionary<byte, AuraSnapshot> aurasBefore)
    {
        if (update.Kind != UpdateKind.Values || update.Fields is not { } changed ||
            CombatLog is not { } log || !_entities.TryGet(update.Guid, out WorldEntity unit) ||
            !unit.IsUnit) return;
        if (before.Lived && unit.IsDead)
            log.Death(unit.Guid, unit.Fields.CreatedBySpell, NowSeconds());
        if (changed.ChangesAuras) PostCombatLogAuras(log, unit, aurasBefore);
        uint bytes1 = unit.Fields.GetU32(ObjectFields.UNIT_FIELD_BYTES_1) ?? 0;
        byte loyalty = (byte)(bytes1 >> 8), loyaltyBefore = (byte)(before.Bytes1 >> 8);
        if (loyalty != loyaltyBefore && loyalty != 0 && loyaltyBefore != 0 &&
            unit.Fields.PetNumber != 0 && ClassifyCombatLogUnit(unit.Guid) == CombatLogUnit.MyPet)
            log.Notice(loyalty > loyaltyBefore ? CombatLogLaw.LoyaltyGain : CombatLogLaw.LoyaltyLoss);
    }

    private static void PostCombatLogAuras(CombatLogWriter log, WorldEntity unit,
        Dictionary<byte, AuraSnapshot> before)
    {
        // The dead lose everything at once; their own line says why.
        if (!unit.IsDead)
            foreach ((byte slot, AuraSnapshot old) in before)
                if (unit.Fields.AuraSpell(slot) != old.SpellId)
                    log.Aura(unit.Guid, old.SpellId, old.Helpful, gone: true);
        foreach ((byte slot, uint spellId, _, _, byte stacks) in unit.Fields.Auras())
        {
            bool held = before.TryGetValue(slot, out AuraSnapshot old) && old.SpellId == spellId;
            if (!held || stacks > old.Stacks)
                log.Aura(unit.Guid, spellId, slot < 32, gone: false, held ? stacks : 0);
        }
    }

    /// <summary>The combat log's questions, answered by the loop that owns the world.</summary>
    private sealed class CombatLogHost(GameLoop game) : ICombatLogWorld, ICombatLogNames
    {
        public CombatLogUnit Classify(ulong guid) => game.ClassifyCombatLogUnit(guid);
        public bool Holds(ulong guid) => game._entities.TryGet(guid, out _);
        public bool HoldsUnit(ulong guid) =>
            game._entities.TryGet(guid, out WorldEntity unit) && unit.IsUnit;
        public CombatLogSpell Spell(uint spellId) => game.CombatLogSpellOf(spellId);
        public string? EnchantmentName(uint id) =>
            game._enchantCatalog?.TryGet(id, out EnchantInfo row) == true && !row.HidesTooltipName
                ? row.Name : null;
        public bool Wanted(MsgType type) => game.ChatTypeShown(type);
        public void Write(in CombatLogLine line) => game.WriteCombatLogLine(line);

        public float DistanceSquared(ulong guid) =>
            game._entities.TryGet(guid, out WorldEntity unit) &&
            game.TryGetInteractionBodyPose(out WorldBodyPose body)
                ? Vector3.DistanceSquared(body.Position, unit.Position) : 0f;

        public ulong OwnerOf(ulong guid) => game._entities.TryGet(guid, out WorldEntity unit)
            ? unit.Fields.SummonedBy ?? unit.Fields.CreatedBy ?? 0 : 0;

        public string? OpenedName(ulong guid)
        {
            if (!game._entities.TryGet(guid, out WorldEntity opened)) return null;
            if (opened.IsGameObject)
                return game._gameObjectTemplates.TryGetValue(opened.Entry, out var template)
                    ? template.Name : null;
            return game._items?.TryGet(opened.Entry, out ItemTemplate? item) == true ? item?.Name : null;
        }

        public bool TryUnit(ulong guid, bool force, out string name)
        {
            name = "";
            if (guid == 0) return true;
            if (GuidInfo.IsPlayer(guid)) return game.TryNamePlayer(guid, force, out name);
            if (game._entities.TryGet(guid, out WorldEntity unit) && !unit.IsPlayer)
            {
                if (unit.IsGameObject)
                {
                    name = OpenedName(guid) ?? "";
                    if (name.Length == 0) game.RequireGameObjectTemplate(unit);
                }
                else
                {
                    name = game.ResolveCreatureOrPetName(unit, "");
                    if (name.Length == 0) game.EnsureUnitNameRequested(unit);
                }
            }
            if (name.Length > 0) return true;
            if (game.TryResolveCombatXpVictim(guid, out name)) return true;
            if (unit is null) game.BeginCombatXpVictimQuery(guid);
            if (force) name = game.InventoryGlobalString("UNKNOWN", "Unknown");
            return force;
        }

        public bool TryItem(uint entry, bool force, out string name)
        {
            name = "";
            if (game._items?.TryGet(entry, out ItemTemplate? item) == true)
            {
                name = item?.Name ?? game.InventoryGlobalString("UNKNOWN", "Unknown");
                return true;
            }
            if (game._net is not null) game._items?.Require(entry, 0, game._net);
            if (force) name = game.InventoryGlobalString("UNKNOWN", "Unknown");
            return force;
        }
    }
}
