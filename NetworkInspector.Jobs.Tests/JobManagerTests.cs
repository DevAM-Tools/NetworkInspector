// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs.Tests;

/// <summary>The job manager: start, states, cancel, failure, retention, removal, reads, events, stop, and
/// dispose.</summary>
internal sealed class JobManagerTests
{
    #region Helpers

    /// <summary>A starter's value that a job must not see.</summary>
    private static readonly AsyncLocal<string?> _StarterValue = new();

    /// <summary>A live <c>jobs.endedKept</c> at a value, or at its default.</summary>
    /// <param name="value">The value; <see langword="null"/> for the default; <see cref="long.MinValue"/> for
    /// off.</param>
    /// <returns>The writer that owns the live value.</returns>
    private static LimitWriter _EndedKept(long? value = null)
    {
        LimitWriter writer = new(JobsLimits.EndedKept);
        if (value is long chosen)
        {
            LimitValue limit = chosen == long.MinValue
                ? LimitValue.Off
                : LimitValue.Of(chosen);
            if (!writer.TrySet(limit, out string? problem))
            {
                throw new InvalidOperationException(problem);
            }
        }

        return writer;
    }

    /// <summary>A valid request.</summary>
    /// <param name="name">The UI name.</param>
    /// <returns>The request with kind <c>test.job</c> and owner <c>Tests</c>.</returns>
    private static JobRequest _Request(string name = "Job") => new(name, "A test job", "test.job", "Tests");

    /// <summary>Starts a job that returns at once and waits for its end.</summary>
    /// <param name="jobs">The manager.</param>
    /// <param name="name">The UI name.</param>
    /// <returns>The handle of the ended job.</returns>
    private static async Task<JobHandle> _RunShortAsync(JobManager jobs, string name = "Job")
    {
        if (!jobs.TryStart(_Request(name), static _ => ValueTask.CompletedTask, out JobHandle? job,
            out JobFailure? failure))
        {
            throw new InvalidOperationException(failure.Value.Message);
        }

        await job.Completion;
        return job;
    }

    #endregion

    #region Start and states

    [Test, Property("Card", "TEST-JOBS-START")]
    public async Task AnAsynchronousAndABlockingJobPassPendingRunningCompletedWithTimesAndIds()
    {
        ManualTimeProvider time = new();
        DateTimeOffset start = time.GetUtcNow();
        await using JobManager jobs = new(time, _EndedKept().Limit);
        Dictionary<long, List<JobState>> states = [];
        TaskCompletionSource secondEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // Changed runs on the starting thread and on job threads, so the record is guarded; the last Changed of a job
        // comes
        // after its Completion, so the test waits for the record of the second job's end itself.
        jobs.Changed += (_, _) =>
        {
            lock (states)
            {
                foreach (JobSnapshot snapshot in jobs.Read())
                {
                    List<JobState> seen = states.TryGetValue(snapshot.Id.Value, out List<JobState>? list)
                        ? list
                        : states[snapshot.Id.Value] = [];
                    if (seen.Count == 0 || seen[^1] != snapshot.State)
                    {
                        seen.Add(snapshot.State);
                    }
                }

                if (states.TryGetValue(2, out List<JobState>? second) && second[^1] == JobState.Completed)
                {
                    _ = secondEnded.TrySetResult();
                }
            }
        };
        bool asyncOnPool = false;
        bool blockingOnPool = true;

        _ = jobs.TryStart(new JobRequest("Import", "", "sample.import", "Tests"), context =>
        {
            asyncOnPool = Thread.CurrentThread.IsThreadPoolThread;
            time.Advance(TimeSpan.FromSeconds(1));
            return ValueTask.CompletedTask;
        }, out JobHandle? import, out _);
        await import!.Completion;
        _ = jobs.TryStartBlocking(new JobRequest("Export", "", "sample.export", "Tests"), context =>
        {
            blockingOnPool = Thread.CurrentThread.IsThreadPoolThread;
            time.Advance(TimeSpan.FromSeconds(2));
        }, out JobHandle? export, out _);
        await export!.Completion;
        await secondEnded.Task.WaitAsync(TimeSpan.FromSeconds(10));

        JobSnapshot first = import.Read();
        JobSnapshot second = export.Read();
        await Assert.That(states[1]).IsEquivalentTo([JobState.Pending, JobState.Running, JobState.Completed],
            CollectionOrdering.Matching);
        await Assert.That(states[2]).IsEquivalentTo([JobState.Pending, JobState.Running, JobState.Completed],
            CollectionOrdering.Matching);
        await Assert.That(first.Id).IsEqualTo(new JobId(1));
        await Assert.That(second.Id).IsEqualTo(new JobId(2));
        await Assert.That(first.Started).IsEqualTo(start);
        await Assert.That(first.Ended).IsEqualTo(start.AddSeconds(1));
        await Assert.That(second.Started).IsEqualTo(start.AddSeconds(1));
        await Assert.That(second.Ended).IsEqualTo(start.AddSeconds(3));
        await Assert.That(first.EndReason).IsEqualTo(JobEndReason.Completed);
        await Assert.That(asyncOnPool).IsTrue();
        await Assert.That(blockingOnPool).IsFalse();
    }

    [Test, Property("Card", "TEST-JOBS-READ-AND-NOTIFY")]
    public async Task ThrowingHandlerFailedObserverStillNotifiesLaterObserversAndDispatchesAdmittedJob()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit,
            new LimitWriter(JobsLimits.MaxActive).Limit, new LimitWriter(JobsLimits.MaxQueued).Limit);
        int secondObserverCalls = 0;
        int workRuns = 0;
        jobs.Changed += (_, _) => throw new InvalidOperationException("changed boom");
        jobs.HandlerFailed += (_, _) => throw new InvalidOperationException("observer boom");
        jobs.HandlerFailed += (_, _) => Interlocked.Increment(ref secondObserverCalls);

        bool started = jobs.TryStart(_Request("RunsDespiteObservers"), _ =>
        {
            Interlocked.Increment(ref workRuns);
            return ValueTask.CompletedTask;
        }, out JobHandle? first, out JobFailure? failure);

        await Assert.That(started).IsTrue();
        await Assert.That(failure).IsNull();
        await first!.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        await Assert.That(Volatile.Read(ref workRuns)).IsEqualTo(1);
        await Assert.That(Volatile.Read(ref secondObserverCalls)).IsGreaterThanOrEqualTo(1);

        // Slot was released cleanly; a subsequent job starts and completes.
        bool secondStarted = jobs.TryStart(_Request("NextJob"), static _ => ValueTask.CompletedTask,
            out JobHandle? second, out _);
        await Assert.That(secondStarted).IsTrue();
        await second!.Completion.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Test]
    public async Task TheConstructorRefusesALimitOfAnotherDefinition()
    {
        Limit stopWait = new LimitWriter(JobsLimits.StopWait).Limit;

        await Assert.That(() => new JobManager(TimeProvider.System, stopWait)).Throws<ArgumentException>()
            .WithMessageContaining("The limit must be jobs.endedKept, not jobs.stopWait.");
    }

    [Test]
    public async Task TheConstructorRequiresTheRetentionDefinitionEvenWhenTheKeyMatches()
    {
        LimitDefinition canonical = JobsLimits.EndedKept;
        LimitDefinition other = new(canonical.Key, LimitUnits.Bytes, 1, 0, 2, canonical.Texts);
        await Assert.That(() => new JobManager(TimeProvider.System, new LimitWriter(other).Limit))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task BlockedAndThrowingCallbacksDoNotHoldUpShutdown()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        using ManualResetEventSlim releaseCallback = new();
        TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseWork = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource callbackStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource secondReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource signalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<Exception> failed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        jobs.HandlerFailed += (_, error) => failed.TrySetResult(error);
        jobs.TryStart(_Request(), async context =>
        {
            using CancellationTokenRegistration callback = context.Cancellation.Register(() =>
            {
                callbackStarted.SetResult();
                releaseCallback.Wait();
                throw new InvalidOperationException("callback failure");
            });
            ready.SetResult();
            await releaseWork.Task;
        }, out JobHandle? first, out _);
        jobs.TryStart(_Request(), async context =>
        {
            using CancellationTokenRegistration callback = context.Cancellation.Register(() => signalled
                .TrySetResult());
            secondReady.SetResult();
            await releaseWork.Task;
        }, out JobHandle? second, out _);
        TimeSpan watchdog = TimeSpan.FromSeconds(10);
        try
        {
            await Task.WhenAll(ready.Task, secondReady.Task).WaitAsync(watchdog);
            IReadOnlyList<JobSnapshot> left = await Task.Run(async () => await jobs.StopAllAsync(TimeSpan.Zero))
                .WaitAsync(watchdog);
            await Task.WhenAll(signalled.Task, callbackStarted.Task).WaitAsync(watchdog);
            await Assert.That(left.Count).IsEqualTo(2);
            await Assert.That(left.All(static job => job.State == JobState.Running)).IsTrue();
        }
        finally
        {
            releaseCallback.Set();
            releaseWork.TrySetResult();
        }
        await Task.WhenAll(first!.Completion, second!.Completion).WaitAsync(watchdog);
        await Assert.That((await failed.Task.WaitAsync(watchdog)).Message).IsEqualTo("callback failure");
    }

    [Test]
    public async Task ProgressUpdatesLeaveTheJobListVersionAndEventsAlone()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        using HeldJob held = await HeldJob.StartAsync(jobs);
        long before = jobs.Version;
        int changes = 0;
        jobs.Changed += (_, _) => Interlocked.Increment(ref changes);
        held.Context.Progress.SetCount(37);
        await Assert.That(held.Handle.Read().Progress.Count).IsEqualTo(37L);
        await Assert.That(jobs.Version).IsEqualTo(before);
        await Assert.That(changes).IsEqualTo(0);
        await held.ReleaseAsync();
    }

    [Test]
    public async Task ShutdownSnapshotsExcludeTerminalStatesDuringCompletion()
    {
        for (int round = 0; round < 40; round++)
        {
            await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
            using HeldJob held = await HeldJob.StartAsync(jobs);
            Task finishing = Task.Run(held.ReleaseAsync);
            IReadOnlyList<JobSnapshot> left = await jobs.StopAllAsync(TimeSpan.Zero);
            await Assert.That(left.All(static job => job.State is JobState.Pending or JobState.Running)).IsTrue();
            await finishing;
            await Assert.That(await jobs.StopAllAsync(TimeSpan.Zero)).IsEmpty();
        }
    }

    [Test]
    public async Task RetainedHandlesReleaseWorkCaptures()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        (WeakReference asyncTarget, JobHandle asyncJob) = _StartCaptured(jobs, blocking: false);
        (WeakReference blockingTarget, JobHandle blockingJob) = _StartCaptured(jobs, blocking: true);
        await Task.WhenAll(asyncJob.Completion, blockingJob.Completion);
        jobs.Changed += (_, _) =>
        {
            foreach (JobSnapshot pending in jobs.Read().Where(static job => job.State == JobState.Pending))
            {
                jobs.TryCancel(pending.Id, JobEndReason.Cancelled, out _);
            }
        };
        (WeakReference pendingTarget, JobHandle pendingJob) = _StartCaptured(jobs, blocking: false);
        await pendingJob.Completion;
        for (int i = 0; i < 10 && (asyncTarget.IsAlive || blockingTarget.IsAlive || pendingTarget.IsAlive); i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await Task.Yield();
        }
        await Assert.That(asyncTarget.IsAlive || blockingTarget.IsAlive || pendingTarget.IsAlive).IsFalse();
        await Assert.That(pendingJob.Read().State).IsEqualTo(JobState.Cancelled);
        await Assert.That(jobs.Read().Count).IsEqualTo(3);
        GC.KeepAlive(asyncJob);
        GC.KeepAlive(blockingJob);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Target, JobHandle Handle) _StartCaptured(JobManager jobs, bool blocking)
    {
        object target = new();
        JobHandle? handle;
        if (blocking)
        {
            jobs.TryStartBlocking(_Request(), _ => GC.KeepAlive(target), out handle, out _);
        }
        else
        {
            jobs.TryStart(_Request(), _ =>
            {
                GC.KeepAlive(target);
                return ValueTask.CompletedTask;
            }, out handle, out _);
        }
        return (new WeakReference(target), handle!);
    }

    [Test]
    public async Task RetentionReportsTheWinningValueAndNumberRemoved()
    {
        LimitWriter writer = _EndedKept(5);
        await using JobManager jobs = new(TimeProvider.System, writer.Limit);
        for (int i = 0; i < 4; i++)
        {
            await _RunShortAsync(jobs);
        }
        writer.TrySet(LimitValue.Of(1), out _);
        TaskCompletionSource<string> hit = new(TaskCreationOptions.RunContinuationsAsynchronously);
        jobs.LimitHit += (_, message) => hit.TrySetResult(message);
        jobs.Changed += (_, _) =>
        {
            if (jobs.Read() is [{ State: JobState.Completed }])
            {
                writer.TrySet(LimitValue.Off, out _);
            }
        };
        JobHandle last = await _RunShortAsync(jobs);
        string message = await hit.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Assert.That(message).Contains("the 4 oldest ended jobs were removed. Limit: 1 (setting jobs.endedKept)");
        await Assert.That(jobs.Read().Single().Id).IsEqualTo(last.Id);
    }

    [Test]
    public async Task TheConstructorRefusesNull()
    {
        Limit endedKept = _EndedKept().Limit;

        await Assert.That(() => new JobManager(null!, endedKept)).Throws<ArgumentNullException>();
        await Assert.That(() => new JobManager(TimeProvider.System, null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task TheStartsRefuseNullArguments()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);

        await Assert.That(() => jobs.TryStart(null!, static _ => ValueTask.CompletedTask, out _, out _))
            .Throws<ArgumentNullException>();
        await Assert.That(() => jobs.TryStart(_Request(), null!, out _, out _)).Throws<ArgumentNullException>();
        await Assert.That(() => jobs.TryStartBlocking(null!, static _ => { }, out _, out _))
            .Throws<ArgumentNullException>();
        await Assert.That(() => jobs.TryStartBlocking(_Request(), null!, out _, out _)).Throws<ArgumentNullException>();
    }

    [Test]
    [Arguments("UiName", 0, "The job name must have 1 to 200 characters.")]
    [Arguments("UiName", -1, "The job name must have 1 to 200 characters.")]
    [Arguments("UiName", 200, null)]
    [Arguments("UiName", 201, "The job name must have 1 to 200 characters.")]
    [Arguments("Kind", 0, "The job kind must have 1 to 200 characters.")]
    [Arguments("Kind", -1, "The job kind must have 1 to 200 characters.")]
    [Arguments("Kind", 200, null)]
    [Arguments("Kind", 201, "The job kind must have 1 to 200 characters.")]
    [Arguments("Owner", 0, "The job owner must have 1 to 200 characters.")]
    [Arguments("Owner", -1, "The job owner must have 1 to 200 characters.")]
    [Arguments("Owner", 200, null)]
    [Arguments("Owner", 201, "The job owner must have 1 to 200 characters.")]
    [Arguments("CountUnit", 0, "The count unit must have 1 to 200 characters.")]
    [Arguments("CountUnit", -1, "The count unit must have 1 to 200 characters.")]
    [Arguments("CountUnit", 200, null)]
    [Arguments("CountUnit", 201, "The count unit must have 1 to 200 characters.")]
    public async Task ARequestWithAnEmptyOrTooLongNameIsRefused(string field, int length, string? expected)
    {
        // Length -1 stands for one space: refused for every name field including count unit.
        string value = length < 0
            ? " "
            : new string('a', length);
        JobRequest request = field switch
        {
            "UiName" => _Request() with { UiName = value },
            "Kind" => _Request() with { Kind = value },
            "Owner" => _Request() with { Owner = value },
            _ => _Request() with { CountUnit = value },
        };
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);

        bool started = jobs.TryStart(request, static _ => ValueTask.CompletedTask, out JobHandle? job,
            out JobFailure? failure);
        if (job is not null)
        {
            await job.Completion;
        }

        JobFailureCode? expectedCode = expected is null
            ? null
            : JobFailureCode.InvalidRequest;
        await Assert.That(started).IsEqualTo(expected is null);
        await Assert.That(failure?.Message).IsEqualTo(expected);
        await Assert.That(failure?.Code).IsEqualTo(expectedCode);
    }

    [Test]
    public async Task ARequestWithoutDescriptionIsRefusedAndOneWithoutCountUnitIsAccepted()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);

        bool refused = !jobs.TryStart(_Request() with { Description = null! }, static _ => ValueTask.CompletedTask,
            out _, out JobFailure? failure);
        bool accepted = jobs.TryStart(_Request() with { CountUnit = null }, static _ => ValueTask.CompletedTask,
            out JobHandle? job, out _);
        await job!.Completion;

        await Assert.That(refused).IsTrue();
        await Assert.That(failure!.Value.Message).IsEqualTo("The job description must not be null.");
        await Assert.That(accepted).IsTrue();
    }

    [Test]
    public async Task TryStartAfterStopAllAnswersNotAccepting()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        _ = await jobs.StopAllAsync(TimeSpan.Zero);

        bool started = jobs.TryStart(_Request(), static _ => ValueTask.CompletedTask, out _, out JobFailure? failure);
        bool startedBlocking = jobs.TryStartBlocking(_Request(), static _ => { }, out _,
            out JobFailure? blockingFailure);

        await Assert.That(started).IsFalse();
        await Assert.That(startedBlocking).IsFalse();
        await Assert.That(failure!.Value.Code).IsEqualTo(JobFailureCode.NotAccepting);
        await Assert.That(failure.Value.Message).IsEqualTo("The job manager is stopping and starts no new jobs.");
        await Assert.That(blockingFailure!.Value.Code).IsEqualTo(JobFailureCode.NotAccepting);
    }

    [Test]
    public async Task TryStartAfterDisposeAnswersNotAccepting()
    {
        JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        await jobs.DisposeAsync();

        bool started = jobs.TryStart(_Request(), static _ => ValueTask.CompletedTask, out _, out JobFailure? failure);

        await Assert.That(started).IsFalse();
        await Assert.That(failure!.Value.Code).IsEqualTo(JobFailureCode.NotAccepting);
    }

    [Test]
    public async Task IdsStayUniqueUnderConcurrentStarts()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept(long.MinValue).Limit);
        JobHandle[][] handles = new JobHandle[8][];

        // Eight threads start 100 jobs each at the same moment; every id from 1 to 800 must appear once.
        using Barrier barrier = new(8);
        Thread[] threads = new Thread[8];
        for (int thread = 0; thread < threads.Length; thread++)
        {
            int slot = thread;
            threads[slot] = new Thread(() =>
            {
                handles[slot] = new JobHandle[100];
                barrier.SignalAndWait();
                for (int index = 0; index < 100; index++)
                {
                    _ = jobs.TryStart(_Request(), static _ => ValueTask.CompletedTask, out JobHandle? job, out _);
                    handles[slot][index] = job!;
                }
            });
            threads[slot].Start();
        }

        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        long[] ids = [.. handles.SelectMany(static list => list).Select(static job => job.Id.Value).Order()];
        await Task.WhenAll(handles.SelectMany(static list => list).Select(static job => job.Completion));

        await Assert.That(ids).IsEquivalentTo(Enumerable.Range(1, 800).Select(static id => (long)id), CollectionOrdering
            .Matching);
    }

    [Test]
    public async Task ARefusedStartDoesNotBurnAnId()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);

        // An invalid request and a start on a stopping manager are refused before an id is issued.
        _ = jobs.TryStart(_Request() with { UiName = "" }, static _ => ValueTask.CompletedTask, out _, out _);
        JobHandle first = await _RunShortAsync(jobs);
        _ = await jobs.StopAllAsync(TimeSpan.Zero);
        long version = jobs.Version;
        bool started = jobs.TryStart(_Request(), static _ => ValueTask.CompletedTask, out _, out _);

        await Assert.That(first.Id).IsEqualTo(new JobId(1));
        await Assert.That(started).IsFalse();
        await Assert.That(jobs.Version).IsEqualTo(version);
        await Assert.That(jobs.Read().Select(static job => job.Id)).IsEquivalentTo([new JobId(1)]);
    }

    [Test]
    public async Task ABlockingJobThreadIsNamedByKindIdAndName()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        string? name = null;
        CultureInfo? culture = null;

        _ = jobs.TryStartBlocking(new JobRequest("Import", "", "sample.import", "Tests"), _ =>
        {
            name = Thread.CurrentThread.Name;
            culture = CultureInfo.CurrentCulture;
        }, out JobHandle? job, out _);
        await job!.Completion;

        await Assert.That(name).IsEqualTo("sample.import-1-Import");
        await Assert.That(culture).IsEqualTo(CultureInfo.InvariantCulture);
    }

    [Test]
    public async Task AJobDoesNotInheritTheStartersAsyncLocal()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        string? seenAsync = "unset";
        string? seenBlocking = "unset";
        _StarterValue.Value = "starter";

        _ = jobs.TryStart(_Request(), _ =>
        {
            seenAsync = _StarterValue.Value;
            return ValueTask.CompletedTask;
        }, out JobHandle? asyncJob, out _);
        _ = jobs.TryStartBlocking(_Request(), _ => seenBlocking = _StarterValue.Value, out JobHandle? blockingJob,
            out _);
        await asyncJob!.Completion;
        await blockingJob!.Completion;

        await Assert.That(seenAsync).IsNull();
        await Assert.That(seenBlocking).IsNull();
    }

    #endregion

    #region Cancel

    [Test, Property("Card", "TEST-JOBS-CANCEL-PENDING")]
    public async Task ACancelWhilePendingEndsTheJobWithoutRunningTheWork()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        bool ran = false;
        JobState? seenWhenCancelled = null;

        // The first Changed of a start shows the new job Pending; the cancel issued there must stop it before it runs.
        jobs.Changed += (_, _) =>
        {
            foreach (JobSnapshot snapshot in jobs.Read())
            {
                if (snapshot.State == JobState.Pending && seenWhenCancelled is null)
                {
                    seenWhenCancelled = snapshot.State;
                    _ = jobs.TryCancel(snapshot.Id, JobEndReason.Cancelled, out _);
                }
            }
        };
        _ = jobs.TryStart(_Request(), _ =>
        {
            ran = true;
            return ValueTask.CompletedTask;
        }, out JobHandle? job, out _);
        await job!.Completion;
        JobSnapshot snapshot = job.Read();

        await Assert.That(seenWhenCancelled).IsEqualTo(JobState.Pending);
        await Assert.That(snapshot.State).IsEqualTo(JobState.Cancelled);
        await Assert.That(snapshot.EndReason).IsEqualTo(JobEndReason.Cancelled);
        await Assert.That(snapshot.Started).IsNull();
        await Assert.That(snapshot.Ended).IsNotNull();
        await Assert.That(ran).IsFalse();
    }

    [Test]
    public async Task CancelOfAnUnknownIdAnswersNotFound()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);

        bool cancelled = jobs.TryCancel(new JobId(99), JobEndReason.Cancelled, out JobFailure? failure);

        await Assert.That(cancelled).IsFalse();
        await Assert.That(failure!.Value.Code).IsEqualTo(JobFailureCode.NotFound);
        await Assert.That(failure.Value.Message).IsEqualTo("Job 99 does not exist.");
    }

    [Test]
    public async Task CancelOfAnEndedJobAnswersAlreadyEndedWithTheStateWord()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        JobHandle job = await _RunShortAsync(jobs, "Import");

        bool cancelled = jobs.TryCancel(job.Id, JobEndReason.Cancelled, out JobFailure? failure);

        await Assert.That(cancelled).IsFalse();
        await Assert.That(failure!.Value.Code).IsEqualTo(JobFailureCode.AlreadyEnded);
        await Assert.That(failure.Value.Message).IsEqualTo("Job 1 (Import) has already ended: completed");
    }

    [Test]
    [Arguments(JobEndReason.None)]
    [Arguments(JobEndReason.Completed)]
    [Arguments(JobEndReason.Failed)]
    public async Task CancelWithAnOutcomeReasonIsACallerBug(JobEndReason reason)
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);

        await Assert.That(() => jobs.TryCancel(new JobId(1), reason, out _)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task TheFirstCancelReasonWins()
    {
        // The work ignores its token until both cancels are in. A work that ended on the first cancel would let the
        // second
        // cancel read AlreadyEnded whenever the job finished first, which depends on thread timing under load.
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        using ManualResetEventSlim bothCancelsIn = new();
        TaskCompletionSource running = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!jobs.TryStartBlocking(new JobRequest("Held", "Waits for the test", "test.held", "Tests", null), context =>
            {
                _ = running.TrySetResult();
                _ = bothCancelsIn.Wait(TimeSpan.FromSeconds(10));
                context.Cancellation.ThrowIfCancellationRequested();
            }, out JobHandle? job, out JobFailure? failure))
        {
            throw new InvalidOperationException(failure.Value.Message);
        }

        await running.Task.WaitAsync(TimeSpan.FromSeconds(10));
        bool first = jobs.TryCancel(job.Id, JobEndReason.Superseded, out _);
        bool second = jobs.TryCancel(job.Id, JobEndReason.Cancelled, out _);
        bothCancelsIn.Set();
        await job.Completion;
        JobSnapshot snapshot = job.Read();

        await Assert.That(first).IsTrue();
        await Assert.That(second).IsTrue();
        await Assert.That(snapshot.State).IsEqualTo(JobState.Cancelled);
        await Assert.That(snapshot.EndReason).IsEqualTo(JobEndReason.Superseded);
    }

    [Test]
    [Category("Slow")]
    public async Task ACancelRacingAOneInstructionJobNeverCorruptsTheEndedSnapshot()
    {
        // Slow by design: 10,000 rounds of a start racing a cancel from a second thread, so both orders of the claim
        // occur.
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        const int rounds = 10_000;
        using Barrier barrier = new(2);
        Thread canceller = new(() =>
        {
            for (int round = 1; round <= rounds; round++)
            {
                barrier.SignalAndWait();
                _ = jobs.TryCancel(new JobId(round), JobEndReason.Cancelled, out _);
                barrier.SignalAndWait();
            }
        })
        { IsBackground = true };
        canceller.Start();
        int broken = 0;

        for (int round = 1; round <= rounds; round++)
        {
            StrongBox<bool> ran = new(false);
            barrier.SignalAndWait();
            _ = jobs.TryStart(_Request(), _ =>
            {
                Volatile.Write(ref ran.Value, true);
                return ValueTask.CompletedTask;
            }, out JobHandle? job, out _);
            barrier.SignalAndWait();
            await job!.Completion;

            JobSnapshot snapshot = job.Read();
            bool consistent = (snapshot.Started is not null) == Volatile.Read(ref ran.Value)
                && snapshot.Ended >= snapshot.Created
                && snapshot.EndReason is JobEndReason.Completed or JobEndReason.Cancelled;
            if (!consistent)
            {
                broken++;
            }

            _ = jobs.RemoveEnded();
        }

        canceller.Join();
        await Assert.That(broken).IsEqualTo(0);
    }

    [Test]
    public async Task AJobThatCompletesAfterACancelRequestKeepsTheRequestedReason()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        using ManualResetEventSlim running = new();
        using ManualResetEventSlim gate = new();

        // The work ignores its token: it waits for the gate and then returns normally.
        _ = jobs.TryStartBlocking(_Request(), _ =>
        {
            running.Set();
            gate.Wait();
        }, out JobHandle? job, out _);
        running.Wait();
        _ = jobs.TryCancel(job!.Id, JobEndReason.Superseded, out _);
        gate.Set();
        await job.Completion;
        JobSnapshot snapshot = job.Read();

        await Assert.That(snapshot.State).IsEqualTo(JobState.Completed);
        await Assert.That(snapshot.EndReason).IsEqualTo(JobEndReason.Superseded);
    }

    [Test]
    public async Task AnOperationCanceledExceptionOfAnotherTokenIsAFailure()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        using CancellationTokenSource other = new();
        await other.CancelAsync();
        CancellationToken foreign = other.Token;

        _ = jobs.TryStart(_Request(), _ => throw new OperationCanceledException("Stopped elsewhere.", foreign), out JobHandle? job,
            out _);
        await job!.Completion;
        JobSnapshot snapshot = job.Read();

        await Assert.That(snapshot.State).IsEqualTo(JobState.Failed);
        await Assert.That(snapshot.EndReason).IsEqualTo(JobEndReason.Failed);
        await Assert.That(snapshot.FailureReason).IsEqualTo("OperationCanceledException: Stopped elsewhere.");
    }

    [Test]
    public async Task ACancelSeenThroughALinkedTokenIsACancel()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        using CancellationTokenSource timeout = new();
        using SemaphoreSlim started = new(0, 2);

        _ = jobs.TryStart(_Request("Async"), async context =>
        {
            using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(context.Cancellation,
                timeout.Token);
            _ = started.Release();
            await Task.Delay(Timeout.Infinite, linked.Token);
        }, out JobHandle? asyncJob, out _);
        _ = jobs.TryStartBlocking(_Request("Blocking"), context =>
        {
            using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(context.Cancellation,
                timeout.Token);
            _ = started.Release();
            linked.Token.WaitHandle.WaitOne();
            linked.Token.ThrowIfCancellationRequested();
        }, out JobHandle? blockingJob, out _);
        await started.WaitAsync(TimeSpan.FromSeconds(10));
        await started.WaitAsync(TimeSpan.FromSeconds(10));
        _ = jobs.TryCancel(asyncJob!.Id, JobEndReason.Cancelled, out _);
        _ = jobs.TryCancel(blockingJob!.Id, JobEndReason.Cancelled, out _);
        await asyncJob.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        await blockingJob.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(asyncJob.Read().State).IsEqualTo(JobState.Cancelled);
        await Assert.That(blockingJob.Read().State).IsEqualTo(JobState.Cancelled);
        await Assert.That(asyncJob.Read().FailureReason).IsNull();
    }

    #endregion

    #region Failure

    /// <summary>An exception whose message getter throws, as foreign work may raise.</summary>
    private sealed class HostileMessageException : Exception
    {
        /// <summary>Throws instead of returning a message.</summary>
        public override string Message => throw new InvalidOperationException("no message");
    }

    [Test]
    public async Task AFailureWhoseMessageThrowsStillEndsTheJob()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);

        _ = jobs.TryStart(_Request("Async"), static _ => throw new HostileMessageException(), out JobHandle? asyncJob,
            out _);
        _ = jobs.TryStartBlocking(_Request("Blocking"), static _ => throw new HostileMessageException(),
            out JobHandle? blockingJob, out _);
        await asyncJob!.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        await blockingJob!.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(asyncJob.Read().State).IsEqualTo(JobState.Failed);
        await Assert.That(asyncJob.Read().FailureReason).IsEqualTo("HostileMessageException: (the message could not be read)");
        await Assert.That(blockingJob.Read().FailureReason).IsEqualTo("HostileMessageException: (the message could not be read)");
    }

    [Test, Property("Card", "TEST-JOBS-FAILURE")]
    [NotInParallel("unobserved-task-exceptions")]
    public async Task AThrowingJobEndsFailedWithAOneLineReasonAndTheManagerGoesOn()
    {
        // NotInParallel: the test subscribes the process-wide UnobservedTaskException and forces a collection, so
        // another
        // test's unobserved exception would be counted here.
        int unobserved = 0;
        EventHandler<UnobservedTaskExceptionEventArgs> handler = (_, _) => Interlocked.Increment(ref unobserved);
        TaskScheduler.UnobservedTaskException += handler;
        try
        {
            await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);

            _ = jobs.TryStart(_Request("Async"), static async _ =>
            {
                await Task.Yield();
                throw new IOException("disk full");
            }, out JobHandle? asyncJob, out _);
            _ = jobs.TryStartBlocking(_Request("Blocking"), static _ => throw new IOException("disk\r\nfull"), out JobHandle? blockingJob,
                out _);
            await asyncJob!.Completion;
            await blockingJob!.Completion;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            JobHandle after = await _RunShortAsync(jobs, "After");

            JobSnapshot asyncSnapshot = asyncJob.Read();
            JobSnapshot blockingSnapshot = blockingJob.Read();
            await Assert.That(asyncSnapshot.State).IsEqualTo(JobState.Failed);
            await Assert.That(asyncSnapshot.EndReason).IsEqualTo(JobEndReason.Failed);
            await Assert.That(asyncSnapshot.FailureReason).IsEqualTo("IOException: disk full");
            await Assert.That(blockingSnapshot.State).IsEqualTo(JobState.Failed);
            await Assert.That(blockingSnapshot.FailureReason).IsEqualTo("IOException: disk  full");
            await Assert.That(asyncJob.Completion.IsCompletedSuccessfully).IsTrue();
            await Assert.That(blockingJob.Completion.IsCompletedSuccessfully).IsTrue();
            await Assert.That(after.State).IsEqualTo(JobState.Completed);
            await Assert.That(Volatile.Read(ref unobserved)).IsEqualTo(0);
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= handler;
        }
    }

    #endregion

    #region Retention and removal

    [Test, Property("Card", "TEST-JOBS-RETENTION")]
    public async Task TheListKeepsTheRunningJobAndTheNewestEndedJobs()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept(3).Limit);
        using HeldJob running = await HeldJob.StartAsync(jobs, "Running");

        for (int index = 1; index <= 5; index++)
        {
            _ = await _RunShortAsync(jobs, Invariant($"Ended {index}"));
        }

        string[] names = [.. jobs.Read().Select(static job => job.Request.UiName)];
        await running.ReleaseAsync();

        await Assert.That(names).IsEquivalentTo(["Running", "Ended 5", "Ended 4", "Ended 3"], CollectionOrdering.Matching);
    }

    [Test, Property("Card", "TEST-JOBS-RETENTION-REMOVE")]
    public async Task RemovingTakesEndedJobsOnlyAndCountsThem()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        JobHandle first = await _RunShortAsync(jobs, "First");
        _ = await _RunShortAsync(jobs, "Second");
        using HeldJob running = await HeldJob.StartAsync(jobs, "Running");

        bool removedEnded = jobs.TryRemove(first.Id, out _);
        bool removedRunning = jobs.TryRemove(running.Handle.Id, out JobFailure? failure);
        int removed = jobs.RemoveEnded();
        string[] left = [.. jobs.Read().Select(static job => job.Request.UiName)];
        int removedAgain = jobs.RemoveEnded();
        await running.ReleaseAsync();

        await Assert.That(removedEnded).IsTrue();
        await Assert.That(removedRunning).IsFalse();
        await Assert.That(failure!.Value.Code).IsEqualTo(JobFailureCode.StillRunning);
        await Assert.That(removed).IsEqualTo(1);
        await Assert.That(left).IsEquivalentTo(["Running"]);
        await Assert.That(removedAgain).IsEqualTo(0);
    }

    [Test, Property("Card", "TEST-JOBS-LIMIT-ENDED-KEPT")]
    public async Task TheEndedLimitTrimsTheOldestAndReportsOnceAndOffKeepsAll()
    {
        LimitWriter writer = new(JobsLimits.EndedKept);
        _ = writer.TrySet(LimitValue.Of(3), out _);
        await using JobManager jobs = new(TimeProvider.System, writer.Limit);
        List<string> hits = [];
        TaskCompletionSource firstHit = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // LimitHit is raised after the job's Completion, so the test waits for the hit itself.
        jobs.LimitHit += (_, sentence) =>
        {
            lock (hits)
            {
                hits.Add(sentence);
            }

            _ = firstHit.TrySetResult();
        };

        // At the limit: three ended jobs stay, nothing is reported.
        for (int index = 1; index <= 3; index++)
        {
            _ = await _RunShortAsync(jobs);
        }

        int keptAtLimit = jobs.Read().Count;
        int hitsAtLimit = hits.Count;

        // One above: the oldest leaves, the trim is reported once; a further trim stays silent.
        _ = await _RunShortAsync(jobs);
        await firstHit.Task.WaitAsync(TimeSpan.FromSeconds(10));
        long[] idsAbove = [.. jobs.Read().Select(static job => job.Id.Value)];
        _ = await _RunShortAsync(jobs);

        // Off: 2,000 ended jobs all stay.
        LimitWriter offWriter = new(JobsLimits.EndedKept);
        _ = offWriter.TrySet(LimitValue.Off, out _);
        await using JobManager unbounded = new(TimeProvider.System, offWriter.Limit);
        int offHits = 0;
        unbounded.LimitHit += (_, _) => offHits++;
        for (int index = 0; index < 2_000; index++)
        {
            _ = await _RunShortAsync(unbounded);
        }

        await Assert.That(keptAtLimit).IsEqualTo(3);
        await Assert.That(hitsAtLimit).IsEqualTo(0);
        await Assert.That(idsAbove).IsEquivalentTo([4L, 3L, 2L], CollectionOrdering.Matching);
        await Assert.That(hits).Count().IsEqualTo(1);
        await Assert.That(hits[0]).IsEqualTo(
            "The job list held 4 ended jobs, so the oldest ended job was removed. Limit: 3 (setting jobs.endedKept). "
            + "Change the setting jobs.endedKept, or the value the application passes when it creates the job manager.");
        await Assert.That(unbounded.Read().Count).IsEqualTo(2_000);
        await Assert.That(offHits).IsEqualTo(0);
    }

    [Test]
    public async Task LimitHitIsRaisedOnlyOncePerManager()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept(1).Limit);
        int hits = 0;
        TaskCompletionSource firstHit = new(TaskCreationOptions.RunContinuationsAsynchronously);
        jobs.LimitHit += (_, _) =>
        {
            _ = Interlocked.Increment(ref hits);
            _ = firstHit.TrySetResult();
        };

        // Three trims happen; LimitHit follows the job's Completion, so the test waits for the first hit itself.
        for (int index = 0; index < 4; index++)
        {
            _ = await _RunShortAsync(jobs);
        }

        await firstHit.Task.WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(Volatile.Read(ref hits)).IsEqualTo(1);
    }

    [Test]
    public async Task AnEndedLimitLoweredLiveTrimsAtTheNextEnd()
    {
        LimitWriter writer = _EndedKept();
        await using JobManager jobs = new(TimeProvider.System, writer.Limit);
        for (int index = 0; index < 5; index++)
        {
            _ = await _RunShortAsync(jobs);
        }

        _ = writer.TrySet(LimitValue.Of(2), out _);
        int beforeNextEnd = jobs.Read().Count;
        _ = await _RunShortAsync(jobs);
        long[] ids = [.. jobs.Read().Select(static job => job.Id.Value)];

        await Assert.That(beforeNextEnd).IsEqualTo(5);
        await Assert.That(ids).IsEquivalentTo([6L, 5L], CollectionOrdering.Matching);
    }

    [Test]
    public async Task TheEndedLimitAtOneKeepsOneEndedJob()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept(1).Limit);

        _ = await _RunShortAsync(jobs);
        _ = await _RunShortAsync(jobs);
        long[] ids = [.. jobs.Read().Select(static job => job.Id.Value)];

        await Assert.That(ids).IsEquivalentTo([2L]);
    }

    [Test]
    public async Task TryRemoveOfARunningJobAnswersStillRunning()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        using HeldJob held = await HeldJob.StartAsync(jobs);

        bool removed = jobs.TryRemove(held.Handle.Id, out JobFailure? failure);
        await held.ReleaseAsync();

        await Assert.That(removed).IsFalse();
        await Assert.That(failure!.Value.Message).IsEqualTo("Job 1 (Held) is still running; cancel it and wait for its end first.");
    }

    [Test]
    public async Task TryRemoveOfAPendingJobAnswersStillPending()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        JobFailure? failure = null;
        bool tried = false;

        // The first Changed of a start shows the job Pending; a remove there is refused with the word "pending".
        jobs.Changed += (_, _) =>
        {
            if (!tried)
            {
                tried = true;
                _ = jobs.TryRemove(new JobId(1), out failure);
            }
        };
        JobHandle job = await _RunShortAsync(jobs);

        await Assert.That(job.State).IsEqualTo(JobState.Completed);
        await Assert.That(failure!.Value.Code).IsEqualTo(JobFailureCode.StillRunning);
        await Assert.That(failure.Value.Message).IsEqualTo("Job 1 (Job) is still pending; cancel it and wait for its end first.");
    }

    [Test]
    public async Task TryRemoveOfAnUnknownIdAnswersNotFound()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);

        bool removed = jobs.TryRemove(new JobId(5), out JobFailure? failure);

        await Assert.That(removed).IsFalse();
        await Assert.That(failure!.Value.Code).IsEqualTo(JobFailureCode.NotFound);
        await Assert.That(failure.Value.Message).IsEqualTo("Job 5 does not exist.");
    }

    [Test]
    public async Task RemoveEndedOnAnEmptyListReturnsZero()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        long version = jobs.Version;

        int removed = jobs.RemoveEnded();

        await Assert.That(removed).IsEqualTo(0);
        await Assert.That(jobs.Version).IsEqualTo(version);
    }

    [Test]
    public async Task AHandleStaysReadableAfterItsJobWasRemoved()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        JobHandle job = await _RunShortAsync(jobs, "Gone");

        _ = jobs.TryRemove(job.Id, out _);
        bool listed = jobs.TryRead(job.Id, out _);
        JobSnapshot snapshot = job.Read();

        await Assert.That(listed).IsFalse();
        await Assert.That(snapshot.Request.UiName).IsEqualTo("Gone");
        await Assert.That(snapshot.State).IsEqualTo(JobState.Completed);
    }

    #endregion

    #region Reads and version

    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task ReadListsActiveInStartOrderThenEndedNewestFirst(int endedCount)
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        List<string> expected = [];
        using HeldJob firstRunning = await HeldJob.StartAsync(jobs, "Running 1");
        for (int index = 1; index <= endedCount; index++)
        {
            _ = await _RunShortAsync(jobs, Invariant($"Ended {index}"));
            expected.Insert(0, Invariant($"Ended {index}"));
        }

        using HeldJob secondRunning = await HeldJob.StartAsync(jobs, "Running 2");
        expected.InsertRange(0, ["Running 1", "Running 2"]);

        string[] names = [.. jobs.Read().Select(static job => job.Request.UiName)];
        await firstRunning.ReleaseAsync();
        await secondRunning.ReleaseAsync();

        await Assert.That(names).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    [Test]
    public async Task TryReadOfAnUnknownIdReturnsFalse()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        JobHandle job = await _RunShortAsync(jobs);

        bool unknown = jobs.TryRead(new JobId(2), out JobSnapshot? missing);
        bool known = jobs.TryRead(job.Id, out JobSnapshot? found);

        await Assert.That(unknown).IsFalse();
        await Assert.That(missing).IsNull();
        await Assert.That(known).IsTrue();
        await Assert.That(found!.Id).IsEqualTo(job.Id);
    }

    [Test]
    public async Task VersionGrowsByOnePerAddStateChangeAndRemove()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        long start = jobs.Version;

        // Add, Running, and the end are three changes; a remove is one more; RemoveEnded of one more ended job is one.
        JobHandle first = await _RunShortAsync(jobs);
        long afterRun = jobs.Version;
        _ = jobs.TryRemove(first.Id, out _);
        long afterRemove = jobs.Version;
        _ = await _RunShortAsync(jobs);
        _ = jobs.RemoveEnded();
        long afterRemoveEnded = jobs.Version;

        await Assert.That(start).IsEqualTo(0L);
        await Assert.That(afterRun).IsEqualTo(3L);
        await Assert.That(afterRemove).IsEqualTo(4L);
        await Assert.That(afterRemoveEnded).IsEqualTo(8L);
    }

    #endregion

    #region Events

    [Test]
    public async Task ChangedIsRaisedOutsideTheStateChangeAndAThrowingHandlerGoesToHandlerFailed()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        List<Exception> failures = [];
        List<long> versionsSeen = [];
        TaskCompletionSource thirdSeen = new(TaskCreationOptions.RunContinuationsAsynchronously);
        jobs.HandlerFailed += (_, exception) => failures.Add(exception);
        jobs.Changed += static (_, _) => throw new InvalidOperationException("handler broke");

        // The second handler runs although the first threw, and it can read the manager: the change is already
        // published.
        // The end's Changed follows the Completion, so the test waits for the third one itself.
        jobs.Changed += (_, _) =>
        {
            versionsSeen.Add(jobs.Version);
            if (versionsSeen.Count == 3)
            {
                _ = thirdSeen.TrySetResult();
            }
        };
        JobHandle job = await _RunShortAsync(jobs);
        await thirdSeen.Task.WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(job.State).IsEqualTo(JobState.Completed);
        await Assert.That(versionsSeen).IsEquivalentTo([1L, 2L, 3L], CollectionOrdering.Matching);
        await Assert.That(failures).Count().IsEqualTo(3);
        await Assert.That(failures[0].Message).IsEqualTo("handler broke");
    }

    [Test]
    public async Task AThrowingLimitHitHandlerGoesToHandlerFailed()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept(1).Limit);
        List<Exception> failures = [];
        int secondHandler = 0;
        TaskCompletionSource secondRan = new(TaskCreationOptions.RunContinuationsAsynchronously);
        jobs.HandlerFailed += (_, exception) => failures.Add(exception);
        jobs.LimitHit += static (_, _) => throw new InvalidOperationException("limit handler broke");
        jobs.LimitHit += (_, _) =>
        {
            secondHandler++;
            _ = secondRan.TrySetResult();
        };

        // The trim of the second end is reported after its Completion, so the test waits for the second handler itself.
        _ = await _RunShortAsync(jobs);
        _ = await _RunShortAsync(jobs);
        await secondRan.Task.WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(secondHandler).IsEqualTo(1);
        await Assert.That(failures).Count().IsEqualTo(1);
        await Assert.That(failures[0].Message).IsEqualTo("limit handler broke");
    }

    [Test]
    public async Task CompletionCompletesAfterTheEndStateIsVisible()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        int early = 0;

        // A continuation of Completion must already find the job ended and in the ended part of the list.
        for (int round = 0; round < 100; round++)
        {
            _ = jobs.TryStart(_Request(), static _ => ValueTask.CompletedTask, out JobHandle? job, out _);
            Task check = job!.Completion.ContinueWith(
                completed =>
                {
                    bool listedEnded = jobs.TryRead(job.Id, out JobSnapshot? snapshot) && snapshot.State == JobState
                        .Completed;
                    if (job.State != JobState.Completed || !listedEnded)
                    {
                        _ = Interlocked.Increment(ref early);
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            await check;
        }

        await Assert.That(early).IsEqualTo(0);
    }

    #endregion

    #region Stop and dispose

    [Test]
    public async Task StopAllCancelsWithShutdownAndReturnsNothingWhenAllEnd()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        using HeldJob held = await HeldJob.StartAsync(jobs);

        IReadOnlyList<JobSnapshot> left = await jobs.StopAllAsync(TimeSpan.FromSeconds(10));
        JobSnapshot snapshot = held.Handle.Read();

        await Assert.That(left).IsEmpty();
        await Assert.That(snapshot.State).IsEqualTo(JobState.Cancelled);
        await Assert.That(snapshot.EndReason).IsEqualTo(JobEndReason.Shutdown);
    }

    [Test]
    public async Task StopAllReturnsTheJobThatIgnoresItsCancel()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        using ManualResetEventSlim running = new();
        using ManualResetEventSlim gate = new();
        _ = jobs.TryStartBlocking(_Request("Stubborn"), _ =>
        {
            running.Set();
            gate.Wait();
        }, out JobHandle? job, out _);
        running.Wait();

        IReadOnlyList<JobSnapshot> left = await jobs.StopAllAsync(TimeSpan.FromMilliseconds(50));
        gate.Set();
        await job!.Completion;

        await Assert.That(left).Count().IsEqualTo(1);
        await Assert.That(left[0].Request.UiName).IsEqualTo("Stubborn");
        await Assert.That(left[0].State).IsEqualTo(JobState.Running);
        await Assert.That(job.Read().EndReason).IsEqualTo(JobEndReason.Shutdown);
    }

    [Test]
    public async Task StopAllRefusesANegativeWait()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);

        await Assert.That(async () => await jobs.StopAllAsync(TimeSpan.FromMilliseconds(-2)))
            .Throws<ArgumentOutOfRangeException>();
        IReadOnlyList<JobSnapshot> infinite = await jobs.StopAllAsync(Timeout.InfiniteTimeSpan);

        await Assert.That(infinite).IsEmpty();
    }

    [Test]
    public async Task StopAllRefusesAWaitAboveTheTimerMaximumAndStopsNothing()
    {
        await using JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        TimeSpan maximum = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

        await Assert.That(async () => await jobs.StopAllAsync(maximum + TimeSpan.FromMilliseconds(1)))
            .Throws<ArgumentOutOfRangeException>();
        bool startedAfterRefusal = jobs.TryStart(_Request(), static _ => ValueTask.CompletedTask, out JobHandle? job,
            out _);
        await job!.Completion;
        IReadOnlyList<JobSnapshot> atMaximum = await jobs.StopAllAsync(maximum);

        await Assert.That(startedAfterRefusal).IsTrue();
        await Assert.That(atMaximum).IsEmpty();
    }

    [Test]
    public async Task StopAllAfterDisposeStillWaitsForTheCancelledJobs()
    {
        JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        using HeldJob held = await HeldJob.StartAsync(jobs);

        await jobs.DisposeAsync();
        IReadOnlyList<JobSnapshot> left = await jobs.StopAllAsync(TimeSpan.FromSeconds(10));

        await Assert.That(left).IsEmpty();
        await Assert.That(held.Handle.State).IsEqualTo(JobState.Cancelled);
        await Assert.That(held.Handle.Read().EndReason).IsEqualTo(JobEndReason.Shutdown);
    }

    [Test]
    public async Task DisposeAsyncIsIdempotent()
    {
        JobManager jobs = new(TimeProvider.System, _EndedKept().Limit);
        using HeldJob held = await HeldJob.StartAsync(jobs);

        await jobs.DisposeAsync();
        await jobs.DisposeAsync();
        await held.Handle.Completion;

        await Assert.That(held.Handle.Read().EndReason).IsEqualTo(JobEndReason.Shutdown);
        await Assert.That(held.Handle.State).IsEqualTo(JobState.Cancelled);
    }

    #endregion
}
