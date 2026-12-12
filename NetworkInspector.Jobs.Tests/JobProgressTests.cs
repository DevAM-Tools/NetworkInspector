// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs.Tests;

/// <summary>
/// The progress of a job: one writer, consistent reads, no allocation per report, and the fraction and rate rules. The
/// progress
/// has no public constructor, so every test reaches it through a job's context.
/// </summary>
internal sealed class JobProgressTests
{
    #region Concurrent reports

    [Test, Property("Card", "TEST-JOBS-PROGRESS")]
    public async Task AMillionCountsReadConsistentlyWithARateAndNoAllocation()
    {
        ManualTimeProvider time = new();
        await using JobManager jobs = new(time, new LimitWriter(JobsLimits.EndedKept).Limit);
        const long total = 1_000_000;
        const int rounds = 10;
        long[] allocated = new long[rounds];

        // The work reports a million rows in ten rounds and measures its own allocation per round; at the end it moves
        // the
        // fake clock by 4 s, so the rate is exactly 250,000 rows per second.
        BlockingJobWork work = context =>
        {
            context.Progress.SetCount(0, total);
            for (int round = 0; round < rounds; round++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int item = 0; item < total / rounds; item++)
                {
                    context.Progress.AddCount(1);
                }

                allocated[round] = GC.GetAllocatedBytesForCurrentThread() - before;
            }

            time.Advance(TimeSpan.FromSeconds(4));
        };

        // A reader thread reads through the manager's list, as an application does, while the work writes; a count that
        // goes
        // back would be a torn or stale snapshot.
        StrongBox<bool> stop = new(false);
        StrongBox<bool> wentBack = new(false);
        Thread reader = new(() =>
        {
            long previous = -1;
            while (!Volatile.Read(ref stop.Value))
            {
                if (jobs.TryRead(new JobId(1), out JobSnapshot? snapshot))
                {
                    long count = snapshot.Progress.Count;
                    if (count < previous)
                    {
                        Volatile.Write(ref wentBack.Value, true);
                    }

                    previous = count;
                }
            }
        })
        { IsBackground = true };
        reader.Start();
        _ = jobs.TryStartBlocking(new JobRequest("Rows", "", "test.rows", "Tests", "rows"), work, out JobHandle? job, out _);
        await job!.Completion;
        Volatile.Write(ref stop.Value, true);
        reader.Join();

        JobProgressSnapshot last = job.Read().Progress;
        await Assert.That(Volatile.Read(ref wentBack.Value)).IsFalse();
        await Assert.That(last.Count).IsEqualTo(total);
        await Assert.That(last.Fraction).IsEqualTo(1.0);
        await Assert.That(last.RatePerSecond).IsEqualTo(250_000.0);
        await Assert.That(allocated.Min()).IsEqualTo(0L);
    }

    #endregion

    #region Fraction

    [Test]
    public async Task SetFractionClampsAndIgnoresNaN()
    {
        await using JobManager jobs = new(TimeProvider.System, new LimitWriter(JobsLimits.EndedKept).Limit);
        using HeldJob held = await HeldJob.StartAsync(jobs);
        JobProgress progress = held.Context.Progress;

        progress.SetFraction(-0.5);
        double? low = progress.Read().Fraction;
        progress.SetFraction(1.5);
        double? high = progress.Read().Fraction;
        progress.SetFraction(double.NaN);
        double? afterNaN = progress.Read().Fraction;
        await held.ReleaseAsync();

        await Assert.That(low).IsEqualTo(0.0);
        await Assert.That(high).IsEqualTo(1.0);
        await Assert.That(afterNaN).IsEqualTo(1.0);
    }

    [Test]
    public async Task TheFractionComesFromCountAndTotal()
    {
        await using JobManager jobs = new(TimeProvider.System, new LimitWriter(JobsLimits.EndedKept).Limit);
        using HeldJob held = await HeldJob.StartAsync(jobs);
        JobProgress progress = held.Context.Progress;

        progress.SetFraction(0.9);
        progress.SetCount(25, 100);
        JobProgressSnapshot snapshot = progress.Read();
        await held.ReleaseAsync();

        await Assert.That(snapshot.Fraction).IsEqualTo(0.25);
        await Assert.That(snapshot.Count).IsEqualTo(25L);
        await Assert.That(snapshot.Total).IsEqualTo(100L);
    }

    [Test]
    public async Task ClockStartingAtLongMinValueTracksElapsedAndFreezesAfterEnd()
    {
        MinTimestampTimeProvider clock = new();
        await using JobManager jobs = new(clock, new LimitWriter(JobsLimits.EndedKept).Limit);
        using HeldJob held = await HeldJob.StartAsync(jobs);
        JobProgress progress = held.Context.Progress;
        progress.SetCount(10, 100);

        // Advance one second from long.MinValue and verify positive elapsed time and rate.
        clock.AdvanceTicks(clock.TimestampFrequency);
        JobSnapshot running = held.Handle.Read();
        await Assert.That(running.Elapsed).IsEqualTo(TimeSpan.FromSeconds(1));
        await Assert.That(running.Progress.RatePerSecond).IsEqualTo(10.0);

        // Complete a second job while the clock is still at long.MinValue and verify post-end writes are ignored.
        await held.ReleaseAsync();

        MinTimestampTimeProvider frozenClock = new();
        await using JobManager frozenJobs = new(frozenClock, new LimitWriter(JobsLimits.EndedKept).Limit);
        JobProgress? captured = null;
        _ = frozenJobs.TryStart(new JobRequest("AtMin", "", "test.min", "Tests"), ctx =>
        {
            captured = ctx.Progress;
            ctx.Progress.SetCount(5, 10);
            ctx.Progress.SetStatus("final");
            return ValueTask.CompletedTask;
        }, out JobHandle? handle, out _);
        await handle!.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        captured!.SetCount(99, 100);
        captured.SetStatus("after-end");
        captured.SetFraction(0.99);
        captured.AddCount(50);

        JobProgressSnapshot finalSnapshot = captured.Read();
        await Assert.That(finalSnapshot.Count).IsEqualTo(5L);
        await Assert.That(finalSnapshot.Total).IsEqualTo(10L);
        await Assert.That(finalSnapshot.Status).IsEqualTo("final");
    }

    /// <summary>Deterministic <see cref="TimeProvider"/> starting at <see cref="long.MinValue"/>.</summary>
    private sealed class MinTimestampTimeProvider : TimeProvider
    {
        private long _Timestamp = long.MinValue;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Volatile.Read(ref _Timestamp);
        public void AdvanceTicks(long delta) => _ = Interlocked.Add(ref _Timestamp, delta);
    }

    [Test]
    public async Task AnUnknownTotalLeavesTheExplicitFraction()
    {
        await using JobManager jobs = new(TimeProvider.System, new LimitWriter(JobsLimits.EndedKept).Limit);
        using HeldJob held = await HeldJob.StartAsync(jobs);
        JobProgress progress = held.Context.Progress;

        double? before = progress.Read().Fraction;
        progress.SetFraction(0.4);
        progress.SetCount(7);
        JobProgressSnapshot snapshot = progress.Read();
        await held.ReleaseAsync();

        await Assert.That(before).IsNull();
        await Assert.That(snapshot.Fraction).IsEqualTo(0.4);
        await Assert.That(snapshot.Total).IsEqualTo(-1L);
    }

    #endregion

    #region Count guards

    [Test]
    public async Task SetCountRefusesNegativeDoneAndATotalBelowMinusOne()
    {
        await using JobManager jobs = new(TimeProvider.System, new LimitWriter(JobsLimits.EndedKept).Limit);
        using HeldJob held = await HeldJob.StartAsync(jobs);
        JobProgress progress = held.Context.Progress;

        await Assert.That(() => progress.SetCount(-1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => progress.SetCount(0, -2)).Throws<ArgumentOutOfRangeException>();
        progress.SetCount(0, -1);
        progress.SetCount(0, 0);
        JobProgressSnapshot snapshot = progress.Read();
        await held.ReleaseAsync();

        await Assert.That(snapshot.Total).IsEqualTo(0L);
        await Assert.That(snapshot.Fraction).IsNull();
    }

    [Test]
    public async Task AddCountRefusesANegativeDelta()
    {
        await using JobManager jobs = new(TimeProvider.System, new LimitWriter(JobsLimits.EndedKept).Limit);
        using HeldJob held = await HeldJob.StartAsync(jobs);
        JobProgress progress = held.Context.Progress;

        await Assert.That(() => progress.AddCount(-1)).Throws<ArgumentOutOfRangeException>();
        progress.AddCount(0);
        progress.AddCount(3);
        long count = progress.Read().Count;
        await held.ReleaseAsync();

        await Assert.That(count).IsEqualTo(3L);
    }

    [Test]
    public async Task AddCountAtTheMaximumThrowsAndLeavesTheSequenceEven()
    {
        await using JobManager jobs = new(TimeProvider.System, new LimitWriter(JobsLimits.EndedKept).Limit);
        using HeldJob held = await HeldJob.StartAsync(jobs);
        JobProgress progress = held.Context.Progress;

        progress.SetCount(long.MaxValue);
        await Assert.That(() => progress.AddCount(1)).Throws<OverflowException>();

        // A sequence left odd would make this read spin for ever; the test would hang instead of passing.
        long count = progress.Read().Count;
        await held.ReleaseAsync();

        await Assert.That(count).IsEqualTo(long.MaxValue);
    }

    [Test]
    public async Task TwoWritersNeverLoseACountAndNeverHangAReader()
    {
        await using JobManager jobs = new(TimeProvider.System, new LimitWriter(JobsLimits.EndedKept).Limit);
        using HeldJob held = await HeldJob.StartAsync(jobs);
        JobProgress progress = held.Context.Progress;
        const int PerWriter = 200_000;

        // Two writers and a reader run at once; a sequence left odd would make a Read spin for ever, which the test
        // timeout shows.
        using CancellationTokenSource stop = new();
        Task reader = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                _ = progress.Read();
            }
        });
        Task first = Task.Run(() => _Add(progress, PerWriter));
        Task second = Task.Run(() => _Add(progress, PerWriter));
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(30));
        await stop.CancelAsync();
        await reader.WaitAsync(TimeSpan.FromSeconds(30));
        long count = progress.Read().Count;
        await held.ReleaseAsync();

        await Assert.That(count).IsEqualTo(2L * PerWriter);
    }

    /// <summary>Adds one, <paramref name="times"/> times.</summary>
    /// <param name="progress">The progress.</param>
    /// <param name="times">How often.</param>
    private static void _Add(JobProgress progress, int times)
    {
        for (int i = 0; i < times; i++)
        {
            progress.AddCount(1);
        }
    }

    #endregion

    #region Rate

    [Test]
    public async Task TheRateIsZeroBeforeTheStart()
    {
        ManualTimeProvider time = new();
        await using JobManager jobs = new(time, new LimitWriter(JobsLimits.EndedKept).Limit);

        // A job cancelled while pending never starts: no start time, rate 0.
        jobs.Changed += (_, _) =>
        {
            foreach (JobSnapshot snapshot in jobs.Read())
            {
                if (snapshot.State == JobState.Pending)
                {
                    _ = jobs.TryCancel(snapshot.Id, JobEndReason.Cancelled, out _);
                }
            }
        };
        _ = jobs.TryStart(new JobRequest("Never", "", "test.never", "Tests"), static _ => ValueTask.CompletedTask, out JobHandle? job,
            out _);
        await job!.Completion;
        JobSnapshot cancelled = job.Read();

        await Assert.That(cancelled.State).IsEqualTo(JobState.Cancelled);
        await Assert.That(cancelled.Progress.RatePerSecond).IsEqualTo(0.0);
    }

    [Test]
    public async Task TheRateIsZeroAtZeroElapsedTime()
    {
        ManualTimeProvider time = new();
        await using JobManager jobs = new(time, new LimitWriter(JobsLimits.EndedKept).Limit);
        using HeldJob held = await HeldJob.StartAsync(jobs);

        held.Context.Progress.SetCount(5);
        double rate = held.Context.Progress.Read().RatePerSecond;
        await held.ReleaseAsync();

        await Assert.That(rate).IsEqualTo(0.0);
    }

    [Test]
    public async Task TheRateStopsAtTheEnd()
    {
        ManualTimeProvider time = new();
        await using JobManager jobs = new(time, new LimitWriter(JobsLimits.EndedKept).Limit);
        BlockingJobWork work = context =>
        {
            context.Progress.SetCount(100);
            time.Advance(TimeSpan.FromSeconds(10));
        };

        _ = jobs.TryStartBlocking(new JobRequest("Ten", "", "test.ten", "Tests"), work, out JobHandle? job, out _);
        await job!.Completion;
        time.Advance(TimeSpan.FromSeconds(100));
        double rate = job.Read().Progress.RatePerSecond;

        await Assert.That(rate).IsEqualTo(10.0);
    }

    #endregion

    #region Status

    [Test]
    public async Task SetStatusPublishesTheSameReference()
    {
        await using JobManager jobs = new(TimeProvider.System, new LimitWriter(JobsLimits.EndedKept).Limit);
        using HeldJob held = await HeldJob.StartAsync(jobs);
        string text = new('x', 3);

        held.Context.Progress.SetStatus(text);
        string? read = held.Context.Progress.Read().Status;
        await held.ReleaseAsync();

        await Assert.That(ReferenceEquals(read, text)).IsTrue();
    }

    [Test]
    public async Task SetStatusRefusesNull()
    {
        await using JobManager jobs = new(TimeProvider.System, new LimitWriter(JobsLimits.EndedKept).Limit);
        using HeldJob held = await HeldJob.StartAsync(jobs);

        await Assert.That(() => held.Context.Progress.SetStatus(null!)).Throws<ArgumentNullException>();
        string? read = held.Context.Progress.Read().Status;
        await held.ReleaseAsync();

        await Assert.That(read).IsNull();
    }

    #endregion
}
