using System.Numerics;
using MSUIClient;
using MSUIClient.Formats;
using MSUIClient.Net;
using MSUIClient.World.Units;

/// <summary>
/// Which animation a unit plays and when: weapon-keyed swings, parries and stances, one-shot routing,
/// locked clips, aura poses, flinches, idle variations, emote gates and what a death ends. The tables
/// are stated here on their own, so a change in the laws has to be made twice on purpose.
/// </summary>
internal static class UnitAnimationClinicalChecks
{
    public static void Run()
    {
        Weapons();
        Routing();
        PosesAndFlinches();
        EmotesAndChannels();
        HurtSounds();
        using var mpq = new MpqMount(Path.Combine(ClientConfig.FindRepoRoot(), "GameData", "Data"));
        Variations(mpq);
        EmoteTables(mpq);
        EffectOwnership(mpq);
        Wiring();
    }

    private static HeldItem Weapon(int subclass) => new(2, (byte)subclass, 1, 13, 1);
    private static readonly HeldItem Shield = new(4, 6, 1, 14, 1);

    private static void Weapons()
    {
        // subclass -> swing, off-hand swing, parry (-1 none), stance
        (int Sub, int Swing, int Off, int Parry, int Ready)[] table =
        [
            (0, 17, 87, 21, 26), (1, 18, 87, 22, 27), (2, 16, 87, -1, 25), (3, 16, 87, -1, 25),
            (4, 17, 87, 21, 26), (5, 18, 87, 22, 27), (6, 19, 87, 23, 28), (7, 17, 87, 21, 26),
            (8, 18, 87, 22, 27), (10, 19, 87, 23, 28), (11, 17, 87, 21, 26), (12, 18, 87, 22, 27),
            (13, 16, 87, 20, 26), (14, 17, 87, 21, 26), (15, 85, 88, 21, 26), (16, 16, 87, -1, 25),
            (17, 19, 87, 23, 28), (18, 16, 87, -1, 25), (19, 16, 87, -1, 25), (20, 19, 87, -1, 25),
        ];
        foreach (var row in table)
        {
            var held = new HeldWeapons(Weapon(row.Sub), Weapon(row.Sub), default);
            Check(WeaponAnimationLaw.Swing(held, false) == row.Swing &&
                  WeaponAnimationLaw.Swing(held, true) == row.Off &&
                  WeaponAnimationLaw.Defense(3, held) == row.Parry &&
                  WeaponAnimationLaw.Ready(held.LiveMain) == row.Ready,
                $"weapon subclass {row.Sub} selects the wrong swing, parry or stance");
        }
        var empty = default(HeldWeapons);
        Check(WeaponAnimationLaw.Swing(empty, false) == 16 && WeaponAnimationLaw.Swing(empty, true) == 117 &&
              WeaponAnimationLaw.Defense(3, empty) == -1 && WeaponAnimationLaw.Ready(default) == 25,
            "empty hands must swing 16/117, stand 25 and have no parry clip");
        var shielded = new HeldWeapons(Weapon(7), Shield, default);
        Check(WeaponAnimationLaw.Defense(5, shielded) == 24 && WeaponAnimationLaw.Defense(2, shielded) == 30 &&
              WeaponAnimationLaw.Defense(8, shielded) == 30 && WeaponAnimationLaw.Defense(1, shielded) == -1,
            "block, dodge or deflect clip drift");

        // Disarm: the main hand's weapon, the off hand's only when there is no other; never a shield.
        var both = new HeldWeapons(Weapon(18 - 11), Weapon(15), default, Disarmed: true);
        var offOnly = new HeldWeapons(default, Weapon(15), default, Disarmed: true);
        var disarmedShield = shielded with { Disarmed = true };
        Check(both.DisarmedSlot == 0 && WeaponAnimationLaw.Swing(both, false) == 16 &&
              WeaponAnimationLaw.Swing(both, true) == 88 && WeaponAnimationLaw.Ready(both.LiveMain) == 25 &&
              offOnly.DisarmedSlot == 1 && WeaponAnimationLaw.Swing(offOnly, true) == 117 &&
              disarmedShield.DisarmedSlot == 0 && !disarmedShield.LiveOff.Empty &&
              shielded.DisarmedSlot == -1,
            "a disarmed unit must fight with the hand that lost its weapon empty");

        Check(WeaponAnimationLaw.Special(57, empty) == 118 && WeaponAnimationLaw.Special(58, empty) == 118 &&
              WeaponAnimationLaw.Special(57, shielded) == 57 && WeaponAnimationLaw.Special(54, empty) == 54,
            "an unarmed special attack substitution drift");
        foreach (int id in new[] { 16, 17, 18, 19, 85, 87, 88, 117, 57, 58, 118 })
            Check(WeaponAnimationLaw.Fallbacks(id).Length > 0 &&
                  WeaponAnimationLaw.Fallbacks(id).All(f => f is >= 16 and <= 19 or 85 or 87 or 88 or 117 or 118),
                $"swing {id} must fall back to another swing");
        foreach (int id in new[] { 20, 21, 22, 23, 24, 30 })
            Check(WeaponAnimationLaw.Fallbacks(id).All(f => f is >= 20 and <= 24),
                $"defence {id} must never fall back to an attack, a wound or Stand");

        // A tool's outfit piece may name only its inventory type.
        var outfit = new CharacterEquipment();
        Check(CharacterRenderer.HeldWeaponsFrom(outfit, false) == empty, "a naked body holds nothing");
    }

    private static void Routing()
    {
        // The two id sets as 1.12 lists them, spelled out one by one.
        int[] upper = [2, 8, 9, 10, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32,
            33, 34, 35, 36, 46, 47, 48, 49, 51, 52, 53, 54, 55, 56, 57, 58, 59, 60, 61, 62, 63, 64, 65, 66, 67,
            68, 69, 70, 71, 72, 73, 74, 76, 77, 78, 80, 81, 82, 83, 84, 85, 86, 87, 88, 89, 90, 105, 106, 107,
            108, 109, 110, 111, 112, 113, 117, 118, 122, 123, 124, 125, 128, 129, 130, 133, 134, 136, 137, 138,
            185, 186, 195];
        int[] steed = [0, 1, 3, 4, 5, 6, 8, 9, 10, 11, 12, 13, 37, 38, 39, 40, 41, 42, 43, 44, 45, 92, 93, 94,
            95, 119, 120, 127, 131, 132, 135, 143, 187];
        int[] whole = [1, 6, 57, 58, 118, 131, 132];
        int[] combat = [10, 16, 17, 18, 19, 20, 21, 22, 23, 24, 30, 36, 57, 58, 59, 85, 86, 87, 88, 95, 117, 118];
        for (int id = 0; id <= 300; id++)
        {
            OneShotRoute still = Route(id), moving = Route(id, moving: true), seated = Route(id, seated: true),
                falling = Route(id, falling: true), riding = Route(id, mounted: true);
            bool masks = upper.Contains(id) && !whole.Contains(id);
            Check(still == (id == 61 ? OneShotRoute.UpperBody : OneShotRoute.FullBody),
                $"animation {id} on a body at rest");
            Check(moving == (masks ? OneShotRoute.UpperBody : OneShotRoute.FullBody) && seated == moving &&
                  Route(id, turning: true) == moving && Route(id, swimming: true) == moving,
                $"animation {id} on a body whose legs are busy");
            Check(falling == (masks && (combat.Contains(id) || id == 61)
                    ? OneShotRoute.UpperBody : OneShotRoute.FullBody), $"animation {id} in the air");
            Check(riding == (upper.Contains(id) ? OneShotRoute.UpperBody
                    : steed.Contains(id) ? OneShotRoute.Mount : OneShotRoute.Refused),
                $"animation {id} on a rider");
            Check(ActionAnimationLaw.Locks(id) == id is 121 or 192 or 200, $"animation {id} lock");
        }
    }

    private static OneShotRoute Route(int id, bool moving = false, bool turning = false, bool swimming = false,
        bool seated = false, bool mounted = false, bool falling = false) =>
        ActionAnimationLaw.Route(id, moving, turning, swimming, seated, mounted, falling);

    private static void PosesAndFlinches()
    {
        Check(ActionAnimationLaw.StatePoseHolds(14, 0, false) && !ActionAnimationLaw.StatePoseHolds(0, 0, false) &&
              !ActionAnimationLaw.StatePoseHolds(14, 0, true) &&
              !ActionAnimationLaw.StatePoseHolds(14, (uint)MovementFlags.Forward, false) &&
              !ActionAnimationLaw.StatePoseHolds(14, (uint)MovementFlags.Swimming, false) &&
              ActionAnimationLaw.StatePoseHolds(14, (uint)MovementFlags.TurnLeft, false),
            "a stun pose holds until the body travels");
        Check(ActionAnimationLaw.IsStatePose(14) && ActionAnimationLaw.IsStatePose(71) &&
              !ActionAnimationLaw.IsStatePose(9) && !ActionAnimationLaw.IsStatePose(0),
            "a state kit's wound clip is not a pose");

        var unit = new List<(uint, int)>();
        ActionAnimationLaw.FollowStatePoses(unit, [(1, 71)]);
        ActionAnimationLaw.FollowStatePoses(unit, [(1, 71), (2, 14)]);
        Check(unit.Count == 2 && unit[0] == (2u, 14), "the newest aura's pose must show");
        ActionAnimationLaw.FollowStatePoses(unit, [(1, 71)]);
        Check(unit.Count == 1 && unit[0] == (1u, 71), "the older pose must return when the newer aura ends");
        ActionAnimationLaw.FollowStatePoses(unit, []);
        Check(unit.Count == 0, "a pose must end with its aura");

        Check(ActionAnimationLaw.WoundAnimation(true, false) == 10 &&
              ActionAnimationLaw.WoundAnimation(false, true) == 9 &&
              ActionAnimationLaw.WoundAnimation(false, false) == 8, "wound clip by severity and engagement");
        Check(!ActionAnimationLaw.WoundMasked(26, 9, false, false) &&
              ActionAnimationLaw.WoundMasked(17, 9, false, false) &&
              !ActionAnimationLaw.WoundMasked(0, 8, false, false) &&
              ActionAnimationLaw.WoundMasked(5, 8, true, false) &&
              ActionAnimationLaw.WoundMasked(91, 8, false, true),
            "a flinch must leave the legs of a swinging, moving or riding body alone");
        Check(MathF.Abs(ActionAnimationLaw.WoundWeight(0, 1) - .75f) < 1e-5f &&
              MathF.Abs(ActionAnimationLaw.WoundWeight(.5f, 1) - .375f) < 1e-5f &&
              ActionAnimationLaw.WoundWeight(1, 1) == 0 && ActionAnimationLaw.WoundWeight(0, 0) == 0,
            "the flinch fades from 75 % to nothing over its own clip");

        Check(ActionAnimationLaw.IsHarmful(0x80, [1]) && !ActionAnimationLaw.IsHarmful(0x100, [6]) &&
              ActionAnimationLaw.IsHarmful(0, [6]) && ActionAnimationLaw.IsHarmful(0, [22, 15]) &&
              !ActionAnimationLaw.IsHarmful(0, [1, 21]) && !ActionAnimationLaw.IsHarmful(0, []),
            "only a spell that targets enemies makes its victim flinch");
    }

    private static void EmotesAndChannels()
    {
        Check(ActionAnimationLaw.EmotePlays(67, false, false, false, false) &&
              !ActionAnimationLaw.EmotePlays(67, false, false, false, inCombat: true) &&
              ActionAnimationLaw.EmotePlays(192, false, false, false, inCombat: true) &&
              ActionAnimationLaw.EmotePlays(200, false, false, false, inCombat: true) &&
              !ActionAnimationLaw.EmotePlays(192, false, false, casting: true, inCombat: true) &&
              !ActionAnimationLaw.EmotePlays(67, true, false, false, false) &&
              !ActionAnimationLaw.EmotePlays(67, false, true, false, false),
            "only a dragon's take-off and landing play in combat");
        Check(ActionAnimationLaw.StateEmotePlays(0x2000, false, false) &&
              !ActionAnimationLaw.StateEmotePlays(0x2000, false, openInteraction: true) &&
              ActionAnimationLaw.StateEmotePlays(0, false, openInteraction: true) &&
              !ActionAnimationLaw.StateEmotePlays(0, engaged: true, false),
            "a work loop stops for a fight and, when flagged, for a customer");
        Check(ActionAnimationLaw.ChannelOwnsHold(7620, 7620) && !ActionAnimationLaw.ChannelOwnsHold(0, 7620) &&
              !ActionAnimationLaw.ChannelOwnsHold(7620, 0) &&
              ActionAnimationLaw.LaunchKeepsChannel(5143, 5143, 7268) &&
              !ActionAnimationLaw.LaunchKeepsChannel(5143, 5143, 5143) &&
              !ActionAnimationLaw.LaunchKeepsChannel(0, 0, 133),
            "a running channel owns its caster's pose");
    }

    private static void HurtSounds()
    {
        CreatureVoice voice = default;
        voice = voice with { InjurySound = 1, InjuryCriticalSound = 2, InjuryCrushingSound = 3 };
        Check(MeleeSoundLaw.InjuryKit(voice, 0) == 1 && MeleeSoundLaw.InjuryKit(voice, 0x80) == 2 &&
              MeleeSoundLaw.InjuryKit(voice, 0x8000) == 3 &&
              MeleeSoundLaw.InjuryKit(voice with { InjuryCrushingSound = 0 }, 0x8000) == 0 &&
              MeleeSoundLaw.InjuryKit(voice with { InjuryCriticalSound = 0 }, 0x80) == 0,
            "an empty hurt-sound column must stay silent");
        int creature = 0, player = 0;
        for (uint i = 0; i < 101; i++)
        {
            uint roll = (uint)(((ulong)i << 32) / 101 + 1);   // the middle of value i of 0..100
            if (MeleeSoundLaw.InjurySounds(0, false, roll)) creature++;
            if (MeleeSoundLaw.InjurySounds(0, true, roll)) player++;
            Check(MeleeSoundLaw.InjurySounds(0x80, true, roll) && MeleeSoundLaw.InjurySounds(0x8000, false, roll),
                "a critical or crushing blow always hurts aloud");
        }
        Check(creature == 61 && player == 31, $"ordinary hurt-sound chance drift: {creature}/101, {player}/101");
    }

    private static M2Model Model(MpqMount mpq, string path) =>
        M2Reader.Parse(mpq.ReadFile(path) ?? throw new InvalidDataException("missing " + path)) ??
        throw new InvalidDataException("unreadable " + path);

    private static void Variations(MpqMount mpq)
    {
        M2Model human = Model(mpq, @"Character\Human\Male\HumanMale.m2");
        int head = human.TryFindSequenceIndexByAnimationId(0);
        var shares = new Dictionary<int, int>();
        for (uint roll = 0; roll <= SequenceVariationLaw.RollMask; roll++)
        {
            int at = SequenceVariationLaw.Pick(human.Sequences, head, roll);
            shares[at] = shares.GetValueOrDefault(at) + 1;
        }
        Check(shares.Count > 1 && shares.Keys.All(at => human.Sequences[at].AnimationId == 0),
            "a human's Stand must have variations to roll");
        // The authored shares stop a roll or two short of the range; those few give the head.
        int unclaimed = SequenceVariationLaw.RollMask + 1 - shares.Keys.Sum(at => human.Sequences[at].Frequency);
        Check(unclaimed is >= 0 and <= 4, $"Stand's shares leave {unclaimed} rolls unclaimed");
        foreach ((int at, int count) in shares)
            Check(count == human.Sequences[at].Frequency + (at == head ? unclaimed : 0),
                $"Stand sequence {at} came up {count} times, authored {human.Sequences[at].Frequency}");

        M2Animator animator = M2Animator.Build(human, [0, 5, 16])!;
        M2Animator.Clip stand = animator.FindOrBake(0)!;
        var first = Watch(animator, stand, 1001, relaxed: true);
        var second = Watch(animator, stand, 1002, relaxed: true);
        Check(first.Changes > 0 && second.Changes > 0 && !first.At.SequenceEqual(second.At),
            "two idle guards must fidget, and not in step");
        Check(Watch(animator, stand, 1001, relaxed: false).Changes == 0, "a fighting body must not fidget");
        Check(SequenceVariationLaw.Relaxed(0, false, false) && !SequenceVariationLaw.Relaxed(0, true, false) &&
              !SequenceVariationLaw.Relaxed(0, false, true) && !SequenceVariationLaw.Relaxed(5, false, false) &&
              !SequenceVariationLaw.Relaxed(26, false, false), "who may fidget");

        // Fallbacks against real beasts: every one of them can answer a weapon swing with something.
        foreach (string path in new[] { @"Creature\Wolf\Wolf.m2", @"Creature\Kobold\Kobold.m2",
                     @"Creature\Murloc\Murloc.m2", @"Creature\Dragon\Dragon.m2" })
        {
            M2Model model = Model(mpq, path);
            foreach (int id in new[] { 16, 17, 18, 19, 85, 87, 88, 117, 57, 58, 118 })
                Check(new[] { id }.Concat(WeaponAnimationLaw.Fallbacks(id))
                        .Any(f => model.TryFindSequenceIndexByAnimationId(f) >= 0),
                    $"{path} answers swing {id} with nothing");
        }

        int death = human.TryFindSequenceIndexByAnimationId(1);
        M2Animator.Clip fall = M2Animator.Build(human, [1])!.FindOrBake(1)!;
        float lands = CreatureRenderer.DeathLandingSeconds(human, fall);
        Check(death >= 0 && lands > .3f && lands < fall.DurationSeconds,
            $"the body must land inside the death clip, not at {lands:F2} of {fall.DurationSeconds:F2} s");
    }

    private static (int Changes, List<int> At) Watch(M2Animator animator, M2Animator.Clip head, ulong seed,
        bool relaxed)
    {
        var cursor = new VariationCursor(seed);
        var at = new List<int>();
        M2Animator.Clip? shown = head;
        float time = 0f;
        for (int frame = 0; frame < 20 * 180; frame++, time += .05f)
        {
            M2Animator.Clip? next = cursor.Advance(animator, head, time, relaxed, out bool restarted);
            if (restarted) time = 0f;
            if (!ReferenceEquals(next, shown)) at.Add(frame);
            shown = next;
        }
        return (at.Count, at);
    }

    private static void EmoteTables(MpqMount mpq)
    {
        EmoteCatalog emotes = EmoteCatalog.Load(mpq) ?? throw new InvalidDataException("Emotes.dbc missing");
        // /dance 34, /kneel 59, /lay 61, /sit 86, /sleep 87, /stand 141 were the hand-made list; /beg 8,
        // /bow 17 and /shy 84 are marked in the data as well. /wave 101 and /cheer 21 play on the run.
        foreach (uint text in new uint[] { 34, 59, 61, 86, 87, 141, 8, 17, 84 })
            Check(emotes.TryGetTextEmote(text, out EmoteInfo still) &&
                  (still.Flags & ActionAnimationLaw.EmoteNeedsStandingStill) != 0,
                $"text emote {text} must be refused while moving");
        foreach (uint text in new uint[] { 101, 21 })
            Check(emotes.TryGetTextEmote(text, out EmoteInfo free) &&
                  (free.Flags & ActionAnimationLaw.EmoteNeedsStandingStill) == 0,
                $"text emote {text} plays while moving");
        Check(emotes.TryGet(254, out EmoteInfo liftOff) && liftOff.AnimationId == ActionAnimationLaw.LiftOff &&
              emotes.TryGet(293, out EmoteInfo land) && land.AnimationId == ActionAnimationLaw.Land,
            "the dragon take-off and landing emotes moved");
    }

    private static void EffectOwnership(MpqMount mpq)
    {
        const string path = @"Spells\BattleShout_Cast_Base.m2";
        var kit = new SpellVisualKitInfo(null, null, [new SpellVisualKitEffect(0x13, path)], []);
        var source = new SpellEffectSource(mpq);
        Check(source.SpawnKit(1, 133, kit, StageLife.SelfTerminating, 0, "IMPACT") == 1, "impact fixture");
        source.SpawnKit(1, 133, kit, StageLife.SelfTerminating, .05, "IMPACT");
        source.SpawnKit(1, 145, kit, StageLife.SelfTerminating, .1, "IMPACT");
        Check(source.ActiveCount == 1, $"three hits on one body left {source.ActiveCount} equal bursts burning");
        source.SpawnKit(2, 133, kit, StageLife.SelfTerminating, .1, "IMPACT");
        Check(source.ActiveCount == 2, "another body's burst was taken away");

        source.SpawnKit(1, 200, kit, StageLife.Persistent, .2, "PRECAST_HOLD");
        source.SpawnKit(1, 300, kit, StageLife.AuraState, .2, "AURA_STATE");
        Check(source.ActiveCount == 4, "a held effect was replaced by a burst");
        source.ReleaseUnit(1);
        Check(source.ActiveCount == 2, "a death must end held and aura effects and leave bursts to finish");
    }

    private static void Wiring()
    {
        string root = ClientConfig.FindRepoRoot();
        string Read(params string[] parts) => SourceText.Read(Path.Combine([root, "MSUIClient", .. parts]));
        string creature = Read("World", "Units", "CreatureRenderer.cs");
        string actions = Read("World", "Units", "CreatureRenderer.Actions.cs");
        string character = Read("World", "Units", "CharacterRenderer.cs");
        string sounds = Read("GameLoop", "Combat", "GameLoop.MeleeSounds.cs");
        string casting = Read("GameLoop", "Combat", "GameLoop.Casting.cs");
        string program = Read("Program.cs");

        Check(actions.Contains("VisibleItem(unit, 15), VisibleItem(unit, 16), VisibleItem(unit, 17)", StringComparison.Ordinal) &&
              actions.Contains("VirtualItem(unit, 0), VirtualItem(unit, 1), VirtualItem(unit, 2)", StringComparison.Ordinal),
            "players hold their visible equipment and NPCs their virtual items");
        Check(creature.Contains("WeaponAnimationLaw.Swing(HeldWeaponsOf(", StringComparison.Ordinal) &&
              creature.Contains("WeaponAnimationLaw.Ready(HeldWeaponsOf(", StringComparison.Ordinal) &&
              creature.Contains("ActionAnimationLaw.Route(", StringComparison.Ordinal) &&
              creature.Contains("ActionAnimationLaw.StatePoseHolds(", StringComparison.Ordinal) &&
              creature.Contains("ActionAnimationLaw.StateEmotePlays(", StringComparison.Ordinal) &&
              creature.Contains("reactionOverlay: flinchClip", StringComparison.Ordinal) &&
              creature.Contains("WithoutHeldSlot(disarmedSlot)", StringComparison.Ordinal),
            "the streamed-unit renderer does not ask the animation laws");
        Check(character.Contains("WeaponAnimationLaw.Swing(HeldWeaponsNow", StringComparison.Ordinal) &&
              character.Contains("WeaponAnimationLaw.Ready(HeldWeaponsNow", StringComparison.Ordinal) &&
              character.Contains("ActionAnimationLaw.Route(", StringComparison.Ordinal) &&
              character.Contains("StatePoseClip(state) is { } statePose", StringComparison.Ordinal) &&
              character.Contains("WithoutHeldSlot(disarmedSlot)", StringComparison.Ordinal),
            "the own-body renderer does not ask the same laws");
        Check(sounds.Contains("_creatures.HeldWeaponsOf(unit).Hand(offHand)", StringComparison.Ordinal) &&
              sounds.Contains("MeleeSoundLaw.InjurySounds(", StringComparison.Ordinal),
            "combat sounds must come from the same hand as the swing, and hurt sounds from the roll");
        Check(casting.Contains("LaunchDuringObservedChannel(packet.Caster, packet.SpellId)", StringComparison.Ordinal) &&
              casting.Contains("else if (ObservedChannelOwnsHold(caster)) return;", StringComparison.Ordinal) &&
              casting.Contains("IsHarmfulSpell(spellId)", StringComparison.Ordinal) &&
              casting.Contains("ReleaseVisualsOfTheDead();", StringComparison.Ordinal) &&
              casting.Contains("CorpseHasLanded(guid)", StringComparison.Ordinal),
            "channel, flinch or death wiring is missing from the cast visuals");
        int edge = program.IndexOf("bool standTriggerNow", StringComparison.Ordinal);
        string standUp = program.Substring(edge, 700);
        Check(standUp.Contains("_entities.TryGet(ControlledGuid", StringComparison.Ordinal) &&
              standUp.Contains("TrySetLocalStandState((byte)UnitStandState.Stand)", StringComparison.Ordinal) &&
              !standUp.Contains("TryGet(LocalPlayerGuid", StringComparison.Ordinal),
            "moving must stand up the body being driven, not the session's own");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
