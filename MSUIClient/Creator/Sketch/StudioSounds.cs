using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.World.Sound;

namespace MSUIClient.Creator.Sketch;

// Spell sounds for Studio art that the game has no single cue for. Each is ONE mono 44.1 kHz
// WAV, timed to the beats of the Sketch it belongs to, because a stage carries one sound.
//
// They are built from the game's own samples first: the mage precast, the arcane missile hit,
// the wand launch, a page turning, parchment set down, coins, the thunder clap, holy and shadow
// impacts, a bell. That is what makes a cue sound like Azeroth. A first pass of pure synthesis
// sounded like a browser card game (owner, December 20): thin, dry clicks and sine arpeggios.
// Synthesis now only adds weight under a hit or air around a move, and everything shares one
// short room, so a cue has a body, a low end and a tail.
//
// Nothing is stored on disk. The cues are mixed at startup, registered as extra sound entries
// above the game's own range and served to the mixer through the archive override. A published
// spell needs the same rows and files in its patch: until the Completer writes them, these play
// in MSUIClient's own preview only.
public static class StudioSounds
{
    public const uint FirstId = 910000;
    private const int Rate = 44100;

    private enum Cue
    {
        CardThrow, ChipThrow, Deal10, Deal15, Deal25, Arcana10, Arcana15, Arcana25,
        Stuck, Flush, Crosscut, Pickup, Guillotine, Tower, Lodestar, Fortune, Reaper, LastTrump,
        CardHouse, Jester, AllIn, Waterfall
    }

    private static uint Id(Cue cue) => FirstId + (uint)cue;

    /// <summary>The sound that belongs to each piece of card art in a recipe. Null keeps the donor's.
    /// A card in flight keeps the stock missile loop.</summary>
    public static (uint? Precast, uint? Cast, uint? Impact) For(StudioPlan plan)
    {
        uint? precast = null, cast = null, impact = null;
        int band = plan.CastMs >= 2500 ? 2 : plan.CastMs >= 1500 ? 1 : 0;
        if (plan.CastMs > 0 && plan.Gather == StudioGather.Deal) precast = Id(Cue.Deal10 + band);
        if (plan.CastMs > 0 && plan.Gather == StudioGather.Arcana) precast = Id(Cue.Arcana10 + band);
        if (plan.CustomFlight && plan.Form is StudioForm.Card or StudioForm.Chip)
            cast = Id(plan.Form == StudioForm.Chip ? Cue.ChipThrow : Cue.CardThrow);
        if (plan.Burst is >= 121 and <= 134) impact = Id(Cue.Stuck + (plan.Burst - 121));
        return (precast, cast, impact);
    }

    public static void Register(SoundEntriesCatalog catalog, MpqMount mpq)
    {
        var bank = new Bank(mpq);
        foreach (Cue cue in Enum.GetValues<Cue>())
        {
            string path = $@"Sound\Spells\Studio\{cue}.wav";
            mpq.SetOverride(path, Wav(Render(cue, bank)));
            catalog.Add(new SoundEntry(Id(cue), 1, "Studio" + cue, [new SoundVariant(path, 1)], 1, 0, 8, 45, 0));
        }
    }

    /// <summary>Every cue as a WAV, with the game samples it could not read, for listening and for the offline check.</summary>
    public static (List<(string Name, uint Id, byte[] Wav)> Cues, IReadOnlyCollection<string> Missing) All(MpqMount mpq)
    {
        var bank = new Bank(mpq);
        var cues = Enum.GetValues<Cue>().Select(cue => (cue.ToString(), Id(cue), Wav(Render(cue, bank)))).ToList();
        return (cues, bank.Missing);
    }

    // ── The game's samples ──────────────────────────────────────────────────

    private const string
        Page = @"Sound\Interface\iAbilitiesTurnPageA.wav",
        Pick = @"Sound\interface\PickUp\PickUpParchment_Paper.wav",
        Put = @"Sound\interface\PickUp\PutDownParchment_Paper.wav",
        Book = @"Sound\interface\PickUp\PutDownBook.wav",
        Crinkle = @"Sound\Spells\Tradeskills\Tailoring.wav",
        Evaporate = @"Sound\Doodad\Scroll_BookEvaporate01.wav",
        Wand = @"Sound\Spells\ShootWandLaunchArcane.wav",
        ArcaneHit = @"Sound\Spells\ArcaneMissileImpact1a.wav",
        ArcaneBoom = @"Sound\Spells\ArcaneExplosion.wav",
        MagePrecast = @"Sound\Spells\PreCastMageLow.wav",
        HolyPrecast = @"Sound\Spells\PreCastHolyMagicLow.wav",
        ShadowPrecast = @"Sound\Spells\PreCastShadowMagicLow.wav",
        Coin = @"Sound\Interface\LootCoinSmall.wav",
        Money = @"Sound\Interface\iMoneyDialogOpen.wav",
        Drop = @"Sound\Interface\uSpellIconDrop.wav",
        Bolt = @"Sound\Spells\LightningBoltImpact.wav",
        Clap = @"Sound\Spells\ThunderClap.wav",
        Quake = @"Sound\Spells\EarthquakeCameraShake.wav",
        Stone = @"Sound\Doodad\Stone_Door01open.wav",
        Rock = @"Sound\Spells\RockBiterImpact.wav",
        HolyLow = @"Sound\Spells\DirectDamage\HolyImpactDDLow.wav",
        HolyUber = @"Sound\Spells\DirectDamage\HolyImpactDDUber.wav",
        Prayer = @"Sound\Spells\PrayerofHealing.wav",
        FlashHeal = @"Sound\Spells\FlashHeal_Low_Base.wav",
        MoonBeam = @"Sound\Spells\MoonBeam_Impact_BaseTarget.wav",
        Resurrection = @"Sound\Spells\Resurrection.wav",
        DeathCoil = @"Sound\Spells\DeathCoilTarget.wav",
        Ghostly = @"Sound\Spells\GhostlyStrikeImpact.wav",
        SoulFunnel = @"Sound\Spells\SoulFunnel.wav",
        Sharpen = @"Sound\Spells\Tradeskills\SharpenWeapon1.wav",
        Swing = @"Sound\Spells\WarriorSwings\SwingWeaponSpecialWarriorA.wav",
        Whirl = @"Sound\Spells\WhirlwindShort.wav",
        Bell = @"Sound\Spells\ShaysBell.wav",
        Trap = @"Sound\Doodad\G_HunterTrapOpen.wav",
        Polymorph = @"Sound\Spells\PolyMorphTarget.wav",
        Vanish = @"Sound\Spells\Vanish.wav",
        Purge = @"Sound\Spells\Purge.wav",
        Nether = @"Sound\Spells\NetherwindFocusImpact.wav",
        ManaBurn = @"Sound\Spells\ManaBurnImpact.wav";

    // Decoded once, as mono floats at the mix rate. A sample the archive lacks is skipped and reported.
    private sealed class Bank(MpqMount mpq)
    {
        private readonly Dictionary<string, float[]?> _samples = new(StringComparer.OrdinalIgnoreCase);
        public readonly SortedSet<string> Missing = new(StringComparer.OrdinalIgnoreCase);

        public float[]? Get(string path)
        {
            if (_samples.TryGetValue(path, out var known)) return known;
            float[]? pcm = null;
            if (mpq.ReadFile(path) is { Length: > 44 } bytes)
            {
                if (bytes[0] != 'R' && Mp3Decoder.TryDecode(bytes, path, out var wav)) bytes = wav;
                pcm = Decode(bytes);
            }
            if (pcm == null) Missing.Add(path);
            return _samples[path] = pcm;
        }

        private static float[]? Decode(byte[] b)
        {
            if (b.Length < 44 || b[0] != 'R' || b[1] != 'I' || b[8] != 'W') return null;
            int channels = 0, rate = 0, bits = 0, tag = 0, data = -1, size = 0;
            for (int at = 12; at + 8 <= b.Length;)
            {
                int length = BitConverter.ToInt32(b, at + 4);
                if (b[at] == 'f' && b[at + 1] == 'm' && b[at + 2] == 't')
                {
                    tag = BitConverter.ToUInt16(b, at + 8);
                    channels = BitConverter.ToUInt16(b, at + 10);
                    rate = BitConverter.ToInt32(b, at + 12);
                    bits = BitConverter.ToUInt16(b, at + 22);
                }
                else if (b[at] == 'd' && b[at + 1] == 'a' && b[at + 2] == 't' && b[at + 3] == 'a')
                {
                    data = at + 8;
                    size = Math.Min(length, b.Length - data);
                    break;
                }
                at += 8 + length + (length & 1);
            }
            if (tag != 1 || data < 0 || channels is < 1 or > 2 || bits is not (8 or 16) || rate < 4000) return null;
            int frame = channels * bits / 8, frames = size / frame;
            var mono = new float[frames];
            for (int i = 0; i < frames; i++)
            {
                float sum = 0;
                for (int c = 0; c < channels; c++)
                    sum += bits == 16 ? BitConverter.ToInt16(b, data + i * frame + c * 2) / 32768f : (b[data + i * frame + c] - 128) / 128f;
                mono[i] = sum / channels;
            }
            if (rate == Rate) return mono;
            // Bring it to the mix rate once, so a pitch of one always means the sound as shipped.
            var result = new float[(int)((long)frames * Rate / rate)];
            for (int i = 0; i < result.Length; i++)
            {
                float at = (float)i * rate / Rate;
                int k = (int)at;
                result[i] = k + 1 < frames ? mono[k] + (mono[k + 1] - mono[k]) * (at - k) : mono[Math.Min(k, frames - 1)];
            }
            return result;
        }
    }

    // ── The mix ─────────────────────────────────────────────────────────────

    private sealed class Track(double seconds, int seed, Bank bank)
    {
        public readonly float[] Data = new float[(int)(seconds * Rate)];
        private readonly Random _random = new(seed);

        private float White() => (float)(_random.NextDouble() * 2 - 1);

        // A game sample, laid in at a time. Pitch also changes its length, as a tape would.
        public void Play(double at, string path, float gain, float pitch = 1, double length = 9, double from = 0, double fade = .06)
        {
            if (bank.Get(path) is not { } pcm) return;
            int start = (int)(at * Rate), offset = (int)(from * Rate);
            int n = (int)Math.Min(length * Rate, (pcm.Length - offset - 2) / pitch);
            int tail = Math.Max(1, (int)(fade * Rate));
            for (int i = 0; i < n && start + i < Data.Length; i++)
            {
                float source = offset + i * pitch;
                int k = (int)source;
                float v = pcm[k] + (pcm[k + 1] - pcm[k]) * (source - k);
                float envelope = MathF.Min(1, i / 60f) * MathF.Min(1, (n - i) / (float)tail);
                if (start + i >= 0) Data[start + i] += gain * envelope * v;
            }
        }

        // Noise through a state-variable band filter whose centre can glide. shape(t) is the envelope over 0..1.
        public void Noise(double at, double length, float from, float to, float q, float gain, Func<float, float> shape)
        {
            int start = (int)(at * Rate), n = (int)(length * Rate);
            float low = 0, band = 0;
            for (int i = 0; i < n && start + i < Data.Length; i++)
            {
                float t = (float)i / n;
                float centre = from * MathF.Pow(to / from, t);
                float f = 2 * MathF.Sin(MathF.PI * MathF.Min(centre, Rate * .2f) / Rate);
                float hp = White() - low - q * band;
                band += f * hp;
                low += f * band;
                if (start + i >= 0) Data[start + i] += gain * shape(t) * band;
            }
        }

        // Air moved by something passing: soft, wide and without an edge.
        public void Air(double at, double length, float from, float to, float gain) =>
            Noise(at, length, from, to, 1.3f, gain, t => MathF.Pow(MathF.Sin(MathF.PI * t), 1.5f));

        // Weight under a hit: a short falling tone and a breath of low noise. Felt more than heard.
        public void Weight(double at, float gain = 1, float hertz = 80)
        {
            int start = (int)(at * Rate), n = (int)(.22 * Rate);
            double phase = 0;
            for (int i = 0; i < n && start + i < Data.Length; i++)
            {
                float t = (float)i / Rate;
                phase += Math.Tau * hertz * (.5f + .5f * MathF.Exp(-t * 22)) / Rate;
                if (start + i >= 0) Data[start + i] += gain * MathF.Exp(-t * 16) * MathF.Min(1, i / 30f) * (float)Math.Sin(phase);
            }
            Noise(at, .14, 260, 110, 1.3f, 1.6f * gain, t => MathF.Exp(-6 * t));
        }

        // Loose cards in the air, from the game's own paper: page turns at uneven pitches over a crinkle.
        public void Cards(double at, double length, float gain, int count)
        {
            Play(at, Crinkle, .5f * gain, 1.15f, length, .05, length * .4);
            for (int i = 0; i < count; i++)
            {
                double when = at + length * .75 * i / count + .02 * (i % 3);
                Play(when, Page, .55f * gain * (1 - .4f * i / count), 1.15f + .09f * ((i * 7) % 6), .22, .0, .1);
            }
        }

        // A card giving up its magic: the game's own evaporating scroll, a small arcane hit and a rip of paper.
        public void Burst(double at, float gain = 1, float pitch = 1)
        {
            Play(at, Evaporate, .6f * gain, 1.15f * pitch, .8, 0, .3);
            Play(at, ArcaneHit, .34f * gain, 1.3f * pitch, .5);
            Play(at, Crinkle, .4f * gain, 1.9f * pitch, .14, .1, .06);
        }

        // The same magic drawn back in: a vanish, then a small arcane tick where it closes.
        public void Fold(double at, float gain = 1, double length = .35)
        {
            Play(at, Vanish, .5f * gain, 1.2f, length + .2, 0, .15);
            Air(at, length, 800, 3200, .16f * gain);
            Play(at + length * .85, ArcaneHit, .3f * gain, 1.5f, .35);
        }

        // One short room for every cue: four damped combs and two allpasses.
        private void Room(float wet, float decay)
        {
            int[] combs = [1557, 1617, 1491, 1422], passes = [225, 556];
            var send = new float[Data.Length];
            foreach (int delay in combs)
            {
                var line = new float[delay];
                float damp = 0;
                for (int i = 0; i < Data.Length; i++)
                {
                    float y = line[i % delay];
                    damp = y * .7f + damp * .3f;
                    line[i % delay] = Data[i] + damp * decay;
                    send[i] += y * .25f;
                }
            }
            foreach (int delay in passes)
            {
                var line = new float[delay];
                for (int i = 0; i < send.Length; i++)
                {
                    float held = line[i % delay], x = send[i];
                    line[i % delay] = x + held * .5f;
                    send[i] = held - x * .5f;
                }
            }
            for (int i = 0; i < Data.Length; i++) Data[i] += wet * send[i];
        }

        public float[] Finish(float peak = .9f, float room = .2f)
        {
            Room(room, .78f);
            float max = 1e-6f;
            foreach (float v in Data) max = MathF.Max(max, MathF.Abs(v));
            var result = new float[Data.Length];
            // A soft knee keeps a struck peak from clipping after the level is set.
            for (int i = 0; i < result.Length; i++) result[i] = MathF.Tanh(Data[i] / max * peak * 1.2f);
            for (int i = 0; i < Rate / 25 && i < result.Length; i++) result[^(i + 1)] *= i / (Rate / 25f);
            return result;
        }
    }

    private static float[] Render(Cue cue, Bank bank)
    {
        int seed = 7919 * ((int)cue + 1);
        Track New(double seconds) => new(seconds + .35, seed, bank);
        switch (cue)
        {
            case Cue.CardThrow:
            {
                var t = New(.5);
                t.Play(0, Wand, .8f, 1.12f, .5);
                t.Play(0, Page, .5f, 1.5f, .16);
                t.Air(.01, .22, 1400, 3600, .22f);
                return t.Finish(.8f, .14f);
            }
            case Cue.ChipThrow:
            {
                var t = New(.5);
                t.Play(0, Coin, .8f, .9f, .4);
                t.Play(.02, Wand, .5f, .88f, .45);
                return t.Finish(.8f, .14f);
            }
            case Cue.Deal10 or Cue.Deal15 or Cue.Deal25:
            {
                float s = cue == Cue.Deal10 ? 1 : cue == Cue.Deal15 ? 1.5f : 2.5f;
                var t = New(s);
                t.Play(0, MagePrecast, .55f, 1, s, 0, .25);
                // The spring: the deck runs from one hand to the other.
                for (int i = 0; i < 7; i++) t.Play((.03 + .06 * i) * s, Page, .5f, 1.35f + .06f * i, .12, 0, .06);
                t.Play(.04 * s, Crinkle, .32f, 1.3f, .42 * s, .05, .15);
                // The fan: five cards set against each other.
                for (int k = 0; k < 5; k++) t.Play((.47 + .065 * k) * s, Put, .5f, 1.15f + .07f * k, .14, 0, .08);
                t.Play(.83 * s, Sharpen, .38f, 1.35f, .3, 0, .12);
                t.Air(.8 * s, .22 * s, 900, 3000, .14f);
                return t.Finish(.75f, .2f);
            }
            case Cue.Arcana10 or Cue.Arcana15 or Cue.Arcana25:
            {
                float s = cue == Cue.Arcana10 ? 1 : cue == Cue.Arcana15 ? 1.5f : 2.5f;
                var t = New(s);
                t.Play(0, MagePrecast, .5f, .9f, s, 0, .3);
                t.Play(0, ShadowPrecast, .3f, 1.15f, s, 0, .3);
                // Nine trumps come up out of the ground, each lifted like parchment.
                for (int i = 0; i < 9; i++) t.Play((.04 + .075 * i) * s, Pick, .34f, .85f + .045f * i, .2, 0, .1);
                // Three bells mark the climb: low, middle, high.
                for (int i = 0; i < 3; i++) t.Play((.26 + .22 * i) * s, Bell, .2f + .04f * i, .8f + .2f * i, .9, 0, .5);
                t.Play(.8 * s, Purge, .34f, 1.1f, .6, 0, .3);
                return t.Finish(.75f, .26f);
            }
            case Cue.Stuck:
            {
                var t = New(1.6);
                t.Fold(1, .8f, .32);
                t.Play(0, Sharpen, .55f, 1.5f, .22, 0, .1);
                t.Play(.01, ArcaneHit, .8f, 1.1f, .9);
                t.Play(.02, Put, .6f, .9f, .2);
                t.Weight(.01, .5f, 95);
                t.Play(.12, Crinkle, .22f, 1.6f, .3, .1, .15);
                return t.Finish(.85f, .18f);
            }
            case Cue.Flush:
            {
                var t = New(1.9);
                for (int i = 0; i < 5; i++)
                {
                    t.Play(.05 * i + .1, Put, .7f, .88f + .06f * i, .2);
                    t.Weight(.05 * i + .1, .22f, 120);
                }
                t.Play(.4, Purge, .36f, 1.25f, .55, 0, .2);
                t.Play(.95, ArcaneBoom, .8f, 1, 1.2);
                t.Play(.95, ArcaneHit, .5f, 1.25f, .7);
                t.Weight(.95, .6f);
                for (int i = 0; i < 5; i++) t.Burst(.98 + .02 * i, .55f, .9f + .06f * i);
                return t.Finish(.88f, .22f);
            }
            case Cue.Crosscut:
            {
                var t = New(1.6);
                for (int i = 0; i < 8; i++)
                {
                    int rank = i / 2;
                    double go = .1 + .055 * (3 - rank) + (i % 2 == 0 ? 0 : .025);
                    t.Play(go, Sharpen, .34f, 1.45f + .11f * (3 - rank) + .06f * (i % 2), .13, 0, .07);
                }
                t.Play(.48, Swing, .8f, 1.05f, .6);
                t.Play(.5, Sharpen, .55f, 1.1f, .35, 0, .15);
                t.Play(.5, ArcaneHit, .7f, .95f, .9);
                t.Weight(.5, .7f);
                t.Burst(.52, .9f);
                return t.Finish(.88f, .2f);
            }
            case Cue.Pickup:
            {
                var t = New(1.9);
                for (int i = 0; i < 4; i++)
                {
                    t.Play(.05 * i, Put, .8f, .84f + .1f * i, .2);
                    t.Weight(.05 * i, .25f, 130);
                }
                t.Play(.02, ArcaneHit, .45f, 1.2f, .6);
                // Bottom to top, each card goes off in turn.
                for (int i = 0; i < 4; i++) t.Burst(.5 + .1 * i, .75f, .9f + .1f * i);
                return t.Finish(.85f, .2f);
            }
            case Cue.Guillotine:
            {
                var t = New(2.3);
                t.Play(0, Swing, .7f, .78f, .5);
                t.Play(.13, Rock, .9f, .9f, 1.2);
                t.Play(.13, Book, .8f, .6f, .5);
                t.Weight(.13, 1, 62);
                // A crown rises round it.
                t.Play(.15, Bell, .45f, 1, 1.2, 0, .6);
                t.Play(.16, HolyLow, .4f, 1.1f, .9, 0, .4);
                t.Burst(1.15, 1.2f, .8f);
                t.Weight(1.15, .4f, 90);
                return t.Finish(.9f, .24f);
            }
            case Cue.Tower:
            {
                var t = New(3.1);
                t.Air(0, .16, 2200, 500, .3f);
                t.Play(.14, Book, .9f, .55f, .5);
                t.Weight(.14, .7f, 70);
                // Stone grinds up out of the card.
                t.Play(.34, Stone, .8f, .9f, .62, 0, .2);
                t.Play(.34, Quake, .4f, 1, .7, 0, .3);
                t.Weight(.86, .5f, 60);
                // The bolt, then the crown coming down.
                t.Play(1.3, Bolt, 1, 1, 1.5);
                t.Play(1.31, Clap, .8f, .9f, 1.5);
                t.Weight(1.31, 1, 50);
                t.Play(1.42, Rock, .7f, .78f, 1.2);
                t.Play(1.36, Quake, .5f, .9f, 1.3, 0, .6);
                for (int i = 0; i < 7; i++)
                    t.Noise(1.48 + .1 * i + .03 * (i % 3), .12, 700 - 50 * i, 300, 1.1f, .9f * (1 - i / 10f), x => MathF.Exp(-5 * x));
                t.Fold(2.46, .9f, .45);
                return t.Finish(.92f, .26f);
            }
            case Cue.Lodestar:
            {
                var t = New(2.7);
                t.Play(0, Pick, .4f, .9f, .25);
                t.Play(0, HolyPrecast, .4f, 1.1f, .5, 0, .2);
                t.Fold(.4, .5f, .28);
                // The star is born.
                t.Play(.45, FlashHeal, .8f, 1, 1.6, 0, .6);
                t.Play(.45, Prayer, .45f, 1.05f, 2, 0, .9);
                t.Play(.47, Bell, .3f, 1.5f, 1.2, 0, .7);
                t.Play(.62, MoonBeam, .3f, 1.1f, 1.4, 0, .7);
                for (int i = 0; i < 3; i++) t.Play(1.05 + .4 * i, Bell, .13f, 1.9f + .25f * (i % 2), .8, 0, .5);
                return t.Finish(.8f, .3f);
            }
            case Cue.Fortune:
            {
                var t = New(2.8);
                t.Play(0, Whirl, .34f, 1.2f, 1.25, 0, .4);
                // Each card that passes the pointer knocks it, slower and slower.
                for (int k = 1; k <= 20; k++)
                    t.Play(1.25 * (1 - Math.Sqrt(1 - k / 20.0)), Drop, .34f + .014f * k, 1.7f - .012f * k, .07, 0, .03);
                t.Play(1.25, Bell, .7f, 1.2f, 1.2, 0, .6);
                // The payout.
                t.Play(1.45, ArcaneHit, .7f, 1, .9);
                t.Play(1.45, Money, .5f, 1, .8);
                for (int i = 0; i < 4; i++) t.Play(1.47 + .08 * i, Coin, .5f, .9f + .1f * i, .5);
                t.Weight(1.45, .5f);
                t.Fold(1.4, .8f, .3);
                t.Burst(2.03, .7f, 1.1f);
                return t.Finish(.86f, .22f);
            }
            case Cue.Reaper:
            {
                var t = New(2.4);
                // A cold breath in, then one long stroke.
                t.Play(0, ShadowPrecast, .5f, .85f, .4, 0, .12);
                t.Air(0, .3, 400, 1500, .2f);
                t.Play(.27, Whirl, .8f, .72f, .5, 0, .2);
                t.Play(.3, Sharpen, .45f, .72f, .4, 0, .2);
                t.Play(.46, DeathCoil, .9f, 1, 1.4);
                t.Play(.46, Ghostly, .6f, .92f, 1);
                t.Weight(.46, .9f, 58);
                t.Play(.6, SoulFunnel, .36f, 1, 1.1, 0, .5);
                t.Play(1.05, Evaporate, .6f, .9f, 1.1);
                return t.Finish(.9f, .28f);
            }
            case Cue.LastTrump:
            {
                var t = New(2.8);
                t.Play(.05, Swing, .5f, .62f, .6);
                // The lesser trumps climb while the great one turns.
                t.Play(.1, Resurrection, .5f, 1, .9, 0, .25);
                t.Play(.1, MagePrecast, .4f, .85f, .9, 0, .25);
                t.Play(.12, Crinkle, .3f, 1.2f, .8, .05, .2);
                // The column.
                t.Play(.95, HolyUber, 1, 1, 1.8);
                t.Play(.95, ArcaneBoom, .7f, .8f, 1.5);
                t.Play(.95, Quake, .4f, .9f, .9, 0, .4);
                t.Weight(.95, 1, 48);
                // It breaks.
                t.Play(1.6, Nether, .6f, 1, 1);
                t.Play(1.6, ManaBurn, .5f, 1.1f, 1);
                t.Play(1.62, Purge, .3f, 1.3f, .6, 0, .3);
                t.Burst(1.62, 1, .8f);
                return t.Finish(.92f, .28f);
            }
            case Cue.CardHouse:
            {
                var t = New(2.6);
                // Sixteen cards set down one after another, each a little higher as the house grows.
                for (int k = 0; k < 16; k++) t.Play(.05 * k + .09, Put, .5f, 1 + .03f * k, .1, 0, .05);
                t.Play(0, MagePrecast, .22f, 1.1f, 1.2, 0, .3);
                // It goes.
                t.Air(1.26, .3, 500, 1400, .25f);
                t.Play(1.3, Book, .6f, .8f, .5);
                t.Weight(1.3, .45f, 85);
                t.Cards(1.3, .6, 1, 6);
                t.Burst(1.86, 1, .9f);
                t.Weight(1.88, .35f, 90);
                return t.Finish(.88f, .22f);
            }
            case Cue.Jester:
            {
                var t = New(2.1);
                t.Play(0, Put, .6f, .9f, .2);
                // The spring lets go.
                t.Play(.16, Trap, .9f, 1.1f, .9);
                t.Play(.17, Polymorph, .5f, 1.15f, 1);
                t.Weight(.16, .4f, 110);
                // Two bells on the hat, each rung twice.
                double[] rings = [.44, .54, .74, .84];
                for (int i = 0; i < rings.Length; i++) t.Play(rings[i], Bell, .26f, i % 2 == 0 ? 2.2f : 2.6f, .3, 0, .2);
                t.Cards(.2, .9, .45f, 4);
                t.Fold(1.44, .8f, .3);
                return t.Finish(.86f, .22f);
            }
            case Cue.AllIn:
            {
                var t = New(2.1);
                // Ten chips land on the stack.
                for (int k = 0; k < 10; k++)
                {
                    t.Play(.1 + .04 * k, Drop, .6f, 1.15f + .035f * k, .09, 0, .04);
                    if (k % 3 == 0) t.Play(.1 + .04 * k, Coin, .4f, 1.1f + .05f * k, .3);
                }
                t.Weight(.1, .7f, 78);
                // The push: the stack goes over and the chips roll away.
                t.Play(.78, Money, .8f, .9f, 1);
                t.Play(.78, Rock, .4f, 1.3f, .6);
                t.Weight(.78, .7f, 72);
                for (int i = 0; i < 7; i++) t.Play(.8 + .075 * i, Coin, .5f * (1 - i / 11f), .8f + .08f * ((i * 5) % 6), .5);
                for (int i = 0; i < 12; i++) t.Play(.82 + .05 * i, Drop, .3f * (1 - i / 16f), 1 + .07f * (i % 5), .08, 0, .04);
                // Each chip goes up in its own light as it runs out.
                for (int i = 0; i < 4; i++) t.Play(1.68 + .03 * i, ArcaneHit, .3f, 1.3f + .1f * i, .4);
                t.Play(1.68, Purge, .3f, 1.2f, .5, 0, .25);
                return t.Finish(.88f, .22f);
            }
            default: // Waterfall
            {
                var t = New(2.7);
                t.Play(0, MagePrecast, .25f, 1.1f, 1.4, 0, .3);
                // The deck runs out in a ribbon.
                t.Play(.12, Crinkle, .55f, 1.2f, 1.3, .05, .3);
                for (int i = 0; i < 13; i++) t.Play(.12 + .09 * i, Page, .36f, 1.25f + .05f * ((i * 3) % 7), .15, 0, .07);
                for (int i = 0; i < 8; i++) t.Play(.66 + .09 * i, Put, .24f, 1.05f + .06f * (i % 4), .1);
                t.Play(1.46, Whirl, .5f, 1.3f, .45, 0, .2);
                t.Play(1.5, ArcaneHit, .5f, 1.05f, .8);
                t.Weight(1.5, .45f);
                t.Burst(1.5, 1.1f, .95f);
                return t.Finish(.86f, .22f);
            }
        }
    }

    private static byte[] Wav(float[] samples)
    {
        using var stream = new MemoryStream(44 + samples.Length * 2);
        using var w = new BinaryWriter(stream);
        w.Write("RIFF"u8);
        w.Write(36 + samples.Length * 2);
        w.Write("WAVEfmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(Rate);
        w.Write(Rate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(samples.Length * 2);
        foreach (float v in samples) w.Write((short)Math.Clamp((int)MathF.Round(v * 32767), short.MinValue, short.MaxValue));
        w.Flush();
        return stream.ToArray();
    }
}
