namespace MSUIClient.Engine.UI;

/// <summary>One ChatChannels.dbc row the character should have a number for, composed for where he
/// stands. Not eligible (Trade outside a capital) keeps the number and leaves the channel.</summary>
public readonly record struct ZoneChannelWant(uint RowId, string Name, bool Eligible);

/// <summary>One CMSG_JOIN_CHANNEL or CMSG_LEAVE_CHANNEL the walk asks for, in order.</summary>
public readonly record struct ChannelWireEdit(bool Join, string Name);

/// <summary>
/// The /1 ... /10 numbers. A zone channel owns its number by DBC row: a border renames it in place
/// and a row that cannot be used here is suspended, so a number never changes its meaning. A
/// custom channel takes the first free number and frees it when it is left.
/// </summary>
public sealed class ChannelSlotBook
{
    private sealed class Slot
    {
        public uint RowId;
        public bool Used;
        /// <summary>The next YOU_JOINED answers a rename, which prints "Changed Channel".</summary>
        public bool Renamed;
    }

    private readonly List<Slot> _slots = [];
    // Leaves the walk itself sent: the number to print, or silence for a rename.
    private readonly Dictionary<string, (int Number, bool Silent)> _walkLeaves =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The usable channels by number; null is a free or a suspended number.</summary>
    public List<string?> Names { get; } = [];

    /// <summary>The saved custom channels of this session have been asked for.</summary>
    public bool CustomRestored { get; set; }

    public void Clear()
    {
        _slots.Clear();
        Names.Clear();
        _walkLeaves.Clear();
        CustomRestored = false;
    }

    public bool HasRow(uint rowId) => IndexOfRow(rowId) >= 0;

    /// <summary>The DBC row a joined channel stands for; 0 for a custom channel.</summary>
    public uint RowOf(string name)
    {
        int number = ChatChannelLaw.NumberOf(Names, name);
        return number == 0 ? 0 : _slots[number - 1].RowId;
    }

    /// <summary>Brings the numbered zone channels to <paramref name="wanted"/> (DBC order).</summary>
    public List<ChannelWireEdit> Walk(IReadOnlyList<ZoneChannelWant> wanted)
    {
        var edits = new List<ChannelWireEdit>();
        foreach (ZoneChannelWant want in wanted)
        {
            int index = IndexOfRow(want.RowId);
            if (index < 0) index = Take(want.RowId);
            if (index < 0) continue;                       // all ten numbers are taken
            string? held = Names[index];
            if (!want.Eligible)
            {
                if (held is null) continue;
                _walkLeaves[held] = (index + 1, false);
                Names[index] = null;
                edits.Add(new(false, held));
                continue;
            }
            if (want.Name.Equals(held, StringComparison.OrdinalIgnoreCase)) continue;
            if (held is not null)
            {
                _walkLeaves[held] = (index + 1, true);
                edits.Add(new(false, held));
            }
            _slots[index].Renamed = held is not null;
            Names[index] = want.Name;
            edits.Add(new(true, want.Name));
        }
        return edits;
    }

    /// <summary>Gives a zone row's number back; the name to leave, if it was in use.</summary>
    public string? DropRow(uint rowId)
    {
        int index = IndexOfRow(rowId);
        if (index < 0) return null;
        string? held = Names[index];
        // In use, it keeps its number until YOU_LEFT has printed it.
        if (held is null) Free(index);
        return held;
    }

    /// <summary>YOU_JOINED: numbers a custom channel; true when the line is "Changed Channel".</summary>
    public bool Confirm(string name)
    {
        int number = ChatChannelLaw.NumberOf(Names, name);
        if (number == 0)
        {
            int index = Take(0);
            if (index >= 0) Names[index] = name;
            return false;
        }
        bool renamed = _slots[number - 1].Renamed;
        _slots[number - 1].Renamed = false;
        return renamed;
    }

    /// <summary>YOU_LEFT: the name to print, or null when the walk renamed the channel and the
    /// "Changed Channel" line says it all.</summary>
    public string? Leave(string name)
    {
        if (_walkLeaves.Remove(name, out (int Number, bool Silent) walk))
            return walk.Silent ? null : $"{walk.Number}. {name}";
        string display = ChatChannelLaw.DisplayName(Names, name);
        int number = ChatChannelLaw.NumberOf(Names, name);
        if (number != 0) Free(number - 1);
        return display;
    }

    /// <summary>NOT_MEMBER for a leave the walk sent (a refused join) needs no line.</summary>
    public bool WalkLeaveRefused(string name) => _walkLeaves.Remove(name);

    private int IndexOfRow(uint rowId) =>
        rowId == 0 ? -1 : _slots.FindIndex(slot => slot.Used && slot.RowId == rowId);

    private int Take(uint rowId)
    {
        int index = _slots.FindIndex(slot => !slot.Used);
        if (index < 0)
        {
            if (_slots.Count >= ChatChannelLaw.MaximumChannels) return -1;
            index = _slots.Count;
            _slots.Add(new Slot());
            Names.Add(null);
        }
        _slots[index].Used = true;
        _slots[index].RowId = rowId;
        _slots[index].Renamed = false;
        return index;
    }

    private void Free(int index)
    {
        _slots[index].Used = false;
        _slots[index].RowId = 0;
        _slots[index].Renamed = false;
        Names[index] = null;
    }
}
