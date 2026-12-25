using System.Numerics;
using System.Text;
using MSUIClient.Net;

namespace MSUIClient.Engine.UI;

/// <summary>
/// Guild charters: who may do what with one, the words for every answer, and the seats of the guild master's
/// window and the signature sheet. Words are named by their key in the player's own archive; the short texts here
/// only stand in when that file cannot be read.
/// </summary>
public static class PetitionUiLaw
{
    public const uint CharterItemFlag = 0x2000;
    public const uint CharterEntry = 5863;
    public const int NameLetters = 24;
    public const int MinNameLetters = 2;
    public const int SheetRows = 9;
    public const byte GossipPetitionIcon = 7, GossipTabardIcon = 8;
    /// <summary>How long one press owns the send when the server says nothing back.</summary>
    public const double AnswerSeconds = 5;

    public const string RenamePopupType = "RENAME_GUILD";
    public static readonly StaticPopupCoordinatorLaw.Definition RenameDefinition = new(RenamePopupType,
        HideOnEscape: true, HasAccept: true, HasOnShow: true, HasOnHide: true,
        HasEditBox: true, HasEditBoxEnter: true, Exclusive: true);

    public static bool IsCharter(uint itemEntry, uint itemFlags) =>
        itemEntry == CharterEntry || (itemFlags & CharterItemFlag) != 0;

    /// <summary>The window opens only at an NPC that can take the charter back as well: the server sells to nobody
    /// at a petitioner who is not a tabard designer, and says nothing about it.</summary>
    public static bool SellsCharters(uint npcFlags) =>
        (npcFlags & WorldCursorUiLaw.Petitioner) != 0 && (npcFlags & WorldCursorUiLaw.TabardDesigner) != 0;

    /// <summary>The guild window services the server answers on the acting body's own session, where a driven
    /// character has nobody to read them. Other NPCs use the same icons for plain talk, so the NPC has to offer the
    /// service too.</summary>
    public static bool OwnCharacterService(byte gossipIcon, uint npcFlags) =>
        gossipIcon == GossipPetitionIcon && (npcFlags & WorldCursorUiLaw.Petitioner) != 0 ||
        gossipIcon == GossipTabardIcon && (npcFlags & WorldCursorUiLaw.TabardDesigner) != 0;

    // ---- the name -----------------------------------------------------------------------------------------

    /// <summary>Null when the name may go to the server, else the key of what is wrong with it. The server still
    /// has the last word on reserved names, foreign letters and names already taken.</summary>
    public static string? NameProblem(string name)
    {
        if (name.Trim(' ').Length == 0) return "ERR_GUILD_ENTER_NAME";
        if (name[0] == ' ' || name[^1] == ' ') return "ERR_GUILD_NAME_INVALID_SPACE";
        if (name.Contains("  ", StringComparison.Ordinal)) return "ERR_GUILD_NAME_NAME_CONSECUTIVE_SPACES";
        if (Letters(name) < MinNameLetters) return "ERR_GUILD_NAME_TOO_SHORT";
        if (Letters(name) > NameLetters) return NameTooLongKey;
        return name.Any(char.IsControl) ? "ERR_GUILD_NAME_INVALID" : null;
    }

    private static int Letters(string text) => text.EnumerateRunes().Count();

    /// <summary>What an edit box holds, up to the first zero.</summary>
    public static string ReadName(byte[] buffer)
    {
        int length = Array.IndexOf(buffer, (byte)0);
        return Encoding.UTF8.GetString(buffer, 0, length < 0 ? buffer.Length : length);
    }

    // ---- buying and handing in ---------------------------------------------------------------------------

    /// <summary>The reason a purchase must not be sent, or null. The server answers the first two with silence.</summary>
    public static string? BuyProblem(bool inGuild, bool ownsCharter, string name, uint purse, uint cost) =>
        inGuild ? "ERR_ALREADY_IN_GUILD"
        : ownsCharter ? OwnsCharterKey
        : NameProblem(name) ?? (purse < cost ? "ERR_NOT_ENOUGH_MONEY" : null);

    /// <summary>1.12 has no sentence for these two, so they are ours.</summary>
    public const string OwnsCharterKey = "MSUI_OWNS_CHARTER", NameTooLongKey = "MSUI_GUILD_NAME_TOO_LONG";

    public static string? TurnInProblem(bool inGuild, bool ownsCharter) =>
        inGuild ? "ERR_ALREADY_IN_GUILD" : ownsCharter ? null : "ERR_NO_GUILD_CHARTER";

    // ---- the sheet ---------------------------------------------------------------------------------------

    /// <summary>One press owns the send until an answer or the timeout, so nothing is paid or sent twice.</summary>
    public static bool Waiting(double sentAt, double now) => sentAt > 0 && now - sentAt < AnswerSeconds;

    public static bool CanSign(PetitionSignatures sheet, ulong self, uint maxSignatures) =>
        self != 0 && sheet.Owner != self && sheet.Signers.Count < maxSignatures && !sheet.Signers.Contains(self);

    public static bool CanRequest(PetitionSignatures sheet, uint maxSignatures) =>
        sheet.Signers.Count < maxSignatures;

    /// <summary>Closing another player's charter tells them no, unless it was signed or the signature is on its
    /// way. Your own charter, or a session that ended, tells nobody anything.</summary>
    public static bool DeclinesOnClose(PetitionSignatures sheet, ulong self, bool signSent) =>
        self != 0 && sheet.Owner != self && !signSent && !sheet.Signers.Contains(self);

    public enum OfferOutcome { Send, Silent, Refuse }

    public readonly record struct OfferTarget(bool Exists, bool IsPlayer, bool IsSelf, bool OtherFaction, bool InGuild);

    /// <summary>The checks before a signature is asked for, in the stock order.</summary>
    public static (OfferOutcome Outcome, string Key) Offer(OfferTarget target) =>
        !target.Exists ? (OfferOutcome.Refuse, "ERR_OUT_OF_RANGE")
        : !target.IsPlayer ? (OfferOutcome.Silent, "")
        : target.IsSelf ? (OfferOutcome.Refuse, "ERR_PETITION_CREATOR")
        : target.OtherFaction ? (OfferOutcome.Refuse, "ERR_GUILD_NOT_ALLIED")
        : target.InGuild ? (OfferOutcome.Refuse, "ERR_ALREADY_IN_GUILD_S")
        : (OfferOutcome.Send, "ERR_PETITION_OFFERED_S");

    /// <summary>A server answer: the words' key, whether they are an error, and whether the sheet closes.</summary>
    public readonly record struct Answer(string Key, bool Error, bool Closes);

    /// <summary>The signer's own answer.</summary>
    public static Answer SignAnswer(uint result) => result switch
    {
        0 => new("ERR_PETITION_SIGNED", false, true),
        1 => new("ERR_PETITION_ALREADY_SIGNED", true, true),
        2 => new("ERR_PETITION_IN_GUILD", true, true),
        3 => new("ERR_PETITION_CREATOR", true, true),
        4 => new("ERR_PETITION_NOT_ENOUGH_SIGNATURES", true, false),
        _ => new("ERR_PETITION_NOT_SAME_SERVER", true, true),
    };

    /// <summary>What handing the charter in came to; Closes is the guild master's window.</summary>
    public static Answer TurnInAnswer(uint result) => result switch
    {
        0 => new("", false, true),
        2 => new("ERR_PETITION_IN_GUILD", true, false),
        _ => new("ERR_PETITION_NOT_ENOUGH_SIGNATURES", true, false),
    };

    public static PetitionSignatures WithSigner(PetitionSignatures sheet, ulong signer) =>
        sheet.Signers.Contains(signer) ? sheet : sheet with { Signers = [.. sheet.Signers, signer] };

    /// <summary>Plain stand-ins for a missing string file.</summary>
    public static string Fallback(string key) => key switch
    {
        OwnsCharterKey => "You already have a guild charter. Finish it, or destroy it to start another.",
        NameTooLongKey => "A guild name has at most 24 letters.",
        "ERR_GUILD_ENTER_NAME" => "Type a guild name first.",
        "ERR_GUILD_NAME_INVALID_SPACE" => "The name starts or ends with a space.",
        "ERR_GUILD_NAME_NAME_CONSECUTIVE_SPACES" => "The name has two spaces in a row.",
        "ERR_GUILD_NAME_TOO_SHORT" => "The name is too short.",
        "ERR_GUILD_NAME_INVALID" => "The name is not allowed.",
        "ERR_NOT_ENOUGH_MONEY" => "Not enough money.",
        "ERR_ALREADY_IN_GUILD" or "ERR_PETITION_IN_GUILD" => "You belong to a guild already.",
        "ERR_ALREADY_IN_GUILD_S" => "%s belongs to a guild already.",
        "ERR_NO_GUILD_CHARTER" => "You carry no guild charter.",
        "ERR_OUT_OF_RANGE" => "Select a player nearby.",
        "ERR_GUILD_NOT_ALLIED" => "That player is on the other side.",
        "ERR_PETITION_CREATOR" => "Your own charter needs other signatures.",
        "ERR_PETITION_OFFERED_S" => "You asked %s to sign.",
        "ERR_PETITION_SIGNED" => "You signed the charter.",
        "ERR_PETITION_SIGNED_S" => "%s signed your charter.",
        "ERR_PETITION_DECLINED_S" => "%s would not sign your charter.",
        "ERR_PETITION_ALREADY_SIGNED" => "This charter has your signature already.",
        "ERR_PETITION_NOT_ENOUGH_SIGNATURES" => "The charter needs more signatures.",
        "ERR_PETITION_NOT_SAME_SERVER" => "That player cannot sign here.",
        "GUILD_CHARTER_TEMPLATE" => "%s Charter",
        "GUILD_REGISTRAR_PURCHASE_TEXT" => "Name your guild, buy the charter and bring it back signed.",
        "GUILD_PETITION_LEADER_INSTRUCTIONS" => "Select a player and ask for a signature. Hand the full charter in to the guild master.",
        "GUILD_PETITION_MEMBER_INSTRUCTIONS" => "Sign to become a founding member.",
        "GUILD_CHARTER_PURCHASE" => "Buy a charter",
        "GUILD_CHARTER_REGISTER" => "Hand in a charter",
        "AVAILABLE_SERVICES" => "Services",
        "COSTS_LABEL" => "Cost:",
        "PURCHASE" => "Buy",
        "GUILD_NAME" => "Guild",
        "GUILD_RANK0_DESC" => "Leader",
        "MEMBERS" => "Members",
        "NOT_YET_SIGNED" => "(open)",
        "REQUEST_SIGNATURE" => "Ask to Sign",
        "RENAME_GUILD" => "Rename",
        "RENAME_GUILD_LABEL" => "New guild name:",
        "SIGN_CHARTER" => "Sign",
        "CLOSE" => "Close",
        "CANCEL" => "Cancel",
        "ACCEPT" => "Accept",
        _ => "",
    };

    // ---- seats (FrameXML GuildRegistrarFrame and PetitionFrame, top-left origin) ---------------------------

    public readonly record struct LogicalRect(float X, float Y, float Width, float Height)
    {
        public Vector2 Min => new(X, Y);
        public Vector2 Size => new(Width, Height);
    }

    private const float FrameWidth = 384, FrameHeight = 512, BottomRowY = FrameHeight - 72 - 22;

    public static readonly LogicalRect Frame = new(0, 104, FrameWidth, FrameHeight);
    public static readonly LogicalRect Close = new(326, 14, 32, 32);
    public static readonly Vector2 TitleCenter = new(192, 30);

    public static readonly LogicalRect RegistrarPortrait = new(7, 6, 60, 60);
    public static readonly LogicalRect RegistrarPatch = new(22, FrameHeight - 68 - 64, 128, 64);
    public static readonly Vector2 ServicesText = new(35, 100);
    /// <summary>The rows hang 10 below the heading and 10 to its left.</summary>
    public static readonly Vector2 ServiceRowOffset = new(-10, 10);
    public static readonly Vector2 ServiceRowSize = new(300, 16);
    public static readonly Vector2 ServiceBulletSize = new(16, 16);
    public static readonly Vector2 ServiceTextOffset = new(20, 0);
    public static readonly Vector2 PurchaseText = new(35, 95);
    public const float PurchaseTextWidth = 270;
    public const float PurchaseGap = 5;
    public const float CostMoneyGap = 15;
    public static readonly Vector2 NameBoxSize = new(130, 32);
    public static readonly LogicalRect Purchase = new(22, BottomRowY, 85, 22);
    public static readonly LogicalRect Cancel = new(FrameWidth - 40 - 75, BottomRowY, 75, 22);

    public static readonly LogicalRect SheetIcon = new(10, 8, 58, 58);
    public static readonly Vector2 SheetTitleCenter = new(202, 31);
    public static readonly Vector2 SheetBody = new(30, 95);
    public const float SheetWidth = 285;
    public const float SheetSectionGap = 5;
    public const float SheetInstructionsGap = 10;
    public static readonly LogicalRect Sign = new(22, BottomRowY, 110, 22);
    public static readonly LogicalRect Request = new(22, BottomRowY, 140, 22);
    /// <summary>Fills the gap between Request and Close.</summary>
    public static readonly LogicalRect Rename = new(Request.X + Request.Width - 3, BottomRowY,
        Cancel.X - (Request.X + Request.Width - 3), 22);
}
