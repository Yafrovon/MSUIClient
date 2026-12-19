namespace MSUIClient.Creator.Voice;

// Each transcript update replaces the hypothesis for ONE unsent turn. The
// recognizer may revise words. Neither silence nor Stop submits anything.
public sealed class VoiceDraft
{
    public const int Limit = 1024;
    public sealed record Turn(long Id, string Text);
    public long Id { get; private set; } = 1;
    public long Revision { get; private set; }
    public bool Active { get; private set; }
    public string Text { get; private set; } = "";

    public void Start() => Active = true;
    public void Stop()
    {
        Active = false;
        Id++; // reject late packets, retain unsent words for editing
        Revision = 0;
    }

    public bool Replace(long id, string text) => Replace(id, Revision + 1, text);

    public bool Replace(long id, long revision, string text)
    {
        if (!Active || id != Id || revision <= Revision || text.Length > Limit) return false;
        Revision = revision;
        Text = text;
        return true;
    }

    public void Clear()
    {
        Text = "";
        Id++;
        Revision = 0;
    }

    public Turn? Submit()
    {
        if (!Active || string.IsNullOrWhiteSpace(Text)) return null;
        var turn = new Turn(Id, Text.Trim());
        Clear();
        return turn;
    }
}
