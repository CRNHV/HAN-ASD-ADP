using System.Numerics;
using ADP.Osrs.Collision;
using ADP.Osrs.Tiles;
using Raylib_cs;

namespace ADP.Osrs.Viewer;

/// <summary>
/// What is on screen this frame. World units are game tiles: tile (x, y) is the rectangle (x - 960, 12607 - y, 1, 1),
/// so world y grows south like the screen.
/// </summary>
internal readonly struct ViewContext
{
    public required Camera2D Camera { get; init; }

    public required int Plane { get; init; }

    public required int ScreenWidth { get; init; }

    public required int ScreenHeight { get; init; }

    /// <summary>The visible part of the world.</summary>
    public required float Left { get; init; }

    public required float Top { get; init; }

    public required float Right { get; init; }

    public required float Bottom { get; init; }

    /// <summary>Screen pixels per game tile.</summary>
    public float Zoom => this.Camera.Zoom;

    // The visible game tiles, all inclusive. Not clamped to the map.
    public int MinGameX => ExplvTileMath.MapMinX + (int)MathF.Floor(this.Left);

    public int MaxGameX => ExplvTileMath.MapMinX + (int)MathF.Floor(this.Right);

    public int MinGameY => ExplvTileMath.MapMaxY - (int)MathF.Floor(this.Bottom);

    public int MaxGameY => ExplvTileMath.MapMaxY - (int)MathF.Floor(this.Top);

    public Vector2 WorldToScreen(Vector2 world) => Raylib.GetWorldToScreen2D(world, this.Camera);
}

/// <summary>Conversions between game tiles and viewer world space.</summary>
internal static class WorldSpace
{
    public static Rectangle TileRect(int gameX, int gameY)
    {
        var rect = ExplvTileMath.WorldRectOfGameTile(gameX, gameY);
        return new Rectangle(rect.X, rect.Y, rect.Width, rect.Height);
    }

    public static Vector2 TileCentre(int gameX, int gameY)
    {
        var rect = ExplvTileMath.WorldRectOfGameTile(gameX, gameY);
        return new Vector2(rect.X + 0.5f, rect.Y + 0.5f);
    }

    public static Vector2 TileCentre(WorldPoint point) => TileCentre(point.X, point.Y);

    /// <summary>World rectangle of a whole 64×64 region.</summary>
    public static Rectangle RegionRect(int regionX, int regionY)
    {
        var rect = ExplvTileMath.WorldRectOfGameTile(regionX << 6, (regionY << 6) + 63);
        return new Rectangle(rect.X, rect.Y, 64, 64);
    }
}

/// <summary>The 2D camera: pan with a right or middle drag, zoom around the cursor with the wheel.</summary>
internal sealed class CameraController
{
    public const float MinZoom = 0.25f;
    public const float MaxZoom = 64f;
    public const float DefaultZoom = 4f;

    public static readonly WorldPoint Lumbridge = new(3222, 3218, 0);

    private Camera2D _camera;

    public CameraController()
    {
        this._camera = new Camera2D { Rotation = 0f, Zoom = DefaultZoom };
        this.GoHome();
    }

    public Camera2D Camera => this._camera;

    /// <summary>The plane being shown, 0..3.</summary>
    public int Plane { get; private set; }

    /// <summary>Screen pixels per game tile.</summary>
    public float Zoom => this._camera.Zoom;

    /// <summary>Plane 0, centred on Lumbridge, zoom 4.</summary>
    public void GoHome()
    {
        this.Plane = Lumbridge.Plane;
        this.SetZoom(DefaultZoom);
        this.CenterOn(Lumbridge.X + 0.5f, Lumbridge.Y + 0.5f);
    }

    /// <summary>Puts a game position (tile coordinates, fractions allowed) in the middle of the window.</summary>
    public void CenterOn(float gameX, float gameY)
    {
        this._camera.Offset = new Vector2(Raylib.GetScreenWidth() / 2f, Raylib.GetScreenHeight() / 2f);
        this._camera.Target = new Vector2(gameX - ExplvTileMath.MapMinX, ExplvTileMath.MapMaxY + 1 - gameY);
    }

    public void SetZoom(float zoom)
    {
        this._camera.Zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
    }

    public void SetPlane(int plane)
    {
        this.Plane = Math.Clamp(plane, ExplvTileMath.MinPlane, ExplvTileMath.MaxPlane);
    }

    /// <summary>Reads the mouse: wheel zooms around the cursor, right or middle drag pans.</summary>
    public void UpdateFromMouse()
    {
        var mouse = Raylib.GetMousePosition();

        float wheel = Raylib.GetMouseWheelMove();
        if (wheel != 0)
        {
            // Keep the world point under the cursor where it is: make it the camera's anchor, then scale.
            var anchor = Raylib.GetScreenToWorld2D(mouse, this._camera);
            this._camera.Offset = mouse;
            this._camera.Target = anchor;
            this.SetZoom(this._camera.Zoom * MathF.Pow(1.25f, wheel));
        }

        if (Raylib.IsMouseButtonDown(MouseButton.Right) || Raylib.IsMouseButtonDown(MouseButton.Middle))
        {
            var delta = Raylib.GetMouseDelta();
            this._camera.Target -= delta / this._camera.Zoom;
        }
    }

    /// <summary>The game tile under a screen position, on the current plane.</summary>
    public WorldPoint TileAt(Vector2 screen)
    {
        var world = Raylib.GetScreenToWorld2D(screen, this._camera);
        var (x, y) = ExplvTileMath.GameTileAtWorld(world.X, world.Y);
        return new WorldPoint(x, y, this.Plane);
    }

    public ViewContext GetView()
    {
        int width = Raylib.GetScreenWidth();
        int height = Raylib.GetScreenHeight();
        var topLeft = Raylib.GetScreenToWorld2D(Vector2.Zero, this._camera);
        var bottomRight = Raylib.GetScreenToWorld2D(new Vector2(width, height), this._camera);

        return new ViewContext
        {
            Camera = this._camera,
            Plane = this.Plane,
            ScreenWidth = width,
            ScreenHeight = height,
            Left = topLeft.X,
            Top = topLeft.Y,
            Right = bottomRight.X,
            Bottom = bottomRight.Y,
        };
    }
}
