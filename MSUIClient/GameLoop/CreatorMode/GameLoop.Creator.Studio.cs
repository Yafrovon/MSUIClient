using System.Numerics;
using System.Text.Json.Nodes;
using MSUIClient.Creator.Sketch;
using MSUIClient.Creator.Spells;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private bool _studioOpen;
    private float _studioSwingDuration;
    private string _studioMessage = "";
    private string? _studioPlayingDesign;
    private uint _studioChannel;
    private const ulong StudioChannelArea = CreatorAreaGuid + 1;
    private double _studioChannelEnd;
    private long _studioChannelVoice;
    private double _studioDashAt, _studioDashDuration;
    private Vector3 _studioDashFrom, _studioDashTo;
    private ulong _studioPracticeTarget;
    private bool _studioLongThrow;
    private double _studioChargedUntil, _studioStrikeAt;
    private bool _studioHoldCharge;
    private double _studioMeleeGlowUntil;

    private void EndStudioInfusion()
    {
        if (_studioPracticeTarget != 0) DespawnCreatorCreature(_studioPracticeTarget);
        _studioPracticeTarget = 0;
        _studioLongThrow = false;
        _studioChargedUntil = _studioStrikeAt = 0;
        _studioMeleeGlowUntil = 0;
        if (_creatorWorldRequested && _character != null)
        {
            _character.InfusionPalette = null;
            _character.InfusionTrail = false;
        }
    }

    private void StartStudioInfusion(StudioPlan plan, double now)
    {
        if (_character == null || _controller == null) return;
        EndStudioInfusion();
        SpawnCreatorCreature("Practice target", 10912, 0, 1.94f);
        _studioPracticeTarget = _creatorSpawns[^1].Guid;
        _character.InfusionPalette = plan.Palette;
        _studioChargedUntil = now + World.Units.InfusionLaw.Lifetime;
        _studioStrikeAt = _studioHoldCharge ? double.MaxValue : now + 1.19;
        _creatorLoopNextAt = _studioChargedUntil + .6;
    }

    private void UpdateStudioInfusion(double now)
    {
        if (_studioChargedUntil == 0) return;
        if (_creatorSpell?.Studio?.Imbue != true || _character == null) { EndStudioInfusion(); return; }
        if (now >= _studioChargedUntil)
        {
            EndStudioInfusion();
            if (_studioHoldCharge) ToggleCreatorLoop();
            return;
        }
        if (now < _studioStrikeAt) return;
        _studioStrikeAt = double.MaxValue;
        _character.CancelSpellVisual();
        _character.TriggerCombatSwing(false);
        _creatorLoopImpactAt = now + .42;
        _creatorLoopNextAt = _creatorLoopImpactAt + 1.33;
    }

    // Drive only the offline render pose (including the spell attachments). The controller,
    // camera anchor and the position persisted by Creator remain where the author put them.
    private double StartStudioDash(CreatorSpellDoc doc)
    {
        if (_controller == null || !_entities.TryGet(CreatorMissileTargetGuid(), out var target)) return .3;
        _studioDashFrom = _controller.Position;
        var travel = target.Position - _studioDashFrom;
        float distance = travel.Length();
        _studioDashTo = _studioDashFrom + travel * Math.Max(0, 1 - 1.35f / Math.Max(.1f, distance));
        _studioDashAt = SpellClockNow;
        _studioDashDuration = Math.Max(5, distance) / Math.Max(1, CreatorMissileSpeed(doc));
        return _studioDashDuration;
    }

    private bool StudioDashPose(out Vector3 position, out bool moving)
    {
        position = default;
        moving = false;
        if (_studioDashDuration <= 0 || !_creatorWorldRequested || !_creatorLoopOn ||
            _creatorSpell?.Studio?.Dash != true) return false;
        float t = (float)((SpellClockNow - _studioDashAt) / _studioDashDuration);
        moving = t < 1;
        position = Vector3.Lerp(_studioDashFrom, _studioDashTo, Math.Clamp(t, 0, 1));
        return true;
    }

    private void AttachStudioPlan(CreatorSpellDoc doc, StudioPlan plan)
    {
        doc.StudioBaseline = CaptureCreatorDesign(doc).ToJsonString();
        doc.Studio = plan;
        _sketchRebuildPending = false; // ApplyCreatorDesign has already compiled the one-shot versions.
    }

    private void OpenSpellStudio()
    {
        if (_modelOpen) FinishStudioModel(false);
        if (_voicePanel) ToggleStudioVoice();
        _creatorPanel = CreatorPanel.Spells;
        _studioOpen = true;
        _creatorGroundPickArmed = false;
        _lessonsOpen = false;
        _studioMessage = "";
        _studioPage = 0;
        _studioSaved = null;
        _studioFine = false;
        _studioDrag = null;
        _studioShelf = 0;
        _studioPending = null;
        _studioReplace = null;
        _studioPlayingDesign = null;
        if (_creatorSpell is { Studio: not null } doc && CaptureCreatorDesign(doc)["studio"] != null)
        {
            _studioPage = 1;
            PlayStudio(doc);
        }
    }

    private void PlayStudio(CreatorSpellDoc doc)
    {
        if (doc.Studio is not { } plan) return;
        if (_creatorWorldRequested)
            _spellEffects?.StopStudioPreview(LocalPlayerGuid, CreatorMissileTargetGuid(), doc.Info.Id);
        _studioReplace = null;
        _studioPlayingDesign = doc.DesignId;
        _studioPending = null;
        _creatorGroundPickArmed = false;
        if (_creatorLoopOn) ToggleCreatorLoop();
        // Keep the selected creature if the artist is already aiming at one.
        bool longThrow = (plan.HandThrownKunai || plan.RapidFire) && !_creatorSpawns.Any(s =>
            s.Guid == _selectionGuid && s.Guid != _studioPracticeTarget);
        if (_studioPracticeTarget != 0 && _studioLongThrow != longThrow) EndStudioInfusion();
        if (plan.Melee || longThrow)
        {
            if (_studioPracticeTarget == 0)
            {
                SpawnCreatorCreature("Practice target", 10912, 0, longThrow ? 20f : 1.94f);
                _studioPracticeTarget = _creatorSpawns[^1].Guid;
                _studioLongThrow = longThrow;
            }
        }
        else if (!plan.Imbue && _studioPracticeTarget != 0) EndStudioInfusion();
        if (!plan.Melee && !plan.Ward && !plan.Imbue && !plan.Ground && CreatorMissileTargetGuid() == 0) SpawnCreatorCreature("Kobold Worker", 10912, 0);
        EndStudioChannel();
        SetCreatorClockPaused(false);
        _sketchOpen = _sketchHold = false;
        _creatorLoopPrecast = plan.CastMs > 0;
        _creatorLoopCast = true;
        _creatorLoopMissilePhase = plan.Projectile || plan.Dash;
        _creatorLoopImpactPhase = true;
        _creatorLoopChannelHold = false;
        _creatorLoopStateHold = plan.Ward;
        _creatorLoopAreaHold = plan.Ground && plan.Linger;
        _creatorAreaFrom = double.MaxValue;
        _creatorAreaUntil = double.MinValue;
        RestartCreatorArea();
        ToggleCreatorLoop();
    }

    // Generate a fresh ordinary document per click. No residue from abandoned models, palettes
    // or triggers can leak into the next variant. Commit the whole click as a single undo step.
    private bool BuildStudio(StudioPlan plan, string? starter = null, StudioLiveDraft? draft = null)
    {
        if (!SpellStudioLaw.Supported(plan))
        {
            _studioMessage = "This combination isn't available in Studio.";
            return false;
        }
        if (_spellCatalog is not { } catalog || _spellVisualCatalog is not { } visuals ||
            SpellRuleTablesLoaded is not { } tables || !catalog.TryGet(plan.Source, out var source))
        {
            _studioMessage = "The game spell library isn't available.";
            return false;
        }
        var previous = _creatorSpell;
        var backup = previous == null ? null : CaptureDesignSnapshot(previous);
        if (previous != null && ReferenceEquals(previous, _designCommittedDoc)) CommitDesignIfChanged(previous);
        try
        {
            if (_creatorWorldRequested && previous?.Studio != null && previous.Info.Id != source.Id)
                _spellEffects?.StopStudioPreview(LocalPlayerGuid, CreatorMissileTargetGuid(), previous.Info.Id);
            SelectCreatorSpell(source);
            var doc = _creatorSpell!;
            if (starter == null && previous != null) doc.DesignId = previous.DesignId;
            var rules = CreatorRules(doc) ?? throw new InvalidOperationException("Missing spell rules.");
            SpellStudioLaw.ApplyRules(plan, rules, tables);
            var errors = SpellLegality.Validate(rules, tables, id => tables.TryGetSpellRow(id, out _));
            foreach (var problem in errors)
                if (problem.Severity == SpellLegality.Severity.Error) throw new InvalidOperationException(problem.Message);

            string Load(string path)
            {
                if (!EnsureCreatorModel(doc, path)) throw new InvalidOperationException("This look is missing from the game files.");
                return path;
            }

            void CopyKit(SpellStage stage, uint donor, float scale)
            {
                if (!catalog.TryGet(donor, out var spell) ||
                    !visuals.TryGetStageKit(spell.VisualId, stage, out var kit, out _) || kit.Effects.Count == 0)
                    throw new InvalidOperationException($"No visible {stage} for that spell.");
                var c = doc.Composition[stage];
                Array.Clear(c.Slots);
                Array.Fill(c.Scales, 1f);
                foreach (var effect in kit.Effects)
                {
                    int slot = Array.IndexOf(SpellVisualCatalog.KitAttachmentIds, effect.AttachmentId);
                    if (slot < 0) continue;
                    c.Slots[slot] = Load(effect.ModelPath);
                    c.Scales[slot] = scale;
                }
                c.WorldEffect = kit.WorldEffect is { Length: > 0 } world ? Load(world) : null;
                c.AnimationId = kit.AnimationId;
                c.Sound = kit.Sound ?? c.AuthoredSound;
                c.Shake = kit.Shake;
                doc.PlannedStages.Add(stage);
            }

            string Sketch(SpellStage stage, SketchDoc sketch)
            {
                draft?.Apply(sketch);
                doc.Sketches.Add(stage, sketch);
                var result = CompileSketchModel(doc, sketch, false);
                if (result == null || result.Notes is { Count: > 0 })
                    throw new InvalidOperationException("Couldn't load all the art for this shape.");
                return SketchDoc.ModelPath((int)source.Id, source.Name, sketch.Stage);
            }

            doc.PlanStarted = true;
            if (plan.CastMs > 0)
            {
                CopyKit(SpellStage.Precast, plan.Charge, 1);
                if (plan.Gather != StudioGather.None || plan.Motion.Fan != null)
                {
                    var gather = doc.Composition[SpellStage.Precast];
                    if (plan.HeldKunai || plan.RapidFire)
                    {
                        // Keep the casting pose. The prop owns the hand light.
                        Array.Clear(gather.Slots);
                        gather.WorldEffect = null;
                        gather.Slots[4] = Sketch(SpellStage.Precast, StudioSketch.Gather(plan));
                        gather.Scales[4] = plan.RapidFire ? plan.Gun.Scale : 1;
                        if (plan.RapidFire) gather.Sound = 1147; // GunPrecastOneShot
                    }
                    else
                    {
                        if (gather.Slots[2] != null && gather.WorldEffect != null)
                            throw new InvalidOperationException("This gather already fills the floor. Choose simpler art or turn off the extra layer.");
                        gather.WorldEffect ??= gather.Slots[2];
                        gather.Slots[2] = Sketch(SpellStage.Precast, StudioSketch.Gather(plan));
                        gather.Scales[2] = 1;
                    }
                }
            }
            CopyKit(SpellStage.Cast, plan.Release, 1);
            if (plan.RapidFire) doc.Composition[SpellStage.Cast].Sound = 1148; // GunRelease
            if (plan.Strands > 0 || plan.Ray.Active)
            {
                var cast = doc.Composition[SpellStage.Cast];
                cast.Body = cast.Body with { Strands = plan.Strands, Ray = plan.Ray };
                if (plan.Ray.Active)
                {
                    if (cast.Slots[2] != null && cast.WorldEffect != null)
                        throw new InvalidOperationException("Choose a simpler release to leave room for the flash.");
                    cast.WorldEffect ??= cast.Slots[2];
                    cast.Slots[2] = Sketch(SpellStage.Cast, StudioSketch.Recoil(plan));
                    cast.Scales[2] = 1;
                }
            }
            if (StudioSketch.Release(plan) is { } encore)
            {
                // What the gather built stays for the release: the pole sinks, the book shuts.
                var cast = doc.Composition[SpellStage.Cast];
                if (cast.Slots[2] != null && cast.WorldEffect != null)
                    throw new InvalidOperationException("Choose a simpler release to leave room for this gather.");
                cast.WorldEffect ??= cast.Slots[2];
                cast.Slots[2] = Sketch(SpellStage.Cast, encore);
                cast.Scales[2] = 1;
            }
            if (plan.Imbue)
            {
                var state = doc.Composition[SpellStage.State];
                Array.Clear(state.Slots);
                state.WorldEffect = null;
                state.Body = state.Body with { Shell = plan.Palette };
                doc.PlannedStages.Add(SpellStage.State);
            }
            doc.PlannedMissile = plan.Projectile;
            if (plan.Projectile)
            {
                if (plan.Projected)
                {
                    var cast = doc.Composition[SpellStage.Cast];
                    if (cast.Slots[2] != null && cast.WorldEffect != null)
                        throw new InvalidOperationException("Choose a simpler release to leave room for the conjuration.");
                    cast.WorldEffect ??= cast.Slots[2];
                    cast.Slots[2] = Sketch(SpellStage.Cast, StudioSketch.Projection(plan));
                    cast.Scales[2] = 1;
                    if (World.Units.SpellMissileLaw.IsHunter(plan.Path))
                        cast.AnimationId = plan.Bow ? (ushort)46 : (ushort)49;
                    // Fireball donates two hand flashes. Starforge already has its
                    // own flash at the tip. The hand slots remain editable afterwards.
                    if (plan.Path == World.Units.SpellFlightPath.ForgeAbove && plan.Release == 133)
                        cast.Slots[3] = cast.Slots[4] = null;
                }
                if (plan.CustomFlight)
                {
                    if (plan.Swing)
                        doc.Composition[SpellStage.Cast].AnimationId = plan.Path == World.Units.SpellFlightPath.Overhead
                            ? (ushort)18 : (ushort)17;
                    doc.MissileOverride = Sketch(SpellStage.Cast, StudioSketch.Flight(plan));
                    doc.MissileSound = 3014;
                }
                else if (catalog.TryGet(plan.Flight, out var donor) && visuals.TryGetStages(donor.VisualId, out var stages)
                    && visuals.MissilePath(stages) is { Length: > 0 } flight)
                {
                    doc.MissileOverride = Load(flight);
                    doc.MissileSound = stages.MissileSound is 0 or uint.MaxValue ? null : stages.MissileSound;
                }
                else throw new InvalidOperationException("That spell has no projectile.");
                doc.MissileScale = plan.Size;
            }
            if (plan.Attack != StudioAttack.None)
                doc.Composition[SpellStage.Cast].AnimationId = plan.AttackAnimation;
            CopyKit(plan.Ward ? SpellStage.State : SpellStage.Impact, plan.Hit, plan.HitSize);
            // Card art brings its own sound for each moment it draws.
            var (precastSound, castSound, impactSound) = StudioSounds.For(plan);
            if (precastSound != null && doc.Composition.TryGetValue(SpellStage.Precast, out var gathering)) gathering.Sound = precastSound;
            if (castSound != null && doc.Composition.TryGetValue(SpellStage.Cast, out var releasing)) releasing.Sound = castSound;
            if (impactSound != null && doc.Composition.TryGetValue(SpellStage.Impact, out var landing)) landing.Sound = impactSound;
            if (plan.Armour)
            {
                var state = doc.Composition[SpellStage.State];
                Array.Clear(state.Slots);
                state.WorldEffect = null;
                state.Body = state.Body with { Armour = plan.Palette };
            }
            else if (plan.WardArt != StudioWard.None)
            {
                var state = doc.Composition[SpellStage.State];
                Array.Clear(state.Slots);
                state.WorldEffect = null;
                state.Slots[2] = Sketch(SpellStage.State, StudioSketch.Ward(plan));
                state.Scales[2] = plan.HitSize;
            }
            if (!plan.Ward)
            {
                var hit = doc.Composition[SpellStage.Impact];
                hit.Shake = plan.Shake ? 3u : null;
                if (plan.Burst != 0 || plan.Sculpture != null)
                {
                    // A borrowed hit can carry unrelated particles, even after tinting.
                    // Preserve its sound and animation when the design owns the visuals.
                    if (plan.SoloLanding) { Array.Clear(hit.Slots); hit.WorldEffect = null; }
                    // The floor wave must be at the feet. Preserve a donor's floor model
                    // in the world slot when possible instead of replacing the whole impact.
                    if (hit.Slots[2] != null && hit.WorldEffect != null)
                        throw new InvalidOperationException("That hit already fills the floor. Choose a plain landing first.");
                    hit.WorldEffect ??= hit.Slots[2];
                    hit.Slots[2] = Sketch(SpellStage.Impact, StudioSketch.Landing(plan));
                    hit.Scales[2] = plan.HitSize;
                }
            }
            if (plan.Ground && plan.Linger)
            {
                doc.Area.ShardSelector = plan.Palette switch { 2 => 1, 4 => 0, 6 => 6, _ => 2 };
                doc.Area.ShardRate = 5;
            }
            draft?.CheckStages();
            RefreshCreatorPhaseModels(doc);
            if (plan.Palette != 0 || plan.Intensity != 1 || plan.Scatter != 1)
            {
                var paths = doc.PhaseModels.Select(m => m.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (CreatorEffectiveMissile(doc) is { } missile && plan.Projectile) paths.Add(missile);
                foreach (var c in doc.Composition.Values)
                    if (c.WorldEffect is { } world) paths.Add(world);
                foreach (var model in doc.Models.Values)
                {
                    if (!paths.Contains(model.Path) || IsSketchModel(doc, model.Path)) continue;
                    model.HueShift = plan.Palette != 0;
                    model.HueColor = SpellStudioLaw.Colours[plan.Palette].Main;
                    model.RateMul = plan.Intensity * plan.Scatter;
                    model.ScaleMul = MathF.Sqrt(plan.Intensity);
                    RebuildCreatorModel(model, replay: false);
                    // A charge trail's colour is painted into its ribbon image, which the hue
                    // above cannot reach. Recolour the image so the whole trail takes the palette.
                    if (!plan.Dash || plan.Palette == 0) continue;
                    foreach (var ribbon in model.Ribbons)
                        if (model.Textures.Any(t => t.Index == ribbon.TextureSlot && t.Filename.Length > 0))
                        {
                            model.TextureTints[ribbon.TextureSlot] = new CreatorTexHue
                                { On = true, Color = SpellStudioLaw.Colours[plan.Palette].Main };
                            SetCreatorTextureTint(model, ribbon.TextureSlot, SpellStudioLaw.Colours[plan.Palette].Main);
                        }
                }
            }
            _sketchStage = plan.WardArt != StudioWard.None ? SpellStage.State :
                plan.CustomFlight || plan.Projected ? SpellStage.Cast : SpellStage.Impact;
            _sketchSlot = 2;
            _sketchSelected = 0;
            AttachStudioPlan(doc, plan);
            if (starter != null)
            {
                _studioClean = plan;
                WbSetBuf(_creatorSessionNameBuf, starter);
                _designUndo.Clear();
            }
            else if (backup != null) Push(_designUndo, backup);
            _designRedo.Clear();
            _designCommittedDoc = doc;
            _designCommitted = CaptureDesignSnapshot(doc);
            _studioMessage = "";
            PlayStudio(doc);
            if (plan.Armour != (previous?.Studio?.Armour == true) ||
                plan.Ray.Focus != (previous?.Studio?.Ray.Focus ?? default) || plan.Imbue != (previous?.Studio?.Imbue == true) ||
                plan.Swing != (previous?.Studio?.Swing == true) ||
                plan.Melee != (previous?.Studio?.Melee == true) ||
                plan.HandThrownKunai != (previous?.Studio?.HandThrownKunai == true) ||
                plan.RapidFire != (previous?.Studio?.RapidFire == true) ||
                plan.Projected != (previous?.Studio?.Projected == true) ||
                (plan.Projected || plan.Routed) && previous?.Studio?.Path != plan.Path) FrameStudio();
            return true;
        }
        catch (Exception ex)
        {
            if (backup != null)
            {
                ApplyCreatorDesign(JsonNode.Parse(backup.Json)!.AsObject(), backup.Imports, backup.Audio);
                _designCommittedDoc = _creatorSpell;
                if (_creatorSpell is { Studio: not null } restored) PlayStudio(restored);
            }
            else _creatorSpell = null;
            _studioMessage = ex.Message;
            Console.WriteLine($"[studio] {ex}");
            return false;
        }
    }

    private void PresentStudioFollowUp(StudioPlan plan, double now)
    {
        if (_creatorSpell?.Sketches.TryGetValue(SpellStage.Impact, out var burst) == true)
            BumpCreatorLoopEnd(now + burst.Length + .15);
        if (plan.Linger && plan.Ground) BumpCreatorLoopEnd(_creatorAreaUntil + .3);
        if ((!plan.CanFollow && !plan.Ground) || plan.After == 0 || _spellEffects == null ||
            _spellCatalog?.TryGet(plan.After, out var spell) != true || _spellVisualCatalog is not { } visuals) return;
        ulong target = CreatorMissileTargetGuid();
        if (target == 0) target = LocalPlayerGuid;
        if (!plan.Ground && visuals.TryGetStageKit(spell.VisualId, SpellStage.Impact, out var hit, out _))
        {
            _spellEffects.SpawnKit(target, spell.Id, hit, false, now, "IMPACT");
            PlaySpellSound(target, hit.Sound);
        }
        if (!plan.Channel || !visuals.TryGetStageKit(spell.VisualId, SpellStage.Channel, out var channel, out _)) return;
        _studioChannel = spell.Id;
        _studioChannelEnd = now + spell.DurationMs / 1000.0;
        _spellEffects.SpawnKit(LocalPlayerGuid, spell.Id, channel, true, now, "CHANNEL");
        if (plan.Ground && visuals.TryGetAreaVisual(spell.VisualId, out var area))
        {
            float radius = 0;
            if (SpellRuleTablesLoaded is { } tables)
                foreach (var id in spell.EffectRadiusIndices ?? [])
                    if (tables.Radii.TryGetValue(id, out var r)) radius = Math.Max(radius, r.Yards);
            _spellEffects.SpawnAreaVisual(StudioChannelArea, spell.Id, area, CreatorGroundPreviewPoint(),
                radius > 0 ? radius : 8, now);
        }
        else if (!plan.Ground)
            _spellChainBeams?.Play(LocalPlayerGuid, spell.Id, spell.VisualId, channel, spell.Id, target, now,
                plan.Coil ? plan.Palette + 1 : 0);
        if (!ControlledBodyTacticallyFrozen) _character?.BeginSpellVisual(channel.AnimationId);
        var pos = _controller?.Position ?? Vector3.Zero;
        _studioChannelVoice = _spellSounds?.Play(channel.Sound, LocalPlayerGuid, pos, pos, true, false, category: "studio-channel") ?? 0;
        BumpCreatorLoopEnd(_studioChannelEnd + .4);
    }

    private void EndStudioChannel()
    {
        if (_studioChannel == 0) return;
        _spellEffects?.ReapArea(StudioChannelArea);
        _spellEffects?.Reap(LocalPlayerGuid, _studioChannel);
        _spellChainBeams?.Reap(LocalPlayerGuid, _studioChannel);
        if (_studioChannelVoice != 0) _spellSounds?.Stop(_studioChannelVoice);
        if (!ControlledBodyTacticallyFrozen) _character?.CancelSpellVisual();
        _studioChannel = 0;
    }
}
