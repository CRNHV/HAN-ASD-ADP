using System.Globalization;
using ADP.Lib.AdpPathfinding;
using ADP.Osrs.Collision;
using ADP.Osrs.Transports;
using Raylib_cs;

namespace ADP.Osrs.Viewer;

/// <summary>The information panel in the top-left corner, and the help overlay (F1).</summary>
internal sealed class Hud
{
    private const float Margin = 10f;
    private const float Padding = 10f;

    private static readonly Color PanelColor = new(0, 0, 0, 175);
    private static readonly Color TextColor = new(235, 235, 235, 255);
    private static readonly Color DimColor = new(170, 170, 170, 255);
    private static readonly Color SuccessColor = new(120, 230, 140, 255);
    private static readonly Color WarningColor = new(255, 210, 90, 255);
    private static readonly Color ErrorColor = new(255, 110, 110, 255);

    private static readonly (string Input, string Action)[] Help =
    {
        ("Left click", "set start, then goal (runs the search), then clear and set a new start"),
        ("Right or middle drag", "pan"),
        ("Mouse wheel", "zoom at the cursor"),
        ("PageUp / PageDown", "plane +1 / -1 (0..3)"),
        ("Tab", "next algorithm"),
        ("T", "next transport mode"),
        ("Space / N", "pause or resume the replay / single step while paused"),
        ("] / [", "replay speed ×2 / ÷2"),
        ("End", "finish the replay now"),
        ("R or Backspace", "clear the search"),
        ("B", "benchmark: run again without visualisation"),
        ("M", "toggle map tiles"),
        ("W", "toggle wall edges (zoom 8 and closer)"),
        ("D", "toggle distance bands"),
        ("Home", "camera back to Lumbridge"),
        ("F1", "this help"),
        ("F9", "debug ring pattern (not a search)"),
        ("Esc", "quit"),
    };

    private readonly List<(string Text, Color Color)> _lines = new();
    private PathResult? _pathTextFor;
    private string _pathText = "Path: -";

    public bool ShowHelp { get; set; }

    public void Draw(ViewerApp app, in ViewContext view)
    {
        var runner = app.Runner;
        var hover = app.Camera.TileAt(Raylib.GetMousePosition());
        bool hoverWalkable = app.World.Collision.IsWalkable(hover);

        this._lines.Clear();

        this.Add("Algorithm: " + (runner.IsDebugPattern ? DebugRingPattern.Label : app.Algorithms.Current.Name));
        this.Add("Transport mode: " + DescribeMode(app.Mode));
        this.Add($"Plane: {view.Plane}");
        this.Add($"Start: {Format(runner.Start)}   Goal: {Format(runner.Goal)}");
        this.Add($"Hover: {hover}   region {hover.RegionId}   {(hoverWalkable ? "walkable" : "blocked")}");

        this.Add("Status: " + runner.Status, runner.StatusKind switch
        {
            StatusKind.Success => SuccessColor,
            StatusKind.Warning => WarningColor,
            StatusKind.Error => ErrorColor,
            _ => TextColor,
        });

        this.Add($"Settled: {N(runner.SettledCount)}   Discovered: {N(runner.DiscoveredCount)}");
        this.Add(
            $"Events: {N(runner.ReplayedCount)} replayed / {N(runner.RecordedCount)} recorded   "
            + $"Speed: {N(runner.EventsPerFrame)} per frame{(runner.Paused ? " (paused)" : string.Empty)}");
        this.Add(this.PathText(app));

        string searchTime = runner.SearchMilliseconds is { } milliseconds
            ? milliseconds.ToString("0.0", CultureInfo.InvariantCulture) + " ms (includes recording)"
            : "-";
        this.Add($"Search time: {searchTime}   Benchmark: {runner.BenchmarkText ?? "-"}");
        this.Add($"FPS: {Raylib.GetFPS()}   Tile downloads queued: {app.Tiles.QueueLength}");
        this.Add("F1: help", DimColor);

        this.DrawPanel(Margin, Margin);

        if (this.ShowHelp)
        {
            this.DrawHelp(view);
        }
    }

    private static string N(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    private static string Format(WorldPoint? point) => point?.ToString() ?? "-";

    private static string DescribeMode(TransportMode mode) => mode switch
    {
        TransportMode.WalkOnly => "WalkOnly",
        TransportMode.DoorsAndStairs => "DoorsAndStairs",
        TransportMode.AllTransports => "AllTransports (requirements ignored)",
        TransportMode.AllTransportsAndTeleports => "AllTransportsAndTeleports (requirements ignored)",
        _ => mode.ToString(),
    };

    /// <summary>"Path: cost 237 ticks, 238 nodes". The teleport hub counts as a node but not as a tile.</summary>
    private string PathText(ViewerApp app)
    {
        var path = app.Runner.Path;
        if (ReferenceEquals(path, this._pathTextFor))
        {
            return this._pathText;
        }

        this._pathTextFor = path;

        if (path == null || app.Runner.PathGraph == null)
        {
            this._pathText = "Path: -";
            return this._pathText;
        }

        var graph = app.Runner.PathGraph;
        int hubs = 0;
        foreach (int node in path.Nodes)
        {
            if (graph.IsHub(node))
            {
                hubs++;
            }
        }

        string detail = hubs > 0 ? $" ({N(path.Nodes.Count - hubs)} tiles + {hubs} teleport hub)" : string.Empty;
        this._pathText = $"Path: cost {N(path.Cost)} ticks, {N(path.Nodes.Count)} nodes{detail}";
        return this._pathText;
    }

    private void Add(string text) => this._lines.Add((text, TextColor));

    private void Add(string text, Color color) => this._lines.Add((text, color));

    private void DrawPanel(float x, float y)
    {
        float width = 0;
        foreach (var (text, _) in this._lines)
        {
            width = MathF.Max(width, UiFont.Measure(text).X);
        }

        float height = this._lines.Count * UiFont.LineHeight;
        Raylib.DrawRectangleRec(new Rectangle(x, y, width + 2 * Padding, height + 2 * Padding - 4), PanelColor);

        float lineY = y + Padding;
        foreach (var (text, color) in this._lines)
        {
            UiFont.Draw(text, x + Padding, lineY, color);
            lineY += UiFont.LineHeight;
        }
    }

    private void DrawHelp(in ViewContext view)
    {
        float inputWidth = 0;
        float actionWidth = 0;
        foreach (var (input, action) in Help)
        {
            inputWidth = MathF.Max(inputWidth, UiFont.Measure(input).X);
            actionWidth = MathF.Max(actionWidth, UiFont.Measure(action).X);
        }

        const float gap = 24f;
        float width = inputWidth + gap + actionWidth + 2 * Padding;
        float height = (Help.Length + 1) * UiFont.LineHeight + 2 * Padding + 6;
        float x = MathF.Max(Margin, (view.ScreenWidth - width) / 2f);
        float y = MathF.Max(Margin, (view.ScreenHeight - height) / 2f);

        Raylib.DrawRectangleRec(new Rectangle(x, y, width, height), new Color(0, 0, 0, 225));
        Raylib.DrawRectangleLinesEx(new Rectangle(x, y, width, height), 1f, DimColor);

        float lineY = y + Padding;
        UiFont.Draw("Controls", x + Padding, lineY, WarningColor);
        lineY += UiFont.LineHeight + 6;

        foreach (var (input, action) in Help)
        {
            UiFont.Draw(input, x + Padding, lineY, TextColor);
            UiFont.Draw(action, x + Padding + inputWidth + gap, lineY, DimColor);
            lineY += UiFont.LineHeight;
        }
    }
}
