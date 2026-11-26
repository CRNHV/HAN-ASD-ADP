using System.Numerics;
using ADP.Lib.AdpPathfinding;
using ADP.Osrs.Collision;
using ADP.Osrs.Graph;
using Raylib_cs;

namespace ADP.Osrs.Viewer.Layers;

/// <summary>
/// The found path and the start and goal markers. Walking steps are a solid line through tile centres; transports
/// (non-adjacent tiles or plane changes) are dashed with their name; a teleport through the hub is a marker, not a line.
/// </summary>
internal sealed class PathLayer
{
    public const float MinLabelZoom = 4f;

    private static readonly Color PathColor = new(255, 255, 255, 255);
    private static readonly Color PathOutline = new(20, 20, 30, 220);
    private static readonly Color HopColor = new(255, 170, 40, 255);
    private static readonly Color StartColor = new(40, 200, 80, 255);
    private static readonly Color GoalColor = new(230, 50, 50, 255);
    private static readonly Color MarkerOutline = new(10, 10, 10, 255);
    private static readonly Color LabelBackground = new(0, 0, 0, 190);
    private static readonly Color LabelText = new(255, 235, 200, 255);

    private readonly record struct Step(WorldPoint From, WorldPoint To);

    /// <summary>A transport name next to a tile. Row counts up when several names share a tile, so they stack.</summary>
    private readonly record struct Marker(WorldPoint At, string Text, int Row);

    private readonly List<Step> _walks = new();
    private readonly List<Step> _hops = new();
    private readonly List<WorldPoint> _teleportEnds = new();
    private readonly List<Marker> _labels = new();
    private PathResult? _builtFor;

    /// <summary>Draws lines and markers. Call between BeginMode2D and EndMode2D.</summary>
    public void DrawWorld(in ViewContext view, SearchRunner runner)
    {
        this.EnsureBuilt(runner.Path, runner.PathGraph);

        float thickness = MathF.Max(2f / view.Zoom, 0.35f);

        if (this._builtFor != null)
        {
            // Outline first, then the line itself, so the path stays readable on any background.
            this.DrawWalks(view, thickness * 1.7f, PathOutline);
            this.DrawWalks(view, thickness, PathColor);

            foreach (var hop in this._hops)
            {
                bool fromVisible = hop.From.Plane == view.Plane;
                bool toVisible = hop.To.Plane == view.Plane;

                if (fromVisible && toVisible)
                {
                    DrawDashedLine(WorldSpace.TileCentre(hop.From), WorldSpace.TileCentre(hop.To), thickness, view.Zoom);
                }

                if (fromVisible)
                {
                    DrawRing(WorldSpace.TileCentre(hop.From), view.Zoom, HopColor);
                }

                if (toVisible)
                {
                    DrawRing(WorldSpace.TileCentre(hop.To), view.Zoom, HopColor);
                }
            }

            foreach (var end in this._teleportEnds)
            {
                if (end.Plane == view.Plane)
                {
                    DrawRing(WorldSpace.TileCentre(end), view.Zoom, HopColor);
                }
            }
        }

        DrawEndpoint(runner.Start, StartColor, view);
        DrawEndpoint(runner.Goal, GoalColor, view);
    }

    /// <summary>Draws the transport names in screen space. Call after EndMode2D.</summary>
    public void DrawLabels(in ViewContext view)
    {
        if (this._builtFor == null || view.Zoom < MinLabelZoom)
        {
            return;
        }

        foreach (var label in this._labels)
        {
            if (label.At.Plane != view.Plane)
            {
                continue;
            }

            var screen = view.WorldToScreen(WorldSpace.TileCentre(label.At));
            if (screen.X < -200 || screen.Y < -50 || screen.X > view.ScreenWidth + 50 || screen.Y > view.ScreenHeight + 50)
            {
                continue;
            }

            var size = UiFont.Measure(label.Text);
            float x = screen.X + 10;
            float y = screen.Y - size.Y - 8 - label.Row * (size.Y + 6);

            Raylib.DrawRectangleRec(new Rectangle(x - 4, y - 2, size.X + 8, size.Y + 4), LabelBackground);
            UiFont.Draw(label.Text, x, y, LabelText);
        }
    }

    private void DrawWalks(in ViewContext view, float thickness, Color color)
    {
        float left = view.Left - 2;
        float right = view.Right + 2;
        float top = view.Top - 2;
        float bottom = view.Bottom + 2;
        bool roundJoints = view.Zoom >= 2f;

        foreach (var walk in this._walks)
        {
            if (walk.From.Plane != view.Plane)
            {
                continue;
            }

            var from = WorldSpace.TileCentre(walk.From);
            var to = WorldSpace.TileCentre(walk.To);

            if ((from.X < left && to.X < left) || (from.X > right && to.X > right)
                || (from.Y < top && to.Y < top) || (from.Y > bottom && to.Y > bottom))
            {
                continue;
            }

            Raylib.DrawLineEx(from, to, thickness, color);

            if (roundJoints)
            {
                Raylib.DrawCircleV(to, thickness / 2f, color);
            }
        }
    }

    private static void DrawDashedLine(Vector2 from, Vector2 to, float thickness, float zoom)
    {
        float length = Vector2.Distance(from, to);
        if (length <= 0)
        {
            return;
        }

        float dash = MathF.Max(0.75f, 8f / zoom);
        var direction = (to - from) / length;

        for (float offset = 0; offset < length; offset += dash * 2)
        {
            var a = from + direction * offset;
            var b = from + direction * MathF.Min(offset + dash, length);
            Raylib.DrawLineEx(a, b, thickness * 0.8f, HopColor);
        }
    }

    private static void DrawRing(Vector2 centre, float zoom, Color color)
    {
        float radius = MathF.Max(0.55f, 7f / zoom);
        Raylib.DrawRing(centre, radius * 0.6f, radius, 0f, 360f, 24, color);
    }

    private static void DrawEndpoint(WorldPoint? point, Color color, in ViewContext view)
    {
        if (point == null)
        {
            return;
        }

        var centre = WorldSpace.TileCentre(point.Value);
        float radius = MathF.Max(0.6f, 8f / view.Zoom);

        if (point.Value.Plane == view.Plane)
        {
            Raylib.DrawCircleV(centre, radius, MarkerOutline);
            Raylib.DrawCircleV(centre, radius * 0.75f, color);
        }
        else
        {
            // On another plane: a hollow marker shows where it is without claiming it is on this floor.
            Raylib.DrawRing(centre, radius * 0.7f, radius, 0f, 360f, 24, color);
        }
    }

    private void EnsureBuilt(PathResult? path, OsrsGraph? graph)
    {
        if (ReferenceEquals(path, this._builtFor))
        {
            return;
        }

        this._walks.Clear();
        this._hops.Clear();
        this._teleportEnds.Clear();
        this._labels.Clear();
        this._builtFor = path;

        if (path == null || graph == null)
        {
            this._builtFor = null;
            return;
        }

        var nodes = path.Nodes;
        int i = 0;

        while (i + 1 < nodes.Count)
        {
            int from = nodes[i];
            int to = nodes[i + 1];

            if (graph.IsHub(from))
            {
                i++;
                continue;
            }

            var fromPoint = graph.GetPoint(from);

            // tile A → hub → tile B is one teleport: a marker at A with its name, and no line from A to B.
            if (graph.IsHub(to))
            {
                if (i + 2 < nodes.Count && !graph.IsHub(nodes[i + 2]))
                {
                    int arrival = nodes[i + 2];
                    var arrivalPoint = graph.GetPoint(arrival);
                    string name = graph.DescribeEdge(to, arrival) ?? "Teleport";

                    this._teleportEnds.Add(fromPoint);
                    this._teleportEnds.Add(arrivalPoint);
                    this.AddLabel(fromPoint, name);
                    this.AddLabel(arrivalPoint, name + " (arrival)");
                    i += 2;
                }
                else
                {
                    i++;
                }

                continue;
            }

            var toPoint = graph.GetPoint(to);
            bool adjacent = fromPoint.Plane == toPoint.Plane
                && Math.Abs(fromPoint.X - toPoint.X) <= 1
                && Math.Abs(fromPoint.Y - toPoint.Y) <= 1;

            if (adjacent)
            {
                this._walks.Add(new Step(fromPoint, toPoint));
            }
            else
            {
                string name = graph.DescribeEdge(from, to) ?? "Transport";
                this._hops.Add(new Step(fromPoint, toPoint));

                if (fromPoint.Plane == toPoint.Plane)
                {
                    this.AddLabel(fromPoint, name);
                }
                else
                {
                    this.AddLabel(fromPoint, $"{name} (to plane {toPoint.Plane})");
                    this.AddLabel(toPoint, $"{name} (from plane {fromPoint.Plane})");
                }
            }

            i++;
        }
    }

    private void AddLabel(WorldPoint at, string text)
    {
        int row = 0;
        foreach (var label in this._labels)
        {
            if (label.At == at)
            {
                row++;
            }
        }

        this._labels.Add(new Marker(at, text, row));
    }
}
