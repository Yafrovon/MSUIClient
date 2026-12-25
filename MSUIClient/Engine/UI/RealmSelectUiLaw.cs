using System.Text;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient.Engine.UI;

public static class RealmSelectUiLaw
{
    public const int PageSize = 10;
    public const string CategoriesPath = @"DBFilesClient\Cfg_Categories.dbc";
    public static int LastPage(int count, int pageSize = PageSize) => Math.Max(0, (count - 1) / pageSize);

    /// <summary>Realm types carry two rules, fighting and roleplaying, as Cfg_Configs.dbc lists them.</summary>
    public static string TypeName(uint type) => type switch
    {
        1 or 3 or 5 or 10 => "PvP", 6 or 7 => "RP", 8 => "RP-PvP", _ => "Normal"
    };

    public static bool IsPvp(uint type) => TypeName(type) is "PvP" or "RP-PvP";

    /// <summary>The middle of the listed populations and how far from it counts as low or high.</summary>
    public static (double Mean, double Spread) PopulationBand(IReadOnlyList<RealmInfo> realms)
    {
        if (realms.Count <= 1) return (1.0, 0.0);
        double mean = realms.Average(r => (double)r.Population);
        double variance = realms.Sum(r => (r.Population - mean) * (r.Population - mean)) / (realms.Count - 1);
        return (mean, Math.Sqrt(variance) * 0.6);
    }

    /// <summary>GlueStrings key and English fallback of the Population column.</summary>
    public static (string Key, string Fallback) Status(RealmInfo realm, (double Mean, double Spread) band)
    {
        if (!realm.CanSelect) return ("REALM_DOWN", "Offline");
        if ((realm.Flags & 0x20) != 0) return ("LOAD_RECOMMENDED", "Recommended");
        if ((realm.Flags & 0x40) != 0) return ("LOAD_NEW", "New");
        if ((realm.Flags & 0x80) != 0) return ("LOAD_FULL", "Full");
        if (realm.Population < band.Mean - band.Spread) return ("LOAD_LOW", "Low");
        if (realm.Population > band.Mean + band.Spread) return ("LOAD_HIGH", "High");
        return ("LOAD_MEDIUM", "Medium");
    }

    /// <summary>A realm name without colour codes or control characters.</summary>
    public static string CleanName(string name)
    {
        var clean = new StringBuilder(name.Length);
        for (int i = 0; i < name.Length; i++)
        {
            if (name[i] == '|' && i + 1 < name.Length)
            {
                if (name[i + 1] is 'c' or 'C' && i + 9 < name.Length &&
                    name.AsSpan(i + 2, 8).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0) { i += 9; continue; }
                if (name[i + 1] is 'r' or 'R') { i++; continue; }
            }
            if (!char.IsControl(name[i])) clean.Append(name[i]);
        }
        return clean.ToString().Trim();
    }

    /// <summary>The categories that hold realms, in number order. One category needs no tabs.</summary>
    public static byte[] Categories(IReadOnlyList<RealmInfo> realms) =>
        realms.Select(r => r.Category).Distinct().Order().ToArray();

    /// <summary>Names from Cfg_Categories.dbc (id, region, name). Ids repeat between regions; the
    /// English client's region is 1 and wins.</summary>
    public static IReadOnlyDictionary<byte, string> CategoryNames(byte[]? categoriesDbc)
    {
        var names = new Dictionary<byte, string>();
        if (categoriesDbc is null || DbcFile.Parse(categoriesDbc) is not { FieldCount: >= 10 } dbc) return names;
        foreach (bool home in (bool[])[true, false])
            for (int row = 0; row < dbc.RecordCount; row++)
                if (dbc.GetUInt(row, 1) == 1 == home && dbc.GetUInt(row, 0) <= byte.MaxValue &&
                    dbc.GetLocalizedString(row, 2) is { Length: > 0 } name)
                    names.TryAdd((byte)dbc.GetUInt(row, 0), name);
        return names;
    }
}
