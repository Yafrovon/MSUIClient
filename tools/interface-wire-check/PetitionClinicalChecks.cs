using System.Text;
using MSUIClient;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

/// <summary>Guild charters: packet layouts against the live PetitionsHandler, the rules of the two windows, the
/// sentences and the wiring from the packet switch, the gossip row and the bags.</summary>
internal static class PetitionClinicalChecks
{
    private const ulong Npc = 0xF130001234000001, Item = 0x4000000000000042, Me = 0x11, Other = 0x22, Third = 0x33;

    public static void Run()
    {
        Packets();
        Names();
        Rules();
        Wiring();
        Words();
    }

    private static void Packets()
    {
        Check((ushort)Op.SMSG_PETITION_SHOWLIST == 0x1BC && (ushort)Op.CMSG_PETITION_BUY == 0x1BD &&
              (ushort)Op.CMSG_PETITION_SHOW_SIGNATURES == 0x1BE && (ushort)Op.SMSG_PETITION_SHOW_SIGNATURES == 0x1BF &&
              (ushort)Op.CMSG_PETITION_SIGN == 0x1C0 && (ushort)Op.SMSG_PETITION_SIGN_RESULTS == 0x1C1 &&
              (ushort)Op.MSG_PETITION_DECLINE == 0x1C2 && (ushort)Op.CMSG_OFFER_PETITION == 0x1C3 &&
              (ushort)Op.CMSG_TURN_IN_PETITION == 0x1C4 && (ushort)Op.SMSG_TURN_IN_PETITION_RESULTS == 0x1C5 &&
              (ushort)Op.CMSG_PETITION_QUERY == 0x1C6 && (ushort)Op.SMSG_PETITION_QUERY_RESPONSE == 0x1C7 &&
              (ushort)Op.MSG_PETITION_RENAME == 0x2C1, "petition opcodes");

        // PetitionBuy::ReadFromWorldPacket: guid, u32, u64, name, 10 x u32, u16, u8, u32 index, u32.
        var buy = new PacketReader(PetitionPackets.BuildBuy(Npc, "Night Watch", 1));
        Check(buy.ReadU64() == Npc && buy.ReadU32() == 0 && buy.ReadU64() == 0 && buy.ReadCString() == "Night Watch",
            "petition buy head");
        buy.Skip(10 * 4 + 2 + 1);
        Check(buy.ReadU32() == 1 && buy.ReadU32() == 0 && buy.Remaining == 0, "petition buy tail");
        Check(PetitionPackets.BuildSign(Item).Length == 9 && PetitionPackets.BuildQuery(7, Item).Length == 12 &&
              PetitionPackets.BuildOffer(Item, Other).Length == 16 && PetitionPackets.BuildGuid(Item).Length == 8,
            "petition body sizes");
        var offer = new PacketReader(PetitionPackets.BuildOffer(Item, Other));
        Check(offer.ReadU64() == Item && offer.ReadU64() == Other, "offer names the charter, then the player");
        var query = new PacketReader(PetitionPackets.BuildQuery(7, Item));
        Check(query.ReadU32() == 7 && query.ReadU64() == Item, "query names the petition, then the charter");
        var rename = new PacketReader(PetitionPackets.BuildRename(Item, "New"));
        Check(rename.ReadU64() == Item && rename.ReadCString() == "New" && rename.Remaining == 0, "rename body");

        var w = new PacketWriter();
        w.WriteU64(Npc); w.WriteU8(1);
        foreach (uint value in new uint[] { 1, 5863, 16161, 1000, 1 }) w.WriteU32(value);
        Check(PetitionPackets.ParseShowList(w.ToArray()) == new PetitionShowList(Npc, 1, 5863, 1000), "show list");

        w = new PacketWriter();
        w.WriteU64(Item); w.WriteU64(Me); w.WriteU32(7); w.WriteU8(2);
        w.WriteU64(Other); w.WriteU32(0); w.WriteU64(Third); w.WriteU32(0);
        PetitionSignatures sheet = PetitionPackets.ParseSignatures(w.ToArray());
        Check(sheet.Item == Item && sheet.Owner == Me && sheet.PetitionId == 7 &&
              sheet.Signers.SequenceEqual([Other, Third]), "signatures");

        w = new PacketWriter();
        w.WriteU32(7); w.WriteU64(Me); w.WriteCString("Night Watch"); w.WriteU8(0);
        foreach (uint value in new uint[] { 1, 9, 9, 0, 0, 0, 0, 0 }) w.WriteU32(value);
        w.WriteU16(0);
        for (int i = 0; i < 4; i++) w.WriteU32(0);
        Check(PetitionPackets.ParseQuery(w.ToArray()) == new PetitionInfo(7, Me, "Night Watch", 9, 9), "petition record");

        w = new PacketWriter();
        w.WriteU64(Item); w.WriteU64(Other); w.WriteU32(0);
        Check(PetitionPackets.ParseSignResult(w.ToArray()) == new PetitionSignResult(Item, Other, 0), "sign result");
        Check(PetitionPackets.ParseDecline(PetitionPackets.BuildGuid(Other)) == Other &&
              PetitionPackets.ParseRename(PetitionPackets.BuildRename(Item, "New")) == (Item, "New") &&
              PetitionPackets.ParseTurnInResult([4, 0, 0, 0]) == 4, "decline, rename echo and turn-in result");
    }

    private static void Names()
    {
        Check(PetitionUiLaw.NameProblem("") == "ERR_GUILD_ENTER_NAME" &&
              PetitionUiLaw.NameProblem("   ") == "ERR_GUILD_ENTER_NAME" &&
              PetitionUiLaw.NameProblem(" Night") == "ERR_GUILD_NAME_INVALID_SPACE" &&
              PetitionUiLaw.NameProblem("Night ") == "ERR_GUILD_NAME_INVALID_SPACE" &&
              PetitionUiLaw.NameProblem("Night  Watch") == "ERR_GUILD_NAME_NAME_CONSECUTIVE_SPACES" &&
              PetitionUiLaw.NameProblem("N") == "ERR_GUILD_NAME_TOO_SHORT" &&
              PetitionUiLaw.NameProblem(new string('a', 25)) == PetitionUiLaw.NameTooLongKey &&
              PetitionUiLaw.NameProblem(new string('a', 24)) is null &&
              PetitionUiLaw.NameProblem(new string('\u00e9', 24)) is null &&
              PetitionUiLaw.NameProblem("Night Watch") is null, "guild name rules");
        byte[] buffer = new byte[32];
        Encoding.UTF8.GetBytes("Night").CopyTo(buffer, 0);
        Check(PetitionUiLaw.ReadName(buffer) == "Night", "name field ends at its first zero");
    }

    private static void Rules()
    {
        Check(PetitionUiLaw.BuyProblem(true, false, "Night", 5000, 1000) == "ERR_ALREADY_IN_GUILD" &&
              PetitionUiLaw.BuyProblem(false, true, "Night", 5000, 1000) == PetitionUiLaw.OwnsCharterKey &&
              PetitionUiLaw.BuyProblem(false, false, "", 5000, 1000) == "ERR_GUILD_ENTER_NAME" &&
              PetitionUiLaw.BuyProblem(false, false, "Night", 999, 1000) == "ERR_NOT_ENOUGH_MONEY" &&
              PetitionUiLaw.BuyProblem(false, false, "Night", 1000, 1000) is null, "purchase rules");
        Check(PetitionUiLaw.TurnInProblem(false, false) == "ERR_NO_GUILD_CHARTER" &&
              PetitionUiLaw.TurnInProblem(false, true) is null, "turn-in needs a charter");
        Check(PetitionUiLaw.SellsCharters(0x600) && !PetitionUiLaw.SellsCharters(0x200) &&
              !PetitionUiLaw.SellsCharters(0x400), "the server sells only at a petitioner who designs tabards");
        Check(PetitionUiLaw.IsCharter(5863, 0) && PetitionUiLaw.IsCharter(1, 0x2000) && !PetitionUiLaw.IsCharter(1, 0),
            "charter item");

        var mine = new PetitionSignatures(Item, Me, 7, []);
        var theirs = new PetitionSignatures(Item, Other, 7, []);
        PetitionSignatures full = mine with { Signers = [1, 2, 3, 4, 5, 6, 7, 8, 9] };
        Check(!PetitionUiLaw.CanSign(mine, Me, 9) && PetitionUiLaw.CanSign(theirs, Me, 9) &&
              !PetitionUiLaw.CanSign(PetitionUiLaw.WithSigner(theirs, Me), Me, 9) &&
              !PetitionUiLaw.CanSign(full with { Owner = Other }, Me, 9), "who may sign");
        Check(PetitionUiLaw.CanRequest(mine, 9) && !PetitionUiLaw.CanRequest(full, 9), "nine signatures are enough");
        Check(PetitionUiLaw.WithSigner(PetitionUiLaw.WithSigner(mine, Other), Other).Signers.Count == 1,
            "a signature counts once");
        Check(PetitionUiLaw.DeclinesOnClose(theirs, Me, signSent: false) &&
              !PetitionUiLaw.DeclinesOnClose(theirs, Me, signSent: true) &&
              !PetitionUiLaw.DeclinesOnClose(mine, Me, signSent: false), "closing another's charter declines it");
        Check(PetitionUiLaw.Waiting(10, 12) && !PetitionUiLaw.Waiting(10, 16) && !PetitionUiLaw.Waiting(0, 1),
            "one press owns the send");

        Check(PetitionUiLaw.Offer(new(false, false, false, false, false)).Key == "ERR_OUT_OF_RANGE" &&
              PetitionUiLaw.Offer(new(true, false, false, false, false)).Outcome == PetitionUiLaw.OfferOutcome.Silent &&
              PetitionUiLaw.Offer(new(true, true, true, false, false)).Key == "ERR_PETITION_CREATOR" &&
              PetitionUiLaw.Offer(new(true, true, false, true, true)).Key == "ERR_GUILD_NOT_ALLIED" &&
              PetitionUiLaw.Offer(new(true, true, false, false, true)).Key == "ERR_ALREADY_IN_GUILD_S" &&
              PetitionUiLaw.Offer(new(true, true, false, false, false)) ==
                  (PetitionUiLaw.OfferOutcome.Send, "ERR_PETITION_OFFERED_S"), "offer rules");
        Check(PetitionUiLaw.SignAnswer(0) == new PetitionUiLaw.Answer("ERR_PETITION_SIGNED", false, true) &&
              Enumerable.Range(1, 5).All(i => PetitionUiLaw.SignAnswer((uint)i) is { Error: true, Key.Length: > 0 }) &&
              PetitionUiLaw.TurnInAnswer(0).Closes && PetitionUiLaw.TurnInAnswer(4) is { Error: true, Closes: false } &&
              PetitionUiLaw.TurnInAnswer(2).Key == "ERR_PETITION_IN_GUILD", "every server answer has a sentence");
        Check(PetitionUiLaw.OwnCharacterService(7, 0x601) && PetitionUiLaw.OwnCharacterService(8, 0x601) &&
              !PetitionUiLaw.OwnCharacterService(0, 0x601) && !PetitionUiLaw.OwnCharacterService(7, 0x1), "charter and tabard rows belong to the own character");
        Check(PetitionUiLaw.Purchase.Y == 418 && PetitionUiLaw.Cancel.X == 269 &&
              PetitionUiLaw.Rename.X == 159 && PetitionUiLaw.Rename.X + PetitionUiLaw.Rename.Width == 269,
            "charter window seats");
    }

    private static void Wiring()
    {
        string root = Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient");
        string net = SourceText.Read(Path.Combine(root, "GameLoop", "Scene", "GameLoop.Net.cs"));
        foreach (string packet in new[]
                 {
                     "SMSG_PETITION_SHOWLIST: ApplyPetitionShowList", "SMSG_PETITION_SHOW_SIGNATURES: ApplyPetitionSignatures",
                     "SMSG_PETITION_QUERY_RESPONSE: ApplyPetitionQuery", "SMSG_PETITION_SIGN_RESULTS: ApplyPetitionSignResult",
                     "MSG_PETITION_DECLINE: ApplyPetitionDecline", "MSG_PETITION_RENAME: ApplyPetitionRename",
                     "SMSG_TURN_IN_PETITION_RESULTS: ApplyTurnInPetitionResult", "ResetPetitions();",
                 })
            Check(net.Contains(packet, StringComparison.Ordinal), $"petition packet is not handled: {packet}");
        string panels = Path.Combine(root, "GameLoop", "Panels");
        Check(SourceText.Read(Path.Combine(panels, "GameLoop.Inventory.cs"))
                  .Contains("OpenCharterItem(instance.Guid)", StringComparison.Ordinal), "right-click opens a charter");
        Check(SourceText.Read(Path.Combine(panels, "GameLoop.Gossip.cs"))
                  .Contains("PetitionUiLaw.OwnCharacterService(option.Icon, _gossipSourceFlags)", StringComparison.Ordinal),
            "a driven character is refused at the guild master");
        string petition = SourceText.Read(Path.Combine(panels, "GameLoop.Petition.cs"));
        Check(petition.Split("Op.CMSG_PETITION_BUY").Length == 2 &&
              petition.Contains("if (sent) CloseRegistrar();", StringComparison.Ordinal) &&
              !petition.Contains("ControlledGuid, PetitionPackets", StringComparison.Ordinal),
            "one paid send, and the window goes with it");
        foreach (string action in new[]
                 {
                     "buying a guild charter", "handing in a guild charter", "opening a guild charter",
                     "signing a guild charter", "asking for a signature", "renaming the guild",
                 })
            Check(petition.Contains($"PetitionCommandRefused(\"{action}\")", StringComparison.Ordinal),
                $"not refused while driving: {action}");
    }

    /// <summary>Every sentence the windows name exists in the 1.12 string file, so the stand-ins stay stand-ins.</summary>
    private static void Words()
    {
        string root = ClientConfig.FindRepoRoot();
        string law = SourceText.Read(Path.Combine(root, "MSUIClient", "Engine", "UI", "PetitionUiLaw.cs")) +
                     SourceText.Read(Path.Combine(root, "MSUIClient", "Engine", "UI", "TabardFrameUiLaw.cs"));
        string[] keys = System.Text.RegularExpressions.Regex.Matches(law, "\"([A-Z][A-Z0-9_]{4,})\"")
            .Select(match => match.Groups[1].Value).Where(key => !key.StartsWith("MSUI_")).Distinct().ToArray();
        foreach (string key in keys)
            Check((PetitionUiLaw.Fallback(key) + TabardFrameUiLaw.Fallback(key)).Length > 0, $"no stand-in for {key}");
        string data = Path.Combine(root, "GameData", "Data");
        if (!Directory.Exists(data)) return;
        using var mpq = new MpqMount(data);
        string strings = Encoding.UTF8.GetString(mpq.ReadFile(@"Interface\FrameXML\GlobalStrings.lua") ?? []);
        foreach (string key in keys)
            Check(strings.Contains($"\n{key} =", StringComparison.Ordinal), $"no such 1.12 string: {key}");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
