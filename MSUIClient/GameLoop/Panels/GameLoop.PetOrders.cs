using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    /// <summary>
    /// Whether the acting body's pet can be ordered right now: in view, not stunned, confused or
    /// fleeing, and its bar not disabled by the server.
    /// </summary>
    private bool PetTakesOrders(WorldEntity? pet) =>
        PetActionBarUiLaw.Usable(_petState, pet?.Fields.UnitFlags);

    /// <summary>A pet spell order starts the pet's own global cooldown, in the pet's store.</summary>
    private void StartPetGlobalCooldown(ulong petGuid, in SpellInfo spell)
    {
        double now = NowSeconds();
        if (petGuid == 0 || petGuid != _petGuid ||
            _petCooldowns.IsOnCooldown(spell.Id, 0, spell, now)) return;
        StartActorGlobalCooldown(_petCooldowns, petGuid, spell, now);
    }

    /// <summary>SMSG_PET_CAST_FAILED: the order never became a cast, so its sweep is taken back.
    /// "Not ready" answers a second press while the first one's cooldown is genuinely running.</summary>
    private void RevertPetGlobalCooldown(uint spellId, byte reason)
    {
        if (SpellCastResultNames.Name(reason).Contains("NOT_READY", StringComparison.Ordinal)) return;
        _petCooldowns.ClearGlobalCooldown(spellId);
    }

    /// <summary>
    /// SMSG_SPELL_GO of the acting body's pet, whether ordered or autocast. The server sends the
    /// owner no cooldown packet for it, so the recovery is started here like the player's own.
    /// </summary>
    private void ObservePetSpellGo(ulong caster, SpellInfo? info, double now)
    {
        if (caster == 0 || caster != _petGuid || info is not { } spell) return;
        StartActorSpellCooldown(_petCooldowns, caster, spell, rangedAttackTimeMs: 0, now);
    }

    /// <summary>/cast falls back to the pet's book when the acting body does not know the name.</summary>
    private bool TryCastPetSpellByName(string name)
    {
        if (_petGuid == 0 || _spellCatalog is null || _petBookSpells.Count == 0) return false;
        var known = new HashSet<uint>(_petBookSpells.Select(PetSpellBookUiLaw.SpellId));
        if (_spellCatalog.FindKnownByName(name, known) is not { } spell) return false;
        uint packed = _petBookSpells.First(word => PetSpellBookUiLaw.SpellId(word) == spell.Id);
        CastPetBookSpell(packed, spell, _entities.TryGet(_petGuid, out WorldEntity pet) ? pet : null);
        return true;
    }
}
