using System.Globalization;
using ADP.Osrs.Collision;
using ADP.Osrs.Data;

namespace ADP.Osrs.Transports;

/// <summary>
/// Reads the transport TSV files of Skretzo's Shortest Path plugin (see docs/Transport-TSV-format.md in that repository).
/// </summary>
public static class TransportLoader
{
    /// <summary>The file whose requirement-free rows make up <see cref="TransportMode.DoorsAndStairs"/>.</summary>
    public const string DoorsAndStairsFile = "transports";

    private static readonly string[] RequirementColumns = { "Skills", "Items", "Quests", "Varbits", "VarPlayers" };

    private sealed record Row(WorldPoint? Origin, WorldPoint? Destination, int Cost, string Label, bool HasRequirements);

    /// <summary>
    /// Origin/destination pairs on the same plane that are at most this many tiles apart (Chebyshev) are not
    /// connected: you do not take a fairy ring to the ring you are standing on.
    /// </summary>
    public static int PermutationThreshold(string fileName) => fileName switch
    {
        "fairy_rings" => 6,
        "gnome_gliders" => 6,
        "hot_air_balloons" => 7,
        "magic_mushtrees" => 5,
        "quetzals" => 5,
        "spirit_trees" => 5,
        _ => 0,
    };

    /// <summary>Loads the 26 pinned transport files from a folder, in the order of <see cref="OsrsDataSource.TransportFiles"/>.</summary>
    public static IReadOnlyList<TransportFile> LoadAll(string transportsDir)
    {
        var files = new List<TransportFile>(OsrsDataSource.TransportFiles.Count);
        foreach (var name in OsrsDataSource.TransportFiles)
        {
            files.Add(LoadFile(Path.Combine(transportsDir, name + ".tsv")));
        }

        return files;
    }

    public static TransportFile LoadFile(string path)
    {
        return Parse(Path.GetFileNameWithoutExtension(path), File.ReadAllText(path));
    }

    /// <summary>Parses the content of one TSV file. <paramref name="fileName"/> is the name without extension.</summary>
    public static TransportFile Parse(string fileName, string content)
    {
        var rows = ParseRows(content);

        var fixedTransports = new List<Transport>();
        var origins = new List<Row>();
        var destinations = new List<Row>();

        foreach (var row in rows)
        {
            if (row.Origin != null && row.Destination != null)
            {
                fixedTransports.Add(new Transport(
                    TransportKind.Fixed, row.Origin, row.Destination.Value, row.Cost, row.Label, row.HasRequirements, fileName));
            }
            else if (row.Origin != null)
            {
                origins.Add(row);
            }
            else if (row.Destination != null)
            {
                destinations.Add(row);
            }
        }

        var permutations = new List<Transport>();
        var anywhereTeleports = new List<Transport>();

        if (origins.Count > 0)
        {
            int threshold = PermutationThreshold(fileName);

            foreach (var origin in origins)
            {
                foreach (var destination in destinations)
                {
                    var from = origin.Origin!.Value;
                    var to = destination.Destination!.Value;

                    if (from == to)
                    {
                        continue;
                    }

                    if (from.Plane == to.Plane
                        && Math.Max(Math.Abs(from.X - to.X), Math.Abs(from.Y - to.Y)) <= threshold)
                    {
                        continue;
                    }

                    permutations.Add(new Transport(
                        TransportKind.Permutation,
                        from,
                        to,
                        Math.Max(1, Math.Max(origin.Cost, destination.Cost)),
                        CombineLabels(origin.Label, destination.Label),
                        origin.HasRequirements || destination.HasRequirements,
                        fileName));
                }
            }
        }
        else
        {
            foreach (var destination in destinations)
            {
                anywhereTeleports.Add(new Transport(
                    TransportKind.AnywhereTeleport,
                    null,
                    destination.Destination!.Value,
                    destination.Cost,
                    destination.Label,
                    destination.HasRequirements,
                    fileName));
            }
        }

        return new TransportFile(fileName, fixedTransports, permutations, anywhereTeleports);
    }

    /// <summary>The fixed and permutation transports that <paramref name="mode"/> adds on top of walking, in file order.</summary>
    public static IEnumerable<Transport> EdgesFor(IReadOnlyList<TransportFile> files, TransportMode mode)
    {
        if (mode == TransportMode.WalkOnly)
        {
            yield break;
        }

        foreach (var file in files)
        {
            if (mode == TransportMode.DoorsAndStairs)
            {
                if (file.Name != DoorsAndStairsFile)
                {
                    continue;
                }

                foreach (var transport in file.Fixed)
                {
                    if (!transport.HasRequirements)
                    {
                        yield return transport;
                    }
                }

                continue;
            }

            foreach (var transport in file.Fixed)
            {
                yield return transport;
            }

            foreach (var transport in file.Permutations)
            {
                yield return transport;
            }
        }
    }

    private static List<Row> ParseRows(string content)
    {
        var rows = new List<Row>();
        using var reader = new StringReader(content);

        // The first line is the header: strip a leading '#' and one optional space, then split on tab.
        string? headerLine = reader.ReadLine();
        if (headerLine == null)
        {
            return rows;
        }

        if (headerLine.StartsWith('#'))
        {
            headerLine = headerLine.Substring(1);
            if (headerLine.StartsWith(' '))
            {
                headerLine = headerLine.Substring(1);
            }
        }

        // Columns are found by name, because their order differs per file.
        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var headers = headerLine.Split('\t');
        for (int i = 0; i < headers.Length; i++)
        {
            columns.TryAdd(headers[i].Trim(), i);
        }

        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
            {
                continue;
            }

            var fields = line.Split('\t');

            string Field(string column) =>
                columns.TryGetValue(column, out int index) && index < fields.Length ? fields[index].Trim() : string.Empty;

            WorldPoint? origin = WorldPoint.TryParse(Field("Origin"), out var parsedOrigin) ? parsedOrigin : null;
            WorldPoint? destination = WorldPoint.TryParse(Field("Destination"), out var parsedDestination) ? parsedDestination : null;

            bool hasRequirements = false;
            foreach (var column in RequirementColumns)
            {
                if (Field(column).Length > 0)
                {
                    hasRequirements = true;
                    break;
                }
            }

            // Cost = max(1, Duration); an empty or unparsable duration counts as 1.
            int cost = int.TryParse(Field("Duration"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int duration)
                ? Math.Max(1, duration)
                : 1;

            string label = Field("Display info");
            if (label.Length == 0)
            {
                label = StripObjectId(Field("menuOption menuTarget objectID"));
            }

            rows.Add(new Row(origin, destination, cost, label, hasRequirements));
        }

        return rows;
    }

    /// <summary>"Open Door 9398" → "Open Door".</summary>
    private static string StripObjectId(string menu)
    {
        int lastSpace = menu.LastIndexOf(' ');
        if (lastSpace < 0)
        {
            return menu.Length > 0 && menu.All(char.IsAsciiDigit) ? string.Empty : menu;
        }

        var tail = menu.AsSpan(lastSpace + 1);
        if (tail.Length == 0)
        {
            return menu.TrimEnd();
        }

        foreach (char c in tail)
        {
            if (!char.IsAsciiDigit(c))
            {
                return menu;
            }
        }

        return menu.Substring(0, lastSpace).TrimEnd();
    }

    private static string CombineLabels(string origin, string destination)
    {
        if (origin.Length == 0)
        {
            return destination;
        }

        return destination.Length == 0 ? origin : origin + " -> " + destination;
    }
}
