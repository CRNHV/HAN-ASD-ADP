namespace ADP.Osrs.Collision;

/// <summary>
/// Maps game tiles to dense node ids and back, so search algorithms can use plain arrays indexed by node.
///
/// Every (region, plane) with collision data is a block of 4,096 ids. Blocks are numbered in
/// (regionX, regionY, plane) order: node = block * 4096 + localY * 64 + localX.
/// Blocked tiles have ids too; they simply have no edges.
/// </summary>
public sealed class TileIndex
{
    public const int TilesPerBlock = 4096;

    private readonly RegionPlane[] _blocks;
    private readonly int[] _lookup;
    private readonly int _minRegionX;
    private readonly int _minRegionY;
    private readonly int _width;
    private readonly int _height;

    public TileIndex(IEnumerable<RegionPlane> regionPlanes)
    {
        this._blocks = regionPlanes
            .Distinct()
            .OrderBy(block => block.RegionX)
            .ThenBy(block => block.RegionY)
            .ThenBy(block => block.Plane)
            .ToArray();

        foreach (var block in this._blocks)
        {
            if (block.Plane < 0 || block.Plane >= CollisionMap.MaxPlanes)
            {
                throw new ArgumentOutOfRangeException(nameof(regionPlanes), block, "Planes must be between 0 and 3.");
            }
        }

        if (this._blocks.Length > int.MaxValue / TilesPerBlock)
        {
            throw new ArgumentException("Too many region-planes for 32-bit node ids.", nameof(regionPlanes));
        }

        if (this._blocks.Length > 0)
        {
            this._minRegionX = this._blocks.Min(block => block.RegionX);
            this._minRegionY = this._blocks.Min(block => block.RegionY);
            this._width = this._blocks.Max(block => block.RegionX) - this._minRegionX + 1;
            this._height = this._blocks.Max(block => block.RegionY) - this._minRegionY + 1;
        }

        this._lookup = new int[this._width * this._height * CollisionMap.MaxPlanes];
        Array.Fill(this._lookup, -1);

        for (int i = 0; i < this._blocks.Length; i++)
        {
            var block = this._blocks[i];
            this._lookup[this.LookupIndex(block.RegionX - this._minRegionX, block.RegionY - this._minRegionY, block.Plane)] = i;
        }
    }

    public static TileIndex FromCollisionMap(CollisionMap collision) => new(collision.RegionPlanes);

    public int BlockCount => this._blocks.Length;

    /// <summary>Number of tile node ids: blocks × 4,096.</summary>
    public int TileNodeCount => this._blocks.Length * TilesPerBlock;

    /// <summary>The block number of a (region, plane), or -1 when it has no data.</summary>
    public int GetBlock(int regionX, int regionY, int plane)
    {
        int x = regionX - this._minRegionX;
        int y = regionY - this._minRegionY;

        if ((uint)x >= (uint)this._width || (uint)y >= (uint)this._height || (uint)plane >= CollisionMap.MaxPlanes)
        {
            return -1;
        }

        return this._lookup[this.LookupIndex(x, y, plane)];
    }

    public RegionPlane GetRegionPlane(int block) => this._blocks[block];

    public bool TryGetNode(WorldPoint point, out int node) => this.TryGetNode(point.X, point.Y, point.Plane, out node);

    public bool TryGetNode(int x, int y, int plane, out int node)
    {
        int block = this.GetBlock(x >> 6, y >> 6, plane);
        if (block < 0)
        {
            node = -1;
            return false;
        }

        node = (block << 12) | ((y & 63) << 6) | (x & 63);
        return true;
    }

    public WorldPoint GetPoint(int node)
    {
        if ((uint)node >= (uint)this.TileNodeCount)
        {
            throw new ArgumentOutOfRangeException(nameof(node), node, $"Tile node ids are 0..{this.TileNodeCount - 1}.");
        }

        var block = this._blocks[node >> 12];
        int local = node & 4095;
        return new WorldPoint((block.RegionX << 6) | (local & 63), (block.RegionY << 6) | (local >> 6), block.Plane);
    }

    private int LookupIndex(int x, int y, int plane) => (y * this._width + x) * CollisionMap.MaxPlanes + plane;
}
