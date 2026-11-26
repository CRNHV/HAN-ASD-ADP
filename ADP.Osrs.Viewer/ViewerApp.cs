using ADP.Osrs.Collision;
using ADP.Osrs.Data;
using ADP.Osrs.Graph;
using ADP.Osrs.Tiles;
using ADP.Osrs.Transports;
using ADP.Osrs.Viewer.Layers;
using Raylib_cs;

namespace ADP.Osrs.Viewer;

/// <summary>The running viewer: the loaded world, the camera, the layers and what the user has selected.</summary>
internal sealed class ViewerApp : IDisposable
{
    private static readonly Color Background = new(18, 20, 28, 255);

    private readonly ExplvTileCache _tileCache;
    private readonly CollisionLayer _collisionLayer;
    private readonly WallLayer _wallLayer;
    private readonly SearchOverlay _overlay;
    private readonly PathLayer _pathLayer = new();
    private readonly Hud _hud = new();

    /// <exception cref="ArgumentException">--algorithm names an algorithm that does not exist.</exception>
    public ViewerApp(OsrsWorld world, ViewerOptions options)
    {
        this.World = world;
        this.Mode = options.Mode ?? TransportMode.DoorsAndStairs;
        this.Graph = world.GetGraph(this.Mode);

        this.Algorithms = new AlgorithmRegistry(this.Graph);
        if (options.Algorithm != null && !this.Algorithms.TrySelect(options.Algorithm))
        {
            throw new ArgumentException(
                $"--algorithm: '{options.Algorithm}' is not one of {string.Join(", ", this.Algorithms.Keys)}.");
        }

        this._tileCache = new ExplvTileCache(OsrsDataSource.TilesDir(options.DataDir), options.Offline);
        this._collisionLayer = new CollisionLayer(world.Collision, world.Index);
        this.Tiles = new ExplvTileLayer(this._tileCache);
        this._wallLayer = new WallLayer(world.Collision);
        this._overlay = new SearchOverlay(world.Index);
        this.Runner = new SearchRunner(this._overlay);

        this.ApplyCameraOptions(options);
        this.UpdateTitle();
    }

    public OsrsWorld World { get; }

    public CameraController Camera { get; } = new();

    public AlgorithmRegistry Algorithms { get; }

    public SearchRunner Runner { get; }

    public ExplvTileLayer Tiles { get; }

    public TransportMode Mode { get; private set; }

    public OsrsGraph Graph { get; private set; }

    /// <summary>A left click on a tile: start, then goal, then start again.</summary>
    public void ClickTile(WorldPoint tile)
    {
        this.Runner.Click(tile, this.World.Snapper, this.Graph, this.Algorithms.Current);
    }

    public void Do(ViewerAction action)
    {
        switch (action)
        {
            case ViewerAction.PlaneUp:
                this.Camera.SetPlane(this.Camera.Plane + 1);
                break;

            case ViewerAction.PlaneDown:
                this.Camera.SetPlane(this.Camera.Plane - 1);
                break;

            case ViewerAction.NextAlgorithm:
                this.Algorithms.Next();
                this.Runner.Clear();
                this.UpdateTitle();
                break;

            case ViewerAction.NextTransportMode:
                var modes = Enum.GetValues<TransportMode>();
                this.Mode = modes[(Array.IndexOf(modes, this.Mode) + 1) % modes.Length];
                this.Graph = this.World.GetGraph(this.Mode);
                this.Runner.Clear();
                break;

            case ViewerAction.TogglePause:
                this.Runner.TogglePause();
                break;

            case ViewerAction.StepOne:
                this.Runner.StepOne();
                break;

            case ViewerAction.SpeedUp:
                this.Runner.SpeedUp();
                break;

            case ViewerAction.SlowDown:
                this.Runner.SlowDown();
                break;

            case ViewerAction.FinishReplay:
                this.Runner.FinishReplayNow();
                break;

            case ViewerAction.Clear:
                this.Runner.Clear();
                break;

            case ViewerAction.Benchmark:
                this.Runner.Benchmark(this.Graph, this.Algorithms.Current);
                break;

            case ViewerAction.ToggleTiles:
                this.Tiles.Enabled = !this.Tiles.Enabled;
                break;

            case ViewerAction.ToggleWalls:
                this._wallLayer.Enabled = !this._wallLayer.Enabled;
                break;

            case ViewerAction.ToggleBands:
                this._overlay.DistanceBands = !this._overlay.DistanceBands;
                this.Runner.RecolourOverlay();
                break;

            case ViewerAction.Home:
                this.Camera.GoHome();
                break;

            case ViewerAction.ToggleHelp:
                this._hud.ShowHelp = !this._hud.ShowHelp;
                break;

            case ViewerAction.DebugPattern:
                // Around the start when there is one, otherwise around the middle of the window; always on the visible plane.
                var centre = this.Runner.Start
                    ?? this.Camera.TileAt(new System.Numerics.Vector2(Raylib.GetScreenWidth() / 2f, Raylib.GetScreenHeight() / 2f));
                this.Runner.StartDebugPattern(this.World.Index, centre with { Plane = this.Camera.Plane }, this.Graph);
                break;
        }
    }

    /// <summary>Per frame, before drawing: advance the replay.</summary>
    public void Update()
    {
        this.Runner.Update();
    }

    /// <summary>Draws one frame. Call between BeginDrawing and EndDrawing.</summary>
    public void Draw()
    {
        var view = this.Camera.GetView();

        Raylib.ClearBackground(Background);

        Raylib.BeginMode2D(view.Camera);
        this._collisionLayer.Draw(view);
        this.Tiles.Draw(view);
        this._wallLayer.Draw(view);
        this._overlay.Draw(view);
        this._pathLayer.DrawWorld(view, this.Runner);
        Raylib.EndMode2D();

        this._pathLayer.DrawLabels(view);
        this._hud.Draw(this, view);
    }

    public void Dispose()
    {
        this.Runner.Clear();
        this.Tiles.Dispose();
        this._overlay.Dispose();
        this._collisionLayer.Dispose();
        this._tileCache.Dispose();
    }

    private void ApplyCameraOptions(ViewerOptions options)
    {
        if (options.Center is { } centre)
        {
            this.Camera.SetPlane(centre.Plane);
            this.Camera.CenterOn(centre.X + 0.5f, centre.Y + 0.5f);
        }
        else if (options.Start is { } start && options.Goal is { } goal)
        {
            this.Camera.SetPlane(start.Plane);
            this.Camera.CenterOn((start.X + goal.X) / 2f + 0.5f, (start.Y + goal.Y) / 2f + 0.5f);
        }

        if (options.Zoom is { } zoom)
        {
            this.Camera.SetZoom(zoom);
        }
    }

    private void UpdateTitle()
    {
        Raylib.SetWindowTitle($"OSRS pathfinding — {this.Algorithms.Current.Name}");
    }
}
