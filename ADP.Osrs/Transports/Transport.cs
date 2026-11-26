using ADP.Osrs.Collision;

namespace ADP.Osrs.Transports;

public enum TransportKind
{
    /// <summary>A row with both an origin and a destination.</summary>
    Fixed,

    /// <summary>An origin-only row combined with a destination-only row of the same file (fairy rings, spirit trees...).</summary>
    Permutation,

    /// <summary>A destination-only row in a file without origin-only rows: a teleport that works from any tile.</summary>
    AnywhereTeleport,
}

/// <summary>
/// One directed transport. <see cref="Origin"/> is null for <see cref="TransportKind.AnywhereTeleport"/>.
/// <see cref="Cost"/> is in game ticks and is at least 1.
/// </summary>
public sealed record Transport(
    TransportKind Kind,
    WorldPoint? Origin,
    WorldPoint Destination,
    int Cost,
    string Label,
    bool HasRequirements,
    string File);

/// <summary>Everything parsed from one transport TSV file.</summary>
public sealed class TransportFile
{
    public TransportFile(
        string name,
        IReadOnlyList<Transport> fixedTransports,
        IReadOnlyList<Transport> permutations,
        IReadOnlyList<Transport> anywhereTeleports)
    {
        this.Name = name;
        this.Fixed = fixedTransports;
        this.Permutations = permutations;
        this.AnywhereTeleports = anywhereTeleports;
    }

    /// <summary>File name without extension, e.g. <c>fairy_rings</c>.</summary>
    public string Name { get; }

    /// <summary>Rows with both endpoints, in file order.</summary>
    public IReadOnlyList<Transport> Fixed { get; }

    /// <summary>Every origin-only row × every destination-only row, minus pairs that are too close together.</summary>
    public IReadOnlyList<Transport> Permutations { get; }

    /// <summary>Destination-only rows of a file that has no origin-only rows, in file order.</summary>
    public IReadOnlyList<Transport> AnywhereTeleports { get; }
}
