using System.Numerics;

namespace MSUIClient.Engine.UI;

/// <summary>
/// What each chat tab has written. As in 1.12 a line goes to every tab whose filter shows it when
/// it arrives, and each tab forgets its own oldest line, so a raid's combat log never pushes a
/// whisper out of the General tab.
/// </summary>
public sealed class ChatHistory(int tabs, int capacity)
{
    private sealed class Line(string text, ChatFrameLaw.MsgType type)
    {
        public readonly string Text = text;
        public readonly ChatFrameLaw.MsgType Type = type;
        public IReadOnlyList<UiTextMarkupLine>? Rows;
        public uint Color;
        public float Scale, Width;
    }

    private readonly Queue<Line>[] _tabs = NewTabs(tabs, capacity);
    private readonly int[] _unseen = new int[tabs];

    private static Queue<Line>[] NewTabs(int tabs, int capacity)
    {
        var made = new Queue<Line>[tabs];
        for (int i = 0; i < tabs; i++) made[i] = new(capacity);
        return made;
    }

    public int Tabs => _tabs.Length;
    public int Count(int tab) => _tabs[tab].Count;
    public IEnumerable<string> Texts(int tab) => _tabs[tab].Select(line => line.Text);

    public void Clear(int tab)
    {
        _tabs[tab].Clear();
        _unseen[tab] = 0;
    }

    public void Add(string text, ChatFrameLaw.MsgType type, Func<ChatFrameLaw.MsgType, int, bool> visible)
    {
        Line? line = null;
        for (int tab = 0; tab < _tabs.Length; tab++)
        {
            if (!visible(type, tab)) continue;
            Queue<Line> lines = _tabs[tab];
            if (lines.Count == capacity) lines.Dequeue();
            lines.Enqueue(line ??= new(text, type));
            _unseen[tab]++;
        }
    }

    /// <summary>The tab's wrapped rows, oldest first, into <paramref name="rows"/>; returns how
    /// many of them came since the tab was last read. A line is wrapped once and again only when
    /// its colour, the text size or the width changes.</summary>
    public int Rows(int tab, float scale, float width, Func<ChatFrameLaw.MsgType, bool> visible,
        Func<ChatFrameLaw.MsgType, uint> color, Func<string, float> measure,
        List<UiTextMarkupLine> rows)
    {
        rows.Clear();
        Queue<Line> lines = _tabs[tab];
        int firstNew = lines.Count - Math.Min(_unseen[tab], lines.Count), index = 0, seen = -1;
        _unseen[tab] = 0;
        foreach (Line line in lines)
        {
            if (index++ == firstNew) seen = rows.Count;
            if (!visible(line.Type)) continue;
            uint tint = color(line.Type);
            if (line.Rows is null || line.Color != tint || line.Scale != scale || line.Width != width)
            {
                line.Rows = UiTextMarkupLaw.Wrap(line.Text, Unpack(tint), measure, width);
                (line.Color, line.Scale, line.Width) = (tint, scale, width);
            }
            rows.AddRange(line.Rows);
        }
        return seen < 0 ? 0 : rows.Count - seen;
    }

    private static Vector4 Unpack(uint abgr) => new(
        (abgr & 0xff) / 255f, (abgr >> 8 & 0xff) / 255f, (abgr >> 16 & 0xff) / 255f, (abgr >> 24) / 255f);
}
