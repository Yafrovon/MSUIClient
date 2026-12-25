using System.Diagnostics;
using MSUIClient.Net;

namespace MSUIClient;

// SMSG_UPDATE_OBJECT intake. A small packet is read and applied in the pump, so one frame can take many
// of them; only a large one (a login burst, a crowded city) goes to the worker and is applied from the
// next frame on. Either way packets keep their order and the pump keeps its time budget.
public sealed partial class GameLoop
{
    private int _objectUpdateFaultsLogged;

    /// <summary>True: the worker has the packet, and nothing behind it may be read this frame.</summary>
    private bool BeginObjectUpdate(byte[] body, bool compressed, long receivedStamp,
        long drainStarted, double timeBudgetMs, ref int updates)
    {
        _pendingObjectReceivedStamp = receivedStamp;
        ObjectUpdateBuffer buffer = _objectUpdateBuffer;
        ObjectUpdateBuffer Parse() => compressed
            ? UpdateObjectParser.ParseCompressed(body, buffer)
            : UpdateObjectParser.Parse(body, buffer);
        if (!UpdateObjectParser.ParsesInline(body, compressed))
        {
            _pendingObjectParse = Task.Run(Parse);
            return true;
        }
        ObjectUpdateBuffer parsed = Parse();
        NoteObjectUpdateFault(parsed);
        _pendingObjectUpdates = parsed;
        _pendingObjectUpdateIndex = 0;
        if (ApplyPendingObjectUpdates(drainStarted, timeBudgetMs)) updates++;
        return false;
    }

    /// <summary>Apply parsed blocks until the budget is spent. False: some are left for the next frame.</summary>
    private bool ApplyPendingObjectUpdates(long drainStarted, double timeBudgetMs)
    {
        if (_pendingObjectUpdates is not { } pending) return true;
        while (_pendingObjectUpdateIndex < pending.Count &&
               Stopwatch.GetElapsedTime(drainStarted).TotalMilliseconds < timeBudgetMs)
            ApplyUpdate(pending[_pendingObjectUpdateIndex++], _pendingObjectReceivedStamp);
        if (_pendingObjectUpdateIndex < pending.Count) return false;
        pending.Clear();
        _pendingObjectUpdates = null;
        _pendingObjectUpdateIndex = 0;
        return true;
    }

    private void NoteObjectUpdateFault(ObjectUpdateBuffer parsed)
    {
        if (parsed.Fault is not { } fault || _objectUpdateFaultsLogged >= 20) return;
        _objectUpdateFaultsLogged++;
        Console.WriteLine($"[net] damaged object-update: {fault}; kept the {parsed.Count} block(s) before it" +
            (_objectUpdateFaultsLogged == 20 ? " [further ones silenced]" : ""));
    }
}
