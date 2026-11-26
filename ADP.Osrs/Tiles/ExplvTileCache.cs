using ADP.Osrs.Data;

namespace ADP.Osrs.Tiles;

public enum ExplvTileStatus
{
    /// <summary>The PNG is on disk (and, for <see cref="ExplvTileCache.GetAsync"/>, in memory).</summary>
    Loaded,

    /// <summary>There is no tile at this position (HTTP 404). Common over the ocean.</summary>
    Missing,

    /// <summary>Offline mode and the tile has not been downloaded before.</summary>
    NotCached,
}

public readonly record struct ExplvTileResult(ExplvTileStatus Status, byte[]? Png);

/// <summary>
/// Disk cache for Explv's map tiles: <c>data/tiles/1937ccf/{plane}/{z}/{x}/{y}.png</c>.
/// A 404 is remembered with an empty <c>{y}.missing</c> file so it is never requested again.
/// All work is asynchronous; call it from a background task, never from the render thread.
/// </summary>
public sealed class ExplvTileCache : IDisposable
{
    public const int MaxConcurrentDownloads = 6;

    private readonly string _tilesDir;
    private readonly HttpClient _http;
    private readonly bool _offline;
    private readonly SemaphoreSlim _downloadSlots = new(MaxConcurrentDownloads, MaxConcurrentDownloads);

    private long _downloaded;

    public ExplvTileCache(string tilesDir, bool offline = false, HttpClient? http = null)
    {
        this._tilesDir = tilesDir;
        this._offline = offline;
        this._http = http ?? OsrsDataDownloader.Http;
    }

    /// <summary>Number of tiles downloaded from the network by this instance.</summary>
    public long DownloadedCount => Interlocked.Read(ref this._downloaded);

    public string GetTilePath(ExplvTileKey key) =>
        Path.Combine(this._tilesDir, key.Plane.ToString(), key.Zoom.ToString(), key.X.ToString(), key.Y + ".png");

    public string GetMissingMarkerPath(ExplvTileKey key) =>
        Path.Combine(this._tilesDir, key.Plane.ToString(), key.Zoom.ToString(), key.X.ToString(), key.Y + ".missing");

    /// <summary>Returns the PNG bytes of a tile, downloading and caching it when needed.</summary>
    public async Task<ExplvTileResult> GetAsync(ExplvTileKey key, CancellationToken cancellationToken)
    {
        var status = await this.EnsureCachedAsync(key, cancellationToken).ConfigureAwait(false);
        if (status != ExplvTileStatus.Loaded)
        {
            return new ExplvTileResult(status, null);
        }

        var bytes = await File.ReadAllBytesAsync(this.GetTilePath(key), cancellationToken).ConfigureAwait(false);
        return new ExplvTileResult(ExplvTileStatus.Loaded, bytes);
    }

    /// <summary>Makes sure a tile is on disk (or known to be missing) without reading it.</summary>
    public async Task<ExplvTileStatus> EnsureCachedAsync(ExplvTileKey key, CancellationToken cancellationToken)
    {
        if (!ExplvTileMath.IsInRange(key))
        {
            return ExplvTileStatus.Missing;
        }

        string path = this.GetTilePath(key);
        if (File.Exists(path))
        {
            return ExplvTileStatus.Loaded;
        }

        string marker = this.GetMissingMarkerPath(key);
        if (File.Exists(marker))
        {
            return ExplvTileStatus.Missing;
        }

        if (this._offline)
        {
            return ExplvTileStatus.NotCached;
        }

        await this._downloadSlots.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            string url = OsrsDataSource.TileUrl(key.Plane, key.Zoom, key.X, key.Y);
            var bytes = await OsrsDataDownloader.GetBytesAsync(this._http, url, cancellationToken).ConfigureAwait(false);

            if (bytes == null)
            {
                await OsrsDataDownloader.WriteAtomicAsync(marker, Array.Empty<byte>(), cancellationToken).ConfigureAwait(false);
                return ExplvTileStatus.Missing;
            }

            await OsrsDataDownloader.WriteAtomicAsync(path, bytes, cancellationToken).ConfigureAwait(false);
            Interlocked.Increment(ref this._downloaded);
            return ExplvTileStatus.Loaded;
        }
        finally
        {
            this._downloadSlots.Release();
        }
    }

    /// <summary>
    /// Downloads every tile of a plane for a range of zoom levels. <paramref name="progress"/> receives
    /// (done, total, missing) after each tile.
    /// </summary>
    public async Task PrefetchAsync(
        int plane,
        int minZoom,
        int maxZoom,
        Action<long, long, long>? progress,
        CancellationToken cancellationToken)
    {
        minZoom = Math.Clamp(minZoom, ExplvTileMath.MinZoom, ExplvTileMath.MaxZoom);
        maxZoom = Math.Clamp(maxZoom, ExplvTileMath.MinZoom, ExplvTileMath.MaxZoom);

        long total = 0;
        for (int zoom = minZoom; zoom <= maxZoom; zoom++)
        {
            total += (long)ExplvTileMath.TileCountX(zoom) * ExplvTileMath.TileCountY(zoom);
        }

        long done = 0;
        long missing = 0;

        IEnumerable<ExplvTileKey> AllKeys()
        {
            for (int zoom = minZoom; zoom <= maxZoom; zoom++)
            {
                for (int x = 0; x < ExplvTileMath.TileCountX(zoom); x++)
                {
                    for (int y = 0; y < ExplvTileMath.TileCountY(zoom); y++)
                    {
                        yield return new ExplvTileKey(plane, zoom, x, y);
                    }
                }
            }
        }

        var options = new ParallelOptions
        {
            // A little more than the download limit, so cached tiles do not hold up the downloads.
            MaxDegreeOfParallelism = MaxConcurrentDownloads * 2,
            CancellationToken = cancellationToken,
        };

        await Parallel.ForEachAsync(AllKeys(), options, async (key, token) =>
        {
            var status = await this.EnsureCachedAsync(key, token).ConfigureAwait(false);
            if (status != ExplvTileStatus.Loaded)
            {
                Interlocked.Increment(ref missing);
            }

            progress?.Invoke(Interlocked.Increment(ref done), total, Interlocked.Read(ref missing));
        }).ConfigureAwait(false);
    }

    public void Dispose()
    {
        this._downloadSlots.Dispose();
    }
}
