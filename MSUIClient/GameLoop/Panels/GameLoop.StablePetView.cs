using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;
using MSUIClient.World.Units;

namespace MSUIClient;

/// <summary>The stable's picture of the chosen pet: its model, turning buttons, diet and loyalty.</summary>
public sealed partial class GameLoop
{
    // The pet in the picture stands in no world: this identity is never put in the entity store.
    private const ulong StablePetViewGuid = 0xF140_57AB_1E00_0000UL;
    private PortraitRenderTarget? _stablePetTarget;
    private WorldEntity? _stablePetEntity;
    private float _stablePetRotation;
    private float _stablePetTime;
    private double _stablePetLastBake;
    private bool _stablePetUsable, _stablePetDirty;

    private StabledPet? ShownStablePet() => _stableList is { } list &&
        StablePetUiLaw.Shown(list, _stableSelected) is var number && number != 0
            ? list.Pets.First(pet => pet.PetNumber == number) : null;

    private CreatureQueryInfo? StablePetKind(uint entry)
    {
        if (_creatureQueryRecords.TryGetValue(entry, out CreatureQueryInfo? known)) return known;
        if (TryBeginCreatureQuery(entry)) _net?.CreatureQuery(entry, 0);
        return null;
    }

    private CreatureFamilyInfo? StablePetFamily(uint entry) =>
        StablePetKind(entry) is { } kind && _creatureFamilies?.TryGet(kind.PetFamily,
            out CreatureFamilyInfo family) == true ? family : null;

    private void BakeStablePet()
    {
        if (!_stableOpen || _creatures is null || _gl is null || ShownStablePet() is not { } pet)
        {
            _stablePetUsable = false;
            _stablePetLastBake = 0;
            return;
        }
        bool live = TryGetControlledPet(out WorldEntity body);
        int display = StablePetUiLaw.DisplayId(pet, live ? body.Fields.PetNumber : 0,
            live ? body.DisplayId : 0, StablePetKind(pet.Entry)?.DisplayId ?? 0);
        if (display <= 0) { _stablePetUsable = false; return; }
        if (_stablePetEntity?.DisplayId != display)
        {
            _stablePetEntity = new WorldEntity
            {
                Guid = StablePetViewGuid, Type = ObjectTypeId.Unit,
                Fields = ObjectFields.ForSyntheticUnit(display),
            };
            _stablePetUsable = false;
            _stablePetTime = 0;
        }
        WorldEntity shown = _stablePetEntity;
        // A painted picture is styled after the bake, so it holds still between turns.
        if (_stablePetUsable && !_stablePetDirty && PainterlyUi ||
            !_creatures.TryGetPortraitFraming(shown, out CreatureRenderer.PortraitFraming framing)) return;

        const float fov = 43f;
        float distance = MathF.Max(.75f, framing.Height * 1.10f) * .5f / MathF.Tan(fov * .5f * MathF.PI / 180f);
        Camera camera = PortraitCamera(shown.Position, shown.Orientation + _stablePetRotation,
            framing.Height * .52f, distance);
        camera.FieldOfViewDegrees = fov;
        camera.AspectRatio = 318f / 224f;
        camera.NearPlane = MathF.Max(.05f, distance - framing.Height);
        double now = NowSeconds();
        _stablePetTime += PetPaperDollUiLaw.LiveAnimationStep(now, _stablePetLastBake);
        _stablePetLastBake = now;
        bool drawn = false;
        _stablePetTarget ??= new PortraitRenderTarget(_gl, 636, 448);
        WithPortraitLighting(camera, () => _stablePetTarget.Bake(
            () => drawn = _creatures.RenderPortrait(camera, shown, _stablePetTime), transparent: true));
        // The readback only has to prove the first picture of a pet.
        if (!_stablePetUsable) _stablePetUsable = drawn && _stablePetTarget.Analyze().HasSubject;
        if (_stablePetUsable && PainterlyUi) StylePortrait(_stablePetTarget);
        _stablePetDirty = false;
    }

    /// <summary>The picture with everything around it; returns the content cursor below.</summary>
    private float DrawStablePetView(ImDrawListPtr dl, Vector2 c0, float y, float scale, float innerWidth)
    {
        if (ShownStablePet() is not { } pet) return y;
        Vector2 min = c0 + new Vector2(0, y) * scale;
        Vector2 size = new Vector2(innerWidth, StablePetUiLaw.PaneHeight) * scale;
        dl.AddRectFilled(min, min + size, 0x60000000);
        if (_stablePetUsable && _stablePetTarget is not null)
        {
            float height = MathF.Min(size.Y, size.X * 224f / 318f);
            Vector2 picture = new(height * 318f / 224f, height);
            Vector2 at = min + (size - picture) * .5f;
            dl.AddImage((nint)_stablePetTarget.TextureHandle, at, at + picture,
                PetPaperDollUiLaw.ModelUvMin, PetPaperDollUiLaw.ModelUvMax);
        }
        DrawStablePetRotation(dl, min, scale, left: true);
        DrawStablePetRotation(dl, min + new Vector2(StablePetUiLaw.RotateSize.X * scale, 0), scale, left: false);

        CreatureFamilyInfo? family = StablePetFamily(pet.Entry);
        string diet = family is null ? "" : _creatureFamilies!.Diet(family.Id);
        if (diet.Length > 0)
        {
            Vector2 food = min + new Vector2(6f, StablePetUiLaw.RotateSize.Y) * scale;
            Vector2 foodSize = StablePetUiLaw.FoodSize * scale;
            if (_gameplayArt?.Handle(PetPaperDollUiLaw.DietPath) is > 0 and var icon)
                dl.AddImage((nint)icon, food, food + foodSize, Vector2.Zero, PetPaperDollUiLaw.DietUvMax);
            ImGui.SetCursorScreenPos(food);
            ImGui.InvisibleButton("##stable-pet-diet", foodSize);
            if (ImGui.IsItemHovered())
                OfferOwnerAnchoredSharedGameTooltip(new("stable-pet-diet", pet.PetNumber),
                    [new(InventoryGlobalString("PET_DIET_TEMPLATE", "Eats %s").Replace("%s", diet),
                        GameTooltipTextTone.White)],
                    food + new Vector2(foodSize.X, 0), Vector2.UnitY);
        }
        y += StablePetUiLaw.PaneHeight + 4f;
        float center = c0.X + innerWidth * .5f * scale;
        GameText.DrawCentered(dl, "GameFontHighlight", StablePetUiLaw.InfoLine(pet,
                InventoryGlobalString("UNIT_LEVEL_TEMPLATE", "Level %d"), family?.Name),
            new Vector2(center, c0.Y + (y + 7f) * scale), scale);
        y += 16f;
        if (StablePetUiLaw.Loyalty(pet) is { Length: > 0 } loyalty)
            GameText.DrawCentered(dl, "GameFontNormalSmall", loyalty,
                new Vector2(center, c0.Y + (y + 6f) * scale), scale);
        return y + 18f;
    }

    private void DrawStablePetRotation(ImDrawListPtr dl, Vector2 min, float scale, bool left)
    {
        string stem = left ? "UI-RotationLeft-Button" : "UI-RotationRight-Button";
        DrawImageButton(dl, left ? "##stable-pet-left" : "##stable-pet-right", min,
            StablePetUiLaw.RotateSize * scale,
            $@"Interface\Buttons\{stem}-Up", $@"Interface\Buttons\{stem}-Down",
            @"Interface\Buttons\ButtonHilight-Round");
        if (ImGui.IsItemClicked())
        {
            _stablePetRotation = PaperDollUiLaw.ClickFacing(_stablePetRotation, left);
            PlayCharacterTransition(PaperDollUiLaw.RotateTapSound);
            _stablePetDirty = true;
        }
        if (ImGui.IsItemActive())
        {
            _stablePetRotation = PaperDollUiLaw.HeldFacing(_stablePetRotation, left, ImGui.GetIO().DeltaTime);
            _stablePetDirty = true;
        }
    }

    private void DrawStablePetIcon(ImDrawListPtr dl, uint entry, Vector2 min, float scale)
    {
        string path = StablePetFamily(entry) is { Icon.Length: > 0 } family
            ? family.Icon : StablePetUiLaw.FamilyIconFallback;
        if (_gameplayArt?.Handle(path) is > 0 and var icon)
            dl.AddImage((nint)icon, min, min + new Vector2(StablePetUiLaw.IconSize) * scale);
    }

    private void DisposeStablePetView()
    {
        _stablePetTarget?.Dispose();
        _stablePetTarget = null;
        _stablePetUsable = false;
    }
}
