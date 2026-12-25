using System.Numerics;
using MSUIClient;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;
using MSUIClient.World.Units;

/// <summary>How models are drawn, faded and picked: the rules every model drawer shares.</summary>
internal static class ModelMaterialClinicalChecks
{
    public static void Run()
    {
        CheckModulate();
        CheckHighlight();
        CheckTextureTransform();
        CheckDrawOrder();
        CheckSelectable();
        CheckFades();
        CheckBillboardAlongItsAxis();
        CheckGeosets();
        Check(ErrorModelLaw.FailedToLoad(null) && ErrorModelLaw.FailedToLoad("junk"u8.ToArray()) &&
              !ErrorModelLaw.FailedToLoad("MD20...."u8.ToArray()),
            "only a file that is missing or is not a model may become the error cube");
        Check((ushort)Op.SMSG_GAMEOBJECT_RESET_STATE == 0x2A7,
            "the gameobject state reset has the wrong opcode");
        CheckGameData();
    }

    private static void CheckModulate()
    {
        var texel = new Vector4(.2f, .4f, .6f, .3f);
        var tint = new Vector3(.5f);
        var light = new Vector3(.1f);
        Vector4 mod = ModelMaterialLaw.Output(5, texel, tint, light, 1f);
        Check(Near(mod, new Vector4(.2f, .4f, .6f, 1f)),
            "a Mod batch must hand the screen its bare texel, unlit and untinted");
        Check(Near(ModelMaterialLaw.Output(5, texel, tint, light, 0f), Vector4.One) &&
              Near(ModelMaterialLaw.Output(6, texel, tint, light, 0f),
                  new Vector4(128 / 255f, 128 / 255f, 128 / 255f, 1f)),
            "a modulate batch faded out must leave the screen as it was");
        Check(Near(ModelMaterialLaw.Output(0, texel, Vector3.One, Vector3.One, .5f),
                  new Vector4(.2f, .4f, .6f, .5f)) &&
              Near(ModelMaterialLaw.Output(2, texel, Vector3.One, Vector3.One, .5f),
                  new Vector4(.2f, .4f, .6f, .15f)),
            "an opaque batch fades evenly; only blended ones carry the texture's alpha");
    }

    private static void CheckHighlight()
    {
        var ambient = new Vector3(.3f, .2f, .1f);
        Check(Near(ModelMaterialLaw.Highlighted(new Vector3(.5f), ambient), new Vector3(.8f, .7f, .6f)) &&
              Near(ModelMaterialLaw.Highlighted(new Vector3(.9f), ambient), new Vector3(1f, 1f, 1f)) &&
              Near(ModelMaterialLaw.Highlighted(new Vector3(1.4f), ambient), new Vector3(1.4f)),
            "the hover lift is the scene ambient, saturating, and never darkens a bright light");
    }

    private static void CheckTextureTransform()
    {
        float h = MathF.Sqrt(.5f);
        ModelMaterialLaw.UvTransform quarter =
            ModelMaterialLaw.Compose(Vector3.Zero, new Vector4(0, 0, h, h), Vector3.One);
        ModelMaterialLaw.UvTransform back =
            ModelMaterialLaw.Compose(Vector3.Zero, new Vector4(0, 0, -h, h), Vector3.One);
        ModelMaterialLaw.UvTransform slidThenTurned =
            ModelMaterialLaw.Compose(new Vector3(.5f, 0, 0), new Vector4(0, 0, h, h), Vector3.One);
        ModelMaterialLaw.UvTransform grown =
            ModelMaterialLaw.Compose(Vector3.Zero, Vector4.UnitW, new Vector3(2, 2, 1));
        Check(Near(quarter.Apply(new Vector2(1, .5f)), new Vector2(.5f, 1)) &&
              Near(back.Apply(new Vector2(1, .5f)), new Vector2(.5f, 0)) &&
              Near(slidThenTurned.Apply(new Vector2(.5f, .5f)), new Vector2(.5f, 1)) &&
              Near(grown.Apply(new Vector2(1, 1)), new Vector2(1.5f, 1.5f)),
            "texture rotation and scale turn about the texture's centre, after the slide");
        Check(Near(default(ModelMaterialLaw.UvTransform).Apply(new Vector2(.3f, .7f)), new Vector2(.3f, .7f)),
            "the unset transform must change nothing");
    }

    private static void CheckDrawOrder()
    {
        var model = new M2Model();
        model.Submeshes.Add(new M2Submesh());
        foreach (ushort blend in new ushort[] { 2, 0, 1 })
            model.RenderFlags.Add(new M2RenderFlag { BlendingMode = blend });
        model.RenderFlags.Add(new M2RenderFlag { BlendingMode = 2, Flags = 0x1 });
        void Add(ushort material, sbyte plane, ushort layer) => model.Batches.Add(new M2Batch
            { MaterialIndex = material, PriorityPlane = plane, MaterialLayer = layer, TextureCount = 1 });
        Add(0, 1, 0);    // 0: front plane
        Add(0, 0, 1);    // 1: second layer
        Add(1, 0, 0);    // 2: opaque
        Add(0, 0, 0);    // 3: first layer
        Add(2, 5, 0);    // 4: cutout
        Add(0, -1, 3);   // 5: back plane
        Add(3, 0, 7);    // 6: unlit, so an earlier material kind than its plane's lit ones
        Check(ModelMaterialLaw.DrawOrder(model).SequenceEqual([2, 4, 5, 6, 3, 1, 0]),
            "batches draw solid first, then by plane, material kind and layer: " +
            string.Join(',', ModelMaterialLaw.DrawOrder(model)));
        var filed = new List<int> { 0, 1, 2, 3, 4, 5, 6 };
        ModelMaterialLaw.ToDrawOrder(model, filed);
        Check(filed.SequenceEqual([2, 4, 5, 6, 3, 1, 0]), "a renderer's batch list must follow the draw order");
    }

    private static void CheckSelectable()
    {
        // Two facing quads: a glow at x = 1 in front of the object at x = 0.
        M2Model model = Quads(1f, 0f);
        model.Batches.Add(new M2Batch { SubmeshIndex = 0, Flags = 0x08 });
        model.Batches.Add(new M2Batch { SubmeshIndex = 1 });
        Check(Pick(model, out float distance) && MathF.Abs(distance - 5f) < .01f,
            "the mouse must pass through a part marked not selectable to the object behind it");

        M2Model shared = Quads(1f, 0f);
        shared.Batches.Add(new M2Batch { SubmeshIndex = 0, Flags = 0x08 });
        shared.Batches.Add(new M2Batch { SubmeshIndex = 0 });
        shared.Batches.Add(new M2Batch { SubmeshIndex = 1 });
        Check(Pick(shared, out distance) && MathF.Abs(distance - 4f) < .01f,
            "a part one unflagged batch draws stays selectable");
    }

    private static ObjectUpdate Create(ulong guid)
        => new() { Kind = UpdateKind.CreateObject, Guid = guid, Type = ObjectTypeId.Unit };

    private static M2Model Quads(params float[] depths)
    {
        var model = new M2Model();
        foreach (float x in depths)
        {
            ushort first = (ushort)model.Vertices.Count;
            foreach ((float y, float z) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
                model.Vertices.Add(new M2Vertex { PosX = x, PosY = y, PosZ = z, NormX = 1, BoneWeight0 = 255 });
            model.Submeshes.Add(new M2Submesh { IndexStart = (ushort)model.Indices.Count, IndexCount = 6 });
            foreach (int corner in new[] { 0, 1, 2, 0, 2, 3 }) model.Indices.Add((ushort)(first + corner));
        }
        return model;
    }

    private static bool Pick(M2Model model, out float distance)
    {
        var pose = new SpellUnitPose(true, Vector3.Zero, 0f, Matrix4x4.Identity, model, [Matrix4x4.Identity]);
        return TargetMeshPickLaw.TryPick(pose, new Vector3(5, 0, 0), -Vector3.UnitX, false, out distance);
    }

    private static void CheckFades()
    {
        Check(ModelFadeLaw.TeardownAlpha(0f, 1f) == 1f && ModelFadeLaw.TeardownAlpha(1f, 1f) == .5f &&
              ModelFadeLaw.TeardownAlpha(2f, 1f) == 0f && ModelFadeLaw.TeardownAlpha(0f, .005f) == 0f &&
              ModelFadeLaw.TeardownAlpha(0f, .5f) == .5f,
            "a removed model eases out over two seconds from the alpha it had");
        Check(ModelFadeLaw.ArrivalAlpha(6000, 5000, 1000) == .125f &&
              ModelFadeLaw.ArrivalAlpha(6000, 900, 1000) == 1f && ModelFadeLaw.ArrivalAlpha(6000, 0, 1000) == 1f,
            "arrivals ease in over two seconds, except those from behind the loading screen");

        var store = new EntityStore();
        WorldEntity? gone = null;
        store.Departed = entity => gone = entity;
        store.Apply(Create(77), 1234);
        store.Apply(Create(77), 9999);
        Check(store.TryGet(77, out WorldEntity kept) && kept.ArrivedMs == 1234,
            "a repeated create block must not restart the arrival");
        store.Remove(77);
        Check(gone is not null && gone.Guid == 77 && !store.TryGet(77, out _),
            "a removal leaves the store at once and hands the renderer the picture");
    }

    private static void CheckBillboardAlongItsAxis()
    {
        foreach (uint flag in new uint[] { 0x10, 0x20, 0x40 })
        {
            var model = new M2Model();
            model.Bones.Add(new M2Bone { ParentBone = -1, Flags = flag });
            // Down each model axis in turn: one of them is the axis this bone keeps.
            foreach (Vector3 forward in new[] { Vector3.UnitX, Vector3.UnitY, -Vector3.UnitZ })
            {
                Matrix4x4[] skin = [Matrix4x4.Identity];
                SpellMeshSkinningLaw.ApplyBillboardBones(
                    model, Matrix4x4.Identity, new Vector3(0, 0, 10), forward, 1, skin);
                float volume = MathF.Abs(skin[0].GetDeterminant());
                Check(volume > .99f && volume < 1.01f,
                    $"a billboard bone (0x{flag:X}) seen along its axis collapsed: volume {volume}");
            }
        }
    }

    private static void CheckGeosets()
    {
        var law = new CharacterGeosets(null, null, null);
        static ItemDisplayRow Row(int a, int b, int c, bool forearm = false)
        {
            var row = new ItemDisplayRow { GeosetGroup = [a, b, c] };
            if (forearm) row.BodyTextures[1] = "Sleeve";
            return row;
        }
        HashSet<int> Dress(params (int Slot, ItemDisplayRow Row)[] worn)
        {
            var equip = new EquipGeosets();
            foreach ((int slot, ItemDisplayRow row) in worn) equip.Bodyslots[slot] = row;
            return law.Visible(1, 0, 0, 0, equip);
        }

        HashSet<int> boots = Dress((4, Row(2, 0, 0)));
        Check(boots.Contains(503) && !boots.Contains(501), "boots must replace the bare foot");
        Check(Dress((0, Row(1, 0, 0)), (1, Row(0, 0, 0))).Contains(802),
            "a chest piece that leaves the forearm bare must not hide the shirt's cuff");
        Check(!Dress((0, Row(1, 0, 0)), (5, Row(0, 0, 0, forearm: true))).Contains(802) &&
              Dress((0, Row(1, 0, 0, forearm: true))).Contains(802),
            "bracers hide the shirt's cuff; the shirt's own sleeve does not");
        HashSet<int> tabard = Dress((0, Row(0, 1, 0)), (3, Row(1, 0, 0)), (7, Row(1, 0, 0)));
        Check(tabard.Contains(1202) && !tabard.Contains(1002) && !tabard.Contains(1103),
            "a tabard must drop the doublet and the trouser legs");
        HashSet<int> plain = Dress((0, Row(0, 1, 0)), (3, Row(1, 0, 0)));
        Check(plain.Contains(1002) && plain.Contains(1103), "without tabard or robe both are worn");
        HashSet<int> robe = Dress((0, Row(0, 1, 0)), (1, Row(0, 0, 1)), (4, Row(2, 0, 0)));
        Check(robe.Contains(1302) && !robe.Contains(1002) && !robe.Any(id => id is >= 501 and <= 599),
            "a robe must drop the doublet and the boots");
        Check(CharacterGeosets.Shows(new HashSet<int>(), 3201) && !CharacterGeosets.Shows(new HashSet<int>(), 501),
            "ids above 1700 belong to no region and are always drawn");
    }

    private static void CheckGameData()
    {
        string data = Path.Combine(ClientConfig.FindRepoRoot(), "GameData", "Data");
        if (!Directory.Exists(data)) return;
        using var mpq = new MpqMount(data);

        RaceAppearanceTable races = RaceAppearanceTable.Parse(mpq.ReadFile(RaceAppearanceTable.MpqPath)) ??
            throw new InvalidDataException("ChrRaces.dbc did not parse");
        Check(races.BodyCode(1, 0) == "HuM" && races.BodyCode(5, 1) == "ScF" && races.BodyCode(9, 0) == "GbM" &&
              races.BodyCode(200, 0) == "",
            $"helm body codes come from ChrRaces: goblin '{races.BodyCode(9, 0)}'");

        CharCreateCatalog create = CharCreateCatalog.Load(data) ??
            throw new InvalidDataException("character creation catalog did not load");
        Check(create.DialCounts(2, 1)[2] == 8 && create.DialCounts(1, 0)[2] == 12 && create.DialCounts(2, 0)[2] == 7,
            $"hair styles must be counted from CharSections: Orc female {create.DialCounts(2, 1)[2]}");

        Check(M2Reader.Parse(mpq.ReadFile(ErrorModelLaw.ModelPath) ?? []) is { IsValid: true },
            "the error cube must be in the client's own archives");
    }

    private static bool Near(Vector2 a, Vector2 b) => Vector2.Distance(a, b) < .0005f;
    private static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < .0005f;
    private static bool Near(Vector4 a, Vector4 b) => Vector4.Distance(a, b) < .0005f;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
