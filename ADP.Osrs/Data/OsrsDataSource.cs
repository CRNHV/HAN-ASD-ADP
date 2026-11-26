namespace ADP.Osrs.Data;

/// <summary>
/// Where the external OSRS data comes from (pinned to fixed commits) and where it is stored on disk.
/// Nothing here is committed to the repository; everything is downloaded into a git-ignored data folder.
/// </summary>
public static class OsrsDataSource
{
    /// <summary>Skretzo's "Shortest Path" RuneLite plugin (BSD 2-Clause): collision map and transports.</summary>
    public const string ShortestPathCommit = "538fdf32d81ae085cde9dd268c82d25ad5736a40";

    public const string ShortestPathShortCommit = "538fdf3";

    public const string ShortestPathBaseUrl =
        "https://raw.githubusercontent.com/Skretzo/shortest-path/" + ShortestPathCommit + "/";

    public const string CollisionMapUrl = ShortestPathBaseUrl + "src/main/resources/collision-map.zip";

    public const string CollisionMapSha256 = "a19e2612376e17a55e7f8f6429c449bf21b69d281781f327ae508bcf6bdd5d4c";

    public const long CollisionMapSizeBytes = 1_632_719;

    public const string LicenseUrl = ShortestPathBaseUrl + "LICENSE";

    /// <summary>Explv's pre-rendered world map tiles.</summary>
    public const string TilesCommit = "1937ccfa4007345ef62f7694e773509deac8a1d7";

    public const string TilesShortCommit = "1937ccf";

    public const string TilesBaseUrl = "https://raw.githubusercontent.com/Explv/osrs_map_tiles/" + TilesCommit + "/";

    /// <summary>
    /// The transport files to load, without extension. Raw URLs cannot list a directory, so the list is fixed.
    /// seasonal_transports and teleport_restrictions are left out on purpose.
    /// </summary>
    public static readonly IReadOnlyList<string> TransportFiles = new[]
    {
        "agility_shortcuts",
        "boats",
        "canoes",
        "charter_ships",
        "fairy_rings",
        "gnome_gliders",
        "hot_air_balloons",
        "magic_carpets",
        "magic_mushtrees",
        "minecarts",
        "quetzal_whistle",
        "quetzals",
        "ships",
        "spirit_trees",
        "teleportation_boxes",
        "teleportation_items",
        "teleportation_levers",
        "teleportation_minigames",
        "teleportation_portals",
        "teleportation_portals_poh",
        "teleportation_spells",
        "teleportation_spells_home",
        "teleportation_spells_home_swapped",
        "teleportation_spells_swapped",
        "transports",
        "wilderness_obelisks",
    };

    public static string TransportUrl(string name) =>
        ShortestPathBaseUrl + "src/main/resources/transports/" + name + ".tsv";

    public static string TileUrl(int plane, int zoom, int x, int y) =>
        $"{TilesBaseUrl}{plane}/{zoom}/{x}/{y}.png";

    /// <summary><c>data/osrs/538fdf3</c></summary>
    public static string OsrsDir(string dataDir) => Path.Combine(dataDir, "osrs", ShortestPathShortCommit);

    public static string CollisionMapPath(string dataDir) => Path.Combine(OsrsDir(dataDir), "collision-map.zip");

    public static string TransportsDir(string dataDir) => Path.Combine(OsrsDir(dataDir), "transports");

    public static string TransportPath(string dataDir, string name) => Path.Combine(TransportsDir(dataDir), name + ".tsv");

    public static string LicensePath(string dataDir) => Path.Combine(OsrsDir(dataDir), "LICENSE");

    /// <summary><c>data/tiles/1937ccf</c></summary>
    public static string TilesDir(string dataDir) => Path.Combine(dataDir, "tiles", TilesShortCommit);

    /// <summary>
    /// <c>&lt;repo root&gt;/data</c>. The repo root is the nearest folder above the running program that contains
    /// a solution file or a .git folder; when there is none, the current directory is used.
    /// </summary>
    public static string FindDefaultDataDir()
    {
        foreach (var startDir in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            for (var dir = new DirectoryInfo(startDir); dir != null; dir = dir.Parent)
            {
                bool isRepoRoot = Directory.Exists(Path.Combine(dir.FullName, ".git"))
                    || File.Exists(Path.Combine(dir.FullName, ".git"))
                    || dir.EnumerateFiles("*.slnx").Any()
                    || dir.EnumerateFiles("*.sln").Any();

                if (isRepoRoot)
                {
                    return Path.Combine(dir.FullName, "data");
                }
            }
        }

        return Path.Combine(Directory.GetCurrentDirectory(), "data");
    }
}
