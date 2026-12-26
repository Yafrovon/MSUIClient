using System.Numerics;
using MSUIClient;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;

internal static class ActionBarBindingTailClinicalChecks
{
    public static void Run()
    {
        Check(!new GameSettings.DisplaySettings().Storybook, "Storybook must be opt-in");
        var profile = new GameSettings();
        profile.Display.PainterlyInk = .27f;
        profile.Display.Storybook = true;
        profile.Display.StorybookHud = false;
        profile.Display.StorybookTexture = 1.25f;
        profile.Display.StorybookStrength = .64f;
        Check(profile.Clone().Display is { Storybook: true, StorybookHud: false,
            StorybookTexture: 1.25f, StorybookStrength: .64f, PainterlyInk: .27f },
            "Video Options snapshots must preserve both illustration profiles independently");
        foreach (float scale in new[] { .55f, .85f, 1f, 1.2f, 1.6f, 2.4f, 4f })
        {
            var layout = new StorybookBarLaw(new Vector2(142, 311), scale);
            float slotsEnd = layout.FirstButton.X + (11 * 42 + 36) * layout.ButtonScale;
            Check(layout.Menu.X + StorybookBarLaw.MenuSize.X * layout.SideScale <= layout.SlotsMin.X &&
                  slotsEnd <= layout.Arrow(true).X - 16 * layout.SideScale &&
                  layout.Arrow(true).X + 16 * layout.SideScale <= layout.Key.X &&
                  layout.SlotsMin.X + layout.SlotsSize.X <= layout.BagsMin.X + .01f * scale &&
                  layout.Key.X + 18 * layout.SideScale <= layout.Bag(4).X,
                "Storybook spell buttons overlap the menu, arrows, keyring or bags");
            Check(layout.Bag(0).X + 37 * layout.SideScale <= layout.TopLeft.X + 1024 * scale &&
                  layout.Bag(1).Y + 36 * layout.SideScale <= layout.Rail.Y &&
                  layout.Bag(1).X + 36 * layout.SideScale <= layout.Bag(0).X &&
                  layout.Menu.Y + StorybookBarLaw.MenuSize.Y * layout.SideScale <= layout.Rail.Y,
                "Storybook bags or micro menu leave the plinth");
            Check(layout.FirstButton.Y > layout.TopLeft.Y &&
                  layout.FirstButton.Y + 36 * layout.ButtonScale < layout.Rail.Y,
                "Storybook spell buttons overlap extra bars or the experience rail");
            for (int i = 0; i < 12; ++i)
            {
                Vector2 p = layout.FirstButton + new Vector2(i * 42 * layout.ButtonScale, 0);
                Check(layout.ContainsButton(p + new Vector2(18 * layout.ButtonScale)) &&
                      !layout.ContainsButton(p + new Vector2(39, 18) * layout.ButtonScale) &&
                      !layout.ContainsButton(p + new Vector2(18, 37) * layout.ButtonScale),
                    $"Storybook drop target for button {i + 1} is misaligned at {scale}");
            }
        }
        Check(ActionBarLockLaw.Toggle(false) && !ActionBarLockLaw.Toggle(true) &&
              ActionBarLockLaw.DragGestureAllowed(false) &&
              !ActionBarLockLaw.DragGestureAllowed(true) &&
              ActionBarLockLaw.ReceiveDragAllowed(false) &&
              !ActionBarLockLaw.ReceiveDragAllowed(true) &&
              ActionBarLockLaw.ShiftClickPickupAllowed(true),
            "LOCK_ACTIONBAR's narrow drag/drop contract drifted");
        Check(!new GameSettings.ControlSettings().LockActionBars,
            "Lock ActionBars must default off");

        MultiActionKeyTransition press = MultiActionBarUiLaw.AdvanceKey(
            armed: false, wasDown: false, isDown: true, typing: false, inWorld: true);
        MultiActionKeyTransition release = MultiActionBarUiLaw.AdvanceKey(
            press.Armed, wasDown: true, isDown: false, typing: false, inWorld: true);
        Check(press.Armed && !press.Fire && !release.Armed && release.Fire,
            "secondary/pet action bindings must arm on down and fire on up");

        string root = ClientConfig.FindRepoRoot();
        string bindings = SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop",
            "Panels", "GameLoop.Bindings.cs"));
        string bars = SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop", "Hud",
            "GameLoop.ActionBars.cs"));
        int inputStart = bars.IndexOf("ImGuiWindowFlags inputFlags =", StringComparison.Ordinal);
        int inputEnd = inputStart < 0 ? -1 : bars.IndexOf(';', inputStart);
        Check(inputEnd > inputStart && bars[inputStart..inputEnd].Contains(
                "ImGuiWindowFlags.NoFocusOnAppearing", StringComparison.Ordinal),
            "new empty action-bar hit hosts must preserve the inventory drag source's active ID");
        string stance = SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop", "Hud",
            "GameLoop.StanceBar.cs"));
        string pet = SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop", "Panels",
            "GameLoop.Pet.cs"));
        string settings = SourceText.Read(Path.Combine(root, "MSUIClient", "GameLoop",
            "Panels", "GameLoop.Settings.cs"));
        string search = SourceText.Read(Path.Combine(root, "MSUIClient", "Engine", "UI",
            "OptionsSearchUiLaw.cs"));

        Check(bindings.Contains("GameBinding.ShapeshiftButton10", StringComparison.Ordinal) &&
              bindings.Contains("GameBinding.BonusActionButton10", StringComparison.Ordinal) &&
              bindings.Contains("GameBinding.ToggleActionBarLock", StringComparison.Ordinal) &&
              bindings.Contains("Secondary Action Button 10", StringComparison.Ordinal) &&
              bindings.Contains("Control: row.Binding is >= GameBinding.ShapeshiftButton1",
                  StringComparison.Ordinal),
            "action-bar binding registry/default chords drifted");
        Check(bars.Contains("UpdateActionBarTailBindings(typing)", StringComparison.Ordinal) &&
              bars.Contains("ActivateStanceSpell", StringComparison.Ordinal) &&
              bars.Contains("UsePetAction(i, _petGuid, pet)", StringComparison.Ordinal) &&
              bars.Contains("ActionBarLockLaw.Toggle", StringComparison.Ordinal) &&
              bars.Contains("ActionBarLockLaw.DragGestureAllowed", StringComparison.Ordinal) &&
              bars.Contains("ActionBarLockLaw.ReceiveDragAllowed", StringComparison.Ordinal),
            "action-bar tail dispatcher or lock gate drifted");
        Check(stance.Contains("BindingDown(ShapeshiftBinding(i))", StringComparison.Ordinal) &&
              pet.Contains("BindingDown(BonusActionBinding(i))", StringComparison.Ordinal) &&
              pet.Contains("ActionBarLockLaw.DragGestureAllowed", StringComparison.Ordinal) &&
              pet.Contains("ActionBarLockLaw.ReceiveDragAllowed", StringComparison.Ordinal),
            "stance/pet pushed state or lock gate drifted");
        Check(settings.Contains("Check(\"Lock ActionBars\"", StringComparison.Ordinal) &&
              search.Contains("\"Lock ActionBars\"", StringComparison.Ordinal),
            "Lock ActionBars Interface option/search wiring drifted");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
