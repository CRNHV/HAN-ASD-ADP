namespace ADP.Osrs.Transports;

/// <summary>Which edges the OSRS graph gets on top of plain walking.</summary>
public enum TransportMode
{
    /// <summary>Walking only.</summary>
    WalkOnly,

    /// <summary>Walking plus the two-endpoint rows of transports.tsv that have no requirements (doors, stairs, ladders...).</summary>
    DoorsAndStairs,

    /// <summary>Walking plus every fixed and permutation transport of all files. Requirements are ignored.</summary>
    AllTransports,

    /// <summary><see cref="AllTransports"/> plus teleports that work from anywhere, through a hub node. Requirements are ignored.</summary>
    AllTransportsAndTeleports,
}
