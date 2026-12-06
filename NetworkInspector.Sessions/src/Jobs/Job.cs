// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sessions.Jobs;

/// <summary>
/// One session job: a blocking job of the session's <see cref="GenericJobManager"/> plus the session facts the library
/// does not
/// know — the stack binding and generation, the failure's exception object, and the session end reason. Thread-safe:
/// every
/// member may be called from any thread; state comes from the manager's handle (atomic) and from interlocked fields
/// here.
/// </summary>
/// <remarks>
/// The manager owns the thread, the cancellation token, the times, and the state machine (pending, running, one end
/// state).
/// This type keeps the internal API the session calls since before the jobs library existed, so the restart, shutdown,
/// and
/// unsubscribe algorithms of <see cref="Session"/> are unchanged.
/// Architecture: docs/architecture.md § Sessions.
/// </remarks>
/// <seealso cref="JobInfo"/>
internal sealed class Job : IDisposable
{
    #region Identity and configuration

    /// <summary>
    /// The longest name the manager accepts. Sync: NetworkInspector.Jobs JobManager._MaxNameLength (1 to 200
    /// characters).
    /// </summary>
    private const int _ManagerNameLength = 200;

    /// <summary>The kind of every session job; the manager names the thread <c>session-job-{id}-{name}</c> from
    /// it.</summary>
    /// <remarks>Sync: SessionRestartEventTests checks the thread-name prefix <c>session-job-</c>.</remarks>
    private const string _Kind = "session-job";

    /// <summary>The owner shown for every session job.</summary>
    private const string _Owner = "Session";

    /// <summary>The display name of a session job whose name is empty or white space.</summary>
    private const string _UnnamedJob = "session job";

    /// <summary>The session's manager; runs this job's thread.</summary>
    private readonly GenericJobManager _Jobs;

    /// <summary>The session work; observes the library context's cancellation.</summary>
    private Action<GenericJobContext>? _Work;

    /// <summary>Told after the start and after the end; must not throw.</summary>
    private readonly Action<Job, JobStatus> _OnStatusChanged;

    /// <summary>Coordinates all Join waiters, including calls made after timed shutdown.</summary>
    private readonly object _CompletionGate = new();
    private bool _CompletionPublished;
    private volatile JobStatus _UnstartedStatus = JobStatus.Pending;
    private int _UnsubscribeClaimed;
    private long _UnstartedEndTicks;

    /// <summary>Reserves the single unsubscribe operation for this job.</summary>
    internal bool TryClaimUnsubscribe() => Interlocked.CompareExchange(ref _UnsubscribeClaimed, 1, 0) == 0;

    /// <summary>Completes a source that has no capture thread and will never be dispatched.</summary>
    internal void EndBeforeStart(JobEndReason reason)
    {
        if (Interlocked.CompareExchange(ref _StartAttempted, 1, 0) == 0)
        {
            _Work = null;
            SetEndReason(reason);
            Volatile.Write(ref _UnstartedEndTicks, TimeProvider.System.GetUtcNow().UtcTicks);
            _UnstartedStatus = JobStatus.Cancelled;
            _OnEnded();
        }
    }

    /// <summary>Creates a pending job; nothing runs until <see cref="TryStart"/>.</summary>
    /// <param name="id">The session's id of the job.</param>
    /// <param name="uiName">User-visible name; any length (the manager gets a display copy, see
    /// <see cref="_DisplayName"/>).</param>
    /// <param name="description">Human-readable description.</param>
    /// <param name="binding">Whether a restart ends this job.</param>
    /// <param name="generation">The session generation the job was created in; -1 for an independent job.</param>
    /// <param name="work">The work; observes <see cref="GenericJobContext.Cancellation"/>.</param>
    /// <param name="onStatusChanged">Told after the start and after the end; must not throw.</param>
    /// <param name="jobs">The session's manager (<see cref="CreateManager"/>).</param>
    internal Job(JobId id, string uiName, string description, JobStackBinding binding, int generation,
        Action<GenericJobContext> work, Action<Job, JobStatus> onStatusChanged, GenericJobManager jobs)
    {
        Id = id;
        UiName = uiName;
        Description = description;
        Binding = binding;
        Generation = generation;
        _Work = work;
        _OnStatusChanged = onStatusChanged;
        _Jobs = jobs;
    }

    /// <summary>Unique job identifier within the session.</summary>
    internal JobId Id { get; }

    /// <summary>User-visible job name, whole (the manager's copy may be shortened).</summary>
    internal string UiName { get; }

    /// <summary>Human-readable description of what the job does.</summary>
    internal string Description { get; }

    /// <summary>Whether a restart ends this job.</summary>
    internal JobStackBinding Binding { get; }

    /// <summary>The session generation the job was created in; -1 for an <see cref="JobStackBinding.Independent"/>
    /// job.</summary>
    internal int Generation { get; }

    /// <summary>
    /// The manager of one session: no trimming (<c>jobs.endedKept</c> off), because the session's registry decides when
    /// a job
    /// leaves and <see cref="Forget"/> removes it from the manager then.
    /// </summary>
    /// <returns>A new manager on the system clock.</returns>
    /// <exception cref="InvalidOperationException">The limit refused off (a broken invariant: every limit allows
    /// off).</exception>
    internal static GenericJobManager CreateManager()
    {
        LimitWriter endedKept = new(JobsLimits.EndedKept);
        if (!endedKept.TrySet(LimitValue.Off, out string? problem))
        {
            throw new InvalidOperationException(problem);
        }

        return new GenericJobManager(TimeProvider.System, endedKept.Limit);
    }

    #endregion

    #region Start

    /// <summary>CAS guard 0/1: only the first caller of <see cref="TryStart"/> starts (TryAddListener and Shutdown may
    /// race).</summary>
    private volatile int _StartAttempted;

    /// <summary>The manager's handle once started; Interlocked.Exchange to publish, Volatile.Read to read.</summary>
    private GenericJobHandle? _Handle;

    /// <summary>Starts the job like <see cref="TryStart"/> and rethrows a thread that could not be started.</summary>
    internal void Start()
    {
        if (!TryStart(out Exception? failure))
        {
            // Rethrow the recorded start failure with its original stack.
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
        }
    }

    /// <summary>
    /// Starts the job as a blocking job of the manager. The first call starts it; later calls return
    /// <see langword="true"/>.
    /// A thread that could not be started is recorded (status Failed, <see cref="FailureException"/>) and returned.
    /// </summary>
    /// <param name="failure">The exception standing for the failed thread start; <see langword="null"/> on
    /// success.</param>
    /// <returns><see langword="false"/> only when this call tried to start the thread and failed.</returns>
    internal bool TryStart([NotNullWhen(false)] out Exception? failure)
    {
        // CAS guard: only the first caller starts (TryAddListener and Shutdown may race on one slot).
        if (Interlocked.CompareExchange(ref _StartAttempted, 1, 0) != 0)
        {
            failure = null;
            return true;
        }

        GenericJobRequest request = new(_DisplayName(UiName), Description, _Kind, _Owner);
        if (!_Jobs.TryStartBlocking(request, _Run, out GenericJobHandle? handle, out GenericJobFailure? refused))
        {
            failure = new InvalidOperationException(refused.Value.Message);
            _FailureException = failure;
            _Work = null;
            SetEndReason(JobEndReason.Failed);
            Volatile.Write(ref _UnstartedEndTicks, TimeProvider.System.GetUtcNow().UtcTicks);
            _UnstartedStatus = JobStatus.Failed;
            _OnEnded();
            return false;
        }

        // Invariant: publish the handle with a full fence, then read the cancel flag. Cancel does the mirror (flag with
        // a full
        // fence, then the handle), so at least one side sees the other and a cancel that came before the start is not
        // lost.
        _ = Interlocked.Exchange(ref _Handle, handle);
        if (Volatile.Read(ref _CancelRequested) != 0)
        {
            _ = _Jobs.TryCancel(handle.Id, _ToGeneric(EndReason), out _);
        }

        // The manager ends a job Failed when its thread cannot be started; the work never ran, so _Thread is still
        // null.
        if (handle.State == GenericJobState.Failed && _Thread is null)
        {
            GenericJobSnapshot snapshot = handle.Read();
            Exception startFailure = new InvalidOperationException(snapshot.FailureReason);
            _FailureException = startFailure;
            _ = Interlocked.Exchange(ref _EndReason, (int)JobEndReason.Failed);
            _WatchEnd(handle);
            failure = startFailure;
            return false;
        }

        _OnStatusChanged(this, JobStatus.Running);
        _WatchEnd(handle);
        failure = null;
        return true;
    }

    /// <summary>
    /// The name the manager gets: the session name when it fits 1 to 200 characters; "session job" for an empty or
    /// white-space
    /// name; else the first 199 characters (198 when the 199th is a high surrogate) and "…". The full name stays in
    /// <see cref="UiName"/>; the manager's copy is a display copy only (a display rule, not a limit).
    /// </summary>
    /// <param name="uiName">The session name; any length.</param>
    /// <returns>A name of 1 to 200 characters.</returns>
    private static string _DisplayName(string uiName)
    {
        if (string.IsNullOrWhiteSpace(uiName))
        {
            return _UnnamedJob;
        }

        if (uiName.Length <= _ManagerNameLength)
        {
            return uiName;
        }

        // Keep a surrogate pair whole: a cut after a high surrogate would leave half a character before the ellipsis.
        int keep = _ManagerNameLength - 1;
        if (char.IsHighSurrogate(uiName[keep - 1]))
        {
            keep--;
        }

        return string.Concat(uiName.AsSpan(0, keep), "…");
    }

    /// <summary>
    /// Sets the completion event and reports the end status when the manager completes the job. The continuation runs
    /// after the
    /// end state is published (Completion contract), on the pool.
    /// </summary>
    /// <param name="handle">The manager's handle of this job.</param>
    private void _WatchEnd(GenericJobHandle handle) => _ = handle.Completion.ContinueWith(
        static (_, state) => ((Job)state!)._OnEnded(), // Non-null: the state argument is this job.
        this,
        CancellationToken.None,
        TaskContinuationOptions.ExecuteSynchronously,
        TaskScheduler.Default);

    /// <summary>Publishes the terminal subscription state before releasing waiters. A late completion also removes a
    /// disposed job.</summary>
    private void _OnEnded()
    {
        _Work = null;
        try
        {
            _OnStatusChanged(this, Status);
        }
        finally
        {
            lock (_CompletionGate)
            {
                _CompletionPublished = true;
                Monitor.PulseAll(_CompletionGate);
            }
            if (_DisposedFlag != 0)
            {
                Forget();
            }
        }
    }

    #endregion

    #region Run on the job thread

    /// <summary>The thread that runs the work; set by <see cref="_Run"/> before the work's first instruction.</summary>
    private volatile Thread? _Thread;

    /// <summary>The exception of a failed job (original object).</summary>
    private volatile Exception? _FailureException;

    /// <summary>Whether the calling thread runs this job's work; used to refuse a restart from a stack-bound job's own
    /// thread.</summary>
    internal bool IsCurrentThread => ReferenceEquals(_Thread, Thread.CurrentThread);

    /// <summary>
    /// The blocking work the manager runs: records the thread, applies a cancel that came before the start, runs the
    /// session
    /// work, and stores the session end reason before the manager publishes the end state.
    /// </summary>
    /// <param name="context">The library context of this job.</param>
    private void _Run(GenericJobContext context)
    {
        // Published before the work's first instruction: a restart called from this thread must recognize it.
        _Thread = Thread.CurrentThread;

        // A cancel that came before the start (shutdown and restart cancel pending jobs, then start them so they reach
        // an end
        // state) fires the token now, before the work runs: the work starts with a cancelled token, as it always did.
        if (Volatile.Read(ref _CancelRequested) != 0)
        {
            _ = _Jobs.TryCancel(context.Id, _ToGeneric(EndReason), out _);
        }

        try
        {
            Interlocked.Exchange(ref _Work, null)!(context);
            SetEndReason(JobEndReason.Completed);
        }
        catch (OperationCanceledException) when (context.Cancellation.IsCancellationRequested)
        {
            // A cancel that carried no reason is a user cancel. The manager turns the rethrown exception into
            // Cancelled.
            SetEndReason(JobEndReason.UserCancelled);
            throw;
        }
        catch (Exception exception)
        {
            // Pass-through, not a boundary: the session keeps the exception object for JobInfo.FailureException; the
            // manager,
            // the real boundary, records Failed with its one-line reason. Failed overwrites an earlier requested
            // reason.
            _FailureException = exception;
            _ = Interlocked.Exchange(ref _EndReason, (int)JobEndReason.Failed);
            throw;
        }
    }

    #endregion

    #region Cancel and end reason

    /// <summary>
    /// Why the job ends (<see cref="JobEndReason"/> as int); first wins by CompareExchange, Failed by Exchange. Stored
    /// before the
    /// manager publishes the end state, so a snapshot that sees Cancelled already sees who cancelled.
    /// </summary>
    private volatile int _EndReason = (int)JobEndReason.None;

    /// <summary>0/1: a cancel was requested; Interlocked.Exchange to set, Volatile.Read to read.</summary>
    private int _CancelRequested;

    /// <summary>Requests the end of the job; reason first, then the token.</summary>
    /// <param name="reason">Why the job is ended; must not be <see cref="JobEndReason.None"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="reason"/> is
    /// <see cref="JobEndReason.None"/>.</exception>
    internal void Cancel(JobEndReason reason)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(reason, JobEndReason.None);
        SetEndReason(reason);
        Cancel();
    }

    /// <summary>
    /// Requests the end without recording a reason (the work's thread then records a user cancel). Thread-safe; safe
    /// after
    /// <see cref="Dispose"/> and before <see cref="TryStart"/> (the start applies it).
    /// </summary>
    internal void Cancel()
    {
        _ = Interlocked.Exchange(ref _CancelRequested, 1);
        GenericJobHandle? handle = Volatile.Read(ref _Handle);
        if (handle is not null)
        {
            // A refusal needs no action: AlreadyEnded and NotFound both mean the job is over.
            _ = _Jobs.TryCancel(handle.Id, _ToGeneric(EndReason), out _);
        }
    }

    /// <summary>Records why the job ends; the first reason wins. Thread-safe.</summary>
    /// <param name="reason">The reason.</param>
    internal void SetEndReason(JobEndReason reason)
        => _ = Interlocked.CompareExchange(ref _EndReason, (int)reason, (int)JobEndReason.None);

    /// <summary>
    /// The library's cancel reason for a session reason (C13 of the base plan). Sync: JobEndReason of the sessions and
    /// NetworkInspector.Jobs JobEndReason.
    /// </summary>
    /// <param name="reason">The session reason; None and UserCancelled are a plain cancel.</param>
    /// <returns>Superseded, Shutdown, or Cancelled.</returns>
    private static GenericJobEndReason _ToGeneric(JobEndReason reason) => reason switch
    {
        JobEndReason.StackReplaced => GenericJobEndReason.Superseded,
        JobEndReason.SessionShutdown => GenericJobEndReason.Shutdown,
        _ => GenericJobEndReason.Cancelled,
    };

    #endregion

    #region Observable state

    /// <summary>The progress before the start: count 0, total unknown, no fraction, no rate.</summary>
    private static readonly JobProgressSnapshot _NoProgress = new(null, null, 0, -1, 0);

    /// <summary>Pending until started; Running once the work's thread runs; then the manager's state, mapped one to
    /// one.</summary>
    internal JobStatus Status
    {
        get
        {
            // Invariant: the work can start before TryStart publishes the handle (the manager dispatches inside
            // TryStartBlocking). A job whose thread already runs reads Running then, as it did when Running was
            // published
            // before the thread started; the self-restart guard of the session relies on it (Running and
            // IsCurrentThread).
            GenericJobHandle? handle = Volatile.Read(ref _Handle);
            if (handle is null)
            {
                return _Thread is null
                    ? _UnstartedStatus
                    : JobStatus.Running;
            }

            return handle.State switch
            {
                GenericJobState.Pending => JobStatus.Pending,
                GenericJobState.Running => JobStatus.Running,
                GenericJobState.Completed => JobStatus.Completed,
                GenericJobState.Cancelled => JobStatus.Cancelled,
                _ => JobStatus.Failed,
            };
        }
    }

    /// <summary>
    /// Why the job ended; <see cref="JobEndReason.None"/> while pending or running. Stored by the work before the
    /// manager's end
    /// state; a failed thread start (the only end without the work) reads as <see cref="JobEndReason.Failed"/>.
    /// </summary>
    internal JobEndReason EndReason
    {
        get
        {
            JobEndReason reason = (JobEndReason)_EndReason;
            if (reason == JobEndReason.None && _IsTerminal(Status))
            {
                return JobEndReason.Failed;
            }

            return reason;
        }
    }

    /// <summary>When the job became Running (manager clock); <see langword="null"/> before. Allocates one
    /// snapshot.</summary>
    internal DateTimeOffset? StartTime => Volatile.Read(ref _Handle)?.Read().Started;

    /// <summary>When the job ended; <see langword="null"/> before. Allocates one snapshot.</summary>
    internal DateTimeOffset? EndTime
    {
        get
        {
            long ticks = Volatile.Read(ref _UnstartedEndTicks);
            return ticks == 0
                ? Volatile.Read(ref _Handle)?.Read().Ended
                : new DateTimeOffset(ticks, TimeSpan.Zero);
        }
    }

    /// <summary>The exception of a failed job (original object; may hold internal details).</summary>
    internal Exception? FailureException => _FailureException;

    /// <summary>The job's progress; the empty snapshot (total -1) before the start. Allocates one snapshot after the
    /// start.</summary>
    internal JobProgressSnapshot Progress
    {
        get
        {
            GenericJobHandle? handle = Volatile.Read(ref _Handle);
            if (handle is null)
            {
                return _NoProgress;
            }

            return handle.Read().Progress;
        }
    }

    #endregion

    #region Wait and dispose

    /// <summary>0 = live, 1 = Dispose ran.</summary>
    private volatile int _DisposedFlag;

    /// <summary>Blocks until the job ended; returns at once when it has.</summary>
    internal void Join() => _ = Join(Timeout.InfiniteTimeSpan);

    /// <summary>Blocks until the job ended or the timeout passed.</summary>
    /// <param name="timeout">The longest wait.</param>
    /// <returns><see langword="true"/> when the job ended; also when it ended during a wait that timed out before the
    /// event was set.</returns>
    internal bool Join(TimeSpan timeout)
    {
        long start = Stopwatch.GetTimestamp();
        lock (_CompletionGate)
        {
            while (!_CompletionPublished)
            {
                TimeSpan remaining = timeout == Timeout.InfiniteTimeSpan
                    ? Timeout.InfiniteTimeSpan
                    : timeout - Stopwatch.GetElapsedTime(start);
                if (timeout != Timeout.InfiniteTimeSpan && remaining <= TimeSpan.Zero)
                {
                    return _IsTerminal(Status);
                }
                _ = Monitor.Wait(_CompletionGate, remaining);
            }
            return true;
        }
    }

    /// <summary>Removes an ended job from the manager's list; a job that is still pending or running stays listed (the
    /// refusal is the answer).</summary>
    internal void Forget()
    {
        GenericJobHandle? handle = Volatile.Read(ref _Handle);
        if (handle is not null)
        {
            _ = _Jobs.TryRemove(handle.Id, out _);
        }
    }

    /// <summary>Releases the manager registration after completion. Retained public handles can still join the
    /// job.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _DisposedFlag, 1) != 0)
        {
            return;
        }

        Forget();
    }

    /// <summary>Whether a status is an end state.</summary>
    /// <param name="status">The status.</param>
    /// <returns><see langword="true"/> for Completed, Cancelled, and Failed.</returns>
    private static bool _IsTerminal(JobStatus status) => status is JobStatus.Completed or JobStatus
        .Cancelled or JobStatus.Failed;

    #endregion
}
