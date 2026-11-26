using ADP.Osrs.Collision;

namespace ADP.Lib.Tests.Osrs;

public class CollisionMapTests
{
    [Fact]
    public void BitOrderMatchesJavaBitSet()
    {
        // Only one bit set: region 50_50, local (1, 2), plane 0, flag 1 (east).
        // Bit index = ((0 * 64 + 2) * 64 + 1) * 4 + 1 = 517 → byte 64, bit 5.
        var bytes = new byte[65];
        bytes[64] = 1 << 5;
        using var zip = SyntheticCollision.Zip(("50_50", bytes));

        var map = CollisionMap.Load(zip);

        Assert.True(map.CanMoveEast(3201, 3202, 0));
        Assert.False(map.CanMoveNorth(3201, 3202, 0));
        Assert.False(map.CanMoveSouth(3201, 3202, 0));
        Assert.False(map.CanMoveWest(3201, 3202, 0));
        Assert.False(map.HasWallNorth(3201, 3202, 0));
        Assert.False(map.HasWallEast(3201, 3202, 0));
        Assert.Equal(Moves.East, map.GetMoves(3201, 3202, 0));

        // The tile to the east is walkable only because it can be left to the west.
        Assert.True(map.IsWalkable(3202, 3202, 0));
        Assert.True(map.CanMoveWest(3202, 3202, 0));
        Assert.False(map.CanMoveEast(3202, 3202, 0));
        Assert.Equal(Moves.West, map.GetMoves(3202, 3202, 0));

        // Nothing else in the region is walkable.
        Assert.True(map.IsWalkable(3201, 3202, 0));
        Assert.False(map.IsWalkable(3200, 3202, 0));
        Assert.False(map.IsWalkable(3203, 3202, 0));
        Assert.False(map.IsWalkable(3201, 3203, 0));
        Assert.False(map.IsWalkable(3201, 3201, 0));
    }

    [Fact]
    public void SyntheticBuilderAndZipLoaderAgree()
    {
        var synthetic = new SyntheticCollision().AddRegion(50, 50).Set(3201, 3202, 0, SyntheticCollision.FlagEast);
        using var zip = synthetic.BuildZip();

        var fromZip = CollisionMap.Load(zip);
        var direct = synthetic.Build();

        Assert.True(fromZip.CanMoveEast(3201, 3202, 0));
        Assert.True(direct.CanMoveEast(3201, 3202, 0));
        Assert.Equal(1, fromZip.RegionCount);
        Assert.Equal(1, fromZip.RegionPlaneCount);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2048, 1)]
    [InlineData(2049, 2)]
    [InlineData(4096, 2)]
    [InlineData(4097, 3)]
    [InlineData(8192, 4)]
    [InlineData(8193, 4)]
    [InlineData(20000, 4)]
    public void PlaneCountIsCeilingOfBytesOver2048CappedAtFour(int byteCount, int expectedPlanes)
    {
        Assert.Equal(expectedPlanes, CollisionMap.PlaneCountFor(byteCount));
    }

    [Fact]
    public void PlaneCountOfLoadedRegionsFollowsTheEntryLength()
    {
        using var zip = SyntheticCollision.Zip(
            ("50_50", new byte[2049]),
            ("50_51", new byte[2048]),
            ("51_50", new byte[8192]));

        var map = CollisionMap.Load(zip);

        Assert.Equal(2, map.GetPlaneCount(50, 50));
        Assert.Equal(1, map.GetPlaneCount(50, 51));
        Assert.Equal(4, map.GetPlaneCount(51, 50));
        Assert.Equal(0, map.GetPlaneCount(52, 52));
        Assert.Equal(3, map.RegionCount);
        Assert.Equal(7, map.RegionPlaneCount);
        Assert.Equal(50, map.MinRegionX);
        Assert.Equal(51, map.MaxRegionX);
        Assert.Equal(50, map.MinRegionY);
        Assert.Equal(51, map.MaxRegionY);
    }

    [Fact]
    public void RegionPlanesAreSortedByRegionXThenRegionYThenPlane()
    {
        using var zip = SyntheticCollision.Zip(
            ("51_50", new byte[1]),
            ("50_51", new byte[1]),
            ("50_50", new byte[2049]));

        var map = CollisionMap.Load(zip);

        Assert.Equal(
            new[]
            {
                new RegionPlane(50, 50, 0),
                new RegionPlane(50, 50, 1),
                new RegionPlane(50, 51, 0),
                new RegionPlane(51, 50, 0),
            },
            map.RegionPlanes);
    }

    [Fact]
    public void BytesBeyondTheEntryAndUnknownRegionsAndPlanesAreZero()
    {
        // 3 bytes of all ones: tiles 0..5 of plane 0 have every flag, the rest of the region has none.
        using var zip = SyntheticCollision.Zip(("50_50", new byte[] { 0xFF, 0xFF, 0xFF }));

        var map = CollisionMap.Load(zip);

        Assert.Equal(0xF, map.GetFlags(3200, 3200, 0));
        Assert.Equal(0xF, map.GetFlags(3205, 3200, 0));
        Assert.Equal(0, map.GetFlags(3206, 3200, 0));
        Assert.Equal(0, map.GetFlags(3200, 3201, 0));

        Assert.Equal(0, map.GetFlags(3200, 3200, 1));   // plane without data
        Assert.Equal(0, map.GetFlags(3200, 3200, 4));   // plane that cannot exist
        Assert.Equal(0, map.GetFlags(3200, 3200, -1));
        Assert.Equal(0, map.GetFlags(3264, 3200, 0));   // region 51_50 is not in the zip
        Assert.Equal(0, map.GetFlags(-5, -5, 0));
        Assert.False(map.IsWalkable(100, 100, 0));
    }

    [Fact]
    public void DiagonalMovesNeedAllFourStraightMoves()
    {
        // A 2×2 open square: every tile can reach the other three.
        var open = new SyntheticCollision().AddRegion(50, 50).Open(3210, 3210, 3211, 3211).Build();

        Assert.Equal(Moves.North | Moves.NorthEast | Moves.East, open.GetMoves(3210, 3210, 0));
        Assert.Equal(Moves.South | Moves.SouthWest | Moves.West, open.GetMoves(3211, 3211, 0));
        Assert.Equal(Moves.North | Moves.West | Moves.NorthWest, open.GetMoves(3211, 3210, 0));
        Assert.Equal(Moves.East | Moves.SouthEast | Moves.South, open.GetMoves(3210, 3211, 0));

        // Same square, but the top edge (3210,3211) → (3211,3211) is closed: no diagonals through it.
        var notched = new SyntheticCollision().AddRegion(50, 50)
            .Set(3210, 3210, 0, SyntheticCollision.FlagNorth)
            .Set(3210, 3210, 0, SyntheticCollision.FlagEast)
            .Set(3211, 3210, 0, SyntheticCollision.FlagNorth)
            .Build();

        Assert.Equal(Moves.North | Moves.East, notched.GetMoves(3210, 3210, 0));
        Assert.Equal(Moves.South, notched.GetMoves(3211, 3211, 0));
        Assert.Equal(Moves.North | Moves.West, notched.GetMoves(3211, 3210, 0));
        Assert.Equal(Moves.South, notched.GetMoves(3210, 3211, 0));
    }

    [Fact]
    public void WallFlagsAreReadFromBitsTwoAndThree()
    {
        var map = new SyntheticCollision().AddRegion(50, 50)
            .Set(3205, 3206, 0, SyntheticCollision.FlagWallNorth)
            .Set(3207, 3208, 0, SyntheticCollision.FlagWallEast)
            .Build();

        Assert.True(map.HasWallNorth(3205, 3206, 0));
        Assert.False(map.HasWallEast(3205, 3206, 0));
        Assert.True(map.HasWallEast(3207, 3208, 0));
        Assert.False(map.HasWallNorth(3207, 3208, 0));

        // Wall flags do not make a tile walkable.
        Assert.False(map.IsWalkable(3205, 3206, 0));
        Assert.Equal(0, map.GetMoves(3205, 3206, 0));
    }
}
