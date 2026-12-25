using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

namespace MSUIClient;

public sealed partial class GameLoop
{
    private readonly bool[] _partyPetRows = new bool[PartyFrameUiLaw.MemberCount];
    private readonly record struct PartyAura(uint SpellId, SpellInfo? Spell, bool Harmful, byte Slot,
        byte Level, byte Stacks);

    /// <summary>Buffs and debuffs of a group member or his pet: read off the body in view, else off
    /// what the group packets last said.</summary>
    private List<PartyAura> PartyAuras(ulong guid, ushort[]? buffs, ushort[]? debuffs)
    {
        var auras = new List<PartyAura>();
        void Add(uint id, bool harmful, byte slot, byte level, byte stacks)
        {
            if (id != 0 && TryVisibleAuraSpell(id, out SpellInfo? spell))
                auras.Add(new(id, spell, harmful, slot, level, stacks));
        }
        if (_entities.TryGet(guid, out WorldEntity unit))
            foreach (AuraSnapshot aura in OrderedAuras(unit))
                Add(aura.SpellId, !aura.Helpful, aura.Slot, aura.Level, aura.Stacks);
        else
        {
            for (int i = 0; i < (buffs?.Length ?? 0); i++) Add(buffs![i], false, (byte)i, 0, 0);
            for (int i = 0; i < (debuffs?.Length ?? 0); i++) Add(debuffs![i], true, (byte)(32 + i), 0, 0);
        }
        return auras;
    }

    private ulong PartyPetGuid(PartyMember member) =>
        _entities.TryGet(member.Guid, out WorldEntity owner)
            ? owner.Fields.Summon ?? owner.Fields.Charm ?? 0
            : _partyStats.TryGetValue(member.Guid, out PartyMemberStatsSnapshot stats) ? stats.PetGuid ?? 0 : 0;

    /// <summary>Which members have a pet row this frame. Every seat below hangs off this, so it is
    /// settled once, before anything of the stack is drawn. Returns the height the pets add.</summary>
    private float PreparePartyPetRows(PartyMember[] members)
    {
        for (int i = 0; i < _partyPetRows.Length; i++)
            _partyPetRows[i] = i < members.Length && PartyAuraLaw.ShowsPet(Settings.Controls.ShowPartyPets,
                _freeView, PartyFrameUiLaw.Has(members[i].Status, PartyFrameUiLaw.Online), PartyPetGuid(members[i]));
        return _partyPetRows.Count(shown => shown) * PartyAuraLaw.PetRise(Settings.Controls.RtsCommands);
    }

    /// <summary>One aura icon; returns whether the pointer is on it.</summary>
    private bool DrawPartyAuraIcon(ImDrawListPtr dl, in PartyAura aura, Vector2 min, float s)
    {
        Vector2 max = min + new Vector2(PartyAuraLaw.IconSize) * s;
        uint icon = _gameplayArt?.Handle(aura.Spell?.IconPath ?? @"Interface\Icons\INV_Misc_QuestionMark") ?? 0;
        if (icon != 0) dl.AddImage((nint)icon, min, max);
        if (aura.Harmful)
        {
            uint color = ImGui.ColorConvertFloat4ToU32(BuffUiLaw.DebuffColor(aura.Spell?.DispelType ?? 0));
            uint border = _gameplayArt?.Handle(@"Interface\Buttons\UI-Debuff-Overlays") ?? 0;
            if (border != 0)
                dl.AddImage((nint)border, min - new Vector2(s), max + new Vector2(s),
                    new(BuffUiLaw.DebuffTexCoords.X, BuffUiLaw.DebuffTexCoords.Y),
                    new(BuffUiLaw.DebuffTexCoords.Z, BuffUiLaw.DebuffTexCoords.W), color);
        }
        if (aura.Stacks > 1)
            GameText.DrawRightAligned(dl, "NumberFontNormalSmall", aura.Stacks.ToString(),
                max - new Vector2(0, GameText.EmPixels("NumberFontNormalSmall", s)), s);
        return ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(min, max, false);
    }

    private void OfferPartyAuraTooltip(ulong guid, in PartyAura aura, Vector2 min, float s)
    {
        if (_skin is not { } skin || _spellCatalog is not { } catalog) return;
        var view = TargetAuraUiLaw.Tooltip(aura.SpellId, aura.Spell, catalog, aura.Level, aura.Stacks,
            DrivenBodyIsFemale, InventoryGlobalString);
        var snapshot = new SpellTooltipRenderSnapshot(view, skin, s, ImGui.GetIO().DisplaySize,
            SpellTooltipPlacement.OwnerRight, min, min + new Vector2(PartyAuraLaw.IconSize) * s);
        OfferPreservedSharedGameTooltipRenderer(new($"party-aura-{guid:X16}", aura.Slot),
            () => DrawSpellTooltip(snapshot));
    }

    /// <summary>
    /// The first four debuffs under a member's bars, his pet's frame under that, and the panel with all
    /// his buffs while the pointer rests on him. True when a debuff icon has the pointer: its tooltip
    /// then stands in for the member's.
    /// </summary>
    private bool DrawPartyMemberExtras(int index, PartyMemberView view, Vector2 p, bool hovered)
    {
        float s = GameplayUiScale();
        ulong guid = view.Member.Guid;
        _partyStats.TryGetValue(guid, out PartyMemberStatsSnapshot stats);
        List<PartyAura> auras = view.Connected ? PartyAuras(guid, stats.Auras, stats.NegativeAuras) : [];
        PartyAura[] debuffs = auras.Where(aura => aura.Harmful).ToArray();
        bool onIcon = false;
        ImDrawListPtr dl = ImGui.GetWindowDrawList();
        for (int i = 0; i < debuffs.Length && i < PartyAuraLaw.FrameDebuffs; i++)
        {
            Vector2 min = p + PartyAuraLaw.DebuffMin(i, Settings.Controls.RtsCommands) * s;
            if (!DrawPartyAuraIcon(dl, debuffs[i], min, s)) continue;
            onIcon = true;
            OfferPartyAuraTooltip(guid, debuffs[i], min, s);
        }
        if (hovered && !onIcon) DrawPartyBuffPanel(auras, p, s);
        return onIcon;
    }

    private void DrawPartyBuffPanel(List<PartyAura> auras, Vector2 frameMin, float s)
    {
        PartyAura[] buffs = auras.Where(aura => !aura.Harmful).Take(PartyAuraLaw.PanelBuffs).ToArray();
        PartyAura[] debuffs = auras.Where(aura => aura.Harmful).Take(PartyAuraLaw.PanelDebuffs).ToArray();
        if (buffs.Length + debuffs.Length == 0 || _skin is null) return;
        Vector2 p = frameMin + PartyAuraLaw.PanelMin * s;
        Vector2 size = PartyAuraLaw.PanelSize(buffs.Length, debuffs.Length) * s;
        ImGui.SetNextWindowPos(p, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.SetNextWindowBgAlpha(0);
        bool begun = ImGui.Begin("##party-buff-panel", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoNav |
            ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.Tooltip);
        if (begun)
        {
            ImDrawListPtr dl = ImGui.GetWindowDrawList();
            dl.PushClipRectFullScreen();
            _skin.DrawBackdrop(dl, p, p + size, WowSkin.Tooltip);
            for (int i = 0; i < buffs.Length; i++)
                DrawPartyAuraIcon(dl, buffs[i], p + PartyAuraLaw.PanelIcon(i, false, buffs.Length) * s, s);
            for (int i = 0; i < debuffs.Length; i++)
                DrawPartyAuraIcon(dl, debuffs[i], p + PartyAuraLaw.PanelIcon(i, true, buffs.Length) * s, s);
            dl.PopClipRect();
        }
        ImGui.End();
    }

    private void DrawPartyPets(PartyMember[] members)
    {
        for (int i = 0; i < members.Length; i++)
            if (_partyPetRows[i]) DrawPartyPet(i, members[i]);
    }

    private void DrawPartyPet(int index, PartyMember member)
    {
        if (_gameplayArt is null) return;
        ulong guid = PartyPetGuid(member);
        bool near = _entities.TryGet(guid, out WorldEntity pet);
        if (!near && !TryFarGroupUnit(guid, out pet)) return;
        _partyStats.TryGetValue(member.Guid, out PartyMemberStatsSnapshot stats);
        PartyAura[] debuffs = PartyAuras(guid, null, stats.PetNegativeAuras).Where(aura => aura.Harmful)
            .Take(PartyAuraLaw.FrameDebuffs).ToArray();
        float s = GameplayUiScale();
        Vector2 p = (PartyMemberLogicalOrigin(index) + PartyAuraLaw.PetMin(Settings.Controls.RtsCommands)) * s;
        Vector2 size = new Vector2(PartyAuraLaw.PetSize.X, PartyAuraLaw.PetSize.Y) * s;
        if (debuffs.Length > 0)
            size = Vector2.Max(size, (PartyAuraLaw.PetDebuffMin(debuffs.Length - 1) +
                new Vector2(PartyAuraLaw.IconSize)) * s);
        ImGui.SetNextWindowPos(p, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.SetNextWindowBgAlpha(0);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.Zero);
        bool begun = ImGui.Begin($"##party-pet-{index}", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoNav |
            ImGuiWindowFlags.NoBringToFrontOnFocus);
        ImGui.PopStyleVar(3);
        if (!begun) { ImGui.End(); return; }
        PassWheelToWorld();
        ImDrawListPtr dl = ImGui.GetWindowDrawList();
        dl.PushClipRectFullScreen();
        ImGui.SetCursorScreenPos(p);
        bool released = ImGui.InvisibleButton("##party-pet-hit", size,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
        bool right = released && ImGui.IsMouseReleased(ImGuiMouseButton.Right);
        bool hovered = ImGui.IsItemHovered();
        NoteHovercastFrameHover(guid, hovered);

        DrawUnitPortraitImage(dl, pet, p + PartyAuraLaw.PetPortraitMin * s, PartyAuraLaw.PetPortraitSize * s, 0, false);
        DrawVanillaStatusBar(dl, p + PartyAuraLaw.PetHealthMin * s, PartyAuraLaw.PetHealthSize * s,
            pet.HealthFraction, new Vector4(0, 1, 0, 1));
        DrawArt(dl, @"Interface\TargetingFrame\UI-PartyFrame", p + new Vector2(0, 1) * s, new Vector2(64, 32), s);
        bool onIcon = false;
        for (int i = 0; i < debuffs.Length; i++)
        {
            Vector2 min = p + PartyAuraLaw.PetDebuffMin(i) * s;
            if (!DrawPartyAuraIcon(dl, debuffs[i], min, s)) continue;
            onIcon = true;
            OfferPartyAuraTooltip(guid, debuffs[i], min, s);
        }
        if (hovered && !onIcon && _skin is { } skin)
        {
            string name = near ? ResolveCreatureOrPetName(pet, stats.PetName ?? "") : FarGroupUnitName(guid);
            var snapshot = new SpellTooltipRenderSnapshot(new(name, "", null, null, null, null, ""), skin, s,
                ImGui.GetIO().DisplaySize, SpellTooltipPlacement.OwnerRight, p, p + size);
            OfferPreservedSharedGameTooltipRenderer(new($"party-pet-{guid:X16}", (ulong)index),
                () => DrawSpellTooltip(snapshot));
        }
        dl.PopClipRect();
        ImGui.End();
        if (!released || TryUnitFrameSpellClick(guid, right)) return;
        if (!right) CommitSelection(guid, beginAttack: false);
    }
}
