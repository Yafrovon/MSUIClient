using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private bool _trainerRoleSeen, _bankRoleSeen;

    private SpellInfo? TrainerTaughtSpell(in SpellInfo wire) =>
        _spellCatalog is null ? null : TrainerServiceDetailLaw.Taught(wire, _spellCatalog.TryGet);

    private ItemTemplate? TrainerProduct(SpellInfo? taught)
    {
        uint product = taught is { } spell ? _spellCatalog?.CreatedItem(spell.Id) ?? 0 : 0;
        if (product == 0 || _items is null) return null;
        if (_net is not null) _items.Require(product, 0, _net);
        return _items.TryGet(product, out ItemTemplate? item) ? item : null;
    }

    private string? TrainerDetailIcon(uint trainerType, SpellInfo wire)
    {
        SpellInfo? taught = TrainerTaughtSpell(wire);
        return trainerType == TrainerServiceDetailLaw.TradeSkillTrainerType && taught is { } spell &&
            _spellCatalog?.CreatedItem(spell.Id) is > 0
            ? TrainerProduct(taught)?.IconPath : wire.IconPath;
    }

    private string TrainerDetailDescription(uint trainerType, byte state, SpellInfo wire)
    {
        SpellInfo? taught = TrainerTaughtSpell(wire);
        uint level = _entities.TryGet(ControlledGuid, out WorldEntity actor) ? actor.Level : 0;
        return TrainerServiceDetailLaw.Description(trainerType, state, wire, taught,
            TrainerProduct(taught)?.Description ?? "",
            spell => _spellCatalog is null ? spell.Description
                : SpellTooltipLaw.Substitute(spell.Description, spell, _spellCatalog, level));
    }

    /// <summary>The taught spell's tooltip, or the made item's, which is offered here at once.</summary>
    private PreparedSharedSpellTooltip? PrepareTrainerServiceTooltip(uint service, float scale,
        Vector2 minimum, Vector2 maximum, IReadOnlyList<TrainerServiceUiLaw.Requirement> requirements)
    {
        SpellInfo? taught = _spellCatalog?.TryGet(service, out SpellInfo wire) == true
            ? TrainerTaughtSpell(wire) : null;
        if (taught is { } made && TrainerServiceDetailLaw.ShowsProduct(made) &&
            _spellCatalog!.CreatedItem(made.Id) != 0)
        {
            if (TrainerProduct(made) is { } item)
                OfferPreparedItemTooltip(new("item:trainer-service", service),
                    PrepareItemTooltipBodySnapshot(item, 1), new(maximum.X, minimum.Y),
                    nextWindowPivot: Vector2.UnitY);
            return null;
        }
        return PrepareSharedSpellTooltip(new("spell:trainer-service", service), taught?.Id ?? service,
            scale, SpellTooltipPlacement.OwnerRight, minimum, maximum,
            requirements.Select(x => (x.Text, x.Color)).ToArray(), TrainerTooltipCaster);
    }

    private bool KnowsSpellOrLaterRank(uint spell) =>
        ActionsFor(ControlledGuid).KnownSpells is var known && (known.Contains(spell) ||
            _skillLines is not null && known.Any(id => _skillLines.IsLaterRank(id, spell)));

    private bool KnowsDualWield() => _spellCatalog is not null && ActionsFor(ControlledGuid).KnownSpells.Any(id =>
        _spellCatalog.TryGet(id, out SpellInfo spell) && spell.EffectIds?.Contains(40u) == true);
}
