using System.Diagnostics;
using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private enum LogoutDialogKind { None, Camp, Quit }

    private const string LogoutPopupId = "##msui-logout-countdown";
    private bool _logoutQuitting;
    private bool _logoutAwaitingResponse;
    private LogoutDialogKind _logoutDialog;
    private long _logoutDeadline;

    private bool LogoutUiActive => _logoutAwaitingResponse || _logoutDialog != LogoutDialogKind.None;

    private void SetLogoutDialog(LogoutDialogKind next)
    {
        bool wasVisible = _logoutDialog != LogoutDialogKind.None;
        bool willBeVisible = next != LogoutDialogKind.None;
        if (_logoutDialog == next) return;
        _logoutDialog = next;
        string cue = GameMenuUiLaw.PopupVisibilitySound(wasVisible, willBeVisible);
        if (cue.Length > 0) PlayUiSound(cue);
    }

    private void RequestLogout(bool quitting)
    {
        if (LogoutUiActive) return;
        _logoutQuitting = quitting;
        _settingsOpen = false;
        ImGui.CloseCurrentPopup();
        PlayUiSound(quitting ? "igMainMenuQuit" : "igMainMenuLogout");

        if (!quitting && CreatorInWorld)
        {
            _confirmLeaveCreator = true;
            return;
        }

        if (_net?.LogoutRequest() == true)
        {
            _logoutAwaitingResponse = true;
            Console.WriteLine($"[logout] requested (quitting={quitting}); awaiting SMSG_LOGOUT_RESPONSE");
            return;
        }

        // There is no character session to leave. Quit remains a local process action; Logout is
        // deliberately a no-op, matching the reference glue-screen behavior.
        _logoutQuitting = false;
        if (quitting) _quitRequested = true;
    }

    private void ApplyLogoutResponse(byte[] body)
    {
        LogoutResponse response = LogoutResponse.Parse(body);
        LogoutResponseAction action = LogoutUiLaw.Decide(response, _logoutQuitting);
        Console.WriteLine($"[logout] response reason={response.Reason} instant={response.Instant}; action={action}");
        switch (action)
        {
            case LogoutResponseAction.Refused:
                _logoutAwaitingResponse = false;
                _logoutQuitting = false;
                SetLogoutDialog(LogoutDialogKind.None);
                ShowUiError(LogoutUiLaw.RefusedText);
                break;
            case LogoutResponseAction.AwaitCompletion:
                // No popup. SMSG_LOGOUT_COMPLETE is already on its way.
                SetLogoutDialog(LogoutDialogKind.None);
                _logoutAwaitingResponse = true;
                break;
            case LogoutResponseAction.ShowCampCountdown:
            case LogoutResponseAction.ShowQuitCountdown:
                _logoutAwaitingResponse = false;
                SetLogoutDialog(action == LogoutResponseAction.ShowQuitCountdown
                    ? LogoutDialogKind.Quit
                    : LogoutDialogKind.Camp);
                _logoutDeadline = Stopwatch.GetTimestamp() +
                    (long)(LogoutUiLaw.CountdownSeconds * Stopwatch.Frequency);
                break;
        }
    }

    private void ApplyLogoutCancelAck()
    {
        _logoutAwaitingResponse = false;
        _logoutQuitting = false;
        SetLogoutDialog(LogoutDialogKind.None);
        _logoutDeadline = 0;
        Console.WriteLine("[logout] server cancelled countdown");
    }

    private void CancelLogoutCountdown()
    {
        if (_logoutDialog == LogoutDialogKind.None) return;
        SetLogoutDialog(LogoutDialogKind.None);
        _logoutDeadline = 0;
        _logoutAwaitingResponse = false;
        _logoutQuitting = false;
        _net?.LogoutCancel();
        Console.WriteLine("[logout] cancellation requested");
    }

    private bool TryCancelLogoutOnEscape()
    {
        if (_logoutDialog == LogoutDialogKind.None) return false;
        CancelLogoutCountdown();
        return true;
    }

    private void ApplyLogoutComplete()
    {
        bool quit = _logoutQuitting;
        _logoutAwaitingResponse = false;
        _logoutQuitting = false;
        SetLogoutDialog(LogoutDialogKind.None);
        _logoutDeadline = 0;
        Console.WriteLine($"[logout] complete (quitting={quit})");
        if (quit)
        {
            _quitRequested = true;
            return;
        }
        ReturnToCharacterSelectAfterLogout();
    }

    private void ReturnToCharacterSelectAfterLogout()
    {
        ResetWorldSession("logout returned to character select");
        RestoreGlueScenes();
    }

    /// <summary>
    /// Everything that belongs to one character's stay in the world. The clean logout and the
    /// dropped connection (GameLoop.SessionReset.cs) both leave through here, so the next login
    /// starts from the same state whichever way the last one ended.
    /// </summary>
    private void ResetWorldSession(string reason)
    {
        SaveCameraPoseForSession(forgetIdentity: true);
        ResetViewSubject();
        ResetVanillaClientControl();
        CancelRealPortalHandoff(reason);
        TearDownWorldContent();
        // The next character may stand anywhere on the same map; a kept centre would stream the
        // old character's surroundings around the new one.
        _residentCentre = null;
        _entities.Clear();
        _spellChainBeams?.Clear();
        ClearChatBubbles();
        _combat.Clear();
        ResetActionStores();
        ResetPetActionBar();
        ResetPetInfoRefresh();
        ResetPlayerAuras();
        ResetTargeting();
        ResetParty();
        ResetSuiControl();
        ResetCommanderState();
        ResetPlayerIdentitySession();
        ResetWeatherSession();
        ResetBattlefieldSession();
        ResetReputationSession();
        _forcedReactions.Clear();
        ResetCombatFeedback();
        ResetControlledHardLandingArc();
        ResetUiErrors();
        ResetSceneMedium();
        _heldServerLines.Clear();
        ResetPendingInventoryOps();
        ResetLoot();
        ResetGameObjects();
        ResetRestXp();
        ResetDeathRez();
        _deathAtLogin = true;
        _helpTicket = new();
        ResetMirrorTimers();
        ResetHearth();
        ResetTaxi();
        ResetSkillRankWatch();
        ResetGossip();
        ResetGossipPoi();
        ResetVendor();
        ResetTrade();
        ResetConfirms();
        ResetZoneChannels();
        ResetQuestSession(clearStatusStore: true);
        _tutorialFlags?.ResetSession();
        ResetMail();
        ResetAuction();
        ResetGuild();
        ResetTabard();
        ResetPetitions();
        ResetGuildEmblems();
        DiscardPendingNetApplicationState();
        _settingsOpen = false;
        _logoutAwaitingResponse = false;
        _logoutQuitting = false;
        SetLogoutDialog(LogoutDialogKind.None);
        _logoutDeadline = 0;
        _worldportAckPending = false;
        _pendingWorldportMapId = 0;
        _worldLoadStarted = false;
        _worldLoading = false;
        _worldLoadingMapId = null;
        _worldLoadedOnce = false;
        _worldShown = false;
        _loadPhase = WorldLoadPhase.Done;
        _loadScreen?.Dispose();
        _loadScreen = null;
        _loadScreenMapId = null;
        _gameTip = null;
        _worldSessionHeld = false;
        if (_character is not null) _character.Enabled = false;
    }

    /// <summary>The entry hand-off consumes the booth avatar and disposes both glue scenes. Leaving
    /// the world recreates them so login and character select have their native backgrounds.</summary>
    private void RestoreGlueScenes()
    {
        if (_glue is null && _gl is not null && _mpq is not null)
        {
            try { _glue = new GlueScene(_gl, _mpq, _config); }
            catch (Exception ex) { Console.WriteLine($"[logout] login scene recreation failed: {ex.Message}"); }
        }
        _booth?.Dispose();
        _booth = null;
        try
        {
            if (_gl is not null && _mpq is not null)
                _booth = new GlueBooth(_gl, _mpq, _config, _assetWorkers, _uploads);
        }
        catch (Exception ex) { Console.WriteLine($"[logout] booth recreation failed: {ex.Message}"); }
        _selectedChar = 0;
        _charSelectionRestored = false;
    }

    private void DrawLogoutModal()
    {
        if (_logoutDialog == LogoutDialogKind.None || _skin is null) return;

        float remaining = (float)(Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), _logoutDeadline).TotalSeconds);
        if (remaining <= 0f)
        {
            // The local timeout only narrates the server's timer. It must never manufacture a
            // completion or send a cancellation after reaching zero.
            SetLogoutDialog(LogoutDialogKind.None);
            _logoutDeadline = 0;
            _logoutAwaitingResponse = true;
            return;
        }

        float s = GameplayUiScale();
        Vector2 display = ImGui.GetIO().DisplaySize;
        Vector2 size = LogoutUiLaw.FrameSize(s);
        Vector2 origin = LogoutUiLaw.FrameOrigin(display, s);
        ImGui.SetNextWindowPos(origin, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.SetNextWindowBgAlpha(0f);
        ImGui.SetNextWindowFocus();
        ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoNav;
        if (!ImGui.Begin(LogoutPopupId, flags)) { ImGui.End(); return; }

        ImDrawListPtr dl = ImGui.GetWindowDrawList();
        dl.PushClipRectFullScreen();
        _skin.DrawBackdrop(dl, origin, origin + size, WowSkin.Dialog);
        dl.PopClipRect();
        bool quitting = _logoutDialog == LogoutDialogKind.Quit;
        GameText.DrawCentered(dl, "GameFontNormal",
            LogoutUiLaw.CountdownText(quitting, remaining),
            LogoutUiLaw.CountdownTextCenter(origin, s), s);

        LogoutUiLaw.LogicalRect primaryRect = LogoutUiLaw.PrimaryButton(quitting);
        bool primary = DrawLogoutPopupButton(dl, quitting ? "Exit now" : "Cancel",
            primaryRect.ScaledMin(origin, s), primaryRect.ScaledSize(s), s, "primary");
        bool cancel = quitting && DrawLogoutPopupButton(dl, "Cancel",
            LogoutUiLaw.QuitCancel.ScaledMin(origin, s),
            LogoutUiLaw.QuitCancel.ScaledSize(s), s, "cancel");
        ImGui.End();

        if (primary)
        {
            if (quitting)
            {
                SetLogoutDialog(LogoutDialogKind.None);
                _logoutDeadline = 0;
                _quitRequested = true;
            }
            else CancelLogoutCountdown();
        }
        else if (cancel) CancelLogoutCountdown();
    }

    private bool DrawLogoutPopupButton(ImDrawListPtr dl, string caption, Vector2 at,
        Vector2 size, float s, string id)
    {
        ImGui.SetCursorScreenPos(at);
        bool clicked = ImGui.InvisibleButton($"##logout-{id}", size);
        bool held = ImGui.IsItemActive();
        bool hovered = ImGui.IsItemHovered();
        uint art = _skin!.TextureHandle(held ? "dialog.button.down" : "dialog.button.up");
        if (art != 0) dl.AddImage((nint)art, at, at + size,
            LogoutUiLaw.ButtonUvMin, LogoutUiLaw.ButtonUvMax);
        if (hovered)
        {
            uint hi = _skin.TextureHandle("dialog.button.hi");
            if (hi != 0) dl.AddImage((nint)hi, at, at + size,
                LogoutUiLaw.ButtonUvMin, LogoutUiLaw.ButtonUvMax);
        }
        GameText.DrawCentered(dl, hovered ? "DialogButtonHighlightText" : "DialogButtonNormalText",
            caption, at + size * .5f, s);
        return clicked;
    }
}
