using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Net;

namespace MSUIClient;

/// <summary>The guild master's window, the signature sheet and the rename popup, on the archive's own art.</summary>
public sealed partial class GameLoop
{
    private const uint PetitionInk = 0xff000000;

    private void DrawPetitionFrames()
    {
        DrawRegistrarFrame();
        DrawPetitionSheet();
    }

    private bool BeginPetitionWindow(string id, out ImDrawListPtr dl, out Vector2 origin, out float s) =>
        BeginVanillaWindow(id, PetitionUiLaw.Frame.Min, PetitionUiLaw.Frame.Size, out dl, out origin, out s);

    private void DrawPetitionShell(ImDrawListPtr dl, Vector2 origin, float s) =>
        DrawFourPieceShell(dl, origin, s,
            @"Interface\QuestFrame\UI-QuestGreeting-TopLeft", @"Interface\QuestFrame\UI-QuestGreeting-TopRight",
            @"Interface\QuestFrame\UI-QuestGreeting-BotLeft", @"Interface\QuestFrame\UI-QuestGreeting-BotRight");

    private bool PetitionButton(ImDrawListPtr dl, string id, string key, PetitionUiLaw.LogicalRect rect,
        Vector2 origin, float s, bool enabled = true) =>
        VanillaButton(dl, id, PetitionText(key), origin + rect.Min * s, rect.Size, s, enabled);

    private bool PetitionCloseX(ImDrawListPtr dl, string id, Vector2 origin, float s)
    {
        DrawImageButton(dl, id, origin + PetitionUiLaw.Close.Min * s, PetitionUiLaw.Close.Size * s,
            @"Interface\Buttons\UI-Panel-MinimizeButton-Up",
            @"Interface\Buttons\UI-Panel-MinimizeButton-Down",
            @"Interface\Buttons\UI-Panel-MinimizeButton-Highlight");
        return ImGui.IsItemClicked();
    }

    /// <summary>Wrapped text at a logical seat; returns the logical height it took.</summary>
    private float PetitionLine(ImDrawListPtr dl, string font, string text, Vector2 at, float width,
        Vector2 origin, float s, uint color)
    {
        DrawQuestWrappedText(dl, text, origin + at * s, width, font, s, color);
        return MeasureQuestWrappedText(text, width, font, s) / s;
    }

    private void DrawRegistrarFrame()
    {
        if (_registrar is not { } offer || _gameplayArt is null) return;
        if (!BeginPetitionWindow("##guild-registrar", out ImDrawListPtr dl, out Vector2 origin, out float s))
        { ImGui.End(); return; }
        if (_entities.TryGet(offer.Npc, out WorldEntity npc))
        {
            DrawUnitPortraitImage(dl, npc, origin + PetitionUiLaw.RegistrarPortrait.Min * s,
                PetitionUiLaw.RegistrarPortrait.Width * s, 0, false);
        }
        DrawPetitionShell(dl, origin, s);
        if (npc is not null)
            GameText.DrawCentered(dl, "GameFontHighlight", _creatureNames.GetValueOrDefault(npc.Entry, ""), origin + PetitionUiLaw.TitleCenter * s, s);

        bool close = PetitionCloseX(dl, "##guild-registrar-x", origin, s);
        if (_registrarPurchasePage) DrawRegistrarPurchasePage(dl, offer, origin, s);
        else DrawRegistrarServices(dl, origin, s);
        close |= PetitionButton(dl, "##guild-registrar-cancel", "CANCEL", PetitionUiLaw.Cancel, origin, s);
        ImGui.End();
        if (close) CloseRegistrar();
    }

    private void DrawRegistrarServices(ImDrawListPtr dl, Vector2 origin, float s)
    {
        DrawArt(dl, @"Interface\QuestFrame\UI-Quest-BotLeftPatch",
            origin + PetitionUiLaw.RegistrarPatch.Min * s, PetitionUiLaw.RegistrarPatch.Size, s);
        float height = PetitionLine(dl, "QuestTitleFont", PetitionText("AVAILABLE_SERVICES"),
            PetitionUiLaw.ServicesText, PetitionUiLaw.ServiceRowSize.X, origin, s, PetitionInk);
        Vector2 row = PetitionUiLaw.ServicesText + PetitionUiLaw.ServiceRowOffset + Vector2.UnitY * height;
        if (RegistrarServiceRow(dl, "##guild-registrar-buy", "GUILD_CHARTER_PURCHASE", row, origin, s))
            ShowRegistrarPurchasePage();
        row += Vector2.UnitY * PetitionUiLaw.ServiceRowSize.Y;
        if (RegistrarServiceRow(dl, "##guild-registrar-turn-in", "GUILD_CHARTER_REGISTER", row, origin, s))
            TurnInCharter();
    }

    private bool RegistrarServiceRow(ImDrawListPtr dl, string id, string key, Vector2 at, Vector2 origin, float s)
    {
        Vector2 min = origin + at * s, size = PetitionUiLaw.ServiceRowSize * s;
        ImGui.SetCursorScreenPos(min);
        bool clicked = ImGui.InvisibleButton(id, size);
        if (ImGui.IsItemHovered() &&
            _gameplayArt?.BrightHighlightHandle(@"Interface\QuestFrame\UI-QuestTitleHighlight") is > 0 and var highlight)
            dl.AddImage((nint)highlight, min, min + size);
        DrawArt(dl, @"Interface\QuestFrame\UI-Quest-BulletPoint", min, PetitionUiLaw.ServiceBulletSize, s);
        GameText.Draw(dl, "QuestFont", PetitionText(key), min + PetitionUiLaw.ServiceTextOffset * s, s, PetitionInk);
        return clicked;
    }

    private void DrawRegistrarPurchasePage(ImDrawListPtr dl, PetitionShowList offer, Vector2 origin, float s)
    {
        Vector2 at = PetitionUiLaw.PurchaseText;
        at.Y += PetitionLine(dl, "QuestFont", PetitionText("GUILD_REGISTRAR_PURCHASE_TEXT"), at,
            PetitionUiLaw.PurchaseTextWidth, origin, s, PetitionInk) + PetitionUiLaw.PurchaseGap;
        string cost = PetitionText("COSTS_LABEL");
        GameText.Draw(dl, "GameFontNormal", cost, origin + at * s, s, VanillaGold);
        float pitch = GameText.LinePitch("GameFontNormal", 1);
        float moneyX = at.X + GameText.MeasureWidth("GameFontNormal", cost, s) / s + PetitionUiLaw.CostMoneyGap;
        DrawMoneyFromLeft(dl, new Vector2(moneyX, at.Y + (pitch - 13f) * .5f) * s + origin, offer.Cost, s);
        at.Y += pitch + PetitionUiLaw.PurchaseGap;

        Vector2 editMin = origin + at * s;
        DrawStaticPopupEditBoxBorder(dl, editMin, s);
        if (_registrarNameFocus) { ImGui.SetKeyboardFocusHere(); _registrarNameFocus = false; }
        bool entered = VanillaBareInputText("##guild-registrar-name", _registrarName, editMin,
            PetitionUiLaw.NameBoxSize, Vector2.Zero, s, ImGuiInputTextFlags.EnterReturnsTrue);
        if (PetitionButton(dl, "##guild-registrar-purchase", "PURCHASE", PetitionUiLaw.Purchase, origin, s) || entered)
            BuyCharter();
    }

    /// <summary>A price that starts at a label's right edge: gold, silver, copper, each with its coin after it.</summary>
    private void DrawMoneyFromLeft(ImDrawListPtr dl, Vector2 min, uint copper, float s)
    {
        uint icons = _gameplayArt?.Handle(@"Interface\MoneyFrame\UI-MoneyIcons.blp") ?? 0;
        const float coin = 13f, gap = 4f;
        float textTop = GameText.BoxCenteredTop("NumberFontNormal", min.Y, coin, s);
        foreach (InventoryUiLaw.MoneyDenomination part in InventoryUiLaw.Money(copper).Reverse())
        {
            string text = part.Value.ToString();
            GameText.Draw(dl, "NumberFontNormal", text, new Vector2(min.X, textTop), s, 0xffffffff);
            min.X += GameText.MeasureWidth("NumberFontNormal", text, s);
            if (icons != 0)
                dl.AddImage((nint)icons, min, min + new Vector2(coin) * s,
                    new Vector2(part.Index * .25f, 0), new Vector2(part.Index * .25f + .25f, 1));
            min.X += (coin + gap) * s;
        }
    }

    private void DrawPetitionSheet()
    {
        if (_petition is not { } sheet || _gameplayArt is null) return;
        if (!BeginPetitionWindow("##guild-charter", out ImDrawListPtr dl, out Vector2 origin, out float s))
        { ImGui.End(); return; }
        bool own = sheet.Owner == LocalPlayerGuid;
        uint max = PetitionMaxSignatures(sheet);
        string guild = PetitionRecord(sheet.PetitionId)?.Name ?? "";
        DrawArt(dl, @"Interface\PetitionFrame\GuildCharter-Icon",
            origin + PetitionUiLaw.SheetIcon.Min * s, PetitionUiLaw.SheetIcon.Size, s);
        DrawPetitionShell(dl, origin, s);
        GameText.DrawCentered(dl, "GameFontHighlight", PetitionText("GUILD_CHARTER_TEMPLATE").Replace("%s", guild).Trim(),
            origin + PetitionUiLaw.SheetTitleCenter * s, s);

        Vector2 at = PetitionUiLaw.SheetBody;
        void Line(string font, string text) => at.Y += PetitionLine(dl, font,
            text.Length == 0 ? " " : text, at, PetitionUiLaw.SheetWidth, origin, s, PetitionInk);
        Line("QuestTitleFont", PetitionText("GUILD_NAME"));
        Line("QuestFont", guild);
        at.Y += PetitionUiLaw.SheetSectionGap;
        Line("QuestTitleFont", PetitionText("GUILD_RANK0_DESC"));
        Line("QuestFont", TryResolveGroupLootName(sheet.Owner) ?? "");
        at.Y += PetitionUiLaw.SheetSectionGap;
        Line("QuestTitleFont", PetitionText("MEMBERS"));
        for (int i = 0; i < PetitionUiLaw.SheetRows; i++)
            Line("QuestFont", i < sheet.Signers.Count
                ? TryResolveGroupLootName(sheet.Signers[i]) ?? ""
                : PetitionText("NOT_YET_SIGNED"));
        at.Y += PetitionUiLaw.SheetInstructionsGap;
        Line("QuestFont", PetitionText(own ? "GUILD_PETITION_LEADER_INSTRUCTIONS" : "GUILD_PETITION_MEMBER_INSTRUCTIONS"));

        bool close = PetitionCloseX(dl, "##guild-charter-x", origin, s);
        if (own)
        {
            if (PetitionButton(dl, "##guild-charter-request", "REQUEST_SIGNATURE", PetitionUiLaw.Request, origin, s,
                    PetitionUiLaw.CanRequest(sheet, max))) RequestSignature();
            if (PetitionButton(dl, "##guild-charter-rename", "RENAME_GUILD", PetitionUiLaw.Rename, origin, s))
                ShowPetitionRename();
        }
        else if (PetitionButton(dl, "##guild-charter-sign", "SIGN_CHARTER", PetitionUiLaw.Sign, origin, s,
                     PetitionUiLaw.CanSign(sheet, LocalPlayerGuid, max) &&
                     !PetitionUiLaw.Waiting(_petitionSignSentAt, NowSeconds()))) SignPetition();
        close |= PetitionButton(dl, "##guild-charter-close", "CLOSE", PetitionUiLaw.Cancel, origin, s);
        ImGui.End();
        if (close) ClosePetition();
    }

    private void DrawPetitionRenamePopup()
    {
        var popup = ConfirmPopupUiLaw.Visible(_staticPopupSlots, PetitionUiLaw.RenamePopupType);
        if (popup is not { } visible || _skin is null) return;
        float s = GameplayUiScale();
        var layout = StaticPopupCoordinatorLaw.NarrowEditLayout(GameText.LinePitch("GameFontHighlight", 1));
        Vector2 origin = StaticPopupOrigin(visible.Slot, layout.Width, s), size = layout.Size * s;
        ImGui.SetNextWindowPos(origin, ImGuiCond.Always); ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.SetNextWindowBgAlpha(0);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero); ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        bool begun = ImGui.Begin($"##guild-rename-{visible.Slot}", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoNav);
        ImGui.PopStyleVar(2);
        if (!begun) { ImGui.End(); return; }
        ImDrawListPtr draw = ImGui.GetWindowDrawList(); draw.PushClipRectFullScreen();
        _skin.DrawBackdrop(draw, origin, origin + size, WowSkin.Dialog);
        GameText.DrawCentered(draw, "GameFontHighlight", PetitionText("RENAME_GUILD_LABEL"), origin + layout.Text.Center * s, s);
        Vector2 editMin = origin + layout.EditBox.Min * s;
        DrawStaticPopupEditBoxBorder(draw, editMin, s);
        if (_petitionRenameFocusRequested) { ImGui.SetKeyboardFocusHere(); _petitionRenameFocusRequested = false; }
        bool entered = VanillaBareInputText("##guild-rename-edit", _petitionRenameInput,
            editMin + StaticPopupCoordinatorLaw.EditTextOffset * s,
            new Vector2(layout.EditBox.Width, GameText.LinePitch("GameFontHighlight", 1)), Vector2.Zero, s,
            ImGuiInputTextFlags.EnterReturnsTrue);
        _petitionRenameEditFocused = ImGui.IsItemActive();
        bool accepted = DrawPartyInviteButton(draw, "##guild-rename-accept", PetitionText("ACCEPT"), origin + layout.Button1.Min * s, s, false, default);
        bool cancelled = DrawPartyInviteButton(draw, "##guild-rename-cancel", PetitionText("CANCEL"), origin + layout.Button2.Min * s, s, false, default);
        draw.PopClipRect(); ImGui.End();
        if (entered)
        {
            ExecuteStaticPopupPlan(StaticPopupCoordinatorLaw.EditBoxEnter(_staticPopupSlots, visible.Slot));
            HidePetitionRename();
        }
        else if (accepted || cancelled)
            ExecuteStaticPopupPlan(StaticPopupCoordinatorLaw.Click(_staticPopupSlots, visible.Slot, accepted ? 1 : 2));
    }
}
