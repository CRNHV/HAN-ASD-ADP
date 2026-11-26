using System.Diagnostics;
using ADP.Lib.AdpPathfinding;
using ADP.Osrs.Collision;
using ADP.Osrs.Graph;
using ADP.Osrs.Search;
using ADP.Osrs.Viewer.Layers;

namespace ADP.Osrs.Viewer;

internal enum StatusKind
{
    Info,
    Success,
    Warning,
    Error,
}

/// <summary>
/// Owns the start and goal, runs the selected algorithm on a background task, and replays the events it recorded
/// into the <see cref="SearchOverlay"/> a number of events per frame.
/// </summary>
internal sealed class SearchRunner
{
    public const int DefaultEventsPerFrame = 1_000;
    public const int MinEventsPerFrame = 1;
    public const int MaxEventsPerFrame = 1_000_000;

    private const int CancelWaitMilliseconds = 2_000;

    /// <summary>One search (or debug pattern) from start to finished replay.</summary>
    private sealed class Session
    {
        public required string Name { get; init; }
        public required bool IsDebugPattern { get; init; }
        public required OsrsGraph Graph { get; init; }
        public required bool IsDijkstra { get; init; }

        public SearchEventLog Log { get; } = new();
        public CancellationTokenSource Cancellation { get; } = new();
        public Task Task = Task.CompletedTask;

        // Written by the background task before Finished is set; read by the render thread after it sees Finished.
        public PathResult? Result;
        public Exception? Error;
        public double ElapsedMilliseconds;
        public volatile bool Finished;

        // Render thread only.
        public long Replayed;
        public bool OutcomeShown;
        public bool ReplayCompleted;
        public bool FinishNow;
        public int ReplayFrames;
        public Stopwatch ReplayClock = new();
    }

    private readonly SearchOverlay _overlay;
    private Session? _session;
    private int _startNode;
    private int _goalNode;
    private bool _stepRequested;

    private Task<string>? _benchmark;

    public SearchRunner(SearchOverlay overlay)
    {
        this._overlay = overlay;
        this.SetIdleStatus();
    }

    public WorldPoint? Start { get; private set; }

    public WorldPoint? Goal { get; private set; }

    public string Status { get; private set; } = string.Empty;

    public StatusKind StatusKind { get; private set; }

    public int EventsPerFrame { get; private set; } = DefaultEventsPerFrame;

    public bool Paused { get; private set; }

    public long SettledCount { get; private set; }

    public long DiscoveredCount { get; private set; }

    public long ReplayedCount => this._session?.Replayed ?? 0;

    public long RecordedCount => this._session?.Log.Count ?? 0;

    /// <summary>The found path. Only set once the replay has shown the final event.</summary>
    public PathResult? Path { get; private set; }

    /// <summary>The graph the visible path belongs to (needed to translate node ids).</summary>
    public OsrsGraph? PathGraph { get; private set; }

    /// <summary>Time the algorithm took, including the recording of events. Null until a search has finished.</summary>
    public double? SearchMilliseconds { get; private set; }

    public string? BenchmarkText { get; private set; }

    /// <summary>What is running or was last run: an algorithm name, or the debug pattern label. Null when nothing.</summary>
    public string? SessionName => this._session?.Name;

    public bool IsDebugPattern => this._session?.IsDebugPattern ?? false;

    /// <summary>True while a search is running, a replay is not finished, or a benchmark is running.</summary>
    public bool IsBusy =>
        (this._session != null && !this._session.ReplayCompleted) || this._benchmark != null;

    /// <summary>
    /// A left click: the first sets the start, the second sets the goal and starts the search, the third clears
    /// everything and sets a new start. The clicked tile is moved to the nearest walkable tile first.
    /// </summary>
    public void Click(WorldPoint clicked, WalkableSnapper snapper, OsrsGraph graph, IPathFinder finder)
    {
        if (!snapper.TrySnap(clicked, out var tile) || !graph.TryGetNode(tile, out int node))
        {
            this.SetStatus(
                $"No walkable tile within {WalkableSnapper.DefaultMaxRadius} tiles of {clicked}",
                StatusKind.Warning);
            return;
        }

        if (this.Start == null || this.Goal != null)
        {
            this.Clear();
            this.Start = tile;
            this._startNode = node;
            this.SetIdleStatus();
            return;
        }

        this.Goal = tile;
        this._goalNode = node;
        this.StartSearch(graph, finder);
    }

    /// <summary>Cancels a running search and removes start, goal, overlay and path.</summary>
    public void Clear()
    {
        this.CancelSession();

        // A benchmark cannot be cancelled (it has no listener); its result is simply no longer picked up.
        this._benchmark = null;
        this.BenchmarkText = null;
        this.Start = null;
        this.Goal = null;
        this.SetIdleStatus();
    }

    public void TogglePause()
    {
        this.Paused = !this.Paused;
    }

    /// <summary>Replays one event while paused.</summary>
    public void StepOne()
    {
        if (this.Paused)
        {
            this._stepRequested = true;
        }
    }

    public void SpeedUp()
    {
        this.EventsPerFrame = (int)Math.Min((long)this.EventsPerFrame * 2, MaxEventsPerFrame);
    }

    public void SlowDown()
    {
        this.EventsPerFrame = Math.Max(this.EventsPerFrame / 2, MinEventsPerFrame);
    }

    /// <summary>Replays everything that is left immediately (and keeps doing so until the search has finished).</summary>
    public void FinishReplayNow()
    {
        if (this._session != null)
        {
            this._session.FinishNow = true;
        }
    }

    /// <summary>Re-applies the replayed events to the overlay, for when its colour mode changed.</summary>
    public void RecolourOverlay()
    {
        if (this._session != null)
        {
            this._overlay.Rebuild(this._session.Log, this._session.Replayed);
        }
    }

    /// <summary>Runs the debug ring pattern around a tile through the same record-and-replay pipeline as a search.</summary>
    public void StartDebugPattern(TileIndex index, WorldPoint centre, OsrsGraph graph)
    {
        this.CancelSession();

        var session = new Session
        {
            Name = DebugRingPattern.Label,
            IsDebugPattern = true,
            Graph = graph,
            IsDijkstra = false,
        };

        this.Begin(session, listener =>
        {
            DebugRingPattern.Emit(index, centre, listener);
            return null;
        });

        this.SetStatus(DebugRingPattern.Label + ": running...", StatusKind.Info);
    }

    /// <summary>
    /// Runs the current start/goal again without a listener that records anything, to time the algorithm alone.
    /// </summary>
    public void Benchmark(OsrsGraph graph, IPathFinder finder)
    {
        if (this.Start == null || this.Goal == null || this._benchmark != null)
        {
            return;
        }

        int start = this._startNode;
        int goal = this._goalNode;
        this.BenchmarkText = "running...";

        this._benchmark = Task.Factory.StartNew(
            () =>
            {
                var clock = Stopwatch.StartNew();
                try
                {
                    var result = finder.FindPath(graph, start, goal, NullSearchListener.Instance);
                    clock.Stop();
                    string outcome = result.Found ? $"cost {result.Cost}" : "no path";
                    return $"algorithm only: {clock.Elapsed.TotalMilliseconds:0.0} ms ({outcome})";
                }
                catch (NotImplementedException)
                {
                    return "not implemented yet";
                }
                catch (Exception exception)
                {
                    Console.Error.WriteLine(exception);
                    return $"{exception.GetType().Name}: {exception.Message}";
                }
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
    }

    /// <summary>Call once per frame: replays recorded events and picks up finished work.</summary>
    public void Update()
    {
        this.UpdateBenchmark();

        var session = this._session;
        if (session == null)
        {
            this._stepRequested = false;
            return;
        }

        // Read Finished before Count: when it is true, the count read afterwards is the final one.
        bool finished = session.Finished;
        long recorded = session.Log.Count;

        if (finished && !session.OutcomeShown)
        {
            session.OutcomeShown = true;
            this.ShowOutcome(session);
        }

        long budget;
        if (session.FinishNow)
        {
            budget = long.MaxValue;
        }
        else if (this.Paused)
        {
            budget = this._stepRequested ? 1 : 0;
        }
        else
        {
            budget = this.EventsPerFrame;
        }

        this._stepRequested = false;

        if (budget > 0 && session.Replayed < recorded)
        {
            if (!session.ReplayClock.IsRunning)
            {
                session.ReplayClock.Start();
            }

            session.ReplayFrames++;
            long settled = this.SettledCount;
            long discovered = this.DiscoveredCount;

            while (budget > 0 && session.Replayed < recorded)
            {
                var events = session.Log.Read(session.Replayed, (int)Math.Min(budget, int.MaxValue));
                if (events.IsEmpty)
                {
                    break;
                }

                this._overlay.Apply(events, ref settled, ref discovered);
                session.Replayed += events.Length;
                budget -= events.Length;
            }

            this.SettledCount = settled;
            this.DiscoveredCount = discovered;
        }

        if (finished && session.Replayed == recorded && !session.ReplayCompleted)
        {
            session.ReplayCompleted = true;
            session.ReplayClock.Stop();
            this.OnReplayCompleted(session);
        }
    }

    private void StartSearch(OsrsGraph graph, IPathFinder finder)
    {
        this.CancelSession();

        var session = new Session
        {
            Name = finder.Name,
            IsDebugPattern = false,
            Graph = graph,
            IsDijkstra = finder is DijkstraPathFinder,
        };

        int start = this._startNode;
        int goal = this._goalNode;

        this.Begin(session, listener => finder.FindPath(graph, start, goal, listener));
        this.SetStatus("Searching...", StatusKind.Info);
    }

    private void Begin(Session session, Func<ISearchListener, PathResult?> work)
    {
        this._session = session;
        this.SettledCount = 0;
        this.DiscoveredCount = 0;
        this.Path = null;
        this.PathGraph = null;
        this.SearchMilliseconds = null;

        var listener = new RecordingSearchListener(session.Log, session.Cancellation.Token);

        session.Task = Task.Factory.StartNew(
            () =>
            {
                var clock = Stopwatch.StartNew();
                try
                {
                    session.Result = work(listener);
                }
                catch (Exception exception)
                {
                    session.Error = exception;
                }

                clock.Stop();
                session.ElapsedMilliseconds = clock.Elapsed.TotalMilliseconds;
                session.Finished = true;
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
    }

    /// <summary>Cancels the running search and waits for it, then removes its overlay.</summary>
    private void CancelSession()
    {
        var session = this._session;
        if (session != null)
        {
            session.Cancellation.Cancel();

            // A search that reports to its listener stops at the next event. One that never reports cannot be
            // stopped; after a short wait it is left to finish on its own so the window keeps responding.
            if (!session.Task.Wait(CancelWaitMilliseconds))
            {
                Console.Error.WriteLine(
                    $"'{session.Name}' did not stop within {CancelWaitMilliseconds / 1000} s of being cancelled; it keeps running in the background.");
            }

            this._session = null;
        }

        this._overlay.Clear();
        this.SettledCount = 0;
        this.DiscoveredCount = 0;
        this.Path = null;
        this.PathGraph = null;
        this.SearchMilliseconds = null;
        this._stepRequested = false;
    }

    /// <summary>The search itself has ended: report how, even if the replay is still catching up.</summary>
    private void ShowOutcome(Session session)
    {
        if (!session.IsDebugPattern)
        {
            this.SearchMilliseconds = session.ElapsedMilliseconds;
        }

        switch (session.Error)
        {
            case null:
                this.SetStatus(session.IsDebugPattern ? DebugRingPattern.Label + ": replaying..." : "Replaying...", StatusKind.Info);
                break;

            case NotImplementedException:
                this.SetStatus(
                    session.IsDijkstra
                        ? "Dijkstra isn't implemented yet — implement ADP.Lib/AdpPathfinding/DijkstraPathFinder.cs (Tab switches to Preview)"
                        : $"{session.Name} isn't implemented yet (Tab switches algorithm)",
                    StatusKind.Warning);
                break;

            case OperationCanceledException:
                this.SetStatus("Cancelled", StatusKind.Warning);
                break;

            default:
                Console.Error.WriteLine(session.Error);
                this.SetStatus($"{session.Error.GetType().Name}: {session.Error.Message}", StatusKind.Error);
                break;
        }
    }

    /// <summary>The replay has shown the final event of a finished search: now the path may be drawn.</summary>
    private void OnReplayCompleted(Session session)
    {
        double seconds = session.ReplayClock.Elapsed.TotalSeconds;
        if (session.Replayed > 0)
        {
            string rate = seconds > 0 && session.ReplayFrames > 1
                ? $", {session.ReplayFrames / seconds:0.0} FPS average"
                : string.Empty;
            Console.WriteLine(
                $"[replay] {session.Name}: {session.Replayed:N0} events in {session.ReplayFrames:N0} frames ({seconds:0.00} s{rate})");
        }

        if (session.Error != null)
        {
            return; // The status already shows what went wrong.
        }

        if (session.IsDebugPattern)
        {
            this.SetStatus(DebugRingPattern.Label + ": done", StatusKind.Info);
            return;
        }

        var result = session.Result;
        if (result == null)
        {
            this.SetStatus($"{session.Name} returned null instead of a PathResult", StatusKind.Error);
            return;
        }

        if (!result.Found)
        {
            this.SetStatus("No path", StatusKind.Warning);
            return;
        }

        // The path is drawn every frame from here on, so make sure every node in it can be drawn.
        foreach (int node in result.Nodes)
        {
            if (!session.Graph.IsHub(node) && !session.Graph.TryGetPoint(node, out _))
            {
                this.SetStatus($"{session.Name} returned a path with node {node}, which is not in the graph", StatusKind.Error);
                return;
            }
        }

        this.Path = result;
        this.PathGraph = session.Graph;
        this.SetStatus("Path found", StatusKind.Success);
    }

    private void UpdateBenchmark()
    {
        if (this._benchmark is { IsCompleted: true } benchmark)
        {
            this.BenchmarkText = benchmark.IsCompletedSuccessfully ? benchmark.Result : "failed";
            this._benchmark = null;
        }
    }

    private void SetIdleStatus()
    {
        this.SetStatus(
            this.Start == null ? "Click a tile to set the start" : "Click a tile to set the goal",
            StatusKind.Info);
    }

    private void SetStatus(string status, StatusKind kind)
    {
        this.Status = status;
        this.StatusKind = kind;
    }
}
