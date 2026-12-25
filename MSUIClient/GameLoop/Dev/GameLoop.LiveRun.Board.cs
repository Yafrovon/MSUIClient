using System.Globalization;
using System.Numerics;

namespace MSUIClient;

// "board ENTRY YARDS SECONDS DZ": wait until that ship, zeppelin or lift stands still within YARDS of
// the body, then GM-place the body DZ above its origin so it lands on the deck and rides along.
public sealed partial class GameLoop
{
    private (uint Entry, float Yards, double Deadline, float Dz)? _liveBoard;
    private Vector3 _liveBoardLast;
    private double _liveBoardStillSince;

    private bool StartLiveBoard(string line, double now)
    {
        string[] p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (p.Length != 5) return false;
        CultureInfo c = CultureInfo.InvariantCulture;
        _liveBoard = (uint.Parse(p[1], c), float.Parse(p[2], c), now + double.Parse(p[3], c), float.Parse(p[4], c));
        _liveBoardLast = new Vector3(float.NaN);
        return true;
    }

    /// <summary>True while the protocol must keep waiting.</summary>
    private bool AdvanceLiveBoard(double now)
    {
        if (_liveBoard is not { } board || _controller is null) return false;
        Vector3? found = null;
        foreach (WorldEntityPose ship in LiveShips(board.Entry))
            if (Vector3.Distance(ship.Position, _controller.Position) <= board.Yards) found = ship.Position;
        if (found is { } at)
        {
            if (!(Vector3.Distance(at, _liveBoardLast) < 0.05f)) _liveBoardStillSince = now;
            _liveBoardLast = at;
            if (now - _liveBoardStillSince >= 1)
            {
                _liveBoard = null;
                bool sent = SendGmCommand(string.Create(CultureInfo.InvariantCulture,
                    $".go xyz {at.X:F2} {at.Y:F2} {at.Z + board.Dz:F2} {_config.Start.Map}"), "protocol-runner-board");
                Log(sent, FormattableString.Invariant($"board {board.Entry} at={at}")); _liveStep++;
                return false;
            }
        }
        if (now < board.Deadline) return true;
        _liveBoard = null;
        Log(false, $"board {board.Entry} timeout"); _liveStep++;
        return false;
    }

    private readonly record struct WorldEntityPose(ulong Guid, Vector3 Position);

    private IEnumerable<WorldEntityPose> LiveShips(uint entry)
    {
        foreach (var item in _entities.Entities.Values)
            if (item.IsGameObject && item.Entry == entry &&
                _entities.TryComposeTransportPose(item.Guid, Vector3.Zero, 0, out var pose))
                yield return new(item.Guid, pose.Position);
    }
}
