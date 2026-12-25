using ImGuiNET;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Net;
using Silk.NET.Input;

namespace MSUIClient;

/// <summary>The 1.12 key commands that are one press and one call, and the names keys are shown by.</summary>
public sealed partial class GameLoop
{
    private ulong _lastHostileTarget;
    private string _lastToldTarget = "";

    private static readonly GameBinding[] StockCommands =
    [
        GameBinding.ActionPage1, GameBinding.ActionPage2, GameBinding.ActionPage3,
        GameBinding.ActionPage4, GameBinding.ActionPage5, GameBinding.ActionPage6,
        GameBinding.NextActionPage, GameBinding.PreviousActionPage,
        GameBinding.TargetNearestFriend, GameBinding.TargetPreviousFriend,
        GameBinding.TargetLastHostile, GameBinding.AssistTarget, GameBinding.ReplyToLastTold,
        GameBinding.ToggleBag1, GameBinding.ToggleBag2, GameBinding.ToggleBag3, GameBinding.ToggleBag4,
        GameBinding.ToggleKeyring, GameBinding.OpenReputation, GameBinding.OpenHonor,
        GameBinding.OpenPetPage, GameBinding.OpenRaidInfo, GameBinding.ToggleBattlefieldScores,
        GameBinding.ToggleFramerate,
    ];

    private void UpdateStockCommandBindings(bool typing)
    {
        if (_selectionGuid != 0 && _selectionGuid != _lastHostileTarget &&
            _entities.TryGet(_selectionGuid, out WorldEntity target) && CanAttack(target))
            _lastHostileTarget = _selectionGuid;
        _window.SteerHeld = !typing && !_freeView && BindingDown(GameBinding.MoveAndSteer);
        foreach (GameBinding command in StockCommands)
            if (BindingPressedEdge(command, typing) && _net is { IsInWorld: true })
                FireStockCommand(command);
    }

    private void FireStockCommand(GameBinding command)
    {
        switch (command)
        {
            // Shift and a number selects a control group in the Command View; the bar turns only
            // while a body is driven.
            case >= GameBinding.ActionPage1 and <= GameBinding.ActionPage6 when !_freeView:
                ChangeActionPage((int)command - (int)GameBinding.ActionPage1 + 1 - _actionPage);
                break;
            case GameBinding.NextActionPage when !_freeView: ChangeActionPage(1); break;
            case GameBinding.PreviousActionPage when !_freeView: ChangeActionPage(-1); break;
            case GameBinding.TargetNearestFriend: CycleEnemyTarget(reverse: false, friends: true); break;
            case GameBinding.TargetPreviousFriend: CycleEnemyTarget(reverse: true, friends: true); break;
            case GameBinding.TargetLastHostile:
                if (_entities.TryGet(_lastHostileTarget, out WorldEntity hostile) && !hostile.IsDead)
                    CommitSelection(_lastHostileTarget, beginAttack: false);
                break;
            case GameBinding.AssistTarget: SlashAssist(""); break;
            case GameBinding.ReplyToLastTold:
                if (!_chatEditOpen && _lastToldTarget.Length > 0)
                    OpenChatEditWith($"/w {_lastToldTarget} ");
                break;
            case >= GameBinding.ToggleBag1 and <= GameBinding.ToggleBag4 when !_freeView:
            {
                int bag = (int)command - (int)GameBinding.ToggleBag1 + 1;
                if (_entities.TryGet(ControlledGuid, out WorldEntity owner) &&
                    owner.Fields.PlayerInventorySlot(18 + bag) != 0)
                    SetBagWindowOpen(bag, !IsBagWindowOpen(bag));
                break;
            }
            case GameBinding.ToggleKeyring when !_freeView:
                if (_entities.TryGet(ControlledGuid, out WorldEntity holder) && HasKey(holder))
                    SetBagWindowOpen(InventoryUiLaw.KeyringContainer,
                        !IsBagWindowOpen(InventoryUiLaw.KeyringContainer));
                break;
            case GameBinding.OpenPetPage when TryGetControlledPet(out _): ToggleCharacterTab(1); break;
            case GameBinding.OpenReputation: ToggleCharacterTab(2); break;
            case GameBinding.OpenHonor: ToggleCharacterTab(4); break;
            case GameBinding.OpenRaidInfo: ToggleRaidInfoPanel(); break;
            case GameBinding.ToggleBattlefieldScores:
                if (_battlefieldScoreOpen) _battlefieldScoreOpen = false;
                else RequestBattlefieldScores();
                break;
            case GameBinding.ToggleFramerate:
                Settings.Controls.ShowFramerate = !Settings.Controls.ShowFramerate;
                SettingsFile?.Save();
                break;
        }
    }

    /// <summary>ToggleCharacter: the page's own key closes it, and switches to it from another page.</summary>
    private void ToggleCharacterTab(int tab)
    {
        if (!_characterOpen) OpenCharacterPageThroughUiPanel(requestedTab: tab);
        else if (_characterTab == tab) SetCharacterPageOpen(false);
        else
        {
            _characterTab = tab;
            PlayUiSound(SkillFrameUiLaw.DirectTabSound);
        }
    }

    /// <summary>
    /// Commands added since the player's key file was written take their shipped key only if the
    /// player has not given that key to something else.
    /// </summary>
    private void UnbindTakenNewDefaults(IEnumerable<string> savedNames)
    {
        var known = savedNames.Where(name => Enum.TryParse(name, out GameBinding _))
            .Select(Enum.Parse<GameBinding>).ToHashSet();
        var loaded = new Dictionary<GameBinding, BindingPair>(_bindings);
        ResetBindingsToDefaults();
        var shipped = new Dictionary<GameBinding, BindingPair>(_bindings);
        BindingDefaultLaw.SavedCommand[] saved = [.. known.Select(command =>
        {
            BindingPair now = loaded.GetValueOrDefault(command), was = shipped.GetValueOrDefault(command);
            return new BindingDefaultLaw.SavedCommand(now.Primary, now.Secondary, was.Primary, was.Secondary);
        })];
        foreach ((GameBinding command, BindingPair pair) in loaded)
            _bindings[command] = known.Contains(command) ? pair : new(
                BindingDefaultLaw.ForNewCommand(pair.Primary, saved),
                BindingDefaultLaw.ForNewCommand(pair.Secondary, saved));
    }

    // ── what a key is called ────────────────────────────────────────────────

    private readonly Dictionary<BindingChord, string> _actionKeyLabels = [];
    private double _actionKeyLabelsAt;
    private static readonly Dictionary<Key, string?> LayoutKeyNames = [];

    private string ActionKeyLabel(GameBinding binding, ButtonRange range, float scale)
    {
        double now = NowSeconds();
        // The player may switch keyboard layouts while playing.
        if (now - _actionKeyLabelsAt > 5 || now < _actionKeyLabelsAt)
        {
            _actionKeyLabelsAt = now;
            _actionKeyLabels.Clear();
            LayoutKeyNames.Clear();
        }
        BindingChord chord = BoundKeys(binding).Primary;
        if (!_actionKeyLabels.TryGetValue(chord, out string? label))
            _actionKeyLabels[chord] = label = BindingLabelLaw.ForButton(
                BindingLabelLaw.Short(chord, key => InventoryGlobalString(key, ""), LayoutKeyName),
                outOfRange: false,
                text => GameText.MeasureWidth("NumberFontNormalSmallGray", text, scale) / scale);
        return label.Length > 0 ? label
            : BindingLabelLaw.ForButton("", range == ButtonRange.OutOfRange, _ => 0f);
    }

    /// <summary>What the active layout prints on a key: Z on a German keyboard's Y position. Keys
    /// are still stored by position.</summary>
    private static string? LayoutKeyName(Key key)
    {
        if (!BindingLabelLaw.HasLayoutName(key)) return null;
        if (LayoutKeyNames.TryGetValue(key, out string? name)) return name;
        try { name = Silk.NET.GLFW.GlfwProvider.GLFW.Value.GetKeyName((int)key, 0); }
        catch (Exception) { name = null; }
        return LayoutKeyNames[key] = string.IsNullOrWhiteSpace(name) ? null : name.ToUpperInvariant();
    }

    /// <summary>ToggleFramerate: "FPS: 59.9" above the bars, where WorldFrame.xml puts it.</summary>
    private void DrawFramerate()
    {
        if (!Settings.Controls.ShowFramerate) return;
        float scale = GameplayUiScale();
        string text = InventoryGlobalString("FRAMERATE_LABEL", "FPS:") + " " +
            _window.Fps.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        System.Numerics.Vector2 display = ImGui.GetIO().DisplaySize;
        GameText.DrawCentered(ImGui.GetBackgroundDrawList(), "SystemFont", text,
            new(display.X * .5f, display.Y - 170f * scale), scale);
    }
}
