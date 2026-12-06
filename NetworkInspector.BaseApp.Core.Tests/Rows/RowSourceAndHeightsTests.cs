// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Rows;

/// <summary>The row source over a growing store: notices, replace, reads.</summary>
public sealed class GrowingStoreRowSourceTests
{
    /// <summary>A hub for the sources.</summary>
    /// <returns>The hub.</returns>
    private static MessageHub _Hub() =>
        new(TimeProvider.System, TestLimits.Live(BaseAppLimits.MessagesEntries), TestLimits.Live(BaseAppLimits
            .MessagesTextSize), null);

    [Test, Property("Card", "TEST-LIST-GROW-CONSISTENT")]
    [Category("Slow")] // Slow by design: a real 10 ms notifier for 300 ms.
    public async Task NoticesPairCountAndGeneration()
    {
        GrowingStore<long> first = new();
        GrowingStore<long> second = new();
        GrowingStore<long>[] stores = [first, second];
        using GrowingStoreRowSource<long> source = new(first, TimeSpan.FromMilliseconds(10), _Hub());
        long[] lastCount = [0, 0];
        long badNotices = 0;
        long badReads = 0;
        long notices = 0;
        RowSourceChange latest = new(0, 0, false);
        Lock gate = new();
        source.Changed += (_, change) =>
        {
            _ = Interlocked.Increment(ref notices);
            lock (gate)
            {
                // Within one generation counts never fall, and a count never exceeds its generation's store.
                if (change.Count < lastCount[change.Generation] || change.Count > stores[change.Generation].Count)
                {
                    badNotices++;
                }

                lastCount[change.Generation] = change.Count;
                latest = change;
            }
        };

        using CancellationTokenSource stop = new();
        Task[] readers = [.. Enumerable.Range(0, 4).Select(seed => Task.Run(async () =>
        {
            Random random = new(seed);
            long[] buffer = new long[1_000];
            while (!stop.IsCancellationRequested)
            {
                RowSourceChange notice;
                lock (gate)
                {
                    notice = latest;
                }

                if (notice.Count == 0)
                {
                    await Task.Yield();
                    continue;
                }

                long start = random.NextInt64(notice.Count);
                int length = (int)Math.Min(buffer.Length, notice.Count - start);
                int read = await source.ReadAsync(start, buffer.AsMemory(0, length), CancellationToken.None);
                for (int k = 0; k < read; k++)
                {
                    if (buffer[k] != start + k || start + k >= notice.Count)
                    {
                        _ = Interlocked.Increment(ref badReads);
                    }
                }
            }
        }))];

        // The writer: about 1,000,000 rows per second for 300 ms, with a replace in the middle; both stores hold row i
        // = i.
        Stopwatch watch = Stopwatch.StartNew();
        GrowingStore<long> target = first;
        long written = 0;
        bool replaced = false;
        while (watch.ElapsedMilliseconds < 300)
        {
            long due = watch.ElapsedTicks * 1_000_000 / Stopwatch.Frequency;
            while (written < due)
            {
                target.Append(target.Count);
                written++;
            }

            if (!replaced && watch.ElapsedMilliseconds >= 150)
            {
                replaced = true;
                target = second;
                source.Replace(second);
            }

            Thread.Yield();
        }

        await stop.CancelAsync();
        await Task.WhenAll(readers);
        await Assert.That(badNotices).IsEqualTo(0);
        await Assert.That(badReads).IsEqualTo(0);
        await Assert.That(notices).IsGreaterThan(2);
        await Assert.That(source.Generation).IsEqualTo(1);
    }

    [Test]
    public async Task ReplaceRaisesNewGenerationAndTicksNotice()
    {
        ManualTimeProvider time = new();
        GrowingStore<int> store = new();
        using GrowingStoreRowSource<int> source = new(store, TimeSpan.FromMilliseconds(100), _Hub(), time);
        List<RowSourceChange> changes = [];
        source.Changed += (_, change) => changes.Add(change);
        store.AppendRange([1, 2, 3]);
        time.Advance(TimeSpan.FromMilliseconds(100));
        time.Advance(TimeSpan.FromMilliseconds(100));
        GrowingStore<int> other = new();
        other.Append(9);
        source.Replace(other);
        await Assert.That(changes).IsEquivalentTo([new RowSourceChange(3, 0, false), new RowSourceChange(1, 1, true)],
            CollectionOrdering.Matching);
        await Assert.That(source.Count).IsEqualTo(1);
    }

    [Test]
    public async Task NoticesDuringANoticeNeverOverlapAndTheNewestFollows()
    {
        // The first tick's handler blocks; meanwhile a second tick and a replace run on this thread. Neither may enter
        // a handler
        // while the first notice runs, and once it returns the raising thread delivers only the newest state: the
        // replace.
        ManualTimeProvider time = new();
        GrowingStore<int> store = new();
        using GrowingStoreRowSource<int> source = new(store, TimeSpan.FromMilliseconds(100), _Hub(), time);
        using ManualResetEventSlim inFirst = new();
        using ManualResetEventSlim releaseFirst = new();
        Lock gate = new();
        List<RowSourceChange> changes = [];
        int inside = 0;
        int overlaps = 0;
        source.Changed += (_, change) =>
        {
            if (Interlocked.Increment(ref inside) > 1)
            {
                _ = Interlocked.Increment(ref overlaps);
            }

            int seen;
            lock (gate)
            {
                changes.Add(change);
                seen = changes.Count;
            }

            if (seen == 1)
            {
                inFirst.Set();
                _ = releaseFirst.Wait(TimeSpan.FromSeconds(10));
            }

            _ = Interlocked.Decrement(ref inside);
        };

        store.AppendRange([1, 2, 3]);
        Task first = Task.Run(() => time.Advance(TimeSpan.FromMilliseconds(100)));
        await Assert.That(inFirst.Wait(TimeSpan.FromSeconds(10))).IsTrue();
        store.AppendRange([4, 5]);
        time.Advance(TimeSpan.FromMilliseconds(100));
        GrowingStore<int> other = new();
        other.Append(9);
        source.Replace(other);
        releaseFirst.Set();
        await first.WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(overlaps).IsEqualTo(0);
        await Assert.That(changes).IsEquivalentTo([new RowSourceChange(3, 0, false), new RowSourceChange(1, 1, true)],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task ReadAsyncCancelled()
    {
        using GrowingStoreRowSource<int> source = new(new GrowingStore<int>(), TimeSpan.FromSeconds(1), _Hub());
        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();
        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await source.ReadAsync(0, new int[1],
            cancelled.Token));
        await Assert.That(source.TryFind(1, out long row)).IsFalse();
        await Assert.That(row).IsEqualTo(-1);
    }

    [Test]
    public async Task ThrowingHandlerGivesOneErrorAndDisposeStopsNotices()
    {
        ManualTimeProvider time = new();
        MessageHub hub = _Hub();
        GrowingStore<int> store = new();
        GrowingStoreRowSource<int> source = new(store, TimeSpan.FromMilliseconds(100), hub, time);
        int calls = 0;
        source.Changed += static (_, _) => throw new InvalidOperationException("handler boom");
        source.Changed += (_, _) => calls++;
        for (int i = 0; i < 3; i++)
        {
            store.Append(i);
            time.Advance(TimeSpan.FromMilliseconds(100));
        }

        source.Dispose();
        store.Append(9);
        time.Advance(TimeSpan.FromMilliseconds(100));
        await Assert.That(calls).IsEqualTo(3);
        await Assert.That(hub.Read().Count(static entry => entry.Type == MessageType.Error)).IsEqualTo(1);
        await Assert.That(time.ArmedTimers).IsEqualTo(0);
    }
}

/// <summary>Rows of one height.</summary>
public sealed class FixedRowHeightsTests
{
    [Test]
    public async Task RoundTripFraction()
    {
        FixedRowHeights heights = new(20);
        ListPosition position = heights.FromScrollFraction(0.5, 1_000, 400);
        await Assert.That(position).IsEqualTo(new ListPosition(490, 0));
        await Assert.That(heights.ScrollFraction(position, 1_000, 400)).IsEqualTo(0.5);
    }

    [Test]
    public async Task EmptyCountAndTallViewport()
    {
        FixedRowHeights heights = new(20);
        await Assert.That(heights.FromScrollFraction(0.7, 0, 400)).IsEqualTo(new ListPosition(0, 0));
        await Assert.That(heights.FromScrollFraction(1, 5, 1_000)).IsEqualTo(new ListPosition(0, 0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => _ = new FixedRowHeights(0.5));
    }
}

/// <summary>Measured row heights: exact below the threshold, row / count above.</summary>
public sealed class MeasuredRowHeightsTests
{
    [Test, Property("Card", "TEST-LIST-ROW-HEIGHT-THRESHOLD")]
    public async Task ExactBelowThresholdAndRowCountAbove()
    {
        MeasuredRowHeights heights = new(20);
        double[] low = new double[50_000];
        double[] high = new double[50_001];
        Array.Fill(low, 20);
        Array.Fill(high, 40);
        heights.Report(0, low);
        heights.Report(50_000, high);

        ListPosition exact = heights.FromScrollFraction(0.5, MeasuredRowHeights.ExactThreshold, 1_000);
        await Assert.That(exact).IsEqualTo(new ListPosition(62_487, 20));
        await Assert.That(heights.ScrollFraction(exact, MeasuredRowHeights.ExactThreshold, 1_000)).IsEqualTo(0.5);
        ListPosition above = heights.FromScrollFraction(0.5, MeasuredRowHeights.ExactThreshold + 1, 1_000);
        await Assert.That(Math.Abs(above.Row - 50_000)).IsLessThanOrEqualTo(1);
    }

    [Test]
    public async Task UnmeasuredRowsUseAverage()
    {
        MeasuredRowHeights heights = new(20);
        await Assert.That(heights.FromScrollFraction(1, 100, 0)).IsEqualTo(new ListPosition(99, 20));
        heights.Report(0, [30, 30]);
        await Assert.That(heights.EstimatedHeight(50)).IsEqualTo(30);
        await Assert.That(heights.ScrollFraction(new ListPosition(2, 0), 10, 0)).IsEqualTo(0.2);
    }

    [Test]
    public async Task InvalidHeightsSkippedAndReportReplacesOldHeight()
    {
        MeasuredRowHeights heights = new(20);
        heights.Report(0, [double.NaN, 0, 200_000, 25]);
        await Assert.That(heights.Skipped).IsEqualTo(3);
        await Assert.That(heights.EstimatedHeight(3)).IsEqualTo(25);
        heights.Report(3, [35]);
        await Assert.That(heights.EstimatedHeight(3)).IsEqualTo(35);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => heights.Report(-1, [20]));
    }

    [Test]
    public async Task NaNFractionIsZero()
    {
        MeasuredRowHeights heights = new(20);
        await Assert.That(heights.FromScrollFraction(double.NaN, 100, 200)).IsEqualTo(new ListPosition(0, 0));
        await Assert.That(heights.FromScrollFraction(0.3, 0, 200)).IsEqualTo(new ListPosition(0, 0));
    }
}
