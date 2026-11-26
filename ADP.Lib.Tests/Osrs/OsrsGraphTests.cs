using ADP.Lib.AdpGraph;
using ADP.Lib.AdpPathfinding;
using ADP.Lib.Tests.Pathfinding;
using ADP.Osrs.Collision;
using ADP.Osrs.Graph;
using ADP.Osrs.Search;
using ADP.Osrs.Transports;

namespace ADP.Lib.Tests.Osrs;

/// <summary>The OSRS graph on small hand-made maps (no downloaded data needed).</summary>
public class OsrsGraphTests
{
    private const string Header = "# Origin\tDestination\tmenuOption menuTarget objectID\tSkills\tDuration\tDisplay info";

    /// <summary>
    /// Regions 50_50 (two planes) and 51_50. Plane 0 has an open 5×5 room at (3210..3214, 3210..3214) and an open
    /// strip that crosses the region border: (3262..3265, 3220). Plane 1 has an open 2×2 room at (3210..3211, 3210..3211).
    /// </summary>
    private static CollisionMap CreateMap()
    {
        return new SyntheticCollision()
            .AddRegion(50, 50, planes: 2)
            .AddRegion(51, 50)
            .Open(3210, 3210, 3214, 3214)
            .Open(3262, 3220, 3263, 3220)
            .Set(3263, 3220, 0, SyntheticCollision.FlagEast)
            .Open(3264, 3220, 3265, 3220)
            .Open(3210, 3210, 3211, 3211, plane: 1)
            .Build();
    }

    private static IReadOnlyList<TransportFile> CreateTransports()
    {
        string tsv(params string[] lines) => string.Join("\n", lines) + "\n";

        return new[]
        {
            TransportLoader.Parse("fairy_rings", tsv(
                "# Origin\tDestination\tmenuOption menuTarget objectID\tDuration\tDisplay info",
                "3214 3214 0\t\tConfigure Fairy ring 1\t5\t",
                "\t3265 3220 0\t\t5\tA I Q",
                "\t9000 9000 0\t\t5\tNOWHERE")),
            TransportLoader.Parse("teleportation_spells", tsv(
                "# Destination\tDuration\tDisplay info",
                "3212 3212 0\t4\tRoom Teleport",
                "3211 3211 1\t9\tUpstairs Teleport",
                "9000 9000 0\t4\tNowhere Teleport")),
            TransportLoader.Parse("transports", tsv(
                Header,
                "3210 3210 0\t3210 3210 1\tClimb-up Staircase 100\t\t2\t",
                "3210 3210 1\t3210 3210 0\tClimb-down Staircase 101\t\t2\t",
                "3210 3210 0\t3211 3210 0\tOpen Door 102\t\t3\t",
                "3214 3210 0\t3262 3220 0\tSqueeze-through Gap 103\t50 Agility\t6\t",
                "3210 3210 0\t9000 9000 0\tEnter Portal 104\t\t1\t")),
        };
    }

    private static OsrsGraph CreateGraph(TransportMode mode)
    {
        var map = CreateMap();
        return new OsrsGraph(map, TileIndex.FromCollisionMap(map), CreateTransports(), mode);
    }

    private static int Node(OsrsGraph graph, int x, int y, int plane = 0)
    {
        Assert.True(graph.TryGetNode(new WorldPoint(x, y, plane), out int node));
        return node;
    }

    private static List<Edge> EdgesOf(OsrsGraph graph, int node)
    {
        var buffer = new List<Edge> { new Edge(-123, -123) };
        graph.GetEdges(node, buffer);
        return buffer;
    }

    private static List<WorldPoint> Neighbours(OsrsGraph graph, int x, int y, int plane = 0)
    {
        return EdgesOf(graph, Node(graph, x, y, plane)).Select(edge => graph.GetPoint(edge.To)).ToList();
    }

    [Fact]
    public void WalkingEdgesComeInCompassOrderAndCostOne()
    {
        var graph = CreateGraph(TransportMode.WalkOnly);

        var edges = EdgesOf(graph, Node(graph, 3212, 3212));

        Assert.All(edges, edge => Assert.Equal(1, edge.Cost));
        Assert.Equal(
            new[]
            {
                new WorldPoint(3212, 3213, 0), // N
                new WorldPoint(3213, 3213, 0), // NE
                new WorldPoint(3213, 3212, 0), // E
                new WorldPoint(3213, 3211, 0), // SE
                new WorldPoint(3212, 3211, 0), // S
                new WorldPoint(3211, 3211, 0), // SW
                new WorldPoint(3211, 3212, 0), // W
                new WorldPoint(3211, 3213, 0), // NW
            },
            edges.Select(edge => graph.GetPoint(edge.To)));
    }

    [Fact]
    public void CornerOfTheRoomHasThreeNeighboursAndBlockedTilesHaveNone()
    {
        var graph = CreateGraph(TransportMode.WalkOnly);

        Assert.Equal(
            new[] { new WorldPoint(3210, 3211, 0), new WorldPoint(3211, 3211, 0), new WorldPoint(3211, 3210, 0) },
            Neighbours(graph, 3210, 3210));

        Assert.Empty(Neighbours(graph, 3209, 3209));
        Assert.False(graph.IsWalkable(Node(graph, 3209, 3209)));
        Assert.True(graph.IsWalkable(Node(graph, 3210, 3210)));
    }

    [Fact]
    public void WalkingCrossesRegionBordersAndStopsWhereThereIsNoData()
    {
        var graph = CreateGraph(TransportMode.WalkOnly);

        // (3263, 3220) is the last column of region 50_50; (3264, 3220) is the first of 51_50.
        Assert.Equal(
            new[] { new WorldPoint(3264, 3220, 0), new WorldPoint(3262, 3220, 0) },
            Neighbours(graph, 3263, 3220));
        Assert.Equal(
            new[] { new WorldPoint(3265, 3220, 0), new WorldPoint(3263, 3220, 0) },
            Neighbours(graph, 3264, 3220));

        // Blocks are different, so the node ids are far apart.
        Assert.NotEqual(Node(graph, 3263, 3220) + 1, Node(graph, 3264, 3220));
    }

    [Fact]
    public void AMoveIntoARegionWithoutDataIsNotAnEdge()
    {
        // The flag says "east is open" on the last column of the only region.
        var map = new SyntheticCollision().AddRegion(50, 50).Set(3263, 3220, 0, SyntheticCollision.FlagEast).Build();
        var graph = new OsrsGraph(map, TileIndex.FromCollisionMap(map), Array.Empty<TransportFile>(), TransportMode.WalkOnly);

        Assert.True(graph.IsWalkable(Node(graph, 3263, 3220)));
        Assert.Empty(EdgesOf(graph, Node(graph, 3263, 3220)));
    }

    [Fact]
    public void WalkingIsSymmetric()
    {
        var graph = CreateGraph(TransportMode.WalkOnly);
        var forward = new List<Edge>();
        var backward = new List<Edge>();

        for (int node = 0; node < graph.NodeCount; node++)
        {
            graph.GetEdges(node, forward);
            foreach (var edge in forward)
            {
                graph.GetEdges(edge.To, backward);
                Assert.Contains(new Edge(node, 1), backward);
            }
        }
    }

    [Fact]
    public void WalkOnlyHasNoTransportsAndNoHub()
    {
        var graph = CreateGraph(TransportMode.WalkOnly);

        Assert.Equal(3 * 4096, graph.TileNodeCount);
        Assert.Equal(graph.TileNodeCount, graph.NodeCount);
        Assert.Equal(-1, graph.HubNode);
        Assert.False(graph.IsHub(graph.TileNodeCount));
        Assert.Equal(0, graph.TransportEdgeCount);
        Assert.Equal(0, graph.SkippedTransportCount);
        Assert.Throws<ArgumentOutOfRangeException>(() => graph.GetEdges(graph.TileNodeCount, new List<Edge>()));
        Assert.Throws<ArgumentOutOfRangeException>(() => graph.GetEdges(-1, new List<Edge>()));
    }

    [Fact]
    public void DoorsAndStairsAddsRequirementFreeRowsOfTransportsTsvAfterTheWalkingEdges()
    {
        var graph = CreateGraph(TransportMode.DoorsAndStairs);
        int origin = Node(graph, 3210, 3210);

        var edges = EdgesOf(graph, origin);

        // Three walking edges, then the transports in file order. The portal to (9000, 9000) has no node id.
        Assert.Equal(
            new[]
            {
                new Edge(Node(graph, 3210, 3211), 1),
                new Edge(Node(graph, 3211, 3211), 1),
                new Edge(Node(graph, 3211, 3210), 1),
                new Edge(Node(graph, 3210, 3210, 1), 2),
                new Edge(Node(graph, 3211, 3210), 3),
            },
            edges);

        Assert.Equal(3, graph.TransportEdgeCount);
        Assert.Equal(1, graph.SkippedTransportCount);
        Assert.Equal(new TransportFileStats("transports", 3, 1), graph.TransportStats.Single(stats => stats.File == "transports"));
        Assert.Equal(new TransportFileStats("fairy_rings", 0, 0), graph.TransportStats.Single(stats => stats.File == "fairy_rings"));

        // The agility shortcut has a requirement, so it is not part of this mode.
        Assert.DoesNotContain(EdgesOf(graph, Node(graph, 3214, 3210)), edge => edge.Cost == 6);
        Assert.Equal(-1, graph.HubNode);
    }

    [Fact]
    public void AllTransportsIgnoresRequirementsAndAddsPermutations()
    {
        var graph = CreateGraph(TransportMode.AllTransports);

        Assert.Contains(new Edge(Node(graph, 3262, 3220), 6), EdgesOf(graph, Node(graph, 3214, 3210)));
        Assert.Contains(new Edge(Node(graph, 3265, 3220), 5), EdgesOf(graph, Node(graph, 3214, 3214)));

        // fairy ring: 1 edge + 1 skipped (9000, 9000); transports.tsv: 4 edges + 1 skipped.
        Assert.Equal(5, graph.TransportEdgeCount);
        Assert.Equal(2, graph.SkippedTransportCount);
        Assert.Equal(graph.TileNodeCount, graph.NodeCount);
        Assert.Equal(0, graph.TeleportEdgeCount);
    }

    [Fact]
    public void TeleportModeAddsAHubThatEveryWalkableTileReachesForFree()
    {
        var graph = CreateGraph(TransportMode.AllTransportsAndTeleports);
        int hub = graph.HubNode;

        Assert.Equal(graph.TileNodeCount, hub);
        Assert.Equal(graph.TileNodeCount + 1, graph.NodeCount);
        Assert.True(graph.IsHub(hub));
        Assert.False(graph.IsHub(0));

        // Hub → every anywhere-teleport destination that has a node id, with the row's cost.
        Assert.Equal(
            new[] { new Edge(Node(graph, 3212, 3212), 4), new Edge(Node(graph, 3211, 3211, 1), 9) },
            EdgesOf(graph, hub));
        Assert.Equal(2, graph.TeleportEdgeCount);
        Assert.Equal(3, graph.SkippedTransportCount);

        // Walkable tile: the hub edge comes last and costs 0.
        var walkable = EdgesOf(graph, Node(graph, 3212, 3212));
        Assert.Equal(new Edge(hub, 0), walkable[^1]);
        Assert.Equal(9, walkable.Count);

        // Order: walking, transports, hub.
        var corner = EdgesOf(graph, Node(graph, 3210, 3210));
        Assert.Equal(new[] { 1, 1, 1, 2, 3, 0 }, corner.Select(edge => edge.Cost));

        // Blocked tiles do not get a hub edge.
        Assert.Empty(EdgesOf(graph, Node(graph, 3209, 3209)));

        // The hub is not a tile.
        Assert.False(graph.TryGetPoint(hub, out _));
        Assert.Throws<ArgumentException>(() => graph.GetPoint(hub));
    }

    [Fact]
    public void DescribeEdgeNamesTransportsAndReturnsNullForWalking()
    {
        var graph = CreateGraph(TransportMode.AllTransportsAndTeleports);
        int hub = graph.HubNode;

        Assert.Null(graph.DescribeEdge(Node(graph, 3212, 3212), Node(graph, 3213, 3213)));
        Assert.Equal("Climb-up Staircase", graph.DescribeEdge(Node(graph, 3210, 3210), Node(graph, 3210, 3210, 1)));
        Assert.Equal("Climb-down Staircase", graph.DescribeEdge(Node(graph, 3210, 3210, 1), Node(graph, 3210, 3210)));
        Assert.Equal("Squeeze-through Gap", graph.DescribeEdge(Node(graph, 3214, 3210), Node(graph, 3262, 3220)));
        Assert.Equal("Configure Fairy ring -> A I Q", graph.DescribeEdge(Node(graph, 3214, 3214), Node(graph, 3265, 3220)));

        // A door between two tiles that can also simply be walked: walking is never more expensive, so it wins.
        Assert.Null(graph.DescribeEdge(Node(graph, 3210, 3210), Node(graph, 3211, 3210)));

        Assert.Equal("Room Teleport", graph.DescribeEdge(hub, Node(graph, 3212, 3212)));
        Assert.Equal("Upstairs Teleport", graph.DescribeEdge(hub, Node(graph, 3211, 3211, 1)));
        Assert.Null(graph.DescribeEdge(hub, Node(graph, 3210, 3210)));
        Assert.Null(graph.DescribeEdge(Node(graph, 3212, 3212), hub));
        Assert.Null(graph.DescribeEdge(Node(graph, 3210, 3210), Node(graph, 3214, 3214)));
    }

    [Fact]
    public void WithModeSharesTileNodeIds()
    {
        var walkOnly = CreateGraph(TransportMode.WalkOnly);
        var teleports = walkOnly.WithMode(TransportMode.AllTransportsAndTeleports);

        Assert.Same(walkOnly, walkOnly.WithMode(TransportMode.WalkOnly));
        Assert.Equal(TransportMode.AllTransportsAndTeleports, teleports.Mode);
        Assert.Equal(walkOnly.TileNodeCount, teleports.TileNodeCount);
        Assert.Equal(Node(walkOnly, 3212, 3212), Node(teleports, 3212, 3212));
        Assert.Equal(8, EdgesOf(walkOnly, Node(walkOnly, 3212, 3212)).Count);
        Assert.Equal(9, EdgesOf(teleports, Node(teleports, 3212, 3212)).Count);
    }

    [Fact]
    public void WorldCachesOneGraphPerMode()
    {
        var world = new OsrsWorld(CreateMap(), CreateTransports());

        var first = world.GetGraph(TransportMode.DoorsAndStairs);

        Assert.Same(first, world.GetGraph(TransportMode.DoorsAndStairs));
        Assert.NotSame(first, world.GetGraph(TransportMode.WalkOnly));
        Assert.Equal(TransportMode.AllTransportsAndTeleports, world.GetGraph(TransportMode.AllTransportsAndTeleports).Mode);
        Assert.Equal(3, world.DescribeTransportFiles().Count());
        Assert.Contains(world.DescribeTransportFiles(), line => line.StartsWith("transports: 5 fixed (4 without requirements)") && line.Contains("1 skipped"));
    }

    [Fact]
    public void StraightLinePreviewWalksABresenhamLineAndReportsEveryTile()
    {
        var graph = CreateGraph(TransportMode.WalkOnly);
        var preview = new StraightLinePreview(graph);
        var listener = new RecordingTestListener();
        int start = Node(graph, 3210, 3210);
        int goal = Node(graph, 3214, 3212);

        var result = preview.FindPath(graph, start, goal, listener);

        Assert.True(result.Found);
        Assert.Equal(4, result.Cost);
        Assert.Equal(5, result.Nodes.Count);
        Assert.Equal(start, result.Nodes[0]);
        Assert.Equal(goal, result.Nodes[^1]);

        // Every step moves at most one tile in each direction.
        for (int i = 1; i < result.Nodes.Count; i++)
        {
            var a = graph.GetPoint(result.Nodes[i - 1]);
            var b = graph.GetPoint(result.Nodes[i]);
            Assert.True(Math.Abs(a.X - b.X) <= 1 && Math.Abs(a.Y - b.Y) <= 1 && a != b);
        }

        // One settled event per tile, with the step number as distance; nothing is "discovered".
        Assert.Empty(listener.Discovered);
        Assert.Equal(result.Nodes.Select((node, step) => (node, step)), listener.Settled);
    }

    [Fact]
    public void StraightLinePreviewIgnoresWallsButNeedsNodeIdsAndOnePlane()
    {
        var graph = CreateGraph(TransportMode.AllTransportsAndTeleports);
        var preview = new StraightLinePreview(graph);

        // Straight through blocked tiles between the room and the strip.
        var throughWalls = preview.FindPath(graph, Node(graph, 3214, 3214), Node(graph, 3262, 3220), NullSearchListener.Instance);
        Assert.True(throughWalls.Found);
        Assert.Equal(48, throughWalls.Cost);

        // Start == goal.
        var same = preview.FindPath(graph, Node(graph, 3212, 3212), Node(graph, 3212, 3212), NullSearchListener.Instance);
        Assert.True(same.Found);
        Assert.Equal(0, same.Cost);
        Assert.Single(same.Nodes);

        // Different planes and the hub are not on a line.
        Assert.False(preview.FindPath(graph, Node(graph, 3210, 3210), Node(graph, 3210, 3210, 1), NullSearchListener.Instance).Found);
        Assert.False(preview.FindPath(graph, Node(graph, 3210, 3210), graph.HubNode, NullSearchListener.Instance).Found);
        Assert.False(preview.FindPath(graph, graph.HubNode, Node(graph, 3210, 3210), NullSearchListener.Instance).Found);
    }

    [Fact]
    public void StraightLinePreviewFailsWhenTheLineCrossesTilesWithoutNodeIds()
    {
        // Regions 50_50 and 52_50, with nothing in between.
        var map = new SyntheticCollision().AddRegion(50, 50).AddRegion(52, 50).Build();
        var graph = new OsrsGraph(map, TileIndex.FromCollisionMap(map), Array.Empty<TransportFile>(), TransportMode.WalkOnly);
        var preview = new StraightLinePreview(graph);

        var result = preview.FindPath(graph, Node(graph, 3250, 3210), Node(graph, 3330, 3210), NullSearchListener.Instance);

        Assert.False(result.Found);
        Assert.Empty(result.Nodes);
    }
}
