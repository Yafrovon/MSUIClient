using System.Numerics;

namespace MSUIClient.Engine.UI;

/// <summary>Which flyout is showing at a given nesting depth. None means that depth is closed.</summary>
public enum ChatTabMenuLevel
{
    None, Root, FontSize, Channels, ChannelGuild, ChannelWhisper, ChannelParty,
    SystemMessages, OtherMessages, OtherCreature, OtherLoot,
    CombatMessages, SpellMessages, SpellOtherMessages, PeriodicEffects, JoinedChannels,
}

public enum ChatTabMenuRowKind
{
    Header, Submenu, FontSize, MsgType, LockWindow,
    Channel, RenameWindow, NewWindow, CloseWindow, UndockWindow, DockWindow,
}

/// <summary>
/// One menu row. Header rows are non-interactive section labels (gold, no hover).
/// Submenu rows open a nested ChatTabMenuLevel on hover. FontSize rows carry a point
/// size and render a checkmark when selected. MsgType rows carry a checkbox (visible
/// in this tab) and a color swatch (opens an inline ColorEdit3 popup on click).
/// </summary>
public readonly record struct ChatTabMenuRow(
    string Label,
    ChatTabMenuRowKind Kind = ChatTabMenuRowKind.Submenu,
    ChatTabMenuLevel Nested = ChatTabMenuLevel.None,
    ChatFrameLaw.MsgType? Type = null,
    int FontPt = 0,
    string? LabelKey = null,
    string? Channel = null);

/// <summary>
/// Layout/content for the chat tab right-click settings menu. Rows are wider and the
/// tree is deeper than ChatMenuUiLaw's emote flyout (up to 3 levels: e.g. Channels ->
/// Party -> Raid Warning), so this is its own law rather than an extension of that one.
/// </summary>
public static class ChatTabMenuUiLaw
{
    public const float RowHeight = 16f;
    public const float BorderWidth = 10f;
    public const float BorderHeight = 8f;
    public const float MinContentWidth = 130f;
    public const float SwatchSize = 12f;
    public const float SwatchMargin = 6f;
    public const float CheckWidth = 14f;
    public const float ArrowWidth = 12f;
    public const float NestedX = 4f;
    public const float TimeoutSeconds = 3f;
    public const float ViewportMargin = 4f;

    public static readonly ChatTabMenuRow[] Root =
    [
        new("Lock Window", ChatTabMenuRowKind.LockWindow),
        new("Font Size", Nested: ChatTabMenuLevel.FontSize),
        new("Filters", ChatTabMenuRowKind.Header),
        new("Channels", Nested: ChatTabMenuLevel.Channels),
        new("System Messages", Nested: ChatTabMenuLevel.SystemMessages),
        new("Other Messages", Nested: ChatTabMenuLevel.OtherMessages),
        new("Combat Messages", Nested: ChatTabMenuLevel.CombatMessages, LabelKey: "COMBAT_MESSAGES"),
        new("Spell Messages", Nested: ChatTabMenuLevel.SpellMessages, LabelKey: "SPELL_MESSAGES"),
        new("Other Spell Messages", Nested: ChatTabMenuLevel.SpellOtherMessages,
            LabelKey: "SPELL_OTHER_MESSAGES"),
        new("Periodic Effects", Nested: ChatTabMenuLevel.PeriodicEffects, LabelKey: "PERIODIC_MESSAGES"),
    ];

    /// <summary>The root menu of one window. The lock row moves the dock through the HUD layout
    /// editor, so an undocked window, which moves by its tab, has none.</summary>
    public static IReadOnlyList<ChatTabMenuRow> RootFor(bool main, bool docked, bool full)
    {
        var rows = new List<ChatTabMenuRow>(Root.Length + 4);
        if (docked) rows.Add(Root[0]);
        rows.Add(new("Rename Window", ChatTabMenuRowKind.RenameWindow, LabelKey: "RENAME_CHAT_WINDOW"));
        if (!full) rows.Add(new("New Window", ChatTabMenuRowKind.NewWindow, LabelKey: "NEW_CHAT_WINDOW"));
        if (!main)
        {
            rows.Add(new("Close Window", ChatTabMenuRowKind.CloseWindow, LabelKey: "CLOSE_CHAT_WINDOW"));
            rows.Add(docked ? new("Undock Window", ChatTabMenuRowKind.UndockWindow)
                : new("Dock Window", ChatTabMenuRowKind.DockWindow));
        }
        rows.AddRange(Root.Skip(1));
        return rows;
    }

    public static readonly ChatTabMenuRow[] FontSizes =
    [
        new("12 pt", ChatTabMenuRowKind.FontSize, FontPt: 12),
        new("14 pt", ChatTabMenuRowKind.FontSize, FontPt: 14),
        new("16 pt", ChatTabMenuRowKind.FontSize, FontPt: 16),
        new("18 pt", ChatTabMenuRowKind.FontSize, FontPt: 18),
    ];

    private static ChatTabMenuRow MsgRow(string label, ChatFrameLaw.MsgType type,
        ChatTabMenuLevel nested = ChatTabMenuLevel.None) =>
        new(label, ChatTabMenuRowKind.MsgType, nested, type);

    public static readonly ChatTabMenuRow[] Channels =
    [
        MsgRow("Say", ChatFrameLaw.MsgType.Say),
        MsgRow("Yell", ChatFrameLaw.MsgType.Yell),
        MsgRow("Guild", ChatFrameLaw.MsgType.Guild, ChatTabMenuLevel.ChannelGuild),
        MsgRow("Whisper", ChatFrameLaw.MsgType.Whisper, ChatTabMenuLevel.ChannelWhisper),
        MsgRow("Party", ChatFrameLaw.MsgType.Party, ChatTabMenuLevel.ChannelParty),
        MsgRow("Channels", ChatFrameLaw.MsgType.Channel, ChatTabMenuLevel.JoinedChannels)
            with { LabelKey = "CHANNELS" },
    ];

    public static readonly ChatTabMenuRow[] ChannelGuild =
    [
        MsgRow("Guild", ChatFrameLaw.MsgType.Guild),
        MsgRow("Officer", ChatFrameLaw.MsgType.Officer),
    ];

    public static readonly ChatTabMenuRow[] ChannelWhisper =
    [
        MsgRow("Incoming Whisper", ChatFrameLaw.MsgType.Whisper),
        MsgRow("Whisper", ChatFrameLaw.MsgType.WhisperInform),
    ];

    public static readonly ChatTabMenuRow[] ChannelParty =
    [
        MsgRow("Party", ChatFrameLaw.MsgType.Party),
        MsgRow("Raid", ChatFrameLaw.MsgType.Raid),
        MsgRow("Raid Leader", ChatFrameLaw.MsgType.RaidLeader),
        MsgRow("Raid Warning", ChatFrameLaw.MsgType.RaidWarning),
        MsgRow("Battleground", ChatFrameLaw.MsgType.Battleground),
        MsgRow("Battleground Leader", ChatFrameLaw.MsgType.BattlegroundLeader),
    ];

    public static readonly ChatTabMenuRow[] SystemMessages =
    [
        MsgRow("System", ChatFrameLaw.MsgType.System),
        MsgRow("AFK", ChatFrameLaw.MsgType.Afk),
        MsgRow("DND", ChatFrameLaw.MsgType.Dnd),
        MsgRow("Ignored", ChatFrameLaw.MsgType.Ignored),
        MsgRow("Channel List", ChatFrameLaw.MsgType.ChannelList),
        MsgRow("Neutral zone message", ChatFrameLaw.MsgType.BgSystemNeutral),
        MsgRow("Alliance zone message", ChatFrameLaw.MsgType.BgSystemAlliance),
        MsgRow("Horde zone message", ChatFrameLaw.MsgType.BgSystemHorde),
    ];

    public static readonly ChatTabMenuRow[] OtherMessages =
    [
        new("Creature", ChatTabMenuRowKind.Submenu, ChatTabMenuLevel.OtherCreature),
        MsgRow("Skill", ChatFrameLaw.MsgType.Skill),
        MsgRow("Faction", ChatFrameLaw.MsgType.CombatFactionChange),
        new("Loot", ChatTabMenuRowKind.Submenu, ChatTabMenuLevel.OtherLoot),
    ];

    public static readonly ChatTabMenuRow[] OtherCreature =
    [
        MsgRow("Creature Say", ChatFrameLaw.MsgType.MonsterSay),
        MsgRow("Creature Yell", ChatFrameLaw.MsgType.MonsterYell),
        MsgRow("Creature Emote", ChatFrameLaw.MsgType.MonsterEmote),
        MsgRow("Creature Whisper", ChatFrameLaw.MsgType.MonsterWhisper),
        MsgRow("Raid Boss Emote", ChatFrameLaw.MsgType.RaidBossEmote),
    ];

    public static readonly ChatTabMenuRow[] OtherLoot =
    [
        MsgRow("Item Loot", ChatFrameLaw.MsgType.Loot),
        MsgRow("Money Loot", ChatFrameLaw.MsgType.Money),
    ];

    // The combat log's types in 1.12's menu order, named by the archives' own CHAT_MSG_ strings.
    public static readonly ChatTabMenuRow[] CombatMessages =
    [
        LogRow("Misc", "COMBAT_MISC_INFO", ChatFrameLaw.MsgType.CombatMiscInfo),
        LogRow("Self hits", "COMBAT_SELF_HITS", ChatFrameLaw.MsgType.CombatSelfHits),
        LogRow("Self misses", "COMBAT_SELF_MISSES", ChatFrameLaw.MsgType.CombatSelfMisses),
        LogRow("Pet hits", "COMBAT_PET_HITS", ChatFrameLaw.MsgType.CombatPetHits),
        LogRow("Pet misses", "COMBAT_PET_MISSES", ChatFrameLaw.MsgType.CombatPetMisses),
        LogRow("Party hits", "COMBAT_PARTY_HITS", ChatFrameLaw.MsgType.CombatPartyHits),
        LogRow("Party misses", "COMBAT_PARTY_MISSES", ChatFrameLaw.MsgType.CombatPartyMisses),
        LogRow("Friendly hits", "COMBAT_FRIENDLYPLAYER_HITS", ChatFrameLaw.MsgType.CombatFriendlyPlayerHits),
        LogRow("Friendly misses", "COMBAT_FRIENDLYPLAYER_MISSES", ChatFrameLaw.MsgType.CombatFriendlyPlayerMisses),
        LogRow("Hostile hits", "COMBAT_HOSTILEPLAYER_HITS", ChatFrameLaw.MsgType.CombatHostilePlayerHits),
        LogRow("Hostile misses", "COMBAT_HOSTILEPLAYER_MISSES", ChatFrameLaw.MsgType.CombatHostilePlayerMisses),
        LogRow("Hits on you", "COMBAT_CREATURE_VS_SELF_HITS", ChatFrameLaw.MsgType.CombatCreatureVsSelfHits),
        LogRow("Misses on you", "COMBAT_CREATURE_VS_SELF_MISSES", ChatFrameLaw.MsgType.CombatCreatureVsSelfMisses),
        LogRow("Hits on party", "COMBAT_CREATURE_VS_PARTY_HITS", ChatFrameLaw.MsgType.CombatCreatureVsPartyHits),
        LogRow("Misses on party", "COMBAT_CREATURE_VS_PARTY_MISSES", ChatFrameLaw.MsgType.CombatCreatureVsPartyMisses),
        LogRow("Hits on creatures", "COMBAT_CREATURE_VS_CREATURE_HITS", ChatFrameLaw.MsgType.CombatCreatureVsCreatureHits),
        LogRow("Misses on creatures", "COMBAT_CREATURE_VS_CREATURE_MISSES", ChatFrameLaw.MsgType.CombatCreatureVsCreatureMisses),
        LogRow("Friendly deaths", "COMBAT_FRIENDLY_DEATH", ChatFrameLaw.MsgType.CombatFriendlyDeath),
        LogRow("Hostile deaths", "COMBAT_HOSTILE_DEATH", ChatFrameLaw.MsgType.CombatHostileDeath),
        LogRow("Experience", "COMBAT_XP_GAIN", ChatFrameLaw.MsgType.CombatXpGain),
        LogRow("Honor", "COMBAT_HONOR_GAIN", ChatFrameLaw.MsgType.CombatHonorGain),
        LogRow("Faction", "COMBAT_FACTION_CHANGE", ChatFrameLaw.MsgType.CombatFactionChange),
    ];

    public static readonly ChatTabMenuRow[] SpellMessages =
    [
        LogRow("Self damage", "SPELL_SELF_DAMAGE", ChatFrameLaw.MsgType.SpellSelfDamage),
        LogRow("Self buffs", "SPELL_SELF_BUFF", ChatFrameLaw.MsgType.SpellSelfBuff),
        LogRow("Pet damage", "SPELL_PET_DAMAGE", ChatFrameLaw.MsgType.SpellPetDamage),
        LogRow("Pet buffs", "SPELL_PET_BUFF", ChatFrameLaw.MsgType.SpellPetBuff),
        LogRow("Party damage", "SPELL_PARTY_DAMAGE", ChatFrameLaw.MsgType.SpellPartyDamage),
        LogRow("Party buffs", "SPELL_PARTY_BUFF", ChatFrameLaw.MsgType.SpellPartyBuff),
        LogRow("Friendly damage", "SPELL_FRIENDLYPLAYER_DAMAGE", ChatFrameLaw.MsgType.SpellFriendlyPlayerDamage),
        LogRow("Friendly buffs", "SPELL_FRIENDLYPLAYER_BUFF", ChatFrameLaw.MsgType.SpellFriendlyPlayerBuff),
        LogRow("Hostile damage", "SPELL_HOSTILEPLAYER_DAMAGE", ChatFrameLaw.MsgType.SpellHostilePlayerDamage),
        LogRow("Hostile buffs", "SPELL_HOSTILEPLAYER_BUFF", ChatFrameLaw.MsgType.SpellHostilePlayerBuff),
        LogRow("Damage on you", "SPELL_CREATURE_VS_SELF_DAMAGE", ChatFrameLaw.MsgType.SpellCreatureVsSelfDamage),
        LogRow("Buffs on you", "SPELL_CREATURE_VS_SELF_BUFF", ChatFrameLaw.MsgType.SpellCreatureVsSelfBuff),
        LogRow("Damage on party", "SPELL_CREATURE_VS_PARTY_DAMAGE", ChatFrameLaw.MsgType.SpellCreatureVsPartyDamage),
        LogRow("Buffs on party", "SPELL_CREATURE_VS_PARTY_BUFF", ChatFrameLaw.MsgType.SpellCreatureVsPartyBuff),
        LogRow("Damage on creatures", "SPELL_CREATURE_VS_CREATURE_DAMAGE", ChatFrameLaw.MsgType.SpellCreatureVsCreatureDamage),
        LogRow("Buffs on creatures", "SPELL_CREATURE_VS_CREATURE_BUFF", ChatFrameLaw.MsgType.SpellCreatureVsCreatureBuff),
    ];

    public static readonly ChatTabMenuRow[] SpellOtherMessages =
    [
        LogRow("Crafting", "SPELL_TRADESKILLS", ChatFrameLaw.MsgType.SpellTradeskills),
        LogRow("Damage shields on you", "SPELL_DAMAGESHIELDS_ON_SELF", ChatFrameLaw.MsgType.SpellDamageShieldsOnSelf),
        LogRow("Damage shields on others", "SPELL_DAMAGESHIELDS_ON_OTHERS", ChatFrameLaw.MsgType.SpellDamageShieldsOnOthers),
        LogRow("Auras fading, you", "SPELL_AURA_GONE_SELF", ChatFrameLaw.MsgType.SpellAuraGoneSelf),
        LogRow("Auras fading, party", "SPELL_AURA_GONE_PARTY", ChatFrameLaw.MsgType.SpellAuraGoneParty),
        LogRow("Auras fading, others", "SPELL_AURA_GONE_OTHER", ChatFrameLaw.MsgType.SpellAuraGoneOther),
        LogRow("Enchantments", "SPELL_ITEM_ENCHANTMENTS", ChatFrameLaw.MsgType.SpellItemEnchantments),
        LogRow("Broken auras", "SPELL_BREAK_AURA", ChatFrameLaw.MsgType.SpellBreakAura),
        LogRow("Your failed casts", "SPELL_FAILED_LOCALPLAYER", ChatFrameLaw.MsgType.SpellFailedLocalPlayer),
    ];

    public static readonly ChatTabMenuRow[] PeriodicEffects =
    [
        LogRow("Self damage", "SPELL_PERIODIC_SELF_DAMAGE", ChatFrameLaw.MsgType.SpellPeriodicSelfDamage),
        LogRow("Self buffs", "SPELL_PERIODIC_SELF_BUFFS", ChatFrameLaw.MsgType.SpellPeriodicSelfBuffs),
        LogRow("Party damage", "SPELL_PERIODIC_PARTY_DAMAGE", ChatFrameLaw.MsgType.SpellPeriodicPartyDamage),
        LogRow("Party buffs", "SPELL_PERIODIC_PARTY_BUFFS", ChatFrameLaw.MsgType.SpellPeriodicPartyBuffs),
        LogRow("Friendly damage", "SPELL_PERIODIC_FRIENDLYPLAYER_DAMAGE", ChatFrameLaw.MsgType.SpellPeriodicFriendlyPlayerDamage),
        LogRow("Friendly buffs", "SPELL_PERIODIC_FRIENDLYPLAYER_BUFFS", ChatFrameLaw.MsgType.SpellPeriodicFriendlyPlayerBuffs),
        LogRow("Hostile damage", "SPELL_PERIODIC_HOSTILEPLAYER_DAMAGE", ChatFrameLaw.MsgType.SpellPeriodicHostilePlayerDamage),
        LogRow("Hostile buffs", "SPELL_PERIODIC_HOSTILEPLAYER_BUFFS", ChatFrameLaw.MsgType.SpellPeriodicHostilePlayerBuffs),
        LogRow("Creature damage", "SPELL_PERIODIC_CREATURE_DAMAGE", ChatFrameLaw.MsgType.SpellPeriodicCreatureDamage),
        LogRow("Creature buffs", "SPELL_PERIODIC_CREATURE_BUFFS", ChatFrameLaw.MsgType.SpellPeriodicCreatureBuffs),
    ];

    private static ChatTabMenuRow LogRow(string label, string key, ChatFrameLaw.MsgType type) =>
        new(label, ChatTabMenuRowKind.MsgType, ChatTabMenuLevel.None, type,
            LabelKey: "CHAT_MSG_" + key);

    public static IReadOnlyList<ChatTabMenuRow> Rows(ChatTabMenuLevel level) => level switch
    {
        ChatTabMenuLevel.Root => Root,
        ChatTabMenuLevel.FontSize => FontSizes,
        ChatTabMenuLevel.Channels => Channels,
        ChatTabMenuLevel.ChannelGuild => ChannelGuild,
        ChatTabMenuLevel.ChannelWhisper => ChannelWhisper,
        ChatTabMenuLevel.ChannelParty => ChannelParty,
        ChatTabMenuLevel.SystemMessages => SystemMessages,
        ChatTabMenuLevel.OtherMessages => OtherMessages,
        ChatTabMenuLevel.OtherCreature => OtherCreature,
        ChatTabMenuLevel.OtherLoot => OtherLoot,
        ChatTabMenuLevel.CombatMessages => CombatMessages,
        ChatTabMenuLevel.SpellMessages => SpellMessages,
        ChatTabMenuLevel.SpellOtherMessages => SpellOtherMessages,
        ChatTabMenuLevel.PeriodicEffects => PeriodicEffects,
        _ => [],
    };

    /// <summary>Content width in logical px, wide enough for the longest label in this row set.</summary>
    public static float ContentWidth(IReadOnlyList<ChatTabMenuRow> rows,
        Func<ChatTabMenuRow, float> measure)
    {
        float widest = MinContentWidth;
        foreach (ChatTabMenuRow row in rows)
        {
            float w = measure(row) + CheckWidth + SwatchMargin + SwatchSize + ArrowWidth;
            if (w > widest) widest = w;
        }
        return widest;
    }

    public static float CardHeight(int rows) => rows * RowHeight + BorderHeight * 2f;
    public static Vector2 CardSize(int rows, float contentWidth) =>
        new(contentWidth + BorderWidth * 2f, CardHeight(rows));

    public static Vector2 RowOrigin(int index, float contentWidth) =>
        new(BorderWidth, BorderHeight + index * RowHeight);
    public static Vector2 RowSize(float contentWidth) => new(contentWidth, RowHeight);
    public static Vector2 TextOrigin(int index, float contentWidth) =>
        RowOrigin(index, contentWidth) + new Vector2(CheckWidth, 2f);
    public static Vector2 SwatchOrigin(int index, float contentWidth) =>
        RowOrigin(index, contentWidth) + new Vector2(contentWidth - ArrowWidth - SwatchMargin - SwatchSize, 2f);
    public static Vector2 CheckOrigin(int index, float contentWidth) =>
        RowOrigin(index, contentWidth) + new Vector2(0f, 2f);

    public static Vector2 RootOrigin(Vector2 tabTopLeft, int rows, float contentWidth, Vector2 displaySize) =>
        Clamp(new Vector2(tabTopLeft.X, tabTopLeft.Y - CardHeight(rows)),
            CardSize(rows, contentWidth), displaySize);

    /// <summary>Nested flyout's TOPLEFT anchors to the parent row's TOPRIGHT, nudged in by NestedX.</summary>
    public static Vector2 SubmenuOrigin(Vector2 parentOrigin, int parentRow, float parentContentWidth,
        int childRows, float childContentWidth, Vector2 displaySize)
    {
        Vector2 desired = parentOrigin + new Vector2(
            BorderWidth + parentContentWidth + NestedX,
            RowOrigin(parentRow, parentContentWidth).Y - BorderHeight);
        return Clamp(desired, CardSize(childRows, childContentWidth), displaySize);
    }

    public static int HitRow(Vector2 point, Vector2 origin, int rows, float contentWidth)
    {
        Vector2 local = point - origin;
        if (local.X < 0f || local.X >= contentWidth + BorderWidth * 2f ||
            local.Y < BorderHeight || local.Y >= BorderHeight + rows * RowHeight)
            return -1;
        return Math.Clamp((int)((local.Y - BorderHeight) / RowHeight), 0, rows - 1);
    }

    public static bool Contains(Vector2 point, Vector2 origin, int rows, float contentWidth)
    {
        Vector2 size = CardSize(rows, contentWidth);
        return point.X >= origin.X && point.X < origin.X + size.X &&
               point.Y >= origin.Y && point.Y < origin.Y + size.Y;
    }

    private static Vector2 Clamp(Vector2 desired, Vector2 size, Vector2 display)
    {
        float maxX = MathF.Max(ViewportMargin, display.X - size.X - ViewportMargin);
        float maxY = MathF.Max(ViewportMargin, display.Y - size.Y - ViewportMargin);
        return new(Math.Clamp(desired.X, ViewportMargin, maxX),
            Math.Clamp(desired.Y, ViewportMargin, maxY));
    }
}
