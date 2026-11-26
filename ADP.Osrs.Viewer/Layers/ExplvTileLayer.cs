using System.Collections.Concurrent;
using System.Numerics;
using ADP.Osrs.Tiles;
using Raylib_cs;

namespace ADP.Osrs.Viewer.Layers;

/// <summary>
/// The OSRS world map, drawn from Explv's pre-rendered tiles.
///
/// Reading, downloading and decoding PNGs happens on background tasks; this class only uploads finished images
/// (at most 16 per frame) and draws. Tiles nearest the screen centre are requested first, and because the wish
/// list is rebuilt every frame, requests for tiles that left the view are dropped before they start.
/// </summary>
internal sealed class ExplvTileLayer : IDisposable
{
    private const int MaxTextures = 768;
    private const int MaxUploadsPerFrame = 16;
    private const int MaxInFlight = 12;
    private const int MaxFallbackLevels = 5;
    private const double RetrySeconds = 10;

    private enum TileState
    {
        Loading,
        Ready,
        Missing,
        Failed,
    }

    private sealed class Entry
    {
        public TileState State;
        public Texture2D Texture;
        public long LastUsedFrame;
        public double RetryAt;
    }

    private readonly record struct Completed(ExplvTileKey Key, TileState State, Image Image);

    private readonly ExplvTileCache _cache;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Dictionary<ExplvTileKey, Entry> _entries = new();
    private readonly ConcurrentQueue<Completed> _completed = new();
    private readonly List<(ExplvTileKey Key, float Distance)> _wanted = new();
    private readonly List<KeyValuePair<ExplvTileKey, Entry>> _evictionCandidates = new();

    private long _frame;
    private int _inFlight;
    private int _readyCount;
    private bool _loggedFailure;

    public ExplvTileLayer(ExplvTileCache cache)
    {
        this._cache = cache;
    }

    public bool Enabled { get; set; } = true;

    /// <summary>Tiles that are wanted for the current view but not on screen yet (waiting, downloading or decoding).</summary>
    public int QueueLength => this._wanted.Count + this._inFlight;

    public void Draw(in ViewContext view)
    {
        this._frame++;
        this.UploadCompleted();
        this._wanted.Clear();

        if (!this.Enabled)
        {
            return;
        }

        int zoom = ExplvTileMath.ZoomFor(view.Zoom);
        var (minX, minY) = ExplvTileMath.TileContaining(zoom, view.MinGameX, view.MinGameY);
        var (maxX, maxY) = ExplvTileMath.TileContaining(zoom, view.MaxGameX, view.MaxGameY);
        minX = Math.Max(minX, 0);
        minY = Math.Max(minY, 0);
        maxX = Math.Min(maxX, ExplvTileMath.TileCountX(zoom) - 1);
        maxY = Math.Min(maxY, ExplvTileMath.TileCountY(zoom) - 1);

        float centreX = (view.Left + view.Right) / 2f;
        float centreY = (view.Top + view.Bottom) / 2f;
        double now = Raylib.GetTime();

        for (int tileY = minY; tileY <= maxY; tileY++)
        {
            for (int tileX = minX; tileX <= maxX; tileX++)
            {
                var key = new ExplvTileKey(view.Plane, zoom, tileX, tileY);
                var rect = ExplvTileMath.WorldRectOfTile(zoom, tileX, tileY);
                var destination = new Rectangle(rect.X, rect.Y, rect.Width, rect.Height);

                this._entries.TryGetValue(key, out var entry);

                if (entry is { State: TileState.Ready })
                {
                    entry.LastUsedFrame = this._frame;
                    Raylib.DrawTexturePro(
                        entry.Texture, new Rectangle(0, 0, ExplvTileMath.TilePixels, ExplvTileMath.TilePixels),
                        destination, Vector2.Zero, 0f, Color.White);
                    continue;
                }

                if (entry is { State: TileState.Missing })
                {
                    continue; // Nothing exists here; the collision layer shows through.
                }

                // Not on screen yet: show a blurrier ancestor meanwhile, and ask for the real tile.
                this.DrawFallback(key, destination);

                bool retry = entry is { State: TileState.Failed } && now >= entry.RetryAt;
                if (entry == null || retry)
                {
                    float dx = rect.X + rect.Width / 2f - centreX;
                    float dy = rect.Y + rect.Height / 2f - centreY;
                    this._wanted.Add((key, dx * dx + dy * dy));
                }
            }
        }

        this.StartLoads();
        this.EvictIfNeeded();
    }

    public void Dispose()
    {
        this._shutdown.Cancel();

        foreach (var entry in this._entries.Values)
        {
            if (entry.State == TileState.Ready)
            {
                Raylib.UnloadTexture(entry.Texture);
            }
        }

        this._entries.Clear();

        while (this._completed.TryDequeue(out var completed))
        {
            if (completed.State == TileState.Ready)
            {
                Raylib.UnloadImage(completed.Image);
            }
        }
    }

    /// <summary>Turns decoded images into textures. This is the only GPU work, so it is capped per frame.</summary>
    private void UploadCompleted()
    {
        for (int i = 0; i < MaxUploadsPerFrame && this._completed.TryDequeue(out var completed); i++)
        {
            this._inFlight--;

            if (!this._entries.TryGetValue(completed.Key, out var entry))
            {
                if (completed.State == TileState.Ready)
                {
                    Raylib.UnloadImage(completed.Image);
                }

                continue;
            }

            entry.State = completed.State;

            if (completed.State == TileState.Ready)
            {
                entry.Texture = Raylib.LoadTextureFromImage(completed.Image);
                Raylib.UnloadImage(completed.Image);
                Raylib.SetTextureFilter(entry.Texture, TextureFilter.Bilinear);
                Raylib.SetTextureWrap(entry.Texture, TextureWrap.Clamp);
                entry.LastUsedFrame = this._frame;
                this._readyCount++;
            }
            else if (completed.State == TileState.Failed)
            {
                entry.RetryAt = Raylib.GetTime() + RetrySeconds;
            }
        }
    }

    /// <summary>Draws the matching part of the nearest loaded ancestor (a tile of a lower zoom level).</summary>
    private void DrawFallback(ExplvTileKey key, Rectangle destination)
    {
        for (int levels = 1; levels <= MaxFallbackLevels && key.Zoom - levels >= ExplvTileMath.MinZoom; levels++)
        {
            var parentKey = new ExplvTileKey(key.Plane, key.Zoom - levels, key.X >> levels, key.Y >> levels);
            if (!this._entries.TryGetValue(parentKey, out var parent) || parent.State != TileState.Ready)
            {
                continue;
            }

            parent.LastUsedFrame = this._frame;

            // The child is one of 2^levels × 2^levels cells of the parent. Pixel row 0 is north, tile y grows north.
            int cells = 1 << levels;
            float cellPixels = ExplvTileMath.TilePixels / (float)cells;
            int cellX = key.X & (cells - 1);
            int cellYFromNorth = cells - 1 - (key.Y & (cells - 1));

            Raylib.DrawTexturePro(
                parent.Texture,
                new Rectangle(cellX * cellPixels, cellYFromNorth * cellPixels, cellPixels, cellPixels),
                destination, Vector2.Zero, 0f, Color.White);
            return;
        }
    }

    private void StartLoads()
    {
        if (this._wanted.Count == 0 || this._inFlight >= MaxInFlight)
        {
            return;
        }

        // Nearest to the screen centre first.
        this._wanted.Sort((a, b) => a.Distance.CompareTo(b.Distance));

        int started = 0;
        while (started < this._wanted.Count && this._inFlight < MaxInFlight)
        {
            var key = this._wanted[started].Key;
            started++;

            if (!this._entries.TryGetValue(key, out var entry))
            {
                entry = new Entry();
                this._entries[key] = entry;
            }

            entry.State = TileState.Loading;
            this._inFlight++;

            var token = this._shutdown.Token;
            _ = Task.Run(() => this.LoadAsync(key, token));
        }

        this._wanted.RemoveRange(0, started);
    }

    /// <summary>Runs on a background task: disk or network, then PNG decoding. No GPU calls here.</summary>
    private async Task LoadAsync(ExplvTileKey key, CancellationToken cancellationToken)
    {
        var state = TileState.Failed;
        Image image = default;

        try
        {
            var result = await this._cache.GetAsync(key, cancellationToken).ConfigureAwait(false);

            if (result.Status == ExplvTileStatus.Loaded)
            {
                image = Raylib.LoadImageFromMemory(".png", result.Png!);
                state = Raylib.IsImageValid(image) ? TileState.Ready : TileState.Failed;
            }
            else
            {
                // 404, or offline and never downloaded: nothing to show, and no reason to ask again.
                state = TileState.Missing;
            }
        }
        catch (OperationCanceledException)
        {
            state = TileState.Failed;
        }
        catch (Exception exception)
        {
            if (!this._loggedFailure)
            {
                this._loggedFailure = true;
                Console.Error.WriteLine($"Map tile {key} could not be loaded: {exception.Message} (further tile errors are not logged)");
            }
        }

        this._completed.Enqueue(new Completed(key, state, image));
    }

    /// <summary>Keeps at most 768 textures: the ones that were drawn longest ago go first.</summary>
    private void EvictIfNeeded()
    {
        if (this._readyCount <= MaxTextures)
        {
            return;
        }

        this._evictionCandidates.Clear();
        foreach (var pair in this._entries)
        {
            if (pair.Value.State == TileState.Ready && pair.Value.LastUsedFrame < this._frame)
            {
                this._evictionCandidates.Add(pair);
            }
        }

        this._evictionCandidates.Sort((a, b) => a.Value.LastUsedFrame.CompareTo(b.Value.LastUsedFrame));

        // Go a little below the limit, so this does not run every frame while panning.
        int target = MaxTextures - MaxTextures / 8;
        foreach (var pair in this._evictionCandidates)
        {
            if (this._readyCount <= target)
            {
                break;
            }

            Raylib.UnloadTexture(pair.Value.Texture);
            this._entries.Remove(pair.Key);
            this._readyCount--;
        }

        this._evictionCandidates.Clear();
    }
}
