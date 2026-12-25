namespace MSUIClient.Engine.UI;

/// <summary>
/// Coins picked up from the purse. They are a wish until a window takes them: the purse only shows
/// them as gone, nothing is sent, and a drop nowhere puts them back.
/// </summary>
public static class CursorMoneyLaw
{
    /// <summary>Copper per coin of a purse column: gold, silver, copper.</summary>
    public static uint Unit(int column) => column switch { 0 => 10_000, 1 => 100, _ => 1 };

    /// <summary>What is on the cursor now: never more than the purse, never another body's.</summary>
    public static uint Held(ulong holder, uint copper, ulong actor, uint purse) =>
        actor != 0 && holder == actor ? Math.Min(copper, purse) : 0;

    /// <summary>The purse as shown and as it can be picked from: less the coins held and offered.</summary>
    public static uint Available(uint purse, uint held, int offered) =>
        (uint)Math.Max(0L, (long)purse - held - Math.Max(0, offered));

    /// <summary>The most coins of one column a pickup may ask for; 0 opens nothing.</summary>
    public static int MostCoins(uint available, int column) =>
        (int)Math.Min(int.MaxValue, available / Unit(column));

    /// <summary>Whether the trade that opened is the one a drop on a player asked for.</summary>
    public static bool OpensForDrop(ulong actor, ulong asked, ulong driven, ulong partner) =>
        actor != 0 && actor == driven && asked != 0 && asked == partner;

    /// <summary>
    /// A window's amount after the drop, on top of what it already had. Null when the purse does not
    /// cover it, and then the coins stay on the cursor.
    /// </summary>
    public static uint? Added(uint already, uint held, uint purse) =>
        held != 0 && (ulong)already + held is var sum && sum <= purse ? (uint)sum : null;
}
