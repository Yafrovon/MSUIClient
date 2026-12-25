using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.World.Units;

namespace MSUIClient;

/// <summary>The tabard designer's own character: your look with a guild tabard on, wearing the design in the
/// selectors while you turn it. Nothing here touches your real equipment.</summary>
public sealed partial class GameLoop
{
    private CharacterRenderer? _tabardRenderer;
    private PortraitRenderTarget? _tabardTarget;
    private CharacterEquipment? _tabardPreviewSource;
    private float _tabardRotation;
    private double _tabardPreviewLastUpdate, _tabardSaveSentAt;
    private uint[] _tabardSent = [];
    private bool _tabardPreviewUsable, _tabardTouched;

    private string TabardText(string key) => InventoryGlobalString(key, TabardFrameUiLaw.Fallback(key));

    private uint[] TabardValues() =>
        [_tabardStyle, _tabardColor, _tabardBorderStyle, _tabardBorderColor, _tabardBackgroundColor];

    private void SetTabardValues(uint[] values) =>
        (_tabardStyle, _tabardColor, _tabardBorderStyle, _tabardBorderColor, _tabardBackgroundColor) =
            (values[0], values[1], values[2], values[3], values[4]);

    private void OpenTabard()
    {
        uint guildId = CurrentGuildId();
        if (!_tabardOpen) PlayUiSound("igCharacterInfoOpen", "ui.tabard");
        _tabardOpen = true;
        _tabardTouched = false;
        _tabardRotation = 0;
        _tabardPreviewSource = null;
        SetTabardValues(TabardFrameUiLaw.Seed(_guildEmblems.GetValueOrDefault(guildId), Random.Shared));
        // Ask again: another officer may have changed the design since the guild was last named.
        _guildIdentityQueried.Remove(guildId);
        RequestGuildIdentity(guildId);
    }

    private bool CloseTabard()
    {
        if (!_tabardOpen) return false;
        _tabardOpen = false;
        PlayUiSound("igCharacterInfoClose", "ui.tabard");
        return true;
    }

    /// <summary>The guild's record landed: start from its design unless the player has already chosen something.</summary>
    private void SeedTabardDesignFromGuild(uint guildId)
    {
        if (!_tabardOpen || _tabardTouched || guildId != CurrentGuildId() ||
            _guildEmblems.GetValueOrDefault(guildId) is not (> 0 and var saved)) return;
        SetTabardValues(TabardFrameUiLaw.Seed(saved, Random.Shared));
    }

    private bool EnsureTabardRenderer(CharacterRenderer shown)
    {
        if (_gl is null) return false;
        try
        {
            if (_tabardRenderer is null)
            {
                _tabardRenderer = new CharacterRenderer(_gl, _config);
                string shaders = Path.Combine(AppContext.BaseDirectory, "Shaders");
                if (!File.Exists(Path.Combine(shaders, "character.vert")))
                    shaders = Path.Combine(_config.RepoRoot, "MSUIClient", "Shaders");
                _tabardRenderer.LoadShaders(shaders);
            }
            if ((!_tabardRenderer.Race.Equals(shown.Race, StringComparison.OrdinalIgnoreCase) ||
                 !_tabardRenderer.Gender.Equals(shown.Gender, StringComparison.OrdinalIgnoreCase)) &&
                !_tabardRenderer.Load(shown.Race, shown.Gender)) return false;
            _tabardRenderer.CopyRuntimeTuningFrom(shown);
            _tabardRenderer.Enabled = true;
            _tabardRenderer.ModelScale = 1f;
            _tabardRenderer.BindPose = _tabardRenderer.FrozenStandPose = false;
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[tabard] preview unavailable: {ex.Message}");
            _tabardRenderer?.Dispose();
            _tabardRenderer = null;
            return false;
        }
    }

    private void DressTabardPreview(CharacterRenderer booth, CharacterRenderer shown)
    {
        booth.SkinId = shown.SkinId;
        booth.FaceId = shown.FaceId;
        booth.HairStyleId = shown.HairStyleId;
        booth.HairColorId = shown.HairColorId;
        booth.FacialHairId = shown.FacialHairId;
        var kit = new CharacterEquipment { GuildEmblem = GuildEmblemLaw.FromWire(TabardValues()) };
        // Weapons stay off: a staff across the chest would hide the emblem.
        foreach (CharacterEquipment.Piece piece in shown.Equipment.Pieces)
            if (piece.InventoryType != CharacterEquipment.Slot.Tabard && piece.EquipmentSlot is < 15 or > 17)
                AddDressUpPiece(kit, FromDressUpPiece(piece));
        if (_itemDisplays?.GuildTabardDisplay() is > 0 and var tabard)
            kit.Add("guild tabard", tabard, CharacterEquipment.Slot.Tabard, GuildEmblemLaw.VisibleSlot);
        booth.Equipment = kit;
        booth.Reload();
    }

    private void BakeTabardPreview()
    {
        if (!_tabardOpen || _gl is null || _character is not { Loaded: true, AppearanceReady: true } shown)
        {
            _tabardPreviewUsable = false;
            _tabardPreviewLastUpdate = 0;
            return;
        }
        if (!ReferenceEquals(_tabardPreviewSource, shown.Equipment))
        {
            _tabardPreviewSource = shown.Equipment;   // one attempt per outfit, not one per frame
            if (EnsureTabardRenderer(shown)) DressTabardPreview(_tabardRenderer!, shown);
        }
        if (_tabardRenderer is not { Loaded: true } booth) { _tabardPreviewUsable = false; return; }
        CharacterEquipment.GuildEmblemDesign? design = GuildEmblemLaw.FromWire(TabardValues());
        if (booth.Equipment.GuildEmblem != design)
        {
            booth.Equipment.GuildEmblem = design;
            booth.ApplyEquipment();
        }

        double now = NowSeconds();
        var state = new CharacterRenderer.UnitState
        {
            Position = Vector3.Zero, Yaw = 0f, Grounded = true, HasIntent = true,
        };
        booth.Update(DressUpFrameUiLaw.LiveAnimationStep(now, _tabardPreviewLastUpdate), state);
        _tabardPreviewLastUpdate = now;
        // Head to foot for a gnome and a tauren alike.
        const float fov = 43f;
        float height = booth.BindPoseHeight() is > .5f and var measured ? measured : 2f;
        Camera camera = PortraitCamera(Vector3.Zero, _tabardRotation, height * .5f,
            height * 1.25f * .5f / MathF.Tan(fov * .5f * MathF.PI / 180f));
        camera.FieldOfViewDegrees = fov;
        camera.AspectRatio = TabardFrameUiLaw.Model.Width / TabardFrameUiLaw.Model.Height;
        _tabardTarget ??= new PortraitRenderTarget(_gl, (int)TabardFrameUiLaw.Model.Width * 2,
            (int)TabardFrameUiLaw.Model.Height * 2);
        WithPortraitLighting(() => _tabardTarget.Bake(() => booth.Render(camera, state), transparent: true));
        if (PainterlyUi) StylePortrait(_tabardTarget);
        _tabardPreviewUsable = true;
    }

    private void DrawTabardRotate(ImDrawListPtr dl, Vector2 origin, float s, bool left)
    {
        TabardFrameUiLaw.LogicalRect rect = left ? TabardFrameUiLaw.RotateLeft : TabardFrameUiLaw.RotateRight;
        string stem = left ? "UI-RotationLeft-Button" : "UI-RotationRight-Button";
        DrawImageButton(dl, left ? "##tabard-rotate-left" : "##tabard-rotate-right",
            origin + rect.Min * s, rect.Size * s,
            $@"Interface\Buttons\{stem}-Up", $@"Interface\Buttons\{stem}-Down",
            @"Interface\Buttons\ButtonHilight-Round");
        if (ImGui.IsItemClicked())
        {
            _tabardRotation = DressUpFrameUiLaw.ClickFacing(_tabardRotation, left);
            PlayUiSound("igInventoryRotateCharacter", "ui.tabard");
        }
        if (ImGui.IsItemActive())
            _tabardRotation = DressUpFrameUiLaw.HeldFacing(_tabardRotation, left, ImGui.GetIO().DeltaTime);
    }

    private void DisposeTabardPreview()
    {
        _tabardRenderer?.Dispose();
        _tabardTarget?.Dispose();
        _tabardRenderer = null;
        _tabardTarget = null;
        _tabardPreviewSource = null;
        _tabardPreviewUsable = false;
    }
}
