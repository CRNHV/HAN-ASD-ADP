using ADP.Lib.AdpPathfinding;

namespace ADP.Osrs.Search;

/// <summary>
/// Writes every search event to a <see cref="SearchEventLog"/> so the viewer can replay it, and aborts the search
/// with OperationCanceledException once the token is cancelled.
/// </summary>
public sealed class RecordingSearchListener : ISearchListener
{
    private const int DiscoveredCheckMask = 4096 - 1;

    private readonly SearchEventLog _log;
    private readonly CancellationToken _cancellationToken;
    private int _discoveredCount;

    public RecordingSearchListener(SearchEventLog log, CancellationToken cancellationToken)
    {
        this._log = log;
        this._cancellationToken = cancellationToken;
    }

    public void OnDiscovered(int node, int tentativeDistance)
    {
        // Checking the token on every call would be wasteful here: check every 4,096th.
        if ((++this._discoveredCount & DiscoveredCheckMask) == 0)
        {
            this._cancellationToken.ThrowIfCancellationRequested();
        }

        this._log.Append(new SearchEvent(SearchEvent.Discovered, node, tentativeDistance));
    }

    public void OnSettled(int node, int distance)
    {
        this._cancellationToken.ThrowIfCancellationRequested();

        this._log.Append(new SearchEvent(SearchEvent.Settled, node, distance));
    }
}
