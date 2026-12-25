using System.Runtime.CompilerServices;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;
using MSUIClient.World.Sound;

namespace MSUIClient;

/// <summary>
/// The character speaks its refusals. Every refusal line on screen goes through ShowUiError; the
/// key it came from picks the line, and the body being driven gives race and sex. Only that one
/// voice exists, so other bots can never join in.
/// </summary>
public sealed partial class GameLoop
{
    private VocalUiSoundCatalog? _vocalUiSounds;
    private bool _vocalUiSoundsLoaded;
    private long _refusalVoice;

    /// <summary>The message key a displayed text came from, remembered per string object. Two
    /// messages with the same words keep their own keys.</summary>
    private readonly ConditionalWeakTable<string, string> _refusalKeys = new();

    private string NoteRefusalKey(string text, string key)
    {
        if (text.Length > 0 && RefusalSpeechLaw.TryLine(key, out _))
            _refusalKeys.AddOrUpdate(text, key);
        return text;
    }

    private void SpeakRefusal(string text, string? key = null)
    {
        if (key is null && !_refusalKeys.TryGetValue(text, out key)) return;
        if (!RefusalSpeechLaw.TryLine(key, out byte line) ||
            _audioMixer is null || _soundKits is null || _mpq is null) return;
        if (!RefusalSpeechLaw.MaySpeak(Settings.Audio.EnableErrorSpeech,
                _soundscapePlaybackArmed && AudioFeaturePolicy.ExpandedWorldAudioEnabled,
                _audioMixer.IsLive(_refusalVoice))) return;
        if (!_entities.TryGet(ControlledGuid, out WorldEntity body)) return;
        if (!_vocalUiSoundsLoaded)
        {
            _vocalUiSoundsLoaded = true;
            _vocalUiSounds = VocalUiSoundCatalog.Load(_mpq);
            Console.WriteLine(_vocalUiSounds is null
                ? "[audio] VocalUISounds.dbc unavailable; refusals stay silent"
                : $"[audio] refusal speech: {_vocalUiSounds.Rows} row(s)");
        }
        var traits = body.Fields.Bytes0;
        if (_vocalUiSounds?.TryGet(line, traits.Race, traits.Gender, out uint kit) != true ||
            !_soundKits.TryGet(kit, out SoundEntry entry) || entry.Variants.Count == 0) return;
        const string category = "ui.speech";
        SoundVariant variant = _soundKits.PickVariant(entry);
        _refusalVoice = _audioMixer.Play(new AudioPlayRequest(variant.Path, category,
            Math.Clamp(entry.Volume, 0f, 1f) * _audioMixer.CategoryAmp(category), Looping: false,
            RequestedCue: key, SoundId: kit, Owner: ControlledGuid));
    }

    private string? SpellRefusalKey(string reason, SpellInfo? spell, string source) =>
        RefusalSpeechLaw.SpellKey(reason,
            spell is { } s
                ? new RefusalSpeechLaw.SpellFacts(s.Attributes, s.Category, s.PowerType, s.Targets)
                : null,
            pet: source == "SMSG_PET_CAST_FAILED", hasTarget: _selectionGuid != 0);
}
