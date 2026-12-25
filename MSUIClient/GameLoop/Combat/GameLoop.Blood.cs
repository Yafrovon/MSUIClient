using System.Numerics;
using MSUIClient.Formats;
using MSUIClient.Net;
using MSUIClient.World.Units;

namespace MSUIClient;

// The blood a melee hit throws, at the moment the blow lands. BloodSpurtLaw decides, the game's
// UnitBlood tables name the model.
public sealed partial class GameLoop
{
    private const uint BloodVisualKey = uint.MaxValue - 0x1862;
    private UnitBloodCatalog? _unitBlood;

    private void InitUnitBlood()
    {
        if (_mpq is null) return;
        _unitBlood = UnitBloodCatalog.Load(_mpq);
        if (_unitBlood is null) Console.WriteLine("[blood] UnitBlood tables unavailable");
    }

    private void SpawnMeleeBlood(CombatMeleeSwing swing)
    {
        int violence = BloodSpurtLaw.Violence(Settings.Controls.ViolenceLevel);
        if (violence == 0 || _unitBlood is null || _spellEffects is null || !BloodSpurtLaw.Bleeds(swing) ||
            !_entities.TryGet(swing.Victim, out WorldEntity victim)) return;
        SpellUnitPose body = SpellEffectUnitPose(swing.Victim);
        bool watched = swing.Victim == ControlledGuid || swing.Victim == _selectionGuid;
        if (!body.Found || !BloodSpurtLaw.Allowed(watched, _spellEffects.LiveCount(BloodSpurtLaw.Stage),
                Vector3.Distance(body.Position, _window.Camera.Position))) return;
        SpellUnitPose attacker = SpellEffectUnitPose(swing.Attacker);
        bool front = BloodSpurtLaw.FromFront(body.Position, body.Yaw,
            attacker.Found ? attacker.Position : null);
        if (_unitBlood.Path(victim.DisplayId, violence, front, BloodSpurtLaw.Large(swing)) is not { } path) return;
        _spellEffects.SpawnKit(swing.Victim, BloodVisualKey, new SpellVisualKitInfo(null, null,
                [new SpellVisualKitEffect(BloodSpurtLaw.Attachment(front), path)], []),
            StageLife.SelfTerminating, NowSeconds(), BloodSpurtLaw.Stage);
    }
}
