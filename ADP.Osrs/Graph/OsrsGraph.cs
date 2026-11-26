using ADP.Lib.AdpGraph;
using ADP.Osrs.Collision;
using ADP.Osrs.Transports;

namespace ADP.Osrs.Graph;

/// <summary>How many transports of one file ended up in a graph, and how many were skipped because an endpoint has no node id.</summary>
public sealed record TransportFileStats(string File, int Edges, int Skipped);

/// <summary>
/// The OSRS world as a weighted graph: one node per tile, walking edges of cost 1 (one game tick at walking speed)
/// and, depending on the <see cref="TransportMode"/>, transport edges and a teleport hub.
/// Immutable after construction, so it is safe to read from a background thread.
/// </summary>
public sealed class OsrsGraph : IWeightedGraph
{
    private readonly CollisionMap _collision;
    private readonly TileIndex _index;
    private readonly IReadOnlyList<TransportFile> _transportFiles;

    /// <summary>The walking rules evaluated once per tile: node → <see cref="Moves"/> bits. Shared between modes.</summary>
    private readonly byte[] _moves;

    private readonly int _tileNodeCount;
    private readonly int _hub;

    private readonly Dictionary<int, Edge[]> _transportEdges = new();
    private readonly Dictionary<int, string[]> _transportLabels = new();

    /// <summary>One bit per tile node: does it have transport edges? Lets most nodes skip the dictionary lookup.</summary>
    private readonly ulong[] _hasTransports;

    private readonly Edge[] _hubEdges = Array.Empty<Edge>();
    private readonly string[] _hubLabels = Array.Empty<string>();

    public OsrsGraph(CollisionMap collision, TileIndex index, IReadOnlyList<TransportFile> transports, TransportMode mode)
        : this(collision, index, transports, mode, BuildMoves(collision, index))
    {
    }

    private OsrsGraph(
        CollisionMap collision,
        TileIndex index,
        IReadOnlyList<TransportFile> transports,
        TransportMode mode,
        byte[] moves)
    {
        this._collision = collision;
        this._index = index;
        this._transportFiles = transports;
        this._moves = moves;
        this._tileNodeCount = index.TileNodeCount;
        this._hasTransports = new ulong[(this._tileNodeCount + 63) / 64];
        this.Mode = mode;

        var skippedPerFile = new Dictionary<string, int>();
        var edgesPerFile = new Dictionary<string, int>();
        foreach (var file in transports)
        {
            skippedPerFile[file.Name] = 0;
            edgesPerFile[file.Name] = 0;
        }

        // Transport edges, grouped per origin node, in file order.
        var edges = new Dictionary<int, List<Edge>>();
        var labels = new Dictionary<int, List<string>>();

        foreach (var transport in TransportLoader.EdgesFor(transports, mode))
        {
            if (!index.TryGetNode(transport.Origin!.Value, out int from) || !index.TryGetNode(transport.Destination, out int to))
            {
                skippedPerFile[transport.File]++;
                continue;
            }

            if (!edges.TryGetValue(from, out var list))
            {
                list = new List<Edge>(2);
                edges[from] = list;
                labels[from] = new List<string>(2);
            }

            list.Add(new Edge(to, transport.Cost));
            labels[from].Add(transport.Label);
            edgesPerFile[transport.File]++;
        }

        foreach (var (node, list) in edges)
        {
            this._transportEdges[node] = list.ToArray();
            this._transportLabels[node] = labels[node].ToArray();
            this._hasTransports[node >> 6] |= 1UL << (node & 63);
            this.TransportEdgeCount += list.Count;
        }

        // The hub: every walkable tile → hub for free, hub → every anywhere-teleport destination.
        if (mode == TransportMode.AllTransportsAndTeleports)
        {
            this._hub = this._tileNodeCount;

            var hubEdges = new List<Edge>();
            var hubLabels = new List<string>();

            foreach (var file in transports)
            {
                foreach (var teleport in file.AnywhereTeleports)
                {
                    if (!index.TryGetNode(teleport.Destination, out int to))
                    {
                        skippedPerFile[file.Name]++;
                        continue;
                    }

                    hubEdges.Add(new Edge(to, teleport.Cost));
                    hubLabels.Add(teleport.Label);
                    edgesPerFile[file.Name]++;
                }
            }

            this._hubEdges = hubEdges.ToArray();
            this._hubLabels = hubLabels.ToArray();
        }
        else
        {
            this._hub = -1;
        }

        this.TransportStats = transports
            .Select(file => new TransportFileStats(file.Name, edgesPerFile[file.Name], skippedPerFile[file.Name]))
            .ToArray();
        this.SkippedTransportCount = skippedPerFile.Values.Sum();
    }

    public TransportMode Mode { get; }

    /// <summary>Tile nodes, plus one hub node in <see cref="TransportMode.AllTransportsAndTeleports"/>.</summary>
    public int NodeCount => this._hub >= 0 ? this._tileNodeCount + 1 : this._tileNodeCount;

    /// <summary>Node ids below this are tiles.</summary>
    public int TileNodeCount => this._tileNodeCount;

    /// <summary>The teleport hub's node id, or -1 when this mode has no hub.</summary>
    public int HubNode => this._hub;

    /// <summary>Number of transport edges between tiles (hub edges not included).</summary>
    public int TransportEdgeCount { get; }

    /// <summary>Number of teleport edges leaving the hub.</summary>
    public int TeleportEdgeCount => this._hubEdges.Length;

    /// <summary>Transports of this mode that were left out because an endpoint has no node id.</summary>
    public int SkippedTransportCount { get; }

    public IReadOnlyList<TransportFileStats> TransportStats { get; }

    /// <summary>The same world with another transport mode. Shares the walking table, so this is cheap.</summary>
    public OsrsGraph WithMode(TransportMode mode)
    {
        return mode == this.Mode
            ? this
            : new OsrsGraph(this._collision, this._index, this._transportFiles, mode, this._moves);
    }

    public bool IsHub(int node) => node == this._hub && this._hub >= 0;

    /// <summary>True for tile nodes that can be walked on.</summary>
    public bool IsWalkable(int node) => (uint)node < (uint)this._tileNodeCount && this._moves[node] != 0;

    public bool TryGetNode(WorldPoint point, out int node) => this._index.TryGetNode(point, out node);

    /// <summary>The tile of a node. The hub is not a tile: check <see cref="IsHub"/> first or use <see cref="TryGetPoint"/>.</summary>
    public WorldPoint GetPoint(int node)
    {
        if (this.IsHub(node))
        {
            throw new ArgumentException("The teleport hub is not a tile.", nameof(node));
        }

        return this._index.GetPoint(node);
    }

    public bool TryGetPoint(int node, out WorldPoint point)
    {
        if ((uint)node >= (uint)this._tileNodeCount)
        {
            point = default;
            return false;
        }

        point = this._index.GetPoint(node);
        return true;
    }

    /// <summary>
    /// Clears the buffer and appends: walking edges (N, NE, E, SE, S, SW, W, NW), then this node's transports in
    /// file order, then the edge to the hub. For the hub itself: its teleports.
    /// </summary>
    public void GetEdges(int node, List<Edge> buffer)
    {
        buffer.Clear();

        if ((uint)node >= (uint)this._tileNodeCount)
        {
            if (this.IsHub(node))
            {
                buffer.AddRange(this._hubEdges);
                return;
            }

            throw new ArgumentOutOfRangeException(nameof(node), node, $"Node ids are 0..{this.NodeCount - 1}.");
        }

        int moves = this._moves[node];
        if (moves != 0)
        {
            int localX = node & 63;
            int localY = (node >> 6) & 63;

            if (localX > 0 && localX < 63 && localY > 0 && localY < 63)
            {
                // All eight neighbours are in the same block: node = block * 4096 + y * 64 + x.
                if ((moves & Moves.North) != 0) buffer.Add(new Edge(node + 64, 1));
                if ((moves & Moves.NorthEast) != 0) buffer.Add(new Edge(node + 65, 1));
                if ((moves & Moves.East) != 0) buffer.Add(new Edge(node + 1, 1));
                if ((moves & Moves.SouthEast) != 0) buffer.Add(new Edge(node - 63, 1));
                if ((moves & Moves.South) != 0) buffer.Add(new Edge(node - 64, 1));
                if ((moves & Moves.SouthWest) != 0) buffer.Add(new Edge(node - 65, 1));
                if ((moves & Moves.West) != 0) buffer.Add(new Edge(node - 1, 1));
                if ((moves & Moves.NorthWest) != 0) buffer.Add(new Edge(node + 63, 1));
            }
            else
            {
                this.AddRegionBorderEdges(node, moves, buffer);
            }
        }

        if ((this._hasTransports[node >> 6] & (1UL << (node & 63))) != 0)
        {
            buffer.AddRange(this._transportEdges[node]);
        }

        if (this._hub >= 0 && moves != 0)
        {
            buffer.Add(new Edge(this._hub, 0));
        }
    }

    /// <summary>
    /// The label of the transport that <paramref name="from"/> → <paramref name="to"/> uses, or null when it is a
    /// walking step (or no edge at all). When both exist, walking wins: it is never more expensive.
    /// </summary>
    public string? DescribeEdge(int from, int to)
    {
        if (this.IsHub(from))
        {
            return CheapestLabel(this._hubEdges, this._hubLabels, to);
        }

        if ((uint)from >= (uint)this._tileNodeCount || (uint)to >= (uint)this._tileNodeCount)
        {
            return null;
        }

        if (this.HasWalkingEdge(from, to))
        {
            return null;
        }

        return this._transportEdges.TryGetValue(from, out var edges)
            ? CheapestLabel(edges, this._transportLabels[from], to)
            : null;
    }

    private static string? CheapestLabel(Edge[] edges, string[] labels, int to)
    {
        int best = -1;
        for (int i = 0; i < edges.Length; i++)
        {
            if (edges[i].To == to && (best < 0 || edges[i].Cost < edges[best].Cost))
            {
                best = i;
            }
        }

        return best < 0 ? null : labels[best];
    }

    private bool HasWalkingEdge(int from, int to)
    {
        var a = this._index.GetPoint(from);
        var b = this._index.GetPoint(to);
        int dx = b.X - a.X;
        int dy = b.Y - a.Y;

        if (a.Plane != b.Plane || Math.Abs(dx) > 1 || Math.Abs(dy) > 1 || (dx == 0 && dy == 0))
        {
            return false;
        }

        for (int direction = 0; direction < Moves.Count; direction++)
        {
            if (Moves.Dx[direction] == dx && Moves.Dy[direction] == dy)
            {
                return (this._moves[from] & (1 << direction)) != 0;
            }
        }

        return false;
    }

    /// <summary>Tiles on the edge of a region: the neighbour can be in another block, or in no block at all.</summary>
    private void AddRegionBorderEdges(int node, int moves, List<Edge> buffer)
    {
        var point = this._index.GetPoint(node);

        for (int direction = 0; direction < Moves.Count; direction++)
        {
            if ((moves & (1 << direction)) == 0)
            {
                continue;
            }

            if (this._index.TryGetNode(point.X + Moves.Dx[direction], point.Y + Moves.Dy[direction], point.Plane, out int to))
            {
                buffer.Add(new Edge(to, 1));
            }
        }
    }

    private static byte[] BuildMoves(CollisionMap collision, TileIndex index)
    {
        var moves = new byte[index.TileNodeCount];

        Parallel.For(0, index.BlockCount, block =>
        {
            var regionPlane = index.GetRegionPlane(block);
            int baseX = regionPlane.RegionX << 6;
            int baseY = regionPlane.RegionY << 6;
            int offset = block << 12;

            for (int localY = 0; localY < 64; localY++)
            {
                for (int localX = 0; localX < 64; localX++)
                {
                    moves[offset + (localY << 6) + localX] =
                        (byte)collision.GetMoves(baseX + localX, baseY + localY, regionPlane.Plane);
                }
            }
        });

        return moves;
    }
}
