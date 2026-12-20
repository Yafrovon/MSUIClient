using System.Numerics;
using MSUIClient.Creator.Sketch;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.World.Units;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private void SetStudioGrip()
    {
        if (_character==null) return;
        _character.StudioGrip = _creatorLoopOn && _creatorWorldRequested && _creatorLoopPrecast
            ? _creatorSpell?.Studio switch
            {
                { HeldKunai:true } => HandGrip.Right,
                { RapidFire:true } => HandGrip.Left | HandGrip.Right,
                _ => HandGrip.None
            } : HandGrip.None;
    }

    // One visual volley. Keep the precast animation on the caster while
    // self-terminating tracers and target kits overlap independently.
    private sealed class CannonVolley(double start, StudioPlan plan, uint spell, ulong target,
        Vector3 heading, string path, SpellVisualKitInfo kit)
    {
        public readonly double Start = start;
        public readonly StudioPlan Plan = plan;
        public readonly uint Spell = spell;
        public readonly ulong Target = target;
        public readonly Vector3 Heading = heading;
        public readonly string Path = path;
        public readonly SpellVisualKitInfo Impact = kit;
        public readonly Queue<(double Time, Vector3 Point, Vector3 Direction)> Arrivals = new();
        public int Fired, Landed;
        public bool Recalled;
    }

    private CannonVolley? _studioCannon;

    private bool BeginStudioCannon(double now, Vector3 heading)
    {
        if (_creatorSpell is not { Studio: { RapidFire:true } plan } doc ||
            CreatorEffectiveMissile(doc) is not { Length:>0 } path || _spellEffects==null)
            return false;
        var empty = new SpellVisualKitInfo(null,null,[],[]);
        _studioCannon = new(now,plan,doc.Info.Id,CreatorMissileTargetGuid(),heading,path,
            CreatorComposedKit(doc,SpellStage.Impact,empty));
        BumpCreatorLoopEnd(now+StudioSketch.CannonShot(plan,plan.Gun.Rounds)+1.2);
        return true;
    }

    private void UpdateStudioCannon(double now)
    {
        if (_studioCannon is not { } volley || _spellEffects==null || _controller==null) return;
        var plan = volley.Plan;
        double At(int i) => volley.Start+StudioSketch.CannonShot(plan,i);
        // Absolute timestamps keep the barrels, sound and launch together
        // through a slow frame or a pause on the Workshop clock.
        while (volley.Fired < plan.Gun.Rounds && now+1e-6 >= At(volley.Fired))
        {
            double fire = At(volley.Fired++);
            var pose = SpellEffectUnitPose(LocalPlayerGuid);
            var muzzle = Vector3.Transform(StudioSketch.CannonLaunchOffset(plan.Gun),
                SpellMissileLaw.FlightTransform(SpellEffectSource.GripCentre(pose),volley.Heading));
            var hit = _entities.TryGet(volley.Target,out var victim)
                ? StudioSketch.CannonContact(plan.Gun,volley.Fired-1,victim.Position,volley.Heading)
                : muzzle+17*Vector3.Normalize(
                    volley.Heading.LengthSquared()>.001f ? volley.Heading : Vector3.UnitX);
            double travel = Math.Max(.05,Vector3.Distance(muzzle,hit)/plan.Speed);
            _spellEffects.SpawnMissile(LocalPlayerGuid,volley.Spell,volley.Path,muzzle,hit,
                fire,travel,plan.Size);
            volley.Arrivals.Enqueue((fire+travel,hit,hit-muzzle));
            BumpCreatorLoopEnd(fire+travel+CreatorLoopLandingTail);
            if (volley.Fired==1) StopCreatorAudio(CreatorAudioCue.Precast);
            StartCreatorAudio(CreatorAudioCue.Cast,LocalPlayerGuid,muzzle);
        }
        while (volley.Arrivals.TryPeek(out var hit) && now+1e-6 >= hit.Time)
        {
            volley.Arrivals.Dequeue();
            volley.Landed++;
            if (!_creatorLoopImpactPhase || volley.Target==0 || SketchSoloBlocks(SpellStage.Impact)) continue;
            _spellEffects.SpawnKit(volley.Target,volley.Spell,volley.Impact,false,hit.Time,"IMPACT");
            if (plan.Burst==67 && _creatorSpell?.Sketches.TryGetValue(SpellStage.Impact,out var sketch)==true &&
                sketch.Pieces.FirstOrDefault(p=>p.Name=="Contact") is { } core)
            {
                var frame = StudioSketch.CannonImpactFrame(plan.Gun,volley.Landed-1,hit.Point,hit.Direction,
                    core.Place.Origin,plan.HitSize);
                _spellEffects.PlacePreviewImpact(volley.Target,volley.Spell,hit.Time,frame);
            }
            StartCreatorAudio(CreatorAudioCue.Impact,volley.Target,hit.Point);
            if (volley.Landed==plan.Gun.Rounds)
                _creatures?.TriggerCombatReaction(volley.Target,0,landedHit:true);
        }
        if (!volley.Recalled && now >= At(plan.Gun.Rounds)+.74)
        {
            ReapPresentedEffect();
            if (!ControlledBodyTacticallyFrozen) _character?.CancelSpellVisual();
            volley.Recalled = true;
        }
        if (volley.Recalled && volley.Landed==plan.Gun.Rounds)
        {
            if (_studioReel) Console.WriteLine($"[studio-cannon] fired={volley.Fired} landed={volley.Landed}");
            _studioCannon=null;
        }
    }

    private void StopStudioCannon()
    {
        if (_studioCannon is not { } volley) return;
        _spellEffects?.StopStudioPreview(LocalPlayerGuid,volley.Target,volley.Spell);
        if (!ControlledBodyTacticallyFrozen) _character?.CancelSpellVisual();
        _studioCannon=null;
    }
}
