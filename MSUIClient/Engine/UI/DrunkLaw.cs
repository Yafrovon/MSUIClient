using MSUIClient.Player;

namespace MSUIClient.Engine.UI;

/// <summary>1.12's four stages of drink: the lines a change of stage writes, and how much lower a
/// drunk player sees the level of whatever he can attack.</summary>
public static class DrunkLaw
{
    private static readonly float[] Thresholds = [0.01f, 0.5f, 0.9f];

    /// <summary>The DRUNK_MESSAGE numbers (1 sober, 2 tipsy, 3 drunk, 4 smashed) for one change of
    /// the drunk byte, in the order written. A fall names every stage passed; a rise skips the
    /// stage after the one it names, so straight to smashed writes 2 and 4.</summary>
    public static IReadOnlyList<int> Messages(byte before, byte after)
    {
        float old = DrunkMovementLaw.Fraction(before), now = DrunkMovementLaw.Fraction(after);
        if (old == now) return [];
        var written = new List<int>();
        for (int i = 0; i < Thresholds.Length; i++)
        {
            if (old < Thresholds[i] == now < Thresholds[i]) continue;
            if (now > old) i++;
            written.Add(i + 1);
        }
        return written;
    }

    public static string Key(int message, bool self) =>
        $"DRUNK_MESSAGE_{(self ? "SELF" : "OTHER")}{message}";

    public static string Fallback(int message, bool self) => (self, message) switch
    {
        (true, 1) => "You are sober again.",
        (true, 2) => "You feel tipsy.",
        (true, 3) => "You feel drunk.",
        (true, _) => "You feel completely smashed.",
        (false, 1) => "%s is sober again.",
        (false, 2) => "%s looks tipsy.",
        (false, 3) => "%s looks drunk.",
        (false, _) => "%s looks completely smashed.",
    };

    /// <summary>The level shown for an attackable unit. Name plates round, frames and tooltips cut.</summary>
    public static uint ShownLevel(uint level, byte drunk, bool rounded = false)
    {
        if (level == 0 || drunk == 0) return level;
        uint cut = (uint)(Math.Min(drunk, (byte)100) * 5 + (rounded ? 50 : 0)) / 100;
        return level > cut ? level - cut : 1;
    }
}
