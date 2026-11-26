namespace ADP.Osrs.Search;

/// <summary>One step of a search, as reported through ISearchListener.</summary>
public readonly struct SearchEvent
{
    /// <summary>The node got a new, lower tentative distance.</summary>
    public const byte Discovered = 0;

    /// <summary>The node's distance is final.</summary>
    public const byte Settled = 1;

    public SearchEvent(byte kind, int node, int distance)
    {
        this.Kind = kind;
        this.Node = node;
        this.Distance = distance;
    }

    /// <summary><see cref="Discovered"/> or <see cref="Settled"/>.</summary>
    public byte Kind { get; }

    public int Node { get; }

    public int Distance { get; }
}
