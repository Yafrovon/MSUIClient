using System.Globalization;

namespace MSUIClient.Engine.UI;

/// <summary>
/// What a mail that no player wrote says: who it is from, what an auction house's coded subject
/// and body mean, and what a result from the server shows. Keys are GlobalStrings names.
/// </summary>
public static class MailContentLaw
{
    public const byte FromPlayer = 0, FromAuction = 2, FromCreature = 3, FromGameObject = 4;
    public const uint GameMasterStationery = 61;
    public const uint CheckedCodPayment = 0x8;

    public const uint Outbid = 0, Won = 1, Sold = 2, Expired = 3;

    /// <summary>An auction mail's subject on the wire: item, suffix and what happened to it.</summary>
    public readonly record struct AuctionSubject(uint Item, int RandomProperty, uint Outcome)
    {
        public bool HasInvoice => Outcome is Won or Sold;

        public string? FormatKey => Outcome switch
        {
            Outbid => "AUCTION_OUTBID_MAIL_SUBJECT",
            Won => "AUCTION_WON_MAIL_SUBJECT",
            Sold => "AUCTION_SOLD_MAIL_SUBJECT",
            Expired => "AUCTION_EXPIRED_MAIL_SUBJECT",
            4 or 5 => "AUCTION_REMOVED_MAIL_SUBJECT",
            _ => null,
        };
    }

    /// <summary>The other party and the money of a finished auction.</summary>
    public readonly record struct Invoice(ulong OtherParty, uint Bid, uint Buyout, uint Deposit, uint HouseCut)
    {
        public bool BoughtOut => Bid == Buyout;
        public uint Received => (uint)Math.Clamp((long)Bid + Deposit - HouseCut, 0, uint.MaxValue);
    }

    public static AuctionSubject? ParseSubject(byte messageType, string subject)
    {
        if (messageType != FromAuction) return null;
        string[] parts = subject.Split(':');
        return parts.Length >= 3 &&
            uint.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out uint item) && item != 0 &&
            int.TryParse(parts[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int property) &&
            uint.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out uint outcome)
            ? new(item, property, outcome) : null;
    }

    /// <summary>The body: the other party in hexadecimal, then bid, buyout, deposit and cut.</summary>
    public static Invoice? ParseInvoice(string body)
    {
        string[] parts = body.Split(':');
        if (!ulong.TryParse(parts[0].Trim(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture,
                out ulong party)) return null;
        uint Money(int index) => index < parts.Length && uint.TryParse(parts[index].Trim(), NumberStyles.None,
            CultureInfo.InvariantCulture, out uint value) ? value : 0;
        return new(party, Money(1), Money(2), Money(3), Money(4));
    }

    /// <summary>A mail that was only the wrapping of what was just taken out of it is thrown away.</summary>
    public static bool DeleteWhenEmptied(uint action, byte messageType, uint checkedFlags,
        bool hasItem, uint money, bool hasLetter) => action switch
    {
        1 => (checkedFlags & CheckedCodPayment) != 0 || messageType == FromAuction && !hasItem,
        2 => money == 0 && (messageType == FromAuction || !hasLetter),
        _ => false,
    };

    /// <summary>What a mail result shows; null for the successes that show themselves.</summary>
    public static string? ResultKey(uint action, uint error, uint equipError) => error switch
    {
        0 => action == 0 ? "ERR_MAIL_SENT" : null,
        1 => InventoryErrorUiLaw.GlobalStringKey((byte)Math.Min(equipError, byte.MaxValue)),
        2 => "ERR_MAIL_TO_SELF",
        3 => "ERR_NOT_ENOUGH_MONEY",
        4 => "ERR_MAIL_TARGET_NOT_FOUND",
        5 => "ERR_PLAYER_WRONG_FACTION",
        14 => "ERR_RESTRICTED_ACCOUNT",
        15 => "ERR_MAIL_REACHED_CAP",
        _ => "ERR_MAIL_DATABASE_ERROR",
    };
}
