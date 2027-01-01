using System.Numerics;
using ImGuiNET;
using MSUIClient.Engine;
using MSUIClient.Engine.UI;
using MSUIClient.Net;
using Silk.NET.OpenGL;
using Texture = MSUIClient.Engine.Texture;

namespace MSUIClient;

/// <summary>The Storybook interface: worn stone frames drawn in whole pixels, so they belong to the
/// same picture as the painted world. Text stays at screen resolution.</summary>
public sealed partial class GameLoop
{
    private const float StorybookVitalsScale = 1.30f;

    /// <summary>Your health panel, for a player frame standing at <paramref name="origin"/>.</summary>
    private static HudLayoutLaw.SnapBox StorybookVitalsBox(Vector2 origin) =>
        new(origin + new Vector2(33, 9) * StorybookVitalsScale - new Vector2(23, 0),
            new Vector2(194, 71) * StorybookVitalsScale);

    /// <summary>The target frame steps aside for the larger panel, from its stock place and from a saved
    /// one alike. Its name plate starts 7 in; its auras hang to 110. The gap includes both frames' rails.</summary>
    private Vector2 ClearOfStorybookVitals(Vector2 target)
    {
        if (!_hudFrameIndex.TryGetValue("player-frame", out int player) || _hudFrames[player].Hidden) return target;
        target.X += HudLayoutLaw.SideStep(new(target + new Vector2(7, 4), new Vector2(218, 106)),
            StorybookVitalsBox(_hudFrames[player].LogicalOrigin), gap: 16f);
        return target;
    }

    private float StorybookBarClearance(bool left)
    {
        var row = left ? BottomMultiActionBar.Left : BottomMultiActionBar.Right;
        float top = ExtraBarVisible((int)row) ? MultiActionBarUiLaw.BottomRowRise : GameplayBarHeight;
        if (left && PetOrStanceActionBarVisible) top += 45f;
        return top + ActionBarStackRise + 12f;
    }

    private void DrawStorybookBar(ImDrawListPtr dl, StorybookBarLaw book)
    {
        float s = book.Scale;
        Vector2 end = book.TopLeft + new Vector2(GameplayBarWidth, StorybookBarLaw.Height) * s;
        // The guardians sit on the ground at both ends, half behind the plinth.
        uint cap = PainterlyArt(@"Interface\MainMenuBar\UI-MainMenuBar-EndCap-Dwarf.blp");
        if (cap != 0)
        {
            Vector2 size = new(140 * s);
            Vector2 left = new(book.TopLeft.X - 113 * s, end.Y - size.Y);
            Vector2 right = new(end.X - 27 * s, left.Y);
            dl.AddImage((nint)cap, left, left + size);
            dl.AddImage((nint)cap, right, right + size, Vector2.UnitX, Vector2.UnitY);
        }
        DrawStorybookFrame(dl, book.TopLeft, end - new Vector2(0, 3 * StorybookGrain(s)), s);
        DrawCenteredActionText(dl, book.PageNumber, _actionPage.ToString(), 11 * s, UiGoldU32());
        DrawPerformanceMeter(dl, book.Meter - new Vector2(797 * book.SideScale, 0), book.SideScale,
            new Vector2(0, book.TopLeft.Y + 58 * s));
        DrawExperienceRail(dl, book.Rail, s);
        dl.AddRectFilled(book.Rail - new Vector2(0, StorybookGrain(s)), new Vector2(end.X, book.Rail.Y),
            Rgba(118, 114, 108));
        DrawExperienceRailText(dl, book.Rail, s);
    }

    private Texture? _storybookIron;
    private Texture? _storybookPaper;

    // Across a rail, from the outside in: shadow, worn edge, face, groove, inner edge, shadow.
    private static readonly byte[] WideRidge = [9, 158, 92, 64, 124, 10];
    private static readonly byte[] ThinRidge = [10, 132, 62, 9];
    private const int IronLength = 256;

    /// <summary>Screen pixels per frame pixel. Always whole, or the rails would blur.</summary>
    private static float StorybookGrain(float s) => MathF.Max(1f, MathF.Round(s * 1.2f));

    // Wear comes in short runs along the rail: a bright scuff, a dull stretch, a nick.
    private void CreateStorybookMaterials()
    {
        if (_gl is null || _storybookIron != null) return;
        var random = new Random(119);
        int rows = WideRidge.Length + ThinRidge.Length;
        byte[] iron = new byte[IronLength * rows * 4];
        for (int y = 0; y < rows; ++y)
        {
            byte ridge = y < WideRidge.Length ? WideRidge[y] : ThinRidge[y - WideRidge.Length];
            float wear = 1f;
            int run = 0;
            for (int x = 0; x < IronLength; ++x)
            {
                if (--run < 0)
                {
                    run = random.Next(2, 10);
                    wear = random.NextSingle() switch { < .16f => .48f, < .36f => 1.42f, _ => .82f + .3f * random.NextSingle() };
                }
                float value = ridge * wear * (.90f + .20f * random.NextSingle());
                int i = 4 * (y * IronLength + x);
                iron[i] = (byte)Math.Min(255, value);
                iron[i + 1] = (byte)Math.Min(255, value * .98f);
                iron[i + 2] = (byte)Math.Min(255, value * .95f);
                iron[i + 3] = 255;
            }
        }
        _storybookIron = Hard(iron, IronLength, rows);
        const int width = 128;
        byte[] paper = new byte[width * width * 4];
        for (int i = 0; i < paper.Length; i += 4)
        {
            int value = random.Next(256);
            paper[i] = (byte)(value * .85f);
            paper[i + 1] = (byte)(value * .92f);
            paper[i + 2] = (byte)(value * .70f);
            paper[i + 3] = (byte)random.Next(140, 256);
        }
        _storybookPaper = Hard(paper, width, width);

        Texture Hard(byte[] pixels, int w, int h)
        {
            Texture texture = Texture.From2D(_gl, pixels, w, h, mipmaps: false);
            _gl.BindTexture(TextureTarget.Texture2D, texture.Handle);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
            _gl.BindTexture(TextureTarget.Texture2D, 0);
            return texture;
        }
    }

    private void StorybookPaper(ImDrawListPtr dl, Vector2 min, Vector2 max, float s, uint tint)
    {
        CreateStorybookMaterials();
        if (_storybookPaper != null)
            dl.AddImage((nint)_storybookPaper.Handle, min, max, Vector2.Zero,
                (max - min) / (128 * StorybookGrain(s)), tint);
    }

    // Four mitred rails around min..max. The middle stays open for icons and portraits.
    private void DrawStorybookFrame(ImDrawListPtr dl, Vector2 min, Vector2 max, float s,
        bool fill = true, bool small = false, uint tint = 0xffffffff)
    {
        CreateStorybookMaterials();
        min = new Vector2(MathF.Round(min.X), MathF.Round(min.Y));
        max = new Vector2(MathF.Round(max.X), MathF.Round(max.Y));
        bool aged = Settings.Display.StorybookStyle.Patina;
        if (fill)
        {
            dl.AddRectFilled(min, max, aged ? Rgba(7, 9, 12, 226) : Rgba(7, 7, 4, 206));
            StorybookPaper(dl, min, max, s, Rgba(150, 146, 118, 22));
        }
        if (_storybookIron == null) return;
        float grain = StorybookGrain(s);
        int rows = small ? ThinRidge.Length : WideRidge.Length;
        float total = WideRidge.Length + ThinRidge.Length;
        float v0 = (small ? WideRidge.Length : 0) / total, v1 = v0 + rows / total;
        float width = rows * grain;
        // Half the rail lies outside the box it frames.
        var outset = new Vector2(MathF.Floor(rows * .5f) * grain);
        Vector2 a = min - outset, c = max + outset;
        Vector2 b = new(c.X, a.Y), d = new(a.X, c.Y);
        // Lit from above: the top and left rails are brighter than the other two.
        uint dim = ImGui.ColorConvertFloat4ToU32(ImGui.ColorConvertU32ToFloat4(tint) * new Vector4(.70f, .70f, .72f, 1f));
        Rail(a, b, Vector2.UnitX, Vector2.UnitY, 0f, tint);
        Rail(b, c, Vector2.UnitY, -Vector2.UnitX, .37f, dim);
        Rail(c, d, -Vector2.UnitX, -Vector2.UnitY, .61f, dim);
        Rail(d, a, -Vector2.UnitY, Vector2.UnitX, .83f, tint);
        if (aged && max.X - min.X > 4 * width && max.Y - min.Y > 2 * width)
        {
            // A narrow inner lip catches light only below the recess. Break the
            // top rail into short stretches of rubbed brass near the rivets.
            Vector2 inset = new(width * .5f);
            dl.AddRect(min + inset, max - inset, Rgba(8, 7, 6, 195), 0, 0, grain);
            dl.AddLine(new(min.X + inset.X, max.Y - inset.Y), max - inset, Rgba(191, 168, 121, 147), grain);
            if (!small)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    var start = new Vector2(sign > 0 ? min.X : max.X, min.Y) + new Vector2(sign * width, 0);
                    dl.AddLine(start, start + new Vector2(sign * width, 0), Rgba(198, 173, 132, 160), grain);
                }
            }
        }
        if (small) return;
        Bolt(a, new Vector2(1, 1)); Bolt(b, new Vector2(-1, 1)); Bolt(c, new Vector2(-1, -1)); Bolt(d, new Vector2(1, -1));

        void Rail(Vector2 start, Vector2 end, Vector2 along, Vector2 inward, float offset, uint color)
        {
            float length = Vector2.Distance(start, end) / (IronLength * grain), inset = width / (IronLength * grain);
            dl.AddImageQuad((nint)_storybookIron.Handle, start, end,
                end + width * (inward - along), start + width * (inward + along),
                new Vector2(offset, v0), new Vector2(offset + length, v0),
                new Vector2(offset + length - inset, v1), new Vector2(offset + inset, v1), color);
        }

        void Bolt(Vector2 corner, Vector2 inward)
        {
            Vector2 middle = corner + inward * (width * .5f);
            Square(middle, 2.5f, Rgba(12, 11, 10));
            Square(middle, 1.5f, Rgba(122, 119, 112));
            Square(middle - new Vector2(grain * .5f), 1f, Rgba(206, 202, 190));
        }

        void Square(Vector2 middle, float half, uint color)
        {
            Vector2 low = middle - new Vector2(half * grain), high = middle + new Vector2(half * grain);
            dl.AddRectFilled(new Vector2(MathF.Round(low.X), MathF.Round(low.Y)),
                new Vector2(MathF.Round(high.X), MathF.Round(high.Y)), color);
        }
    }

    private void DrawStorybookVitals(ImDrawListPtr dl, WorldEntity unit, Vector2 origin, float s)
    {
        float host = s / StorybookVitalsScale;
        DrawStorybookFrame(dl, origin + new Vector2(33, 9) * s, origin + new Vector2(227, 80) * s, host);
        DrawStorybookFrame(dl, origin + new Vector2(40, 14) * s, origin + new Vector2(104, 76) * s, host, small: true);
        var fields = unit.Fields;
        Row(34, "Health", fields.Health, fields.MaxHealth, unit.HealthFraction, new Vector4(.02f, .50f, .03f, 1));
        if (fields.ActiveMaxPower > 0)
        {
            string label = fields.PowerType switch
            {
                1 => "Rage", 2 => "Focus", 3 => "Energy", 4 => "Happiness", _ => "Mana",
            };
            Vector4 color = PowerColor(fields.PowerType);
            Row(55, label, fields.ActivePower, fields.ActiveMaxPower, unit.PowerFraction,
                new Vector4(color.X * .66f, color.Y * .66f, color.Z * .60f, 1));
        }

        void Row(float y, string label, uint current, uint max, float portion, Vector4 color)
        {
            Vector2 min = origin + new Vector2(112, y) * s, size = new Vector2(109, 17) * s;
            dl.AddRectFilled(min, min + size, Rgba(9, 9, 7));
            dl.AddRectFilled(min, min + new Vector2(size.X * Math.Clamp(portion, 0f, 1f), size.Y),
                ImGui.ColorConvertFloat4ToU32(color));
            // One lit line on top and one dark below make a flat fill a bar.
            float grain = StorybookGrain(host);
            float end = min.X + size.X * Math.Clamp(portion, 0f, 1f);
            Vector4 lit = color * 1.45f, dark = color * .55f;
            lit.W = dark.W = 1f;
            dl.AddRectFilled(min, new Vector2(end, min.Y + 2 * grain), ImGui.ColorConvertFloat4ToU32(lit));
            dl.AddRectFilled(new Vector2(min.X, min.Y + size.Y - 2 * grain), new Vector2(end, min.Y + size.Y),
                ImGui.ColorConvertFloat4ToU32(dark));
            DrawStorybookFrame(dl, min, min + size, host, fill: false, small: true);
            string value = $"{current}/{max}";
            const float em = 10;
            uint ivory = Settings.Display.StorybookStyle.Patina ? Rgba(249, 240, 213) : 0xffffffff;
            float width = GameText.MeasurePlain(value, em, s);
            var text = new Vector2(4, (17 - em) * .5f - .5f) * s;
            if (width + GameText.MeasurePlain(label, em, s) < 101 * s)
                GameText.DrawPlain(dl, label, min + text, em, s, ivory, 0xff000000);
            GameText.DrawPlain(dl, value, min + new Vector2(size.X - text.X - width, text.Y), em, s, ivory, 0xff000000);
        }
    }

    /// <summary>The log's panel with a groove for the scroll column on its right.</summary>
    private void DrawStorybookChatPanel(ImDrawListPtr dl, Vector2 root, float s)
    {
        Vector2 size = ChatFrameLaw.FrameScaledSize(s);
        float column = ChatFrameLaw.ControlButtonSize * s;
        Vector2 min = root - new Vector2(9 * s, 8 * s), max = root + size + new Vector2(column + 5 * s, 9 * s);
        DrawStorybookFrame(dl, min, max, s);
        var groove = new Vector2(root.X + size.X + 1 * s, min.Y);
        float grain = StorybookGrain(s);
        dl.AddRectFilled(groove, new Vector2(max.X, max.Y), Rgba(0, 0, 0, 96));
        dl.AddRectFilled(groove, new Vector2(groove.X + grain, max.Y), Rgba(104, 101, 95));
    }
}
