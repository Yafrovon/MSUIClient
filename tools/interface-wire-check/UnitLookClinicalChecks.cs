using System.Numerics;
using MSUIClient;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;
using MSUIClient.Player;
using MSUIClient.World.Units;

/// <summary>
/// How a unit looks while it swims, bleeds, shoots, sends a spell back or stands forgotten at the
/// keyboard, and the stable's pet. Real models and tables wherever the game decides.
/// </summary>
internal static class UnitLookClinicalChecks
{
    public static void Run()
    {
        SwimLean();
        BloodRules();
        RangedSteps();
        Reflection();
        Idle();
        Stable();
        using var mpq = new MpqMount(Path.Combine(ClientConfig.FindRepoRoot(), "GameData", "Data"));
        BloodTables(mpq);
        RangedModels(mpq);
        ReturnFlight(mpq);
        PetFamilies(mpq);
        Wiring();
    }

    private static bool Near(float a, float b, float within = .001f) => MathF.Abs(a - b) <= within;

    private static void SwimLean()
    {
        // Model space looks along +X with Y up; a nose lifted by the pitch sits higher.
        Vector3 nose = new(1f, 0f, 0f);
        float Rise(bool swimming, bool stroking, float pitch) =>
            Vector3.Transform(nose, SwimAimLaw.BodyLean(SwimAimLaw.BodyTilt(swimming, stroking, pitch))).Y;
        Check(Near(Rise(true, true, .5f), MathF.Sin(.5f)) && Near(Rise(true, true, -.5f), -MathF.Sin(.5f)),
            "a swimmer must lean along its stroke, nose up when it climbs");
        Check(Rise(true, false, .5f) == 0f && Rise(false, true, .5f) == 0f && Rise(true, true, float.NaN) == 0f,
            "treading water, walking and a broken pitch must stay level");
        Check(SwimAimLaw.BodyTilt(true, true, 3f) <= MathF.PI / 2f, "a lean past upright must be limited");
    }

    private static CombatMeleeSwing Swing(uint hit, uint damage, uint state) => new(1, 2, hit, damage, state, 0, 0, 0);

    private static void BloodRules()
    {
        Check(BloodSpurtLaw.Bleeds(Swing(0x2, 10, 1)) && BloodSpurtLaw.Bleeds(Swing(0x2, 10, 4)) &&
              !BloodSpurtLaw.Bleeds(Swing(0x2, 0, 1)) && !BloodSpurtLaw.Bleeds(Swing(0x0, 10, 1)),
            "blood needs a blow that connected and did damage");
        foreach (uint state in new uint[] { 0, 2, 3, 5, 6, 7, 8 })
            Check(!BloodSpurtLaw.Bleeds(Swing(0x2, 10, state)), $"victim state {state} must not bleed");
        Check(BloodSpurtLaw.Large(Swing(0x2002, 10, 1)) && !BloodSpurtLaw.Large(Swing(0x82, 10, 1)),
            "a crushing blow throws the large spurt, a critical hit does not");
        Vector3 victim = new(10f, 10f, 0f);
        Check(BloodSpurtLaw.FromFront(victim, 0f, new Vector3(12f, 10f, 0f)) &&
              !BloodSpurtLaw.FromFront(victim, 0f, new Vector3(8f, 10f, 0f)) &&
              BloodSpurtLaw.FromFront(victim, MathF.PI, new Vector3(8f, 10f, 0f)) &&
              BloodSpurtLaw.FromFront(victim, 0f, null) &&
              BloodSpurtLaw.Attachment(true) == 15 && BloodSpurtLaw.Attachment(false) == 16,
            "blood must leave the side of the body the blow came from");
        Check(BloodSpurtLaw.Allowed(false, BloodSpurtLaw.MaximumLive - 1, 20f) &&
              !BloodSpurtLaw.Allowed(false, BloodSpurtLaw.MaximumLive, 20f) &&
              BloodSpurtLaw.Allowed(true, BloodSpurtLaw.MaximumLive, 20f) &&
              !BloodSpurtLaw.Allowed(true, 0, BloodSpurtLaw.MaximumDistance + 1f),
            "a raid fight must stay under the spurt limit, the player's own fight excepted");
        Check(new GameSettings.ControlSettings().ViolenceLevel == 2 && BloodSpurtLaw.Violence(7) == 2 &&
              BloodSpurtLaw.Violence(0) == 0, "the violence setting must default to the creature's own blood");
    }

    private static void BloodTables(MpqMount mpq)
    {
        UnitBloodCatalog blood = UnitBloodCatalog.Load(mpq) ?? throw new InvalidDataException("UnitBlood tables");
        Check(blood.Effect(1, 2, true, false) == 109 && blood.Effect(1, 2, true, true) == 164 &&
              blood.Effect(1, 2, false, false) == 534 && blood.Effect(1, 2, false, true) == 55 &&
              blood.Effect(1, 1, true, false) == 183 && blood.Effect(1, 0, true, false) == 0,
            "red blood's four spurts, its green stand-in or its absence drifted");
        Check(blood.LevelRow(3, 1) == 3 && blood.LevelRow(0, 2) == 2 &&
              blood.LevelRow(0, uint.MaxValue) == 1 && blood.LevelRow(99, 99) == 1,
            "a display's own blood, then its model's, then ordinary blood");
        var displays = CreatureDisplayInfoTable.Parse(mpq.ReadFile(CreatureDisplayInfoTable.MpqPath)!)!;
        var models = CreatureModelDataTable.Parse(mpq.ReadFile(CreatureModelDataTable.MpqPath)!)!;
        string? Of(string model) => displays.All.Where(d => models.Find(d.ModelId)?.ModelPath
                .Contains(model, StringComparison.OrdinalIgnoreCase) == true).OrderBy(d => d.Id)
            .Select(d => blood.Path((int)d.Id, 2, true, false)).FirstOrDefault();
        Check(Of(@"\Wolf.") is { } red && red.EndsWith("BloodSpurt.m2", StringComparison.OrdinalIgnoreCase) &&
              Of("Ghoul") is { } green && green.EndsWith("BloodSpurtGreen.m2", StringComparison.OrdinalIgnoreCase) &&
              Of("GolemStone") is { } black && black.EndsWith("BloodSpurtBlack.m2", StringComparison.OrdinalIgnoreCase) &&
              Of("QuillBoar") == red, "a wolf bleeds red, a ghoul green, a golem black, an unassigned body red");
        SpellEffectSource source = new(mpq);
        string wolf = Of(@"\Wolf.") ?? "";
        source.SpawnKit(5, 1, new SpellVisualKitInfo(null, null, [new SpellVisualKitEffect(15, wolf)], []),
            StageLife.SelfTerminating, 1d, BloodSpurtLaw.Stage);
        source.SpawnKit(5, 1, new SpellVisualKitInfo(null, null, [new SpellVisualKitEffect(15, wolf)], []),
            StageLife.SelfTerminating, 1.05d, BloodSpurtLaw.Stage);
        Check(source.LiveCount(BloodSpurtLaw.Stage) == 1, "two quick hits on one body must share one visible spurt");
    }

    private static void RangedSteps()
    {
        var state = new RangedPropLaw.State();
        void Body(int animation, float at, float duration = 1f, float? marker = null) =>
            RangedPropLaw.Step(state, animation, at, duration, marker, .1f);
        Body(105, .2f, 1f, .4f);
        Check(!state.Pose.Moves, "the string must wait for the hand");
        Body(105, .7f, 1f, .4f);
        Check(state.Pose.AnimationId == 160 && Near(state.Pose.Share, .5f), "the draw must run with the load clip");
        Body(105, 1f, 1f, .4f);
        Body(109, .1f);
        Check(state.Pose.AnimationId == 160 && Near(state.Pose.Share, 1f), "the ready pose must hold the drawn string");
        Body(46, .01f, 1f, .033f);
        Check(state.Pose.AnimationId == 160, "the string must hold until the shot leaves");
        Body(46, .05f, 1f, .033f);
        Check(!state.Pose.Moves, "a loosed bow must spring back");
        Body(105, 1f, 1f, .4f);
        Body(5, .1f);
        Check(!state.Pose.Moves, "a shot called off must let the string back");

        Body(49, .02f, 1f, 0f);
        Check(state.Pose.AnimationId == 161 && Near(state.Pose.Seconds, .02f), "a gun must fire at its key");
        Body(49, .12f, 1f, 0f);
        Check(state.Pose.AnimationId == 161 && Near(state.Pose.Seconds, .12f), "one shot must not fire twice");
        Body(5, .1f);
        Check(state.Pose.AnimationId == 161, "the smoke must outlast the shot");
        for (int i = 0; i < 25; i++) Body(5, .1f);
        Check(!state.Pose.Moves, "a spent gun must come to rest");
        Body(49, .02f, 1f, 0f);
        Body(49, .6f, 1f, 0f);
        Body(49, .02f, 1f, 0f);
        Check(Near(state.Pose.Seconds, .02f), "the next shot must flash again");
        foreach (int other in new[] { 0, 16, 17, 18, 87, 107, 111, 112 })
            Check(!RangedPropLaw.DrivesProp(other), $"clip {other} must not move a held weapon");
        var poses = new RangedPropPoses();
        var none = new M2Model();
        poses.Observe(3, none, new M2Animator.Clip { AnimationId = 105, DurationSeconds = 1f }, .9f, inHand: false, .1f);
        Check(!poses.Of(3).Moves, "a weapon on the back must not move");
    }

    private static M2Model Model(MpqMount mpq, string path) =>
        M2Reader.Parse(mpq.ReadFile(path) ?? throw new InvalidDataException(path)) ?? throw new InvalidDataException(path);

    private static void RangedModels(MpqMount mpq)
    {
        const string weapons = @"Item\ObjectComponents\Weapon\";
        M2Model human = Model(mpq, @"Character\Human\Male\HumanMale.m2");
        float? Key(int animation) => RangedPropLaw.MarkerSeconds(human,
            human.TryFindSequenceIndexByAnimationId((ushort)animation), RangedPropLaw.Marker(animation));
        Check(Near(Key(105) ?? -1f, .434f) && Near(Key(106) ?? -1f, .433f) && Near(Key(46) ?? -1f, .033f) &&
              Near(Key(49) ?? -1f, 0f), "the body clips' draw and release keys drifted");

        var skin = new Matrix4x4[M2Animator.MaxBones];
        float Bend(M2Model item, RangedPropPose pose)
        {
            int bones = RangedPropRig.Palette(item, pose, skin);
            if (bones == 0) return 0f;
            float worst = 0f;
            foreach (M2Vertex v in item.Vertices)
            {
                Vector3 rest = new(v.PosX, v.PosY, v.PosZ);
                Vector3 posed = Vector3.Transform(rest, skin[v.BoneIndex0]) * (v.BoneWeight0 / 255f) +
                    Vector3.Transform(rest, skin[v.BoneIndex1]) * (v.BoneWeight1 / 255f) +
                    Vector3.Transform(rest, skin[v.BoneIndex2]) * (v.BoneWeight2 / 255f) +
                    Vector3.Transform(rest, skin[v.BoneIndex3]) * (v.BoneWeight3 / 255f);
                worst = MathF.Max(worst, (posed - rest).Length());
            }
            return worst;
        }
        RangedPropPose half = new(160, 0f, .5f), full = new(160, 0f, 1f), blast = new(161, .1f, 0f);
        foreach (string name in new[] { "Bow_1H_Standard_A_01", "Bow_2H_Crossbow_A_01" })
        {
            M2Model bow = Model(mpq, weapons + name + ".m2");
            Check(Bend(bow, default) == 0f && Bend(bow, half) > .05f && Bend(bow, full) > Bend(bow, half),
                $"{name} must bend further the further it is drawn");
        }
        foreach (string name in new[] { "Sword_1H_Short_A_01", "Firearm_2H_Rifle_A_01" })
            Check(RangedPropRig.Palette(Model(mpq, weapons + name + ".m2"), full, skin) == 0,
                $"{name} has no draw and must stay as it is");
        Check(RangedPropRig.Palette(Model(mpq, weapons + "Sword_1H_Short_A_01.m2"), blast, skin) == 0,
            "a sword must not take a gun's release");

        // The flash: the gun's emitters are shut at rest and open just after the shot, through the
        // same effect source the game draws from.
        string gunPath = weapons + "Firearm_2H_Rifle_A_01.m2";
        M2Model gun = Model(mpq, gunPath);
        var effects = new SpellEffectSource(mpq);
        bool Flashes(RangedPropPose pose)
        {
            bool moving = RangedPropRig.TrySample(gun, pose, out M2Animator.Clip clip, out float seconds);
            effects.SyncItemGlows([new ItemGlowPlacement("gun", gunPath, Matrix4x4.Identity, RenderMesh: false,
                moving ? clip.SequenceIndex : -1, seconds)], 100d);
            return effects.EmitterInstances(100d, static _ => SpellUnitPose.Missing)
                .Any(e => e.Emitter.SampleEnabledBySequence(e.AnimationTime, e.SequenceIndex));
        }
        Check(!Flashes(default) && Flashes(blast) && !Flashes(new(161, 1.5f, 0f)),
            "a gun must flash at the shot and only then");
    }

    private static void Reflection()
    {
        Check(SpellReflectLaw.TurnsBack(true, 11) && !SpellReflectLaw.TurnsBack(false, 11) &&
              !SpellReflectLaw.TurnsBack(true, 2), "only a reflected spell turns back");
        Check(SpellReflectLaw.HitsCaster(0) && !SpellReflectLaw.HitsCaster(2) && !SpellReflectLaw.HitsCaster(null) &&
              SpellReflectLaw.CasterReaction(0) == 0 && SpellReflectLaw.CasterReaction(1) == 0 &&
              SpellReflectLaw.CasterReaction(5) == 5 && SpellReflectLaw.CasterReaction(2) == 2,
            "a returning spell must end with the outcome the server sent");
    }

    private static void ReturnFlight(MpqMount mpq)
    {
        var source = new SpellEffectSource(mpq);
        SpellUnitPose Pose(ulong guid)
        {
            Vector3 at = guid == 1 ? Vector3.Zero : new Vector3(20f, 0f, 0f);
            return new SpellUnitPose(true, at, 0f, Matrix4x4.CreateTranslation(at), null, null);
        }
        ulong hit = 0;
        int launched = 0, ended = 0;
        source.SpawnReturningMissile(2, 1, 133, null, SpellVisualCatalog.NoMissileAttachment, 10f, 0d, Pose,
            (unit, _, _, _) => hit = unit, null, () => launched++, () => ended++, 1f);
        for (double now = 0; now < 1.9; now += .1) source.Tick(now, Pose);
        Check(launched == 1 && hit == 0 && source.ActiveCount == 1, "a reflected missile must take its time back");
        for (double now = 1.9; now < 2.3; now += .1) source.Tick(now, Pose);
        Check(hit == 1 && ended == 1 && source.ActiveCount == 0, "a reflected missile must arrive at its caster once");
    }

    private static void Idle()
    {
        var play = new IdleAfkLaw.Session(true, true, true, false, false, false, false, false);
        var standing = new IdleAfkLaw.Body(true, false, false, false, false, false, false);
        const long late = 1_000 + IdleAfkLaw.IdleMs + 1;
        (bool MarkAfk, bool Sit) After(IdleAfkLaw.Session session, IdleAfkLaw.Body body, long now)
        {
            var law = new IdleAfkLaw();
            law.Step(session, body, 1_000, 1_000);
            return law.Step(session, body, 1_000, now);
        }
        Check(After(play, standing, 1_000 + IdleAfkLaw.IdleMs) == (false, false) &&
              After(play, standing, late) == (true, true), "five minutes without input must mark AFK and sit down");
        foreach (var (session, why) in new[]
                 {
                     (play with { Enabled = false }, "the switch is off"), (play with { InWorld = false }, "not in the world"),
                     (play with { OwnBody = false }, "a bot is driven"), (play with { CommandView = true }, "Command View is open"),
                     (play with { LeadsBots = true }, "bots are led"), (play with { Raid = true }, "in a raid"),
                     (play with { Creator = true }, "in Creator Mode"), (play with { Scripted = true }, "the run is scripted"),
                 })
            Check(After(session, standing, late * 10) == (false, false), $"never idle while {why}");
        Check(After(play, standing with { InCombat = true }, late) == (true, false) &&
              After(play, standing with { Mounted = true }, late) == (true, false) &&
              After(play, standing with { SelfMoving = true }, late) == (true, false) &&
              After(play, standing with { Standing = false }, late) == (true, false) &&
              After(play, standing with { OnTaxi = true }, late) == (false, false) &&
              After(play, standing with { Dead = true }, late) == (false, false) &&
              After(play, standing with { Afk = true }, late) == (false, true),
            "sitting and the AFK mark have their own conditions");

        var once = new IdleAfkLaw();
        once.Step(play, standing, 1_000, 1_000);
        Check(once.Step(play, standing, 1_000, late).MarkAfk && !once.Step(play, standing, 1_000, late + 50).MarkAfk &&
              !once.Step(play, standing, 1_000, late * 5).MarkAfk, "a second AFK message would switch it off again");
        Check(!once.Step(play, standing, late, late + 10).MarkAfk &&
              once.Step(play, standing, late, late + IdleAfkLaw.IdleMs + 1).MarkAfk, "input must start the wait again");

        // Hours of commanding bots do not count as time away.
        var commander = new IdleAfkLaw();
        commander.Step(play with { CommandView = true }, standing, 1_000, late * 9);
        Check(commander.Step(play, standing, 1_000, late * 9 + 5) == (false, false),
            "leaving the Command View must not mark AFK at once");
        Check(IdleAfkLaw.IsHarnessVariable("MSUI_STUDIO_PROBE") && !IdleAfkLaw.IsHarnessVariable("PATH") &&
              new GameSettings.ControlSettings().IdleAfk, "harness runs are known by their variables, and the option is on");
    }

    private static void Stable()
    {
        StabledPet wolf = new(11, 299, 12, "Fang", 4, 1), boar = new(12, 113, 9, "Tusk", 9, 2);
        var both = new StableList(7, 2, [boar, wolf]);
        Check(StablePetUiLaw.Shown(both, 0) == 11 && StablePetUiLaw.Shown(both, 12) == 12 &&
              StablePetUiLaw.Shown(both, 99) == 11 && StablePetUiLaw.Shown(both with { Pets = [boar] }, 0) == 12 &&
              StablePetUiLaw.Shown(both with { Pets = [] }, 12) == 0, "the stable must open on the pet at your side");
        Check(StablePetUiLaw.DisplayId(wolf, 11, 500, 600) == 500 && StablePetUiLaw.DisplayId(wolf, 0, 0, 600) == 600 &&
              StablePetUiLaw.DisplayId(boar, 11, 500, 700) == 700, "a stabled pet must not wear the active pet's body");
        Check(StablePetUiLaw.InfoLine(wolf, "Level %d", "Wolf") == "Fang Level 12 Wolf" &&
              StablePetUiLaw.InfoLine(wolf, "Level %d", null) == "Fang Level 12" &&
              StablePetUiLaw.Loyalty(wolf) == "Dependable" && StablePetUiLaw.Loyalty(boar) == "",
            "the line under the picture drifted");
        var w = new PacketWriter(64);
        w.WriteU32(299);
        w.WriteCString("Young Wolf");
        for (int i = 0; i < 4; i++) w.WriteCString("");
        foreach (uint value in new uint[] { 1, 1, 1, 0, 0, 5938, 903 }) w.WriteU32(value);
        w.WriteU8(0); w.WriteU8(0);
        Check(CreatureQueryPacket.Parse(w.ToArray()).Info?.DisplayId == 903,
            "a creature query must keep the body its kind wears");
    }

    private static void PetFamilies(MpqMount mpq)
    {
        CreatureFamilyCatalog families = CreatureFamilyCatalog.Load(mpq) ?? throw new InvalidDataException("CreatureFamily");
        Check(families.TryGet(1, out CreatureFamilyInfo wolf) && mpq.ReadFile(wolf.Icon + ".blp") is not null &&
              families.Diet(1).Length > 0 && mpq.ReadFile(StablePetUiLaw.FamilyIconFallback + ".blp") is not null,
            "a wolf must have its family icon and its diet");
    }

    private static string Client(string path) => Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient", path);

    private static void Wiring()
    {
        string units = SourceText.Read(Client("World/Units/CreatureRenderer.cs")), own = SourceText.Read(Client("World/Units/CharacterRenderer.cs"));
        Check(units.Contains("SwimAimLaw.BodyLean(SwimTilt(e))", StringComparison.Ordinal) &&
              own.Contains("SwimAimLaw.BodyLean(tilt)", StringComparison.Ordinal), "both body renderers must lean a swimmer");
        Check(units.Contains("_rangedProps.Observe(", StringComparison.Ordinal) &&
              own.Contains("_rangedProps.Observe(", StringComparison.Ordinal), "both body renderers must move the held bow");
        Check(SourceText.Read(Client("GameLoop/Combat/GameLoop.MeleeSounds.cs")).Contains("SpawnMeleeBlood(swing)", StringComparison.Ordinal) &&
              SourceText.Read(Client("GameLoop/Combat/GameLoop.Casting.cs")).Contains("ReturnReflectedSpell(unit,", StringComparison.Ordinal) &&
              SourceText.Read(Client("GameLoop/Hud/GameLoop.Portraits.cs")).Contains("BakeStablePet();", StringComparison.Ordinal) &&
              SourceText.Read(Client("Program.cs")).Contains("UpdateIdleAfk();", StringComparison.Ordinal),
            "blood, reflection, the stable picture or idling lost its caller");
        Check(!SourceText.Read(Client("GameLoop/Scene/GameLoop.Idle.cs")).Contains("Logout", StringComparison.OrdinalIgnoreCase),
            "idling must never log out");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
