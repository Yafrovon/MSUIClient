using System.Numerics;
using System.Runtime.InteropServices;
using MSUIClient.Formats;
using MSUIClient.Player;
using MSUIClient.World.Collision;

/// <summary>
/// --lifts: a rider on every spot of the Undercity and Thunder Bluff decks, taken up and down the whole
/// way of the lift by <see cref="LiftRiderLaw"/> against the real shafts. The travel is
/// TransportAnimation.dbc's. The archives do not say where a lift is spawned, so the shaft centres here
/// were read off the geometry (the clear column between the walls, the masts).
///
/// Stopped at the rim is right: an Undercity doorway's lintel and the edge of a mesa landing reach a
/// little over the deck. A stop farther in, or anywhere in the free part of a shaft, is not.
/// </summary>
static class LiftRides
{
    /// <summary>Deck is the radius of the car's walkable floor, from its collision hull.</summary>
    private readonly record struct Lift(string Name, string Map, int MapId, Vector3 Bottom, uint Entry, float Deck);

    private static readonly Lift[] Lifts =
    [
        new("undercity-west", "Azeroth", 0, new(1544.24f, 240.77f, -40.9f), 20655, 7.5f),
        new("undercity-north", "Azeroth", 0, new(1596.15f, 291.80f, -40.9f), 20652, 7.5f),
        new("undercity-south", "Azeroth", 0, new(1595.30f, 188.67f, -40.9f), 20649, 7.5f),
        new("thunder-bluff-north-a", "Kalimdor", 1, new(-1286.2f, 189.7f, 68.6f), 4170, 4.2f),
        new("thunder-bluff-north-b", "Kalimdor", 1, new(-1308.3f, 185.4f, 68.6f), 4171, 4.2f),
    ];

    public static bool Run(MpqMount mpq, string data, string mmaps, BodySize human)
    {
        TransportAnimationCatalog catalog = TransportAnimationCatalog.Load(mpq)!;
        bool good = true;
        foreach (Lift lift in Lifts)
        {
            if (!catalog.TryGet(lift.Entry, out ElevatorKeyframe[] path)) { Console.WriteLine($"{lift.Name}: no path"); good = false; continue; }
            float rise = path.Max(k => k.LocalPosition.Z) - path.Min(k => k.LocalPosition.Z);
            Scene scene = Scene.Load(mpq, data, mmaps, new Area(lift.Name, lift.Map, lift.MapId, lift.Bottom, 25f));
            foreach ((string body, BodyShape shape) in new[]
                     {
                         ("rays", new BodyShape(LiftRiderLaw.MiddleHalfWidth, 2.1f)),
                         ("human", new BodyShape(human.HalfWidth, human.Height)),
                     })
            {
                int spots = 0, thrown = 0;
                float clear = lift.Deck;
                var first = "";
                for (float x = -lift.Deck; x <= lift.Deck; x += 0.25f)
                for (float y = -lift.Deck; y <= lift.Deck; y += 0.25f)
                {
                    float from = MathF.Sqrt(x * x + y * y);
                    if (from > lift.Deck) continue;
                    spots++;
                    Vector3 at = lift.Bottom + new Vector3(x, y, 0f);
                    bool up = Thrown(scene.World, shape, at, rise, out Vector3 where);
                    if (!up && !Thrown(scene.World, shape, at + new Vector3(0f, 0f, rise), -rise, out where)) continue;
                    thrown++;
                    if (from >= clear) continue;
                    clear = from;
                    first = $", nearest at {where.X - lift.Bottom.X:F2},{where.Y - lift.Bottom.Y:F2} height {where.Z - lift.Bottom.Z:F1} going {(up ? "up" : "down")}";
                }
                Console.WriteLine($"   {lift.Name,-22} {body,-6} rise {rise:F1}: {spots} spots, {thrown} thrown off, clear to {clear:F2} of {lift.Deck:F2} yd{first}");
                good &= clear >= lift.Deck * 0.9f;
            }
        }
        Console.WriteLine(good ? "every lift carries its riders" : "REGRESSION: a lift throws off riders who stand well inside its deck");
        return good;
    }

    private static readonly List<SolidFace> Near = [];

    private static bool Thrown(CollisionWorld world, BodyShape shape, Vector3 at, float rise, out Vector3 end)
    {
        end = at;
        // The decks move at most half a yard in a frame at 20 frames a second.
        for (float left = MathF.Abs(rise); left > 0f; left -= 0.5f)
        {
            Vector3 to = end + new Vector3(0f, 0f, MathF.Sign(rise) * MathF.Min(left, 0.5f));
            Near.Clear();
            var margin = new Vector3(shape.HalfWidth + 0.1f, shape.HalfWidth + 0.1f, 0.1f);
            world.GatherFaces(Vector3.Min(end, to) - margin, Vector3.Max(end, to) + margin + new Vector3(0f, 0f, shape.Height), Near);
            if (LiftRiderLaw.Carry(shape, end, to, CollectionsMarshal.AsSpan(Near), out end)) return true;
        }
        return false;
    }
}
