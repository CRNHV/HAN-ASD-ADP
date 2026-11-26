using ADP.Osrs.Tiles;

namespace ADP.Lib.Tests.Osrs;

public class ExplvTileMathTests
{
    [Fact]
    public void Zoom8TileCoversOneRegion()
    {
        Assert.Equal(64, ExplvTileMath.GameTilesPerTile(8));
        Assert.Equal((3200, 3200, 3263, 3263), ExplvTileMath.GameBounds(8, 35, 31));
    }

    [Fact]
    public void Zoom11TileCoversEightByEightTiles()
    {
        Assert.Equal(8, ExplvTileMath.GameTilesPerTile(11));
        Assert.Equal((3224, 3224, 3231, 3231), ExplvTileMath.GameBounds(11, 283, 251));
    }

    [Fact]
    public void TileContainingLumbridgeSpawn()
    {
        Assert.Equal((35, 31), ExplvTileMath.TileContaining(8, 3222, 3218));
        Assert.Equal((282, 250), ExplvTileMath.TileContaining(11, 3222, 3218));
        Assert.Equal((0, 0), ExplvTileMath.TileContaining(8, 960, 1216));
        Assert.Equal((-1, -1), ExplvTileMath.TileContaining(8, 959, 1215));
    }

    [Theory]
    [InlineData(8, 4.0)]
    [InlineData(11, 32.0)]
    [InlineData(6, 1.0)]
    [InlineData(3, 0.125)]
    public void PixelsPerGameTile(int zoom, double expected)
    {
        Assert.Equal(expected, ExplvTileMath.PixelsPerGameTile(zoom));
        Assert.Equal(ExplvTileMath.TilePixels, ExplvTileMath.PixelsPerGameTile(zoom) * ExplvTileMath.GameTilesPerTile(zoom));
    }

    [Theory]
    [InlineData(8, 51, 178)]     // x 0..50, y 0..177: 9,078 tiles
    [InlineData(11, 408, 1424)]  // x 0..407, y 0..1423
    [InlineData(5, 7, 23)]       // x 0..6, y 0..22
    public void TileRangesPerZoom(int zoom, int countX, int countY)
    {
        Assert.Equal(countX, ExplvTileMath.TileCountX(zoom));
        Assert.Equal(countY, ExplvTileMath.TileCountY(zoom));

        Assert.True(ExplvTileMath.IsInRange(new ExplvTileKey(0, zoom, 0, 0)));
        Assert.True(ExplvTileMath.IsInRange(new ExplvTileKey(3, zoom, countX - 1, countY - 1)));
        Assert.False(ExplvTileMath.IsInRange(new ExplvTileKey(0, zoom, countX, 0)));
        Assert.False(ExplvTileMath.IsInRange(new ExplvTileKey(0, zoom, 0, countY)));
        Assert.False(ExplvTileMath.IsInRange(new ExplvTileKey(0, zoom, -1, 0)));
        Assert.False(ExplvTileMath.IsInRange(new ExplvTileKey(4, zoom, 0, 0)));
    }

    [Fact]
    public void ZoomLevelsOutsideThreeToElevenDoNotExist()
    {
        Assert.False(ExplvTileMath.IsInRange(new ExplvTileKey(0, 2, 0, 0)));
        Assert.False(ExplvTileMath.IsInRange(new ExplvTileKey(0, 12, 0, 0)));
        Assert.Equal(51 * 178, ExplvTileMath.TileCountX(8) * ExplvTileMath.TileCountY(8));
    }

    [Fact]
    public void Zoom8TileIsExactlyRegionPlus15And19()
    {
        for (int tileX = 0; tileX < ExplvTileMath.TileCountX(8); tileX += 5)
        {
            for (int tileY = 0; tileY < ExplvTileMath.TileCountY(8); tileY += 7)
            {
                var (minX, minY, maxX, maxY) = ExplvTileMath.GameBounds(8, tileX, tileY);

                Assert.Equal(tileX + 15, minX >> 6);
                Assert.Equal(tileX + 15, maxX >> 6);
                Assert.Equal(tileY + 19, minY >> 6);
                Assert.Equal(tileY + 19, maxY >> 6);
                Assert.Equal(0, minX & 63);
                Assert.Equal(63, maxX & 63);
                Assert.Equal(0, minY & 63);
                Assert.Equal(63, maxY & 63);
            }
        }
    }

    [Theory]
    [InlineData(0.25, 4)]
    [InlineData(1.0, 6)]
    [InlineData(1.5, 7)]
    [InlineData(4.0, 8)]
    [InlineData(4.01, 9)]
    [InlineData(8.0, 9)]
    [InlineData(32.0, 11)]
    [InlineData(64.0, 11)]
    [InlineData(0.01, 3)]
    [InlineData(0.0, 3)]
    public void ZoomForScreenScale(double pixelsPerTile, int expectedZoom)
    {
        Assert.Equal(expectedZoom, ExplvTileMath.ZoomFor(pixelsPerTile));
    }

    [Fact]
    public void WorldRectOfAGameTile()
    {
        // Tile (x, y) is drawn at (x - 960, 12607 - y, 1, 1): world y grows south.
        Assert.Equal(new WorldRect(0, 0, 1, 1), ExplvTileMath.WorldRectOfGameTile(960, 12607));
        Assert.Equal(new WorldRect(3263, 11391, 1, 1), ExplvTileMath.WorldRectOfGameTile(4223, 1216));
        Assert.Equal(new WorldRect(2262, 9389, 1, 1), ExplvTileMath.WorldRectOfGameTile(3222, 3218));
    }

    [Fact]
    public void WorldRectOfAMapTile()
    {
        // (tx * S, 11392 - (ty + 1) * S, S, S)
        Assert.Equal(new WorldRect(35 * 64, 11392 - 32 * 64, 64, 64), ExplvTileMath.WorldRectOfTile(8, 35, 31));
        Assert.Equal(new WorldRect(283 * 8, 11392 - 252 * 8, 8, 8), ExplvTileMath.WorldRectOfTile(11, 283, 251));
    }

    [Theory]
    [InlineData(8, 35, 31)]
    [InlineData(11, 283, 251)]
    [InlineData(3, 0, 0)]
    [InlineData(5, 6, 22)]
    [InlineData(8, 50, 177)]
    [InlineData(11, 407, 1423)]
    public void MapTileRectIsTheUnionOfTheGameTileRectsItCovers(int zoom, int tileX, int tileY)
    {
        var (minX, minY, maxX, maxY) = ExplvTileMath.GameBounds(zoom, tileX, tileY);
        var tileRect = ExplvTileMath.WorldRectOfTile(zoom, tileX, tileY);

        // North-west game tile → top-left corner; south-east game tile → bottom-right corner.
        var northWest = ExplvTileMath.WorldRectOfGameTile(minX, maxY);
        var southEast = ExplvTileMath.WorldRectOfGameTile(maxX, minY);

        Assert.Equal(northWest.X, tileRect.X);
        Assert.Equal(northWest.Y, tileRect.Y);
        Assert.Equal(southEast.X + southEast.Width, tileRect.X + tileRect.Width);
        Assert.Equal(southEast.Y + southEast.Height, tileRect.Y + tileRect.Height);
        Assert.Equal(ExplvTileMath.GameTilesPerTile(zoom), tileRect.Width);
        Assert.Equal(ExplvTileMath.GameTilesPerTile(zoom), tileRect.Height);
    }

    [Fact]
    public void GameTileAtWorldIsTheInverseOfWorldRectOfGameTile()
    {
        foreach (var (x, y) in new[] { (960, 12607), (3222, 3218), (4223, 1216), (3200, 3263) })
        {
            var rect = ExplvTileMath.WorldRectOfGameTile(x, y);

            Assert.Equal((x, y), ExplvTileMath.GameTileAtWorld(rect.X, rect.Y));
            Assert.Equal((x, y), ExplvTileMath.GameTileAtWorld(rect.X + 0.999, rect.Y + 0.999));
            Assert.Equal((x + 1, y - 1), ExplvTileMath.GameTileAtWorld(rect.X + 1.0, rect.Y + 1.0));
        }
    }
}
