using MSUIClient.Engine.UI;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>Drink told in chat, and the lower levels a drunk body sees. "You" is the body driven.</summary>
public sealed partial class GameLoop
{
    private static byte? DrunkByteOf(ObjectUpdate update, WorldEntity? unit) =>
        update.Kind == UpdateKind.Values && unit is { IsPlayer: true } &&
        update.Fields?.GetU32(ObjectFields.PLAYER_BYTES_3) is not null
            ? unit.Fields.PlayerDrunkByte : null;

    private void PostDrunkMessage(ulong guid, byte? before)
    {
        if (before is not { } old || !_entities.TryGet(guid, out WorldEntity unit)) return;
        bool self = guid == ControlledGuid;
        foreach (int message in DrunkLaw.Messages(old, unit.Fields.PlayerDrunkByte))
        {
            string line = InventoryGlobalString(DrunkLaw.Key(message, self),
                DrunkLaw.Fallback(message, self));
            if (self) AddChatMessage(line);
            else _pendingChat.PostOrHold(force =>
            {
                if (!TryNamePlayer(guid, force, out string name)) return false;
                AddChatMessage(ChatNoticeLaw.Printf(line, name));
                return true;
            }, NowSeconds());
        }
    }

    /// <summary>A unit's level as the acting body sees it: lower while he is drunk, if he can
    /// attack the unit.</summary>
    private uint ShownUnitLevel(WorldEntity unit, bool rounded = false) =>
        unit.Guid != ControlledGuid && _entities.TryGet(ControlledGuid, out WorldEntity body) &&
        body.IsPlayer && body.Fields.PlayerDrunkByte is > 0 and byte drunk && CanAttack(unit)
            ? DrunkLaw.ShownLevel(unit.Level, drunk, rounded) : unit.Level;
}
