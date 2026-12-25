using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>Leaving a session the server or the network ended, and telling the player why.</summary>
public sealed partial class GameLoop
{
    /// <summary>A character's world state exists: from Enter World until <see cref="ResetWorldSession"/>.</summary>
    private bool _worldSessionHeld;
    private bool _sessionLossHandled;

    /// <summary>
    /// Called every frame while the link is down; acts once per loss. Clears what the character left
    /// behind, puts the login screen back, and makes sure its message is shown.
    /// </summary>
    private void LeaveLostSession()
    {
        if (_sessionLossHandled) return;
        _sessionLossHandled = true;
        _loginFailureDismissed = false;
        _charCreateOpen = false;
        CloseDeleteConfirm();
        CloseCharacterRename();
        ClearPinEntry();
        _characterLoginFailureMessage = null;
        _selectedChar = 0;
        _charSelectionRestored = false;
        if (!_worldSessionHeld) return;
        ResetWorldSession("world connection closed");
        RestoreGlueScenes();
        Console.WriteLine("[net] world session closed; back at the login screen");
    }

    /// <summary>The login dialog's words: the glue string for the failure, or its plain fallback.</summary>
    private string LoginFailureMessage() => _net switch
    {
        { Failure: { } notice } => GlueString(notice.Key, notice.Text),
        { } net => net.Status,
        _ => "",
    };

    /// <summary>What a crash report must leave out.</summary>
    internal IEnumerable<string?> LoginSecrets() =>
    [
        _config.Server.Account, _config.Server.Password, Settings.SavedAccountName,
        BufToString(_acctBuf), BufToString(_passBuf), .. _net?.LoginSecrets ?? [],
    ];

    /// <summary>Cancel on a waiting screen: back to character select when its session is still open,
    /// otherwise back to the login screen.</summary>
    private void LeaveConnecting()
    {
        if (_net is null || _net.CancelRealmSelection()) return;
        _net.Stop();
        Array.Clear(_passBuf);
    }

    /// <summary>The realm entered last is offered first next time. A realm fixed by the connection
    /// profile or the config is not the player's choice and is left out.</summary>
    private void RememberRealm()
    {
        if (_net is not { RealmName.Length: > 0 } net || !string.IsNullOrWhiteSpace(_config.Server.Realm) ||
            net.Realms.Count < 2 || Settings.LastRealm == net.RealmName) return;
        Settings.LastRealm = net.RealmName;
        net.RememberedRealm = net.RealmName;
        SettingsFile?.Save();
    }

    // --- red lines sent while the loading cover is up -----------------------------------------

    private readonly List<string> _heldServerLines = [];

    /// <summary>A server line on the red frame, kept back until the loading cover drops so it does
    /// not fade out unseen.</summary>
    private void ShowServerLine(string text)
    {
        if (_loadScreen is null && !_worldLoading && _worldEntryTransitionStage == 0) ShowUiError(text);
        else _heldServerLines.Add(text);
    }

    private void ReleaseHeldServerLines()
    {
        if (_heldServerLines.Count == 0 || _loadScreen is not null || _worldLoading ||
            !_worldLoadStarted || _worldEntryTransitionStage != 0) return;
        foreach (string text in _heldServerLines) ShowUiError(text);
        _heldServerLines.Clear();
    }

    private void ApplyTransferAborted(byte reason)
    {
        if (TransferAbortLaw.Message(reason) is { } message)
            AddChatMessage(InventoryGlobalString(message.Key, message.Fallback));
    }

    private string GlueString(string key, string fallback)
    {
        if (key.Length == 0) return fallback;
        EnsureCatalog();
        return _ccStrings?.Text(key, fallback) ?? fallback;
    }
}
