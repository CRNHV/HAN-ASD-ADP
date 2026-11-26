namespace ADP.Osrs.Tiles;

/// <summary>One 256×256 PNG of Explv's map tiles: <c>{plane}/{zoom}/{x}/{y}.png</c>.</summary>
public readonly record struct ExplvTileKey(int Plane, int Zoom, int X, int Y);

/// <summary>A rectangle in viewer world units (1 unit = 1 game tile, y grows south like the screen).</summary>
public readonly record struct WorldRect(int X, int Y, int Width, int Height);

/// <summary>
/// The geometry of Explv's map tiles and of the viewer's world space.
///
/// Tile (z, tx, ty) uses the TMS convention (ty grows north) and covers S = 2^(14 - z) game tiles per side,
/// starting at game (960 + tx * S, 1216 + ty * S). Each PNG is 256×256 and pixel row 0 is the north edge.
/// The map spans game x 960..4223 and game y 1216..12607.
/// </summary>
public static class ExplvTileMath
{
    public const int MinZoom = 3;
    public const int MaxZoom = 11;
    public const int MinPlane = 0;
    public const int MaxPlane = 3;
    public const int TilePixels = 256;

    public const int MapMinX = 960;
    public const int MapMinY = 1216;
    public const int MapMaxX = 4223;
    public const int MapMaxY = 12607;
    public const int MapWidth = MapMaxX - MapMinX + 1;
    public const int MapHeight = MapMaxY - MapMinY + 1;

    /// <summary>S: the number of game tiles along one side of a map tile.</summary>
    public static int GameTilesPerTile(int zoom) => 1 << (14 - zoom);

    /// <summary>PNG pixels per game tile: 2^(z - 6). Zoom 8 = 4 px, zoom 11 = 32 px.</summary>
    public static double PixelsPerGameTile(int zoom) => Math.Pow(2, zoom - 6);

    /// <summary>The game tiles covered by a map tile, all bounds inclusive.</summary>
    public static (int MinX, int MinY, int MaxX, int MaxY) GameBounds(int zoom, int tileX, int tileY)
    {
        int size = GameTilesPerTile(zoom);
        int minX = MapMinX + tileX * size;
        int minY = MapMinY + tileY * size;
        return (minX, minY, minX + size - 1, minY + size - 1);
    }

    /// <summary>The map tile that contains a game tile.</summary>
    public static (int X, int Y) TileContaining(int zoom, int gameX, int gameY)
    {
        int shift = 14 - zoom;
        return ((gameX - MapMinX) >> shift, (gameY - MapMinY) >> shift);
    }

    /// <summary>Number of tile columns at a zoom level (zoom 8: 51, zoom 11: 408, zoom 5: 7).</summary>
    public static int TileCountX(int zoom) => (MapWidth + GameTilesPerTile(zoom) - 1) / GameTilesPerTile(zoom);

    /// <summary>Number of tile rows at a zoom level (zoom 8: 178, zoom 11: 1424, zoom 5: 23).</summary>
    public static int TileCountY(int zoom) => (MapHeight + GameTilesPerTile(zoom) - 1) / GameTilesPerTile(zoom);

    public static bool IsInRange(ExplvTileKey key)
    {
        return key.Plane >= MinPlane && key.Plane <= MaxPlane
            && key.Zoom >= MinZoom && key.Zoom <= MaxZoom
            && key.X >= 0 && key.X < TileCountX(key.Zoom)
            && key.Y >= 0 && key.Y < TileCountY(key.Zoom);
    }

    /// <summary>
    /// The zoom level to show when one game tile is <paramref name="screenPixelsPerGameTile"/> pixels on screen:
    /// the first level that is at least that sharp, clamped to the levels that exist.
    /// </summary>
    public static int ZoomFor(double screenPixelsPerGameTile)
    {
        if (!(screenPixelsPerGameTile > 0))
        {
            return MinZoom;
        }

        return Math.Clamp((int)Math.Ceiling(6 + Math.Log2(screenPixelsPerGameTile)), MinZoom, MaxZoom);
    }

    /// <summary>Viewer world rectangle of one game tile: (x - 960, 12607 - y, 1, 1).</summary>
    public static WorldRect WorldRectOfGameTile(int gameX, int gameY) =>
        new(gameX - MapMinX, MapMaxY - gameY, 1, 1);

    /// <summary>Viewer world rectangle of a map tile: (tx * S, 11392 - (ty + 1) * S, S, S).</summary>
    public static WorldRect WorldRectOfTile(int zoom, int tileX, int tileY)
    {
        int size = GameTilesPerTile(zoom);
        return new WorldRect(tileX * size, MapHeight - (tileY + 1) * size, size, size);
    }

    /// <summary>The game tile under a viewer world position.</summary>
    public static (int X, int Y) GameTileAtWorld(double worldX, double worldY) =>
        (MapMinX + (int)Math.Floor(worldX), MapMaxY - (int)Math.Floor(worldY));
}
