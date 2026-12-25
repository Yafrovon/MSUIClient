using MSUIClient.Net;

namespace MSUIClient.Engine.UI;

/// <summary>
/// The build-5875 decisions around one loot session that need no drawing: which click a corpse
/// takes, when a request is refused before it is sent, what auto-loot takes, which rows ask to
/// bind first, and what closes the window. Behaviour reference: Benilla ui_loot and target/click.
/// </summary>
public static class LootInteractionLaw
{
    public enum CorpseClick { None, Loot, Skin }
    public enum RequestVerdict { Send, Silent, NotStanding }

    public const uint SkinningEffect = 95;
    public const uint BondingOnPickup = 1;
    public const uint UncommonQuality = 2;
    public const byte SlotAllowLoot = 0;
    public const byte SlotRollOngoing = 1;
    public const byte SlotMaster = 2;

    /// <summary>The coin row is quality 0: grey, and never asks to bind.</summary>
    public const uint CoinQuality = 0;

    // Any of these starting on the mover closes the window. Turning with the mouse sends facing
    // only and carries no flag, so mouse-look keeps it.
    private const uint MovementMask = (uint)(MovementFlags.Forward | MovementFlags.Backward |
        MovementFlags.StrafeLeft | MovementFlags.StrafeRight |
        MovementFlags.TurnLeft | MovementFlags.TurnRight |
        MovementFlags.Falling | MovementFlags.FallingFar);

    /// <summary>The loot leg comes first. A rider falls through to the skin leg.</summary>
    public static CorpseClick ClickCorpse(bool mounted, bool lootable, bool skinnable,
        bool knowsSkinning) =>
        !mounted && lootable ? CorpseClick.Loot :
        skinnable && knowsSkinning ? CorpseClick.Skin : CorpseClick.None;

    /// <summary>Mounted and moving are ignored without a word; not standing says so.</summary>
    public static RequestVerdict Request(bool mounted, byte standState, bool moving) =>
        mounted ? RequestVerdict.Silent :
        standState != StandStateUiLaw.Stand ? RequestVerdict.NotStanding :
        moving ? RequestVerdict.Silent : RequestVerdict.Send;

    public static bool IsMoving(uint movementFlags) => (movementFlags & MovementMask) != 0;

    /// <summary>
    /// Movement or leaving the standing pose ends a world loot session. An item opened in the
    /// bags is not tied to a place and stays open. <paramref name="driven"/> is false for a body
    /// this client does not move (the Command View): its own steps must not cut its loot.
    /// </summary>
    public static bool ClosesOnMovement(bool driven, uint movementFlags, bool sourceIsItem) =>
        driven && !sourceIsItem && IsMoving(movementFlags);

    public static bool ClosesOnStandState(byte standState, bool sourceIsItem) =>
        standState != StandStateUiLaw.Stand && !sourceIsItem;

    /// <summary>Closing the window drops the dead body as the target, if it still is one.</summary>
    public static bool DropsTargetOnClose(bool freeView, ulong selection, ulong source,
        bool sourceIsUnit, uint sourceHealth) =>
        !freeView && source != 0 && selection == source && sourceIsUnit && sourceHealth == 0;

    /// <summary>Choosing another target closes the window of the body that was being looted.</summary>
    public static bool ClosesOnTargetChange(bool freeView, ulong source, bool sourceIsUnit,
        ulong newSelection) =>
        !freeView && source != 0 && sourceIsUnit && newSelection != source;

    /// <summary>LOOT_BIND: bind on pickup, uncommon or better. An unknown record does not ask.</summary>
    public static bool AsksToBind(bool known, uint bonding, uint quality) =>
        known && bonding == BondingOnPickup && quality >= UncommonQuality;

    /// <summary>
    /// Auto-loot takes the plain rows only. The first row that binds is asked about; the later
    /// ones stay in the window.
    /// </summary>
    public static (IReadOnlyList<LootItem> Take, LootItem? Ask) Sweep(
        IReadOnlyList<LootItem> rows, Func<uint, bool> asksToBind)
    {
        var take = new List<LootItem>(rows.Count);
        LootItem? ask = null;
        foreach (LootItem row in rows)
        {
            if (row.SlotType != SlotAllowLoot) continue;
            if (!asksToBind(row.ItemId)) take.Add(row);
            else ask ??= row;
        }
        return (take, ask);
    }

    /// <summary>
    /// SMSG_LOOT_RESPONSE's refusal codes. The master-loot answers and the missing player are
    /// about one row, so the window and its latch stay; every other refusal ends the session.
    /// </summary>
    public static (string Key, bool KeepsWindow) Refusal(byte code) => code switch
    {
        4 => ("ERR_LOOT_TOO_FAR", false),
        5 => ("ERR_LOOT_BAD_FACING", false),
        6 => ("ERR_LOOT_LOCKED", false),
        8 => ("ERR_LOOT_NOTSTANDING", false),
        9 => ("ERR_LOOT_STUNNED", false),
        10 => ("ERR_LOOT_PLAYER_NOT_FOUND", true),
        11 => ("ERR_PLAY_TIME_EXCEEDED", false),
        12 => ("ERR_LOOT_MASTER_INV_FULL", true),
        13 => ("ERR_LOOT_MASTER_UNIQUE_ITEM", true),
        14 => ("ERR_LOOT_MASTER_OTHER", true),
        _ => ("ERR_LOOT_DIDNT_KILL", false),
    };

    /// <summary>A second click on a chest, herb or ore while the first still opens it. The age
    /// limit covers an open the server never answered.</summary>
    public static bool RepeatsOpen(bool casting, bool pendingOnSameObject, double ageSeconds) =>
        casting || pendingOnSameObject && ageSeconds < 2;

    /// <summary>One icon per decade of copper.</summary>
    public static string CoinIcon(uint copper) => @"Interface\Icons\INV_Misc_Coin_0" + (copper switch
    {
        < 10 => "5",
        < 100 => "6",
        < 1_000 => "3",
        < 10_000 => "4",
        < 100_000 => "1",
        _ => "2",
    });
}
