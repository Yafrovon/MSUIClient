using System.Diagnostics;
using MSUIClient;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.World.Units;
using Design = MSUIClient.World.Units.CharacterEquipment.GuildEmblemDesign;

/// <summary>Guild emblems on worn tabards and the designer that makes them: which tabards take one, when the server
/// is asked, what a cached look is keyed by, that every choice has its art, and what forty of them cost.</summary>
internal static class GuildEmblemClinicalChecks
{
    private static readonly Design Sample = new(150, 3, 2, 5, 11);

    public static void Run()
    {
        Wire();
        Designer();
        Painting();
        Wiring();
        Archive();
    }

    private static void Wire()
    {
        Check(GuildEmblemLaw.FromWire([uint.MaxValue, uint.MaxValue, uint.MaxValue, uint.MaxValue, uint.MaxValue]) is null,
            "an undesigned guild has no emblem");
        Check(GuildEmblemLaw.FromWire([169, 16, 5, 16, 50]) == new Design(169, 16, 5, 16, 50) &&
              GuildEmblemLaw.FromWire([170, 0, 0, 0, 0]) is null && GuildEmblemLaw.FromWire([0, 0, 6, 0, 0]) is null,
            "emblem ranges");
        foreach (Design design in new[] { default, Sample, new(169, 16, 5, 16, 50) })
            Check(GuildEmblemLaw.Pack(design) != 0 && GuildEmblemLaw.Unpack(GuildEmblemLaw.Pack(design)) == design,
                "emblem key round trip, design zero included");
        Check(GuildEmblemLaw.Pack(null) == 0 && GuildEmblemLaw.Unpack(0) is null, "no emblem is key 0");

        var plain = new CreatureModelInfo("m", 1, 1, [], true, 0, 1, 0, 0, 0, 0, 0, 0,
            [0, 0, 0, 0, 0, 0, 0, 0, 0, 20621], "", true);
        CreatureModelInfo worn = plain with { ExtGuildEmblem = GuildEmblemLaw.Pack(Sample) };
        Check(GuildEmblemLaw.KeySuffix(plain).Length == 0 &&
              CreatureRenderer.AppearanceKey(plain) != CreatureRenderer.AppearanceKey(worn) &&
              CreatureRenderer.AppearanceKey(worn) !=
                  CreatureRenderer.AppearanceKey(plain with { ExtGuildEmblem = GuildEmblemLaw.Pack(Sample with { Color = 4 }) }),
            "a cached look is keyed by the emblem");
    }

    private static void Designer()
    {
        for (int slot = 0; slot < GuildEmblemLaw.Counts.Length; slot++)
        {
            var seen = new HashSet<uint>();
            uint value = 0;
            do { seen.Add(value); value = GuildEmblemLaw.Cycle(slot, value, next: true); } while (value != 0);
            Check(seen.Count == GuildEmblemLaw.Counts[slot] &&
                  GuildEmblemLaw.Cycle(slot, 0, next: false) == GuildEmblemLaw.Counts[slot] - 1,
                $"designer slot {slot} reaches every choice");
        }
        uint[] design = GuildEmblemLaw.Values(Sample);
        ulong saved = GuildEmblemLaw.Pack(Sample);
        Check(TabardFrameUiLaw.SaveProblem(design, 5, 0, 0, 100_000) is null &&
              TabardFrameUiLaw.SaveProblem([170, 0, 0, 0, 0], 5, 0, 0, 100_000) == "ERR_GUILDEMBLEM_INVALID_TABARD_COLORS" &&
              TabardFrameUiLaw.SaveProblem(design, 0, 0, 0, 100_000) == "ERR_GUILDEMBLEM_NOGUILD" &&
              TabardFrameUiLaw.SaveProblem(design, 5, 0, saved, 100_000) == "ERR_GUILDEMBLEM_SAME" &&
              TabardFrameUiLaw.SaveProblem(design, 5, 1, 0, 100_000) == "ERR_GUILDEMBLEM_NOTGUILDMASTER" &&
              TabardFrameUiLaw.SaveProblem(design, 5, 0, 0, 99_999) == "ERR_GUILDEMBLEM_NOTENOUGHMONEY",
            "what stops a save, in words");
        Check(Enumerable.Range(0, 7).All(i => TabardFrameUiLaw.Fallback(TabardFrameUiLaw.ResultKey((uint)i)).Length > 0) &&
              Enumerable.Range(1, 4).Select(i => TabardFrameUiLaw.ResultKey((uint)i)).Distinct().Count() == 4,
            "every save answer has a sentence");
        Check(TabardFrameUiLaw.Seed(saved, new Random(1)).SequenceEqual(design) &&
              Enumerable.Range(0, 200).All(i => GuildEmblemLaw.InRange(TabardFrameUiLaw.Seed(0, new Random(i)))),
            "the designer starts at the guild's design");
        Check(TabardFrameUiLaw.Model.X + TabardFrameUiLaw.Model.Width <= TabardFrameUiLaw.Selector(0).Previous.X,
            "the character stands beside the selectors");
    }

    private static CharacterEquipment Kit(uint flags, Design? emblem)
    {
        var kit = new CharacterEquipment { GuildEmblem = emblem };
        kit.Add("tabard", 0, CharacterEquipment.Slot.Tabard);
        kit.Pieces[0].Row = new ItemDisplayRow { Flags = flags, BodyTextures = ["", "", "", "Own_TU", "Own_TL", "", "", ""] };
        return kit;
    }

    private static List<string> Painted(CharacterEquipment kit)
    {
        var paths = new List<string>();
        kit.Composite(new byte[256 * 256 * 4], 256, 256, path =>
        {
            paths.Add(path);
            return (new byte[128 * 64 * 4], 128, 64);
        }, bareFeet: false);
        return paths;
    }

    private static void Painting()
    {
        List<string> guild = Painted(Kit(1, Sample)), faction = Painted(Kit(0, Sample)), undesigned = Painted(Kit(1, null));
        Check(guild.Count == 6 && guild.All(path => path.Contains("GuildEmblems", StringComparison.Ordinal)) &&
              guild[2].Contains("Emblem_150_03_TU", StringComparison.Ordinal), "a guild tabard shows the design alone");
        Check(faction.Count == 2 && faction.All(path => path.Contains("Own_", StringComparison.Ordinal)),
            "a faction tabard keeps its own art in a guild");
        Check(undesigned.Count == 2, "an undesigned guild keeps the plain tabard");
    }

    private static void Wiring()
    {
        string loop = Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient", "GameLoop");
        string Read(string folder, string name) => SourceText.Read(Path.Combine(loop, folder, name));
        Check(Read("Panels", "GameLoop.Guild.cs").Contains("StoreGuildEmblem(guildId, emblem);", StringComparison.Ordinal),
            "the guild answer keeps the emblem");
        Check(Read("Panels", "GameLoop.Inventory.cs").Contains("GuildEmblemResolver = GuildEmblemOf", StringComparison.Ordinal) &&
              Read("Panels", "GameLoop.Inventory.cs").Contains("SyncShownGuildEmblem();", StringComparison.Ordinal) &&
              Read("Scene", "GameLoop.Net.cs").Contains("GuildEmblem = WornGuildEmblem(unit)", StringComparison.Ordinal),
            "own, driven and streamed bodies ask for the emblem");
        Check(Read("Hud", "GameLoop.Portraits.cs").Split("GuildEmblemSignature(").Length == 4,
            "party, target and inspect pictures repaint when the emblem lands");
        Check(Read("Panels", "GameLoop.Tabard.cs").Contains("TabardFrameUiLaw.SaveProblem(", StringComparison.Ordinal) &&
              Read("Panels", "GameLoop.Tabard.cs").Contains("ShowUiError(TabardText(TabardFrameUiLaw.ResultKey(error)))",
                  StringComparison.Ordinal), "the designer says why a save failed");
    }

    private static void Archive()
    {
        string data = Path.Combine(ClientConfig.FindRepoRoot(), "GameData", "Data");
        if (!Directory.Exists(data)) return;
        using var mpq = new MpqMount(data);
        ItemDisplayTable displays = ItemDisplayTable.Parse(mpq.ReadFile(ItemDisplayTable.MpqPath) ?? []) ??
            throw new InvalidDataException("ItemDisplayInfo.dbc unavailable");
        Check(displays.Find(20621)?.TakesGuildEmblem == true && displays.GuildTabardDisplay() != 0,
            "the guild tabard takes an emblem");
        int asked = 0;
        Design? Resolve(uint guild) { asked++; return Sample; }
        uint faction = displays.All.First(row => !row.TakesGuildEmblem).Id;
        Check(faction != 0 && GuildEmblemLaw.WornKey(faction, 5, displays, Resolve) == 0 &&
              GuildEmblemLaw.WornKey(20621, 0, displays, Resolve) == 0 &&
              GuildEmblemLaw.WornKey(0, 5, displays, Resolve) == 0 && asked == 0,
            "nobody without a guild and a guild tabard costs a question");
        Check(GuildEmblemLaw.WornKey(20621, 5, displays, Resolve) == GuildEmblemLaw.Pack(Sample) && asked == 1,
            "a guild tabard asks for its guild");

        foreach (string half in new[] { "TU", "TL" })
        {
            for (int style = 0; style < 170; style++)
                for (int color = 0; color < 17; color++) Art(mpq, $"Emblem_{style:D2}_{color:D2}_{half}");
            for (int style = 0; style < 6; style++)
                for (int color = 0; color < 17; color++) Art(mpq, $"Border_{style:D2}_{color:D2}_{half}");
            for (int color = 0; color < 51; color++) Art(mpq, $"Background_{color:D2}_{half}");
        }

        // Forty members of forty guilds: what the emblems add over the same forty bodies with plain tabards.
        // The archives stay open here as they do for the streamed bodies that pay this in play.
        Func<string, (byte[] bgra, int w, int h)?> load = path =>
        {
            byte[]? bytes = mpq.ReadFile(path);
            if (bytes is null) return null;
            byte[] pixels = BlpDecoder.GetPixels(bytes, 0, out int width, out int height);
            return (pixels, width, height);
        };
        double Cost(bool emblems)
        {
            var clock = Stopwatch.StartNew();
            for (uint i = 0; i < 40; i++)
            {
                var kit = new CharacterEquipment
                { GuildEmblem = emblems ? new(i * 4, i % 17, i % 6, i * 3 % 17, i) : null };
                kit.Add("guild tabard", 20621, CharacterEquipment.Slot.Tabard);
                kit.Resolve(displays);
                kit.Composite(new byte[512 * 512 * 4], 512, 512, load, bareFeet: false);
            }
            return clock.Elapsed.TotalMilliseconds;
        }
        Cost(true);
        double plain = Cost(false), painted = Cost(true);
        Console.WriteLine($"[guild-emblem] 40 bodies: plain {plain:F0} ms, 40 different emblems {painted:F0} ms, " +
                          $"{(painted - plain) / 40:F2} ms each");
        Check((painted - plain) / 40 < 25, "a new emblem costs too much per body");
    }

    private static void Art(MpqMount mpq, string name) =>
        Check(mpq.ReadFile($@"Textures\GuildEmblems\{name}_U.blp") is { Length: > 0 }, $"no such emblem texture: {name}");

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
