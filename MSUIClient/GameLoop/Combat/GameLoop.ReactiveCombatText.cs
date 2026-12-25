using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private const double ReactiveTextSeconds = .2;
    private readonly ReactiveSpellWatch _reactiveSpells = new();
    private readonly ActionSlotState _reactiveSpellFacts = new();
    private double _nextReactiveText;

    /// <summary>Names a reactive spell of the driven body in the middle of the screen as it lights up.</summary>
    private void ObserveReactiveSpells()
    {
        double now = NowSeconds();
        if (!Settings.Controls.ShowReactiveCombatText || _freeView || now < _nextReactiveText ||
            _spellCatalog is not { } catalog || !_entities.TryGet(ControlledGuid, out WorldEntity body)) return;
        _nextReactiveText = now + ReactiveTextSeconds;
        IEnumerable<SpellInfo> known = _actions.KnownSpells
            .Select(id => catalog.TryGet(id, out SpellInfo spell) ? spell : default);
        foreach (string name in _reactiveSpells.Refresh(ControlledGuid, known,
                     spell => ActionSpellUsability(spell, body, _reactiveSpellFacts, null) == ButtonUsability.Usable))
            QueueCenterCombatText(name, CenterCombatTextStyle.Info, critical: true);
    }
}
