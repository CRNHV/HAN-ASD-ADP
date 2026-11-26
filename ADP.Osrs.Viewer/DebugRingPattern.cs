using ADP.Lib.AdpPathfinding;
using ADP.Osrs.Collision;

namespace ADP.Osrs.Viewer;

/// <summary>
/// Not a search: fills the overlay with about 1.4 million "settled" events in growing square rings, to test how
/// many events per frame the replay can handle. It only looks up node ids; it never reads graph edges.
/// </summary>
internal static class DebugRingPattern
{
    public const int MaxRadius = 600;

    public const string Label = "DEBUG pattern (not a search)";

    /// <summary>Reports every tile that has a node id in the rings of radius 0..600 around the centre, distance = radius.</summary>
    public static void Emit(TileIndex index, WorldPoint centre, ISearchListener listener)
    {
        for (int radius = 0; radius <= MaxRadius; radius++)
        {
            if (radius == 0)
            {
                Report(index, centre.X, centre.Y, centre.Plane, 0, listener);
                continue;
            }

            // Top and bottom rows, corners included.
            for (int dx = -radius; dx <= radius; dx++)
            {
                Report(index, centre.X + dx, centre.Y + radius, centre.Plane, radius, listener);
                Report(index, centre.X + dx, centre.Y - radius, centre.Plane, radius, listener);
            }

            // Left and right columns, without the corners.
            for (int dy = -radius + 1; dy <= radius - 1; dy++)
            {
                Report(index, centre.X - radius, centre.Y + dy, centre.Plane, radius, listener);
                Report(index, centre.X + radius, centre.Y + dy, centre.Plane, radius, listener);
            }
        }
    }

    private static void Report(TileIndex index, int x, int y, int plane, int radius, ISearchListener listener)
    {
        if (index.TryGetNode(x, y, plane, out int node))
        {
            listener.OnSettled(node, radius);
        }
    }
}
