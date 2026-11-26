using ADP.Osrs.Data;
using ADP.Osrs.Graph;

namespace ADP.Lib.Tests.Osrs;

/// <summary>
/// Downloads the pinned OSRS data into <c>&lt;repo root&gt;/data</c> when it is missing and loads it once for
/// every test in the collection.
/// </summary>
public sealed class OsrsDataFixture : IAsyncLifetime
{
    public string DataDir { get; } = OsrsDataSource.FindDefaultDataDir();

    public OsrsWorld World { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await OsrsDataDownloader.EnsureAsync(this.DataDir);
        this.World = OsrsWorld.Load(this.DataDir);
    }

    public Task DisposeAsync() => Task.CompletedTask;
}

[CollectionDefinition(Name)]
public sealed class OsrsDataCollection : ICollectionFixture<OsrsDataFixture>
{
    public const string Name = "OSRS data";
}
