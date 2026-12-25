using System.Numerics;
using MSUIClient.Formats;
using MSUIClient.Net;
using MSUIClient.Player;
using MSUIClient.World.Collision;

namespace MSUIClient;

/// <summary>
/// The driven body as a solid: its size, the doors it meets, and what a lift does to it. All of it
/// follows <see cref="ControlledGuid"/>, so a driven bot is as wide and as tall as its own race.
/// </summary>
public sealed partial class GameLoop
{
    private CreatureDisplayInfoTable? _bodyDisplays;
    private CreatureModelDataTable? _bodyModels;
    private bool _bodyTablesAttempted;
    private BodySize? _drivenBodySize;
    private (int Display, float Scale) _drivenBodySizeKey;
    private ulong _lostDeck;
    private readonly List<SolidFace> _liftFaces = [];

    /// <summary>Before each step: which solver moves the body and how big the body is.</summary>
    private void RefreshDrivenBodySize()
    {
        if (_controller is null) return;
        _controller.VolumeBody = Settings.Controls.FullBodyCollision && !_freeView && !_controller.Flying;
        if (!_controller.VolumeBody) { _drivenBodySize = null; _controller.Size = null; return; }
        if (!_entities.TryGet(ControlledGuid, out WorldEntity body) || !body.IsUnit)
        {
            _drivenBodySize = _controller.Size = null;
            return;
        }
        // The native display: a shape or a mount changes the look, not the width.
        int display = body.Fields.GetU32(ObjectFields.UNIT_NATIVEDISPLAYID) is > 0 and var native ? (int)native : body.DisplayId;
        float scale = body.Scale;
        if (_drivenBodySize is not null && _drivenBodySizeKey == (display, scale)) return;
        _drivenBodySizeKey = (display, scale);
        _drivenBodySize = _controller.Size = BodySizeOf(display, scale);
    }

    private BodySize? BodySizeOf(int display, float scale)
    {
        if (!_bodyTablesAttempted && _mpq is not null)
        {
            _bodyTablesAttempted = true;
            if (_mpq.ReadFile(CreatureDisplayInfoTable.MpqPath) is { } displays)
                _bodyDisplays = CreatureDisplayInfoTable.Parse(displays);
            if (_mpq.ReadFile(CreatureModelDataTable.MpqPath) is { } models)
                _bodyModels = CreatureModelDataTable.Parse(models);
        }
        if (display <= 0 || _bodyDisplays?.Find((uint)display) is not { } row) return null;
        CreatureModelRow? model = _bodyModels?.Find(row.ModelId);
        BodySize size = BodySizeLaw.For(model?.CollisionWidth ?? 0f, model?.CollisionHeight ?? 0f, scale, row.Scale);
        Console.WriteLine($"[body] display {display} scale {scale:F2}: {size.HalfWidth * 2f:F2} yd wide, " +
                          $"{size.Height:F2} tall, steps {size.Step:F2}");
        return size;
    }

    /// <summary>The closed doors inside the box, face by face: what the ray probe sees, for a volume.</summary>
    private void GatherStatefulGameObjectCollision(Vector3 min, Vector3 max, List<SolidFace> into) =>
        _doodads?.GatherDynamicCollision(min, max, guid =>
            _entities.TryGet(guid, out WorldEntity go) && go.IsGameObject &&
            GameObjectAnimationLaw.CollisionFollowsState(go.GameObjectType) &&
            GameObjectAnimationLaw.ColliderIsSolid(go.Fields.GameObjectState), into);

    /// <summary>
    /// The deck takes the driven body from where it stands to <paramref name="world"/>. False when a
    /// lift ran it into something: the body stays there and is off the lift.
    /// </summary>
    private bool CarryDrivenBody(ulong deck, Vector3 world)
    {
        CharacterController body = _controller!;
        Vector3 from = body.Position;
        if (_elevatorTransports.ContainsKey(deck) && _collision is not null)
        {
            BodyShape shape = body.VolumeBody && _drivenBodySize is { } size
                ? new BodyShape(size.HalfWidth, size.Height)
                : new BodyShape(LiftRiderLaw.MiddleHalfWidth, _config.Movement.Height);
            Vector3 margin = new(shape.HalfWidth + 0.1f, shape.HalfWidth + 0.1f, 0.1f);
            _liftFaces.Clear();
            _collision.GatherFaces(Vector3.Min(from, world) - margin,
                Vector3.Max(from, world) + margin + new Vector3(0f, 0f, shape.Height), _liftFaces);
            if (LiftRiderLaw.Carry(shape, from, world,
                    System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_liftFaces), out Vector3 at))
            {
                CarryBodyTo(at);
                body.FallOffDeck();
                _lostDeck = deck;
                Console.WriteLine($"[transport] lift {deck:x} ran its rider into something at {at}: rider off");
                return false;
            }
        }
        CarryBodyTo(world);
        return true;
    }

    private void CarryBodyTo(Vector3 world)
    {
        _controlledFallStartZ = LiftRiderLaw.CarryFallStart(_controlledFallStartZ, _controller!.Position.Z, world.Z);
        _controller.CarryTo(world);
    }

    /// <summary>A lift that lost its rider goes past; only from below may it take the body up again.</summary>
    private bool DeckMayTakeUp(MovingGroundHit hit) =>
        LiftRiderLaw.TakesUp(hit.OwnerGuid == _lostDeck && _lostDeck != 0, hit.Point.Z, _controller?.Position.Z ?? 0f);
}
