using System.Numerics;
using MSUIClient.World.Units;

namespace MSUIClient.Engine.UI;

/// <summary>
/// Rule-owned geometry for MSUI's desktop guild-tabard designer. Benilla currently has no
/// authored TabardFrame surface, so these seats preserve the established MSUI presentation.
/// </summary>
public static class TabardFrameUiLaw
{
    public readonly record struct LogicalRect(float X, float Y, float Width, float Height)
    {
        public Vector2 Min => new(X, Y);
        public Vector2 Size => new(Width, Height);
    }

    public readonly record struct SelectorLayout(
        Vector2 LabelCenter, LogicalRect Previous, LogicalRect Next, Vector2 ValueCenter);

    public static readonly LogicalRect Frame = new(0, 104, 384, 512);
    public static readonly LogicalRect Background = new(23, 76, 316, 325);
    public static readonly Vector2 TitleCenter = new(192, 18);
    public static readonly Vector2 SubtitleCenter = new(192, 44);

    public static SelectorLayout Selector(int index)
    {
        float y = 172 + Math.Clamp(index, 0, 4) * 43;
        return new(new Vector2(274, y), new(218, y + 8, 32, 32),
            new(306, y + 8, 32, 32), new Vector2(278, y + 24));
    }

    public static readonly Vector2 Cost = new(55, 399);
    public static readonly LogicalRect Accept = new(184, 409, 80, 22);
    public static readonly LogicalRect Cancel = new(265, 409, 80, 22);
    public static readonly LogicalRect Close = new(323, 8, 32, 32);

    /// <summary>The character stands left of the selectors, inside the designer's own backdrop.</summary>
    public static readonly LogicalRect Model = new(23, 80, 195, 317);
    public static readonly LogicalRect Portrait = new(7, 6, 60, 60);
    public static readonly LogicalRect RotateLeft = new(26, 367, 35, 35);
    public static readonly LogicalRect RotateRight = new(56, 367, 35, 35);
    public const float GreetingWidth = 250;
    public static readonly Vector2 Greeting = new(77, 39);
    public const float CostMoneyGap = 8;

    /// <summary>What a design costs; the server charges it once per accepted save.</summary>
    public const uint Price = 100_000;
    public const double AnswerSeconds = 5;

    public static readonly string[] SelectorKeys =
        ["EMBLEM_SYMBOL", "EMBLEM_SYMBOL_COLOR", "EMBLEM_BORDER", "EMBLEM_BORDER_COLOR", "EMBLEM_BACKGROUND"];

    public static bool Waiting(double sentAt, double now) => sentAt > 0 && now - sentAt < AnswerSeconds;

    /// <summary>Why a design must not be sent, as the archive key of the sentence; null sends it. A guild whose
    /// record is still on its way counts as undesigned: the server decides.</summary>
    public static string? SaveProblem(IReadOnlyList<uint> design, uint guildId, uint rank, ulong savedKey, uint purse) =>
        !GuildEmblemLaw.InRange(design) ? "ERR_GUILDEMBLEM_INVALID_TABARD_COLORS"
        : guildId == 0 ? "ERR_GUILDEMBLEM_NOGUILD"
        : savedKey != 0 && GuildEmblemLaw.Pack(GuildEmblemLaw.FromWire(design)) == savedKey ? "ERR_GUILDEMBLEM_SAME"
        : rank != 0 ? "ERR_GUILDEMBLEM_NOTGUILDMASTER"
        : purse < Price ? "ERR_GUILDEMBLEM_NOTENOUGHMONEY" : null;

    /// <summary>The sentence for each answer of MSG_SAVE_GUILD_EMBLEM.</summary>
    public static string ResultKey(uint error) => error switch
    {
        0 => "ERR_GUILDEMBLEM_SUCCESS",
        1 => "ERR_GUILDEMBLEM_INVALID_TABARD_COLORS",
        2 => "ERR_GUILDEMBLEM_NOGUILD",
        3 => "ERR_GUILDEMBLEM_NOTGUILDMASTER",
        4 => "ERR_GUILDEMBLEM_NOTENOUGHMONEY",
        _ => "ERR_GUILDEMBLEM_INVALIDVENDOR",
    };

    /// <summary>The guild's own design, or five random picks for a guild that has none.</summary>
    public static uint[] Seed(ulong savedKey, Random random) =>
        GuildEmblemLaw.Unpack(savedKey) is { } saved ? GuildEmblemLaw.Values(saved)
            : [.. GuildEmblemLaw.Counts.Select(count => (uint)random.Next((int)count))];

    /// <summary>Plain stand-ins for a missing string file.</summary>
    public static string Fallback(string key) => key switch
    {
        "ERR_GUILDEMBLEM_SUCCESS" => "The guild emblem is saved.",
        "ERR_GUILDEMBLEM_INVALID_TABARD_COLORS" => "That design is not possible.",
        "ERR_GUILDEMBLEM_NOGUILD" => "You belong to no guild.",
        "ERR_GUILDEMBLEM_SAME" => "Your guild already has this design.",
        "ERR_GUILDEMBLEM_NOTGUILDMASTER" => "Only the guild master may design the tabard.",
        "ERR_GUILDEMBLEM_NOTENOUGHMONEY" => "Not enough money.",
        "ERR_GUILDEMBLEM_INVALIDVENDOR" => "This character cannot save a design.",
        "TABARDVENDORGREETING" => "Design your guild's tabard.",
        "TABARDVENDORNOGUILDGREETING" => "Only a guild master can buy a design. You may look around.",
        "TABARDVENDORCOST" => "Cost:",
        "EMBLEM_SYMBOL" => "Emblem",
        "EMBLEM_SYMBOL_COLOR" => "Emblem Color",
        "EMBLEM_BORDER" => "Border",
        "EMBLEM_BORDER_COLOR" => "Border Color",
        "EMBLEM_BACKGROUND" => "Background",
        "ACCEPT" => "Accept",
        "CANCEL" => "Cancel",
        _ => "",
    };
}
