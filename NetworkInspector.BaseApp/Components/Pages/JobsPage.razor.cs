// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Pages;

/// <summary>The base page Jobs: pending and running jobs first in the order they were created, then ended jobs newest
/// first, as an
/// entry list (<see cref="EntryList{TItem}"/>): one entry per job with its state as stripe and word,
/// <c>kind · name</c>, the instance
/// badge, its status text (the failure reason of a failed job), a bar with its percent or, without a total, a pulse
/// with
/// <c>no total</c>, its duration, and More with Cancel and Remove; a hint line and Clear ended in two presses
/// (<see cref="ArmedClear"/>)
/// in the head; every field of the selected job in a panel at the bottom (<see cref="DetailsPanel{TItem}"/>); a narrow
/// bar above the
/// hint narrows the list by a literal text (name, kind, status text, failure reason) and by chips with counts (state,
/// instance), shows
/// how many jobs it hides, and says so when it hides every job.</summary>
/// <remarks>Refresh: <see cref="JobManager.Changed"/> through one coalescer; progress raises no event, so while a job
/// is pending or
/// runs and the page shows, a 250 ms timer signals a refresh (Perf: four refreshes per second at most, and only while
/// jobs run; each
/// takes one snapshot list, sorts it, and counts the chips in one pass, O(n log n) for the n listed jobs, which
/// <c>jobs.endedKept</c>
/// and the running jobs bound). Every action is a command with origin Ui (<c>jobs.cancel</c>, <c>jobs.remove</c>,
/// <c>jobs.clearEnded</c>). Render mode: its parent's (Interactive Server in the shell). Not thread-safe: the renderer
/// calls it on the
/// window's dispatcher; only the progress timer runs on a pool thread and touches nothing but the coalescer and two
/// flags.
/// Job texts: a status text or failure reason longer than <c>jobs.textLength</c> shows its first characters and a mark
/// in the entry, the
/// copy line, and the details, and the narrowing matches only the shown part (<see cref="JobTextCache"/>; Perf: the cut
/// is cached per
/// job by the text's reference, so a job that reports the same text again costs nothing).
/// Architecture: docs/architecture.md § BaseApp (Base page flows). Sync: README § Base pages (Jobs).</remarks>
public partial class JobsPage : IDisposable
{
    #region Services and state

    /// <summary>The composition.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>Runs commands with origin Ui.</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>The window's view state (visibility, the open state of the details).</summary>
    [Inject]
    private ShellSession _Session { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The display zone (the times of the details).</summary>
    [Inject]
    private DisplayZone _Zone { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change; the language of the instance chips).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>Ends the progress timer when the page goes away.</summary>
    private readonly CancellationTokenSource _Stop = new();

    /// <summary>The token of <see cref="_Stop"/>, taken once at construction.</summary>
    /// <remarks>Why: a refresh can still arrive after <see cref="Dispose"/> (a coalescer timer callback already running
    /// when it is
    /// disposed), and <see cref="CancellationTokenSource.Token"/> throws on a disposed source, which would fault an
    /// unawaited task.
    /// The copy stays readable after the dispose, and Dispose cancels before it disposes, so a later wait ends as
    /// cancelled.</remarks>
    private readonly CancellationToken _StopToken;

    /// <summary>Creates the page and takes the stop token.</summary>
    public JobsPage() => _StopToken = _Stop.Token;

    /// <summary>The details panel of the selected job.</summary>
    private DetailsPanel<JobSnapshot>? _Details;

    /// <summary>The entry list (Details in an entry's menu selects its row through it).</summary>
    private EntryList<JobSnapshot>? _List;

    /// <summary>Whether the selected job left the list (removed by anyone) while it was selected; the open panel then
    /// says so instead
    /// of showing another job. Cleared by the next selection or open.</summary>
    private bool _SelectedGone;

    /// <summary>Whether the details panel is open in this window (the Details tool's pressed state).</summary>
    private bool _DetailsOpen;

    /// <summary>The rows: every listed job in the page's order (<see cref="CompareOrder"/>), narrowed by the
    /// bar.</summary>
    private SnapshotRowSource<JobSnapshot> _Source = null!;

    /// <summary>Follows the job manager.</summary>
    private RefreshCoalescer? _Refresh;

    /// <summary>The selected job, or null.</summary>
    private JobSnapshot? _Selected;

    /// <summary>The live <c>jobs.textLength</c>: the longest status text and failure reason the page shows; set in
    /// <see cref="OnInitialized"/>.</summary>
    private Limit _TextLength = null!;

    /// <summary>The shown texts of the listed jobs, cut to <see cref="_TextLength"/> (renderer thread only).</summary>
    private readonly JobTextCache _Cuts = new();

    /// <summary>1 while the progress timer runs (Interlocked).</summary>
    private int _Ticking;

    /// <summary>1 while the last refresh found a pending or running job (Volatile): the progress timer runs on while it
    /// is set.</summary>
    private int _Active;

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <inheritdoc/>
    /// <remarks>Disarms Clear ended, so an armed clear never waits on a page shown again later, and stops the hub
    /// subscription, the
    /// progress timer, and the coalescer, in that order.</remarks>
    public void Dispose()
    {
        _ClearState?.Clear.Disarm();
        _Composition.Jobs.Changed -= _OnChanged;
        _Stop.Cancel();
        _Refresh?.Dispose();
        _Stop.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    protected override void OnInitialized()
    {
        // The live holder follows a changed setting without a lookup per render. Non-null: a base limit.
        _TextLength = _Composition.Settings.View(SettingScopeId.Application).GetLiveLimit(BaseAppLimits.JobsTextLength
            .Key)!;

        // The first snapshot counts the chips before the first render, so the narrow bar's restore finds the values it
        // may keep.
        _Source = new SnapshotRowSource<JobSnapshot>(static job => job.Id.Value, _Composition.Messages, CompareOrder);
        _Source.Replace(_Composition.Jobs.Read());
        _Counts = CountsOf(_Source.All, _Narrowing);

        // The panel restores its open state of this window; the tool starts with the same state.
        _DetailsOpen = _Session.IsDetailsOpen(BasePages.JobsId);
    }

    /// <inheritdoc/>
    protected override void OnAfterRender(bool firstRender)
    {
        if (!RendererInfo.IsInteractive || _Refresh is not null)
        {
            return;
        }

        _Refresh = new RefreshCoalescer(TimeProvider.System, () => InvokeAsync(_OnRefresh), 10, _Session, _Composition
            .Messages);
        _Composition.Jobs.Changed += _OnChanged;
        _Refresh.Signal();
    }

    #endregion

    #region Top row

    /// <summary>The top row's tools, built per render in the window language: Details opens or closes the details of
    /// the selected job;
    /// Clear ended removes every ended job in two presses (and Cancel while it is armed). Clear ended acts on every
    /// ended job, also
    /// while a narrowing hides some, and is disabled with <c>No ended jobs</c> while none has ended. Sync: the UI tests
    /// (data-tool=details, jobs-clear-ended, jobs-clear-ended-cancel).</summary>
    private IReadOnlyList<Tool> _Tools =>
    [
        DetailsPageRules.DetailsTool(_T, _DetailsOpen, _Selected is not null, _ToggleDetailsAsync),
        .. _ClearEnded.Tools(_Counts.Ended),
    ];

    /// <summary>The two-press Clear ended of the texts it was built with, or null before the first render.</summary>
    private (BaseTexts Texts, ArmedClear Clear)? _ClearState;

    /// <summary>The two-press Clear ended in the window language; a language change builds a new one, which starts
    /// disarmed (its texts
    /// are taken at construction).</summary>
    private ArmedClear _ClearEnded
    {
        get
        {
            BaseTexts t = _T;
            if (_ClearState is not { } state || !ReferenceEquals(state.Texts, t))
            {
                state = (t, new ArmedClear("jobs-clear-ended", t.ClearEnded, t.ClearEndedIdle, t.ClearEndedArmed, t.Cancel,
                    t.ClearCancelTip, t.NoEndedJobs, _ClearEndedNowAsync, StateHasChanged));
                _ClearState = state;
            }

            return state.Clear;
        }
    }

    /// <summary>The second press of Clear ended: removes every ended job with <c>jobs.clearEnded</c> (confirmed by the
    /// two presses, so
    /// no popup) and drops the selection of an ended job, which the clear removes.</summary>
    /// <returns>A task.</returns>
    private async Task _ClearEndedNowAsync()
    {
        _ = await _Commands.RunAsync(JobCommands.ClearEnded.Name, confirm: true).ConfigureAwait(true);
        if (_Selected is { } selected && !IsActive(selected))
        {
            _Selected = null;
        }
    }

    #endregion

    #region Entries

    /// <summary>The fact names and the table of the list in the language they were built in: <c>Duration</c> on the one
    /// fact; the
    /// headings <c>State</c>, <c>Job</c>, and <c>Progress</c>.</summary>
    private (BaseTexts Texts, IReadOnlyList<string> Names, EntryTable Table)? _ListTextsState;

    /// <summary>The fact names and the table in the window language; the same instances until the language changes, so
    /// the list builds
    /// its root attribute and its column style once per language (<see cref="EntryList{TItem}.FactNames"/>,
    /// <see cref="EntryList{TItem}.Table"/>).</summary>
    /// <remarks>The widths in rem: a duration 7, the progress bar with its percent 9.5 (the mockup's bar width, so the
    /// bars of all jobs
    /// line up as in its item cards). A job without progress keeps the progress column empty. Sync: the fact order of
    /// <see cref="EntryOf"/> (the duration); the bar width EntryLookTests measures.</remarks>
    private (BaseTexts Texts, IReadOnlyList<string> Names, EntryTable Table) _ListTexts
    {
        get
        {
            BaseTexts t = _T;
            if (_ListTextsState is not { } state || !ReferenceEquals(state.Texts, t))
            {
                state = (t, [t.FactNameDuration],
                    new EntryTable(t.Column("state"), t.Column("job"), [7], ProgressTitle: t.Column("progress"),
                        ProgressWidthRem: 9.5));
                _ListTextsState = state;
            }

            return state;
        }
    }

    /// <summary>The fact names in the window language (<see cref="_ListTexts"/>): the card shows each before its value,
    /// the table heads
    /// its fact columns with them.</summary>
    private IReadOnlyList<string> _FactNames => _ListTexts.Names;

    /// <summary>The table form of the list in the window language (<see cref="_ListTexts"/>): State, Job, Duration,
    /// Progress.</summary>
    private EntryTable _Table => _ListTexts.Table;

    /// <summary>What an entry shows, without tools: its actions (the list's Copy, Cancel, Remove, Details) live in its
    /// row menu only,
    /// which its More opens (<see cref="RowMenuOf"/>).</summary>
    /// <param name="job">The job.</param>
    /// <returns>The entry's view.</returns>
    /// <remarks>Perf: called by the list once per rendered row and render; no tool is built per row.</remarks>
    private EntryView _EntryOf(JobSnapshot job) => EntryOf(job, _T, TimeProvider.System.GetUtcNow(), [], _TextsOf(job));

    /// <summary>The shown texts of a job in the window language, cut to <c>jobs.textLength</c> (cached per
    /// job).</summary>
    /// <param name="job">The job.</param>
    /// <returns>The texts.</returns>
    private JobTexts _TextsOf(JobSnapshot job) => _Cuts.Get(job, _TextLength.Ceiling, _T);

    /// <summary>The shown texts of a job: its status text and failure reason, each cut to <paramref name="limit"/>
    /// characters with the
    /// mark of a cut one.</summary>
    /// <param name="job">The job.</param>
    /// <param name="limit">The <see cref="Limit.Ceiling"/> of <c>jobs.textLength</c> (<see cref="long.MaxValue"/> when
    /// off), at least 1.</param>
    /// <param name="t">The texts of the window language (the marks).</param>
    /// <returns>The texts; a text within the limit is the job's own string (no copy) without a mark.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="job"/> or <paramref name="t"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is below 1.</exception>
    /// <remarks>Security: job texts come from plugins and may be any size; the window receives at most the limit per
    /// text, ten times
    /// a second. Cost: one substring and one mark per cut text; the page caches the result per job
    /// (<see cref="JobTextCache"/>).</remarks>
    internal static JobTexts TextsOf(JobSnapshot job, long limit, BaseTexts t)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(t);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        (string? status, string? statusMark) = _CutOf(job.Progress.Status, limit, t);
        (string? reason, string? reasonMark) = _CutOf(job.FailureReason, limit, t);
        (string? description, string? descriptionMark) = _CutDescriptionOf(job.Request.Description, limit, t);
        return new JobTexts(status, statusMark, reason, reasonMark, description, descriptionMark);
    }

    /// <summary>One description bounded and sanitized through <see cref="JobText.BoundDescription"/> with its
    /// mark.</summary>
    /// <param name="text">The description text.</param>
    /// <param name="limit">The most Unicode scalar values kept, at least 1 (<see cref="long.MaxValue"/> for
    /// off).</param>
    /// <param name="t">The texts of the marks.</param>
    /// <returns>The bounded description and its mark when shortened.</returns>
    private static (string? Text, string? Mark) _CutDescriptionOf(string? text, long limit, BaseTexts t)
    {
        if (text is null)
        {
            return (null, null);
        }

        BoundedJobText bounded = JobText.BoundDescription(text, _ToLimitValue(limit));
        return bounded.Shortened
            ? (bounded.Text, t.JobTextShortened(bounded.KeptCount, bounded.OriginalCount))
            : (bounded.Text, null);
    }

    /// <summary>One text bounded and sanitized through <see cref="JobText.BoundText"/> with its mark.</summary>
    /// <param name="text">The text, or null.</param>
    /// <param name="limit">The most Unicode scalar values kept, at least 1 (<see cref="long.MaxValue"/> for
    /// off).</param>
    /// <param name="t">The texts of the marks.</param>
    /// <returns>The bounded text and null for a text within the limit or null; else its kept prefix and the
    /// mark.</returns>
    private static (string? Text, string? Mark) _CutOf(string? text, long limit, BaseTexts t)
    {
        if (text is null)
        {
            return (null, null);
        }

        BoundedJobText bounded = JobText.BoundText(text, _ToLimitValue(limit));
        return bounded.Shortened
            ? (bounded.Text, t.JobTextShortened(bounded.KeptCount, bounded.OriginalCount))
            : (bounded.Text, null);
    }

    /// <summary>Converts a ceiling (<see cref="long.MaxValue"/> when off, else at least 1) into a
    /// <see cref="LimitValue"/>.</summary>
    internal static LimitValue ToLimitValue(long limit) => _ToLimitValue(limit);

    /// <summary>Converts a ceiling (<see cref="long.MaxValue"/> when off, else at least 1) into a
    /// <see cref="LimitValue"/>.</summary>
    private static LimitValue _ToLimitValue(long limit)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        return limit == long.MaxValue
            ? LimitValue.Off
            : LimitValue.Of(limit);
    }

    /// <summary>What an entry shows: its tone and state word, <c>kind · name</c>, the instance badge, the status text
    /// (the failure
    /// reason of a failed job), the duration as its fact, the progress, and the given tools.</summary>
    /// <param name="job">The job.</param>
    /// <param name="t">The texts of the window language.</param>
    /// <param name="now">The instant a running job's duration counts to.</param>
    /// <param name="tools">The entry's tools.</param>
    /// <param name="texts">The job's shown texts (<see cref="TextsOf"/>); null shows them whole.</param>
    /// <returns>The view; no fact before the job started, no badge for an instance text that is no
    /// <c>kind:instance</c>.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static EntryView EntryOf(JobSnapshot job, BaseTexts t, DateTimeOffset now, IReadOnlyList<Tool> tools,
        JobTexts? texts = null)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(tools);
        JobTexts shown = texts ?? JobTexts.Whole(job);
        string? detail = job.State == JobState.Failed
            ? shown.Reason
            : shown.Status;
        string? duration = DurationOf(job, now);
        IReadOnlyList<string> facts = duration is null
            ? []
            : [duration];
        return new EntryView(ToneOf(job.State), _StateWordOf(t, job.State), TitleOf(job), detail, facts, tools,
            MessagesPage.InstanceOf(job.Request.Instance), progress: ProgressOf(job, t));
    }

    /// <summary>The main line of a job's entry: its kind and its name, <c>sample.count · Count to 100</c>.</summary>
    /// <param name="job">The job.</param>
    /// <returns>The title; never blank, because the separator is always there.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="job"/> is null.</exception>
    internal static string TitleOf(JobSnapshot job)
    {
        ArgumentNullException.ThrowIfNull(job);
        return job.Request.Kind + " · " + job.Request.UiName;
    }

    /// <summary>The tone of a state: pending and cancelled are idle, running is running, completed is done, failed is
    /// failed.</summary>
    /// <param name="state">The state.</param>
    /// <returns>The tone; an undeclared state value counts as idle.</returns>
    internal static EntryTone ToneOf(JobState state) => state switch
    {
        JobState.Running => EntryTone.Running,
        JobState.Completed => EntryTone.Done,
        JobState.Failed => EntryTone.Failed,
        _ => EntryTone.Idle,
    };

    /// <summary>The value of a state as the agent reads write it and the base's words look it up: its name in lower
    /// case.</summary>
    /// <param name="state">The state.</param>
    /// <returns>For example <c>running</c>; an undeclared value is <c>pending</c>, the state that claims
    /// nothing.</returns>
    /// <remarks>Perf: a switch over constants, so no <see cref="Enum.ToString()"/> allocates per rendered
    /// row.</remarks>
    internal static string StateValueOf(JobState state) => state switch
    {
        JobState.Running => "running",
        JobState.Completed => "completed",
        JobState.Cancelled => "cancelled",
        JobState.Failed => "failed",
        _ => "pending",
    };

    /// <summary>The state word of a job in a language.</summary>
    /// <param name="t">The texts.</param>
    /// <param name="state">The state.</param>
    /// <returns>The word, for example <c>running</c>.</returns>
    private static string _StateWordOf(BaseTexts t, JobState state) => t.Word(StateValueOf(state));

    /// <summary>Whether a job has not ended yet: pending or running.</summary>
    /// <param name="job">The job.</param>
    /// <returns><see langword="true"/> while it is pending or running.</returns>
    internal static bool IsActive(JobSnapshot job) => job.State is JobState.Pending or JobState.Running;

    /// <summary>The progress of a job's entry: a bar with its percent when the job knows how far it is (in any state,
    /// so an ended job
    /// keeps where it stopped), a pulse with <c>no total</c> and its tooltip while it runs without a total, else
    /// none.</summary>
    /// <param name="job">The job.</param>
    /// <param name="t">The texts of the window language.</param>
    /// <returns>The progress, or null for a pending or ended job without a known part.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>The bar's fraction is the shown percent divided by 100, so bar and text always agree (<c>99.6 %</c> is
    /// <c>100 %</c>
    /// on both).</remarks>
    internal static EntryProgress? ProgressOf(JobSnapshot job, BaseTexts t)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(t);
        if (PercentOf(job) is int percent)
        {
            return new EntryProgress(percent / 100.0, Invariant($"{percent} %"));
        }

        return job.State == JobState.Running
            ? new EntryProgress(null, t.ProgressNoTotal, t.NoTotalTip)
            : null;
    }

    /// <summary>The percent of a job with a known fraction or a count with a total.</summary>
    /// <param name="job">The job.</param>
    /// <returns>0 to 100, or null without a fraction and without a total.</returns>
    /// <remarks>The fraction wins over the count, as <see cref="JobProgressSnapshot"/> reports both; a count past its
    /// total and a
    /// fraction outside 0 to 1 are clamped, a fraction that is not a number counts as unknown.</remarks>
    internal static int? PercentOf(JobSnapshot job)
    {
        ArgumentNullException.ThrowIfNull(job);
        JobProgressSnapshot progress = job.Progress;
        double? fraction = progress.Fraction;
        if (fraction is null && progress.Total > 0)
        {
            fraction = (double)progress.Count / progress.Total;
        }

        return fraction is double value && !double.IsNaN(value)
            ? (int)Math.Clamp(Math.Round(value * 100), 0, 100)
            : null;
    }

    /// <summary>The duration of a job: started to ended, or to <paramref name="now"/> while it runs.</summary>
    /// <param name="job">The job.</param>
    /// <param name="now">The instant a running job counts to.</param>
    /// <returns>The text, or null before the start (a pending job, or one cancelled before it ran).</returns>
    internal static string? DurationOf(JobSnapshot job, DateTimeOffset now) => job.Started is { } started
        ? DisplayFormat.Duration((job.Ended ?? now) - started)
        : null;

    /// <summary>The order of the list: pending and running jobs first by creation (the older first), then ended jobs by
    /// their end,
    /// newest first; ties break by the job id (older first among the active, newer first among the ended), so the order
    /// is total.</summary>
    /// <param name="left">A job.</param>
    /// <param name="right">Another job.</param>
    /// <returns>Below 0 when <paramref name="left"/> comes first, above 0 when <paramref name="right"/> does, 0 for the
    /// same id.</returns>
    /// <remarks>Why the page sorts although <see cref="JobManager.Read"/> already lists the active jobs first: each
    /// snapshot is taken
    /// after the list, so a job that ends in between reads as ended at an active place; the sort puts it among the
    /// ended.</remarks>
    internal static int CompareOrder(JobSnapshot left, JobSnapshot right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        bool leftActive = IsActive(left);
        if (leftActive != IsActive(right))
        {
            return leftActive
                ? -1
                : 1;
        }

        if (leftActive)
        {
            int byCreation = left.Created.CompareTo(right.Created);
            return byCreation != 0
                ? byCreation
                : left.Id.Value.CompareTo(right.Id.Value);
        }

        // Both ended: an ended job always has its end time; the newer end first.
        int byEnd = Nullable.Compare(right.Ended, left.Ended);
        return byEnd != 0
            ? byEnd
            : right.Id.Value.CompareTo(left.Id.Value);
    }

    /// <summary>The copy line of a job: <c>kind · name</c>, state, progress text, status text, tab-separated.</summary>
    /// <param name="job">The job.</param>
    /// <returns>The line.</returns>
    private string _CopyLine(JobSnapshot job) => CopyLineOf(job, _T, _TextsOf(job));

    /// <summary>The copy line of a job in a language: <c>kind · name</c>, state word, progress text, and the entry's
    /// second line,
    /// tab-separated; an absent part is empty.</summary>
    /// <param name="job">The job.</param>
    /// <param name="t">The texts of the window language.</param>
    /// <param name="texts">The job's shown texts (<see cref="TextsOf"/>); null copies them whole. A cut text copies as
    /// shown,
    /// without its mark.</param>
    /// <returns>The line.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static string CopyLineOf(JobSnapshot job, BaseTexts t, JobTexts? texts = null)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(t);
        JobTexts shown = texts ?? JobTexts.Whole(job);
        string detail = (job.State == JobState.Failed
            ? shown.Reason
            : shown.Status) ?? string.Empty;
        return string.Join('\t', TitleOf(job), _StateWordOf(t, job.State), ProgressOf(job, t)?.Text ?? string.Empty,
            detail);
    }

    #endregion

    #region Narrowing

    /// <summary>
    /// The facet id of the state chips. Sync: the UI tests (NarrowingTests, <c>data-facet='state'</c>).
    /// </summary>
    internal const string StateFacet = "state";

    /// <summary>
    /// The facet id of the instance chips. Sync: the UI tests (NarrowingTests, <c>data-facet='instance'</c>).
    /// </summary>
    internal const string InstanceFacet = "instance";

    /// <summary>The states in the order of their chips: the life of a job.</summary>
    private static readonly JobState[] _ChipStates = [JobState.Pending, JobState.Running, JobState.Completed, JobState
        .Cancelled, JobState.Failed];

    /// <summary>The narrowing of the bar now; empty until the bar restored the window's narrowing.</summary>
    private NarrowState _Narrow = NarrowState.Empty;

    /// <summary>The narrowing of the rows for <see cref="_Narrow"/>.</summary>
    private JobNarrowing _Narrowing = JobNarrowing.None;

    /// <summary>The chip counts, the ended jobs, and whether a job is active, of the last snapshot under the last
    /// narrowing.</summary>
    private JobCounts _Counts = JobCounts.Empty;

    /// <summary>The chips of the last build and what they were built from: the texts, the counts, and the
    /// narrowing.</summary>
    private (BaseTexts Texts, JobCounts Counts, NarrowState Narrow, IReadOnlyList<NarrowFacet> Facets)? _FacetsState;

    /// <summary>The narrow bar's chip groups with their counts, in the window language; the same list until the counts,
    /// the narrowing,
    /// or the language change, so the bar renders its chips again only then.</summary>
    private IReadOnlyList<NarrowFacet> _Facets
    {
        get
        {
            BaseTexts t = _T;
            if (_FacetsState is { } state && ReferenceEquals(state.Texts, t) && ReferenceEquals(state.Counts, _Counts)
                && ReferenceEquals(state.Narrow, _Narrow))
            {
                return state.Facets;
            }

            IReadOnlyList<NarrowFacet> facets = FacetsOf(_Counts, _Narrow, t, _InstanceLabel);
            _FacetsState = (t, _Counts, _Narrow, facets);
            return facets;
        }
    }

    /// <summary>The empty sentence of the list: how to clear the filter while it hides every job, else what appears
    /// there.</summary>
    private string _EmptyText => _Source.IsNarrowed && _Source.Total > 0
        ? _T.NoMatch(_T.JobsWord)
        : _T.JobsEmpty;

    /// <summary>The narrow bar changed (or restored the window's narrowing): the rows narrow at once and the chips
    /// count again; the
    /// render the callback starts shows both.</summary>
    /// <param name="state">The narrowing of the bar.</param>
    /// <returns>A completed task.</returns>
    private Task _OnNarrowAsync(NarrowState state)
    {
        _Narrow = state;
        _Narrowing = NarrowingOf(state, _TextLength);
        _Source.Narrow(MatchOf(_Narrowing));
        _Counts = CountsOf(_Source.All, _Narrowing);
        return Task.CompletedTask;
    }

    /// <summary>The match function of a narrowing for the row source.</summary>
    /// <param name="narrowing">The narrowing.</param>
    /// <returns>Its <see cref="JobNarrowing.Passes"/>, or null for an empty narrowing (the source then shows every job
    /// without a
    /// pass).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="narrowing"/> is null.</exception>
    internal static Func<JobSnapshot, bool>? MatchOf(JobNarrowing narrowing)
    {
        ArgumentNullException.ThrowIfNull(narrowing);
        return narrowing.IsEmpty
            ? null
            : narrowing.Passes;
    }

    /// <summary>The filter of the rows for a state of the bar: its matcher (built once by the bar), its pressed states,
    /// and its one
    /// pressed instance.</summary>
    /// <param name="state">The bar's state.</param>
    /// <param name="textLength">The live <c>jobs.textLength</c>: the matcher sees only the shown part of a status text
    /// or failure
    /// reason; null shows them whole.</param>
    /// <returns>The narrowing; <see cref="JobNarrowing.IsEmpty"/> for an empty state.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is null.</exception>
    /// <remarks>A value of a facet this page does not have is ignored (the bar keeps only offered values).</remarks>
    internal static JobNarrowing NarrowingOf(NarrowState state, Limit? textLength = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        List<JobState> states = new(_ChipStates.Length);
        foreach (JobState chip in _ChipStates)
        {
            if (state.Has(StateFacet, StateValueOf(chip)))
            {
                states.Add(chip);
            }
        }

        string? instance = null;
        if (state.Picked.TryGetValue(InstanceFacet, out IReadOnlySet<string>? values))
        {
            foreach (string value in values)
            {
                instance = value;
                break;
            }
        }

        return new JobNarrowing(state.Matcher, states, instance, textLength);
    }

    /// <summary>Counts the chips of a snapshot under a narrowing in one pass: per state the jobs that pass the text and
    /// the instance,
    /// per instance the jobs that pass the text and the states, the ended jobs, and whether any job is pending or
    /// running.</summary>
    /// <param name="jobs">Every listed job, before the narrowing.</param>
    /// <param name="narrowing">The narrowing.</param>
    /// <returns>The counts; every instance of the list has a count, also 0.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>The ended count and the active flag ignore the narrowing: Clear ended acts on every ended job and the
    /// progress timer
    /// follows every running one. Cost: O(n) for n jobs and one table of the instances.</remarks>
    internal static JobCounts CountsOf(IReadOnlyList<JobSnapshot> jobs, JobNarrowing narrowing)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        ArgumentNullException.ThrowIfNull(narrowing);
        long[] states = new long[_ChipStates.Length];
        Dictionary<string, long> instances = new(StringComparer.Ordinal);
        long ended = 0;
        bool active = false;
        foreach (JobSnapshot job in jobs)
        {
            // The parts of the narrowing, each read once: a chip counts the jobs that pass every other part.
            bool textPasses = narrowing.TextPasses(job);
            bool statePasses = narrowing.StatePasses(job.State);
            bool instancePasses = narrowing.InstancePasses(job.Request.Instance);
            if (textPasses && instancePasses && (uint)job.State < (uint)states.Length)
            {
                states[(int)job.State]++;
            }

            // Every instance of the list gets its key, also at 0, so its chip stays and can be pressed.
            if (job.Request.Instance is { Length: > 0 } instance)
            {
                long passing = instances.GetValueOrDefault(instance);
                if (textPasses && statePasses)
                {
                    passing++;
                }

                instances[instance] = passing;
            }

            if (IsActive(job))
            {
                active = true;
            }
            else
            {
                ended++;
            }
        }

        return new JobCounts(states, instances, ended, active);
    }

    /// <summary>The chip groups of the bar: state (pending, running, completed, cancelled, failed, several at once) and
    /// instance (one
    /// at a time, each instance of the list in ordinal order), each chip with the count of its jobs that pass every
    /// other
    /// narrowing.</summary>
    /// <param name="counts">The counts of the last snapshot.</param>
    /// <param name="narrow">The bar's narrowing: a pressed instance the list no longer holds stays as a chip with 0, so
    /// it can be
    /// released.</param>
    /// <param name="t">The texts of the window language (the state words are the chip labels).</param>
    /// <param name="instanceLabel">The label of an instance text.</param>
    /// <returns>The groups; the instance group only when it has a chip.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>A label of only white space shows <see cref="DetailsField.Absent"/>. Cost: O(v log v) for v distinct
    /// instances, once
    /// per refresh or change.</remarks>
    internal static IReadOnlyList<NarrowFacet> FacetsOf(JobCounts counts, NarrowState narrow, BaseTexts t, Func<string,
        string> instanceLabel)
    {
        ArgumentNullException.ThrowIfNull(counts);
        ArgumentNullException.ThrowIfNull(narrow);
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(instanceLabel);
        NarrowChoice[] states = new NarrowChoice[_ChipStates.Length];
        for (int index = 0; index < states.Length; index++)
        {
            JobState state = _ChipStates[index];
            states[index] = new NarrowChoice(StateValueOf(state), _StateWordOf(t, state), counts.StateCount(state));
        }

        List<NarrowFacet> facets = [new NarrowFacet(StateFacet, t.Column(StateFacet), states)];
        List<NarrowChoice> instances = new(counts.Instances.Count + 1);
        foreach (KeyValuePair<string, long> pair in counts.Instances)
        {
            instances.Add(new NarrowChoice(pair.Key, _LabelOf(instanceLabel(pair.Key)), pair.Value));
        }

        // A pressed instance the list no longer holds stays as a chip with 0, so the person can release it.
        if (NarrowingOf(narrow).Instance is { Length: > 0 } picked && !counts.Instances.ContainsKey(picked))
        {
            instances.Add(new NarrowChoice(picked, _LabelOf(instanceLabel(picked)), 0));
        }

        if (instances.Count > 0)
        {
            instances.Sort(static (left, right) => string.CompareOrdinal(left.Value, right.Value));
            facets.Add(new NarrowFacet(InstanceFacet, t.Column(InstanceFacet), instances, Multiple: false));
        }

        return facets;
    }

    /// <summary>A chip label that is never blank.</summary>
    /// <param name="label">The label.</param>
    /// <returns>The label, or <see cref="DetailsField.Absent"/> for one of only white space.</returns>
    private static string _LabelOf(string label) => string.IsNullOrWhiteSpace(label)
        ? DetailsField.Absent
        : label;

    /// <summary>The label of an instance chip: the instance as its badge's tooltip names it in the window language, or
    /// the stored text
    /// when it is no <c>kind:instance</c>.</summary>
    /// <param name="instance">The instance text.</param>
    /// <returns>The label.</returns>
    private string _InstanceLabel(string instance)
    {
        if (MessagesPage.InstanceOf(instance) is not { } id)
        {
            return instance;
        }

        InstanceFace? face = _Composition.Targets.TryGetFace(id, out InstanceFace? found)
            ? found
            : null;
        return InstanceBadge.TipOf(_Composition, _View?.Language ?? "en", id, face);
    }

    #endregion

    #region Refresh

    /// <summary>
    /// The period of the progress timer: a quarter second, the rate the hint line names.
    /// Sync: <c>BaseTexts.JobsHint</c>.
    /// </summary>
    private static readonly TimeSpan _ProgressPeriod = TimeSpan.FromMilliseconds(250);

    /// <summary>The job manager changed on any thread: one coalesced refresh.</summary>
    /// <param name="sender">The manager.</param>
    /// <param name="args">The event.</param>
    private void _OnChanged(object? sender, EventArgs args) => _Refresh?.Signal();

    /// <summary>Replaces the rows, counts the chips, follows the selected job (a job that left the list is gone), and
    /// starts the
    /// progress timer while a job is pending or running.</summary>
    /// <remarks>A refresh that arrives after <see cref="Dispose"/> does nothing: the page is gone.</remarks>
    private void _OnRefresh()
    {
        if (_StopToken.IsCancellationRequested)
        {
            return;
        }

        IReadOnlyList<JobSnapshot> jobs = _Composition.Jobs.Read();
        _Cuts.Keep(jobs);
        _Source.Replace(jobs);
        _Counts = CountsOf(_Source.All, _Narrowing);
        if (_Selected is { } selected)
        {
            _Selected = _Find(jobs, selected);
            _SelectedGone = _Selected is null;
        }

        StateHasChanged();
        Volatile.Write(ref _Active, _Counts.AnyActive ? 1 : 0);
        if (_Counts.AnyActive && Interlocked.Exchange(ref _Ticking, 1) == 0)
        {
            _ = _TickAsync();
        }
    }

    /// <summary>Signals a refresh every quarter second while the last refresh found a pending or running job (progress
    /// raises no
    /// event).</summary>
    /// <returns>A task that never faults.</returns>
    /// <remarks>Thread safety: runs on a pool thread and touches only the thread-safe coalescer and the flags
    /// <see cref="_Active"/>
    /// (Volatile) and <see cref="_Ticking"/> (Interlocked). A refresh that finds an active job while the timer is
    /// ending would find
    /// <see cref="_Ticking"/> still set and start none, so after clearing it the timer looks once more and signals a
    /// refresh, which
    /// starts a new timer.</remarks>
    private async Task _TickAsync()
    {
        try
        {
            using PeriodicTimer timer = new(_ProgressPeriod);
            while (await timer.WaitForNextTickAsync(_StopToken).ConfigureAwait(false))
            {
                _Refresh?.Signal();
                if (Volatile.Read(ref _Active) == 0)
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The page went away.
        }
        finally
        {
            Volatile.Write(ref _Ticking, 0);
            if (Volatile.Read(ref _Active) == 1 && !_StopToken.IsCancellationRequested)
            {
                _Refresh?.Signal();
            }
        }
    }

    #endregion

    #region Selection and details

    /// <summary>Every field of a job for its details: name, description, owner, state, end reason, created, started,
    /// ended, count,
    /// rate, the status text, and the failure reason (both preformatted, so a long text keeps its lines and wraps; a
    /// text cut to
    /// <c>jobs.textLength</c> has its mark as its first line).</summary>
    /// <param name="job">The job.</param>
    /// <param name="t">The texts of the window language.</param>
    /// <param name="zone">The display zone.</param>
    /// <param name="texts">The job's shown texts (<see cref="TextsOf"/>); null shows them whole.</param>
    /// <returns>The fields in their shown order; a value the job does not have yet (or never has) shows
    /// <see cref="DetailsField.Absent"/>. The names owner, count, and rate carry their tooltip
    /// (<see cref="BaseTexts.FieldTip"/>).</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static IReadOnlyList<DetailsField> DetailsOf(JobSnapshot job, BaseTexts t, TimeZoneInfo zone,
        JobTexts? texts = null)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(zone);
        JobTexts shown = texts ?? JobTexts.Whole(job);
        string endReason = job.EndReason == JobEndReason.None
            ? DetailsField.Absent
            : t.Word(job.EndReason.ToString().ToLowerInvariant());
        return
        [
            Field("name", t.Column("name"), DetailsField.Text(job.Request.UiName)),
            Field("description", t.Column("description"),
                _MarkedOf(shown.Description ?? job.Request.Description, shown.DescriptionMark),
                isLong: shown.DescriptionMark is not null),
            Field("owner", t.Column("owner"), DetailsField.Text(job.Request.Owner)),
            Field("state", t.Column("state"), _StateWordOf(t, job.State)),
            Field("endReason", t.Column("endReason"), endReason),
            Field("created", t.Column("created"), DisplayFormat.Time(job.Created, zone)),
            Field("started", t.Column("started"), _TimeOf(job.Started, zone)),
            Field("ended", t.Column("ended"), _TimeOf(job.Ended, zone)),
            Field("count", t.Column("count"), CountOf(job)),
            Field("rate", t.Column("rate"), DetailsField.Text(RateOf(job))),
            Field("status", t.Column("status"), _MarkedOf(shown.Status, shown.StatusMark), isLong: true),
            Field("failure", t.Column("failure"), _MarkedOf(shown.Reason, shown.ReasonMark), isLong: true),
        ];

        // Every field takes its name's tooltip from the texts by page and id; a name that explains itself gets none
        // (FieldTip null).
        DetailsField Field(string id, string label, string value, bool isLong = false) =>
            new(id, label, value, isLong, t.FieldTip(BasePages.JobsId, id));
    }

    /// <summary>The value of a long text field: the mark of a cut text as its first line, then the text.</summary>
    /// <param name="text">The shown text, or null.</param>
    /// <param name="mark">The mark of a cut text, or null for a whole one.</param>
    /// <returns><c>{mark}\n{text}</c>, the text, or <see cref="DetailsField.Absent"/> for none.</returns>
    /// <remarks>Why the mark first: it changes how to read what follows, as the parameters of a command show
    /// theirs.</remarks>
    private static string _MarkedOf(string? text, string? mark) => mark is null
        ? DetailsField.Text(text)
        : mark + "\n" + text;

    /// <summary>A time of the details in the display zone.</summary>
    /// <param name="time">The instant, or null when the job has none (yet).</param>
    /// <param name="zone">The display zone.</param>
    /// <returns>The time, or <see cref="DetailsField.Absent"/>.</returns>
    private static string _TimeOf(DateTimeOffset? time, TimeZoneInfo zone) => time is { } at
        ? DisplayFormat.Time(at, zone)
        : DetailsField.Absent;

    /// <summary>The count of a job's details: what it counted so far, with its total and unit when it reported
    /// them.</summary>
    /// <param name="job">The job.</param>
    /// <returns>For example <c>12</c>, <c>12 steps</c>, or <c>12 / 100 steps</c> (a sign, not a word, so the field
    /// needs no text per language).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="job"/> is null.</exception>
    internal static string CountOf(JobSnapshot job)
    {
        ArgumentNullException.ThrowIfNull(job);
        JobProgressSnapshot progress = job.Progress;
        string count = progress.Total > 0
            ? Invariant($"{DisplayFormat.Count(progress.Count)} / {DisplayFormat.Count(progress.Total)}")
            : DisplayFormat.Count(progress.Count);
        return job.Request.CountUnit is { } unit
            ? count + " " + unit
            : count;
    }

    /// <summary>The rate of a job's details: its units per second, with its unit.</summary>
    /// <param name="job">The job.</param>
    /// <returns>For example <c>10/s steps</c>; empty before the first count.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="job"/> is null.</exception>
    internal static string RateOf(JobSnapshot job)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (!(job.Progress.RatePerSecond > 0))
        {
            return string.Empty;
        }

        string rate = DisplayFormat.Count((long)job.Progress.RatePerSecond) + "/s";
        return job.Request.CountUnit is { } unit
            ? rate + " " + unit
            : rate;
    }

    /// <summary>The selection changed: the active row becomes the selected job; no active row marks a selected job gone
    /// that left the
    /// list.</summary>
    /// <param name="selection">The selection.</param>
    /// <returns>A task.</returns>
    private async Task _OnSelectionAsync(ListSelection selection)
    {
        if (selection.Active is not long row)
        {
            _SelectedGone = DetailsPageRules.GoneAfterDrop(_SelectedGone, _Selected, job => _Find(_Composition.Jobs
                .Read(), job));
            _Selected = null;
            return;
        }

        _SelectedGone = false;
        JobSnapshot[] one = new JobSnapshot[1];
        _Selected = await _Source.ReadAsync(row, one, CancellationToken.None).ConfigureAwait(true) == 1
            ? one[0]
            : null;
    }

    /// <summary>The row menu of a job (<see cref="RowMenuOf"/>), whose Details opens the job's details on this
    /// page.</summary>
    /// <param name="job">The job.</param>
    /// <returns>The entries.</returns>
    private IReadOnlyList<ContextMenuEntry> _RowMenu(JobSnapshot job) => RowMenuOf(job, () => _OpenDetailsOfAsync(job));

    /// <summary>The row menu (after the list's own Copy), the only place of a job's actions, which every way of opening
    /// it shows the
    /// same: Cancel and Remove, each with the tooltip that states its consequence or, while it cannot act, its reason,
    /// then Details
    /// (last on every base list page).</summary>
    /// <param name="job">The job.</param>
    /// <param name="details">Opens the job's details.</param>
    /// <returns>
    /// Three entries: Cancel (disabled with <c>The job has ended</c> once the job ended), Remove (disabled with <c>The
    /// job is
    /// still running</c> while it is pending or running; the jobs library removes only ended jobs), and
    /// Details.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>Cancel and Remove run <c>jobs.cancel</c> and <c>jobs.remove</c> with origin ui; a disabled entry shows
    /// its reason in
    /// place of its tooltip and runs nothing. The state is read when the menu opens, from the job the list read for the
    /// row.</remarks>
    internal static IReadOnlyList<ContextMenuEntry> RowMenuOf(JobSnapshot job, Func<ValueTask> details)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(details);
        bool active = IsActive(job);
        string parameters = JsonSerializer.Serialize(new { id = job.Id.Value });
        ContextMenuEntry cancel = new(LocalText.Of<BaseTexts>(static t => t.Cancel), CommandName: JobCommands.Cancel
            .Name,
            ParametersJson: parameters, DisabledReason: active
                ? null
                : LocalText.Of<BaseTexts>(static t => t.JobEnded))
        {
            Tooltip = LocalText.Of<BaseTexts>(static t => t.JobCancelTip),
        };
        ContextMenuEntry remove = new(LocalText.Of<BaseTexts>(static t => t.Remove), CommandName: JobCommands.Remove
            .Name,
            ParametersJson: parameters, DisabledReason: active
                ? LocalText.Of<BaseTexts>(static t => t.JobStillRunning)
                : null)
        {
            Tooltip = LocalText.Of<BaseTexts>(static t => t.JobRemoveTip),
        };
        return [cancel, remove, DetailsPageRules.DetailsMenuEntry(details)];
    }

    /// <summary>Selects a job and opens its details (Details in the row menu): the list marks the job's row as a click
    /// does, the
    /// selection renders, then the open runs for it.</summary>
    /// <param name="job">The job.</param>
    /// <returns>A task.</returns>
    /// <remarks>A job the list no longer shows (removed between the render and the press) keeps the list's selection as
    /// it was; the
    /// panel still opens for the pressed job, as the press asked.</remarks>
    private async ValueTask _OpenDetailsOfAsync(JobSnapshot job)
    {
        if (_List is { } list)
        {
            _ = await list.SelectAsync(job).ConfigureAwait(true);
        }

        _Selected = job;
        _SelectedGone = false;
        StateHasChanged();
        if (_Details is { } details)
        {
            await details.OpenAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Enter on the list opens the details of the selected job.</summary>
    /// <param name="selection">The selection (the page holds its job already).</param>
    /// <returns>A task.</returns>
    private Task _OnEnterAsync(ListSelection selection) => _Details is { } details && selection.Active is not null
        ? details.OpenAsync()
        : Task.CompletedTask;

    /// <summary>The Details tool: opens the details of the selected job, or closes the open panel.</summary>
    /// <returns>A task.</returns>
    private Task _ToggleDetailsAsync() => _Details is { } details
        ? details.ToggleAsync()
        : Task.CompletedTask;

    /// <summary>The panel opened or closed: the Details tool shows the state (the callback renders the page).</summary>
    /// <param name="open">Whether the panel is open now.</param>
    private void _OnDetailsOpenChanged(bool open) => _DetailsOpen = open;

    /// <summary>The snapshot of a job in a list of snapshots, by id.</summary>
    /// <param name="jobs">The snapshots.</param>
    /// <param name="job">The job.</param>
    /// <returns>Its snapshot in <paramref name="jobs"/>, or null when it left them.</returns>
    /// <remarks>Searches the listed jobs, not the page's rows: a job the narrowing hides is still in the list, so it is
    /// not gone (the
    /// list drops its selection; the panel then shows no job rather than a gone sentence).</remarks>
    private static JobSnapshot? _Find(IReadOnlyList<JobSnapshot> jobs, JobSnapshot job)
    {
        foreach (JobSnapshot candidate in jobs)
        {
            if (candidate.Id == job.Id)
            {
                return candidate;
            }
        }

        return null;
    }

    #endregion
}

/// <summary>What the Jobs list is filtered by: a text matcher and, per chip group, the pressed values (states; one
/// instance). Each
/// part passes every job while it is empty.</summary>
/// <remarks>Immutable; thread-safe (a <see cref="TextMatcher"/> is). The matcher sees the shown texts of a job (name,
/// kind, the shown
/// part of the status text and failure reason): the same texts and the same matcher as the <c>text</c> and <c>match</c>
/// of
/// <c>jobs.list</c>, so the page and the agent read of the same filter agree.</remarks>
/// <seealso cref="JobsPage"/>
/// <seealso cref="TextMatcher"/>
internal sealed class JobNarrowing
{
    #region Parts

    /// <summary>Whether each state is pressed, by the state's value.</summary>
    private readonly bool[] _States = new bool[5];

    /// <summary>Whether any state is pressed; none pressed passes every state.</summary>
    private readonly bool _AnyState;

    /// <summary>The live <c>jobs.textLength</c>, or null to match whole texts.</summary>
    private readonly Limit? _TextLength;

    /// <summary>Creates a filter.</summary>
    /// <param name="matcher">The text matcher of the bar (<see cref="NarrowState.Matcher"/>), or null when the text
    /// hides nothing.</param>
    /// <param name="states">The pressed states; empty for any.</param>
    /// <param name="instance">The pressed instance text, or null for any.</param>
    /// <param name="textLength">The live <c>jobs.textLength</c>: the matcher sees only the part of a status text or
    /// failure reason the
    /// page shows; null shows them whole.</param>
    /// <exception cref="ArgumentNullException"><paramref name="states"/> is null.</exception>
    /// <remarks>An undeclared state value is ignored.</remarks>
    internal JobNarrowing(TextMatcher? matcher, IReadOnlyCollection<JobState> states, string? instance,
        Limit? textLength = null)
    {
        ArgumentNullException.ThrowIfNull(states);
        foreach (JobState state in states)
        {
            if ((uint)state < (uint)_States.Length)
            {
                _States[(int)state] = true;
                _AnyState = true;
            }
        }

        Matcher = matcher;
        Instance = instance;
        _TextLength = textLength;
        IsEmpty = matcher is null && !_AnyState && instance is null;
    }

    /// <summary>Nothing filtered: every job passes.</summary>
    internal static JobNarrowing None { get; } = new(null, [], null);

    /// <summary>The text matcher; null when the text hides nothing.</summary>
    internal TextMatcher? Matcher { get; }

    /// <summary>The pressed instance text, or null for any.</summary>
    internal string? Instance { get; }

    /// <summary>Whether the narrowing passes every job: no text, no state, no instance.</summary>
    internal bool IsEmpty { get; }

    #endregion

    #region Parts per job

    /// <summary>Whether a job passes every part.</summary>
    /// <param name="job">The job.</param>
    /// <returns><see langword="true"/> when its state, instance, and shown texts pass.</returns>
    internal bool Passes(JobSnapshot job) => StatePasses(job.State) && InstancePasses(job.Request.Instance)
        && TextPasses(job);

    /// <summary>Whether one of a job's shown texts matches <see cref="Matcher"/>: its name, its kind, or the shown part
    /// of its status
    /// text or its failure reason (the first <c>jobs.textLength</c> characters).</summary>
    /// <param name="job">The job.</param>
    /// <returns><see langword="true"/> without a matcher or when one of them matches.</returns>
    /// <remarks>Perf: the limit is read once per job. A status text or failure reason within the limit is matched as it
    /// is (no copy);
    /// only a longer one is copied to its shown part, as the agent read does, because the matcher takes a string
    /// (rejected: matching
    /// the whole text, which would show a job for text the page does not show).
    /// Sync: <c>JobCommandHandlers._Passes</c> of
    /// NetworkInspector.BaseApp.Core (the agent read matches the same shown texts with the same matcher).</remarks>
    internal bool TextPasses(JobSnapshot job)
    {
        if (Matcher is not { } matcher)
        {
            return true;
        }

        long limit = _TextLength?.Ceiling ?? long.MaxValue;
        return matcher.Matches(job.Request.UiName) || matcher.Matches(job.Request.Kind) || matcher.Matches(_Shown(job
            .Progress.Status, limit))
            || matcher.Matches(_Shown(job.FailureReason, limit));
    }

    /// <summary>The shown part of a job text.</summary>
    /// <param name="text">The job text, or null for one the job lacks.</param>
    /// <param name="limit">The most Unicode scalar values shown (<see cref="Limit.Ceiling"/> of
    /// <c>jobs.textLength</c>).</param>
    /// <returns>Null for null; else the bounded text from <see cref="JobText.BoundText"/>.</returns>
    private static string? _Shown(string? text, long limit) => text is null
        ? null
        : JobText.BoundText(text, JobsPage.ToLimitValue(limit)).Text;

    /// <summary>Whether the state part passes a state: no state pressed, or this one is.</summary>
    /// <param name="state">The job's state.</param>
    /// <returns><see langword="true"/> when it passes; an undeclared state fails a pressed state.</returns>
    internal bool StatePasses(JobState state) => !_AnyState || ((uint)state < (uint)_States.Length && _States[
        (int)state]);

    /// <summary>Whether the instance part passes an instance: none pressed, or the same text (ordinal).</summary>
    /// <param name="instance">The job's instance text, or null for none.</param>
    /// <returns><see langword="true"/> when it passes; a job without an instance fails a pressed instance.</returns>
    internal bool InstancePasses(string? instance) => Instance is null || string.Equals(Instance, instance,
        StringComparison.Ordinal);

    #endregion
}

/// <summary>The texts of a job as the Jobs page shows them: its status text and failure reason, each cut to
/// <c>jobs.textLength</c>
/// with the mark of a cut one in the window language.</summary>
/// <param name="Status">The shown status text, or null for none.</param>
/// <param name="StatusMark">The mark of a cut status text
/// (<c>shortened · 2 000 of 1 000 000 characters kept · jobs.textLength</c>), or
/// null for a whole one.</param>
/// <param name="Reason">The shown failure reason, or null for none.</param>
/// <param name="ReasonMark">The mark of a cut failure reason, or null for a whole one.</param>
/// <param name="Description">The shown description text, or null for none.</param>
/// <param name="DescriptionMark">The mark of a cut description, or null for a whole one.</param>
/// <seealso cref="JobsPage.TextsOf"/>
internal readonly record struct JobTexts(
    string? Status,
    string? StatusMark,
    string? Reason,
    string? ReasonMark,
    string? Description = null,
    string? DescriptionMark = null)
{
    /// <summary>The texts of a job whole, without a cut.</summary>
    /// <param name="job">The job.</param>
    /// <returns>Its status text, failure reason, and description as they are, no marks.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="job"/> is null.</exception>
    internal static JobTexts Whole(JobSnapshot job)
    {
        ArgumentNullException.ThrowIfNull(job);
        return new JobTexts(job.Progress.Status, null, job.FailureReason, null, job.Request.Description, null);
    }
}

/// <summary>The shown texts of the listed jobs (<see cref="JobTexts"/>), one entry per job id, kept while the job is
/// listed.</summary>
/// <remarks>Perf: an entry holds the references of the texts it was cut from, the limit, and the text set; a render of
/// an unchanged job
/// compares four references and returns the stored texts, so a job that reports the same status ten times a second
/// costs no cut and
/// no allocation. A changed status (another reference), limit, or language cuts once. <see cref="Keep"/> drops the
/// entries of jobs
/// that left the list, so the cache never holds more than the listed jobs. Not thread-safe: the Jobs page uses it on
/// the window's
/// dispatcher only.</remarks>
/// <seealso cref="JobsPage.TextsOf"/>
internal sealed class JobTextCache
{
    /// <summary>The entries by job id.</summary>
    private readonly Dictionary<long, Entry> _Entries = [];

    /// <summary>The number of the last <see cref="Keep"/>; an entry of an older round belongs to a job that left the
    /// list.</summary>
    private long _Round;

    /// <summary>How many jobs have an entry.</summary>
    internal int Count => _Entries.Count;

    /// <summary>The shown texts of a job: the stored ones while its texts, the limit, and the language are the same,
    /// else cut again.</summary>
    /// <param name="job">The job.</param>
    /// <param name="limit">The <see cref="Limit.Ceiling"/> of <c>jobs.textLength</c>, at least 1.</param>
    /// <param name="t">The texts of the window language (the marks).</param>
    /// <returns>The texts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="job"/> or <paramref name="t"/> is null.</exception>
    internal JobTexts Get(JobSnapshot job, long limit, BaseTexts t)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(t);
        string? status = job.Progress.Status;
        string? reason = job.FailureReason;
        if (_Entries.TryGetValue(job.Id.Value, out Entry? entry) && ReferenceEquals(entry.Status, status)
            && ReferenceEquals(entry.Reason, reason) && entry.Limit == limit && ReferenceEquals(entry.Texts, t))
        {
            entry.Round = _Round;
            return entry.Value;
        }

        // A new job, or one whose text, limit, or language changed: cut once and keep the result with what it was cut
        // from.
        if (entry is null)
        {
            entry = new();
            _Entries[job.Id.Value] = entry;
        }

        entry.Status = status;
        entry.Reason = reason;
        entry.Limit = limit;
        entry.Texts = t;
        entry.Value = JobsPage.TextsOf(job, limit, t);
        entry.Round = _Round;
        return entry.Value;
    }

    /// <summary>Keeps the entries of the listed jobs and drops the others.</summary>
    /// <param name="jobs">Every listed job of the refresh.</param>
    /// <exception cref="ArgumentNullException"><paramref name="jobs"/> is null.</exception>
    /// <remarks>Cost: one lookup per listed job and one pass over the entries; no allocation (a removal while the
    /// dictionary is walked
    /// is allowed).</remarks>
    internal void Keep(IReadOnlyList<JobSnapshot> jobs)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        _Round++;
        for (int index = 0; index < jobs.Count; index++)
        {
            if (_Entries.TryGetValue(jobs[index].Id.Value, out Entry? entry))
            {
                entry.Round = _Round;
            }
        }

        foreach (KeyValuePair<long, Entry> pair in _Entries)
        {
            if (pair.Value.Round != _Round)
            {
                _ = _Entries.Remove(pair.Key);
            }
        }
    }

    /// <summary>One job's shown texts and what they were cut from.</summary>
    private sealed class Entry
    {
        /// <summary>The status text the texts were cut from.</summary>
        public string? Status;

        /// <summary>The failure reason the texts were cut from.</summary>
        public string? Reason;

        /// <summary>The limit they were cut to.</summary>
        public long Limit;

        /// <summary>The text set of the marks.</summary>
        public BaseTexts? Texts;

        /// <summary>The shown texts.</summary>
        public JobTexts Value;

        /// <summary>The round of the last <see cref="Get"/> or <see cref="Keep"/> that saw the job.</summary>
        public long Round;
    }
}

/// <summary>The counts of one snapshot of the Jobs list under a narrowing: the chips' counts, the ended jobs, and
/// whether a job is
/// pending or running.</summary>
/// <param name="States">Per state (by its value) the jobs that pass the text and the instance part.</param>
/// <param name="Instances">Per instance text of the list the jobs that pass the text and the state part; every instance
/// of the list is
/// a key.</param>
/// <param name="Ended">The ended jobs of the list, before the narrowing.</param>
/// <param name="AnyActive">Whether a job of the list is pending or running, before the narrowing.</param>
/// <remarks>Immutable after construction (the page builds a new one per count); the page compares instances by
/// reference to know when
/// its chips must be built again.</remarks>
/// <seealso cref="JobsPage.CountsOf"/>
internal sealed record JobCounts(long[] States, IReadOnlyDictionary<string, long> Instances, long Ended, bool AnyActive)
{
    /// <summary>The counts of an empty list.</summary>
    internal static JobCounts Empty { get; } = new(new long[5], FrozenDictionary<string, long>.Empty, 0, false);

    /// <summary>The count of a state chip.</summary>
    /// <param name="state">The state.</param>
    /// <returns>The count; 0 for an undeclared state value.</returns>
    internal long StateCount(JobState state) => (uint)state < (uint)States.Length
        ? States[(int)state]
        : 0;
}
