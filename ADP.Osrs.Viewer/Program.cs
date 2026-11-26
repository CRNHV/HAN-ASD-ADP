using System.Diagnostics;
using System.Globalization;
using ADP.Osrs.Data;
using ADP.Osrs.Graph;
using ADP.Osrs.Tiles;
using ADP.Osrs.Transports;
using Raylib_cs;

namespace ADP.Osrs.Viewer;

internal static class Program
{
    private const int WindowWidth = 1600;
    private const int WindowHeight = 900;

    private static readonly Color LoadingBackground = new(18, 20, 28, 255);

    private static int Main(string[] args)
    {
        // Same number format on every machine (1,442,401 and 0.2 ms), also on background threads.
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;

        ViewerOptions options;
        try
        {
            options = ViewerOptions.Parse(args);

            foreach (var key in options.Press)
            {
                if (!InputController.TryParseKey(key, out _))
                {
                    throw new ArgumentException($"--press: '{key}' is not one of {string.Join(", ", InputController.KeyNames)}.");
                }
            }
        }
        catch (ArgumentException exception)
        {
            Console.Error.WriteLine(exception.Message);
            Console.Error.WriteLine();
            Console.Error.WriteLine(ViewerOptions.Usage);
            return 2;
        }

        if (options.ShowHelp)
        {
            Console.WriteLine(ViewerOptions.Usage);
            return 0;
        }

        return options.PrefetchTiles != null ? RunPrefetch(options) : RunViewer(options);
    }

    private static int RunViewer(ViewerOptions options)
    {
        var startup = Stopwatch.StartNew();

        Raylib.SetTraceLogLevel(TraceLogLevel.Warning);
        Raylib.SetConfigFlags(ConfigFlags.ResizableWindow | ConfigFlags.Msaa4xHint);
        Raylib.InitWindow(WindowWidth, WindowHeight, "OSRS pathfinding");
        Raylib.SetWindowMinSize(640, 360);
        Raylib.SetTargetFPS(60);
        UiFont.Load();

        try
        {
            // Download (first run only) and decode on a background task, so the window stays alive meanwhile.
            string status = "Starting...";
            var loading = Task.Run(() => LoadWorld(options, text => Volatile.Write(ref status, text)));

            while (!loading.IsCompleted)
            {
                if (Raylib.WindowShouldClose())
                {
                    return 0;
                }

                DrawMessageScreen("Loading", Volatile.Read(ref status), null);
            }

            if (loading.IsFaulted)
            {
                var error = loading.Exception!.GetBaseException();
                Console.Error.WriteLine(error);
                return ShowFatalError(options, "Loading the OSRS data failed", error.Message);
            }

            ViewerApp app;
            try
            {
                app = new ViewerApp(loading.Result, options);
            }
            catch (ArgumentException exception)
            {
                Console.Error.WriteLine(exception.Message);
                return 2;
            }

            using (app)
            {
                return RunMainLoop(app, options, startup);
            }
        }
        finally
        {
            UiFont.Unload();
            Raylib.CloseWindow();
        }
    }

    private static int RunMainLoop(ViewerApp app, ViewerOptions options, Stopwatch startup)
    {
        var input = new InputController();
        var screenshot = options.ScreenshotPath != null ? new ScreenshotDriver(app, options) : null;
        bool firstFrame = true;

        while (!Raylib.WindowShouldClose())
        {
            if (screenshot != null)
            {
                screenshot.BeforeFrame();
            }
            else
            {
                input.Update(app);
            }

            app.Update();

            Raylib.BeginDrawing();
            app.Draw();

            if (screenshot is { ReadyToCapture: true })
            {
                // Everything drawn so far is still in raylib's batch; push it to the back buffer before reading it.
                Rlgl.DrawRenderBatchActive();
                bool saved = screenshot.Capture();
                Raylib.EndDrawing();
                return saved ? 0 : 1;
            }

            Raylib.EndDrawing();

            if (firstFrame)
            {
                firstFrame = false;
                Console.WriteLine($"First frame {startup.ElapsedMilliseconds:N0} ms after start.");
            }
        }

        return 0;
    }

    private static OsrsWorld LoadWorld(ViewerOptions options, Action<string> setStatus)
    {
        var clock = Stopwatch.StartNew();

        setStatus(options.Offline ? "Checking data files (offline)..." : "Checking data files...");
        OsrsDataDownloader.EnsureAsync(
            options.DataDir,
            options.Offline,
            text =>
            {
                Console.WriteLine(text);
                setStatus(text);
            }).GetAwaiter().GetResult();
        Console.WriteLine($"Data files ready in {clock.ElapsedMilliseconds:N0} ms ({OsrsDataSource.OsrsDir(options.DataDir)}).");

        clock.Restart();
        setStatus("Decoding the collision map...");
        var world = OsrsWorld.Load(options.DataDir);
        Console.WriteLine(
            $"Collision map: {world.Collision.RegionCount:N0} regions, {world.Collision.RegionPlaneCount:N0} region-planes, "
            + $"{world.Index.TileNodeCount:N0} tile nodes; transports parsed. {clock.ElapsedMilliseconds:N0} ms.");

        foreach (var line in world.DescribeTransportFiles())
        {
            Console.WriteLine("  " + line);
        }

        clock.Restart();
        setStatus("Building the graph...");
        var mode = options.Mode ?? TransportMode.DoorsAndStairs;
        var graph = world.GetGraph(mode);
        Console.WriteLine(
            $"Graph ({mode}): {graph.NodeCount:N0} nodes, {graph.TransportEdgeCount:N0} transport edges, "
            + $"{graph.SkippedTransportCount:N0} skipped. {clock.ElapsedMilliseconds:N0} ms.");

        // The other modes are built in the background, so pressing T does not have to wait for them.
        _ = Task.Run(() =>
        {
            foreach (var other in Enum.GetValues<TransportMode>())
            {
                world.GetGraph(other);
            }
        });

        return world;
    }

    private static int RunPrefetch(ViewerOptions options)
    {
        var (plane, minZoom, maxZoom) = options.PrefetchTiles!.Value;

        if (options.Offline)
        {
            Console.Error.WriteLine("--prefetch-tiles downloads tiles, so it cannot be combined with --offline.");
            return 2;
        }

        using var cache = new ExplvTileCache(OsrsDataSource.TilesDir(options.DataDir));
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };

        Console.WriteLine($"Prefetching map tiles of plane {plane}, zoom {minZoom}-{maxZoom}, into {OsrsDataSource.TilesDir(options.DataDir)}");
        Console.WriteLine("Press Ctrl+C to stop; a later run continues where this one stopped.");

        var clock = Stopwatch.StartNew();
        var printLock = new object();
        long lastPrint = -1_000;

        void Report(long done, long total, long missing)
        {
            lock (printLock)
            {
                long now = clock.ElapsedMilliseconds;
                if (done != total && now - lastPrint < 1_000)
                {
                    return;
                }

                lastPrint = now;
                Console.WriteLine(
                    $"  {done:N0} / {total:N0} tiles ({100.0 * done / Math.Max(1, total):0.0}%), "
                    + $"{cache.DownloadedCount:N0} downloaded, {missing:N0} without an image");
            }
        }

        try
        {
            cache.PrefetchAsync(plane, minZoom, maxZoom, Report, cancellation.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("Stopped.");
            return 1;
        }
        catch (HttpRequestException exception)
        {
            Console.Error.WriteLine($"Download failed: {exception.Message}");
            return 1;
        }

        Console.WriteLine($"Done in {clock.Elapsed.TotalSeconds:0.0} s.");
        return 0;
    }

    /// <summary>Shows an error in the window until it is closed. In screenshot mode there is nobody to read it: exit at once.</summary>
    private static int ShowFatalError(ViewerOptions options, string title, string detail)
    {
        if (options.ScreenshotPath != null)
        {
            return 1;
        }

        while (!Raylib.WindowShouldClose())
        {
            DrawMessageScreen(title, detail, "See the console for details. Press Esc to quit.");
        }

        return 1;
    }

    private static void DrawMessageScreen(string title, string text, string? hint)
    {
        Raylib.BeginDrawing();
        Raylib.ClearBackground(LoadingBackground);

        float x = 60;
        float y = Raylib.GetScreenHeight() / 2f - 60;

        UiFont.Draw("OSRS pathfinding", x, y - 50, new Color(150, 150, 160, 255));
        UiFont.Draw(title, x, y, Color.White, scale: 2f);
        UiFont.Draw(text, x, y + 60, new Color(210, 210, 210, 255));

        if (hint != null)
        {
            UiFont.Draw(hint, x, y + 60 + UiFont.LineHeight * 2, new Color(150, 150, 160, 255));
        }

        Raylib.EndDrawing();
    }
}

/// <summary>
/// Drives the viewer for --screenshot: sets start and goal, presses the requested keys, waits until the search,
/// its replay and the map tiles are done, then saves the frame.
/// </summary>
internal sealed class ScreenshotDriver
{
    private const double TileWaitSeconds = 20;
    private const double GiveUpSeconds = 180;

    private readonly ViewerApp _app;
    private readonly ViewerOptions _options;
    private readonly Queue<Action> _steps = new();
    private readonly Stopwatch _sinceSteps = new();
    private int _framesSinceSteps;

    public ScreenshotDriver(ViewerApp app, ViewerOptions options)
    {
        this._app = app;
        this._options = options;

        if (options.Start is { } start && options.Goal is { } goal)
        {
            this._steps.Enqueue(() => app.ClickTile(start));
            this._steps.Enqueue(() => app.ClickTile(goal));
        }

        foreach (var key in options.Press)
        {
            InputController.TryParseKey(key, out var action);
            this._steps.Enqueue(() => app.Do(action));
        }
    }

    public bool ReadyToCapture { get; private set; }

    /// <summary>One scripted step per frame; afterwards, wait for everything to settle.</summary>
    public void BeforeFrame()
    {
        if (this._steps.Count > 0)
        {
            this._steps.Dequeue()();
            this._framesSinceSteps = 0;
            this._sinceSteps.Restart();
            return;
        }

        if (!this._sinceSteps.IsRunning)
        {
            this._sinceSteps.Start();
        }

        this._framesSinceSteps++;
        if (this._framesSinceSteps < this._options.Frames)
        {
            return;
        }

        double seconds = this._sinceSteps.Elapsed.TotalSeconds;

        // The replay has had its frames to animate; show the rest at once.
        if (this._app.Runner.IsBusy && seconds < GiveUpSeconds)
        {
            this._app.Runner.FinishReplayNow();
            return;
        }

        bool tilesDone = this._app.Tiles.QueueLength == 0 || seconds > TileWaitSeconds;
        this.ReadyToCapture = tilesDone;
    }

    /// <summary>Saves the frame that was just drawn. Returns false when no file could be written.</summary>
    public bool Capture()
    {
        string target = this._options.ScreenshotPath!;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);

        // raylib's TakeScreenshot drops any folder from the name and writes into its working directory,
        // so save under a unique name there and move the file to where it was asked for.
        string name = $"adp-osrs-screenshot-{Guid.NewGuid():N}.png";
        Raylib.TakeScreenshot(name);

        string? produced = new[]
            {
                Path.Combine(Environment.CurrentDirectory, name),
                Path.Combine(Raylib.GetWorkingDirectoryAsString(), name),
                Path.Combine(AppContext.BaseDirectory, name),
            }
            .FirstOrDefault(File.Exists);

        if (produced != null)
        {
            File.Move(produced, target, overwrite: true);
        }
        else
        {
            var image = Raylib.LoadImageFromScreen();
            Raylib.ExportImage(image, target);
            Raylib.UnloadImage(image);
        }

        bool saved = File.Exists(target);
        Console.WriteLine(saved ? $"Screenshot saved: {target}" : $"Screenshot could not be saved: {target}");
        return saved;
    }
}
