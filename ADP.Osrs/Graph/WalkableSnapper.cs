using ADP.Osrs.Collision;

namespace ADP.Osrs.Graph;

/// <summary>
/// Moves a clicked tile to the nearest walkable tile. This scans coordinates in growing square rings;
/// it does not look at graph edges.
/// </summary>
public sealed class WalkableSnapper
{
    public const int DefaultMaxRadius = 10;

    private readonly CollisionMap _collision;
    private readonly TileIndex _index;

    public WalkableSnapper(CollisionMap collision, TileIndex index)
    {
        this._collision = collision;
        this._index = index;
    }

    public bool TrySnap(WorldPoint clicked, out WorldPoint result) => this.TrySnap(clicked, DefaultMaxRadius, out result);

    /// <summary>
    /// Returns the clicked tile when it is walkable; otherwise the walkable tile in the first square ring
    /// (radius 1..<paramref name="maxRadius"/>, same plane) that has one, nearest by straight-line distance.
    /// </summary>
    public bool TrySnap(WorldPoint clicked, int maxRadius, out WorldPoint result)
    {
        if (this.IsUsable(clicked.X, clicked.Y, clicked.Plane))
        {
            result = clicked;
            return true;
        }

        for (int radius = 1; radius <= maxRadius; radius++)
        {
            int bestDistance = int.MaxValue;
            WorldPoint best = default;

            for (int dy = -radius; dy <= radius; dy++)
            {
                // Top and bottom rows of the ring are complete; the rows in between only have their two ends.
                int step = Math.Abs(dy) == radius ? 1 : 2 * radius;

                for (int dx = -radius; dx <= radius; dx += step)
                {
                    int distance = dx * dx + dy * dy;
                    if (distance < bestDistance && this.IsUsable(clicked.X + dx, clicked.Y + dy, clicked.Plane))
                    {
                        bestDistance = distance;
                        best = new WorldPoint(clicked.X + dx, clicked.Y + dy, clicked.Plane);
                    }
                }
            }

            if (bestDistance != int.MaxValue)
            {
                result = best;
                return true;
            }
        }

        result = default;
        return false;
    }

    /// <summary>Walkable, and it has a node id (so a search can start or end there).</summary>
    private bool IsUsable(int x, int y, int plane)
    {
        return this._collision.IsWalkable(x, y, plane) && this._index.TryGetNode(x, y, plane, out _);
    }
}
