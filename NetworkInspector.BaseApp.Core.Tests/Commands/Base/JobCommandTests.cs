// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands.Base;

/// <summary>The job commands: cancel as a request, clear with confirm, the failure mapping, and the item's
/// marks.</summary>
internal sealed class JobCommandTests
{
    #region Helpers

    /// <summary>A wait long enough for a slow machine.</summary>
    private static readonly TimeSpan _Wait = TimeSpan.FromSeconds(30);

    /// <summary>Starts a job that ends at once.</summary>
    /// <param name="jobs">The manager.</param>
    /// <param name="name">The display name.</param>
    /// <returns>The handle.</returns>
    private static JobHandle _Quick(JobManager jobs, string name)
    {
        if (!jobs.TryStart(new JobRequest(name, "Ends at once.", "test", "Test Owner"), static _ => ValueTask.CompletedTask, out JobHandle? job,
            out JobFailure? failure))
        {
            throw new InvalidOperationException(failure.Value.Message);
        }

        return job;
    }

    /// <summary>Starts a job that loops until cancelled, checking its token after each opening of
    /// <paramref name="tick"/>.</summary>
    /// <param name="jobs">The manager.</param>
    /// <param name="name">The display name.</param>
    /// <param name="tick">Opened by the test; the job checks its token after every opening.</param>
    /// <returns>The handle, once the job runs (a pending job would end at once when cancelled).</returns>
    private static async Task<JobHandle> _LoopingAsync(JobManager jobs, string name, SemaphoreSlim tick)
    {
        using SemaphoreSlim started = new(0);
        if (!jobs.TryStart(new JobRequest(name, "Loops until cancelled.", "test", "Test Owner"), async context =>
        {
            _ = started.Release();
            while (true)
            {
                await tick.WaitAsync(CancellationToken.None);
                context.Cancellation.ThrowIfCancellationRequested();
            }
        }, out JobHandle? job, out JobFailure? failure))
        {
            throw new InvalidOperationException(failure.Value.Message);
        }

        if (!await started.WaitAsync(_Wait))
        {
            throw new TimeoutException("The job did not start.");
        }

        return job;
    }

    #endregion

    #region Cards

    [Test, Property("Card", "TEST-JOBS-CANCEL")]
    public async Task CancelReturnsAtOnceAndEndedJobIsInvalidState()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        for (int index = 0; index < 6; index++)
        {
            await _Quick(harness.Jobs, Invariant($"Before {index}")).Completion.WaitAsync(_Wait);
        }

        using SemaphoreSlim tick = new(0);
        JobHandle import = await _LoopingAsync(harness.Jobs, "Import", tick);

        // The cancel answers while the job still runs: it ends only at its next check.
        CommandResult<JobItem> cancelled = await pipeline.Run(JobCommands.Cancel, new JobIdParameters(7));
        bool runningAfterCancel = import.State == JobState.Running;
        tick.Release();
        await import.Completion.WaitAsync(_Wait).ContinueWith(static _ => { }, TaskScheduler.Default);
        CommandResult<JobItem> again = await pipeline.Run(JobCommands.Cancel, new JobIdParameters(7));

        await Assert.That(import.Id.Value).IsEqualTo(7);
        await Assert.That(cancelled.IsOk).IsTrue();
        await Assert.That(runningAfterCancel).IsTrue();
        await Assert.That(import.State).IsEqualTo(JobState.Cancelled);
        await Assert.That(again.Error).IsEqualTo(new CommandError(CommandErrorCode.InvalidState, "Job 7 (Import) has already ended: cancelled"));
    }

    [Test, Property("Card", "TEST-JOBS-COMMANDS-CLEAR")]
    public async Task ClearEndedNeedsConfirmFromAgents()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        await _Quick(harness.Jobs, "One").Completion.WaitAsync(_Wait);
        await _Quick(harness.Jobs, "Two").Completion.WaitAsync(_Wait);

        JsonCommandAnswer refused = await pipeline.Run("jobs.clearEnded", origin: CommandOrigin.Rest);
        int afterRefused = harness.Jobs.Read().Count;
        JsonCommandAnswer dryRun = await pipeline.Run("jobs.clearEnded", origin: CommandOrigin.Rest, options: new CommandCallOptions(
            DryRun: true));
        int afterDryRun = harness.Jobs.Read().Count;
        JsonCommandAnswer confirmed = await pipeline.Run("jobs.clearEnded", origin: CommandOrigin.Rest,
            options: new CommandCallOptions(Confirm: true));

        await Assert.That(Expect.Error(refused).Parameter).IsEqualTo("confirm");
        await Assert.That(afterRefused).IsEqualTo(2);
        await Assert.That(dryRun.ResultJson).IsEqualTo("{\"count\":2}");
        await Assert.That(afterDryRun).IsEqualTo(2);
        await Assert.That(confirmed.ResultJson).IsEqualTo("{\"count\":2}");
        await Assert.That(harness.Jobs.Read().Count).IsEqualTo(0);
    }

    #endregion

    #region Code tests

    [Test]
    public async Task UnknownIdIsNotFound()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());

        CommandResult<JobItem> read = await pipeline.Run(JobCommands.Read, new JobIdParameters(42));
        CommandResult<JobItem> cancel = await pipeline.Run(JobCommands.Cancel, new JobIdParameters(42));
        CommandResult<JobItem> zero = await pipeline.Run(JobCommands.Remove, new JobIdParameters(0));

        await Assert.That(read.Error).IsEqualTo(new CommandError(CommandErrorCode.NotFound, "Job 42 does not exist.", "id"));
        await Assert.That(cancel.Error.Code).IsEqualTo(CommandErrorCode.NotFound);
        await Assert.That(zero.Error.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(zero.Error.Parameter).IsEqualTo("id");
    }

    [Test]
    public async Task RemoveRunningIsInvalidState()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        using SemaphoreSlim tick = new(0);
        JobHandle running = await _LoopingAsync(harness.Jobs, "Import", tick);

        CommandResult<JobItem> removed = await pipeline.Run(JobCommands.Remove, new JobIdParameters(running.Id.Value));
        _ = harness.Jobs.TryCancel(running.Id, JobEndReason.Cancelled, out _);
        tick.Release();
        await running.Completion.WaitAsync(_Wait).ContinueWith(static _ => { }, TaskScheduler.Default);

        await Assert.That(removed.Error.Code).IsEqualTo(CommandErrorCode.InvalidState);
        await Assert.That(harness.Jobs.TryRead(running.Id, out _)).IsTrue();
    }

    [Test]
    public async Task ListNewestEndedLast()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        await _Quick(harness.Jobs, "Old").Completion.WaitAsync(_Wait);
        await _Quick(harness.Jobs, "New").Completion.WaitAsync(_Wait);
        using SemaphoreSlim tick = new(0);
        JobHandle running = await _LoopingAsync(harness.Jobs, "Running", tick);

        CommandResult<ReadPage<JobItem>> list = await pipeline.Run(JobCommands.List, new());
        _ = harness.Jobs.TryCancel(running.Id, JobEndReason.Cancelled, out _);
        tick.Release();
        await running.Completion.WaitAsync(_Wait).ContinueWith(static _ => { }, TaskScheduler.Default);

        // The running job first, then the ended jobs newest first.
        await Assert.That(list.Value!.Entries.Select(static job => job.UiName).ToArray()).IsEquivalentTo(["Running", "New", "Old"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task JobItemMarksUiNameDescriptionStatusFailureReasonAndInstanceName()
    {
        string[] marked = PipelineRuns.UntrustedMembers(typeof(JobItem));

        await Assert.That(marked).IsEquivalentTo(["Description", "FailureReason", "InstanceName", "Status", "UiName"], CollectionOrdering.Matching);
    }

    #endregion

    #region Instance filter

    [Test, Property("Card", "TEST-INSTANCE-ENTRIES-FORM")]
    [Arguments("jobs.list")]
    [Arguments("messages.list")]
    public async Task AMalformedInstanceFilterIsRefusedNamingTheForm(string command)
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());

        JsonCommandAnswer refused = await pipeline.Run(command, "{\"instance\":\"counter 1\"}");

        await Assert.That(Expect.Error(refused)).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            "The instance 'counter 1' is not of the form kind:instance.", "instance"));
    }

    #endregion

    #region States and text

    /// <summary>Starts a job and waits until it ended.</summary>
    /// <param name="jobs">The manager.</param>
    /// <param name="name">The display name.</param>
    /// <param name="kind">The job kind.</param>
    /// <param name="work">The work.</param>
    /// <returns>A task.</returns>
    private static async Task _EndedAsync(JobManager jobs, string name, string kind, JobWork work)
    {
        if (!jobs.TryStart(new JobRequest(name, "Ends at once.", kind, "Test Owner"), work, out JobHandle? job, out JobFailure? failure))
        {
            throw new InvalidOperationException(failure.Value.Message);
        }

        await job.Completion.WaitAsync(_Wait).ContinueWith(static _ => { }, TaskScheduler.Default);
    }

    /// <summary>The narrowing seed: a completed job matched by name only, one by its status text, one by its kind, a
    /// failed one by its
    /// failure reason, and a running one without the word; the running one is returned so the test can end
    /// it.</summary>
    /// <param name="jobs">The manager.</param>
    /// <param name="tick">Ends the running job once cancelled.</param>
    /// <returns>The running job.</returns>
    private static async Task<JobHandle> _NarrowingSeedAsync(JobManager jobs, SemaphoreSlim tick)
    {
        await _EndedAsync(jobs, "Import capture", "load", static _ => ValueTask.CompletedTask);
        await _EndedAsync(jobs, "Export", "save", static context =>
        {
            context.Progress.SetStatus("writing disk.pcap");
            return ValueTask.CompletedTask;
        });
        await _EndedAsync(jobs, "Scan", "disk-scan", static _ => ValueTask.CompletedTask);
        await _EndedAsync(jobs, "Copy", "copy", static _ => throw new IOException("Disk full"));
        return await _LoopingAsync(jobs, "Watch", tick);
    }

    /// <summary>Ends the running job of the seed.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="running">The job.</param>
    /// <param name="tick">Its tick.</param>
    /// <returns>A task.</returns>
    private static async Task _EndAsync(CoreHarness harness, JobHandle running, SemaphoreSlim tick)
    {
        _ = harness.Jobs.TryCancel(running.Id, JobEndReason.Cancelled, out _);
        tick.Release();
        await running.Completion.WaitAsync(_Wait).ContinueWith(static _ => { }, TaskScheduler.Default);
    }

    /// <summary>The display names of a list answer, in its order.</summary>
    /// <param name="result">The answer.</param>
    /// <returns>The names.</returns>
    private static string[] _Names(CommandResult<ReadPage<JobItem>> result) => [.. result.Value!.Entries.Select(
        static job => job.UiName)];

    [Test]
    public async Task StatesNarrowToAnyOfTheGivenStates()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        using SemaphoreSlim tick = new(0);
        JobHandle running = await _NarrowingSeedAsync(harness.Jobs, tick);

        CommandResult<ReadPage<JobItem>> all = await pipeline.Run(JobCommands.List, new JobListParameters(States: []));
        CommandResult<ReadPage<JobItem>> one = await pipeline.Run(JobCommands.List, new JobListParameters(States: [
            JobState.Running]));
        CommandResult<ReadPage<JobItem>> two = await pipeline.Run(JobCommands.List, new JobListParameters(States: [
            JobState.Failed, JobState.Running]));
        await _EndAsync(harness, running, tick);

        await Assert.That(_Names(all)).IsEquivalentTo(["Watch", "Copy", "Scan", "Export", "Import capture"], CollectionOrdering.Matching);
        await Assert.That(_Names(one)).IsEquivalentTo(["Watch"], CollectionOrdering.Matching);
        await Assert.That(_Names(two)).IsEquivalentTo(["Watch", "Copy"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task TextNarrowsByNameKindStatusAndFailureReason()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        using SemaphoreSlim tick = new(0);
        JobHandle running = await _NarrowingSeedAsync(harness.Jobs, tick);

        CommandResult<ReadPage<JobItem>> disk = await pipeline.Run(JobCommands.List, new JobListParameters(Text: "DISK"));
        CommandResult<ReadPage<JobItem>> name = await pipeline.Run(JobCommands.List, new JobListParameters(Text: "import"));
        CommandResult<ReadPage<JobItem>> none = await pipeline.Run(JobCommands.List, new JobListParameters(Text: "zzz"));
        CommandResult<ReadPage<JobItem>> completedDisk = await pipeline.Run(JobCommands.List,
            new JobListParameters(States: [JobState.Completed], Text: "disk"));
        await _EndAsync(harness, running, tick);

        await Assert.That(_Names(disk)).IsEquivalentTo(["Copy", "Scan", "Export"], CollectionOrdering.Matching);
        await Assert.That(_Names(name)).IsEquivalentTo(["Import capture"], CollectionOrdering.Matching);
        await Assert.That(_Names(none)).IsEmpty();
        await Assert.That(_Names(completedDisk)).IsEquivalentTo(["Scan", "Export"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task MatchModesNarrowTheJobsAndAnInvalidPatternIsRefusedNamingText()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        using SemaphoreSlim tick = new(0);
        JobHandle running = await _NarrowingSeedAsync(harness.Jobs, tick);

        CommandResult<ReadPage<JobItem>> starts = await pipeline.Run(JobCommands.List, new JobListParameters(Text: "SC",
            Match: "startsWith"));
        CommandResult<ReadPage<JobItem>> ends = await pipeline.Run(JobCommands.List, new JobListParameters(Text: "capture",
            Match: "endsWith"));
        CommandResult<ReadPage<JobItem>> pattern = await pipeline.Run(JobCommands.List, new JobListParameters(Text: @"^(scan|copy)$",
            Match: "pattern"));
        CommandResult<ReadPage<JobItem>> invalid = await pipeline.Run(JobCommands.List, new JobListParameters(Text: "(",
            Match: "pattern"));
        await _EndAsync(harness, running, tick);

        await Assert.That(_Names(starts)).IsEquivalentTo(["Scan"], CollectionOrdering.Matching);
        await Assert.That(_Names(ends)).IsEquivalentTo(["Import capture"], CollectionOrdering.Matching);
        await Assert.That(_Names(pattern)).IsEquivalentTo(["Copy", "Scan"], CollectionOrdering.Matching);
        await Assert.That(invalid.Error.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(invalid.Error.Parameter).IsEqualTo("text");
        await Assert.That(invalid.Error.Message).StartsWith("The pattern is not valid: ");
    }

    [Test]
    public async Task AJobCursorBelongsToItsNarrowing()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        using SemaphoreSlim tick = new(0);
        JobHandle running = await _NarrowingSeedAsync(harness.Jobs, tick);

        CommandResult<ReadPage<JobItem>> first = await pipeline.Run(JobCommands.List, new JobListParameters(PageSize: 1,
            States: [JobState.Completed]));
        string cursor = Expect.NotNull(first.Value!.Cursor);
        CommandResult<ReadPage<JobItem>> same = await pipeline.Run(JobCommands.List,
            new JobListParameters(PageSize: 1, Cursor: cursor, States: [JobState.Completed]));
        CommandResult<ReadPage<JobItem>> otherStates = await pipeline.Run(JobCommands.List,
            new JobListParameters(PageSize: 1, Cursor: cursor, States: [JobState.Failed]));
        CommandResult<ReadPage<JobItem>> otherText = await pipeline.Run(JobCommands.List,
            new JobListParameters(PageSize: 1, Cursor: cursor, States: [JobState.Completed], Text: "disk"));
        await _EndAsync(harness, running, tick);

        await Assert.That(_Names(same)).IsEquivalentTo(["Export"], CollectionOrdering.Matching);
        await Assert.That(otherStates.Error.Parameter).IsEqualTo("cursor");
        await Assert.That(otherText.Error.Parameter).IsEqualTo("cursor");
    }

    [Test]
    public async Task TextMatchesOnlyTheAnsweredPartOfALongStatusOrReason()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        harness.SetLimit(BaseAppLimits.JobsTextLength, "100");
        string hidden = new string('a', 100) + "needle";
        using SemaphoreSlim reported = new(0);
        using SemaphoreSlim end = new(0);
        if (!harness.Jobs.TryStart(new JobRequest("Long status", "Reports a long status.", "test", "Test Owner"), async job =>
        {
            job.Progress.SetStatus(hidden);
            _ = reported.Release();
            await end.WaitAsync(CancellationToken.None);
        }, out JobHandle? status, out JobFailure? failure))
        {
            throw new InvalidOperationException(failure.Value.Message);
        }

        if (!harness.Jobs.TryStart(new JobRequest("Long reason", "Fails with a long reason.", "test", "Test Owner"), async _ =>
        {
            await Task.Yield();
            throw new IOException(hidden);
        }, out JobHandle? reason, out failure))
        {
            throw new InvalidOperationException(failure.Value.Message);
        }

        await reported.WaitAsync(_Wait);
        await reason.Completion.WaitAsync(_Wait).ContinueWith(static _ => { }, TaskScheduler.Default);
        CommandResult<ReadPage<JobItem>> bounded = await pipeline.Run(JobCommands.List, new JobListParameters(
            Text: "needle"));
        CommandResult<ReadPage<JobItem>> shown = await pipeline.Run(JobCommands.List, new JobListParameters(Text: "aaa"));
        harness.SetLimit(BaseAppLimits.JobsTextLength, "off");
        CommandResult<ReadPage<JobItem>> whole = await pipeline.Run(JobCommands.List, new JobListParameters(Text: "needle"));
        _ = end.Release();
        await status.Completion.WaitAsync(_Wait);

        await Assert.That(_Names(bounded)).IsEmpty().Because("the needle lies past the answered 100 characters");
        await Assert.That(_Names(shown)).IsEquivalentTo(["Long status", "Long reason"], CollectionOrdering.Any);
        await Assert.That(_Names(whole)).IsEquivalentTo(["Long status", "Long reason"], CollectionOrdering.Any);
    }

    [Test]
    public async Task CancelAndRemoveAnswerTheBoundedTextWithItsMark()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        harness.SetLimit(BaseAppLimits.JobsTextLength, "100");
        using SemaphoreSlim reported = new(0);
        using SemaphoreSlim tick = new(0);
        if (!harness.Jobs.TryStart(new JobRequest("Long", "Reports a long status until cancelled.", "test", "Test Owner"), async context =>
        {
            context.Progress.SetStatus(new string('s', 150));
            _ = reported.Release();
            while (true)
            {
                await tick.WaitAsync(CancellationToken.None);
                context.Cancellation.ThrowIfCancellationRequested();
            }
        }, out JobHandle? job, out JobFailure? failure))
        {
            throw new InvalidOperationException(failure.Value.Message);
        }

        await reported.WaitAsync(_Wait);
        CommandResult<JobItem> cancel = await pipeline.Run(JobCommands.Cancel, new JobIdParameters(job.Id.Value));
        tick.Release();
        await job.Completion.WaitAsync(_Wait).ContinueWith(static _ => { }, TaskScheduler.Default);
        CommandResult<JobItem> remove = await pipeline.Run(JobCommands.Remove, new JobIdParameters(job.Id.Value));

        foreach (CommandResult<JobItem> answer in new[] { cancel, remove })
        {
            await Assert.That(answer.Value!.Status).IsEqualTo(new string('s', 100)); // Non-null: both succeed.
            await Assert.That(answer.Value.StatusShortened).IsEqualTo("shortened · 100 of 150 characters kept · jobs.textLength");
            await Assert.That(answer.Value.FailureReasonShortened).IsNull();
        }
    }

    #endregion
}
