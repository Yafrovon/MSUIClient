using MSUIClient.Formats;
using System.Numerics;
using MSUIClient.Net;

namespace MSUIClient.Engine.UI;

/// <summary>Build-5875 WorldStateFrame dimensions and Core 1.12 score columns.</summary>
public static class BattlefieldScoreUiLaw
{
    public const int VisibleRows = 22;
    public const float Height = 512;
    public static int ObjectiveCount(uint map) => map switch { 30 => 7, 489 or 529 => 2, _ => 0 };
    public static float Width(int objectives, int rows) => 530 + 77 * Math.Clamp(objectives, 0, 7) + (rows > VisibleRows ? 37 : 0);
    // Native center panels preserve their own anchors (SetCenterFrame skipSetPoint=1).
    public static Vector2 Origin(Vector2 display, float width, float scale) =>
        new((display.X - width * scale) * .5f + 55 * scale, (display.Y - Height * scale) * .5f);
    public static string WinnerText(byte? winner) => winner switch { 0 => "Horde Wins!", 1 => "Alliance Wins!", 2 => "Battle concluded", _ => "Battleground Scores" };
    public static string[] ObjectiveNames(uint map) => map switch
    {
        30 => ["Graveyards Assaulted", "Graveyards Defended", "Towers Assaulted", "Towers Defended", "Mines Taken", "Lieutenants Killed", "NPCs Summoned"],
        489 => ["Flag Captures", "Flag Returns"],
        529 => ["Bases Assaulted", "Bases Defended"],
        _ => [],
    };
    // Preserve authored record order: AV IDs are deliberately not numerically sorted.
    public static IReadOnlyList<WorldStateUiRow> ObjectiveColumns(WorldStateUiCatalog? catalog, uint map) =>
        catalog?.Rows.Where(row => row.Type == 2 && row.Map == map && row.Area == 0 &&
            row.Faction is 0 or -1 && row.StateVariable == 0).Take(7).ToArray() ?? [];

    public readonly record struct ObjectiveCell(string Text, string Icon);
    public static ObjectiveCell ObjectiveValue(WorldStateUiRow? column, uint value, RaceTeam? rowTeam,
        string countTemplate = "x %d")
    {
        string number = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (column is null || column.Icon.Length == 0) return new(number, "");
        if (value == 0) return new("", "");
        // A name query can still be outstanding. Keep the number visible without inventing a faction.
        if (rowTeam is not (RaceTeam.Horde or RaceTeam.Alliance)) return new(number, "");
        return new(countTemplate.Replace("%d", number, StringComparison.Ordinal),
            column.Icon + (rowTeam == RaceTeam.Horde ? "0" : "1"));
    }
    // ── Order, sides and names ──────────────────────────────────────────────────────────────

    /// <summary>The columns a click sorts by; an objective column is Objective plus its index.</summary>
    public const int ByStanding = -1, ByName = 0, ByKillingBlows = 1, ByDeaths = 2,
        ByHonorableKills = 3, ByBonusHonor = 4, Objective = 5;

    public readonly record struct Sort(int Column, bool Reversed)
    {
        public static readonly Sort Standing = new(ByStanding, false);
        public Sort Click(int column) => new(column, column == Column && !Reversed);
    }

    /// <summary>The rows of one side (null: both) in order. The board opens in 1.12's standing:
    /// killing blows, then fewer deaths, then honor, then name. A column puts its highest numbers
    /// first, names from A, and leaves its ties in that standing; reversed turns the column only.</summary>
    public static BattlefieldScoreRow[] Order(IEnumerable<BattlefieldScoreRow> rows, Sort sort,
        RaceTeam? side, Func<ulong, RaceTeam?> team, Func<ulong, string> name)
    {
        int Names(BattlefieldScoreRow a, BattlefieldScoreRow b) =>
            GuildRosterSortLaw.CompareResolved(name(a.Guid), name(b.Guid));
        int Standing(BattlefieldScoreRow a, BattlefieldScoreRow b)
        {
            int order = b.KillingBlows.CompareTo(a.KillingBlows);
            if (order == 0) order = a.Deaths.CompareTo(b.Deaths);
            if (order == 0) order = b.BonusHonor.CompareTo(a.BonusHonor);
            return order == 0 ? Names(a, b) : order;
        }
        uint Value(BattlefieldScoreRow row) => sort.Column switch
        {
            ByKillingBlows => row.KillingBlows,
            ByDeaths => row.Deaths,
            ByHonorableKills => row.HonorableKills,
            ByBonusHonor => row.BonusHonor,
            >= Objective when sort.Column - Objective < row.Objectives.Count =>
                row.Objectives[sort.Column - Objective],
            _ => 0,
        };
        return rows.Where(row => side is null || team(row.Guid) == side)
            .Order(Comparer<BattlefieldScoreRow>.Create((a, b) =>
            {
                int order = sort.Column == ByName ? Names(a, b) : Value(b).CompareTo(Value(a));
                return order == 0 ? Standing(a, b) : sort.Reversed ? -order : order;
            })).ToArray();
    }

    /// <summary>1.12 colours a name by its side and the reader's own gold (ImGui ABGR).</summary>
    public static uint NameColor(RaceTeam? team, bool self) => self ? 0xff00d1ffu : team switch
    {
        RaceTeam.Horde => 0xff1a1affu,
        RaceTeam.Alliance => 0xfff0ad00u,
        _ => 0xffffffffu,
    };

    public static readonly (string Key, string Text, RaceTeam? Side)[] Sides =
    [
        ("ALL", "All", null),
        ("FACTION_ALLIANCE", "Alliance", RaceTeam.Alliance),
        ("FACTION_HORDE", "Horde", RaceTeam.Horde),
    ];

    public static int ClampScroll(int scroll, int rows) => Math.Clamp(scroll, 0, Math.Max(0, rows - VisibleRows));
}
