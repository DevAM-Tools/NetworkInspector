// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs;

/// <summary>
/// One job: request, work, cancellation source, progress, and its state machine. Owned by one <see cref="JobManager"/>.
/// Thread-safe through atomics: the state is an int changed by CompareExchange; the facts of a transition are stored
/// before
/// the state (release), and readers read the state first (acquire).
/// </summary>
/// <remarks>
/// <c>_StartedValue</c> and <c>_EndedValue</c> are plain <see cref="DateTimeOffset"/> fields: they are written before a
/// Volatile.Write of the state (release) and read after <see cref="State"/> (acquire), so a reader that sees a state
/// sees the
/// facts stored for it.
/// Disposal: the entry owns its cancellation source; <see cref="ReleaseToken"/> disposes it once after the end, and
/// <see cref="IDisposable.Dispose"/> is the same release for an owner that never let the job end.
/// </remarks>
internal sealed class JobEntry : IDisposable
{
    #region Identity and work

    /// <summary>The job's own cancellation source; disposed once by <see cref="ReleaseToken"/> after the end.</summary>
    private readonly CancellationTokenSource _Cancellation = new();

    /// <summary>The token of <see cref="_Cancellation"/>, captured at construction.</summary>
    private readonly CancellationToken _Token;

    /// <summary>Completed after the end state is published.</summary>
    private readonly TaskCompletionSource _Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Creates a Pending entry.</summary>
    /// <param name="owner">The manager; the pool callback reaches it through the entry.</param>
    /// <param name="id">The new id.</param>
    /// <param name="request">The validated request.</param>
    /// <param name="created">The manager's clock now.</param>
    /// <param name="work">The asynchronous work, or <see langword="null"/> for a blocking job.</param>
    /// <param name="blockingWork">The blocking work, or <see langword="null"/> for an asynchronous job.</param>
    /// <param name="progress">The job's progress.</param>
    internal JobEntry(JobManager owner, JobId id, JobRequest request, DateTimeOffset created, JobWork? work,
        BlockingJobWork? blockingWork, JobProgress progress)
    {
        Owner = owner;
        Id = id;
        Request = request;
        Created = created;
        Work = work;
        BlockingWork = blockingWork;
        _Token = _Cancellation.Token;
        Context = new JobContext(id, progress, _Token);
        Handle = new JobHandle(this);
    }

    /// <summary>The manager that owns the job.</summary>
    internal JobManager Owner { get; }

    /// <summary>The job's id.</summary>
    internal JobId Id { get; }

    /// <summary>What the job is.</summary>
    internal JobRequest Request { get; }

    /// <summary>When the manager accepted the job.</summary>
    internal DateTimeOffset Created { get; }

    /// <summary>The asynchronous work; <see langword="null"/> for a blocking job.</summary>
    internal JobWork? Work { get; private set; }

    /// <summary>The blocking work; <see langword="null"/> for an asynchronous job.</summary>
    internal BlockingJobWork? BlockingWork { get; private set; }

    /// <summary>What the work receives.</summary>
    internal JobContext Context { get; }

    /// <summary>The caller's view of this job.</summary>
    internal JobHandle Handle { get; }

    /// <summary>The token of <see cref="_Cancellation"/>, captured once: reading the source's token after its dispose
    /// throws.</summary>
    internal CancellationToken Token => _Token;

    /// <summary>Completes after the end state is published (RunContinuationsAsynchronously: no continuation runs on the
    /// job thread).</summary>
    internal Task Completion => _Completion.Task;

    #endregion

    #region State machine

    // Why a claim: Pending has two exits (run, cancel) and each stores facts (start time, end time, flag, progress
    // stamp) before
    // it publishes its state. If the facts came first and the compare-exchange of the state second, the loser of the
    // race would
    // already have overwritten the facts of the winner (a cancel that lost to a very short job would turn the ended
    // job's start
    // time into "never ran" and replace its end time). So the first action of both exits is one compare-exchange on
    // _Claim
    // (0 to 1, the cheapest primitive for a one-word decision); only the winner stores facts and publishes the state,
    // the loser
    // returns false and writes nothing. Between the claim and the published state the job still reads Pending.

    /// <summary>The state as <see cref="JobState"/> in an int; Volatile and Interlocked access only.</summary>
    private int _State = (int)JobState.Pending;

    /// <summary>The end reason as <see cref="JobEndReason"/> in an int: the first reason wins by CompareExchange from
    /// None, Failed by Exchange.</summary>
    private int _EndReason = (int)JobEndReason.None;

    /// <summary>When the job became Running; stored before the state that publishes it.</summary>
    private DateTimeOffset _StartedValue;

    /// <summary>When the job ended; stored before the state that publishes it.</summary>
    private DateTimeOffset _EndedValue;

    /// <summary>1 when the job was cancelled before it ran; written only by the winner of the claim.</summary>
    private int _EndedFromPending;

    /// <summary>0 free, 1 taken: the one exit from Pending.</summary>
    private int _Claim;

    /// <summary>0 not requested, 1 requested: whether cancellation has been requested for this job.</summary>
    private int _CancelRequested;

    /// <summary>The one-line failure reason; Volatile access only.</summary>
    private string? _FailureReason;

    /// <summary>Serializes the token ownership handoff between retirement and the cancellation callback task.</summary>
    private readonly Lock _TokenLock = new();

    /// <summary>True after retirement has relinquished its ownership.</summary>
    private bool _TokenReleased;

    /// <summary>The single callback operation, retained until retirement.</summary>
    private Task? _Callbacks;

    /// <summary>Whether the cancellation observer has finished using the source.</summary>
    private bool _CallbacksObserved;

    /// <summary>The current state (acquire).</summary>
    internal JobState State => (JobState)Volatile.Read(ref _State);

    /// <summary>
    /// Pending to Running. Takes the claim first; only the winner stores the start time and publishes Running
    /// (release).
    /// </summary>
    /// <param name="started">The manager's clock now.</param>
    /// <param name="timestamp">The manager's timestamp now, for the rate.</param>
    /// <returns><see langword="true"/> when this call made the job Running; <see langword="false"/> when a cancel took
    /// the claim
    /// first (nothing was written).</returns>
    internal bool TryBeginRunning(DateTimeOffset started, long timestamp)
    {
        if (Interlocked.CompareExchange(ref _Claim, 1, 0) != 0)
        {
            return false;
        }

        _StartedValue = started;
        Context.Progress.MarkStarted(timestamp);
        Volatile.Write(ref _State, (int)JobState.Running);
        return true;
    }

    /// <summary>
    /// Pending to Cancelled without running the work. Takes the claim first; only the winner stores the reason, the end
    /// time,
    /// and the flag that hides the start time, then publishes Cancelled (release). A loser writes nothing: the job is
    /// Running or
    /// already ended, and its facts stay as its own exit stored them.
    /// </summary>
    /// <param name="reason">The requested reason; the first requested reason wins.</param>
    /// <param name="ended">The manager's clock now.</param>
    /// <param name="timestamp">The manager's timestamp now, for the rate.</param>
    /// <returns><see langword="true"/> when this call ended the pending job.</returns>
    internal bool TryCancelPending(JobEndReason reason, DateTimeOffset ended, long timestamp)
    {
        if (Interlocked.CompareExchange(ref _Claim, 1, 0) != 0)
        {
            return false;
        }

        Volatile.Write(ref _EndedFromPending, 1);
        Volatile.Write(ref _CancelRequested, 1);
        _ = Interlocked.CompareExchange(ref _EndReason, (int)reason, (int)JobEndReason.None);
        _EndedValue = ended;
        Context.Progress.MarkEnded(timestamp);
        Volatile.Write(ref _State, (int)JobState.Cancelled);
        return true;
    }

    /// <summary>
    /// Records the reason (first wins) and fires the token of a Running job. Safe after the token was released.
    /// </summary>
    /// <param name="reason">The requested reason.</param>
    /// <returns><see langword="true"/> on the first cancel request for this job while active; <see langword="false"/>
    /// on repeated requests or once the token was already released.</returns>
    /// <remarks>Callbacks run asynchronously. The short lock protects the source until CancelAsync takes
    /// ownership.</remarks>
    internal bool RequestCancel(JobEndReason reason)
    {
        _ = Interlocked.CompareExchange(ref _EndReason, (int)reason, (int)JobEndReason.None);
        Task callbacks;
        lock (_TokenLock)
        {
            if (_TokenReleased || _Callbacks is not null)
            {
                return false;
            }

            Volatile.Write(ref _CancelRequested, 1);
            callbacks = _Cancellation.CancelAsync();
            _Callbacks = callbacks;
        }

        _ = _ObserveCallbacksAsync(callbacks);
        return true;
    }

    /// <summary>Reports every registration failure and releases the source if the job retired during
    /// cancellation.</summary>
    private async Task _ObserveCallbacksAsync(Task callbacks)
    {
        try
        {
            await callbacks.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        }
        catch (Exception) when (callbacks.Exception is not null)
        {
            foreach (Exception failure in callbacks.Exception.Flatten().InnerExceptions)
            {
                Owner.ReportCallbackFailure(failure);
            }
        }
        finally
        {
            lock (_TokenLock)
            {
                _CallbacksObserved = true;
                _Callbacks = Task.CompletedTask;
                if (_TokenReleased)
                {
                    _Cancellation.Dispose();
                }
            }
        }
    }

    /// <summary>
    /// Running to an end state. Stores reason, end time, and failure reason before the state (release). Only a job that
    /// won the
    /// claim as Running reaches this, so the pending-cancel flag is still 0 here.
    /// </summary>
    /// <param name="state">Completed, Cancelled, or Failed.</param>
    /// <param name="failureReason">The one-line reason of a failure; else <see langword="null"/>.</param>
    /// <param name="ended">The manager's clock now.</param>
    /// <param name="timestamp">The manager's timestamp now, for the rate.</param>
    internal void Finish(JobState state, string? failureReason, DateTimeOffset ended, long timestamp)
    {
        // Failed always wins; otherwise the first requested reason stays, and the outcome is the reason only when
        // nobody asked.
        if (state == JobState.Failed)
        {
            _ = Interlocked.Exchange(ref _EndReason, (int)JobEndReason.Failed);
        }
        else
        {
            JobEndReason outcome = state == JobState.Cancelled
                ? JobEndReason.Cancelled
                : JobEndReason.Completed;
            _ = Interlocked.CompareExchange(ref _EndReason, (int)outcome, (int)JobEndReason.None);
        }

        Volatile.Write(ref _FailureReason, failureReason);
        _EndedValue = ended;
        Context.Progress.MarkEnded(timestamp);
        Volatile.Write(ref _State, (int)state);
    }

    /// <summary>Releases captured work and the job's ownership of the cancellation source after dispatch has
    /// ended.</summary>
    internal void ReleaseToken()
    {
        Work = null;
        BlockingWork = null;
        lock (_TokenLock)
        {
            if (_TokenReleased)
            {
                return;
            }

            _TokenReleased = true;
            if (_Callbacks is null || _CallbacksObserved)
            {
                _Cancellation.Dispose();
            }
        }
    }

    /// <summary>Releases the cancellation source; the same as <see cref="ReleaseToken"/> and safe to call more than
    /// once.</summary>
    void IDisposable.Dispose() => ReleaseToken();

    /// <summary>Completes <see cref="Completion"/>; called once after the end state and the list update.</summary>
    internal void Complete() => _Completion.TrySetResult();

    /// <summary>
    /// Builds a snapshot. Reads the state once first (acquire); the start time shows only for a job that ran; end facts
    /// only for
    /// an ended job.
    /// </summary>
    /// <returns>The snapshot; allocates one <see cref="JobSnapshot"/>.</returns>
    internal JobSnapshot Snapshot()
    {
        JobState state = State;
        bool ended = state is JobState.Completed or JobState.Cancelled or JobState.Failed;
        bool ran = state == JobState.Running || (ended && Volatile.Read(ref _EndedFromPending) == 0);
        DateTimeOffset? started = ran
            ? _StartedValue
            : null;
        DateTimeOffset? endedAt = ended
            ? _EndedValue
            : null;
        JobEndReason reason = ended
            ? (JobEndReason)Volatile.Read(ref _EndReason)
            : JobEndReason.None;
        string? failure = ended
            ? Volatile.Read(ref _FailureReason)
            : null;
        bool cancelRequested = Volatile.Read(ref _CancelRequested) != 0;
        JobProgressSnapshot progress = Context.Progress.Read(out TimeSpan elapsed);
        return new JobSnapshot(
            Id, Request, state, reason, Created, started, endedAt, failure, progress, cancelRequested, elapsed);
    }

    #endregion
}

/// <summary>The manager's job list as one immutable value; replaced as a whole by CompareExchange.</summary>
/// <param name="Active">Pending and running jobs in ascending id order.</param>
/// <param name="Queued">Pending jobs waiting FIFO for an active execution slot.</param>
/// <param name="Ended">Ended jobs in end order, oldest first.</param>
/// <param name="RunningSlots">Count of active jobs currently holding an execution slot.</param>
/// <param name="NextId">Last issued job id; incremented atomically only on accepted starts.</param>
/// <param name="Version">Plus one per add, state change, first cancel request of a running job, and remove.</param>
/// <param name="Accepting">False after a stop of all jobs or a dispose.</param>
internal sealed record JobListState(
    ImmutableArray<JobEntry> Active,
    ImmutableArray<JobEntry> Queued,
    ImmutableArray<JobEntry> Ended,
    int RunningSlots,
    long NextId,
    long Version,
    bool Accepting)
{
    /// <summary>The state of a new manager.</summary>
    internal static JobListState Empty { get; } = new([], [], [], 0, 0, 0, true);
}
