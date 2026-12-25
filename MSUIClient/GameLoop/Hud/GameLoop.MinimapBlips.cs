using System.Numerics;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;
using MSUIClient.World.Wmo;
using Silk.NET.Input;

namespace MSUIClient;

/// <summary>Minimap: the names under the pointer, the selected quest's point, clicks with a ground spell.</summary>
public sealed partial class GameLoop
{
    private readonly record struct MinimapBlipUnit(ulong Guid, string Name, Vector2 Position);
    private readonly record struct MinimapGroundView(Vector2 Min, Vector2 Max, Vector3 Player, float Radius,
        bool Circular, bool Indoors, double DrawnAt);

    private readonly List<string> _minimapBlipNames = [];
    private MinimapGroundView? _minimapGroundView;

    private int _minimapZoom
    {
        get => Settings.Controls.MinimapZoom;
        set => Settings.Controls.MinimapZoom = value;
    }

    private int _minimapInsideZoom
    {
        get => Settings.Controls.MinimapInsideZoom;
        set => Settings.Controls.MinimapInsideZoom = value;
    }

    /// <summary>Territory colours belong to a PvP realm. With no realm (previews) they stay on.</summary>
    private bool RealmIsPvp => _net is null || _net.RealmType is not { } type || RealmSelectUiLaw.IsPvp(type);

    /// <summary>The driven body's charm, else its summon; only while the server shows it to us.</summary>
    private MinimapBlipUnit? MinimapPetBlip()
    {
        if (!_entities.TryGet(ControlledGuid, out WorldEntity body) ||
            (body.Fields.Charm ?? body.Fields.Summon) is not ulong guid ||
            !_entities.TryGet(guid, out WorldEntity pet) || !pet.IsUnit) return null;
        EnsureUnitNameRequested(pet);
        Vector3 at = UnitWorldPosition(pet);
        return new(guid, ResolveUnitName(guid), new(at.X, at.Y));
    }

    /// <summary>Never a tracking or quest dot: the dead, and what the driven body itself controls.</summary>
    private bool MinimapDotEligible(WorldEntity unit) =>
        !unit.IsDead && (unit.Fields.CharmedBy ?? unit.Fields.SummonedBy ?? 0) != ControlledGuid;

    private void NameMinimapBlip(string name)
    {
        if (name.Length > 0) _minimapBlipNames.Add(name);
    }

    /// <summary>Everything under the pointer in one tooltip, a line each. The quest helper's own
    /// tooltip has more than a name and stays alone.</summary>
    private MinimapResourceTooltipCandidate? MinimapBlipTooltip(MinimapResourceTooltipCandidate? first) =>
        first is { FrameXmlLines.Length: > 0 } || _minimapBlipNames.Count == 0
            ? first
            : new(first?.Guid ?? 0, MinimapUiLaw.BlipNames(_minimapBlipNames));

    /// <summary>The point the selected quest names, for the rim arrow, while the quest is in the shown log.</summary>
    private AreaPoiInfo? SelectedQuestPoint()
    {
        uint map = checked((uint)Math.Max(0, _config.Start.Map));
        return _questLogSelectedQuestId != 0 &&
               _questTemplates.TryGetValue(_questLogSelectedQuestId, out QuestTemplate? quest) &&
               MinimapUiLaw.QuestPointShown(quest.PointMap, quest.PointX, quest.PointY, map) &&
               DisplayedQuestLog().Any(entry => entry.QuestId == _questLogSelectedQuestId)
            ? new(quest.QuestId, quest.PointRank, 5, 0, new(quest.PointX, quest.PointY, 0f), map, 0, 0,
                quest.Title, "", 0)
            : null;
    }

    /// <summary>
    /// A click on the minimap with a ground spell armed aims it at that place, through the same commit
    /// as a click on the ground: the server judges range and line of sight. Right click cancels as usual.
    /// </summary>
    private bool TryHandleMinimapGroundClick(WorldMouseClick click)
    {
        if (_groundCastSpell == 0 || click.Button != MouseButton.Left ||
            _minimapGroundView is not { } view || NowSeconds() - view.DrawnAt > .5 ||
            !MinimapUiLaw.OnMap(click.Position, view.Min, view.Max, view.Circular)) return false;
        Vector2 at = MinimapUiLaw.WorldAt(click.Position, new(view.Player.X, view.Player.Y),
            (view.Min + view.Max) * .5f, view.Max.X - view.Min.X, view.Radius);
        float? floor = view.Indoors ? null : _terrain?.SampleHeight(at.X, at.Y);
        floor ??= _collision?.Raycast(new(at.X, at.Y, view.Player.Z + 3f), -Vector3.UnitZ, 60f)?.Point.Z;
        // With no floor known there the spell stays armed.
        if (floor is not float z) return true;
        CommitGroundCast(_groundCastSpell, new(at.X, at.Y, z));
        CancelGroundTargeting();
        return true;
    }
}
