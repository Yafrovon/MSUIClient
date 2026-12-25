using MSUIClient;
using MSUIClient.Formats;

internal static class TextEmoteVoiceClinicalChecks
{
    public static void Run()
    {
        EmoteTextSoundCatalog catalog = EmoteTextSoundCatalog.FromRows(
            (101, 1, 0, 1001), (101, 1, 1, 1002), (101, 2, 0, 2001));
        Check(catalog.Count == 3 && catalog.TryGet(101, 1, 0, out uint humanMale) &&
              humanMale == 1001 && catalog.TryGet(101, 1, 1, out uint humanFemale) &&
              humanFemale == 1002 && catalog.TryGet(101, 2, 0, out uint orcMale) &&
              orcMale == 2001 && !catalog.TryGet(101, 2, 1, out _),
            "EmotesTextSound text/race/sex lookup drift");

        string root = ClientConfig.FindRepoRoot();
        string net = SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop", "Scene",
            "GameLoop.Net.cs"));
        string chat = SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop", "Panels",
            "GameLoop.Chat.cs"));
        Check(net.Contains("_emoteTextSounds = EmoteTextSoundCatalog.Load(_mpq);",
                  StringComparison.Ordinal),
            "EmotesTextSound catalog load drift");
        Check(chat.Contains("_soundscapePlaybackArmed && emoter is not null",
                  StringComparison.Ordinal) &&
              chat.Contains("traits.Race != 0 && _emoteTextSounds?.TryGet(",
                  StringComparison.Ordinal) &&
              chat.Contains("textEmote, traits.Race, traits.Gender, out uint voiceKit",
                  StringComparison.Ordinal) &&
              chat.Contains("category: \"sfx\"", StringComparison.Ordinal),
            "SMSG_TEXT_EMOTE descriptor voice routing or loading-hold gate drift");

        const ulong session = 787, driven = 120, friend = 121, stranger = 900;
        static bool Heard(ulong emoter, bool party = false, bool ignored = false) =>
            MSUIClient.World.Sound.EmoteVoiceLaw.Audible(emoter, session, driven, party, ignored);
        Check(Heard(session) && Heard(driven) && Heard(friend, party: true) &&
              !Heard(stranger) && !Heard(friend, party: true, ignored: true) && !Heard(0),
            "emote voices belong to you, the body you drive and your own party");
        string emotes = SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop", "Combat",
            "GameLoop.Emotes.cs"));
        Check(chat.Contains("EmoteVoiceAudible(sourceGuid)", StringComparison.Ordinal) &&
              chat.Contains("KeepOneEmoteVoice(sourceGuid,", StringComparison.Ordinal) &&
              emotes.Contains("(member.Subgroup & 0x7f) == (_partyOwnFlags & 0x7f)", StringComparison.Ordinal),
            "a stranger's or another raid group's emote is voiced, or voices overlap");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
