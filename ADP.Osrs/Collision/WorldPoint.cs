using System.Globalization;

namespace ADP.Osrs.Collision;

/// <summary>A game tile: x grows east, y grows north, plane 0 is ground level.</summary>
public readonly record struct WorldPoint(int X, int Y, int Plane)
{
    public int RegionX => this.X >> 6;

    public int RegionY => this.Y >> 6;

    /// <summary>The region id as the game uses it: <c>(x &gt;&gt; 6 &lt;&lt; 8) | (y &gt;&gt; 6)</c>.</summary>
    public int RegionId => (this.RegionX << 8) | this.RegionY;

    public override string ToString() => $"({this.X}, {this.Y}, {this.Plane})";

    /// <summary>Parses "x y plane" or "x,y,plane".</summary>
    public static bool TryParse(string? text, out WorldPoint point)
    {
        point = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 3
            || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int x)
            || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int y)
            || !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int plane))
        {
            return false;
        }

        point = new WorldPoint(x, y, plane);
        return true;
    }
}

/// <summary>One plane of one 64×64-tile region.</summary>
public readonly record struct RegionPlane(int RegionX, int RegionY, int Plane);
