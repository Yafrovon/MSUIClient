namespace MSUIClient.Net;

/// <summary>
/// SMSG_TRANSFER_ABORTED reasons that say something to the player. Any other reason only stops the
/// transfer, which is also how the server cancels one silently.
/// </summary>
public static class TransferAbortLaw
{
    public static (string Key, string Fallback)? Message(byte reason) => reason switch
    {
        1 => ("TRANSFER_ABORT_MAX_PLAYERS", "The instance is full."),
        2 => ("TRANSFER_ABORT_NOT_FOUND", "The instance could not be found."),
        3 => ("TRANSFER_ABORT_TOO_MANY_INSTANCES", "You have entered too many instances recently."),
        5 => ("TRANSFER_ABORT_ZONE_IN_COMBAT", "You cannot enter while an encounter is in progress."),
        _ => null,
    };
}
