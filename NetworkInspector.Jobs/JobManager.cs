// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs;

/// <summary>
/// Starts, tracks, cancels, and forgets jobs: asynchronous work on the thread pool or blocking work on a dedicated
/// thread, with
/// a state, allocation-free progress, a cooperative cancel, a bounded list of ended jobs, and a bounded stop of all
/// jobs.
/// Thread-safe: every member may be called from any thread.
/// </summary>
/// <remarks>
/// Architecture: docs/architecture.md § Jobs.
/// Thread safety: the list is an immutable <see cref="JobListState"/> replaced by CompareExchange; each job's state is
/// an atomic
/// int. No lock exists, so no allocation and no callback ever runs under one. Events are raised after the change, on
/// the thread
/// that made it. Rejected: a lock around mutable lists (allocation under the lock, readers waiting for writers).
/// Ordering: the end state of a job is published before <see cref="JobHandle.Completion"/> completes, and both before
/// <see cref="Changed"/> is raised.
/// Perf: a start copies the active list and an end copies the ended list (O(listed jobs), no lock); jobs.endedKept
/// bounds the
/// ended list, so with the limit off and very many ended jobs each end gets slower. Rejected: a mutable list under a
/// lock.
/// </remarks>
/// <example>See README.md § Quickstart (the snippet GuideSnippetTests runs).</example>
/// <seealso cref="JobsLimits"/>
/// <seealso cref="JobHandle"/>
public sealed class JobManager : IAsyncDisposable
{
    #region Configuration and state

    /// <summary>
    /// The longest UI name, kind, owner, and count unit.
    /// Sync: JobRequest parameter docs; Sessions Job._ManagerNameLength.
    /// </summary>
    private const int _MaxNameLength = 200;

    /// <summary>The clock of the created, start, and end times and of the rate.</summary>
    private readonly TimeProvider _Time;

    /// <summary>The live value of <see cref="JobsLimits.EndedKept"/>; read once per end.</summary>
    private readonly Limit _EndedKept;

    /// <summary>The job list; Volatile.Read and Interlocked.CompareExchange only.</summary>
    private JobListState _State = JobListState.Empty;

    /// <summary>The last issued id; Interlocked.Increment only.</summary>
    /// <remarks>Overflow: a long; at a billion starts a second it lasts 292 years, so the increment needs no
    /// guard.</remarks>
    private long _NextId;

    /// <summary>0/1: the first trim of this manager's life was reported; Interlocked.Exchange only.</summary>
    private int _LimitReported;

    /// <summary>Creates a manager that reads the time from <paramref name="time"/> and keeps ended jobs up to
    /// <paramref name="endedKept"/>.</summary>
    /// <param name="time">The clock of the created, start, and end times and of the rate.</param>
    /// <param name="endedKept">The live value of <see cref="JobsLimits.EndedKept"/>; read at every end, so a change
    /// applies at the next end.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="endedKept"/> follows another definition than
    /// <see cref="JobsLimits.EndedKept"/>.</exception>
    public JobManager(TimeProvider time, Limit endedKept)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(endedKept);
        if (!ReferenceEquals(endedKept.Definition, JobsLimits.EndedKept))
        {
            string reason = endedKept.Definition.Key == JobsLimits.EndedKept.Key
                ? "The limit must use the JobsLimits.EndedKept definition, including its range and unit."
                : string.Create(CultureInfo.InvariantCulture, $"The limit must be {JobsLimits.EndedKept.Key}, not {endedKept.Definition.Key}.");
            throw new ArgumentException(reason, nameof(endedKept));
        }

        _Time = time;
        _EndedKept = endedKept;
    }

    #endregion

    #region Start

    /// <summary>Starts asynchronous work as a job on the thread pool. Handlers run inline before dispatch.</summary>
    /// <param name="request">What the job is; validated here.</param>
    /// <param name="work">The work.</param>
    /// <param name="job">The handle when the method returns <see langword="true"/>.</param>
    /// <param name="failure"><see cref="JobFailureCode.InvalidRequest"/> or <see cref="JobFailureCode.NotAccepting"/>
    /// when it returns
    /// <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the job was accepted (it may already have ended: cancelled from a
    /// <see cref="Changed"/> handler).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> or <paramref name="work"/> is
    /// <see langword="null"/>.</exception>
    /// <example>See README.md § Quickstart.</example>
    public bool TryStart(JobRequest request, JobWork work,
        [NotNullWhen(true)] out JobHandle? job, [NotNullWhen(false)] out JobFailure? failure)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(work);
        return _TryStart(request, work, null, out job, out failure);
    }

    /// <summary>Starts blocking work as a job on a new background thread named <c>{Kind}-{Id}-{UiName}</c>.</summary>
    /// <param name="request">What the job is; validated here.</param>
    /// <param name="work">The work.</param>
    /// <param name="job">The handle when the method returns <see langword="true"/>.</param>
    /// <param name="failure"><see cref="JobFailureCode.InvalidRequest"/> or <see cref="JobFailureCode.NotAccepting"/>
    /// when it returns
    /// <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the job was accepted (it may already have ended).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> or <paramref name="work"/> is
    /// <see langword="null"/>.</exception>
    /// <remarks>The thread has the invariant culture and does not flow the starter's ExecutionContext.</remarks>
    public bool TryStartBlocking(JobRequest request, BlockingJobWork work,
        [NotNullWhen(true)] out JobHandle? job, [NotNullWhen(false)] out JobFailure? failure)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(work);
        return _TryStart(request, null, work, out job, out failure);
    }

    /// <summary>Validates, adds as Pending, raises Changed, publishes Running, raises Changed, hands the work to its
    /// thread.</summary>
    /// <param name="request">What the job is.</param>
    /// <param name="work">The asynchronous work, or <see langword="null"/> for a blocking job.</param>
    /// <param name="blockingWork">The blocking work, or <see langword="null"/> for an asynchronous job.</param>
    /// <param name="job">The handle when the method returns <see langword="true"/>.</param>
    /// <param name="failure">The refusal when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the job was accepted.</returns>
    private bool _TryStart(JobRequest request, JobWork? work, BlockingJobWork? blockingWork,
        [NotNullWhen(true)] out JobHandle? job, [NotNullWhen(false)] out JobFailure? failure)
    {
        // The names are shown to people and form thread names, so they are bounded and never empty.
        if (!_TryValidate(request, out failure))
        {
            job = null;
            return false;
        }

        // Add as Pending. The accepting check and the add are one CompareExchange, so a stop that published Accepting =
        // false
        // either has this job in its snapshot (and cancels it) or this start is refused.
        JobId id = new(Interlocked.Increment(ref _NextId));
        JobEntry entry = new(this, id, request, _Time.GetUtcNow(), work, blockingWork, new JobProgress(_Time));
        if (!_TryAdd(entry))
        {
            failure = new JobFailure(JobFailureCode.NotAccepting, "The job manager is stopping and starts no new jobs.");
            job = null;
            return false;
        }

        _RaiseChanged();

        // Invariant: Running is published before the thread or the pool item exists, so a very short job can never
        // reach its
        // end state first and then be overwritten. A cancel from a Changed handler above wins this race: the switch
        // fails,
        // the work is never called, and the job is already in the ended list.
        if (entry.TryBeginRunning(_Time.GetUtcNow(), _Time.GetTimestamp()))
        {
            _BumpVersion();
            _RaiseChanged();
            _Dispatch(entry);
        }

        job = entry.Handle;
        failure = null;
        return true;
    }

    /// <summary>
    /// The request rules: UiName, Kind, Owner 1 to 200 characters and not white space; Description not null; CountUnit
    /// null or
    /// 1 to 200 characters; Instance null or of the form <c>kind:instance</c> (<see cref="_IsInstanceForm"/>).
    /// </summary>
    /// <param name="request">The request to check.</param>
    /// <param name="failure">An <see cref="JobFailureCode.InvalidRequest"/> naming the first broken rule when the
    /// method returns
    /// <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when every rule holds.</returns>
    private static bool _TryValidate(JobRequest request, [NotNullWhen(false)] out JobFailure? failure)
    {
        // Security: the names come from callers (plugins, agents through commands) and end up in thread names,
        // messages, and
        // UI rows. Bounding them keeps one request from filling those with megabytes; the sessions copy the same bound.
        string? message = null;
        if (!_IsName(request.UiName))
        {
            message = "The job name must have 1 to 200 characters.";
        }
        else if (!_IsName(request.Kind))
        {
            message = "The job kind must have 1 to 200 characters.";
        }
        else if (!_IsName(request.Owner))
        {
            message = "The job owner must have 1 to 200 characters.";
        }
        else if (request.Description is null)
        {
            message = "The job description must not be null.";
        }
        else if (request.CountUnit is not null && (request.CountUnit.Length == 0 || request.CountUnit.Length
            > _MaxNameLength))
        {
            message = "The count unit must have 1 to 200 characters.";
        }
        else if (request.Instance is not null && !_IsInstanceForm(request.Instance))
        {
            message = "The job instance must have the form kind:instance: a lower-case letter and up to 63 lower-case letters and digits, "
                + "a colon, and 1 to 128 letters, digits, dots, dashes, or underscores.";
        }

        failure = message is null
            ? null
            : new JobFailure(JobFailureCode.InvalidRequest, message);
        return failure is null;
    }

    /// <summary>Whether a name has 1 to 200 characters and is not only white space.</summary>
    /// <param name="name">The name; <see langword="null"/> is refused (a caller may pass null despite the
    /// annotation).</param>
    /// <returns><see langword="true"/> for a valid name.</returns>
    private static bool _IsName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Length <= _MaxNameLength;

    /// <summary>Whether a text has the form <c>kind:instance</c>: a kind of a lower-case ASCII letter followed by up to
    /// 63 lower-case
    /// ASCII letters and digits, one colon, and an instance of 1 to 128 ASCII letters, digits, dots, dashes, or
    /// underscores.</summary>
    /// <param name="text">The instance text.</param>
    /// <returns><see langword="true"/> for the form.</returns>
    /// <remarks>
    /// Security: the text comes from callers (plugins, agents through commands) and ends up in rows, filters, and
    /// messages; the
    /// form keeps markup, spaces, controls, and megabytes out of them. The library checks the form only, because it may
    /// not
    /// depend on the application that knows the instances (the jobs library references nothing but the runtime and
    /// NetworkInspector.Limits). Rejected: a reference to the base's <c>TargetInstanceId</c>, which would tie every
    /// user of the
    /// library to the base. Residual risk: a well-formed text of an instance that does not exist, which the application
    /// shows
    /// without a name.
    /// Sync: <c>TargetInstanceId.TryParse</c> and <c>CommandDefinition.IsValidKind</c> of
    /// NetworkInspector.BaseApp.Core (the same character rules and lengths).
    /// </remarks>
    private static bool _IsInstanceForm(string text)
    {
        const int MaxKind = 64;
        const int MaxInstance = 128;
        int colon = text.IndexOf(':', StringComparison.Ordinal);
        if (colon < 1 || colon > MaxKind || text.Length - colon - 1 is < 1 or > MaxInstance || !char.IsAsciiLetterLower(
            text[0]))
        {
            return false;
        }

        // The kind: lower-case letters and digits after its first letter.
        for (int index = 1; index < colon; index++)
        {
            if (!char.IsAsciiLetterLower(text[index]) && !char.IsAsciiDigit(text[index]))
            {
                return false;
            }
        }

        // The instance: letters, digits, dots, dashes, underscores; a second colon is refused here.
        for (int index = colon + 1; index < text.Length; index++)
        {
            char c = text[index];
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-' or '_'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Adds a Pending entry when the manager accepts; Version + 1.</summary>
    /// <param name="entry">The new entry.</param>
    /// <returns><see langword="false"/> when the manager no longer accepts.</returns>
    private bool _TryAdd(JobEntry entry)
    {
        while (true)
        {
            JobListState current = Volatile.Read(ref _State);
            if (!current.Accepting)
            {
                return false;
            }

            JobListState next = current with { Active = current.Active.Add(entry), Version = current.Version + 1 };
            if (ReferenceEquals(Interlocked.CompareExchange(ref _State, next, current), current))
            {
                return true;
            }
        }
    }

    /// <summary>Version + 1 for a state change that does not move an entry between the lists.</summary>
    private void _BumpVersion()
    {
        while (true)
        {
            JobListState current = Volatile.Read(ref _State);
            JobListState next = current with { Version = current.Version + 1 };
            if (ReferenceEquals(Interlocked.CompareExchange(ref _State, next, current), current))
            {
                return;
            }
        }
    }

    #endregion

    #region Run

    /// <summary>Hands Running work to its thread: a new background thread for blocking work, the pool for asynchronous
    /// work.</summary>
    /// <param name="entry">A job that this call made Running.</param>
    private void _Dispatch(JobEntry entry)
    {
        if (entry.BlockingWork is null)
        {
            // Perf: the pool runs the delegate, so TryStart returns at once even when the work runs long before its
            // first
            // await. Security: UnsafeQueueUserWorkItem does not flow the starter's ExecutionContext (AsyncLocal values
            // of a
            // command handler must not leak into the job). preferLocal false: a job is no continuation of its starter.
            _ = ThreadPool.UnsafeQueueUserWorkItem(static entry => _ = entry.Owner._RunAsync(entry), entry,
                preferLocal: false);
            return;
        }

        Thread thread = new(_RunBlocking)
        {
            Name = string.Create(CultureInfo.InvariantCulture,
                $"{entry.Request.Kind}-{entry.Id.Value}-{entry.Request.UiName}"),
            IsBackground = true,
            CurrentCulture = CultureInfo.InvariantCulture,
            CurrentUICulture = CultureInfo.InvariantCulture,
        };
        try
        {
            // Security: UnsafeStart does not flow the starter's ExecutionContext (same reason as above).
            thread.UnsafeStart(entry);
        }
        catch (Exception exception)
        {
            // Top-level boundary of the thread creation: the thread never runs, and the job must not stay Running (its
            // Completion would never complete). Converted into the job's end state Failed with a one-line reason.
            _End(entry, exception, cancelled: false);
        }
    }

    /// <summary>The body of a blocking job's thread.</summary>
    /// <param name="state">The entry (UnsafeStart passes it as object).</param>
    private void _RunBlocking(object? state)
    {
        JobEntry entry = (JobEntry)state!; // Non-null: _Dispatch passes the entry.
        Exception? failure = null;
        bool cancelled = false;

        // Top-level boundary of a dedicated thread: an exception leaving here would end the process, so every outcome
        // becomes
        // the job's end state. A cancel of this job counts as a cancel whatever token the work threw with (linked
        // sources are
        // common); an OperationCanceledException while this job was not cancelled is a failure.
        try
        {
            entry.BlockingWork!(entry.Context); // Non-null: only blocking entries reach this method.
        }
        catch (OperationCanceledException) when (entry.Token.IsCancellationRequested)
        {
            cancelled = true;
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        _End(entry, failure, cancelled);
    }

    /// <summary>The body of an asynchronous job on the pool; same outcome rules as
    /// <see cref="_RunBlocking"/>.</summary>
    /// <param name="entry">A Running asynchronous job.</param>
    /// <returns>A task that never faults; the pool callback discards it.</returns>
    private async Task _RunAsync(JobEntry entry)
    {
        Exception? failure = null;
        bool cancelled = false;

        // Top-level boundary of a pool job: the task is discarded, so an escaping exception would be lost; every
        // outcome
        // becomes the job's end state instead. A cancel counts whatever token the work threw with, as in _RunBlocking.
        try
        {
            await entry.Work!(entry.Context).ConfigureAwait(
                false); // Non-null: only asynchronous entries reach this method.
        }
        catch (OperationCanceledException) when (entry.Token.IsCancellationRequested)
        {
            cancelled = true;
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        _End(entry, failure, cancelled);
    }

    #endregion

    #region End and retention

    /// <summary>Publishes the end state of a job that ran, then moves it to the ended list
    /// (<see cref="_Retire"/>).</summary>
    /// <param name="entry">The job that ran.</param>
    /// <param name="failure">The exception of a failed job; else <see langword="null"/>.</param>
    /// <param name="cancelled"><see langword="true"/> when the work threw an OperationCanceledException after this job
    /// was cancelled.</param>
    private void _End(JobEntry entry, Exception? failure, bool cancelled)
    {
        JobState state = failure is not null
            ? JobState.Failed
            : _CancelledOrCompleted(cancelled);
        string? reason = failure is null
            ? null
            : _OneLine(failure);
        entry.Finish(state, reason, _Time.GetUtcNow(), _Time.GetTimestamp());
        _Retire(entry);
    }

    /// <summary>The end state of a job that did not fail.</summary>
    /// <param name="cancelled"><see langword="true"/> when the work threw an OperationCanceledException after this job
    /// was cancelled.</param>
    /// <returns><see cref="JobState.Cancelled"/> or <see cref="JobState.Completed"/>.</returns>
    private static JobState _CancelledOrCompleted(bool cancelled) => cancelled
        ? JobState.Cancelled
        : JobState.Completed;

    /// <summary>
    /// <c>{exception type name}: {message}</c> with every CR and LF replaced by a space and the ends trimmed, for
    /// example
    /// <c>IOException: disk full</c>.
    /// </summary>
    /// <param name="exception">The exception of the failed job.</param>
    /// <returns>One line without a line break; the message part is <c>(the message could not be read)</c> when its
    /// getter throws.</returns>
    private static string _OneLine(Exception exception)
    {
        // A failure reason is shown in one list row and one message line, so a multi-line message must not break it.
        string text = string.Concat(exception.GetType().Name, ": ", _MessageOf(exception));
        return text.Replace('\r', ' ').Replace('\n', ' ').Trim();
    }

    /// <summary>The message of a job's exception, read guarded.</summary>
    /// <param name="exception">The exception of the failed job.</param>
    /// <returns>The message, or <c>(the message could not be read)</c> when the getter throws.</returns>
    private static string _MessageOf(Exception exception)
    {
        // Boundary to foreign code: the work's exception type may override Message. A throw here would escape _End, so
        // the
        // job would never end (its Completion would hang, and on a blocking job's thread the process would end).
        try
        {
            return exception.Message;
        }
        catch (Exception)
        {
            return "(the message could not be read)";
        }
    }

    /// <summary>
    /// Moves an ended entry from Active to Ended and trims the oldest ended entries above <c>jobs.endedKept</c>, in one
    /// CompareExchange; then releases its token, completes its Completion, raises Changed, and reports the first trim
    /// of this
    /// manager's life through LimitHit.
    /// </summary>
    /// <param name="entry">A job whose end state is published.</param>
    private void _Retire(JobEntry entry)
    {
        int held;
        int trimmed;
        LimitValue effective = default;
        while (true)
        {
            JobListState current = Volatile.Read(ref _State);
            int index = current.Active.IndexOf(entry);
            if (index < 0)
            {
                // TryRemove took the ended entry before it reached the ended list; nothing to move or trim.
                held = 0;
                trimmed = 0;
                break;
            }

            // The limit is read once per decision (live value). Ceiling is long.MaxValue when the limit is off.
            ImmutableArray<JobEntry> ended = current.Ended.Add(entry);
            effective = _EndedKept.Value;
            long ceiling = effective.Ceiling;
            held = ended.Length;
            trimmed = held > ceiling
                ? checked((int)(held - ceiling))
                : 0;
            if (trimmed > 0)
            {
                ended = ended.RemoveRange(0, trimmed);
            }

            JobListState next = current with { Active = current.Active.RemoveAt(index), Ended = ended, Version = current
                .Version + 1 };
            if (ReferenceEquals(Interlocked.CompareExchange(ref _State, next, current), current))
            {
                break;
            }
        }

        entry.ReleaseToken();
        entry.Complete();
        _RaiseChanged();

        // Never trim silently: the first trim of this manager's life is reported once with the hit sentence (a
        // degrading limit;
        // later trims stay silent: one report per manager life is enough to name the limit).
        if (trimmed > 0 && Interlocked.Exchange(ref _LimitReported, 1) == 0)
        {
            string removed = trimmed == 1
                ? "the oldest ended job was removed"
                : string.Create(CultureInfo.InvariantCulture, $"the {trimmed} oldest ended jobs were removed");
            string eventText = string.Create(
                CultureInfo.InvariantCulture,
                $"The job list held {JobsLimits.EndedKept.Format(LimitValue.Of(held))} ended jobs, so {removed}");
            _RaiseLimitHit(JobsLimits.EndedKept.HitMessage(eventText, effective, JobsLimits.ChangeHint(JobsLimits
                .EndedKept)));
        }
    }

    #endregion

    #region Cancel

    /// <summary>
    /// Cancels a job without waiting. A pending job ends Cancelled at once and its work is never called; a running
    /// job's token
    /// fires and the job ends when its work observes it. The first reason wins.
    /// </summary>
    /// <param name="id">The job.</param>
    /// <param name="reason"><see cref="JobEndReason.Cancelled"/>, <see cref="JobEndReason.Shutdown"/>, or
    /// <see cref="JobEndReason.Superseded"/>.</param>
    /// <param name="failure"><see cref="JobFailureCode.NotFound"/> (<c>Job 7 does not exist.</c>) or
    /// <see cref="JobFailureCode.AlreadyEnded"/>
    /// (<c>Job 7 (Import) has already ended: cancelled</c>, the state in lower case, no final period).</param>
    /// <returns><see langword="true"/> when the cancel was applied or the job already had a cancel pending.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="reason"/> is not one of the three cancel
    /// reasons.</exception>
    /// <remarks>Side effect: the token is signalled immediately and its callbacks run asynchronously.</remarks>
    public bool TryCancel(JobId id, JobEndReason reason, [NotNullWhen(false)] out JobFailure? failure)
    {
        if (reason is not (JobEndReason.Cancelled or JobEndReason.Shutdown or JobEndReason.Superseded))
        {
            throw new ArgumentOutOfRangeException(nameof(reason), reason, "A cancel reason is Cancelled, Shutdown, or Superseded.");
        }

        if (!_TryFind(id, out JobEntry? entry))
        {
            failure = new JobFailure(JobFailureCode.NotFound, string.Create(CultureInfo.InvariantCulture, $"Job {id} does not exist."));
            return false;
        }

        return _TryCancelEntry(entry, reason, out failure);
    }

    /// <summary>Cancels a known entry without searching the list again during shutdown.</summary>
    private bool _TryCancelEntry(JobEntry entry, JobEndReason reason, [NotNullWhen(false)] out JobFailure? failure)
    {
        // A pending job ends here without running. When the dispatcher (or another cancel) took the claim first, the
        // job is
        // Running, ended, or about to publish one of them: the state is read again, and a job that is not ended gets
        // the token.
        // A state that still reads Pending here means the claim holder has not published yet; its work sees the fired
        // token.
        if (entry.State == JobState.Pending && entry.TryCancelPending(reason, _Time.GetUtcNow(), _Time.GetTimestamp()))
        {
            _Retire(entry);
            failure = null;
            return true;
        }

        JobState state = entry.State;
        if (state is JobState.Completed or JobState.Cancelled or JobState.Failed)
        {
            failure = new JobFailure(JobFailureCode.AlreadyEnded, string.Create(
                CultureInfo.InvariantCulture,
                $"Job {entry.Id} ({entry.Request.UiName}) has already ended: {_StateWord(state)}"));
            return false;
        }

        entry.RequestCancel(reason);
        failure = null;
        return true;
    }

    /// <summary>The lower-case English word of a state: pending, running, completed, cancelled, failed.</summary>
    /// <param name="state">A defined state.</param>
    /// <returns>The word.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="state"/> is not a defined value (a
    /// bug).</exception>
    private static string _StateWord(JobState state) => state switch
    {
        JobState.Pending => "pending",
        JobState.Running => "running",
        JobState.Completed => "completed",
        JobState.Cancelled => "cancelled",
        JobState.Failed => "failed",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Not a job state."),
    };

    /// <summary>Finds an entry in Active, then Ended, of one state snapshot. Cost: O(number of listed jobs).</summary>
    /// <param name="id">The job.</param>
    /// <param name="entry">The entry when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when no listed job has the id.</returns>
    private bool _TryFind(JobId id, [NotNullWhen(true)] out JobEntry? entry)
    {
        JobListState state = Volatile.Read(ref _State);
        entry = _Find(state.Active, id) ?? _Find(state.Ended, id);
        return entry is not null;
    }

    /// <summary>The entry with the id in one list.</summary>
    /// <param name="entries">The list to search.</param>
    /// <param name="id">The job.</param>
    /// <returns>The entry, or <see langword="null"/> when the list holds none with the id.</returns>
    private static JobEntry? _Find(ImmutableArray<JobEntry> entries, JobId id)
    {
        foreach (JobEntry entry in entries)
        {
            if (entry.Id == id)
            {
                return entry;
            }
        }

        return null;
    }

    #endregion

    #region Remove

    /// <summary>Removes one ended job from the list. Its handle stays valid.</summary>
    /// <param name="id">The job.</param>
    /// <param name="failure"><see cref="JobFailureCode.NotFound"/> or <see cref="JobFailureCode.StillRunning"/>
    /// (<c>Job 7 (Import) is still running; cancel it and wait for its end first.</c>, "pending" for a pending
    /// job).</param>
    /// <returns><see langword="true"/> when the job was removed.</returns>
    public bool TryRemove(JobId id, [NotNullWhen(false)] out JobFailure? failure)
    {
        // One CompareExchange loop: find the entry in Ended (remove it) or in Active. In Active, an entry whose state
        // is already
        // an end state is removed too (it is between its end and _Retire); a pending or running one is refused.
        while (true)
        {
            JobListState current = Volatile.Read(ref _State);
            JobListState next;
            int endedIndex = _IndexOf(current.Ended, id);
            if (endedIndex >= 0)
            {
                next = current with { Ended = current.Ended.RemoveAt(endedIndex), Version = current.Version + 1 };
            }
            else
            {
                int activeIndex = _IndexOf(current.Active, id);
                if (activeIndex < 0)
                {
                    failure = new JobFailure(JobFailureCode.NotFound, string.Create(CultureInfo.InvariantCulture,
                        $"Job {id} does not exist."));
                    return false;
                }

                JobEntry entry = current.Active[activeIndex];
                JobState state = entry.State;
                if (state is JobState.Pending or JobState.Running)
                {
                    failure = new JobFailure(JobFailureCode.StillRunning, string.Create(
                        CultureInfo.InvariantCulture,
                        $"Job {id} ({entry.Request.UiName}) is still {_StateWord(state)}; cancel it and wait for its end first."));
                    return false;
                }

                next = current with { Active = current.Active.RemoveAt(activeIndex), Version = current.Version + 1 };
            }

            if (ReferenceEquals(Interlocked.CompareExchange(ref _State, next, current), current))
            {
                _RaiseChanged();
                failure = null;
                return true;
            }
        }
    }

    /// <summary>The index of the entry with the id in one list.</summary>
    /// <param name="entries">The list to search.</param>
    /// <param name="id">The job.</param>
    /// <returns>The index, or -1 when the list holds none with the id.</returns>
    private static int _IndexOf(ImmutableArray<JobEntry> entries, JobId id)
    {
        for (int index = 0; index < entries.Length; index++)
        {
            if (entries[index].Id == id)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Removes every ended job; pending and running jobs stay.</summary>
    /// <returns>The number removed; 0 when none was ended.</returns>
    public int RemoveEnded()
    {
        while (true)
        {
            JobListState current = Volatile.Read(ref _State);
            int count = current.Ended.Length;
            if (count == 0)
            {
                return 0;
            }

            JobListState next = current with { Ended = [], Version = current.Version + 1 };
            if (ReferenceEquals(Interlocked.CompareExchange(ref _State, next, current), current))
            {
                _RaiseChanged();
                return count;
            }
        }
    }

    #endregion

    #region Read

    /// <summary>All listed jobs: pending and running first in start order, then ended jobs newest first.</summary>
    /// <returns>A new array of snapshots; allocates one snapshot per job (cost O(n)).</returns>
    public IReadOnlyList<JobSnapshot> Read()
    {
        JobListState state = Volatile.Read(ref _State);
        JobSnapshot[] result = new JobSnapshot[state.Active.Length + state.Ended.Length];
        int index = 0;
        foreach (JobEntry entry in state.Active)
        {
            result[index++] = entry.Snapshot();
        }

        for (int ended = state.Ended.Length - 1; ended >= 0; ended--)
        {
            result[index++] = state.Ended[ended].Snapshot();
        }

        return result;
    }

    /// <summary>Reads one listed job.</summary>
    /// <param name="id">The job.</param>
    /// <param name="snapshot">The snapshot when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when no listed job has the id.</returns>
    public bool TryRead(JobId id, [NotNullWhen(true)] out JobSnapshot? snapshot)
    {
        if (!_TryFind(id, out JobEntry? entry))
        {
            snapshot = null;
            return false;
        }

        snapshot = entry.Snapshot();
        return true;
    }

    /// <summary>Plus one per add, state change, and remove; a reader that saw the same version saw the same
    /// list.</summary>
    public long Version => Volatile.Read(ref _State).Version;

    #endregion

    #region Stop and dispose

    /// <summary>
    /// Stops accepting new jobs, cancels every pending and running job with <see cref="JobEndReason.Shutdown"/>, and
    /// waits for
    /// their ends up to <paramref name="wait"/>.
    /// </summary>
    /// <param name="wait">The longest wait, from zero to 4,294,967,294 ms (about 49.7 days);
    /// <see cref="Timeout.InfiniteTimeSpan"/> waits without
    /// end (the limit <c>jobs.stopWait</c> off).</param>
    /// <returns>Snapshots of the jobs that had not ended when the wait ended; empty when all ended.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="wait"/> is negative and not infinite, or above
    /// 4,294,967,294 ms; nothing was stopped.</exception>
    /// <remarks>After <see cref="DisposeAsync"/> this still waits for the jobs that the dispose cancelled and that have
    /// not ended
    /// yet, so a caller can dispose first and wait later.</remarks>
    public async ValueTask<IReadOnlyList<JobSnapshot>> StopAllAsync(TimeSpan wait)
    {
        // The wait is checked before anything stops, so a refused call leaves the manager accepting and every job
        // running.
        if ((wait < TimeSpan.Zero && wait != Timeout.InfiniteTimeSpan) || wait > _MaxStopWait)
        {
            throw new ArgumentOutOfRangeException(nameof(wait), wait, "The wait is zero to 49 days, or infinite.");
        }

        using CancellationTokenSource delayCancel = new();
        Task delay = Task.Delay(wait, _Time, delayCancel.Token);

        // Cancel every job of the state that switched off accepting; no job can join it afterwards.
        JobListState state = _StopAccepting();
        Task[] completions = new Task[state.Active.Length];
        for (int index = 0; index < state.Active.Length; index++)
        {
            JobEntry entry = state.Active[index];
            _ = _TryCancelEntry(entry, JobEndReason.Shutdown, out _);
            completions[index] = entry.Completion;
        }

        // Wait for all ends or the wait, whichever comes first. The delay is cancelled when the jobs end first, so no
        // timer
        // outlives the call. Completion tasks never fault; a cancelled delay task is never awaited by itself.
        Task all = Task.WhenAll(completions);
        _ = await Task.WhenAny(all, delay).ConfigureAwait(false);
        await delayCancel.CancelAsync().ConfigureAwait(false);

        // The jobs of that state that have not ended are the caller's to report.
        List<JobSnapshot> left = [];
        foreach (JobEntry entry in state.Active)
        {
            JobSnapshot snapshot = entry.Snapshot();
            if (snapshot.State is JobState.Pending or JobState.Running)
            {
                left.Add(snapshot);
            }
        }

        return left;
    }

    /// <summary>
    /// The longest finite wait of <see cref="StopAllAsync"/>: 4,294,967,294 ms (about 49.7 days), the largest delay a
    /// timer of
    /// <see cref="TimeProvider"/> accepts. A format fact of the timer, not a limit: the limit <c>jobs.stopWait</c> ends
    /// at 1 h.
    /// </summary>
    private static readonly TimeSpan _MaxStopWait = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

    /// <summary>Sets Accepting to false (Version + 1 and Changed the first time).</summary>
    /// <returns>The state that holds the jobs to cancel.</returns>
    private JobListState _StopAccepting()
    {
        while (true)
        {
            JobListState current = Volatile.Read(ref _State);
            if (!current.Accepting)
            {
                return current;
            }

            JobListState next = current with { Accepting = false, Version = current.Version + 1 };
            if (ReferenceEquals(Interlocked.CompareExchange(ref _State, next, current), current))
            {
                _RaiseChanged();
                return next;
            }
        }
    }

    /// <summary>
    /// Stops accepting and cancels every pending and running job with <see cref="JobEndReason.Shutdown"/>, without
    /// waiting
    /// (a caller that must wait calls <see cref="StopAllAsync"/> first or after it). Idempotent; completes
    /// synchronously.
    /// </summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync()
    {
        JobListState state = _StopAccepting();
        foreach (JobEntry entry in state.Active)
        {
            _ = _TryCancelEntry(entry, JobEndReason.Shutdown, out _);
        }

        return ValueTask.CompletedTask;
    }

    #endregion

    #region Notifications

    /// <summary>
    /// Raised after every add, state change, and remove, on the thread that made the change, outside any critical
    /// section. Each
    /// handler runs in its own try; a handler's exception goes to <see cref="HandlerFailed"/>.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>The hit sentence of <c>jobs.endedKept</c>, raised once per manager life at the first trim. Handlers as
    /// <see cref="Changed"/>.</summary>
    public event EventHandler<string>? LimitHit;

    /// <summary>
    /// The exception of a cancellation callback or a <see cref="Changed"/> or <see cref="LimitHit"/> handler, so a
    /// failing handler is never silent. A handler
    /// of this event must not throw: its exception is not caught and, on a job thread, ends the process.
    /// </summary>
    public event EventHandler<Exception>? HandlerFailed;

    /// <summary>Reports a cancellation callback exception on the observing thread.</summary>
    internal void ReportCallbackFailure(Exception exception) => HandlerFailed?.Invoke(this, exception);

    /// <summary>Raises Changed; each handler in its own try. Perf: GetInvocationList allocates one array per raise (per
    /// state change, not per item).</summary>
    private void _RaiseChanged()
    {
        EventHandler? handlers = Changed;
        if (handlers is null)
        {
            return;
        }

        foreach (Delegate handler in handlers.GetInvocationList())
        {
            try
            {
                ((EventHandler)handler)(this, EventArgs.Empty);
            }
            catch (Exception exception)
            {
                // Boundary to foreign code: one failing handler must neither stop the others nor the job's end.
                HandlerFailed?.Invoke(this, exception);
            }
        }
    }

    /// <summary>Raises LimitHit with the same per-handler rule.</summary>
    /// <param name="sentence">The hit sentence.</param>
    private void _RaiseLimitHit(string sentence)
    {
        EventHandler<string>? handlers = LimitHit;
        if (handlers is null)
        {
            return;
        }

        foreach (Delegate handler in handlers.GetInvocationList())
        {
            try
            {
                ((EventHandler<string>)handler)(this, sentence);
            }
            catch (Exception exception)
            {
                // Boundary to foreign code: one failing handler must neither stop the others nor the job's end.
                HandlerFailed?.Invoke(this, exception);
            }
        }
    }

    #endregion
}
