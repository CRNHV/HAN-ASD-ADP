using ADP.Lib.AdpGraph;
using ADP.Lib.AdpPathfinding;
using ADP.Osrs.Collision;
using ADP.Osrs.Graph;

namespace ADP.Osrs.Search;

/// <summary>
/// Not a search: draws a straight (Bresenham) line from start to goal on the start's plane, straight through walls.
/// It exists to demo and smoke-test the viewer before a real algorithm is written. It never reads graph edges.
/// </summary>
public sealed class StraightLinePreview : IPathFinder
{
    private readonly OsrsGraph _graph;

    public StraightLinePreview(OsrsGraph graph)
    {
        this._graph = graph;
    }

    public string Name => "Preview: straight line (ignores walls, not a search)";

    public PathResult FindPath(IWeightedGraph graph, int start, int goal, ISearchListener listener)
    {
        // Tile node ids are the same in every transport mode, so any OsrsGraph can translate them.
        var osrs = graph as OsrsGraph ?? this._graph;

        if (!osrs.TryGetPoint(start, out var from) || !osrs.TryGetPoint(goal, out var to) || from.Plane != to.Plane)
        {
            return PathResult.NotFound;
        }

        var nodes = new List<int>();

        int x = from.X;
        int y = from.Y;
        int dx = Math.Abs(to.X - from.X);
        int dy = -Math.Abs(to.Y - from.Y);
        int stepX = from.X < to.X ? 1 : -1;
        int stepY = from.Y < to.Y ? 1 : -1;
        int error = dx + dy;

        while (true)
        {
            if (!osrs.TryGetNode(new WorldPoint(x, y, from.Plane), out int node))
            {
                return PathResult.NotFound;
            }

            listener.OnSettled(node, nodes.Count);
            nodes.Add(node);

            if (x == to.X && y == to.Y)
            {
                break;
            }

            int doubled = 2 * error;
            if (doubled >= dy)
            {
                error += dy;
                x += stepX;
            }

            if (doubled <= dx)
            {
                error += dx;
                y += stepY;
            }
        }

        return PathResult.Of(nodes, nodes.Count - 1);
    }
}
