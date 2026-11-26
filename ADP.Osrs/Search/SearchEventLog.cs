namespace ADP.Osrs.Search;

/// <summary>
/// An append-only log of search events for exactly one writer thread (the search) and one reader thread (the viewer).
///
/// Events are stored in fixed-size chunks, so appending never moves existing events. The writer publishes the new
/// count with a volatile write after storing an event; the reader only reads below the count it has seen.
/// Appending allocates once per <see cref="ChunkSize"/> events, never per event.
/// </summary>
public sealed class SearchEventLog
{
    public const int ChunkSize = 1 << ChunkShift;

    private const int ChunkShift = 16;
    private const int ChunkMask = ChunkSize - 1;
    private const int MaxChunks = 1 << 14;

    /// <summary>The chunk table has a fixed size, so the reader never sees it being replaced.</summary>
    private readonly SearchEvent[]?[] _chunks = new SearchEvent[]?[MaxChunks];

    private SearchEvent[]? _writeChunk;
    private long _writeCount;
    private long _count;

    /// <summary>The most events one log can hold (about a billion).</summary>
    public static long Capacity => (long)MaxChunks * ChunkSize;

    /// <summary>Number of events that are safe to read.</summary>
    public long Count => Volatile.Read(ref this._count);

    /// <summary>Appends an event. Only the single writer thread may call this.</summary>
    public void Append(SearchEvent searchEvent)
    {
        long index = this._writeCount;
        int offset = (int)(index & ChunkMask);

        if (offset == 0)
        {
            long chunkIndex = index >> ChunkShift;
            if (chunkIndex >= MaxChunks)
            {
                throw new InvalidOperationException($"The search event log is full ({Capacity:N0} events).");
            }

            this._writeChunk = new SearchEvent[ChunkSize];
            this._chunks[chunkIndex] = this._writeChunk;
        }

        this._writeChunk![offset] = searchEvent;
        this._writeCount = index + 1;
        Volatile.Write(ref this._count, index + 1);
    }

    /// <summary>The event at <paramref name="index"/>, which must be below a <see cref="Count"/> the reader has seen.</summary>
    public SearchEvent this[long index] => this._chunks[index >> ChunkShift]![index & ChunkMask];

    /// <summary>
    /// A run of events starting at <paramref name="start"/>: at most <paramref name="maxCount"/> events, never past
    /// <see cref="Count"/> and never across a chunk boundary (so it can be shorter than asked; call again for the rest).
    /// </summary>
    public ReadOnlySpan<SearchEvent> Read(long start, int maxCount)
    {
        long available = this.Count - start;
        if (available <= 0 || maxCount <= 0)
        {
            return ReadOnlySpan<SearchEvent>.Empty;
        }

        int offset = (int)(start & ChunkMask);
        int length = (int)Math.Min(Math.Min(available, maxCount), ChunkSize - offset);
        return new ReadOnlySpan<SearchEvent>(this._chunks[start >> ChunkShift], offset, length);
    }
}
