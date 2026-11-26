using ADP.Lib.AdpPathfinding;
using ADP.Lib.Tests.Pathfinding;
using ADP.Osrs.Collision;
using ADP.Osrs.Transports;

namespace ADP.Lib.Tests.Osrs;

/// <summary>
/// Real routes on the pinned OSRS data. The expected costs come from an independent reference computation with the
/// same walking and transport rules. They fail with NotImplementedException until Dijkstra is written.
///
/// If one fails afterwards, either the graph or the algorithm is wrong; the other tests in this folder check the graph.
/// </summary>
[Collection(OsrsDataCollection.Name)]
[Trait("Category", "Dijkstra")]
[Trait("Category", "Integration")]
public class OsrsRouteTests
{
    private const int NotFound = -1;

    private readonly OsrsDataFixture _fixture;

    public OsrsRouteTests(OsrsDataFixture fixture)
    {
        this._fixture = fixture;
    }

    [Theory]
    [InlineData(3222, 3218, 0, 3080, 3250, 0, TransportMode.WalkOnly, 158)]         // Lumbridge spawn → Draynor
    [InlineData(3222, 3218, 0, 3212, 3428, 0, TransportMode.WalkOnly, 237)]         // → Varrock square
    [InlineData(3222, 3218, 0, 2992, 3376, 0, TransportMode.WalkOnly, 314)]         // → Falador park
    [InlineData(3222, 3218, 0, 3208, 3220, 2, TransportMode.WalkOnly, NotFound)]    // → Lumbridge bank: no stairs when only walking
    [InlineData(3222, 3218, 0, 3208, 3220, 2, TransportMode.DoorsAndStairs, 38)]    // → Lumbridge bank, top floor
    [InlineData(3222, 3218, 0, 3212, 3428, 0, TransportMode.DoorsAndStairs, 237)]   // → Varrock square
    public void RouteHasTheExpectedCost(
        int fromX, int fromY, int fromPlane,
        int toX, int toY, int toPlane,
        TransportMode mode,
        int expectedCost)
    {
        var graph = this._fixture.World.GetGraph(mode);
        Assert.True(graph.TryGetNode(new WorldPoint(fromX, fromY, fromPlane), out int start));
        Assert.True(graph.TryGetNode(new WorldPoint(toX, toY, toPlane), out int goal));

        var result = new DijkstraPathFinder().FindPath(graph, start, goal, NullSearchListener.Instance);

        if (expectedCost == NotFound)
        {
            Assert.False(result.Found);
            Assert.Empty(result.Nodes);
            return;
        }

        Assert.True(result.Found);
        Assert.Equal(expectedCost, result.Cost);
        PathAssert.Valid(graph, result, start, goal);
    }
}
