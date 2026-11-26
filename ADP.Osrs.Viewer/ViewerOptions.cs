using System.Globalization;
using ADP.Osrs.Collision;
using ADP.Osrs.Data;
using ADP.Osrs.Transports;

namespace ADP.Osrs.Viewer;

/// <summary>The command-line options of the viewer.</summary>
internal sealed class ViewerOptions
{
    public const string Usage = """
        OSRS pathfinding viewer

        Usage: dotnet run --project ADP.Osrs.Viewer -- [options]

          --data-dir <path>                     Where downloaded data is kept (default: <repo root>/data)
          --offline                             No network: use cached files only
          --prefetch-tiles <plane> <min>-<max>  Download all map tiles of a plane for zoom levels min..max (3..11), then exit
          --help                                Show this text

        Automated screenshot (loads, optionally runs a search, replays it, saves a PNG, exits):
          --screenshot <file.png>
          --center x,y,plane                    Camera centre (default: Lumbridge, or halfway between start and goal)
          --zoom <pixels per tile>              0.25 .. 64 (default 4)
          --start x,y,plane --goal x,y,plane    Run a search between two tiles
          --algorithm dijkstra|preview          (default dijkstra)
          --mode walk|doors|all|teleports       Transport mode (default doors)
          --frames <n>                          Frames to wait for map tiles before the screenshot (default 120)
          --press <keys>                        Comma-separated keys to press first, e.g. F9,End or M,W (names as in the F1 help)
        """;

    public string DataDir { get; private set; } = OsrsDataSource.FindDefaultDataDir();

    public bool Offline { get; private set; }

    public bool ShowHelp { get; private set; }

    public (int Plane, int MinZoom, int MaxZoom)? PrefetchTiles { get; private set; }

    public string? ScreenshotPath { get; private set; }

    public WorldPoint? Center { get; private set; }

    public float? Zoom { get; private set; }

    public WorldPoint? Start { get; private set; }

    public WorldPoint? Goal { get; private set; }

    public string? Algorithm { get; private set; }

    public TransportMode? Mode { get; private set; }

    public int Frames { get; private set; } = 120;

    public IReadOnlyList<string> Press { get; private set; } = Array.Empty<string>();

    /// <exception cref="ArgumentException">An option is unknown or has a bad value. The message says which.</exception>
    public static ViewerOptions Parse(string[] args)
    {
        var options = new ViewerOptions();

        for (int i = 0; i < args.Length; i++)
        {
            string option = args[i];

            string Next()
            {
                if (i + 1 >= args.Length)
                {
                    throw new ArgumentException($"{option} needs a value.");
                }

                return args[++i];
            }

            switch (option)
            {
                case "--data-dir":
                    options.DataDir = Path.GetFullPath(Next());
                    break;

                case "--offline":
                    options.Offline = true;
                    break;

                case "--help" or "-h" or "-?":
                    options.ShowHelp = true;
                    break;

                case "--prefetch-tiles":
                    int plane = ParseInt(option, Next(), 0, 3);
                    var range = Next().Split('-');
                    if (range.Length != 2)
                    {
                        throw new ArgumentException($"{option} needs a zoom range such as 5-8.");
                    }

                    int minZoom = ParseInt(option, range[0], 3, 11);
                    int maxZoom = ParseInt(option, range[1], 3, 11);
                    if (minZoom > maxZoom)
                    {
                        throw new ArgumentException($"{option}: the first zoom level must not be higher than the second.");
                    }

                    options.PrefetchTiles = (plane, minZoom, maxZoom);
                    break;

                case "--screenshot":
                    options.ScreenshotPath = Path.GetFullPath(Next());
                    break;

                case "--center":
                    options.Center = ParsePoint(option, Next());
                    break;

                case "--zoom":
                    string zoomText = Next();
                    if (!float.TryParse(zoomText, NumberStyles.Float, CultureInfo.InvariantCulture, out float zoom) || !(zoom > 0))
                    {
                        throw new ArgumentException($"{option}: '{zoomText}' is not a positive number.");
                    }

                    options.Zoom = zoom;
                    break;

                case "--start":
                    options.Start = ParsePoint(option, Next());
                    break;

                case "--goal":
                    options.Goal = ParsePoint(option, Next());
                    break;

                case "--algorithm":
                    options.Algorithm = Next();
                    break;

                case "--mode":
                    string modeText = Next();
                    options.Mode = modeText.ToLowerInvariant() switch
                    {
                        "walk" => TransportMode.WalkOnly,
                        "doors" => TransportMode.DoorsAndStairs,
                        "all" => TransportMode.AllTransports,
                        "teleports" => TransportMode.AllTransportsAndTeleports,
                        _ => throw new ArgumentException($"{option}: '{modeText}' is not one of walk, doors, all, teleports."),
                    };
                    break;

                case "--frames":
                    options.Frames = ParseInt(option, Next(), 0, 100_000);
                    break;

                case "--press":
                    options.Press = Next().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    break;

                default:
                    throw new ArgumentException($"Unknown option '{option}'.");
            }
        }

        if ((options.Start == null) != (options.Goal == null))
        {
            throw new ArgumentException("--start and --goal must be used together.");
        }

        return options;
    }

    private static int ParseInt(string option, string text, int min, int max)
    {
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) || value < min || value > max)
        {
            throw new ArgumentException($"{option}: '{text}' is not a whole number between {min} and {max}.");
        }

        return value;
    }

    private static WorldPoint ParsePoint(string option, string text)
    {
        if (!WorldPoint.TryParse(text, out var point) || point.Plane < 0 || point.Plane > 3)
        {
            throw new ArgumentException($"{option}: '{text}' is not a tile. Use x,y,plane such as 3222,3218,0.");
        }

        return point;
    }
}
