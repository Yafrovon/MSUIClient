using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private (string Source, uint Language, ulong Reader, string Shown)? _itemTextShown;

    /// <summary>A page as the body reading it understands it: words of a language it has not
    /// learned come out in that language. Letters carry no language.</summary>
    private string ItemTextInReadersLanguage(ItemTextReadSession read, string source)
    {
        if (read.Language == 0 || source.Length == 0) return source;
        if (_itemTextShown is { } shown && shown.Reader == ControlledGuid &&
            shown.Language == read.Language && shown.Source == source) return shown.Shown;
        if (_mpq is null || !_entities.TryGet(ControlledGuid, out WorldEntity reader)) return source;
        _chatLanguages ??= ChatLanguageCatalog.Load(_mpq);
        _spellCatalog ??= SpellCatalog.Load(_mpq);
        _skillLines ??= SkillLineCatalog.Load(_mpq);
        if (_chatLanguages is null || _spellCatalog is null || _skillLines is null) return source;
        // A driven companion's skill values may not reach this client. Its languages do, as spells,
        // and a learned language is always learned in full.
        bool skillsKnown = reader.Fields.PlayerSkills().Any();
        uint skill = 0;
        foreach (uint spell in ActionsFor(ControlledGuid).KnownSpells)
            if (_spellCatalog.DeclaredLanguage(spell) == read.Language &&
                _skillLines.SpellLine(spell) is var line and not 0)
                skill = Math.Max(skill, skillsKnown
                    ? reader.Fields.PlayerLanguageSkillValue(line) : ChatLanguageCatalog.FluentSkill);
        string text = _chatLanguages.GarblePage(read.Language, skill, source);
        _itemTextShown = (source, read.Language, ControlledGuid, text);
        return text;
    }
}
