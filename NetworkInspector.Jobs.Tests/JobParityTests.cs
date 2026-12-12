// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs.Tests;

/// <summary>
/// Verification of request sanitization, single-line failure reasons, non-finite progress handling, monotonic elapsed
/// reporting, reader-side text bounding, concurrency and FIFO queueing limits, cancel-requested notifications, and
/// custom limit change hints in <see cref="JobManager"/> and <see cref="JobText"/>.
/// </summary>
internal sealed class JobParityTests
{
    #region Helpers

    /// <summary>A valid default request.</summary>
    private static JobRequest _Request(string name = "Work") => new(name, "Does work.", "test.work", "Tests");

    /// <summary>Creates a live writer for a limit definition initialized to a finite value.</summary>
    private static LimitWriter _Limit(LimitDefinition definition, long value)
    {
        LimitWriter writer = new(definition);
        _ = writer.TrySet(LimitValue.Of(value), out _);
        return writer;
    }

    #endregion

    #region Request validation and failure sanitization

    [Test]
    [Arguments("UiName", "line1\nline2")]
    [Arguments("UiName", "line1\rline2")]
    [Arguments("UiName", "has\0null")]
    [Arguments("UiName", "has\ttab")]
    [Arguments("UiName", "ansi\x1B[31mred")]
    [Arguments("UiName", "sep\u2028next")]
    [Arguments("UiName", "para\u2029next")]
    [Arguments("UiName", "bidi\u202Espoof")]
    [Arguments("UiName", "isolate\u2066spoof")]
    [Arguments("Kind", "bad\nkind")]
    [Arguments("Owner", "bad\u202Eowner")]
    [Arguments("CountUnit", "bad\x1Bunit")]
    [Arguments("CountUnit", "   ")]
    public async Task SingleLineRequestFieldsRejectControlAndBidiCharacters(string field, string value)
    {
        JobRequest request = field switch
        {
            "UiName" => _Request() with { UiName = value },
            "Kind" => _Request() with { Kind = value },
            "Owner" => _Request() with { Owner = value },
            _ => _Request() with { CountUnit = value },
        };
        await using JobManager jobs = new(TimeProvider.System, new LimitWriter(JobsLimits.EndedKept).Limit);

        bool started = jobs.TryStart(request, static _ => ValueTask.CompletedTask, out JobHandle? job,
            out JobFailure? failure);

        await Assert.That(started).IsFalse();
        await Assert.That(job).IsNull();
        await Assert.That(failure?.Code).IsEqualTo(JobFailureCode.InvalidRequest);
        await Assert.That(jobs.Version).IsEqualTo(0L);
    }

    [Test]
    public async Task NameLengthCountsUnicodeScalarValuesAndRejectsUnpairedSurrogates()
    {
        await using JobManager jobs = new(TimeProvider.System, new LimitWriter(JobsLimits.EndedKept).Limit);
        string twoHundredEmoji = string.Concat(Enumerable.Repeat("\U0001F600", 200));
        string twoHundredOneEmoji = twoHundredEmoji + "\U0001F600";
        string unpaired = "ok" + '\uD800' + "end";

        bool accepted = jobs.TryStart(_Request(twoHundredEmoji), static _ => ValueTask.CompletedTask,
            out JobHandle? handle, out _);
        bool tooLong = jobs.TryStart(_Request(twoHundredOneEmoji), static _ => ValueTask.CompletedTask, out _,
            out JobFailure? tooLongFailure);
        bool badSurrogate = jobs.TryStart(_Request(unpaired), static _ => ValueTask.CompletedTask, out _,
            out JobFailure? surrogateFailure);
        if (handle is not null)
        {
            await handle.Completion;
        }

        await Assert.That(accepted).IsTrue();
        await Assert.That(handle!.Id.Value).IsEqualTo(1L);
        await Assert.That(tooLong).IsFalse();
        await Assert.That(tooLongFailure?.Code).IsEqualTo(JobFailureCode.InvalidRequest);
        await Assert.That(badSurrogate).IsFalse();
        await Assert.That(surrogateFailure?.Code).IsEqualTo(JobFailureCode.InvalidRequest);
    }

    [Test]
    public async Task DescriptionAllowsCrLfAndRejectsOtherControlAndBidiCharacters()
    {
        await using JobManager jobs = new(TimeProvider.System, new LimitWriter(JobsLimits.EndedKept).Limit);

        bool multilineOk = jobs.TryStart(
            _Request() with { Description = "Line 1\r\nLine 2\nLine 3" },
            static _ => ValueTask.CompletedTask,
            out JobHandle? okHandle,
            out _);
        if (okHandle is not null)
        {
            await okHandle.Completion;
        }

        string[] badDescriptions =
        [
            "nul\0byte",
            "tab\tchar",
            "esc\x1B[31m",
            "line\u2028sep",
            "para\u2029sep",
            "bidi\u202Eoverride",
            "isolate\u2069pop",
            "half" + '\uD800',
        ];
        foreach (string bad in badDescriptions)
        {
            bool started = jobs.TryStart(
                _Request() with { Description = bad },
                static _ => ValueTask.CompletedTask,
                out _,
                out JobFailure? failure);
            await Assert.That(started).IsFalse();
            await Assert.That(failure?.Code).IsEqualTo(JobFailureCode.InvalidRequest);
        }

        await Assert.That(multilineOk).IsTrue();
    }

    [Test]
    public async Task FailureReasonSanitizesControlsLineSeparatorsAndBidiOverrides()
    {
        await using JobManager jobs = new(TimeProvider.System, new LimitWriter(JobsLimits.EndedKept).Limit);

        bool started = jobs.TryStart(
            _Request(),
            static _ => ValueTask.FromException(
                new IOException("  disk\r\nfull\u2028now\u2029\x1B[31m\u202E\0\t  ")),
            out JobHandle? handle,
            out _);
        await handle!.Completion;
        JobSnapshot snapshot = handle.Read();

        await Assert.That(started).IsTrue();
        await Assert.That(snapshot.State).IsEqualTo(JobState.Failed);
        await Assert.That(snapshot.FailureReason).IsEqualTo("IOException:   disk  full now  [31m");
    }

    #endregion

    #region Progress and monotonic elapsed

    [Test]
    public async Task NonFiniteFractionValuesAreIgnoredWithoutCorruptingPriorProgress()
    {
        ManualTimeProvider time = new();
        await using JobManager jobs = new(time, new LimitWriter(JobsLimits.EndedKept).Limit);
        TaskCompletionSource reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        _ = jobs.TryStart(_Request(), async ctx =>
        {
            ctx.Progress.SetFraction(0.4);
            ctx.Progress.SetFraction(double.NaN);
            ctx.Progress.SetFraction(double.PositiveInfinity);
            ctx.Progress.SetFraction(double.NegativeInfinity);
            _ = reported.TrySetResult();
            await release.Task.ConfigureAwait(false);
        }, out JobHandle? handle, out _);

        await reported.Task.WaitAsync(TimeSpan.FromSeconds(10));
        JobProgressSnapshot during = handle!.Read().Progress;
        _ = release.TrySetResult();
        await handle.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(during.Fraction).IsEqualTo(0.4);
    }

    [Test]
    public async Task ElapsedTracksMonotonicRunDurationAndFreezesAfterEnd()
    {
        ManualTimeProvider time = new();
        await using JobManager jobs = new(time, new LimitWriter(JobsLimits.EndedKept).Limit);
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        _ = jobs.TryStart(_Request(), async ctx =>
        {
            _ = entered.TrySetResult();
            await release.Task.ConfigureAwait(false);
            ctx.Progress.SetCount(50, 100);
        }, out JobHandle? handle, out _);

        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        time.Advance(TimeSpan.FromSeconds(2));
        JobSnapshot running = handle!.Read();
        time.Advance(TimeSpan.FromSeconds(3));
        _ = release.TrySetResult();
        await handle.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        time.Advance(TimeSpan.FromSeconds(10));
        JobSnapshot ended = handle.Read();

        await Assert.That(running.Elapsed).IsEqualTo(TimeSpan.FromSeconds(2));
        await Assert.That(ended.Elapsed).IsEqualTo(TimeSpan.FromSeconds(5));
        await Assert.That(ended.Progress.RatePerSecond).IsEqualTo(10.0);
    }

    #endregion

    #region Reader-side JobText bounding

    [Test]
    public async Task BoundTextAndBoundDescriptionSanitizeNormalizeAndCountScalars()
    {
        string clean = "hello world";
        BoundedJobText zeroCopy = JobText.BoundText(clean, LimitValue.Of(20));

        string dirty = "a\nb\r\nc\u001Bd\u2028e\u202Ef";
        BoundedJobText sanitized = JobText.BoundText(dirty, LimitValue.Of(100));

        string crlfDescription = "ab\r\ncd\ref\x1B!";
        BoundedJobText normalizedFull = JobText.BoundDescription(crlfDescription, LimitValue.Of(100));
        BoundedJobText cutAtNewline = JobText.BoundDescription("ab\r\ncd", LimitValue.Of(3));

        await Assert.That(ReferenceEquals(zeroCopy.Text, clean)).IsTrue();
        await Assert.That(zeroCopy.Shortened).IsFalse();
        await Assert.That(zeroCopy.Mark).IsNull();

        await Assert.That(sanitized.Text).IsEqualTo("a b  c d e f");
        await Assert.That(sanitized.Shortened).IsFalse();

        await Assert.That(normalizedFull.Text).IsEqualTo("ab\ncd\nef !");
        await Assert.That(normalizedFull.OriginalCount).IsEqualTo(10);
        await Assert.That(cutAtNewline.Text).IsEqualTo("ab\n");
        await Assert.That(cutAtNewline.KeptCount).IsEqualTo(3);
        await Assert.That(cutAtNewline.OriginalCount).IsEqualTo(5);
        await Assert.That(cutAtNewline.Shortened).IsTrue();
        await Assert.That(cutAtNewline.Mark).IsEqualTo("shortened · 3 of 5 characters kept · jobs.textLength");
        await Assert.That(() => JobText.BoundDescription(null!, LimitValue.Of(10))).Throws<ArgumentNullException>();
        await Assert.That(() => JobText.BoundDescription("x", LimitValue.Of(0))).Throws<ArgumentOutOfRangeException>();
    }

    #endregion

    #region Concurrency limit and FIFO queue

    [Test]
    public async Task MaxActiveQueuesExcessStartsFifoAndDispatchesInOrder()
    {
        LimitWriter maxActive = _Limit(JobsLimits.MaxActive, 1);
        LimitWriter maxQueued = _Limit(JobsLimits.MaxQueued, 10);
        await using JobManager jobs = new(
            TimeProvider.System,
            new LimitWriter(JobsLimits.EndedKept).Limit,
            maxActive.Limit,
            maxQueued.Limit);

        TaskCompletionSource firstEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource firstRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<int> runOrder = [];
        Lock orderLock = new();

        _ = jobs.TryStart(_Request("First"), async ctx =>
        {
            lock (orderLock)
            {
                runOrder.Add(1);
            }

            _ = firstEntered.TrySetResult();
            await firstRelease.Task.ConfigureAwait(false);
        }, out JobHandle? first, out _);

        await firstEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        _ = jobs.TryStart(_Request("Second"), _ =>
        {
            lock (orderLock)
            {
                runOrder.Add(2);
            }

            return ValueTask.CompletedTask;
        }, out JobHandle? second, out _);
        _ = jobs.TryStart(_Request("Third"), _ =>
        {
            lock (orderLock)
            {
                runOrder.Add(3);
            }

            return ValueTask.CompletedTask;
        }, out JobHandle? third, out _);

        await Assert.That(second!.State).IsEqualTo(JobState.Pending);
        await Assert.That(third!.State).IsEqualTo(JobState.Pending);
        await Assert.That(second.Read().Elapsed).IsEqualTo(TimeSpan.Zero);

        _ = firstRelease.TrySetResult();
        await Task.WhenAll(first!.Completion, second.Completion, third.Completion).WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(runOrder).IsEquivalentTo([1, 2, 3], CollectionOrdering.Matching);
    }

    [Test]
    public async Task MaxQueuedZeroRefusesImmediatelyWithoutConsumingJobId()
    {
        LimitWriter maxActive = _Limit(JobsLimits.MaxActive, 1);
        LimitWriter maxQueued = _Limit(JobsLimits.MaxQueued, 0);
        await using JobManager jobs = new(
            TimeProvider.System,
            new LimitWriter(JobsLimits.EndedKept).Limit,
            maxActive.Limit,
            maxQueued.Limit);

        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = jobs.TryStart(_Request("Active"), async ctx =>
        {
            _ = entered.TrySetResult();
            await release.Task.ConfigureAwait(false);
        }, out JobHandle? active, out _);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        long versionBefore = jobs.Version;
        bool refused = !jobs.TryStart(_Request("Overflow"), static _ => ValueTask.CompletedTask, out JobHandle? denied,
            out JobFailure? failure);
        long versionAfter = jobs.Version;

        _ = release.TrySetResult();
        await active!.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        bool acceptedAfter = jobs.TryStart(_Request("Next"), static _ => ValueTask.CompletedTask, out JobHandle? next,
            out _);
        await next!.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(refused).IsTrue();
        await Assert.That(denied).IsNull();
        await Assert.That(failure?.Code).IsEqualTo(JobFailureCode.LimitExceeded);
        await Assert.That(failure!.Value.Message).Contains("jobs.maxQueued");
        await Assert.That(versionAfter).IsEqualTo(versionBefore);
        await Assert.That(acceptedAfter).IsTrue();
        await Assert.That(next.Id.Value).IsEqualTo(2L);
    }

    [Test]
    public async Task LimitExceededRefusalReportsCommittedQueueAndActiveCounts()
    {
        LimitWriter maxActive = _Limit(JobsLimits.MaxActive, 1);
        LimitWriter maxQueued = _Limit(JobsLimits.MaxQueued, 1);
        await using JobManager jobs = new(
            TimeProvider.System,
            new LimitWriter(JobsLimits.EndedKept).Limit,
            maxActive.Limit,
            maxQueued.Limit);

        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = jobs.TryStart(_Request("Running"), async ctx =>
        {
            _ = entered.TrySetResult();
            await release.Task.ConfigureAwait(false);
        }, out JobHandle? active, out _);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        TaskCompletionSource queuedEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource queuedRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = jobs.TryStart(_Request("Queued"), async ctx =>
        {
            _ = ctx;
            _ = queuedEntered.TrySetResult();
            await queuedRelease.Task.ConfigureAwait(false);
        }, out JobHandle? queued, out _);

        // Raise maxActive to 2 and lower maxQueued to 0 before starting a 3rd job: the queued job is promoted into
        // the newly opened slot before the 3rd job is refused, so the hit sentence reports 0 queued and 2 active,
        // and the promoted job starts even while the first job is still held.
        _ = maxActive.TrySet(LimitValue.Of(2), out _);
        _ = maxQueued.TrySet(LimitValue.Of(0), out _);

        bool refused = !jobs.TryStart(_Request("Refused"), static _ => ValueTask.CompletedTask, out _,
            out JobFailure? failure);

        await queuedEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        _ = release.TrySetResult();
        _ = queuedRelease.TrySetResult();
        await Task.WhenAll(active!.Completion, queued!.Completion).WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(refused).IsTrue();
        await Assert.That(failure?.Code).IsEqualTo(JobFailureCode.LimitExceeded);
        await Assert.That(failure!.Value.Message).Contains("already holds 0 jobs while 2 active jobs are running");

        // Refused request consumed no JobId; the next accepted start receives id 3.
        _ = maxQueued.TrySet(LimitValue.Of(1), out _);
        await Assert.That(jobs.TryStart(_Request("AfterRefusal"), static _ => ValueTask.CompletedTask,
            out JobHandle? next, out _)).IsTrue();
        await next!.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        await Assert.That(next.Id.Value).IsEqualTo(3L);
    }

    [Test]
    public async Task CancellingQueuedJobEndsWithoutRunningWorkAndKeepsQueueHealthy()
    {
        LimitWriter maxActive = _Limit(JobsLimits.MaxActive, 1);
        LimitWriter maxQueued = _Limit(JobsLimits.MaxQueued, 5);
        await using JobManager jobs = new(
            TimeProvider.System,
            new LimitWriter(JobsLimits.EndedKept).Limit,
            maxActive.Limit,
            maxQueued.Limit);

        TaskCompletionSource firstEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource firstRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool cancelledWorkRan = false;
        bool thirdWorkRan = false;

        _ = jobs.TryStart(_Request("First"), async ctx =>
        {
            _ = firstEntered.TrySetResult();
            await firstRelease.Task.ConfigureAwait(false);
        }, out JobHandle? first, out _);
        await firstEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        _ = jobs.TryStart(_Request("QueuedCancel"), _ =>
        {
            cancelledWorkRan = true;
            return ValueTask.CompletedTask;
        }, out JobHandle? queuedCancel, out _);
        _ = jobs.TryStart(_Request("QueuedRun"), _ =>
        {
            thirdWorkRan = true;
            return ValueTask.CompletedTask;
        }, out JobHandle? queuedRun, out _);

        bool cancelled = jobs.TryCancel(queuedCancel!.Id, JobEndReason.Superseded, out _);
        await queuedCancel.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        // Cancelling a queued job must not free the running slot of the first job.
        await Assert.That(queuedRun!.State).IsEqualTo(JobState.Pending);

        _ = firstRelease.TrySetResult();
        await Task.WhenAll(first!.Completion, queuedRun.Completion).WaitAsync(TimeSpan.FromSeconds(10));
        JobSnapshot cancelledSnap = queuedCancel.Read();

        await Assert.That(cancelled).IsTrue();
        await Assert.That(cancelledWorkRan).IsFalse();
        await Assert.That(cancelledSnap.State).IsEqualTo(JobState.Cancelled);
        await Assert.That(cancelledSnap.EndReason).IsEqualTo(JobEndReason.Superseded);
        await Assert.That(cancelledSnap.Started).IsNull();
        await Assert.That(cancelledSnap.Elapsed).IsEqualTo(TimeSpan.Zero);
        await Assert.That(thirdWorkRan).IsTrue();
    }

    [Test]
    public async Task RaisingMaxActiveLivePromotesQueuedJobsAheadOfNewStarts()
    {
        LimitWriter maxActive = _Limit(JobsLimits.MaxActive, 1);
        LimitWriter maxQueued = _Limit(JobsLimits.MaxQueued, 5);
        await using JobManager jobs = new(
            TimeProvider.System,
            new LimitWriter(JobsLimits.EndedKept).Limit,
            maxActive.Limit,
            maxQueued.Limit);

        TaskCompletionSource firstEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource firstRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource secondEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource secondRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);

        _ = jobs.TryStart(_Request("First"), async ctx =>
        {
            _ = firstEntered.TrySetResult();
            await firstRelease.Task.ConfigureAwait(false);
        }, out JobHandle? first, out _);
        await firstEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        _ = jobs.TryStart(_Request("QueuedFirst"), async ctx =>
        {
            _ = secondEntered.TrySetResult();
            await secondRelease.Task.ConfigureAwait(false);
        }, out JobHandle? queuedFirst, out _);
        await Assert.That(queuedFirst!.State).IsEqualTo(JobState.Pending);

        // Raise maxActive from 1 to 2: the next start must promote QueuedFirst into slot 2 and wait behind it.
        _ = maxActive.TrySet(LimitValue.Of(2), out _);
        _ = jobs.TryStart(_Request("NewArrival"), static _ => ValueTask.CompletedTask, out JobHandle? arrival, out _);

        await secondEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Assert.That(queuedFirst.State).IsEqualTo(JobState.Running);
        await Assert.That(arrival!.State).IsEqualTo(JobState.Pending);

        _ = firstRelease.TrySetResult();
        _ = secondRelease.TrySetResult();
        await Task.WhenAll(first!.Completion, queuedFirst.Completion, arrival.Completion)
            .WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Test]
    public async Task StopAllCancelsQueuedJobsWithShutdownWithoutRunningWork()
    {
        LimitWriter maxActive = _Limit(JobsLimits.MaxActive, 1);
        LimitWriter maxQueued = _Limit(JobsLimits.MaxQueued, 5);
        await using JobManager jobs = new(
            TimeProvider.System,
            new LimitWriter(JobsLimits.EndedKept).Limit,
            maxActive.Limit,
            maxQueued.Limit);

        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool queuedRan = false;
        _ = jobs.TryStart(_Request("Running"), async ctx =>
        {
            _ = entered.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, ctx.Cancellation).ConfigureAwait(false);
        }, out JobHandle? running, out _);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        _ = jobs.TryStart(_Request("Queued"), _ =>
        {
            queuedRan = true;
            return ValueTask.CompletedTask;
        }, out JobHandle? queued, out _);

        IReadOnlyList<JobSnapshot> left = await jobs.StopAllAsync(TimeSpan.FromSeconds(10));
        JobSnapshot queuedSnap = queued!.Read();
        JobSnapshot runningSnap = running!.Read();

        await Assert.That(left).IsEmpty();
        await Assert.That(queuedRan).IsFalse();
        await Assert.That(queuedSnap.State).IsEqualTo(JobState.Cancelled);
        await Assert.That(queuedSnap.EndReason).IsEqualTo(JobEndReason.Shutdown);
        await Assert.That(runningSnap.State).IsEqualTo(JobState.Cancelled);
        await Assert.That(runningSnap.EndReason).IsEqualTo(JobEndReason.Shutdown);
    }

    [Test]
    public async Task WrongMaxActiveOrMaxQueuedDefinitionIsRefused()
    {
        Limit ended = new LimitWriter(JobsLimits.EndedKept).Limit;
        Limit wrong = new LimitWriter(JobsLimits.StopWait).Limit;

        await Assert.That(() => new JobManager(TimeProvider.System, ended, maxActive: wrong))
            .Throws<ArgumentException>();
        await Assert.That(() => new JobManager(TimeProvider.System, ended, maxQueued: wrong))
            .Throws<ArgumentException>();
    }

    #endregion

    #region Cancel requested and custom change hints

    [Test]
    public async Task FirstCancelOfRunningJobSetsIsCancelRequestedAndBumpsVersionOnce()
    {
        await using JobManager jobs = new(TimeProvider.System, new LimitWriter(JobsLimits.EndedKept).Limit);
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int changedCount = 0;

        _ = jobs.TryStart(_Request("Slow"), async ctx =>
        {
            _ = entered.TrySetResult();
            await release.Task.ConfigureAwait(false);
            ctx.Cancellation.ThrowIfCancellationRequested();
        }, out JobHandle? handle, out _);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        jobs.Changed += (_, _) => Interlocked.Increment(ref changedCount);
        long before = jobs.Version;
        JobSnapshot beforeCancel = handle!.Read();

        bool firstCancel = jobs.TryCancel(handle.Id, JobEndReason.Cancelled, out _);
        long afterFirst = jobs.Version;
        int changesAfterFirst = Volatile.Read(ref changedCount);
        JobSnapshot duringCancel = handle.Read();

        bool secondCancel = jobs.TryCancel(handle.Id, JobEndReason.Superseded, out _);
        long afterSecond = jobs.Version;
        int changesAfterSecond = Volatile.Read(ref changedCount);

        _ = release.TrySetResult();
        await handle.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(beforeCancel.IsCancelRequested).IsFalse();
        await Assert.That(firstCancel).IsTrue();
        await Assert.That(duringCancel.IsCancelRequested).IsTrue();
        await Assert.That(duringCancel.State).IsEqualTo(JobState.Running);
        await Assert.That(duringCancel.EndReason).IsEqualTo(JobEndReason.None);
        await Assert.That(afterFirst).IsEqualTo(before + 1);
        await Assert.That(changesAfterFirst).IsEqualTo(1);
        await Assert.That(secondCancel).IsTrue();
        await Assert.That(afterSecond).IsEqualTo(afterFirst);
        await Assert.That(changesAfterSecond).IsEqualTo(1);
    }

    [Test]
    public async Task CustomChangeHintIsUsedAndFallsBackSafelyWhenInvalidOrThrowing()
    {
        LimitWriter maxActive = _Limit(JobsLimits.MaxActive, 1);
        LimitWriter maxQueued = _Limit(JobsLimits.MaxQueued, 0);
        await using JobManager customJobs = new(
            TimeProvider.System,
            new LimitWriter(JobsLimits.EndedKept).Limit,
            maxActive.Limit,
            maxQueued.Limit,
            static def => Invariant($"Adjust --limit {def.Key} in host config."));

        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = customJobs.TryStart(_Request("Hold"), async ctx =>
        {
            _ = entered.TrySetResult();
            await release.Task.ConfigureAwait(false);
        }, out JobHandle? hold, out _);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        _ = customJobs.TryStart(_Request("Denied"), static _ => ValueTask.CompletedTask, out _,
            out JobFailure? customFailure);
        _ = release.TrySetResult();
        await hold!.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(customFailure!.Value.Message).EndsWith("Adjust --limit jobs.maxQueued in host config.");

        // Throwing or invalid custom hint must notify HandlerFailed and fall back to the default library hint.
        List<Exception> handlerErrors = [];
        await using JobManager fallbackJobs = new(
            TimeProvider.System,
            new LimitWriter(JobsLimits.EndedKept).Limit,
            maxActive.Limit,
            maxQueued.Limit,
            static _ => "missing trailing period");
        fallbackJobs.HandlerFailed += (_, ex) => handlerErrors.Add(ex);

        TaskCompletionSource entered2 = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release2 = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = fallbackJobs.TryStart(_Request("Hold2"), async ctx =>
        {
            _ = entered2.TrySetResult();
            await release2.Task.ConfigureAwait(false);
        }, out JobHandle? hold2, out _);
        await entered2.Task.WaitAsync(TimeSpan.FromSeconds(10));

        _ = fallbackJobs.TryStart(_Request("Denied2"), static _ => ValueTask.CompletedTask, out _,
            out JobFailure? fallbackFailure);
        _ = release2.TrySetResult();
        await hold2!.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(handlerErrors).Count().IsEqualTo(1);
        await Assert.That(fallbackFailure!.Value.Message).EndsWith(
            "Change the setting jobs.maxQueued, or the value the application passes when it creates the job manager.");
    }

    #endregion
}
