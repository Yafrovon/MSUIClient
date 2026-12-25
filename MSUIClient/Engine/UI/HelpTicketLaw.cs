using System.Text;

namespace MSUIClient.Engine.UI;

/// <summary>What the server's GM ticket answers mean, and the text one ticket may carry.</summary>
public static class HelpTicketLaw
{
    public const uint HasText = 6;
    public const uint Created = 2, Updated = 4, Deleted = 9;
    public const int MaxTextBytes = 1999;
    public const uint StuckSpell = 7355;
    public const string QueueDisabledKey = "HELP_TICKET_QUEUE_DISABLED";
    public const string QueueDisabledFallback = "GM tickets are switched off.";

    /// <summary>An answer in words. Success has no 1.12 string (the window just closed), so those
    /// three are ours and carry no key; the rest are errors.</summary>
    public readonly record struct Answer(string? Key, string Text, bool AskAgain = false)
    {
        public bool Failed => Key is not null;
    }

    public static Answer Write(uint result) => result switch
    {
        Created => new(null, "Your ticket has been sent.", AskAgain: true),
        Updated => new(null, "Your ticket has been changed.", AskAgain: true),
        1 => new("ERR_TICKET_ALREADY_EXISTS", "You have a GM ticket already.", AskAgain: true),
        5 => new("ERR_TICKET_UPDATE_ERROR", "The GM ticket could not be changed.", AskAgain: true),
        _ => new("ERR_TICKET_CREATE_ERROR", "The GM ticket could not be made."),
    };

    public static Answer Delete(uint result) => result == Deleted
        ? new(null, "Your ticket has been withdrawn.")
        : new("ERR_TICKET_DB_ERROR", "The GM ticket could not be read.", AskAgain: true);

    /// <summary>The most of a text that fits a ticket, never half a character.</summary>
    public static string Cut(string text)
    {
        if (Encoding.UTF8.GetByteCount(text) <= MaxTextBytes) return text;
        int bytes = 0, length = 0;
        foreach (Rune rune in text.EnumerateRunes())
        {
            if ((bytes += rune.Utf8SequenceLength) > MaxTextBytes) break;
            length += rune.Utf16SequenceLength;
        }
        return text[..length];
    }
}

/// <summary>The one ticket a character may have, and the text being written for it.</summary>
public sealed class HelpTicket
{
    private string _saved = "", _sent = "";

    public string Text = "";
    public byte Category = 1;
    public bool Open { get; private set; }
    public bool QueueOpen { get; private set; } = true;
    public bool Unsaved => Text != _saved;

    public void ApplyStatus(uint status) => QueueOpen = status != 0;

    /// <summary>The server's copy. It never replaces words the player has not sent yet.</summary>
    public void ApplyTicket(string? text, byte category)
    {
        bool unsaved = Unsaved;
        Open = text is not null;
        _saved = text ?? "";
        if (unsaved) return;
        Text = _saved;
        if (text is not null) Category = category;
    }

    /// <summary>The text to send; an open ticket takes it as a change, otherwise it is a new one.</summary>
    public string Submit() => _sent = Text = HelpTicketLaw.Cut(Text);

    public HelpTicketLaw.Answer ApplyWritten(uint result)
    {
        if (result is HelpTicketLaw.Created or HelpTicketLaw.Updated) (Open, _saved) = (true, _sent);
        if (result == 1) Open = true;
        return HelpTicketLaw.Write(result);
    }

    public HelpTicketLaw.Answer ApplyDeleted(uint result)
    {
        if (result == HelpTicketLaw.Deleted) (Open, _saved, Text) = (false, "", "");
        return HelpTicketLaw.Delete(result);
    }
}
