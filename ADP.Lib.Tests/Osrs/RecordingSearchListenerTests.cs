using ADP.Osrs.Search;

namespace ADP.Lib.Tests.Osrs;

public class RecordingSearchListenerTests
{
    [Fact]
    public void EventsAreAppendedToTheLogInOrder()
    {
        var log = new SearchEventLog();
        var listener = new RecordingSearchListener(log, CancellationToken.None);

        listener.OnDiscovered(7, 3);
        listener.OnSettled(7, 3);
        listener.OnDiscovered(9, 4);

        Assert.Equal(3, log.Count);
        Assert.Equal((SearchEvent.Discovered, 7, 3), (log[0].Kind, log[0].Node, log[0].Distance));
        Assert.Equal((SearchEvent.Settled, 7, 3), (log[1].Kind, log[1].Node, log[1].Distance));
        Assert.Equal((SearchEvent.Discovered, 9, 4), (log[2].Kind, log[2].Node, log[2].Distance));
    }

    [Fact]
    public void OnSettledThrowsAfterCancellation()
    {
        var log = new SearchEventLog();
        using var cancellation = new CancellationTokenSource();
        var listener = new RecordingSearchListener(log, cancellation.Token);

        listener.OnSettled(1, 0);
        cancellation.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => listener.OnSettled(2, 1));
        Assert.Equal(1, log.Count);
    }

    [Fact]
    public void OnDiscoveredThrowsWithin4096CallsAfterCancellation()
    {
        var log = new SearchEventLog();
        using var cancellation = new CancellationTokenSource();
        var listener = new RecordingSearchListener(log, cancellation.Token);
        cancellation.Cancel();

        int calls = 0;
        Assert.ThrowsAny<OperationCanceledException>(() =>
        {
            for (int i = 0; i < 10_000; i++)
            {
                calls++;
                listener.OnDiscovered(i, i);
            }
        });

        Assert.Equal(4096, calls);
    }
}
