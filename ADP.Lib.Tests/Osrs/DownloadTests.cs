using System.Net;
using ADP.Osrs.Data;
using ADP.Osrs.Tiles;

namespace ADP.Lib.Tests.Osrs;

/// <summary>The tile cache and the data downloader against a fake web server (no network, files in a temp folder).</summary>
public sealed class DownloadTests : IDisposable
{
    private static readonly byte[] FakePng = { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 };

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "adp-osrs-tests-" + Guid.NewGuid().ToString("N"));

    /// <summary>Answers every request with a function and remembers what was asked.</summary>
    private sealed class FakeServer : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, int, Task<HttpResponseMessage>> _respond;
        private readonly List<string> _requests = new();
        private int _active;

        public FakeServer(Func<HttpRequestMessage, int, Task<HttpResponseMessage>> respond)
        {
            this._respond = respond;
        }

        public FakeServer(Func<HttpRequestMessage, int, HttpResponseMessage> respond)
            : this((request, number) => Task.FromResult(respond(request, number)))
        {
        }

        public int MaxConcurrentRequests { get; private set; }

        public List<string> Requests
        {
            get
            {
                lock (this._requests)
                {
                    return this._requests.ToList();
                }
            }
        }

        public HttpClient CreateClient() => new(this);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            int number;
            lock (this._requests)
            {
                this._requests.Add(request.RequestUri!.ToString());
                number = this._requests.Count;
                this._active++;
                this.MaxConcurrentRequests = Math.Max(this.MaxConcurrentRequests, this._active);
            }

            try
            {
                return await this._respond(request, number);
            }
            finally
            {
                lock (this._requests)
                {
                    this._active--;
                }
            }
        }
    }

    private static HttpResponseMessage Ok(byte[] content) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };

    private static HttpResponseMessage Status(HttpStatusCode status) => new(status) { Content = new ByteArrayContent(Array.Empty<byte>()) };

    public void Dispose()
    {
        if (Directory.Exists(this._dir))
        {
            Directory.Delete(this._dir, recursive: true);
        }
    }

    [Fact]
    public async Task TileIsDownloadedFromThePinnedCommitAndCachedOnDisk()
    {
        var server = new FakeServer((_, _) => Ok(FakePng));
        using var cache = new ExplvTileCache(this._dir, offline: false, server.CreateClient());
        var key = new ExplvTileKey(0, 8, 35, 31);

        var first = await cache.GetAsync(key, CancellationToken.None);
        var second = await cache.GetAsync(key, CancellationToken.None);

        Assert.Equal(ExplvTileStatus.Loaded, first.Status);
        Assert.Equal(FakePng, first.Png);
        Assert.Equal(ExplvTileStatus.Loaded, second.Status);
        Assert.Equal(FakePng, second.Png);

        // Only the first call reached the server.
        Assert.Equal(
            new[] { "https://raw.githubusercontent.com/Explv/osrs_map_tiles/1937ccfa4007345ef62f7694e773509deac8a1d7/0/8/35/31.png" },
            server.Requests);
        Assert.Equal(1, cache.DownloadedCount);

        // data/tiles/.../{plane}/{z}/{x}/{y}.png, and no temporary file left behind.
        string path = Path.Combine(this._dir, "0", "8", "35", "31.png");
        Assert.Equal(path, cache.GetTilePath(key));
        Assert.Equal(FakePng, File.ReadAllBytes(path));
        Assert.Equal(new[] { path }, Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    [Fact]
    public async Task NotFoundWritesAnEmptyMarkerAndIsNeverRequestedAgain()
    {
        var server = new FakeServer((_, _) => Status(HttpStatusCode.NotFound));
        using var cache = new ExplvTileCache(this._dir, offline: false, server.CreateClient());
        var key = new ExplvTileKey(1, 9, 3, 4);

        var first = await cache.GetAsync(key, CancellationToken.None);
        var second = await cache.GetAsync(key, CancellationToken.None);
        var third = await cache.EnsureCachedAsync(key, CancellationToken.None);

        Assert.Equal(ExplvTileStatus.Missing, first.Status);
        Assert.Null(first.Png);
        Assert.Equal(ExplvTileStatus.Missing, second.Status);
        Assert.Equal(ExplvTileStatus.Missing, third);
        Assert.Single(server.Requests);

        string marker = Path.Combine(this._dir, "1", "9", "3", "4.missing");
        Assert.Equal(marker, cache.GetMissingMarkerPath(key));
        Assert.True(File.Exists(marker));
        Assert.Equal(0, new FileInfo(marker).Length);
        Assert.False(File.Exists(cache.GetTilePath(key)));
    }

    [Fact]
    public async Task TooManyRequestsAndServerErrorsAreRetried()
    {
        var server = new FakeServer((_, number) => number switch
        {
            1 => Status(HttpStatusCode.TooManyRequests),
            2 => Status(HttpStatusCode.ServiceUnavailable),
            _ => Ok(FakePng),
        });
        using var cache = new ExplvTileCache(this._dir, offline: false, server.CreateClient());

        var result = await cache.GetAsync(new ExplvTileKey(0, 5, 1, 1), CancellationToken.None);

        Assert.Equal(ExplvTileStatus.Loaded, result.Status);
        Assert.Equal(3, server.Requests.Count);
    }

    [Fact]
    public async Task OtherClientErrorsAreNotRetriedAndLeaveNothingOnDisk()
    {
        var server = new FakeServer((_, _) => Status(HttpStatusCode.Forbidden));
        using var cache = new ExplvTileCache(this._dir, offline: false, server.CreateClient());
        var key = new ExplvTileKey(0, 5, 1, 1);

        await Assert.ThrowsAsync<HttpRequestException>(() => cache.GetAsync(key, CancellationToken.None));

        Assert.Single(server.Requests);
        Assert.False(File.Exists(cache.GetTilePath(key)));
        Assert.False(File.Exists(cache.GetMissingMarkerPath(key)));
    }

    [Fact]
    public async Task OfflineModeUsesTheCacheAndNeverTheNetwork()
    {
        var key = new ExplvTileKey(0, 8, 35, 31);
        var online = new FakeServer((_, _) => Ok(FakePng));
        using (var cache = new ExplvTileCache(this._dir, offline: false, online.CreateClient()))
        {
            await cache.GetAsync(key, CancellationToken.None);
        }

        var server = new FakeServer((_, _) => Ok(FakePng));
        using var offline = new ExplvTileCache(this._dir, offline: true, server.CreateClient());

        var cached = await offline.GetAsync(key, CancellationToken.None);
        var unknown = await offline.GetAsync(new ExplvTileKey(0, 8, 36, 31), CancellationToken.None);

        Assert.Equal(ExplvTileStatus.Loaded, cached.Status);
        Assert.Equal(FakePng, cached.Png);
        Assert.Equal(ExplvTileStatus.NotCached, unknown.Status);
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task TilesOutsideTheMapAreMissingWithoutARequest()
    {
        var server = new FakeServer((_, _) => Ok(FakePng));
        using var cache = new ExplvTileCache(this._dir, offline: false, server.CreateClient());

        Assert.Equal(ExplvTileStatus.Missing, (await cache.GetAsync(new ExplvTileKey(0, 8, 51, 0), CancellationToken.None)).Status);
        Assert.Equal(ExplvTileStatus.Missing, (await cache.GetAsync(new ExplvTileKey(0, 8, -1, 0), CancellationToken.None)).Status);
        Assert.Equal(ExplvTileStatus.Missing, (await cache.GetAsync(new ExplvTileKey(4, 8, 0, 0), CancellationToken.None)).Status);
        Assert.Equal(ExplvTileStatus.Missing, (await cache.GetAsync(new ExplvTileKey(0, 12, 0, 0), CancellationToken.None)).Status);
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task AtMostSixTilesAreDownloadedAtTheSameTime()
    {
        var server = new FakeServer(async (_, _) =>
        {
            await Task.Delay(40);
            return Ok(FakePng);
        });
        using var cache = new ExplvTileCache(this._dir, offline: false, server.CreateClient());

        var downloads = Enumerable.Range(0, 30)
            .Select(i => cache.GetAsync(new ExplvTileKey(0, 8, i, 0), CancellationToken.None))
            .ToArray();
        var results = await Task.WhenAll(downloads);

        Assert.All(results, result => Assert.Equal(ExplvTileStatus.Loaded, result.Status));
        Assert.Equal(30, server.Requests.Count);
        Assert.InRange(server.MaxConcurrentRequests, 2, ExplvTileCache.MaxConcurrentDownloads);
    }

    [Fact]
    public async Task PrefetchVisitsEveryTileOfTheZoomRangeOnce()
    {
        var server = new FakeServer((request, _) =>
            request.RequestUri!.AbsolutePath.EndsWith("/0.png") ? Status(HttpStatusCode.NotFound) : Ok(FakePng));
        using var cache = new ExplvTileCache(this._dir, offline: false, server.CreateClient());
        long lastDone = 0;
        long lastTotal = 0;
        long lastMissing = 0;
        var gate = new object();

        await cache.PrefetchAsync(
            2,
            3,
            4,
            (done, total, missing) =>
            {
                lock (gate)
                {
                    if (done > lastDone)
                    {
                        (lastDone, lastTotal, lastMissing) = (done, total, missing);
                    }
                }
            },
            CancellationToken.None);

        // Zoom 3 is 2×6 tiles, zoom 4 is 4×12.
        Assert.Equal(60, lastTotal);
        Assert.Equal(60, lastDone);
        Assert.Equal(60, server.Requests.Count);
        Assert.Equal(60, server.Requests.Distinct().Count());
        Assert.All(server.Requests, url => Assert.Contains("/2/", url));

        // Row y = 0 of each column answered 404: 2 + 4 markers.
        Assert.Equal(6, lastMissing);
        Assert.Equal(6, Directory.GetFiles(this._dir, "*.missing", SearchOption.AllDirectories).Length);
        Assert.Equal(54, Directory.GetFiles(this._dir, "*.png", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public async Task OfflineDataCheckFailsWhenFilesAreMissing()
    {
        var server = new FakeServer((_, _) => Ok(FakePng));

        var exception = await Assert.ThrowsAsync<FileNotFoundException>(
            () => OsrsDataDownloader.EnsureAsync(this._dir, offline: true, http: server.CreateClient()));

        Assert.Contains("--offline", exception.Message);
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task CollisionMapWithTheWrongHashIsDeletedAndReported()
    {
        var server = new FakeServer((_, _) => Ok(new byte[] { 1, 2, 3 }));
        var log = new List<string>();

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => OsrsDataDownloader.EnsureAsync(this._dir, offline: false, log.Add, http: server.CreateClient()));

        Assert.Contains(OsrsDataSource.CollisionMapSha256, exception.Message);
        Assert.Equal(new[] { OsrsDataSource.CollisionMapUrl }, server.Requests);
        Assert.False(File.Exists(OsrsDataSource.CollisionMapPath(this._dir)));
        Assert.Empty(Directory.GetFiles(OsrsDataSource.OsrsDir(this._dir)));
        Assert.Contains(log, line => line.Contains("collision-map.zip"));
    }

    [Fact]
    public void DataFilesLiveUnderTheShortCommitFolders()
    {
        Assert.Equal(Path.Combine(this._dir, "osrs", "538fdf3", "collision-map.zip"), OsrsDataSource.CollisionMapPath(this._dir));
        Assert.Equal(Path.Combine(this._dir, "osrs", "538fdf3", "transports", "boats.tsv"), OsrsDataSource.TransportPath(this._dir, "boats"));
        Assert.Equal(Path.Combine(this._dir, "osrs", "538fdf3", "LICENSE"), OsrsDataSource.LicensePath(this._dir));
        Assert.Equal(Path.Combine(this._dir, "tiles", "1937ccf"), OsrsDataSource.TilesDir(this._dir));

        Assert.StartsWith("538fdf3", OsrsDataSource.ShortestPathCommit);
        Assert.StartsWith("1937ccf", OsrsDataSource.TilesCommit);
        Assert.Equal(
            "https://raw.githubusercontent.com/Skretzo/shortest-path/538fdf32d81ae085cde9dd268c82d25ad5736a40/src/main/resources/collision-map.zip",
            OsrsDataSource.CollisionMapUrl);
        Assert.Equal(
            "https://raw.githubusercontent.com/Skretzo/shortest-path/538fdf32d81ae085cde9dd268c82d25ad5736a40/src/main/resources/transports/fairy_rings.tsv",
            OsrsDataSource.TransportUrl("fairy_rings"));
        Assert.Equal(
            "https://raw.githubusercontent.com/Skretzo/shortest-path/538fdf32d81ae085cde9dd268c82d25ad5736a40/LICENSE",
            OsrsDataSource.LicenseUrl);
    }
}
