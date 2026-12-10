// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs.Tests;

/// <summary>Spec-card verification suite covering the jobs library error model, validation, FIFO queue limits,
/// snapshot/notification guarantees, limit catalog, display text bounding, and agent guide examples.</summary>
internal sealed class JobSpecCardTests
{
    #region Helpers

    /// <summary>Creates a valid default request.</summary>
    private static JobRequest _Request(string name = "Work") => new(name, "Performs work.", "spec.work", "Tests");

    /// <summary>Creates a live writer initialized to a finite value.</summary>
    private static LimitWriter _Finite(LimitDefinition definition, long value)
    {
        LimitWriter writer = new(definition);
        _ = writer.TrySet(LimitValue.Of(value), out _);
        return writer;
    }

    /// <summary>Creates a live writer set to <c>off</c>.</summary>
    private static LimitWriter _Off(LimitDefinition definition)
    {
        LimitWriter writer = new(definition);
        _ = writer.TrySet(LimitValue.Off, out _);
        return writer;
    }

    #endregion

    #region Error model and request validation

    [Test, Property("Card", "TEST-JOBS-ERRORS")]
    public async Task EveryJobFailureCodeProducesCanonicalSingleLineInvariantMessage()
    {
        LimitWriter maxActive = _Finite(JobsLimits.MaxActive, 1);
        LimitWriter maxQueued = _Finite(JobsLimits.MaxQueued, 0);
        await using JobManager jobs = new(
            TimeProvider.System,
            new LimitWriter(JobsLimits.EndedKept).Limit,
            maxActive.Limit,
            maxQueued.Limit);

        _ = jobs.TryStart(_Request(" "), static _ => ValueTask.CompletedTask, out _, out JobFailure? invalidRequest);
        _ = jobs.TryCancel(new JobId(99), JobEndReason.Cancelled, out JobFailure? notFound);

        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = jobs.TryStart(_Request("Import"), async ctx =>
        {
            _ = entered.TrySetResult();
            await release.Task.ConfigureAwait(false);
        }, out JobHandle? active, out _);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        _ = jobs.TryRemove(active!.Id, out JobFailure? stillRunning);
        _ = jobs.TryStart(_Request("Overflow"), static _ => ValueTask.CompletedTask, out _, out JobFailure? limitExceeded);

        _ = release.TrySetResult();
        await active.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        _ = jobs.TryCancel(active.Id, JobEndReason.Cancelled, out JobFailure? alreadyEnded);

        _ = await jobs.StopAllAsync(TimeSpan.FromSeconds(10));
        _ = jobs.TryStart(_Request("AfterStop"), static _ => ValueTask.CompletedTask, out _, out JobFailure? notAccepting);

        JobFailure[] all =
        [
            invalidRequest!.Value,
            notFound!.Value,
            stillRunning!.Value,
            limitExceeded!.Value,
            alreadyEnded!.Value,
            notAccepting!.Value,
        ];
        foreach (JobFailure f in all)
        {
            await Assert.That(f.Message).DoesNotContain("\r");
            await Assert.That(f.Message).DoesNotContain("\n");
        }

        await Assert.That(invalidRequest.Value.Code).IsEqualTo(JobFailureCode.InvalidRequest);
        await Assert.That(notFound.Value).IsEqualTo(new JobFailure(JobFailureCode.NotFound, "Job 99 does not exist."));
        await Assert.That(stillRunning.Value).IsEqualTo(new JobFailure(
            JobFailureCode.StillRunning,
            "Job 1 (Import) is still running; cancel it and wait for its end first."));
        await Assert.That(limitExceeded.Value.Code).IsEqualTo(JobFailureCode.LimitExceeded);
        await Assert.That(limitExceeded.Value.Message).Contains("jobs.maxQueued");
        await Assert.That(alreadyEnded.Value).IsEqualTo(new JobFailure(
            JobFailureCode.AlreadyEnded,
            "Job 1 (Import) has already ended: completed"));
        await Assert.That(notAccepting.Value).IsEqualTo(new JobFailure(
            JobFailureCode.NotAccepting,
            "The job manager is stopping and starts no new jobs."));
    }

    [Test, Property("Card", "TEST-JOBS-REQUEST-VALIDATION")]
    public async Task RequestValidationRefusesUnsafeInputsWithoutConsumingJobIds()
    {
        await using JobManager jobs = new(TimeProvider.System, new LimitWriter(JobsLimits.EndedKept).Limit);
        JobRequest[] invalid =
        [
            _Request("   "),
            _Request(new string('a', 201)),
            _Request("bad\nname"),
            _Request("bad\u001Bname"),
            _Request("bad\u202Ename"),
            _Request("bad" + '\uD800'),
            _Request() with { Kind = "bad\rkind" },
            _Request() with { Owner = "bad\u2028owner" },
            _Request() with { CountUnit = "   " },
            _Request() with { Description = "nul\0desc" },
            _Request() with { Description = "bidi\u2066desc" },
            _Request() with { Instance = "Bad:1" },
            _Request() with { Instance = "a:b:c" },
        ];

        foreach (JobRequest bad in invalid)
        {
            bool started = jobs.TryStart(bad, static _ => ValueTask.CompletedTask, out _, out JobFailure? failure);
            await Assert.That(started).IsFalse();
            await Assert.That(failure?.Code).IsEqualTo(JobFailureCode.InvalidRequest);
        }

        string twoHundredEmoji = string.Concat(Enumerable.Repeat("\U0001F600", 200));
        bool ok = jobs.TryStart(
            new JobRequest(twoHundredEmoji, "Line 1\r\nLine 2", "spec.ok", "Tests", CountUnit: "items")
            {
                Instance = "counter:1",
            },
            static _ => ValueTask.CompletedTask,
            out JobHandle? firstValid,
            out _);
        await firstValid!.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(ok).IsTrue();
        await Assert.That(firstValid.Id.Value).IsEqualTo(1L);
    }

    #endregion

    #region Queueing and concurrency limits

    [Test, Property("Card", "TEST-JOBS-QUEUE-FIFO")]
    public async Task QueueFifoOrdersDispatchCancelsQueuedAndPromotesOnLiveRaise()
    {
        LimitWriter maxActive = _Finite(JobsLimits.MaxActive, 1);
        LimitWriter maxQueued = _Finite(JobsLimits.MaxQueued, 5);
        await using JobManager jobs = new(
            TimeProvider.System,
            new LimitWriter(JobsLimits.EndedKept).Limit,
            maxActive.Limit,
            maxQueued.Limit);

        TaskCompletionSource j1Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource j1Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<int> order = [];
        Lock gate = new();
        bool j2Ran = false;

        _ = jobs.TryStart(_Request("J1"), async ctx =>
        {
            lock (gate)
            {
                order.Add(1);
            }

            _ = j1Entered.TrySetResult();
            await j1Release.Task.ConfigureAwait(false);
        }, out JobHandle? j1, out _);
        await j1Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        _ = jobs.TryStart(_Request("J2"), _ =>
        {
            j2Ran = true;
            return ValueTask.CompletedTask;
        }, out JobHandle? j2, out _);
        _ = jobs.TryStart(_Request("J3"), _ =>
        {
            lock (gate)
            {
                order.Add(3);
            }

            return ValueTask.CompletedTask;
        }, out JobHandle? j3, out _);
        _ = jobs.TryStart(_Request("J4"), _ =>
        {
            lock (gate)
            {
                order.Add(4);
            }

            return ValueTask.CompletedTask;
        }, out JobHandle? j4, out _);

        await Assert.That(jobs.TryCancel(j2!.Id, JobEndReason.Cancelled, out _)).IsTrue();
        await j2.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        await Assert.That(j2Ran).IsFalse();
        await Assert.That(j2.Read().Started).IsNull();

        _ = j1Release.TrySetResult();
        await Task.WhenAll(j1!.Completion, j3!.Completion, j4!.Completion).WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(order).IsEquivalentTo([1, 3, 4], CollectionOrdering.Matching);

        // Raising maxActive promotes queued FIFO work ahead of new arrivals; StopAll cancels remaining queued jobs.
        TaskCompletionSource h1Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource h1Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource h2Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource h2Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool h3Ran = false;

        _ = jobs.TryStart(_Request("H1"), async ctx =>
        {
            _ = h1Entered.TrySetResult();
            await h1Release.Task.ConfigureAwait(false);
        }, out JobHandle? h1, out _);
        await h1Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        _ = jobs.TryStart(_Request("H2"), async ctx =>
        {
            _ = h2Entered.TrySetResult();
            await h2Release.Task.ConfigureAwait(false);
        }, out JobHandle? h2, out _);

        _ = maxActive.TrySet(LimitValue.Of(2), out _);
        _ = jobs.TryStart(_Request("H3"), _ =>
        {
            h3Ran = true;
            return ValueTask.CompletedTask;
        }, out JobHandle? h3, out _);

        await h2Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Assert.That(h3!.State).IsEqualTo(JobState.Pending);

        _ = h1Release.TrySetResult();
        _ = h2Release.TrySetResult();
        IReadOnlyList<JobSnapshot> left = await jobs.StopAllAsync(TimeSpan.FromSeconds(10));

        await Assert.That(left).IsEmpty();
        await Assert.That(h3Ran).IsFalse();
        await Assert.That(h3.Read().EndReason).IsEqualTo(JobEndReason.Shutdown);
    }

    [Test, Property("Card", "TEST-JOBS-LIMIT-MAX-ACTIVE")]
    public async Task MaxActiveEnforcesDefaultConfiguredOffAndRange()
    {
        await Assert.That(JobsLimits.MaxActive.Default).IsEqualTo(128L);
        await Assert.That(JobsLimits.MaxActive.TryParse("0", out _, out _)).IsFalse();
        await Assert.That(JobsLimits.MaxActive.TryParse("10001", out _, out _)).IsFalse();

        // Configured ceiling = 2, plus live lowering does not cancel active jobs.
        LimitWriter maxActive = _Finite(JobsLimits.MaxActive, 2);
        await using JobManager bounded = new(
            TimeProvider.System,
            new LimitWriter(JobsLimits.EndedKept).Limit,
            maxActive.Limit);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource twoEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int enteredCount = 0;

        JobHandle StartBlocker(string name)
        {
            _ = bounded.TryStart(_Request(name), async ctx =>
            {
                if (Interlocked.Increment(ref enteredCount) == 2)
                {
                    _ = twoEntered.TrySetResult();
                }

                await release.Task.ConfigureAwait(false);
            }, out JobHandle? h, out _);
            return h!;
        }

        JobHandle a1 = StartBlocker("A1");
        JobHandle a2 = StartBlocker("A2");
        await twoEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        JobHandle a3 = StartBlocker("A3");

        _ = maxActive.TrySet(LimitValue.Of(1), out _);
        await Assert.That(a1.State).IsEqualTo(JobState.Running);
        await Assert.That(a2.State).IsEqualTo(JobState.Running);
        await Assert.That(a3.State).IsEqualTo(JobState.Pending);

        _ = release.TrySetResult();
        await Task.WhenAll(a1.Completion, a2.Completion, a3.Completion).WaitAsync(TimeSpan.FromSeconds(10));

        // Off lifts concurrency ceiling: 150 concurrent jobs run without queueing.
        LimitWriter offActive = _Off(JobsLimits.MaxActive);
        await using JobManager unlimited = new(
            TimeProvider.System,
            new LimitWriter(JobsLimits.EndedKept).Limit,
            offActive.Limit);
        TaskCompletionSource allEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseAll = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int running = 0;
        JobHandle[] handles = new JobHandle[150];
        for (int index = 0; index < handles.Length; index++)
        {
            _ = unlimited.TryStart(_Request(Invariant($"U{index}")), async ctx =>
            {
                if (Interlocked.Increment(ref running) == 150)
                {
                    _ = allEntered.TrySetResult();
                }

                await releaseAll.Task.ConfigureAwait(false);
            }, out JobHandle? h, out _);
            handles[index] = h!;
        }

        await allEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        _ = releaseAll.TrySetResult();
        await Task.WhenAll(handles.Select(static h => h.Completion)).WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(Volatile.Read(ref running)).IsEqualTo(150);
    }

    [Test, Property("Card", "TEST-JOBS-LIMIT-MAX-QUEUED")]
    public async Task MaxQueuedEnforcesDefaultZeroConfiguredOffAndRange()
    {
        await Assert.That(JobsLimits.MaxQueued.Default).IsEqualTo(1_000L);
        await Assert.That(JobsLimits.MaxQueued.TryParse("0", out LimitValue zero, out _)).IsTrue();
        await Assert.That(zero.IsOff).IsFalse();
        await Assert.That(JobsLimits.MaxQueued.TryParse("1000001", out _, out _)).IsFalse();

        // Configured = 2 accepts 2 queued and refuses 3rd; configured = 0 refuses immediately without consuming ID.
        LimitWriter maxActive = _Finite(JobsLimits.MaxActive, 1);
        LimitWriter maxQueued = _Finite(JobsLimits.MaxQueued, 2);
        await using JobManager jobs = new(
            TimeProvider.System,
            new LimitWriter(JobsLimits.EndedKept).Limit,
            maxActive.Limit,
            maxQueued.Limit);
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        _ = jobs.TryStart(_Request("Run"), async ctx =>
        {
            _ = entered.TrySetResult();
            await release.Task.ConfigureAwait(false);
        }, out JobHandle? active, out _);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        bool q1 = jobs.TryStart(_Request("Q1"), static _ => ValueTask.CompletedTask, out JobHandle? h1, out _);
        bool q2 = jobs.TryStart(_Request("Q2"), static _ => ValueTask.CompletedTask, out JobHandle? h2, out _);
        bool q3 = jobs.TryStart(_Request("Q3"), static _ => ValueTask.CompletedTask, out _, out JobFailure? f3);

        _ = maxQueued.TrySet(LimitValue.Off, out _);
        List<JobHandle> overflowHandles = [];
        for (int index = 0; index < 1_050; index++)
        {
            bool accepted = jobs.TryStart(_Request("OffQ"), static _ => ValueTask.CompletedTask, out JobHandle? h, out _);
            await Assert.That(accepted).IsTrue();
            overflowHandles.Add(h!);
        }

        _ = release.TrySetResult();
        Task[] allTasks =
        [
            active!.Completion,
            h1!.Completion,
            h2!.Completion,
            .. overflowHandles.Select(static h => h.Completion),
        ];
        await Task.WhenAll(allTasks).WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(q1).IsTrue();
        await Assert.That(q2).IsTrue();
        await Assert.That(q3).IsFalse();
        await Assert.That(f3?.Code).IsEqualTo(JobFailureCode.LimitExceeded);
        await Assert.That(f3!.Value.Message).Contains("jobs.maxQueued");
        await Assert.That(overflowHandles[0].Id.Value).IsEqualTo(4L);
    }

    #endregion

    #region Read, notifications, catalog, text bounding, and agent guide

    [Test, Property("Card", "TEST-JOBS-READ-AND-NOTIFY")]
    public async Task ReadOrderVersionElapsedCancelRequestedAndHandlerIsolationHold()
    {
        ManualTimeProvider time = new();
        await using JobManager jobs = new(time, new LimitWriter(JobsLimits.EndedKept).Limit);
        List<Exception> handlerErrors = [];
        int healthyChanges = 0;
        jobs.HandlerFailed += (_, ex) => handlerErrors.Add(ex);
        jobs.Changed += (_, _) => throw new InvalidOperationException("broken subscriber");
        jobs.Changed += (_, _) => Interlocked.Increment(ref healthyChanges);

        _ = jobs.TryStart(_Request("E1"), static _ => ValueTask.CompletedTask, out JobHandle? e1, out _);
        await e1!.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        _ = jobs.TryStart(_Request("E2"), static _ => ValueTask.CompletedTask, out JobHandle? e2, out _);
        await e2!.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = jobs.TryStart(_Request("A3"), async ctx =>
        {
            _ = entered.TrySetResult();
            ctx.Progress.AddCount(10);
            await release.Task.ConfigureAwait(false);
            ctx.Cancellation.ThrowIfCancellationRequested();
        }, out JobHandle? a3, out _);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        time.Advance(TimeSpan.FromSeconds(3));
        long versionBeforeCancel = jobs.Version;
        int healthyBeforeCancel = Volatile.Read(ref healthyChanges);
        _ = jobs.TryCancel(a3!.Id, JobEndReason.Cancelled, out _);
        long versionAfterFirst = jobs.Version;
        int healthyAfterFirst = Volatile.Read(ref healthyChanges);
        JobSnapshot cancelling = a3.Read();

        _ = jobs.TryCancel(a3.Id, JobEndReason.Superseded, out _);
        long versionAfterSecond = jobs.Version;
        IReadOnlyList<JobSnapshot> ordered = jobs.Read();

        _ = release.TrySetResult();
        await a3.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        time.Advance(TimeSpan.FromSeconds(5));
        JobSnapshot ended = a3.Read();

        await Assert.That(ordered.Select(static s => s.Id.Value).ToArray()).IsEquivalentTo([3L, 2L, 1L],
            CollectionOrdering.Matching);
        await Assert.That(cancelling.IsCancelRequested).IsTrue();
        await Assert.That(cancelling.EndReason).IsEqualTo(JobEndReason.None);
        await Assert.That(cancelling.Elapsed).IsEqualTo(TimeSpan.FromSeconds(3));
        await Assert.That(ended.Elapsed).IsEqualTo(TimeSpan.FromSeconds(3));
        await Assert.That(versionAfterFirst).IsEqualTo(versionBeforeCancel + 1);
        await Assert.That(healthyAfterFirst).IsEqualTo(healthyBeforeCancel + 1);
        await Assert.That(versionAfterSecond).IsEqualTo(versionAfterFirst);
        await Assert.That(handlerErrors.Count).IsGreaterThan(0);
    }

    [Test, Property("Card", "TEST-JOBS-LIMIT-CATALOG")]
    public async Task LimitCatalogVerificationAndCustomChangeHintFallbackWork()
    {
        await Assert.That(LimitCatalog.Check(JobsLimits.All)).IsEmpty();
        await Assert.That(JobsLimits.All.Select(static d => d.Key).ToArray()).IsEquivalentTo(
            ["jobs.maxActive", "jobs.maxQueued", "jobs.endedKept", "jobs.stopWait", "jobs.textLength"],
            CollectionOrdering.Matching);

        Limit ended = new LimitWriter(JobsLimits.EndedKept).Limit;
        Limit wrong = new LimitWriter(JobsLimits.TextLength).Limit;
        await Assert.That(() => new JobManager(TimeProvider.System, wrong)).Throws<ArgumentException>();
        await Assert.That(() => new JobManager(TimeProvider.System, ended, maxActive: wrong))
            .Throws<ArgumentException>();
        await Assert.That(() => new JobManager(TimeProvider.System, ended, maxQueued: wrong))
            .Throws<ArgumentException>();

        LimitWriter endedOne = _Finite(JobsLimits.EndedKept, 1);
        TaskCompletionSource<string> customHit = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using JobManager custom = new(
            TimeProvider.System,
            endedOne.Limit,
            changeHint: static def => Invariant($"Edit {def.Key} in settings."));
        custom.LimitHit += (_, sentence) => _ = customHit.TrySetResult(sentence);

        for (int index = 0; index < 2; index++)
        {
            _ = custom.TryStart(_Request("Done"), static _ => ValueTask.CompletedTask, out JobHandle? h, out _);
            await h!.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        }

        string hitSentence = await customHit.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Assert.That(hitSentence).EndsWith("Edit jobs.endedKept in settings.");

        TaskCompletionSource<string> fallbackHit = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<Exception> fallbackErrors = [];
        await using JobManager fallback = new(
            TimeProvider.System,
            endedOne.Limit,
            changeHint: static _ => throw new InvalidOperationException("hint failed"));
        fallback.HandlerFailed += (_, ex) => fallbackErrors.Add(ex);
        fallback.LimitHit += (_, sentence) => _ = fallbackHit.TrySetResult(sentence);

        for (int index = 0; index < 2; index++)
        {
            _ = fallback.TryStart(_Request("Done2"), static _ => ValueTask.CompletedTask, out JobHandle? h, out _);
            await h!.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        }

        string fallbackSentence = await fallbackHit.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Assert.That(fallbackErrors).Count().IsEqualTo(1);
        await Assert.That(fallbackSentence).EndsWith(
            "Change the setting jobs.endedKept, or the value the application passes when it creates the job manager.");
    }

    [Test, Property("Card", "TEST-JOBS-TEXT-LIBRARY")]
    public async Task JobTextLibraryBoundsSanitizesNormalizesAndPreservesSurrogates()
    {
        string clean = new('a', 2_000);
        BoundedJobText cleanResult = JobText.BoundText(clean, LimitValue.Of(2_000));

        string withEmoji = new string('x', 1_999) + "\U0001F600" + "z";
        BoundedJobText emojiResult = JobText.BoundText(withEmoji, LimitValue.Of(2_000));

        BoundedJobText sanitized = JobText.BoundText("a\u001Bb\u2028c\u202Ed\ne", LimitValue.Of(100));
        BoundedJobText descBoundary = JobText.BoundDescription("hi\r\nworld", LimitValue.Of(3));
        BoundedJobText offResult = JobText.BoundText(withEmoji, LimitValue.Off);

        await Assert.That(ReferenceEquals(cleanResult.Text, clean)).IsTrue();
        await Assert.That(cleanResult.Shortened).IsFalse();
        await Assert.That(cleanResult.Mark).IsNull();

        await Assert.That(emojiResult.Text).IsEqualTo(new string('x', 1_999) + "\U0001F600");
        await Assert.That(emojiResult.KeptCount).IsEqualTo(2_000);
        await Assert.That(emojiResult.OriginalCount).IsEqualTo(2_001);
        await Assert.That(emojiResult.Shortened).IsTrue();
        await Assert.That(emojiResult.Mark).IsEqualTo("shortened · 2000 of 2001 characters kept · jobs.textLength");

        await Assert.That(sanitized.Text).IsEqualTo("a b c d e");
        await Assert.That(descBoundary.Text).IsEqualTo("hi\n");
        await Assert.That(descBoundary.KeptCount).IsEqualTo(3);
        await Assert.That(descBoundary.OriginalCount).IsEqualTo(8);
        await Assert.That(ReferenceEquals(offResult.Text, withEmoji)).IsTrue();
        await Assert.That(() => JobText.BoundText("a", LimitValue.Of(0))).Throws<ArgumentOutOfRangeException>();
    }

    [Test, Property("Card", "TEST-JOBS-AGENT-CALLS")]
    public async Task AgentGuideWorkedApiCallsExecuteWithDocumentedOutcomes()
    {
        Limit endedKeptLimit = new LimitWriter(JobsLimits.EndedKept).Limit;
        await using JobManager jobs = new(TimeProvider.System, endedKeptLimit);

        // Call 1: Start a blocking job with progress reporting.
        bool startedBlocking = jobs.TryStartBlocking(
            new JobRequest("Scan", "Scans inputs.", "demo.scan", "App", CountUnit: "items"),
            ctx =>
            {
                ctx.Progress.SetCount(0, 10);
                ctx.Progress.AddCount(10);
            },
            out JobHandle? blockingHandle,
            out _);
        await blockingHandle!.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        JobSnapshot blockingSnap = blockingHandle.Read();

        // Call 2: Cancel a running job, inspect IsCancelRequested & Elapsed, and bound status text.
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = jobs.TryStart(
            new JobRequest("Watch", "Watches stream.", "demo.watch", "App"),
            async ctx =>
            {
                ctx.Progress.SetStatus("Listening on interface 0");
                _ = entered.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, ctx.Cancellation).ConfigureAwait(false);
            },
            out JobHandle? watchHandle,
            out _);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        bool cancelOk = jobs.TryCancel(watchHandle!.Id, JobEndReason.Cancelled, out _);
        JobSnapshot watchSnap = watchHandle.Read();
        BoundedJobText shown = JobText.BoundText(watchSnap.Progress.Status ?? string.Empty, LimitValue.Of(2_000));
        await watchHandle.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        // Call 3: Run bounded StopAllAsync shutdown.
        IReadOnlyList<JobSnapshot> abandoned = await jobs.StopAllAsync(TimeSpan.FromSeconds(5));

        await Assert.That(startedBlocking).IsTrue();
        await Assert.That(blockingSnap.State).IsEqualTo(JobState.Completed);
        await Assert.That(blockingSnap.Progress.Count).IsEqualTo(10L);
        await Assert.That(cancelOk).IsTrue();
        await Assert.That(watchSnap.IsCancelRequested).IsTrue();
        await Assert.That(shown.Text).IsEqualTo("Listening on interface 0");
        await Assert.That(abandoned).IsEmpty();
    }

    #endregion
}
