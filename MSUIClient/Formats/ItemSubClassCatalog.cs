namespace MSUIClient.Formats;

/// <summary>
/// Build-5875 ItemSubClass.dbc header vocabulary. TradeSkillFrame groups recipes by the
/// created item's (class, subclass) and names each group verbose-first, display-name fallback.
/// </summary>
public sealed class ItemSubClassCatalog
{
    public const string MpqPath = @"DBFilesClient\ItemSubClass.dbc";
    private readonly Dictionary<(uint Class, uint Subclass), string> _names = new();
    private readonly Dictionary<(uint Class, uint Subclass), string> _displayNames = new();
    private readonly Dictionary<(uint Class, uint Subclass), ItemSubClassTooltipInfo> _tooltip = [];
    private readonly Dictionary<(uint Class, uint Subclass), uint> _displayFlags = [];
    private readonly List<(uint Class, uint Subclass)> _order = [];
    private readonly Dictionary<(uint Class, uint Mask), string> _maskNames = [];

    /// <summary>
    /// ItemSubClass.dbc DisplayFlags bit 0x2: this subclass is NOT offered in the auction
    /// house filter. Every row carrying it is an obsolete or unused subclass (Spear, the
    /// OBSOLETE quivers/bolts/wands, Engineering Bag); every buyable one has it clear.
    /// </summary>
    public bool HiddenFromAuctions(uint itemClass, uint subclass) =>
        (_displayFlags.GetValueOrDefault((itemClass, subclass), 0u) & 0x2) != 0;

    /// <summary>The subclasses of one class in DBC file order.</summary>
    public IEnumerable<uint> SubclassesOf(uint itemClass)
    {
        foreach ((uint Class, uint Subclass) key in _order)
            if (key.Class == itemClass) yield return key.Subclass;
    }

    public string Name(uint itemClass, uint subclass) =>
        _names.GetValueOrDefault((itemClass, subclass), "");

    public string DisplayName(uint itemClass, uint subclass) =>
        _displayNames.GetValueOrDefault((itemClass, subclass), "");

    /// <summary>
    /// The words of a spell's "Requires ..." line: the name ItemSubClassMask.dbc gives the exact
    /// mask ("Melee Weapon"), else the names of the subclasses in it. Null for an empty mask.
    /// </summary>
    public string? RequirementName(uint itemClass, uint mask)
    {
        if (_maskNames.TryGetValue((itemClass, mask), out string? group)) return group;
        string joined = string.Join(", ", _order
            .Where(key => key.Class == itemClass && key.Subclass < 32 &&
                (mask & (1u << (int)key.Subclass)) != 0)
            .Select(key => Name(key.Class, key.Subclass)).Where(name => name.Length > 0));
        return joined.Length == 0 ? null : joined;
    }

    public ItemSubClassTooltipInfo TooltipInfo(uint itemClass, uint subclass) =>
        _tooltip.GetValueOrDefault((itemClass, subclass));

    public static ItemSubClassCatalog? Load(MpqMount mpq)
    {
        byte[]? bytes = mpq.ReadFile(MpqPath);
        DbcFile? dbc = bytes is null ? null : DbcFile.Parse(bytes);
        if (dbc is null || dbc.FieldCount < 28) return null;
        var result = new ItemSubClassCatalog();
        // ItemSubClassMask.dbc: [0]=class, [1]=subclass mask, [2]=localized name.
        if (mpq.ReadFile(@"DBFilesClient\ItemSubClassMask.dbc") is { } maskBytes &&
            DbcFile.Parse(maskBytes) is { FieldCount: >= 3 } masks)
            for (int row = 0; row < masks.RecordCount; row++)
                result._maskNames[(masks.GetUInt(row, 0), masks.GetUInt(row, 1))] =
                    masks.GetLocalizedString(row, 2);
        for (int row = 0; row < dbc.RecordCount; row++)
        {
            uint itemClass = dbc.GetUInt(row, 0), subclass = dbc.GetUInt(row, 1);
            string display = dbc.GetLocalizedString(row, 10);
            string verbose = dbc.GetLocalizedString(row, 19);
            string name = string.IsNullOrWhiteSpace(verbose) ? display : verbose;
            int prerequisite = dbc.GetInt(row, 2);
            int postrequisite = dbc.GetInt(row, 3);
            int alternative = prerequisite != -1 ? prerequisite : postrequisite;
            result._tooltip[(itemClass, subclass)] = new(
                alternative >= 0 ? (uint)alternative : null,
                (dbc.GetUInt(row, 5) & 1) != 0);
            result._displayFlags[(itemClass, subclass)] = dbc.GetUInt(row, 5);
            result._order.Add((itemClass, subclass));
            if (!string.IsNullOrWhiteSpace(display))
                result._displayNames[(itemClass, subclass)] = display;
            if (!string.IsNullOrWhiteSpace(name))
                result._names[(itemClass, subclass)] = name;
        }
        return result;
    }
}

public readonly record struct ItemSubClassTooltipInfo(
    uint? ProficiencyAlternative,
    bool HidesDisplayName);
