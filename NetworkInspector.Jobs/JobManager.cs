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

    /// <summary>The live value of <see cref="JobsLimits.MaxActive"/>; <see langword="null"/> uses its
    /// default.</summary>
    private readonly Limit? _MaxActive;

    /// <summary>The live value of <see cref="JobsLimits.MaxQueued"/>; <see langword="null"/> uses its
    /// default.</summary>
    private readonly Limit? _MaxQueued;

    /// <summary>Optional application-supplied change hint formatter for limit hit sentences.</summary>
    private readonly Func<LimitDefinition, string>? _ChangeHint;

    /// <summary>The job list; Volatile.Read and Interlocked.CompareExchange only.</summary>
    private JobListState _State = JobListState.Empty;

    /// <summary>0/1: the first trim of this manager's life was reported; Interlocked.Exchange only.</summary>
    private int _LimitReported;

    /// <summary>
    /// Creates a manager that reads the time from <paramref name="time"/> and enforces <paramref name="endedKept"/>,
    /// <paramref name="maxActive"/>, and <paramref name="maxQueued"/>.
    /// </summary>
    /// <param name="time">The clock of the created, start, and end times and of the rate.</param>
    /// <param name="endedKept">The live value of <see cref="JobsLimits.EndedKept"/>; read at every end, so a change
    /// applies at the next end.</param>
    /// <param name="maxActive">Optional live value of <see cref="JobsLimits.MaxActive"/>; <see langword="null"/> uses
    /// the default of <see cref="JobsLimits.MaxActive"/>.</param>
    /// <param name="maxQueued">Optional live value of <see cref="JobsLimits.MaxQueued"/>; <see langword="null"/> uses
    /// the default of <see cref="JobsLimits.MaxQueued"/>.</param>
    /// <param name="changeHint">Optional formatter returning a change-hint sentence (ending with a period) for limit
    /// hit messages; <see langword="null"/> uses <see cref="JobsLimits.ChangeHint"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="time"/> or <paramref name="endedKept"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A provided <see cref="Limit"/> follows another definition than its expected
    /// <see cref="JobsLimits"/> entry.</exception>
    public JobManager(
        TimeProvider time,
        Limit endedKept,
        Limit? maxActive = null,
        Limit? maxQueued = null,
        Func<LimitDefinition, string>? changeHint = null)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(endedKept);
        _RequireLimit(endedKept, JobsLimits.EndedKept, nameof(endedKept));
        if (maxActive is not null)
        {
            _RequireLimit(maxActive, JobsLimits.MaxActive, nameof(maxActive));
        }

        if (maxQueued is not null)
        {
            _RequireLimit(maxQueued, JobsLimits.MaxQueued, nameof(maxQueued));
        }

        _Time = time;
        _EndedKept = endedKept;
        _MaxActive = maxActive;
        _MaxQueued = maxQueued;
        _ChangeHint = changeHint;
    }

    /// <summary>Verifies that <paramref name="limit"/> uses the exact <paramref name="expected"/> definition.</summary>
    private static void _RequireLimit(Limit limit, LimitDefinition expected, string paramName)
    {
        if (ReferenceEquals(limit.Definition, expected))
        {
            return;
        }

        string reason = limit.Definition.Key == expected.Key
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"The limit must use the {expected.Key} definition from JobsLimits, including its range and unit.")
            : string.Create(
                CultureInfo.InvariantCulture,
                $"The limit must be {expected.Key}, not {limit.Definition.Key}.");
        throw new ArgumentException(reason, paramName);
    }

    #endregion

    #region Start

    /// <summary>Starts asynchronous work as a job on the thread pool. Handlers run inline before dispatch.</summary>
    /// <param name="request">What the job is; validated here.</param>
    /// <param name="work">The work.</param>
    /// <param name="job">The handle when the method returns <see langword="true"/>.</param>
    /// <param name="failure"><see cref="JobFailureCode.InvalidRequest"/>, <see cref="JobFailureCode.NotAccepting"/>,
    /// or <see cref="JobFailureCode.LimitExceeded"/> when it returns <see langword="false"/>.</param>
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
    /// <param name="failure"><see cref="JobFailureCode.InvalidRequest"/>, <see cref="JobFailureCode.NotAccepting"/>,
    /// or <see cref="JobFailureCode.LimitExceeded"/> when it returns <see langword="false"/>.</param>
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

    /// <summary>Validates, admits into an active slot or FIFO queue, raises Changed, and dispatches ready
    /// work.</summary>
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

        // Fast reject when already stopping before allocating a JobEntry or CancellationTokenSource.
        if (!Volatile.Read(ref _State).Accepting)
        {
            failure = new JobFailure(JobFailureCode.NotAccepting, "The job manager is stopping and starts no new jobs.");
            job = null;
            return false;
        }

        if (!_TryAdmit(request, work, blockingWork, out JobEntry? entry, out bool runImmediately,
            out ImmutableArray<JobEntry> promoted, out failure))
        {
            job = null;
            return false;
        }

        _RaiseChanged();

        if (runImmediately)
        {
            ImmutableArray<JobEntry> batch = promoted.IsEmpty
                ? [entry]
                : promoted.Add(entry);
            _DispatchBatch(batch);
        }
        else if (!promoted.IsEmpty)
        {
            _DispatchBatch(promoted);
        }

        job = entry.Handle;
        failure = null;
        return true;
    }

    /// <summary>
    /// The request rules: UiName, Kind, Owner 1 to 200 Unicode scalar values, not whitespace-only, without control or
    /// bidi characters; Description not null and without control characters other than line breaks; CountUnit null or
    /// valid name; Instance null or of the form <c>kind:instance</c> (<see cref="_IsInstanceForm"/>).
    /// </summary>
    /// <param name="request">The request to check.</param>
    /// <param name="failure">An <see cref="JobFailureCode.InvalidRequest"/> naming the first broken rule when the
    /// method returns
    /// <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when every rule holds.</returns>
    private static bool _TryValidate(JobRequest request, [NotNullWhen(false)] out JobFailure? failure)
    {
        // Security: the names come from callers (plugins, agents through commands) and end up in thread names,
        // messages, and UI rows. Bounding them and forbidding control/bidi characters prevents memory bloat and
        // single-line spoofing.
        string? message = _CheckName(request.UiName, "The job name")
            ?? _CheckName(request.Kind, "The job kind")
            ?? _CheckName(request.Owner, "The job owner");

        if (message is null)
        {
            if (request.Description is null)
            {
                message = "The job description must not be null.";
            }
            else if (!_IsValidDescription(request.Description))
            {
                message = "The job description must not contain control characters other than line breaks.";
            }
            else if (request.CountUnit is not null)
            {
                message = _CheckName(request.CountUnit, "The count unit");
            }
        }

        if (message is null && request.Instance is not null && !_IsInstanceForm(request.Instance))
        {
            message = "The job instance must have the form kind:instance: a lower-case letter and up to 63 lower-case letters and digits, "
                + "a colon, and 1 to 128 letters, digits, dots, dashes, or underscores.";
        }

        failure = message is null
            ? null
            : new JobFailure(JobFailureCode.InvalidRequest, message);
        return failure is null;
    }

    /// <summary>Checks a single-line name field (1 to 200 Unicode scalar values, non-whitespace, no control/bidi
    /// characters).</summary>
    /// <param name="value">The candidate value.</param>
    /// <param name="fieldPhrase">The field phrase (for example <c>The job name</c>).</param>
    /// <returns><see langword="null"/> when valid; otherwise the single-line rule message.</returns>
    private static string? _CheckName(string? value, string fieldPhrase)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Create(CultureInfo.InvariantCulture, $"{fieldPhrase} must have 1 to 200 characters.");
        }

        ReadOnlySpan<char> span = value.AsSpan();
        int index = 0;
        int scalarCount = 0;
        while (index < span.Length)
        {
            char c = span[index];
            int step;
            if (c < 0x80)
            {
                if (JobText.IsForbiddenAscii(c, allowNewlines: false))
                {
                    return string.Create(
                        CultureInfo.InvariantCulture,
                        $"{fieldPhrase} must not contain control or line-break characters.");
                }

                step = 1;
            }
            else
            {
                OperationStatus status = Rune.DecodeFromUtf16(span[index..], out Rune rune, out int consumed);
                if (status != OperationStatus.Done || JobText.IsForbiddenNonAsciiRune(rune))
                {
                    return string.Create(
                        CultureInfo.InvariantCulture,
                        $"{fieldPhrase} must not contain control or line-break characters.");
                }

                step = consumed;
            }

            scalarCount++;
            if (scalarCount > _MaxNameLength)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{fieldPhrase} must have 1 to 200 characters.");
            }

            index += step;
        }

        return null;
    }

    /// <summary>Whether a description contains only allowed characters (CR/LF permitted; all other Cc controls,
    /// U+2028/U+2029, bidi controls, and unpaired surrogates forbidden).</summary>
    private static bool _IsValidDescription(string description)
    {
        ReadOnlySpan<char> span = description.AsSpan();
        int index = 0;
        while (index < span.Length)
        {
            char c = span[index];
            if (c < 0x80)
            {
                if (JobText.IsForbiddenAscii(c, allowNewlines: true))
                {
                    return false;
                }

                index++;
                continue;
            }

            OperationStatus status = Rune.DecodeFromUtf16(span[index..], out Rune rune, out int consumed);
            if (status != OperationStatus.Done || JobText.IsForbiddenNonAsciiRune(rune))
            {
                return false;
            }

            index += consumed;
        }

        return true;
    }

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

    /// <summary>
    /// Atomically checks <c>Accepting</c>, <c>jobs.maxActive</c>, and <c>jobs.maxQueued</c>, issues the next
    /// <see cref="JobId"/>, and either reserves an active slot or appends to the FIFO queue. Refusals never consume an
    /// id or leak a <see cref="CancellationTokenSource"/>.
    /// </summary>
    private bool _TryAdmit(
        JobRequest request,
        JobWork? work,
        BlockingJobWork? blockingWork,
        [NotNullWhen(true)] out JobEntry? entry,
        out bool runImmediately,
        out ImmutableArray<JobEntry> promoted,
        [NotNullWhen(false)] out JobFailure? failure)
    {
        JobEntry? candidate = null;
        while (true)
        {
            JobListState current = Volatile.Read(ref _State);
            if (!current.Accepting)
            {
                ((IDisposable?)candidate)?.Dispose();
                entry = null;
                runImmediately = false;
                promoted = [];
                failure = new JobFailure(JobFailureCode.NotAccepting, "The job manager is stopping and starts no new jobs.");
                return false;
            }

            LimitValue maxActiveValue = _MaxActive?.Value ?? JobsLimits.MaxActive.DefaultValue;
            LimitValue maxQueuedValue = _MaxQueued?.Value ?? JobsLimits.MaxQueued.DefaultValue;
            long maxActiveCeiling = maxActiveValue.Ceiling;
            long maxQueuedCeiling = maxQueuedValue.Ceiling;

            // If jobs.maxActive was raised live while jobs were waiting in FIFO order, promote queued jobs ahead of
            // this newly submitted start so FIFO ordering is preserved.
            (ImmutableArray<JobEntry> toPromote, ImmutableArray<JobEntry> remainingQueued, int slotsAfterPromotion) =
                _PopPromotions(current.Queued, current.RunningSlots, maxActiveCeiling);

            bool immediate = remainingQueued.IsEmpty && slotsAfterPromotion < maxActiveCeiling;
            if (!immediate && remainingQueued.Length >= maxQueuedCeiling)
            {
                // Commit any FIFO promotions unlocked by a live jobs.maxActive increase before refusing the new job,
                // so already queued work does not sit idle behind a rejected submission.
                int committedQueued = current.Queued.Length;
                int committedRunning = current.RunningSlots;
                if (!toPromote.IsEmpty)
                {
                    JobListState advanced = current with
                    {
                        Queued = remainingQueued,
                        RunningSlots = slotsAfterPromotion,
                        Version = current.Version + 1,
                    };
                    if (!ReferenceEquals(Interlocked.CompareExchange(ref _State, advanced, current), current))
                    {
                        continue;
                    }

                    committedQueued = remainingQueued.Length;
                    committedRunning = slotsAfterPromotion;
                    _RaiseChanged();
                    _DispatchBatch(toPromote);
                }

                ((IDisposable?)candidate)?.Dispose();
                entry = null;
                runImmediately = false;
                promoted = [];
                string waitingWord = committedQueued == 1
                    ? "job"
                    : "jobs";
                string activePhrase = committedRunning == 1
                    ? "1 active job is running"
                    : string.Create(CultureInfo.InvariantCulture, $"{committedRunning} active jobs are running");
                string eventText = string.Create(
                    CultureInfo.InvariantCulture,
                    $"The pending job queue already holds {JobsLimits.MaxQueued.Format(LimitValue.Of(committedQueued))} {waitingWord} while {activePhrase}");
                failure = new JobFailure(
                    JobFailureCode.LimitExceeded,
                    _FormatHitMessage(JobsLimits.MaxQueued, eventText, maxQueuedValue));
                return false;
            }

            long nextId = current.NextId + 1;
            if (candidate is null || candidate.Id.Value != nextId)
            {
                ((IDisposable?)candidate)?.Dispose();
                candidate = new JobEntry(
                    this,
                    new JobId(nextId),
                    request,
                    _Time.GetUtcNow(),
                    work,
                    blockingWork,
                    new JobProgress(_Time));
            }

            JobListState next = current with
            {
                Active = current.Active.Add(candidate),
                Queued = immediate
                    ? remainingQueued
                    : remainingQueued.Add(candidate),
                RunningSlots = immediate
                    ? slotsAfterPromotion + 1
                    : slotsAfterPromotion,
                NextId = nextId,
                Version = current.Version + 1,
            };

            if (ReferenceEquals(Interlocked.CompareExchange(ref _State, next, current), current))
            {
                entry = candidate;
                runImmediately = immediate;
                promoted = toPromote;
                failure = null;
                return true;
            }
        }
    }

    /// <summary>Splits up to the available active slots from the front of the FIFO queue.</summary>
    private static (ImmutableArray<JobEntry> Promoted, ImmutableArray<JobEntry> Remaining, int SlotsAfter)
        _PopPromotions(
            ImmutableArray<JobEntry> queued,
            int runningSlots,
            long maxActiveCeiling)
    {
        if (queued.IsEmpty || runningSlots >= maxActiveCeiling)
        {
            return ([], queued, runningSlots);
        }

        long available = maxActiveCeiling - runningSlots;
        int count = available >= queued.Length
            ? queued.Length
            : (int)available;
        ImmutableArray<JobEntry> promoted = count == queued.Length
            ? queued
            : queued.Slice(0, count);
        ImmutableArray<JobEntry> remaining = count == queued.Length
            ? []
            : queued.RemoveRange(0, count);
        return (promoted, remaining, runningSlots + count);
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

    /// <summary>Transitions each ready entry to Running and dispatches it without recursion if thread creation
    /// fails.</summary>
    private void _DispatchBatch(ImmutableArray<JobEntry> initial)
    {
        Queue<JobEntry>? extra = null;
        for (int index = 0; index < initial.Length; index++)
        {
            _DispatchOne(initial[index], ref extra);
        }

        while (extra is not null && extra.TryDequeue(out JobEntry? next))
        {
            _DispatchOne(next, ref extra);
        }
    }

    /// <summary>Attempts to transition one entry from Pending to Running and hand it to its thread.</summary>
    private void _DispatchOne(JobEntry entry, ref Queue<JobEntry>? extra)
    {
        // Invariant: Running is published before the thread or the pool item exists, so a very short job can never
        // reach its end state first and then be overwritten. A cancel that took the claim first makes TryBeginRunning
        // return false; the work is never called and the job is already retiring or ended.
        if (!entry.TryBeginRunning(_Time.GetUtcNow(), _Time.GetTimestamp()))
        {
            return;
        }

        _BumpVersion();
        _RaiseChanged();
        if (!_TryDispatch(entry, out Exception? spawnFailure))
        {
            // Top-level boundary of the thread creation: the thread never runs, and the job must not stay Running (its
            // Completion would never complete). Converted into the job's end state Failed with a one-line reason, and
            // any newly promoted FIFO jobs are drained iteratively so the queue never stalls or recurses deeply.
            entry.Finish(JobState.Failed, _OneLine(spawnFailure), _Time.GetUtcNow(), _Time.GetTimestamp());
            ImmutableArray<JobEntry> more = _RetireSingle(entry);
            if (!more.IsEmpty)
            {
                extra ??= new Queue<JobEntry>(more.Length);
                foreach (JobEntry promoted in more)
                {
                    extra.Enqueue(promoted);
                }
            }
        }
    }

    /// <summary>Hands Running work to its thread: a new background thread for blocking work, the pool for asynchronous
    /// work.</summary>
    /// <param name="entry">A job that this call made Running.</param>
    /// <param name="spawnFailure">The thread-creation failure when this method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the work was queued or started.</returns>
    private bool _TryDispatch(JobEntry entry, [NotNullWhen(false)] out Exception? spawnFailure)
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
            spawnFailure = null;
            return true;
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
            spawnFailure = null;
            return true;
        }
        catch (Exception exception)
        {
            spawnFailure = exception;
            return false;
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
    /// <c>{exception type name}: {message}</c> with every <c>Cc</c> control, <c>U+2028</c>/<c>U+2029</c>, bidi
    /// control, and unpaired surrogate replaced by a single space and the ends trimmed, for example
    /// <c>IOException: disk full</c>.
    /// </summary>
    /// <param name="exception">The exception of the failed job.</param>
    /// <returns>One line without control or line-break characters; the message part is
    /// <c>(the message could not be read)</c> when its getter throws.</returns>
    private static string _OneLine(Exception exception)
    {
        // A failure reason is shown in one list row and one message line, so control, line-break, and bidi characters
        // must not break or spoof it.
        string text = string.Concat(exception.GetType().Name, ": ", _MessageOf(exception));
        return JobText.BoundText(text, LimitValue.Off).Text.Trim();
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
    /// Retires an ended entry to the ended list, dispatches any FIFO queued jobs promoted by the freed slot, and
    /// reports the first retention trim through <see cref="LimitHit"/>.
    /// </summary>
    /// <param name="entry">A job whose end state is published.</param>
    private void _Retire(JobEntry entry)
    {
        ImmutableArray<JobEntry> promoted = _RetireSingle(entry);
        if (!promoted.IsEmpty)
        {
            _DispatchBatch(promoted);
        }
    }

    /// <summary>
    /// Moves an ended entry from Active to Ended, trims oldest ended entries above <c>jobs.endedKept</c>, and pops any
    /// FIFO queued entries eligible to run in one CompareExchange; then releases its token, completes its Completion,
    /// raises Changed, and reports the first trim of this manager's life through LimitHit.
    /// </summary>
    /// <param name="entry">A job whose end state is published.</param>
    /// <returns>Queued entries promoted to run by this retirement.</returns>
    private ImmutableArray<JobEntry> _RetireSingle(JobEntry entry)
    {
        int held;
        int trimmed;
        LimitValue effective = default;
        ImmutableArray<JobEntry> promoted = [];
        while (true)
        {
            JobListState current = Volatile.Read(ref _State);
            int index = current.Active.IndexOf(entry);
            if (index < 0)
            {
                // TryRemove took the ended entry before it reached the ended list; nothing to move, trim, or promote.
                held = 0;
                trimmed = 0;
                promoted = [];
                break;
            }

            // The limits are read once per decision (live values). Ceiling is long.MaxValue when a limit is off.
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

            int queuedIndex = current.Queued.IndexOf(entry);
            ImmutableArray<JobEntry> queued = queuedIndex >= 0
                ? current.Queued.RemoveAt(queuedIndex)
                : current.Queued;
            int runningSlots = queuedIndex >= 0
                ? current.RunningSlots
                : current.RunningSlots - 1;

            if (current.Accepting)
            {
                long maxActiveCeiling = (_MaxActive?.Value ?? JobsLimits.MaxActive.DefaultValue).Ceiling;
                (promoted, queued, runningSlots) = _PopPromotions(queued, runningSlots, maxActiveCeiling);
            }
            else
            {
                promoted = [];
            }

            JobListState next = current with
            {
                Active = current.Active.RemoveAt(index),
                Queued = queued,
                Ended = ended,
                RunningSlots = runningSlots,
                Version = current.Version + 1,
            };
            if (ReferenceEquals(Interlocked.CompareExchange(ref _State, next, current), current))
            {
                break;
            }
        }

        entry.ReleaseToken();
        entry.Complete();
        _RaiseChanged();

        // Never trim silently: the first trim of this manager's life is reported once with the hit sentence (a
        // degrading limit; later trims stay silent: one report per manager life is enough to name the limit).
        if (trimmed > 0 && Interlocked.Exchange(ref _LimitReported, 1) == 0)
        {
            string removed = trimmed == 1
                ? "the oldest ended job was removed"
                : string.Create(CultureInfo.InvariantCulture, $"the {trimmed} oldest ended jobs were removed");
            string eventText = string.Create(
                CultureInfo.InvariantCulture,
                $"The job list held {JobsLimits.EndedKept.Format(LimitValue.Of(held))} ended jobs, so {removed}");
            _RaiseLimitHit(_FormatHitMessage(JobsLimits.EndedKept, eventText, effective));
        }

        return promoted;
    }

    /// <summary>Formats a limit hit sentence using the optional custom change hint, falling back safely to the library
    /// default hint and notifying <see cref="HandlerFailed"/> if the custom formatter throws or returns an invalid
    /// hint.</summary>
    private string _FormatHitMessage(LimitDefinition definition, string eventText, LimitValue effective)
    {
        if (_ChangeHint is not null)
        {
            try
            {
                string customHint = _ChangeHint(definition);
                return definition.HitMessage(eventText, effective, customHint);
            }
            catch (Exception exception)
            {
                // Boundary to foreign code: a throwing or malformed change-hint delegate must not break limit
                // reporting.
                _RaiseHandlerFailed(exception);
            }
        }

        return definition.HitMessage(eventText, effective, JobsLimits.ChangeHint(definition));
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

        if (entry.RequestCancel(reason))
        {
            _BumpVersion();
            _RaiseChanged();
        }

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
        // is already an end state is removed too (it is between its end and _Retire); a pending or running one is
        // refused.
        ImmutableArray<JobEntry> promoted = [];
        while (true)
        {
            JobListState current = Volatile.Read(ref _State);
            JobListState next;
            int endedIndex = _IndexOf(current.Ended, id);
            if (endedIndex >= 0)
            {
                promoted = [];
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

                int queuedIndex = current.Queued.IndexOf(entry);
                ImmutableArray<JobEntry> queued = queuedIndex >= 0
                    ? current.Queued.RemoveAt(queuedIndex)
                    : current.Queued;
                int runningSlots = queuedIndex >= 0
                    ? current.RunningSlots
                    : current.RunningSlots - 1;
                if (current.Accepting)
                {
                    long maxActiveCeiling = (_MaxActive?.Value ?? JobsLimits.MaxActive.DefaultValue).Ceiling;
                    (promoted, queued, runningSlots) = _PopPromotions(queued, runningSlots, maxActiveCeiling);
                }
                else
                {
                    promoted = [];
                }

                next = current with
                {
                    Active = current.Active.RemoveAt(activeIndex),
                    Queued = queued,
                    RunningSlots = runningSlots,
                    Version = current.Version + 1,
                };
            }

            if (ReferenceEquals(Interlocked.CompareExchange(ref _State, next, current), current))
            {
                _RaiseChanged();
                if (!promoted.IsEmpty)
                {
                    _DispatchBatch(promoted);
                }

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

    /// <summary>Plus one per add, state change, first cancel request of a running job, and remove; a reader that saw
    /// the same version saw the same list.</summary>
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
    /// Raised after every add, state change, first cancel request of a running job, and remove, on the thread that made
    /// the change, outside any critical section. Each handler runs in its own try; a handler's exception goes to
    /// <see cref="HandlerFailed"/>.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>The hit sentence of <c>jobs.endedKept</c>, raised once per manager life at the first trim. Handlers as
    /// <see cref="Changed"/>.</summary>
    public event EventHandler<string>? LimitHit;

    /// <summary>Counts terminal exceptions thrown by <see cref="HandlerFailed"/> observers so observer failures are
    /// isolated without recursive callbacks.</summary>
    private long _ErrorObserverFailures;

    /// <summary>
    /// The exception of a cancellation callback, a custom <c>changeHint</c> delegate, or a <see cref="Changed"/> or
    /// <see cref="LimitHit"/> handler, so a failing callback is never silent. Each subscriber runs in its own try;
    /// exceptions thrown by an observer are isolated and counted so admitted jobs still dispatch and later subscribers
    /// still run.
    /// </summary>
    public event EventHandler<Exception>? HandlerFailed;

    /// <summary>Reports a cancellation callback exception on the observing thread.</summary>
    internal void ReportCallbackFailure(Exception exception) => _RaiseHandlerFailed(exception);

    /// <summary>Invokes every <see cref="HandlerFailed"/> observer independently and isolates terminal observer
    /// failures without recursing into application callbacks.</summary>
    /// <param name="exception">The observer or callback failure to report.</param>
    private void _RaiseHandlerFailed(Exception exception)
    {
        EventHandler<Exception>? observers = HandlerFailed;
        if (observers is null)
        {
            return;
        }

        foreach (Delegate observer in observers.GetInvocationList())
        {
            try
            {
                ((EventHandler<Exception>)observer)(this, exception);
            }
            catch (Exception)
            {
                // Terminal boundary: record observer failures atomically without re-entering callbacks or stranding
                // admitted jobs.
                _ = Interlocked.Increment(ref _ErrorObserverFailures);
            }
        }
    }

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
                _RaiseHandlerFailed(exception);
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
                _RaiseHandlerFailed(exception);
            }
        }
    }

    #endregion
}
