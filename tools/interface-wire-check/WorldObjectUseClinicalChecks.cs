using System.Numerics;
using MSUIClient;
using MSUIClient.Engine.UI;
using MSUIClient.Formats;
using MSUIClient.Net;

/// <summary>World objects: use range, refusals, traps, books, and what hides a unit from the mouse.</summary>
internal static class WorldObjectUseClinicalChecks
{
    public static void Run()
    {
        // The live core's own radii (GameObjectInfo::GetInteractionDistance). Never less than these,
        // except the mailbox, which has to agree with its window.
        (uint Type, float Radius)[] core =
            [(0, 5), (2, 5.55556f), (3, 5), (4, 10), (9, 5.55556f), (10, 5), (17, 100), (22, 5), (24, 5.55556f)];
        foreach ((uint type, float radius) in core)
            Check(GameObjectUseLaw.Range(type, 0) >= radius && GameObjectUseLaw.Range(type, 0) >= 6f,
                $"object type {type} is refused where the server accepts it");
        Check(GameObjectUseLaw.Range(4, 0) == 10 && GameObjectUseLaw.Range(3, 0) == 6 &&
              GameObjectUseLaw.Range(3, 20) == 20 && GameObjectUseLaw.Range(3, 5) == 6 &&
              GameObjectUseLaw.Range(19, 0) == MailUiLaw.InteractionDistance, "object use range");

        // A long table: standing at its end is near, whatever the distance to its middle.
        var min = new Vector3(-10, -1, 0); var max = new Vector3(10, 1, 1);
        Matrix4x4 placed = Matrix4x4.CreateScale(2) * Matrix4x4.CreateRotationZ(MathF.PI / 2) *
            Matrix4x4.CreateTranslation(100, 200, 0);
        Check(Near(GameObjectUseLaw.BoxDistance(new(100, 223, 0), min, max, placed), 3) &&
              Near(GameObjectUseLaw.BoxDistance(new(105, 200, 1), min, max, placed), 3) &&
              GameObjectUseLaw.BoxDistance(new(100, 210, 1), min, max, placed) == 0,
            "distance to a scaled and turned object box");

        // A bench of three seats faces +X, so the seats run along Y one size apart.
        Check(Near(GameObjectUseLaw.SeatDistance(Vector3.Zero, 0, 3, 2, new(0, 4, 0)), 2) &&
              Near(GameObjectUseLaw.SeatDistance(Vector3.Zero, 0, 1, 2, new(0, 4, 0)), 4) &&
              Near(GameObjectUseLaw.SeatDistance(Vector3.Zero, 0, 0, 2, new(3, 0, 9)), 3), "nearest seat");

        int[] data = new int[24]; data[3] = 1;
        Check(GameObjectUseLaw.RefusesImmune(0, data, 0x8000_0000) && !GameObjectUseLaw.RefusesImmune(0, data, 0) &&
              !GameObjectUseLaw.RefusesImmune(1, data, 0x8000_0000) &&
              !GameObjectUseLaw.RefusesImmune(3, data, 0x8000_0000), "object use while immune");
        Check(!GameObjectUseLaw.TrapOffered(0, null) && GameObjectUseLaw.TrapOffered(12, null) &&
              GameObjectUseLaw.TrapOffered(null, null) && !GameObjectUseLaw.TrapOffered(12, 0) &&
              GameObjectUseLaw.TrapOffered(12, 0x1000) &&
              !WorldCursorUiLaw.HighlightableGameObject(6, 0, 0, true, false, false, trapOffered: false) &&
              WorldCursorUiLaw.GameObject(6, 0, 0, 0, false, false, true, true, true, trapOffered: false) is null,
            "a trap with no lock was offered");

        Check(PickOcclusionLaw.IsProp("ElwynnFence01.m2") && PickOcclusionLaw.IsProp("Tree.M2#1234") &&
              PickOcclusionLaw.IsProp("a.mdx") && !PickOcclusionLaw.IsProp("Inn.wmo#77") &&
              !PickOcclusionLaw.IsProp("?"), "which collision belongs to a prop");

        // Bear has neither the stance flag nor the interact flag; tree-like forms may talk.
        ShapeshiftFormInfo Form(uint flags) => new(5, 0, "", flags);
        Check(SpellFormLaw.EndsNpcTalk(0, 5, Form(0)) && !SpellFormLaw.EndsNpcTalk(5, 5, Form(0)) &&
              !SpellFormLaw.EndsNpcTalk(5, 0, null) && !SpellFormLaw.EndsNpcTalk(0, 5, null) &&
              !SpellFormLaw.EndsNpcTalk(17, 18, Form(1)) && !SpellFormLaw.EndsNpcTalk(0, 5, Form(8)),
            "which form change ends a talk");

        string data5875 = Path.Combine(ClientConfig.FindRepoRoot(), "GameData", "Data");
        using var mpq = new MpqMount(data5875);
        ShapeshiftFormCatalog forms = ShapeshiftFormCatalog.Load(mpq)!;
        bool Ends(byte id) => SpellFormLaw.EndsNpcTalk(0, id, forms.TryGet(id, out var row) ? row : null);
        Check(Ends(1) && Ends(5) && !Ends(17) && !Ends(18) && !Ends(19),
            "cat and bear end a talk, warrior stances do not");

        ChatLanguageCatalog words = ChatLanguageCatalog.Load(mpq)!;
        const string page = "<BR>hello,\nworld. <hello>";
        string foreign = words.GarblePage(1, 0, page);
        Check(foreign == "<BR>kazum,\nmagan. <hello>", "foreign page: " + foreign);
        Check(words.GarblePage(1, 300, page) == page && words.GarblePage(0, 0, page) == page &&
              words.GarbleChat(1, 0, "hello, world.") == "kazum magan ", "known language or chat text changed");
        string wide = string.Concat(Enumerable.Repeat("hello ", 600));
        Check(words.GarblePage(1, 0, wide).Length == wide.Length, "a long foreign page was cut");
        Check(ItemReadPackets.PageLanguage(7, 0) == 7 && ItemReadPackets.PageLanguage(7, 2) == 0,
            "a translated book is still foreign");

        string loop = Path.Combine(ClientConfig.FindRepoRoot(), "MSUIClient", "GameLoop");
        string use = SourceText.Read(Path.Combine(loop, "Scene", "GameLoop.GameObjects.cs"));
        string cursor = SourceText.Read(Path.Combine(loop, "Hud", "GameLoop.WorldCursor.cs"));
        string click = SourceText.Read(Path.Combine(loop, "Combat", "GameLoop.Targeting.cs"));
        string control = SourceText.Read(Path.Combine(loop, "Scene", "GameLoop.Control.cs"));
        Check(click.Contains("UseGameObject(goClicked, playerClick: true)", StringComparison.Ordinal) &&
              control.Contains("if (UseGameObject(guid)) _cvPendingInteractGuid = 0;", StringComparison.Ordinal) &&
              use.Contains("\"ERR_USE_TOO_FAR\"", StringComparison.Ordinal) &&
              use.Contains("JoinMeetingStone(go)", StringComparison.Ordinal) &&
              cursor.Contains("GameObjectInReach(hoveredGo, goActorBody.Position)", StringComparison.Ordinal),
            "click and cursor share one range, and only a click tells the player");
    }

    private static bool Near(float value, float wanted) => MathF.Abs(value - wanted) < .001f;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
