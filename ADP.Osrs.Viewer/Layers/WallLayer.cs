using ADP.Osrs.Collision;
using Raylib_cs;

namespace ADP.Osrs.Viewer.Layers;

/// <summary>
/// Red lines on tile edges that cannot be crossed although both tiles are walkable: walls, fences, closed doors.
/// Only drawn when zoomed in to at least 8 pixels per tile.
/// </summary>
internal sealed class WallLayer
{
    public const float MinZoom = 8f;

    private static readonly Color WallColor = new(230, 40, 40, 255);

    private readonly CollisionMap _collision;

    public WallLayer(CollisionMap collision)
    {
        this._collision = collision;
    }

    public bool Enabled { get; set; } = true;

    public void Draw(in ViewContext view)
    {
        if (!this.Enabled || view.Zoom < MinZoom)
        {
            return;
        }

        int plane = view.Plane;
        float thickness = MathF.Max(2f / view.Zoom, 0.08f);

        // One extra row and column, so edges that belong to tiles just outside the view are drawn too.
        for (int y = view.MinGameY - 1; y <= view.MaxGameY; y++)
        {
            // Walking along the row, each tile's walkability is looked up once and reused for its western neighbour.
            bool eastWalkable = this._collision.IsWalkable(view.MinGameX - 1, y, plane);

            for (int x = view.MinGameX - 1; x <= view.MaxGameX; x++)
            {
                bool walkable = eastWalkable;
                eastWalkable = this._collision.IsWalkable(x + 1, y, plane);

                if (!walkable)
                {
                    continue;
                }

                var tile = WorldSpace.TileRect(x, y);

                // North edge: the top side of the tile's rectangle.
                if (!this._collision.CanMoveNorth(x, y, plane) && this._collision.IsWalkable(x, y + 1, plane))
                {
                    Raylib.DrawRectangleRec(new Rectangle(tile.X, tile.Y - thickness / 2f, 1f, thickness), WallColor);
                }

                // East edge: the right side.
                if (eastWalkable && !this._collision.CanMoveEast(x, y, plane))
                {
                    Raylib.DrawRectangleRec(new Rectangle(tile.X + 1f - thickness / 2f, tile.Y, thickness, 1f), WallColor);
                }
            }
        }
    }
}
