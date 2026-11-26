using ADP.Osrs.Collision;
using ADP.Osrs.Data;
using ADP.Osrs.Transports;

namespace ADP.Osrs.Graph;

/// <summary>
/// Everything loaded from the data folder, plus one cached <see cref="OsrsGraph"/> per <see cref="TransportMode"/>.
/// </summary>
public sealed class OsrsWorld
{
    private readonly OsrsGraph?[] _graphs = new OsrsGraph?[Enum.GetValues<TransportMode>().Length];
    private readonly object _graphLock = new();

    public OsrsWorld(CollisionMap collision, IReadOnlyList<TransportFile> transports)
    {
        this.Collision = collision;
        this.Index = TileIndex.FromCollisionMap(collision);
        this.Transports = transports;
        this.Snapper = new WalkableSnapper(this.Collision, this.Index);
    }

    public CollisionMap Collision { get; }

    public TileIndex Index { get; }

    public IReadOnlyList<TransportFile> Transports { get; }

    public WalkableSnapper Snapper { get; }

    /// <summary>Decodes the collision map and parses the transports. Call <see cref="OsrsDataDownloader.EnsureAsync"/> first.</summary>
    public static OsrsWorld Load(string dataDir)
    {
        var collision = CollisionMap.Load(OsrsDataSource.CollisionMapPath(dataDir));
        var transports = TransportLoader.LoadAll(OsrsDataSource.TransportsDir(dataDir));
        return new OsrsWorld(collision, transports);
    }

    /// <summary>The graph for a mode. Built on first use and then cached; safe to call from any thread.</summary>
    public OsrsGraph GetGraph(TransportMode mode)
    {
        lock (this._graphLock)
        {
            var graph = this._graphs[(int)mode];
            if (graph != null)
            {
                return graph;
            }

            // Reuse the walking table of a graph that already exists.
            var existing = this._graphs.FirstOrDefault(candidate => candidate != null);
            graph = existing != null
                ? existing.WithMode(mode)
                : new OsrsGraph(this.Collision, this.Index, this.Transports, mode);

            this._graphs[(int)mode] = graph;
            return graph;
        }
    }

    /// <summary>One line per transport file: what was parsed and how much cannot be used because an endpoint has no node id.</summary>
    public IEnumerable<string> DescribeTransportFiles()
    {
        foreach (var file in this.Transports)
        {
            int skipped = 0;

            foreach (var transport in file.Fixed.Concat(file.Permutations))
            {
                if (!this.Index.TryGetNode(transport.Origin!.Value, out _) || !this.Index.TryGetNode(transport.Destination, out _))
                {
                    skipped++;
                }
            }

            foreach (var teleport in file.AnywhereTeleports)
            {
                if (!this.Index.TryGetNode(teleport.Destination, out _))
                {
                    skipped++;
                }
            }

            int withoutRequirements = file.Fixed.Count(transport => !transport.HasRequirements);

            yield return $"{file.Name}: {file.Fixed.Count} fixed ({withoutRequirements} without requirements), "
                + $"{file.Permutations.Count} permutation, {file.AnywhereTeleports.Count} anywhere-teleport; "
                + $"{skipped} skipped (no node id)";
        }
    }
}
