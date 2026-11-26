using System.IO.Compression;

namespace ADP.Osrs.Collision;

/// <summary>The eight walking directions as bits, in the order the walking rules are evaluated.</summary>
public static class Moves
{
    public const int North = 1 << 0;
    public const int NorthEast = 1 << 1;
    public const int East = 1 << 2;
    public const int SouthEast = 1 << 3;
    public const int South = 1 << 4;
    public const int SouthWest = 1 << 5;
    public const int West = 1 << 6;
    public const int NorthWest = 1 << 7;

    public const int Count = 8;

    /// <summary>X step per direction index (bit number).</summary>
    public static ReadOnlySpan<sbyte> Dx => new sbyte[] { 0, 1, 1, 1, 0, -1, -1, -1 };

    /// <summary>Y step per direction index (bit number).</summary>
    public static ReadOnlySpan<sbyte> Dy => new sbyte[] { 1, 1, 0, -1, -1, -1, 0, 1 };
}

/// <summary>
/// The collision data of the whole game world, decoded from Skretzo's collision-map.zip.
///
/// Per tile there are four flags:
/// 0 = movement north from this tile is open, 1 = movement east from this tile is open,
/// 2 = a wall/door edge sits on the north edge, 3 = a wall/door edge sits on the east edge (2 and 3: rendering only).
/// South and west are derived from the neighbours: S(x,y) = N(x,y-1) and W(x,y) = E(x-1,y).
/// Immutable after loading, so it is safe to read from several threads.
/// </summary>
public sealed class CollisionMap
{
    public const int RegionSize = 64;
    public const int TilesPerRegionPlane = RegionSize * RegionSize;
    public const int MaxPlanes = 4;
    public const int BytesPerPlane = 2048;

    private const int FlagNorth = 1 << 0;
    private const int FlagEast = 1 << 1;
    private const int FlagWallNorth = 1 << 2;
    private const int FlagWallEast = 1 << 3;

    private readonly int _minRegionX;
    private readonly int _minRegionY;
    private readonly int _width;
    private readonly int _height;

    /// <summary>((regionY - minY) * width + (regionX - minX)) * 4 + plane → block number, or -1.</summary>
    private readonly int[] _blockLookup;

    /// <summary>block * 4096 + localY * 64 + localX → the four flags of that tile in the low bits.</summary>
    private readonly byte[] _flags;

    private readonly RegionPlane[] _regionPlanes;
    private readonly Dictionary<(int RegionX, int RegionY), int> _planeCounts;

    private CollisionMap(List<(int RegionX, int RegionY, byte[] Bytes)> regions)
    {
        regions.Sort((a, b) => a.RegionX != b.RegionX ? a.RegionX.CompareTo(b.RegionX) : a.RegionY.CompareTo(b.RegionY));

        this._planeCounts = new Dictionary<(int, int), int>(regions.Count);
        var regionPlanes = new List<RegionPlane>();

        foreach (var (regionX, regionY, bytes) in regions)
        {
            int planes = PlaneCountFor(bytes.Length);
            if (!this._planeCounts.TryAdd((regionX, regionY), planes))
            {
                throw new InvalidDataException($"Region {regionX}_{regionY} appears more than once.");
            }

            for (int plane = 0; plane < planes; plane++)
            {
                regionPlanes.Add(new RegionPlane(regionX, regionY, plane));
            }
        }

        this._regionPlanes = regionPlanes.ToArray();
        this.RegionCount = regions.Count;

        if (regions.Count > 0)
        {
            this.MinRegionX = regions.Min(region => region.RegionX);
            this.MaxRegionX = regions.Max(region => region.RegionX);
            this.MinRegionY = regions.Min(region => region.RegionY);
            this.MaxRegionY = regions.Max(region => region.RegionY);
            this._width = this.MaxRegionX - this.MinRegionX + 1;
            this._height = this.MaxRegionY - this.MinRegionY + 1;
        }

        this._minRegionX = this.MinRegionX;
        this._minRegionY = this.MinRegionY;
        this._blockLookup = new int[this._width * this._height * MaxPlanes];
        Array.Fill(this._blockLookup, -1);
        this._flags = new byte[(long)this._regionPlanes.Length * TilesPerRegionPlane];

        // Blocks are numbered in (regionX, regionY, plane) order, which is the order of regionPlanes.
        int block = 0;
        foreach (var (regionX, regionY, bytes) in regions)
        {
            int planes = this._planeCounts[(regionX, regionY)];
            for (int plane = 0; plane < planes; plane++)
            {
                int lookup = ((regionY - this._minRegionY) * this._width + (regionX - this._minRegionX)) * MaxPlanes + plane;
                this._blockLookup[lookup] = block;
                DecodePlane(bytes, plane, this._flags.AsSpan(block * TilesPerRegionPlane, TilesPerRegionPlane));
                block++;
            }
        }
    }

    /// <summary>Number of regions in the zip (a region counts even when it has no planes).</summary>
    public int RegionCount { get; }

    /// <summary>Total number of (region, plane) blocks.</summary>
    public int RegionPlaneCount => this._regionPlanes.Length;

    public int MinRegionX { get; }

    public int MaxRegionX { get; }

    public int MinRegionY { get; }

    public int MaxRegionY { get; }

    /// <summary>Every (region, plane) that has data, sorted by regionX, then regionY, then plane.</summary>
    public IReadOnlyList<RegionPlane> RegionPlanes => this._regionPlanes;

    /// <summary>Plane count of a region entry: <c>min(4, ceil(bytes / 2048))</c>.</summary>
    public static int PlaneCountFor(int byteCount) =>
        Math.Min(MaxPlanes, (byteCount + BytesPerPlane - 1) / BytesPerPlane);

    public static CollisionMap Load(string zipPath)
    {
        using var stream = File.OpenRead(zipPath);
        return Load(stream);
    }

    /// <summary>Reads a zip with one entry per region, named <c>"{regionX}_{regionY}"</c>.</summary>
    public static CollisionMap Load(Stream zipStream)
    {
        var regions = new List<(int, int, byte[])>();

        using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Read, leaveOpen: true))
        {
            foreach (var entry in archive.Entries)
            {
                var parts = entry.Name.Split('_');
                if (parts.Length != 2 || !int.TryParse(parts[0], out int regionX) || !int.TryParse(parts[1], out int regionY))
                {
                    continue;
                }

                using var entryStream = entry.Open();
                using var buffer = new MemoryStream(capacity: (int)Math.Max(0, Math.Min(entry.Length, MaxPlanes * BytesPerPlane)));
                entryStream.CopyTo(buffer);
                regions.Add((regionX, regionY, buffer.ToArray()));
            }
        }

        return new CollisionMap(regions);
    }

    /// <summary>Builds a map from raw region entries (the same bytes as the zip entries). Meant for tests.</summary>
    public static CollisionMap FromRegions(IEnumerable<(int RegionX, int RegionY, byte[] Bytes)> regions)
    {
        return new CollisionMap(regions.ToList());
    }

    public bool HasRegion(int regionX, int regionY) => this._planeCounts.ContainsKey((regionX, regionY));

    /// <summary>Number of planes with data in a region; 0 when the region is not in the zip.</summary>
    public int GetPlaneCount(int regionX, int regionY) =>
        this._planeCounts.TryGetValue((regionX, regionY), out int planes) ? planes : 0;

    /// <summary>Flag 0: movement north from this tile is open.</summary>
    public bool CanMoveNorth(int x, int y, int plane) => (this.GetFlags(x, y, plane) & FlagNorth) != 0;

    /// <summary>Flag 1: movement east from this tile is open.</summary>
    public bool CanMoveEast(int x, int y, int plane) => (this.GetFlags(x, y, plane) & FlagEast) != 0;

    /// <summary>S(x,y) = N(x,y-1).</summary>
    public bool CanMoveSouth(int x, int y, int plane) => (this.GetFlags(x, y - 1, plane) & FlagNorth) != 0;

    /// <summary>W(x,y) = E(x-1,y).</summary>
    public bool CanMoveWest(int x, int y, int plane) => (this.GetFlags(x - 1, y, plane) & FlagEast) != 0;

    /// <summary>Flag 2: a wall or door edge sits on this tile's north edge (rendering only).</summary>
    public bool HasWallNorth(int x, int y, int plane) => (this.GetFlags(x, y, plane) & FlagWallNorth) != 0;

    /// <summary>Flag 3: a wall or door edge sits on this tile's east edge (rendering only).</summary>
    public bool HasWallEast(int x, int y, int plane) => (this.GetFlags(x, y, plane) & FlagWallEast) != 0;

    /// <summary>A tile is walkable when it can be left in at least one of the four straight directions.</summary>
    public bool IsWalkable(int x, int y, int plane)
    {
        return (this.GetFlags(x, y, plane) & (FlagNorth | FlagEast)) != 0
            || (this.GetFlags(x, y - 1, plane) & FlagNorth) != 0
            || (this.GetFlags(x - 1, y, plane) & FlagEast) != 0;
    }

    public bool IsWalkable(WorldPoint point) => this.IsWalkable(point.X, point.Y, point.Plane);

    /// <summary>
    /// The walking rules: which of the eight neighbours can be stepped to from this tile, as <see cref="Moves"/> bits.
    /// A diagonal needs both straight moves from this tile and both straight moves that complete the square.
    /// 0 means the tile is blocked.
    /// </summary>
    public int GetMoves(int x, int y, int plane)
    {
        int here = this.GetFlags(x, y, plane);
        int southTile = this.GetFlags(x, y - 1, plane);
        int westTile = this.GetFlags(x - 1, y, plane);

        bool north = (here & FlagNorth) != 0;
        bool east = (here & FlagEast) != 0;
        bool south = (southTile & FlagNorth) != 0;
        bool west = (westTile & FlagEast) != 0;

        int moves = 0;

        if (north)
        {
            moves |= Moves.North;

            // NE: N(x,y) && E(x,y+1) && E(x,y) && N(x+1,y)
            if (east
                && (this.GetFlags(x, y + 1, plane) & FlagEast) != 0
                && (this.GetFlags(x + 1, y, plane) & FlagNorth) != 0)
            {
                moves |= Moves.NorthEast;
            }

            // NW: N(x,y) && W(x,y+1) && W(x,y) && N(x-1,y)
            if (west
                && (this.GetFlags(x - 1, y + 1, plane) & FlagEast) != 0
                && (westTile & FlagNorth) != 0)
            {
                moves |= Moves.NorthWest;
            }
        }

        if (east)
        {
            moves |= Moves.East;
        }

        if (south)
        {
            moves |= Moves.South;

            // SE: S(x,y) && E(x,y-1) && E(x,y) && S(x+1,y)
            if (east
                && (southTile & FlagEast) != 0
                && (this.GetFlags(x + 1, y - 1, plane) & FlagNorth) != 0)
            {
                moves |= Moves.SouthEast;
            }

            // SW: S(x,y) && W(x,y-1) && W(x,y) && S(x-1,y)
            if (west)
            {
                int southWestTile = this.GetFlags(x - 1, y - 1, plane);
                if ((southWestTile & FlagEast) != 0 && (southWestTile & FlagNorth) != 0)
                {
                    moves |= Moves.SouthWest;
                }
            }
        }

        if (west)
        {
            moves |= Moves.West;
        }

        return moves;
    }

    /// <summary>The four raw flags of a tile (bit 0..3). 0 for tiles outside the data.</summary>
    public int GetFlags(int x, int y, int plane)
    {
        int regionX = (x >> 6) - this._minRegionX;
        int regionY = (y >> 6) - this._minRegionY;

        if ((uint)regionX >= (uint)this._width || (uint)regionY >= (uint)this._height || (uint)plane >= MaxPlanes)
        {
            return 0;
        }

        int block = this._blockLookup[(regionY * this._width + regionX) * MaxPlanes + plane];
        if (block < 0)
        {
            return 0;
        }

        return this._flags[(block << 12) | ((y & 63) << 6) | (x & 63)];
    }

    /// <summary>
    /// Unpacks one plane of a Java BitSet.toByteArray(): bit index = ((plane * 64 + y) * 64 + x) * 4 + flag,
    /// bit i = (bytes[i >> 3] >> (i & 7)) & 1. Each tile has 4 bits, so two tiles share a byte.
    /// </summary>
    private static void DecodePlane(byte[] bytes, int plane, Span<byte> destination)
    {
        int firstTile = plane * TilesPerRegionPlane;

        for (int tile = 0; tile < TilesPerRegionPlane; tile++)
        {
            int ordinal = firstTile + tile;
            int byteIndex = ordinal >> 1;
            if (byteIndex >= bytes.Length)
            {
                break; // Bytes beyond the array are 0, and the destination is already zeroed.
            }

            destination[tile] = (byte)((bytes[byteIndex] >> ((ordinal & 1) * 4)) & 0xF);
        }
    }
}
