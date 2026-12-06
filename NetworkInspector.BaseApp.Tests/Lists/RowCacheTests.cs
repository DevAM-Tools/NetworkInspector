// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Lists;

/// <summary>The row cache: read-ahead, the parallel bound, stale reads, failures that split, retry, and
/// dispose.</summary>
public sealed class RowCacheTests
{
    [Test, Property("Card", "TEST-LIST-SOURCE-CURRENT")]
    public async Task ReplaceDropsOldRowsCancelsTheLeftRangeAndReadsAgain()
    {
        GatedSource source = new(10_000) { GenerationNow = 1 };
        using RowCache<long> cache = new(source, ListLimits.Reads(4), static () => { }, new RecordingLogger());
        cache.Cover(0, 100, 0, 30, source.CountNow, 1);
        cache.Pump();
        GatedRead[] generationOne = [.. source.Waiting];

        // The source replaces all rows (generation 2) and the view jumps to row 5,000.
        source.GenerationNow = 2;
        source.ValueOffset = 1_000_000;
        cache.Cover(4_950, 150, 5_000, 30, source.CountNow, 2);
        cache.Pump();
        bool cancelled = Array.TrueForAll(generationOne, static read => read.Token.IsCancellationRequested);
        source.OpenAll();
        RowSlot afterGate = cache.State(0);

        // Back at rows 0 to 99: only a new read of generation 2 serves them.
        int startedBefore = source.Started.Count;
        cache.Cover(0, 100, 0, 30, source.CountNow, 2);
        cache.Pump();
        GatedRead fresh = source.Waiting.First(static read => read.First == 0);
        source.OpenAll();

        await Assert.That(generationOne.Length).IsGreaterThan(0);
        await Assert.That(cancelled).IsTrue();
        await Assert.That(afterGate).IsEqualTo(RowSlot.Missing);
        await Assert.That(source.Started.IndexOf(fresh)).IsGreaterThanOrEqualTo(startedBefore);
        await Assert.That(cache.State(0)).IsEqualTo(RowSlot.Ready);
        await Assert.That(cache.Item(0)).IsEqualTo(1_000_000);
        await Assert.That(cache.Item(99)).IsEqualTo(1_000_099);
    }

    [Test, Property("Card", "TEST-LIST-LIMIT-READS")]
    public async Task TheParallelBoundHoldsAtFourOneAndOff()
    {
        (int running, int afterOne) four = await _BoundAsync(new LimitWriter(BaseAppLimits.UiListReadsParallel).Limit);
        (int running, int afterOne) one = await _BoundAsync(ListLimits.Reads(1));
        (int running, int afterOne) off = await _BoundAsync(ListLimits.Reads(null));
        bool parsed = BaseAppLimits.UiListReadsParallel.TryParse("65", out _, out string? problem);

        await Assert.That(four).IsEqualTo((4, 4));
        await Assert.That(one).IsEqualTo((1, 1));
        await Assert.That(off).IsEqualTo((8, 7));
        await Assert.That(parsed).IsFalse();
        await Assert.That(problem).Contains("64");
    }

    [Test]
    public async Task ViewOfRows1000To1050ReadsBeforeAndAfter()
    {
        ComputedSource source = new(10_000);
        using RowCache<long> cache = new(source, ListLimits.Reads(null), static () => { }, new RecordingLogger());
        cache.Cover(950, 150, 1_000, 50, source.CountNow, 0);
        cache.Pump();

        await Assert.That(source.Reads[0].First).IsEqualTo(1_000);
        await Assert.That(source.Reads.Min(static read => read.First)).IsEqualTo(950);
        await Assert.That(source.Reads.Max(static read => read.First + read.Length)).IsEqualTo(1_100);
        await Assert.That(cache.State(960)).IsEqualTo(RowSlot.Ready);
        await Assert.That(cache.State(1_090)).IsEqualTo(RowSlot.Ready);
    }

    [Test]
    public async Task FailedBlockSplitsUntilSingleRows()
    {
        ComputedSource source = new(1_000) { Failing = (100, 109) };
        using RowCache<long> cache = _Covered(source, 0, 256);

        await Assert.That(Enumerable.Range(100, 10).All(row => cache.State(row) == RowSlot.Failed)).IsTrue();
        await Assert.That(cache.State(99)).IsEqualTo(RowSlot.Ready);
        await Assert.That(cache.State(110)).IsEqualTo(RowSlot.Ready);
        await Assert.That(cache.Reason(105)).IsEqualTo("disk gone");
    }

    [Test]
    public async Task WrongRowCountMarksRowsFailed()
    {
        ComputedSource fewer = new(1_000) { WrongCount = 3 };
        using RowCache<long> cache = _Covered(fewer, 0, 64);
        ComputedSource more = new(1_000) { WrongCount = 1_000 };
        using RowCache<long> other = _Covered(more, 0, 64);

        await Assert.That(cache.State(2)).IsEqualTo(RowSlot.Ready);
        await Assert.That(cache.State(3)).IsEqualTo(RowSlot.Failed);
        await Assert.That(cache.Reason(3)).IsEqualTo(RowCache<long>.WrongRowCount);
        await Assert.That(other.State(0)).IsEqualTo(RowSlot.Failed);
    }

    [Test]
    public async Task HostileExceptionMessageBecomesTypeName()
    {
        RecordingLogger logger = new();
        ComputedSource source = new(1_000) { Hostile = true };
        using RowCache<long> cache = new(source, ListLimits.Reads(null), static () => { }, logger);
        cache.Cover(0, 4, 0, 4, source.CountNow, 0);
        cache.Pump();

        await Assert.That(cache.Reason(0)).IsEqualTo(nameof(HostileException));
        await Assert.That(logger.Entries.Count(static entry => entry.Id == 2102)).IsEqualTo(1);
    }

    [Test]
    public async Task RetryReadsFailedRowAgain()
    {
        ComputedSource source = new(1_000) { Failing = (100, 109) };
        using RowCache<long> cache = _Covered(source, 0, 256);
        source.Failing = null;
        cache.Retry(100);

        await Assert.That(Enumerable.Range(100, 10).All(row => cache.State(row) == RowSlot.Ready)).IsTrue();
        await Assert.That(cache.Item(105)).IsEqualTo(105);
    }

    [Test]
    public async Task CancelledReadCompletesNothing()
    {
        GatedSource source = new(10_000);
        int completed = 0;
        using RowCache<long> cache = new(source, ListLimits.Reads(4), () => completed++, new RecordingLogger());
        cache.Cover(0, 64, 0, 30, source.CountNow, 0);
        cache.Pump();
        GatedRead read = source.Waiting[0];
        cache.Cover(5_000, 64, 5_000, 30, source.CountNow, 0);
        bool cancelled = read.Token.IsCancellationRequested;
        source.Open(read);

        // The cancelled read wrote nothing; its end started the read of the covered rows instead.
        await Assert.That(cancelled).IsTrue();
        await Assert.That(cache.State(0)).IsEqualTo(RowSlot.Missing);
        await Assert.That(cache.Running).IsEqualTo(1);
        await Assert.That(source.Waiting[0].First).IsEqualTo(5_000);
        await Assert.That(completed).IsEqualTo(1);
    }

    [Test]
    public async Task ACancelledReadFreesItsSlotUpToAsManyAgain()
    {
        GatedSource source = new(10_000);
        using RowCache<long> cache = new(source, ListLimits.Reads(1), static () => { }, new RecordingLogger());
        cache.Cover(0, 64, 0, 30, source.CountNow, 0);
        cache.Pump();

        // The first read is cancelled by the scroll and still runs: the rows on screen start at once.
        cache.Cover(5_000, 64, 5_000, 30, source.CountNow, 0);
        cache.Pump();
        int afterFirstScroll = source.Waiting.Count;

        // A second scroll: one cancelled and one live read already make as many again as the bound, so nothing new
        // starts.
        cache.Cover(9_000, 64, 9_000, 30, source.CountNow, 0);
        cache.Pump();
        int afterSecondScroll = source.Waiting.Count;
        source.OpenAll();

        await Assert.That(afterFirstScroll).IsEqualTo(2);
        await Assert.That(afterSecondScroll).IsEqualTo(2);
    }

    [Test]
    public async Task DisposeStopsCompletions()
    {
        GatedSource source = new(10_000);
        int completed = 0;
        RowCache<long> cache = new(source, ListLimits.Reads(4), () => completed++, new RecordingLogger());
        cache.Cover(0, 64, 0, 30, source.CountNow, 0);
        cache.Pump();
        cache.Dispose();
        source.OpenAll();

        await Assert.That(completed).IsEqualTo(0);
        await Assert.That(cache.State(0)).IsEqualTo(RowSlot.Missing);
    }

    [Test]
    public async Task ReferenceBuffersAreClearedOnReturn()
    {
        TextSource source = new();
        using RowCache<string> cache = new(source, ListLimits.Reads(null), static () => { }, new RecordingLogger());
        cache.Cover(0, 8, 0, 8, 8, 0);
        cache.Pump();

        await Assert.That(cache.Item(3)).IsEqualTo("row 3");
        await Assert.That(source.Buffers.Count).IsGreaterThan(0);
        await Assert.That(source.Buffers.TrueForAll(static buffer => Array.TrueForAll(buffer, static text =>
            text is null))).IsTrue();
    }

    [Test]
    public async Task CoverNamesTheKeptRowsClampedToCountAndCapacityAndIsEmptyAfterClear()
    {
        ComputedSource source = new(10_000);
        using RowCache<long> cache = _Covered(source, 9_990, 100);
        (long First, int Length) atEnd = (cache.CoverFirst, cache.CoverLength);
        cache.Cover(100, RowCache<long>.Capacity + 1, 100, 30, source.CountNow, 0);
        (long First, int Length) wide = (cache.CoverFirst, cache.CoverLength);

        cache.Clear();

        await Assert.That(atEnd).IsEqualTo((9_990L, 10));
        await Assert.That(wide).IsEqualTo((100L, RowCache<long>.Capacity));
        await Assert.That(cache.CoverLength).IsEqualTo(0);
    }

    /// <summary>A cache over a synchronous source that covered and read [first, first + length).</summary>
    /// <param name="source">The source.</param>
    /// <param name="first">The first row.</param>
    /// <param name="length">The rows.</param>
    /// <returns>The cache.</returns>
    private static RowCache<long> _Covered(ComputedSource source, long first, int length)
    {
        RowCache<long> cache = new(source, ListLimits.Reads(null), static () => { }, new RecordingLogger());
        cache.Cover(first, length, first, length, source.CountNow, 0);
        cache.Pump();
        return cache;
    }

    /// <summary>Covers 8 blocks over a gated source and counts the reads running, then after one read ended.</summary>
    /// <param name="bound">The live bound.</param>
    /// <returns>The running reads before and after one ended.</returns>
    private static Task<(int Running, int AfterOne)> _BoundAsync(Limit bound)
    {
        GatedSource source = new(10_000);
        using RowCache<long> cache = new(source, bound, static () => { }, new RecordingLogger());
        cache.Cover(0, 8 * RowCache<long>.BlockRows, 0, 30, source.CountNow, 0);
        cache.Pump();
        int running = source.Waiting.Count;
        source.Open(source.Waiting[0]);
        return Task.FromResult((running, source.Waiting.Count));
    }

    /// <summary>A synchronous source of strings that keeps every buffer it was handed.</summary>
    private sealed class TextSource : RowSource<string>
    {
        /// <summary>Creates the source of 8 rows.</summary>
        internal TextSource()
            : base(new RecordingSink())
        {
        }

        /// <summary>The arrays behind the handed buffers.</summary>
        internal List<string[]> Buffers { get; } = [];

        /// <inheritdoc/>
        public override long Count => 8;

        /// <inheritdoc/>
        public override long Generation => 0;

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(long first, Memory<string> buffer, CancellationToken cancellationToken)
        {
            if (MemoryMarshal.TryGetArray<string>(buffer, out ArraySegment<string> segment))
            {
                Buffers.Add(segment.Array!);
            }

            Span<string> rows = buffer.Span;
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = Invariant($"row {first + i}");
            }

            return ValueTask.FromResult(rows.Length);
        }
    }
}

/// <summary>The hand-over of source notices from any thread to the circuit.</summary>
public sealed class PendingChangeTests
{
    [Test]
    public async Task PostMergesAndOnlyTheFirstPostsAnApply()
    {
        PendingChange pending = new();
        bool first = pending.Post(new RowSourceChange(10, 0, false));
        bool second = pending.Post(new RowSourceChange(20, 0, false));
        bool taken = pending.TryTake(out RowSourceChange change);
        bool third = pending.Post(new RowSourceChange(30, 0, false));

        await Assert.That(first).IsTrue();
        await Assert.That(second).IsFalse();
        await Assert.That(taken).IsTrue();
        await Assert.That(change.Count).IsEqualTo(20);
        await Assert.That(third).IsTrue();
    }

    [Test]
    public async Task ReplacedFlagSurvivesLaterGrowth()
    {
        PendingChange pending = new();
        _ = pending.Post(new RowSourceChange(10, 1, true));
        _ = pending.Post(new RowSourceChange(20, 1, false));
        _ = pending.Post(new RowSourceChange(5, 0, false));
        _ = pending.TryTake(out RowSourceChange change);

        await Assert.That(change).IsEqualTo(new RowSourceChange(20, 1, true));
    }

    [Test]
    public async Task TryTakeClearsPending()
    {
        PendingChange pending = new();
        _ = pending.Post(new RowSourceChange(10, 0, false));
        _ = pending.TryTake(out _);

        await Assert.That(pending.TryTake(out _)).IsFalse();
    }

    [Test]
    public async Task ConcurrentNoticesNeverTear()
    {
        PendingChange pending = new();
        using CancellationTokenSource done = new();
        int torn = 0;
        int taken = 0;
        Task taker = Task.Run(() =>
        {
            // Read the stop flag before the take: a take that finds nothing after the writers ended ends the loop, so
            // the last
            // notice is always checked, even when this task starts after every writer finished.
            while (true)
            {
                bool finished = done.IsCancellationRequested;
                if (pending.TryTake(out RowSourceChange change))
                {
                    taken++;
                    if (change.Count != change.Generation * 1_000)
                    {
                        _ = Interlocked.Increment(ref torn);
                    }
                }
                else if (finished)
                {
                    break;
                }
            }
        });
        Task[] writers = [.. Enumerable.Range(0, 8).Select(thread => Task.Run(() =>
        {
            for (long i = 0; i < 10_000; i++)
            {
                long generation = (thread * 10_000L) + i;
                _ = pending.Post(new RowSourceChange(generation * 1_000, generation, false));
            }
        }))];
        await Task.WhenAll(writers);
        await done.CancelAsync();
        await taker;

        await Assert.That(torn).IsEqualTo(0);
        await Assert.That(taken).IsGreaterThan(0);
    }
}
