using ADP.Osrs.Collision;
using ADP.Osrs.Graph;

namespace ADP.Lib.Tests.Osrs;

public class WalkableSnapperTests
{
    /// <summary>Region 50_50 with exactly two walkable tiles: (3210, 3210) and, north of it, (3210, 3211).</summary>
    private static WalkableSnapper CreateSnapper()
    {
        var map = new SyntheticCollision().AddRegion(50, 50)
            .Set(3210, 3210, 0, SyntheticCollision.FlagNorth)
            .Build();

        return new WalkableSnapper(map, TileIndex.FromCollisionMap(map));
    }

    [Fact]
    public void AWalkableTileIsReturnedUnchanged()
    {
        var snapper = CreateSnapper();

        Assert.True(snapper.TrySnap(new WorldPoint(3210, 3211, 0), 10, out var result));
        Assert.Equal(new WorldPoint(3210, 3211, 0), result);
    }

    [Fact]
    public void ABlockedTileSnapsToTheNearestWalkableTile()
    {
        var snapper = CreateSnapper();

        // Three tiles east of (3210, 3210): both walkable tiles are in ring 3, (3210, 3210) is nearer.
        Assert.True(snapper.TrySnap(new WorldPoint(3213, 3210, 0), 10, out var result));
        Assert.Equal(new WorldPoint(3210, 3210, 0), result);

        // Three tiles east of (3210, 3211): now that one is nearer.
        Assert.True(snapper.TrySnap(new WorldPoint(3213, 3211, 0), 10, out result));
        Assert.Equal(new WorldPoint(3210, 3211, 0), result);

        // Diagonally below: (3210, 3210) is in ring 2, before (3210, 3211) in ring 3.
        Assert.True(snapper.TrySnap(new WorldPoint(3212, 3208, 0), 10, out result));
        Assert.Equal(new WorldPoint(3210, 3210, 0), result);
    }

    [Fact]
    public void SnappingFailsBeyondTheMaximumRadius()
    {
        var snapper = CreateSnapper();
        var clicked = new WorldPoint(3213, 3210, 0);

        Assert.False(snapper.TrySnap(clicked, 2, out _));
        Assert.True(snapper.TrySnap(clicked, 3, out _));

        // The default radius is 10.
        Assert.True(snapper.TrySnap(new WorldPoint(3220, 3210, 0), out _));
        Assert.False(snapper.TrySnap(new WorldPoint(3221, 3210, 0), out _));
    }

    [Fact]
    public void SnappingStaysOnTheClickedPlane()
    {
        var snapper = CreateSnapper();

        Assert.False(snapper.TrySnap(new WorldPoint(3210, 3210, 1), 10, out _));
    }

    [Fact]
    public void TilesWithoutANodeIdAreNeverChosen()
    {
        // (3263, 3210) can be left to the east, which makes (3264, 3210) "walkable" by the flag rules,
        // but region 51_50 has no data and therefore no node ids.
        var map = new SyntheticCollision().AddRegion(50, 50)
            .Set(3263, 3210, 0, SyntheticCollision.FlagEast)
            .Build();
        var snapper = new WalkableSnapper(map, TileIndex.FromCollisionMap(map));

        Assert.True(map.IsWalkable(3264, 3210, 0));
        Assert.True(snapper.TrySnap(new WorldPoint(3264, 3210, 0), 10, out var result));
        Assert.Equal(new WorldPoint(3263, 3210, 0), result);
    }
}
