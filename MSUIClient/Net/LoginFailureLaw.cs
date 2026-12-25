using System.Net.Sockets;

namespace MSUIClient.Net;

/// <summary>Why a session ended, for the player: a GlueStrings key plus plain words for when the
/// player's archives do not carry that key.</summary>
public readonly record struct LoginNotice(string Key, string Text);

/// <summary>
/// Turns a refused logon or a broken link into the glue string stock shows for it. The technical
/// text still goes to the console log; this is only what the login dialog says.
/// </summary>
public static class LoginFailureLaw
{
    public static readonly LoginNotice Disconnected =
        new("DISCONNECTED", "Disconnected from server");
    public static readonly LoginNotice EnterWorldTimedOut =
        new("", "The world server did not answer. Please try again.");
    public static readonly LoginNotice WardenDisconnect =
        new("", "The server closed the connection. It uses the Warden anticheat, which this client cannot answer.");
    public static readonly LoginNotice RealmListEmpty = new("REALM_LIST_INVALID", "The realm list is empty.");
    public static readonly LoginNotice RealmListFailed =
        new("REALM_LIST_FAILED", "The realm list could not be loaded.");

    /// <summary>realmd result bytes (vmangos AuthCodes.h).</summary>
    public static LoginNotice Realm(byte code, bool pinAsked = false) => code switch
    {
        0x03 => new("LOGIN_BANNED", "This account has been closed."),
        0x04 or 0x05 => pinAsked
            ? new("LOGIN_UNKNOWN_ACCOUNT_PIN", "Wrong account name, password or PIN.")
            : new("LOGIN_UNKNOWN_ACCOUNT", "Wrong account name or password."),
        0x06 => new("LOGIN_ALREADYONLINE", "This account is already logged in."),
        0x07 => new("LOGIN_NOTIME", "This account has no game time left."),
        0x08 => new("LOGIN_DBBUSY", "The login server is busy. Please try again later."),
        0x09 or 0x0A => new("LOGIN_BADVERSION", "The server does not accept this game version."),
        0x0C => new("LOGIN_SUSPENDED", "This account is suspended."),
        0x0F => new("LOGIN_PARENTALCONTROL", "Parental controls block this account."),
        _ => new("LOGIN_FAILED", "Unable to connect"),
    };

    /// <summary>SMSG_AUTH_RESPONSE result bytes. 0x0C is success and 0x1B is the queue.</summary>
    public static LoginNotice World(byte code) => code switch
    {
        0x0E => new("AUTH_REJECT", "The world server refused the login."),
        0x0F => new("AUTH_BAD_SERVER_PROOF", "The server is not valid."),
        0x10 => new("AUTH_UNAVAILABLE", "The world server is unavailable. Please try again later."),
        0x11 => new("AUTH_SYSTEM_ERROR", "The world server reported an error."),
        0x12 => new("AUTH_BILLING_ERROR", "The billing system reported an error."),
        0x13 => new("AUTH_BILLING_EXPIRED", "This account's billing has expired."),
        0x14 => new("AUTH_VERSION_MISMATCH", "Wrong client version"),
        0x15 => new("AUTH_UNKNOWN_ACCOUNT", "Unknown account"),
        0x16 => new("AUTH_INCORRECT_PASSWORD", "Incorrect password"),
        0x17 => new("AUTH_SESSION_EXPIRED", "The session has expired."),
        0x18 => new("AUTH_SERVER_SHUTTING_DOWN", "The server is shutting down."),
        0x19 => new("AUTH_ALREADY_LOGGING_IN", "This account is already logging in."),
        0x1A => new("AUTH_LOGIN_SERVER_NOT_FOUND", "Invalid login server"),
        0x1C => new("AUTH_BANNED", "This account is banned."),
        0x1D => new("AUTH_ALREADY_ONLINE", "This character is still logged on."),
        0x1E => new("AUTH_NO_TIME", "This account has no game time left."),
        0x1F => new("AUTH_DB_BUSY", "The session has timed out. Please try again later."),
        0x20 => new("AUTH_SUSPENDED", "This account is suspended."),
        0x21 => new("AUTH_PARENTAL_CONTROL", "Parental controls block this account."),
        _ => new("AUTH_FAILED", "Authentication failed"),
    };

    /// <param name="stage">The state the session was in when it broke.</param>
    public static LoginNotice Describe(Exception error, NetState stage, bool wardenAsked = false,
        bool pinAsked = false)
    {
        Exception cause = error is AggregateException { InnerException: { } inner } ? inner : error;
        switch (cause)
        {
            case AuthRejectException realm: return Realm(realm.Code, pinAsked);
            case WorldAuthException world: return World(world.Result);
        }
        if (wardenAsked) return WardenDisconnect;
        return stage switch
        {
            NetState.ConnectingRealm or NetState.PinEntry => new("LOGIN_FAILED", "Unable to connect"),
            NetState.ConnectingWorld when cause is not EndOfStreamException =>
                new("RESPONSE_FAILED_TO_CONNECT", "The world server could not be reached."),
            NetState.EnteringWorld when TimedOut(cause) => EnterWorldTimedOut,
            _ => Disconnected,
        };
    }

    private static bool TimedOut(Exception error) => error is TimeoutException ||
        error is SocketException { SocketErrorCode: SocketError.TimedOut } ||
        error.InnerException is SocketException { SocketErrorCode: SocketError.TimedOut };
}
