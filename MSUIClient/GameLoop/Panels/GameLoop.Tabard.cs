using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Net;
using MSUIClient.World.Units;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private CharacterEquipment.GuildEmblemDesign? _tabardDesign;
    private ulong _tabardVendorGuid;
    private bool _tabardOpen;
    private uint _tabardStyle, _tabardColor, _tabardBorderStyle, _tabardBorderColor, _tabardBackgroundColor;

    private void InitTabard() { }
    private void ResetTabard()
    {
        _tabardVendorGuid = 0; _tabardOpen = false; _tabardDesign = null; _tabardSaveSentAt = 0;
        _tabardStyle = _tabardColor = _tabardBorderStyle = _tabardBorderColor = _tabardBackgroundColor = 0;
    }

    private bool TabardDesignerEligible(
        ulong guid, out WorldEntity? npc, out float distanceSquared)
    {
        npc = null;
        distanceSquared = float.PositiveInfinity;
        if (_net is not { IsInWorld: true } ||
            !TryGetSessionBodyPose(out WorldBodyPose sessionBody) ||
            !_entities.TryGet(guid, out npc) || !npc.IsCreature || npc.IsDead ||
            (npc.NpcFlags & NpcTabardDesigner) == 0)
            return false;
        distanceSquared = Vector3.DistanceSquared(sessionBody.Position, npc.Position);
        return NpcSessionUiLaw.InRange(distanceSquared);
    }

    private bool RequestTabardDesigner(ulong guid)
    {
        if (RefuseTacticalFreezeLiveCommand("opening the tabard designer")) return false;
        if (RefuseTacticalFrozenActor(guid, "open its tabard service")) return false;
        bool eligible = TabardDesignerEligible(
            guid, out WorldEntity? npc, out float distanceSquared);
        bool sent = eligible && _net?.GossipHello(guid) == true;
        EmitInterface("tabard", "open-send", sent ? "SENT" : eligible ? "SEND_FAILED" : "REFUSED", guid,
            $"eligible={eligible};distanceSquared={distanceSquared:R};" +
            $"npcFlags=0x{npc?.NpcFlags ?? 0:X8};" +
            $"body={Convert.ToHexString(WorldSession.BuildBankGuidBody(guid))}");
        return sent;
    }

    private bool UpdateTabardLifecycle()
    {
        if (!_tabardOpen ||
            !TryGetSessionBodyPose(out WorldBodyPose sessionBody)) return false;
        // The server designs for your own character only, and the preview would show the driven one.
        if (ControlledGuid != LocalPlayerGuid) return CloseTabard();
        ulong sourceGuid = _tabardVendorGuid;
        bool sourceAvailable = _entities.TryGet(sourceGuid, out WorldEntity vendor) &&
            vendor.IsCreature && !vendor.IsDead &&
            (vendor.NpcFlags & NpcTabardDesigner) != 0;
        float distanceSquared = sourceAvailable
            ? Vector3.DistanceSquared(sessionBody.Position, vendor.Position)
            : float.PositiveInfinity;
        if (!NpcSessionUiLaw.ShouldClose(true, true, sourceAvailable, distanceSquared))
            return false;
        CloseTabard();
        _tabardVendorGuid = 0;
        EmitInterface("tabard", "lifecycle-close", "CLOSED", sourceGuid,
            sourceAvailable
                ? $"distanceSquared={distanceSquared:R};" +
                  $"limitSquared={NpcSessionUiLaw.ServiceRangeSquared:R}"
                : "source-unavailable");
        return true;
    }

    private void ApplyTabardVendorActivate(byte[] body)
    {
        if (body.Length != 8) { EmitInterface("tabard", "activate", "MALFORMED", 0, $"bytes={body.Length}"); return; }
        var r = new PacketReader(body); ulong guid = r.ReadU64();
        bool eligible = TabardDesignerEligible(
            guid, out WorldEntity? npc, out float distanceSquared);
        _tabardVendorGuid = eligible ? guid : 0;
        if (eligible) OpenTabard();
        else CloseTabard();
        EmitInterface("tabard", "activate", eligible ? "OPEN" : "REFUSED", guid,
            $"distanceSquared={distanceSquared:R};npcFlags=0x{npc?.NpcFlags ?? 0:X8};" +
            $"body={Convert.ToHexString(body)}");
    }

    private bool SaveTabardDesign(uint style, uint color, uint borderStyle, uint borderColor, uint backgroundColor)
    {
        if (RefuseTacticalFreezeLiveCommand("saving a guild emblem")) return false;
        if (RefuseTacticalFrozenActor(_tabardVendorGuid, "save an emblem through it"))
            return false;
        if (RefuseOwnCharacterService("designing a guild tabard") ||
            TabardFrameUiLaw.Waiting(_tabardSaveSentAt, NowSeconds())) return false;
        uint[] design = [style, color, borderStyle, borderColor, backgroundColor];
        bool range = GuildEmblemLaw.InRange(design);
        if (TabardFrameUiLaw.SaveProblem(design, CurrentGuildId(), CurrentGuildRank(),
                _guildEmblems.GetValueOrDefault(CurrentGuildId()),
                _entities.TryGet(LocalPlayerGuid, out WorldEntity self) ? self.Fields.Coinage : 0) is { } problem)
        {
            ShowUiError(TabardText(problem));
            EmitInterface("tabard", "save-send", range ? "REFUSED-RULE" : "REFUSED-RANGE", _tabardVendorGuid, $"reason={problem}");
            return false;
        }
        float distanceSquared = float.PositiveInfinity;
        bool eligible = _tabardOpen && TabardDesignerEligible(
            _tabardVendorGuid, out _, out distanceSquared);
        byte[] body = WorldSession.BuildSaveGuildEmblemBody(_tabardVendorGuid, style, color,
            borderStyle, borderColor, backgroundColor);
        bool sent = eligible && _net?.SaveGuildEmblem(_tabardVendorGuid, style, color,
            borderStyle, borderColor, backgroundColor) == true;
        EmitInterface("tabard", "save-send", sent ? "SENT" : !eligible ? "REFUSED-NPC" : "SEND_FAILED",
            _tabardVendorGuid, $"style={style};color={color};border={borderStyle};" +
            $"borderColor={borderColor};background={backgroundColor};" +
            $"distanceSquared={distanceSquared:R};body={Convert.ToHexString(body)}");
        if (sent)
        {
            _tabardSaveSentAt = NowSeconds();
            _tabardStyle = style; _tabardColor = color; _tabardBorderStyle = borderStyle;
            _tabardBorderColor = borderColor; _tabardBackgroundColor = backgroundColor;
            _tabardSent = TabardValues();
        }
        return sent;
    }

    private void ApplySaveGuildEmblemResult(byte[] body)
    {
        if (body.Length != 4) { EmitInterface("tabard", "save-result", "MALFORMED", _tabardVendorGuid, $"bytes={body.Length}"); return; }
        var r = new PacketReader(body); uint error = r.ReadU32();
        string outcome = error == 0 ? "SUCCESS" : $"FAILED-{error}";
        _tabardSaveSentAt = 0;
        if (error == 0)
        {
            // The emblem belongs to the guild: every member in sight repaints from the same record.
            StoreGuildEmblem(CurrentGuildId(), _tabardSent);
            AddChatMessage(TabardText(TabardFrameUiLaw.ResultKey(0)));
        }
        else ShowUiError(TabardText(TabardFrameUiLaw.ResultKey(error)));
        EmitInterface("tabard", "save-result", outcome, _tabardVendorGuid,
            $"error={error};style={_tabardStyle};color={_tabardColor};border={_tabardBorderStyle};borderColor={_tabardBorderColor};background={_tabardBackgroundColor};body={Convert.ToHexString(body)}");
    }

    private void SimulateTabardFlow(uint style, uint color, uint borderStyle, uint borderColor, uint backgroundColor)
    {
        _tabardStyle = style; _tabardColor = color; _tabardBorderStyle = borderStyle;
        _tabardBorderColor = borderColor; _tabardBackgroundColor = backgroundColor;
        _tabardDesign = new(style, color, borderStyle, borderColor, backgroundColor);
        _tabardOpen = true;
        if (_character is not null) { _character.Equipment.GuildEmblem = _tabardDesign; _character.Reload(); }
        _paperDollDirty = true;
        EmitInterface("tabard", "activate", "OPEN", 0, "source=runtime-replay;npcFlags=0x00000400");
        EmitInterface("tabard", "save-result", "SUCCESS", 0,
            $"source=runtime-replay;style={style};color={color};border={borderStyle};borderColor={borderColor};background={backgroundColor}");
        EmitInterface("tabard", "render-binding", "VERIFIED", 0,
            $"upper=Background_{backgroundColor:D2}_TU_U|Border_{borderStyle:D2}_{borderColor:D2}_TU_U|Emblem_{style:D2}_{color:D2}_TU_U;lower=Background_{backgroundColor:D2}_TL_U|Border_{borderStyle:D2}_{borderColor:D2}_TL_U|Emblem_{style:D2}_{color:D2}_TL_U");
    }

    private void DrawTabardFrame()
    {
        if (!_tabardOpen || _gameplayArt is null) return;
        if (!BeginVanillaWindow("##tabard", TabardFrameUiLaw.Frame.Min,
                TabardFrameUiLaw.Frame.Size,
                out ImDrawListPtr dl, out Vector2 origin, out float s)) { ImGui.End(); return; }
        DrawFourPieceShell(dl, origin, s,
            @"Interface\PaperDollInfoFrame\UI-Character-General-TopLeft",
            @"Interface\PaperDollInfoFrame\UI-Character-General-TopRight",
            @"Interface\ClassTrainerFrame\UI-ClassTrainer-BotLeft",
            @"Interface\ClassTrainerFrame\UI-ClassTrainer-BotRight");
        DrawArt(dl, @"Interface\TabardFrame\TabardFrameBackground",
            origin + TabardFrameUiLaw.Background.Min * s,
            TabardFrameUiLaw.Background.Size, s);
        _entities.TryGet(_tabardVendorGuid, out WorldEntity? vendor);
        GameText.DrawCentered(dl, "GameFontNormal", vendor is null ? "" : _creatureNames.GetValueOrDefault(vendor.Entry, ""),
            origin + TabardFrameUiLaw.TitleCenter * s, s);
        bool leader = CurrentGuildId() != 0 && CurrentGuildRank() == 0;
        DrawQuestWrappedText(dl, TabardText(leader ? "TABARDVENDORGREETING" : "TABARDVENDORNOGUILDGREETING"),
            origin + TabardFrameUiLaw.Greeting * s, TabardFrameUiLaw.GreetingWidth,
            "GameFontHighlightSmall", s, 0xffffffff);

        if (_tabardPreviewUsable && _tabardTarget is not null)
            dl.AddImage((nint)_tabardTarget.TextureHandle, origin + TabardFrameUiLaw.Model.Min * s,
                origin + (TabardFrameUiLaw.Model.Min + TabardFrameUiLaw.Model.Size) * s,
                DressUpFrameUiLaw.PortraitUvMin, DressUpFrameUiLaw.PortraitUvMax);
        DrawTabardRotate(dl, origin, s, left: true);
        DrawTabardRotate(dl, origin, s, left: false);

        uint[] values = TabardValues();
        for (int i = 0; i < values.Length; i++)
        {
            TabardFrameUiLaw.SelectorLayout selector = TabardFrameUiLaw.Selector(i);
            GameText.DrawCentered(dl, "GameFontHighlightSmall", TabardText(TabardFrameUiLaw.SelectorKeys[i]),
                origin + selector.LabelCenter * s, s);
            bool previous = TabardArrow(dl, $"##tabard-prev-{i}", origin, selector.Previous, false, s);
            if (TabardArrow(dl, $"##tabard-next-{i}", origin, selector.Next, true, s) || previous)
            {
                values[i] = GuildEmblemLaw.Cycle(i, values[i], next: !previous);
                SetTabardValues(values);
                _tabardTouched = true;
                PlayUiSound("gsCharacterCreationLook", "ui.tabard");
            }
            GameText.DrawCentered(dl, "GameFontNormalSmall", $"{values[i] + 1} / {GuildEmblemLaw.Counts[i]}",
                origin + selector.ValueCenter * s, s);
        }

        string cost = TabardText("TABARDVENDORCOST");
        GameText.Draw(dl, "GameFontNormalSmall", cost, origin + TabardFrameUiLaw.Cost * s, s, VanillaGold);
        DrawMoneyFromLeft(dl, origin + TabardFrameUiLaw.Cost * s + Vector2.UnitX *
            (GameText.MeasureWidth("GameFontNormalSmall", cost, s) + TabardFrameUiLaw.CostMoneyGap * s),
            TabardFrameUiLaw.Price, s);
        if (VanillaButton(dl, "##tabard-accept", TabardText("ACCEPT"),
                origin + TabardFrameUiLaw.Accept.Min * s,
                TabardFrameUiLaw.Accept.Size, s,
                leader && !TabardFrameUiLaw.Waiting(_tabardSaveSentAt, NowSeconds())))
            SaveTabardDesign(_tabardStyle, _tabardColor, _tabardBorderStyle,
                _tabardBorderColor, _tabardBackgroundColor);
        bool close = VanillaButton(dl, "##tabard-cancel", TabardText("CANCEL"),
            origin + TabardFrameUiLaw.Cancel.Min * s, TabardFrameUiLaw.Cancel.Size, s);
        DrawImageButton(dl, "##tabard-close", origin + TabardFrameUiLaw.Close.Min * s,
            TabardFrameUiLaw.Close.Size * s,
            @"Interface\Buttons\UI-Panel-MinimizeButton-Up",
            @"Interface\Buttons\UI-Panel-MinimizeButton-Down",
            @"Interface\Buttons\UI-Panel-MinimizeButton-Highlight");
        close |= ImGui.IsItemClicked();
        ImGui.End();
        if (close) CloseTabard();
    }

    private bool TabardArrow(ImDrawListPtr dl, string id, Vector2 origin,
        TabardFrameUiLaw.LogicalRect rect, bool next, float s)
    {
        string stem = next ? "Next" : "Prev";
        return DrawImageButtonClicked(dl, id, origin + rect.Min * s, rect.Size * s,
            $@"Interface\Buttons\UI-SpellbookIcon-{stem}Page-Up",
            $@"Interface\Buttons\UI-SpellbookIcon-{stem}Page-Down",
            @"Interface\Buttons\UI-Common-MouseHilight");
    }

    private bool DrawImageButtonClicked(ImDrawListPtr dl, string id, Vector2 min, Vector2 size,
        string normal, string pushed, string highlight)
    {
        DrawImageButton(dl, id, min, size, normal, pushed, highlight);
        return ImGui.IsItemClicked();
    }
}
