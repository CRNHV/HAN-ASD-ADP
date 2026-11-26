using System.IO.Compression;
using ADP.Osrs.Collision;

namespace ADP.Lib.Tests.Osrs;

/// <summary>Builds small collision maps in memory, in the same byte format as the real collision-map.zip.</summary>
internal sealed class SyntheticCollision
{
    public const int FlagNorth = 0;
    public const int FlagEast = 1;
    public const int FlagWallNorth = 2;
    public const int FlagWallEast = 3;

    private readonly Dictionary<(int RegionX, int RegionY), byte[]> _regions = new();

    /// <summary>Adds an empty region with room for <paramref name="planes"/> planes.</summary>
    public SyntheticCollision AddRegion(int regionX, int regionY, int planes = 1)
    {
        this._regions[(regionX, regionY)] = new byte[planes * CollisionMap.BytesPerPlane];
        return this;
    }

    /// <summary>Sets one flag bit: bit index = ((plane * 64 + localY) * 64 + localX) * 4 + flag.</summary>
    public SyntheticCollision Set(int x, int y, int plane, int flag)
    {
        var bytes = this._regions[(x >> 6, y >> 6)];
        int bit = ((plane * 64 + (y & 63)) * 64 + (x & 63)) * 4 + flag;
        bytes[bit >> 3] |= (byte)(1 << (bit & 7));
        return this;
    }

    /// <summary>Makes a rectangle of tiles freely walkable in all eight directions (bounds inclusive).</summary>
    public SyntheticCollision Open(int minX, int minY, int maxX, int maxY, int plane = 0)
    {
        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                if (y < maxY)
                {
                    this.Set(x, y, plane, FlagNorth);
                }

                if (x < maxX)
                {
                    this.Set(x, y, plane, FlagEast);
                }
            }
        }

        return this;
    }

    public CollisionMap Build()
    {
        return CollisionMap.FromRegions(this._regions.Select(region => (region.Key.RegionX, region.Key.RegionY, region.Value)));
    }

    /// <summary>A zip with one entry per region, named "{regionX}_{regionY}".</summary>
    public MemoryStream BuildZip()
    {
        return Zip(this._regions.Select(region => ($"{region.Key.RegionX}_{region.Key.RegionY}", region.Value)).ToArray());
    }

    public static MemoryStream Zip(params (string Name, byte[] Bytes)[] entries)
    {
        var stream = new MemoryStream();

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, bytes) in entries)
            {
                using var entryStream = archive.CreateEntry(name).Open();
                entryStream.Write(bytes);
            }
        }

        stream.Position = 0;
        return stream;
    }
}
