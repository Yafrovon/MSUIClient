using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Net;

namespace MSUIClient;

// Going AFK by leaving the keyboard. IdleAfkLaw decides; the message is the one /afk sends, and
// whatever ends a typed AFK ends this one too.
public sealed partial class GameLoop
{
    private const uint PlayerFlagAfk = 0x2, UnitFlagInCombat = 0x80000, UnitFlagTaxi = 0x100000;
    private readonly IdleAfkLaw _idleAfk = new();
    private readonly bool _harnessEnvironment = Environment.GetEnvironmentVariables().Keys
        .Cast<object>().Any(key => IdleAfkLaw.IsHarnessVariable(key.ToString() ?? ""));

    private void UpdateIdleAfk()
    {
        if (!_entities.TryGet(LocalPlayerGuid, out WorldEntity self)) return;
        var session = new IdleAfkLaw.Session(
            Settings.Controls.IdleAfk,
            InWorld: _net is { IsInWorld: true },
            OwnBody: _controlState == ControlState.OwnChar && ControlledGuid == LocalPlayerGuid,
            CommandView: _freeView,
            LeadsBots: _partyInGroup && _suiRoster.Any(row =>
                (row.Item2 & (SuiRosterControllable | SuiRosterPossessed | SuiRosterOwnCompanion)) != 0),
            Raid: _partyGroupType == 1,
            Creator: _creatorWorldRequested || CreatorLaunchActive,
            Scripted: BatchInstrumentActive || _harnessEnvironment);
        uint flags = self.Fields.UnitFlags;
        var body = new IdleAfkLaw.Body(
            Standing: self.Fields.UnitStandState == StandStateUiLaw.Stand,
            InCombat: (flags & UnitFlagInCombat) != 0,
            Mounted: self.MountDisplayId > 0,
            SelfMoving: _autoFollowGuid != 0 || IsMoving(),
            OnTaxi: (flags & UnitFlagTaxi) != 0,
            Dead: self.IsDead,
            Afk: (self.Fields.PlayerFlags & PlayerFlagAfk) != 0);
        (bool mark, bool sit) = _idleAfk.Step(session, body, _window.LastInputMs, Environment.TickCount64);
        if (sit) TrySetLocalStandState(StandStateUiLaw.Sit);
        // The same road as a typed /afk, so talking or moving clears it (ClearAfkOnActivity).
        if (mark) SendAwayLine(ChatFrameLaw.MsgType.Afk, "");
    }
}
