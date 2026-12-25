using System.Buffers.Binary;

namespace MSUIClient.Net;

/// <summary>
/// The full-realm queue. SMSG_AUTH_RESPONSE 0x1B first arrives with the billing block before the
/// position (14 bytes); each later update is the result byte and the position (5 bytes).
/// </summary>
public static class WorldQueueLaw
{
    public const byte WaitQueue = 0x1B;
    public const int Samples = 10;

    public static uint Position(ReadOnlySpan<byte> body) =>
        body.Length >= 14 ? BinaryPrimitives.ReadUInt32LittleEndian(body[10..]) :
        body.Length >= 5 ? BinaryPrimitives.ReadUInt32LittleEndian(body[1..]) : 0;

    /// <summary>Seconds left at the pace of the kept samples, counted from the newest one. Null
    /// until the queue has moved forward.</summary>
    public static double? SecondsLeft(IReadOnlyList<(double At, uint Position)> samples, double now)
    {
        if (samples.Count < 2) return null;
        var (firstAt, firstPosition) = samples[0];
        var (lastAt, lastPosition) = samples[^1];
        if (lastPosition >= firstPosition || lastAt <= firstAt) return null;
        double perPlace = (lastAt - firstAt) / (firstPosition - lastPosition);
        return Math.Max(0, lastAt + perPlace * lastPosition - now);
    }

    /// <summary>The queue dialog. <paramref name="text"/> looks a GlueStrings key up with a fallback.</summary>
    public static string Text(string realm, uint position, double? secondsLeft,
        Func<string, string, string> text)
    {
        string template = secondsLeft switch
        {
            null => text("QUEUE_NAME_TIME_LEFT_UNKNOWN",
                "%s is full\nPlace in line: %d\nTime left: not known yet"),
            < 60 => text("QUEUE_NAME_TIME_LEFT_SECONDS",
                "%s is full\nPlace in line: %d\nTime left: under a minute"),
            _ => text("QUEUE_NAME_TIME_LEFT", "%s is full\nPlace in line: %d\nTime left: %d min"),
        };
        // Numbers first: a realm name is the server's text and may itself hold a "%d".
        string filled = First(template, "%d", position.ToString());
        if (secondsLeft is >= 60)
            filled = First(filled, "%d", ((int)(secondsLeft.Value / 60)).ToString());
        return First(filled, "%s", realm.Length == 0 ? "The realm" : realm);
    }

    private static string First(string source, string token, string value)
    {
        int at = source.IndexOf(token, StringComparison.Ordinal);
        return at < 0 ? source : string.Concat(source.AsSpan(0, at), value, source.AsSpan(at + token.Length));
    }
}
