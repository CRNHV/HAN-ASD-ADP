using ADP.Osrs.Collision;

namespace ADP.Lib.Tests.Osrs;

public class TileIndexTests
{
    // Deliberately unsorted. Sorted by (regionX, regionY, plane) this becomes:
    // block 0 = (49,60,0), block 1 = (50,50,0), block 2 = (50,50,1), block 3 = (50,51,0).
    private static TileIndex CreateIndex() => new(new[]
    {
        new RegionPlane(50, 51, 0),
        new RegionPlane(50, 50, 1),
        new RegionPlane(49, 60, 0),
        new RegionPlane(50, 50, 0),
    });

    [Fact]
    public void BlocksAreNumberedInSortedOrder()
    {
        var index = CreateIndex();

        Assert.Equal(4, index.BlockCount);
        Assert.Equal(4 * 4096, index.TileNodeCount);
        Assert.Equal(0, index.GetBlock(49, 60, 0));
        Assert.Equal(1, index.GetBlock(50, 50, 0));
        Assert.Equal(2, index.GetBlock(50, 50, 1));
        Assert.Equal(3, index.GetBlock(50, 51, 0));
        Assert.Equal(new RegionPlane(50, 50, 1), index.GetRegionPlane(2));
    }

    [Theory]
    [InlineData(3136, 3840, 0, 0)]                  // first tile of block 0
    [InlineData(3199, 3903, 0, 4095)]               // last tile of block 0
    [InlineData(3200, 3200, 0, 4096)]               // first tile of block 1
    [InlineData(3263, 3263, 0, 2 * 4096 - 1)]       // last tile of block 1
    [InlineData(3200, 3200, 1, 2 * 4096)]           // first tile of block 2
    [InlineData(3263, 3263, 1, 3 * 4096 - 1)]       // last tile of block 2
    [InlineData(3200, 3264, 0, 3 * 4096)]           // first tile of block 3
    [InlineData(3263, 3327, 0, 4 * 4096 - 1)]       // last tile of block 3
    [InlineData(3201, 3202, 0, 4096 + 2 * 64 + 1)]  // node = block * 4096 + localY * 64 + localX
    public void TilesRoundTrip(int x, int y, int plane, int expectedNode)
    {
        var index = CreateIndex();
        var point = new WorldPoint(x, y, plane);

        Assert.True(index.TryGetNode(point, out int node));
        Assert.Equal(expectedNode, node);
        Assert.Equal(point, index.GetPoint(node));
    }

    [Theory]
    [InlineData(3264, 3200, 0)]   // region 51_50 is unknown
    [InlineData(3200, 3264, 1)]   // region 50_51 has no plane 1
    [InlineData(3200, 3200, 2)]
    [InlineData(3200, 3200, 4)]
    [InlineData(3200, 3200, -1)]
    [InlineData(0, 0, 0)]
    [InlineData(-1, -1, 0)]
    [InlineData(100000, 100000, 0)]
    public void UnknownTilesHaveNoNode(int x, int y, int plane)
    {
        var index = CreateIndex();

        Assert.False(index.TryGetNode(new WorldPoint(x, y, plane), out int node));
        Assert.Equal(-1, node);
    }

    [Fact]
    public void GetPointRejectsNodesOutsideTheIndex()
    {
        var index = CreateIndex();

        Assert.Throws<ArgumentOutOfRangeException>(() => index.GetPoint(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => index.GetPoint(index.TileNodeCount));
    }

    [Fact]
    public void IndexFromACollisionMapUsesItsRegionPlanes()
    {
        var map = new SyntheticCollision().AddRegion(50, 50, planes: 2).AddRegion(51, 50).Build();

        var index = TileIndex.FromCollisionMap(map);

        Assert.Equal(3, index.BlockCount);
        Assert.Equal(0, index.GetBlock(50, 50, 0));
        Assert.Equal(1, index.GetBlock(50, 50, 1));
        Assert.Equal(2, index.GetBlock(51, 50, 0));
        Assert.Equal(-1, index.GetBlock(51, 50, 1));
    }
}
