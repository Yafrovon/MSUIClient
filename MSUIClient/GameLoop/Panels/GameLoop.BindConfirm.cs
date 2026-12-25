using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>The LOOT_BIND and USE_BIND questions; layout shared with the equip-bind popup.</summary>
public sealed partial class GameLoop
{
    private sealed record PendingBindConfirm(string Type, uint ItemId, Func<bool> StillValid, Action Accept);
    private PendingBindConfirm? _pendingBindConfirm;

    private string BindConfirmText(string type) =>
        InventoryGlobalString(BindConfirmUiLaw.TextKey(type), BindConfirmUiLaw.FallbackText(type));

    private void ShowBindConfirm(PendingBindConfirm pending)
    {
        ClearBindConfirm();
        bool dead = _entities.TryGet(ControlledGuid, out WorldEntity actor) && actor.IsDead;
        var plan = StaticPopupCoordinatorLaw.Show(_staticPopupSlots,
            BindConfirmUiLaw.Definition(pending.Type), dead);
        ExecuteStaticPopupPlan(plan);
        if (plan.Outcome != StaticPopupCoordinatorLaw.Outcome.Shown) return;
        _pendingBindConfirm = pending;
        EmitInterface("inventory", "bind-confirm", "CONFIRM", ControlledGuid,
            $"type={pending.Type};item={pending.ItemId}");
    }

    private void ClearBindConfirm(string? type = null)
    {
        if (_pendingBindConfirm is not { } pending || type is not null && pending.Type != type) return;
        _pendingBindConfirm = null;
        ExecuteStaticPopupPlan(StaticPopupCoordinatorLaw.HideByType(_staticPopupSlots, pending.Type));
    }

    private void HandleBindConfirmEffect(StaticPopupCoordinatorLaw.EffectKind kind)
    {
        if (kind == StaticPopupCoordinatorLaw.EffectKind.Accept)
        {
            var pending = _pendingBindConfirm;
            _pendingBindConfirm = null;
            if (pending?.StillValid() == true) pending.Accept();
        }
        else if (kind is StaticPopupCoordinatorLaw.EffectKind.CancelWithoutReason or
            StaticPopupCoordinatorLaw.EffectKind.CancelOverride or StaticPopupCoordinatorLaw.EffectKind.CancelClicked or
            StaticPopupCoordinatorLaw.EffectKind.CancelTimeout or StaticPopupCoordinatorLaw.EffectKind.OnHide)
            _pendingBindConfirm = null;
    }

    private void DrawBindConfirm()
    {
        if (_pendingBindConfirm is not { } pending || _skin is null) return;
        if (!pending.StillValid()) { ClearBindConfirm(); return; }
        if (BindConfirmUiLaw.Visible(_staticPopupSlots) is not { } visible) return;
        float scale = GameplayUiScale();
        string[] lines = WrapTooltipText(BindConfirmText(pending.Type), "GameFontHighlight", scale,
            EquipBindingUiLaw.TextWidth * scale).ToArray();
        float pitch = GameText.LinePitch("GameFontHighlight", 1);
        var layout = EquipBindingUiLaw.Layout(lines.Length * pitch);
        Vector2 origin = StaticPopupOrigin(visible.Slot, EquipBindingUiLaw.Width, scale);
        ImGui.SetNextWindowPos(origin, ImGuiCond.Always);
        ImGui.SetNextWindowSize(layout.Size * scale, ImGuiCond.Always);
        ImGui.SetNextWindowBgAlpha(0);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        bool begun = ImGui.Begin("##bind-confirm", ImGuiWindowFlags.NoDecoration |
            ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings |
            ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoNav);
        ImGui.PopStyleVar(2);
        if (!begun) { ImGui.End(); return; }
        var draw = ImGui.GetWindowDrawList();
        draw.PushClipRectFullScreen();
        _skin.DrawBackdrop(draw, origin, origin + layout.Size * scale, WowSkin.Dialog);
        for (int i = 0; i < lines.Length; i++)
            GameText.DrawCentered(draw, "GameFontHighlight", lines[i], origin +
                (layout.TextCenter + new Vector2(0, (i + .5f) * pitch)) * scale, scale);
        bool accept = DrawPartyInviteButton(draw, "StaticPopup1Button1", "Okay",
            origin + layout.Accept.Min * scale, scale, capture: false, default);
        bool cancel = DrawPartyInviteButton(draw, "StaticPopup1Button2", "Cancel",
            origin + layout.Cancel.Min * scale, scale, capture: false, default);
        draw.PopClipRect();
        ImGui.End();
        if (accept || cancel)
            ExecuteStaticPopupPlan(StaticPopupCoordinatorLaw.Click(_staticPopupSlots,
                visible.Slot, accept ? 1 : 2));
    }
}
