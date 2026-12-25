namespace MSUIClient.Net;

/// <summary>What a guild master offers: the charter and its price.</summary>
public readonly record struct PetitionShowList(ulong Npc, uint Index, uint ItemEntry, uint Cost);

/// <summary>A charter's signature sheet. The answer to our own request and another player's offer are the same
/// packet; the owner tells them apart.</summary>
public sealed record PetitionSignatures(ulong Item, ulong Owner, uint PetitionId, IReadOnlyList<ulong> Signers);

/// <summary>The part of a petition's record the sheet shows.</summary>
public readonly record struct PetitionInfo(uint PetitionId, ulong Owner, string Name, uint MinSignatures, uint MaxSignatures);

public readonly record struct PetitionSignResult(ulong Item, ulong Signer, uint Result);

/// <summary>Build-5875 guild charter packets, laid out as the live server's PetitionsHandler reads and writes them.</summary>
public static class PetitionPackets
{
    public static byte[] BuildGuid(ulong guid)
    {
        var w = new PacketWriter(8);
        w.WriteU64(guid);
        return w.ToArray();
    }

    /// <summary>The server reads the NPC and the name and skips the rest, which the stock client leaves zero apart
    /// from the row index.</summary>
    public static byte[] BuildBuy(ulong npc, string name, uint index)
    {
        var w = new PacketWriter(96);
        w.WriteU64(npc);
        w.WriteU32(0);
        w.WriteU64(0);
        w.WriteCString(name);
        for (int i = 0; i < 10; i++) w.WriteU32(0);
        w.WriteU16(0);
        w.WriteU8(0);
        w.WriteU32(index);
        w.WriteU32(0);
        return w.ToArray();
    }

    public static byte[] BuildQuery(uint petitionId, ulong item)
    {
        var w = new PacketWriter(12);
        w.WriteU32(petitionId);
        w.WriteU64(item);
        return w.ToArray();
    }

    public static byte[] BuildRename(ulong item, string name)
    {
        var w = new PacketWriter();
        w.WriteU64(item);
        w.WriteCString(name);
        return w.ToArray();
    }

    public static byte[] BuildSign(ulong item)
    {
        var w = new PacketWriter(9);
        w.WriteU64(item);
        w.WriteU8(0);
        return w.ToArray();
    }

    public static byte[] BuildOffer(ulong item, ulong player)
    {
        var w = new PacketWriter(16);
        w.WriteU64(item);
        w.WriteU64(player);
        return w.ToArray();
    }

    /// <summary>Null when the NPC has nothing to sell.</summary>
    public static PetitionShowList? ParseShowList(byte[] body)
    {
        var r = new PacketReader(body);
        ulong npc = r.ReadU64();
        int count = r.ReadU8();
        PetitionShowList? first = null;
        for (int i = 0; i < count; i++)
        {
            uint index = r.ReadU32(), entry = r.ReadU32();
            r.ReadU32();   // display id
            uint cost = r.ReadU32();
            r.ReadU32();
            first ??= new(npc, index, entry, cost);
        }
        RequireConsumed(r, "SMSG_PETITION_SHOWLIST");
        return first;
    }

    public static PetitionSignatures ParseSignatures(byte[] body)
    {
        var r = new PacketReader(body);
        ulong item = r.ReadU64(), owner = r.ReadU64();
        uint id = r.ReadU32();
        var signers = new ulong[r.ReadU8()];
        for (int i = 0; i < signers.Length; i++)
        {
            signers[i] = r.ReadU64();
            r.ReadU32();
        }
        RequireConsumed(r, "SMSG_PETITION_SHOW_SIGNATURES");
        return new(item, owner, id, signers);
    }

    public static PetitionInfo ParseQuery(byte[] body)
    {
        var r = new PacketReader(body);
        uint id = r.ReadU32();
        ulong owner = r.ReadU64();
        string name = r.ReadCString();
        r.ReadCString();   // body text, always empty for a charter
        r.ReadU32();       // flags
        // Deadline, race, class and level limits follow; a guild charter leaves them at zero.
        return new(id, owner, name, r.ReadU32(), r.ReadU32());
    }

    public static PetitionSignResult ParseSignResult(byte[] body)
    {
        var r = new PacketReader(body);
        var result = new PetitionSignResult(r.ReadU64(), r.ReadU64(), r.ReadU32());
        RequireConsumed(r, "SMSG_PETITION_SIGN_RESULTS");
        return result;
    }

    public static ulong ParseDecline(byte[] body)
    {
        var r = new PacketReader(body);
        ulong decliner = r.ReadU64();
        RequireConsumed(r, "MSG_PETITION_DECLINE");
        return decliner;
    }

    public static (ulong Item, string Name) ParseRename(byte[] body)
    {
        var r = new PacketReader(body);
        var renamed = (r.ReadU64(), r.ReadCString());
        RequireConsumed(r, "MSG_PETITION_RENAME");
        return renamed;
    }

    public static uint ParseTurnInResult(byte[] body)
    {
        var r = new PacketReader(body);
        uint result = r.ReadU32();
        RequireConsumed(r, "SMSG_TURN_IN_PETITION_RESULTS");
        return result;
    }

    private static void RequireConsumed(PacketReader reader, string packet)
    {
        if (reader.Remaining != 0)
            throw new InvalidDataException($"{packet} trailing={reader.Remaining}");
    }
}
