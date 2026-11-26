using ADP.Osrs.Search;

namespace ADP.Lib.Tests.Osrs;

public class SearchEventLogTests
{
    [Fact]
    public void EmptyLogHasNothingToRead()
    {
        var log = new SearchEventLog();

        Assert.Equal(0, log.Count);
        Assert.True(log.Read(0, 100).IsEmpty);
    }

    [Fact]
    public void EventsComeBackInOrderAcrossChunkBoundaries()
    {
        var log = new SearchEventLog();
        int total = SearchEventLog.ChunkSize * 2 + 123;

        for (int i = 0; i < total; i++)
        {
            log.Append(new SearchEvent(i % 2 == 0 ? SearchEvent.Discovered : SearchEvent.Settled, i, i * 2));
        }

        Assert.Equal(total, log.Count);
        Assert.Equal(SearchEventLog.ChunkSize, log[SearchEventLog.ChunkSize].Node);
        Assert.Equal(SearchEvent.Settled, log[1].Kind);
        Assert.Equal(2 * (total - 1), log[total - 1].Distance);

        // A read never crosses a chunk boundary and never goes past Count.
        Assert.Equal(10, log.Read(SearchEventLog.ChunkSize - 10, 100).Length);
        Assert.Equal(123, log.Read(SearchEventLog.ChunkSize * 2, 1000).Length);
        Assert.True(log.Read(total, 10).IsEmpty);

        long position = 0;
        while (position < total)
        {
            var events = log.Read(position, 5000);
            Assert.False(events.IsEmpty);

            foreach (var searchEvent in events)
            {
                Assert.Equal(position, searchEvent.Node);
                position++;
            }
        }
    }

    [Fact]
    public void OneProducerAndOneConsumerSeeEveryEventExactlyOnceAndInOrder()
    {
        const int total = 1_000_000;
        var log = new SearchEventLog();
        Exception? producerError = null;

        var producer = new Thread(() =>
        {
            try
            {
                for (int i = 0; i < total; i++)
                {
                    log.Append(new SearchEvent(i % 3 == 0 ? SearchEvent.Settled : SearchEvent.Discovered, i, i ^ 0x5A5A));
                }
            }
            catch (Exception exception)
            {
                producerError = exception;
            }
        });

        producer.Start();

        long consumed = 0;
        string? mismatch = null;
        var deadline = DateTime.UtcNow.AddSeconds(60);

        while (consumed < total && mismatch == null && DateTime.UtcNow < deadline)
        {
            var events = log.Read(consumed, 4096);
            if (events.IsEmpty)
            {
                Thread.Yield();
                continue;
            }

            foreach (var searchEvent in events)
            {
                int expected = (int)consumed;
                byte expectedKind = expected % 3 == 0 ? SearchEvent.Settled : SearchEvent.Discovered;

                if (searchEvent.Node != expected || searchEvent.Distance != (expected ^ 0x5A5A) || searchEvent.Kind != expectedKind)
                {
                    mismatch = $"Event {consumed}: got node {searchEvent.Node}, distance {searchEvent.Distance}, kind {searchEvent.Kind}.";
                    break;
                }

                consumed++;
            }
        }

        producer.Join();

        Assert.Null(producerError);
        Assert.Null(mismatch);
        Assert.Equal(total, consumed);
        Assert.Equal(total, log.Count);
        Assert.True(log.Read(total, 10).IsEmpty);
    }
}
