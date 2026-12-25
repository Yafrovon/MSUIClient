using System.Numerics;

namespace MSUIClient.Formats;

public readonly record struct TaxiPathInfo(uint Id, uint From, uint To, uint Cost);

/// <summary>Build-5875 TaxiPath.dbc directed edge and fare catalog.</summary>
public sealed class TaxiPathCatalog
{
    public const string Path = @"DBFilesClient\TaxiPath.dbc";
    private readonly Dictionary<(uint From, uint To), TaxiPathInfo> _byPair = [];
    private readonly Dictionary<uint, List<TaxiPathInfo>> _from = [];
    public int Count => _byPair.Count;

    public TaxiPathCatalog(IEnumerable<TaxiPathInfo> paths)
    {
        foreach (TaxiPathInfo path in paths)
        {
            if (path.Id == 0 || path.From == 0 || path.To == 0) continue;
            _byPair[(path.From, path.To)] = path;
            if (!_from.TryGetValue(path.From, out List<TaxiPathInfo>? outgoing))
                _from[path.From] = outgoing = [];
            outgoing.Add(path);
        }
    }

    public bool TryBetween(uint from, uint to, out TaxiPathInfo path) =>
        _byPair.TryGetValue((from, to), out path);

    public IReadOnlyList<TaxiPathInfo> From(uint node) =>
        _from.TryGetValue(node, out List<TaxiPathInfo>? paths) ? paths : [];

    public static TaxiPathCatalog? Load(MpqMount mpq)
    {
        byte[]? bytes = mpq.ReadFile(Path);
        DbcFile? dbc = bytes is null ? null : DbcFile.Parse(bytes);
        if (dbc is null || dbc.FieldCount < 4 || dbc.RecordSize < 16) return null;
        var rows = new List<TaxiPathInfo>(dbc.RecordCount);
        for (int row = 0; row < dbc.RecordCount; row++)
            rows.Add(new(dbc.GetUInt(row, 0), dbc.GetUInt(row, 1),
                dbc.GetUInt(row, 2), dbc.GetUInt(row, 3)));
        return new(rows);
    }
}

public readonly record struct TaxiContinentInfo(
    uint MapId, Vector2 TaxiMinimum, Vector2 TaxiMaximum)
{
    /// <summary>Byte-verified 1.12 taxi projection, including its cross-axis denominators.</summary>
    public Vector2 Project(Vector3 world)
    {
        float xSpan = TaxiMaximum.X - TaxiMinimum.X;
        float ySpan = TaxiMaximum.Y - TaxiMinimum.Y;
        if (MathF.Abs(xSpan) < float.Epsilon || MathF.Abs(ySpan) < float.Epsilon)
            return Vector2.Zero;
        return new((TaxiMaximum.Y - world.Y) / xSpan,
            (world.X - TaxiMinimum.X) / ySpan);
    }
}

/// <summary>WorldMapContinent.dbc taxi-map projection rows, keyed by MapID.</summary>
public sealed class TaxiContinentCatalog
{
    public const string Path = @"DBFilesClient\WorldMapContinent.dbc";
    private readonly Dictionary<uint, TaxiContinentInfo> _byMap = [];
    public bool TryGet(uint mapId, out TaxiContinentInfo continent) =>
        _byMap.TryGetValue(mapId, out continent);

    public static TaxiContinentCatalog? Load(MpqMount mpq)
    {
        byte[]? bytes = mpq.ReadFile(Path);
        DbcFile? dbc = bytes is null ? null : DbcFile.Parse(bytes);
        if (dbc is null || dbc.FieldCount < 13 || dbc.RecordSize < 52) return null;
        var result = new TaxiContinentCatalog();
        for (int row = 0; row < dbc.RecordCount; row++)
        {
            uint mapId = dbc.GetUInt(row, 1);
            result._byMap[mapId] = new(mapId,
                new Vector2(dbc.GetFloat(row, 9), dbc.GetFloat(row, 10)),
                new Vector2(dbc.GetFloat(row, 11), dbc.GetFloat(row, 12)));
        }
        return result;
    }
}

public readonly record struct TaxiResolvedRoute(uint[] Chain, uint Fare, float Length);

/// <summary>One listed stop. Fare is the raw sum the express packet carries; Price is what the
/// map shows before the flight master's discount: the direct path's price when there is one.</summary>
public readonly record struct TaxiRouteView(
    TaxiNodeInfo Node, Vector2 Position, bool Current, uint Fare, uint Price,
    uint[] Chain, Vector4[] Segments, uint[] Drawn);

/// <summary>The 1.12 flight map: which stops are listed, which way each is flown, what it costs.</summary>
public static class TaxiRoutePlanner
{
    /// <summary>What a hop weighs when the path back has no points.</summary>
    public const float NoPoints = 99_999_997_952f;
    private const uint MaximumNodeId = 256;

    /// <summary>The flown length of one path: straight steps between its points.</summary>
    public static float PathLength(IReadOnlyList<Vector3> points)
    {
        float sum = 0;
        for (int i = 1; i < points.Count; i++)
        {
            double x = points[i].X - points[i - 1].X;
            double y = (double)points[i].Y - points[i - 1].Y;
            double z = (double)points[i].Z - points[i - 1].Z;
            sum = (float)(sum + Math.Sqrt(z * z + x * x + y * y));
        }
        return sum;
    }

    /// <summary>
    /// The route to every slot. The search is depth first in slot order and a slot keeps its
    /// first route unless a strictly shorter one comes. A hop weighs the length of the path
    /// BACK (to -> from), not of the path flown. A blocked slot is never entered.
    /// </summary>
    public static TaxiResolvedRoute?[] Search(IReadOnlyList<uint> slots, uint current,
        Func<uint, uint, uint?> price, Func<uint, uint, float> pathLength, Func<uint, bool> blocked)
    {
        var routes = new TaxiResolvedRoute?[slots.Count];
        if (slots.Count == 0) return routes;
        var hops = new (int To, uint Price, float Back)[slots.Count][];
        for (int from = 0; from < slots.Count; from++)
        {
            var list = new List<(int, uint, float)>();
            for (int to = 0; to < slots.Count; to++)
                if (price(slots[from], slots[to]) is { } cost)
                    list.Add((to, cost, pathLength(slots[to], slots[from])));
            hops[from] = [.. list];
        }

        void Relax(int from)
        {
            foreach ((int to, uint cost, float back) in hops[from])
            {
                if (blocked(slots[to]) || routes[from] is not { } here) continue;
                float length = (float)((double)back + here.Length);
                if (routes[to] is { } held && !(length < held.Length)) continue;
                routes[to] = new([.. here.Chain, slots[to]], unchecked(here.Fare + cost), length);
                Relax(to);
            }
        }

        int seed = 0;
        for (int i = 0; i < slots.Count; i++) if (slots[i] == current) { seed = i; break; }
        routes[seed] = new([current], 0, 0);
        Relax(seed);
        return routes;
    }

    /// <summary>A stop only the other side can use names that side's mount and not ours.</summary>
    public static bool OtherSideOnly(byte race, uint firstMount, uint secondMount)
    {
        bool horde = firstMount is 2224 or 3574 || secondMount is 2224 or 3574;
        bool alliance = firstMount is 3837 or 541 || secondMount is 3837 or 541;
        return race switch
        {
            1 or 3 or 4 or 7 => horde && !alliance,
            2 or 5 or 6 or 8 => alliance && !horde,
            _ => false,
        };
    }

    /// <summary>
    /// The fare on the map: the server discounts and rounds every leg by itself, so the shown sum
    /// does too. What is sent stays the raw sum.
    /// </summary>
    public static uint ShownFare(TaxiPathCatalog paths, IReadOnlyList<uint> stops, float multiplier)
    {
        uint sum = 0;
        for (int i = 1; i < stops.Count; i++)
            if (paths.TryBetween(stops[i - 1], stops[i], out TaxiPathInfo leg))
                sum += Engine.UI.VendorPriceLaw.Apply(leg.Cost, multiplier);
        return sum;
    }

    public static TaxiRouteView[] BuildVisible(
        TaxiNodeCatalog nodes,
        TaxiPathCatalog paths,
        TaxiPathNodeCatalog? points,
        TaxiContinentInfo continent,
        IReadOnlySet<uint> known,
        uint currentNode,
        byte race)
    {
        if (!nodes.TryGet(currentNode, out TaxiNodeInfo current)) return [];
        bool Inside(Vector3 at) =>
            !(at.X > continent.TaxiMaximum.X || at.X < continent.TaxiMinimum.X ||
              at.Y > continent.TaxiMaximum.Y || at.Y < continent.TaxiMinimum.Y);
        TaxiNodeInfo[] listed = [.. nodes.Nodes
            .Where(node => node.Id is >= 1 and <= MaximumNodeId && known.Contains(node.Id) &&
                node.MapId == current.MapId && Inside(node.Position))
            .OrderBy(node => node.Id)];
        Dictionary<uint, TaxiNodeInfo> byId = listed.ToDictionary(node => node.Id);
        float Length(uint from, uint to) =>
            paths.TryBetween(from, to, out TaxiPathInfo path) && points is not null &&
            points.TryGet(path.Id, out TaxiPathNode[] line)
                ? PathLength([.. line.Select(point => point.Position)]) : NoPoints;
        TaxiResolvedRoute?[] routes = Search([.. listed.Select(node => node.Id)], currentNode,
            (from, to) => paths.TryBetween(from, to, out TaxiPathInfo path) ? path.Cost : null,
            Length, id => OtherSideOnly(race, byId[id].FirstMount, byId[id].SecondMount));

        var result = new List<TaxiRouteView>(listed.Length);
        for (int i = 0; i < listed.Length; i++)
        {
            TaxiNodeInfo node = listed[i];
            Vector2 position = continent.Project(node.Position);
            if (node.Id == currentNode)
            {
                result.Add(new(node, position, true, 0, 0, [node.Id], [], []));
                continue;
            }
            if (routes[i] is not { } route) continue;
            // A direct path is flown as it is, whatever the search found to be shorter.
            bool direct = paths.TryBetween(currentNode, node.Id, out TaxiPathInfo straight);
            uint[] drawn = direct ? [currentNode, node.Id] : route.Chain;
            Vector4[] segments = [.. drawn.Zip(drawn.Skip(1), (from, to) =>
            {
                Vector2 source = continent.Project(byId.GetValueOrDefault(from, current).Position);
                Vector2 destination = continent.Project(byId[to].Position);
                return new Vector4(source.X, source.Y, destination.X, destination.Y);
            })];
            result.Add(new(node, position, false, route.Fare, direct ? straight.Cost : route.Fare,
                route.Chain, segments, drawn));
        }
        return [.. result];
    }
}
