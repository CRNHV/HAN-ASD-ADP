using ADP.Lib.AdpGraph;
using ADP.Osrs.Collision;
using ADP.Osrs.Data;
using ADP.Osrs.Graph;
using ADP.Osrs.Transports;

namespace ADP.Lib.Tests.Osrs;

/// <summary>Facts about the pinned collision map and transports. These tests need the downloaded data.</summary>
[Collection(OsrsDataCollection.Name)]
[Trait("Category", "Integration")]
public class OsrsDataIntegrationTests
{
    private readonly OsrsDataFixture _fixture;

    public OsrsDataIntegrationTests(OsrsDataFixture fixture)
    {
        this._fixture = fixture;
    }

    private CollisionMap Collision => this._fixture.World.Collision;

    private List<WorldPoint> Neighbours(OsrsGraph graph, WorldPoint point)
    {
        Assert.True(graph.TryGetNode(point, out int node));

        var edges = new List<Edge>();
        graph.GetEdges(node, edges);

        Assert.All(edges, edge => Assert.Equal(1, edge.Cost));
        return edges.Select(edge => graph.GetPoint(edge.To)).ToList();
    }

    [Fact]
    public void CollisionMapZipMatchesThePinnedHashAndSize()
    {
        string path = OsrsDataSource.CollisionMapPath(this._fixture.DataDir);

        Assert.Equal(OsrsDataSource.CollisionMapSha256, OsrsDataDownloader.ComputeSha256(path));
        Assert.Equal("a19e2612376e17a55e7f8f6429c449bf21b69d281781f327ae508bcf6bdd5d4c", OsrsDataSource.CollisionMapSha256);
        Assert.Equal(1_632_719, new FileInfo(path).Length);
    }

    [Fact]
    public void EveryDataFileIsPresentIncludingTheLicence()
    {
        Assert.True(File.Exists(OsrsDataSource.LicensePath(this._fixture.DataDir)));
        Assert.Equal(26, OsrsDataSource.TransportFiles.Count);
        Assert.All(
            OsrsDataSource.TransportFiles,
            name => Assert.True(File.Exists(OsrsDataSource.TransportPath(this._fixture.DataDir, name)), name));
        Assert.DoesNotContain("seasonal_transports", OsrsDataSource.TransportFiles);
        Assert.DoesNotContain("teleport_restrictions", OsrsDataSource.TransportFiles);
    }

    [Fact]
    public void CollisionMapHasTheExpectedRegionsAndPlanes()
    {
        Assert.Equal(2_797, this.Collision.RegionCount);
        Assert.Equal(15, this.Collision.MinRegionX);
        Assert.Equal(65, this.Collision.MaxRegionX);
        Assert.Equal(19, this.Collision.MinRegionY);
        Assert.Equal(196, this.Collision.MaxRegionY);
        Assert.Equal(5_272, this.Collision.RegionPlaneCount);
    }

    [Fact]
    public void TileIndexHas21Point6MillionNodes()
    {
        var index = this._fixture.World.Index;

        Assert.Equal(5_272, index.BlockCount);
        Assert.Equal(21_594_112, index.TileNodeCount);

        var lumbridge = new WorldPoint(3222, 3218, 0);
        Assert.True(index.TryGetNode(lumbridge, out int node));
        Assert.Equal(lumbridge, index.GetPoint(node));

        // Blocks are sorted by regionX first, so node 0 is in the westernmost column of regions, on plane 0.
        var first = index.GetPoint(0);
        Assert.Equal(15, first.RegionX);
        Assert.Equal(0, first.Plane);
        Assert.True(index.TryGetNode(first, out int firstNode));
        Assert.Equal(0, firstNode);

        var last = index.GetPoint(index.TileNodeCount - 1);
        Assert.Equal(65, last.RegionX);
        Assert.True(index.TryGetNode(last, out int lastNode));
        Assert.Equal(index.TileNodeCount - 1, lastNode);
    }

    [Fact]
    public void LumbridgeSpawnHasSevenWalkingNeighbours()
    {
        var graph = this._fixture.World.GetGraph(TransportMode.WalkOnly);
        var spawn = new WorldPoint(3222, 3218, 0);

        Assert.True(this.Collision.IsWalkable(spawn));
        Assert.Equal(
            new[]
            {
                new WorldPoint(3222, 3219, 0),
                new WorldPoint(3223, 3219, 0),
                new WorldPoint(3223, 3218, 0),
                new WorldPoint(3222, 3217, 0),
                new WorldPoint(3221, 3217, 0),
                new WorldPoint(3221, 3218, 0),
                new WorldPoint(3221, 3219, 0),
            },
            this.Neighbours(graph, spawn));
    }

    [Fact]
    public void LumbridgeCastleWallBlocksTheMoveNorth()
    {
        var graph = this._fixture.World.GetGraph(TransportMode.WalkOnly);

        Assert.True(this.Collision.HasWallNorth(3207, 3208, 0));
        Assert.False(this.Collision.CanMoveNorth(3207, 3208, 0));
        Assert.True(this.Collision.IsWalkable(3207, 3208, 0));
        Assert.True(this.Collision.IsWalkable(3207, 3209, 0));
        Assert.Equal(
            new[]
            {
                new WorldPoint(3208, 3208, 0),
                new WorldPoint(3208, 3207, 0),
                new WorldPoint(3207, 3207, 0),
            },
            this.Neighbours(graph, new WorldPoint(3207, 3208, 0)));
    }

    [Fact]
    public void WalkingIsSymmetricAroundLumbridge()
    {
        var graph = this._fixture.World.GetGraph(TransportMode.WalkOnly);
        var forward = new List<Edge>();
        var backward = new List<Edge>();

        // Region 50_50 plus a one-tile border, so edges that cross into the neighbouring regions are covered too.
        for (int y = 3199; y <= 3264; y++)
        {
            for (int x = 3199; x <= 3264; x++)
            {
                Assert.True(graph.TryGetNode(new WorldPoint(x, y, 0), out int node));

                graph.GetEdges(node, forward);
                foreach (var edge in forward)
                {
                    graph.GetEdges(edge.To, backward);
                    Assert.Contains(new Edge(node, 1), backward);
                }
            }
        }
    }

    [Fact]
    public void GraphMovesMatchTheCollisionMapRules()
    {
        var graph = this._fixture.World.GetGraph(TransportMode.WalkOnly);
        var edges = new List<Edge>();

        for (int y = 3190; y <= 3270; y++)
        {
            for (int x = 3190; x <= 3270; x++)
            {
                Assert.True(graph.TryGetNode(new WorldPoint(x, y, 0), out int node));
                graph.GetEdges(node, edges);

                var expected = new List<WorldPoint>();
                int moves = this.Collision.GetMoves(x, y, 0);
                for (int direction = 0; direction < Moves.Count; direction++)
                {
                    if ((moves & (1 << direction)) != 0)
                    {
                        expected.Add(new WorldPoint(x + Moves.Dx[direction], y + Moves.Dy[direction], 0));
                    }
                }

                Assert.Equal(expected, edges.Select(edge => graph.GetPoint(edge.To)));
                Assert.Equal(moves != 0, this.Collision.IsWalkable(x, y, 0));
            }
        }
    }

    [Fact]
    public void WalkOnlyGraphHasNoTransports()
    {
        var graph = this._fixture.World.GetGraph(TransportMode.WalkOnly);

        Assert.Equal(21_594_112, graph.NodeCount);
        Assert.Equal(0, graph.TransportEdgeCount);
        Assert.Equal(-1, graph.HubNode);
    }

    [Fact]
    public void DoorsAndStairsLoads5509TransportEdgesWithNoneSkipped()
    {
        var graph = this._fixture.World.GetGraph(TransportMode.DoorsAndStairs);

        Assert.Equal(5_509, graph.TransportEdgeCount);
        Assert.Equal(0, graph.SkippedTransportCount);
        Assert.Equal(21_594_112, graph.NodeCount);
    }

    [Fact]
    public void AllTransportsAddsMoreEdgesThanDoorsAndStairs()
    {
        var graph = this._fixture.World.GetGraph(TransportMode.AllTransports);

        Assert.True(graph.TransportEdgeCount > 5_509);
        Assert.Equal(graph.TileNodeCount, graph.NodeCount);
        Assert.Equal(26, graph.TransportStats.Count);
    }

    [Fact]
    public void TeleportModeHasAHubWithOutgoingEdges()
    {
        var graph = this._fixture.World.GetGraph(TransportMode.AllTransportsAndTeleports);
        var edges = new List<Edge>();

        Assert.Equal(graph.TileNodeCount + 1, graph.NodeCount);
        Assert.Equal(21_594_113, graph.NodeCount);
        Assert.True(graph.IsHub(graph.TileNodeCount));

        graph.GetEdges(graph.HubNode, edges);
        Assert.NotEmpty(edges);
        Assert.All(edges, edge => Assert.True(edge.Cost >= 1 && edge.To < graph.TileNodeCount));
        Assert.NotNull(graph.DescribeEdge(graph.HubNode, edges[0].To));

        // Lumbridge spawn: its walking edges, then the free edge into the hub.
        Assert.True(graph.TryGetNode(new WorldPoint(3222, 3218, 0), out int spawn));
        graph.GetEdges(spawn, edges);
        Assert.Equal(new Edge(graph.HubNode, 0), edges[^1]);
    }

    [Fact]
    public void EveryTransportFileParsesIntoSomething()
    {
        var files = this._fixture.World.Transports;

        Assert.Equal(OsrsDataSource.TransportFiles, files.Select(file => file.Name));
        Assert.All(files, file => Assert.True(
            file.Fixed.Count + file.Permutations.Count + file.AnywhereTeleports.Count > 0,
            $"{file.Name} did not yield any transport."));

        // The files the brief names as anywhere teleports have no origin-only rows.
        foreach (var name in new[] { "teleportation_items", "teleportation_minigames", "teleportation_spells", "quetzal_whistle" })
        {
            var file = files.Single(candidate => candidate.Name == name);
            Assert.NotEmpty(file.AnywhereTeleports);
            Assert.Empty(file.Permutations);
        }

        Assert.NotEmpty(files.Single(file => file.Name == "fairy_rings").Permutations);
        Assert.Equal(5_509, files.Single(file => file.Name == "transports").Fixed.Count(transport => !transport.HasRequirements));
    }
}
