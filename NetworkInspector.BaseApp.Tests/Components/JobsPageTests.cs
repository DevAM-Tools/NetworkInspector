// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The Jobs page's code: what an entry shows (<see cref="JobsPage.EntryOf"/> and its parts), the row menu with
/// its states and tooltips, the order, the
/// copy line, the details' count and rate, and the texts of Clear ended.</summary>
/// <remarks>Host effect: Contained (in-process values, no browser).</remarks>
public sealed class JobsPageEntryTests
{
    #region Helpers

    /// <summary>The English texts.</summary>
    private static readonly BaseTexts _En = new();

    /// <summary>A fixed instant.</summary>
    private static readonly DateTimeOffset _At = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);

    /// <summary>A job snapshot.</summary>
    /// <param name="id">The id.</param>
    /// <param name="state">The state.</param>
    /// <param name="progress">The progress, or null for none reported.</param>
    /// <param name="instance">The instance text, or null.</param>
    /// <param name="failure">The failure reason, or null.</param>
    /// <param name="created">The creation instant, or null for <see cref="_At"/>.</param>
    /// <param name="ended">The end instant of an ended job, or null for <see cref="_At"/> plus one minute.</param>
    /// <returns>The snapshot; started at <see cref="_At"/> unless pending.</returns>
    internal static JobSnapshot Job(long id, JobState state, JobProgressSnapshot? progress = null, string? instance =
        null,
        string? failure = null, DateTimeOffset? created = null, DateTimeOffset? ended = null)
    {
        bool active = state is JobState.Pending or JobState.Running;
        DateTimeOffset? started = state == JobState.Pending
            ? null
            : _At;
        DateTimeOffset? end = active
            ? null
            : ended ?? _At.AddMinutes(1);
        return new JobSnapshot(new JobId(id), new JobRequest("Count to 3", "Counts.", "sample.count", "Sample", "steps") { Instance = instance },
            state, JobEndReason.None, created ?? _At, started, end, failure, progress ?? new JobProgressSnapshot(null,
                null, 0, -1, 0));
    }

    #endregion

    #region Row menu

    /// <summary>The tooltip of Cancel in a job's menu, in English. Sync: <c>BaseTexts.JobCancelTip</c>.</summary>
    private const string _CancelTip = "Cancel this job; its partial result is dropped";

    /// <summary>The tooltip of Remove in a job's menu, in English. Sync: <c>BaseTexts.JobRemoveTip</c>.</summary>
    private const string _RemoveTip = "Remove this job from the list";

    /// <summary>
    /// The tooltip of Details in an entry's menu, in English. Sync: <c>BaseTexts.ShowEntryDetails</c>.
    /// </summary>
    private const string _DetailsTip = "Show the details of this entry";

    /// <summary>A registry with the English base texts, to resolve the menu's labels and reasons.</summary>
    /// <returns>The registry.</returns>
    private static TextRegistry _Texts()
    {
        TextRegistry texts = new();
        texts.Add<BaseTexts>(new(), "base");
        return texts;
    }

    /// <summary>One menu entry as <c>label|command|parameters|reason|tooltip</c> in English (an empty reason for an
    /// enabled entry).</summary>
    /// <param name="texts">The registry.</param>
    /// <param name="entry">The entry.</param>
    /// <returns>The line.</returns>
    private static string _Line(TextRegistry texts, ContextMenuEntry entry) =>
        string.Join('|', entry.Label.Resolve(texts, "en"), entry.CommandName, entry.ParametersJson, entry.DisabledReason
            ?.Resolve(texts, "en"),
            entry.Tooltip?.Resolve(texts, "en"));

    [Test]
    [Arguments(JobState.Pending)]
    [Arguments(JobState.Running)]
    public async Task AnActiveJobsMenuOffersCancelAndAMutedRemoveWithItsReason(JobState state)
    {
        TextRegistry texts = _Texts();

        IReadOnlyList<ContextMenuEntry> menu = JobsPage.RowMenuOf(Job(7, state), static () => ValueTask.CompletedTask);

        await Assert.That(menu.Select(entry => _Line(texts, entry))).IsEquivalentTo(
            ["Cancel|jobs.cancel|{\"id\":7}||" + _CancelTip, "Remove|jobs.remove|{\"id\":7}|The job is still running|" + _RemoveTip,
                "Details||||" + _DetailsTip], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments(JobState.Completed)]
    [Arguments(JobState.Cancelled)]
    [Arguments(JobState.Failed)]
    public async Task AnEndedJobsMenuOffersRemoveAndAMutedCancelWithItsReason(JobState state)
    {
        TextRegistry texts = _Texts();

        IReadOnlyList<ContextMenuEntry> menu = JobsPage.RowMenuOf(Job(8, state), static () => ValueTask.CompletedTask);

        await Assert.That(menu.Select(entry => _Line(texts, entry))).IsEquivalentTo(
            ["Cancel|jobs.cancel|{\"id\":8}|The job has ended|" + _CancelTip, "Remove|jobs.remove|{\"id\":8}||" + _RemoveTip,
                "Details||||" + _DetailsTip], CollectionOrdering.Matching);
    }

    [Test]
    public async Task TheMenusDetailsRunsTheGivenOpen()
    {
        int opened = 0;
        Func<ValueTask> details = () =>
        {
            opened++;
            return ValueTask.CompletedTask;
        };

        IReadOnlyList<ContextMenuEntry> menu = JobsPage.RowMenuOf(Job(1, JobState.Running), details);
        await menu[2].Local!(); // Non-null: Details is a local entry.

        await Assert.That(opened).IsEqualTo(1);
        await Assert.That(menu[0].Local is null).IsTrue().Because("Cancel runs its command");
        await Assert.That(menu[1].Local is null).IsTrue().Because("Remove runs its command");
    }

    [Test]
    public async Task RowMenuRefusesNull()
    {
        JobSnapshot job = Job(1, JobState.Running);

        await Assert.That(() => JobsPage.RowMenuOf(null!, static () => ValueTask.CompletedTask))
            .Throws<ArgumentNullException>();
        await Assert.That(() => JobsPage.RowMenuOf(job, null!)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Entry parts

    [Test]
    public async Task RunningEntryShowsToneWordTitleStatusBadgeDurationAndBar()
    {
        JobSnapshot job = Job(1, JobState.Running, new JobProgressSnapshot("Counting 1 of 3", null, 1, 3, 1), "counter:1");

        EntryView view = JobsPage.EntryOf(job, _En, _At.AddSeconds(5), []);

        await Assert.That(view.Tone).IsEqualTo(EntryTone.Running);
        await Assert.That(view.StateWord).IsEqualTo("running");
        await Assert.That(view.Title).IsEqualTo("sample.count · Count to 3");
        await Assert.That(view.Detail).IsEqualTo("Counting 1 of 3");
        await Assert.That(view.Instance).IsEqualTo(new TargetInstanceId("counter", "1"));
        await Assert.That(view.Facts).IsEquivalentTo([DisplayFormat.Duration(TimeSpan.FromSeconds(5))],
            CollectionOrdering.Matching);
        await Assert.That(view.Progress).IsEqualTo(new EntryProgress(0.33, "33 %"));
        await Assert.That(view.Mark).IsNull();
    }

    [Test]
    public async Task FailedEntryShowsTheFailureReasonNotTheStatus()
    {
        JobSnapshot job = Job(1, JobState.Failed, new JobProgressSnapshot("Copying", null, 0, -1, 0), failure: "IOException: disk full");

        EntryView view = JobsPage.EntryOf(job, _En, _At, []);

        await Assert.That(view.Tone).IsEqualTo(EntryTone.Failed);
        await Assert.That(view.StateWord).IsEqualTo("failed");
        await Assert.That(view.Detail).IsEqualTo("IOException: disk full");
        await Assert.That(view.Facts).IsEquivalentTo([DisplayFormat.Duration(TimeSpan.FromMinutes(1))],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task PendingEntryHasNoFactNoProgressAndNoDetail()
    {
        EntryView view = JobsPage.EntryOf(Job(1, JobState.Pending), _En, _At, []);

        await Assert.That(view.Tone).IsEqualTo(EntryTone.Idle);
        await Assert.That(view.Facts).IsEmpty();
        await Assert.That(view.Progress).IsNull();
        await Assert.That(view.Detail).IsNull();
    }

    [Test]
    public async Task AnInstanceTextThatIsNoInstanceShowsNoBadge()
    {
        EntryView view = JobsPage.EntryOf(Job(1, JobState.Running, instance: "not an instance"), _En, _At, []);

        await Assert.That(view.Instance).IsNull();
    }

    [Test]
    public async Task EntryKeepsTheGivenTools()
    {
        Tool tool = new("job-cancel", "Cancel", Icons.Stop, "Cancel this job", static () => Task.CompletedTask);

        EntryView view = JobsPage.EntryOf(Job(1, JobState.Running), _En, _At, [tool]);

        await Assert.That(view.Tools).IsEquivalentTo([tool], CollectionOrdering.Matching);
    }

    [Test]
    public async Task EntryOfRefusesNullArguments()
    {
        JobSnapshot job = Job(1, JobState.Running);

        await Assert.That(() => JobsPage.EntryOf(null!, _En, _At, [])).Throws<ArgumentNullException>();
        await Assert.That(() => JobsPage.EntryOf(job, null!, _At, [])).Throws<ArgumentNullException>();
        await Assert.That(() => JobsPage.EntryOf(job, _En, _At, null!)).Throws<ArgumentNullException>();
        await Assert.That(() => JobsPage.TitleOf(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    [Arguments(JobState.Pending, EntryTone.Idle, "pending")]
    [Arguments(JobState.Running, EntryTone.Running, "running")]
    [Arguments(JobState.Completed, EntryTone.Done, "completed")]
    [Arguments(JobState.Cancelled, EntryTone.Idle, "cancelled")]
    [Arguments(JobState.Failed, EntryTone.Failed, "failed")]
    [Arguments((JobState)99, EntryTone.Idle, "pending")]
    public async Task ToneAndValueFollowTheState(JobState state, EntryTone tone, string value)
    {
        await Assert.That(JobsPage.ToneOf(state)).IsEqualTo(tone);
        await Assert.That(JobsPage.StateValueOf(state)).IsEqualTo(value);
    }

    [Test]
    public async Task GermanStateWordsComeFromTheBaseWords()
    {
        EntryView view = JobsPage.EntryOf(Job(1, JobState.Running), new BaseTextsGerman(), _At, []);

        await Assert.That(view.StateWord).IsEqualTo("läuft");
    }

    #endregion

    #region Progress

    [Test]
    [Arguments(0.0, 0)]
    [Arguments(0.004, 0)]
    [Arguments(0.42, 42)]
    [Arguments(0.996, 100)]
    [Arguments(1.0, 100)]
    public async Task AFractionShowsABarWithItsPercent(double fraction, int percent)
    {
        JobSnapshot job = Job(1, JobState.Running, new JobProgressSnapshot(null, fraction, 0, -1, 0));

        EntryProgress? progress = JobsPage.ProgressOf(job, _En);

        await Assert.That(progress).IsEqualTo(new EntryProgress(percent / 100.0, Invariant($"{percent} %")));
    }

    [Test]
    public async Task TheFractionWinsOverTheCount()
    {
        JobSnapshot job = Job(1, JobState.Running, new JobProgressSnapshot(null, 0.5, 1, 10, 0));

        await Assert.That(JobsPage.PercentOf(job)).IsEqualTo(50);
    }

    [Test]
    public async Task ACountPastItsTotalShowsAFullBar()
    {
        JobSnapshot job = Job(1, JobState.Running, new JobProgressSnapshot(null, null, 12, 10, 0));

        await Assert.That(JobsPage.PercentOf(job)).IsEqualTo(100);
    }

    [Test]
    public async Task ARunningJobWithoutATotalShowsThePulseWithNoTotalAndItsTip()
    {
        JobSnapshot job = Job(1, JobState.Running, new JobProgressSnapshot(null, null, 5, -1, 0));

        EntryProgress? progress = JobsPage.ProgressOf(job, _En);

        await Assert.That(progress).IsEqualTo(new EntryProgress(null, "no total", "The job does not know how much is left"));
    }

    [Test]
    public async Task AFractionThatIsNoNumberCountsAsUnknown()
    {
        JobSnapshot job = Job(1, JobState.Running, new JobProgressSnapshot(null, double.NaN, 0, -1, 0));

        await Assert.That(JobsPage.PercentOf(job)).IsNull();
        await Assert.That(JobsPage.ProgressOf(job, _En)?.Fraction).IsNull();
    }

    [Test]
    [Arguments(JobState.Pending)]
    [Arguments(JobState.Completed)]
    [Arguments(JobState.Cancelled)]
    public async Task ANotRunningJobWithoutATotalShowsNoProgress(JobState state)
    {
        await Assert.That(JobsPage.ProgressOf(Job(1, state), _En)).IsNull();
    }

    [Test]
    public async Task AnEndedJobKeepsTheBarWhereItStopped()
    {
        JobSnapshot job = Job(1, JobState.Cancelled, new JobProgressSnapshot(null, null, 4, 10, 0));

        await Assert.That(JobsPage.ProgressOf(job, _En)).IsEqualTo(new EntryProgress(0.4, "40 %"));
    }

    [Test]
    public async Task ProgressOfRefusesNullArguments()
    {
        await Assert.That(() => JobsPage.ProgressOf(null!, _En)).Throws<ArgumentNullException>();
        await Assert.That(() => JobsPage.ProgressOf(Job(1, JobState.Running), null!)).Throws<ArgumentNullException>();
        await Assert.That(() => JobsPage.PercentOf(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task DurationCountsToNowWhileRunningToTheEndOnceEndedAndIsAbsentBeforeTheStart()
    {
        string? running = JobsPage.DurationOf(Job(1, JobState.Running), _At.AddSeconds(7));
        string? ended = JobsPage.DurationOf(Job(1, JobState.Completed, ended: _At.AddSeconds(3)), _At.AddHours(1));
        string? pending = JobsPage.DurationOf(Job(1, JobState.Pending), _At.AddHours(1));

        await Assert.That(running).IsEqualTo(DisplayFormat.Duration(TimeSpan.FromSeconds(7)));
        await Assert.That(ended).IsEqualTo(DisplayFormat.Duration(TimeSpan.FromSeconds(3)));
        await Assert.That(pending).IsNull();
    }

    #endregion

    #region Order

    [Test]
    public async Task ActiveJobsComeFirstByCreationThenEndedJobsNewestFirst()
    {
        JobSnapshot olderRunning = Job(3, JobState.Running, created: _At.AddSeconds(1));
        JobSnapshot newerPending = Job(4, JobState.Pending, created: _At.AddSeconds(2));
        JobSnapshot endedFirst = Job(1, JobState.Failed, created: _At, ended: _At.AddSeconds(10));
        JobSnapshot endedLater = Job(2, JobState.Cancelled, created: _At, ended: _At.AddSeconds(20));
        JobSnapshot[] jobs = [endedFirst, newerPending, endedLater, olderRunning];

        Array.Sort(jobs, JobsPage.CompareOrder);

        await Assert.That(jobs.Select(static job => job.Id.Value)).IsEquivalentTo([3L, 4L, 2L, 1L], CollectionOrdering
            .Matching);
    }

    [Test]
    public async Task TiesBreakByTheIdOlderFirstWhenActiveNewerFirstWhenEnded()
    {
        JobSnapshot[] active = [Job(6, JobState.Running), Job(5, JobState.Running)];
        JobSnapshot[] ended = [Job(7, JobState.Completed), Job(8, JobState.Completed)];

        Array.Sort(active, JobsPage.CompareOrder);
        Array.Sort(ended, JobsPage.CompareOrder);

        await Assert.That(active.Select(static job => job.Id.Value)).IsEquivalentTo([5L, 6L], CollectionOrdering
            .Matching);
        await Assert.That(ended.Select(static job => job.Id.Value)).IsEquivalentTo([8L, 7L], CollectionOrdering
            .Matching);
        await Assert.That(JobsPage.CompareOrder(active[0], active[0])).IsEqualTo(0);
    }

    [Test]
    public async Task CompareOrderRefusesNull()
    {
        JobSnapshot job = Job(1, JobState.Running);

        await Assert.That(() => JobsPage.CompareOrder(null!, job)).Throws<ArgumentNullException>();
        await Assert.That(() => JobsPage.CompareOrder(job, null!)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Copy line, details count and rate, texts

    [Test]
    public async Task CopyLineHoldsTitleStateProgressAndDetail()
    {
        JobSnapshot running = Job(1, JobState.Running, new JobProgressSnapshot("Counting 1 of 2", null, 1, 2, 0));
        JobSnapshot pending = Job(2, JobState.Pending);

        await Assert.That(JobsPage.CopyLineOf(running, _En)).IsEqualTo("sample.count · Count to 3\trunning\t50 %\tCounting 1 of 2");
        await Assert.That(JobsPage.CopyLineOf(pending, _En)).IsEqualTo("sample.count · Count to 3\tpending\t\t");
        await Assert.That(() => JobsPage.CopyLineOf(null!, _En)).Throws<ArgumentNullException>();
        await Assert.That(() => JobsPage.CopyLineOf(running, null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task CountShowsItsTotalAndUnitWhenReported()
    {
        JobSnapshot withTotal = Job(1, JobState.Running, new JobProgressSnapshot(null, null, 3, 10, 0));
        JobSnapshot without = Job(1, JobState.Running, new JobProgressSnapshot(null, null, 1_234, -1, 0)) with
        {
            Request = new JobRequest("Scan", "", "test.scan", "Test"),
        };

        await Assert.That(JobsPage.CountOf(withTotal)).IsEqualTo("3 / 10 steps");
        await Assert.That(JobsPage.CountOf(without)).IsEqualTo(DisplayFormat.Count(1_234));
        await Assert.That(() => JobsPage.CountOf(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task RateIsEmptyBeforeTheFirstCountAndNamesItsUnit()
    {
        JobSnapshot idle = Job(1, JobState.Running);
        JobSnapshot counting = Job(1, JobState.Running, new JobProgressSnapshot(null, null, 30, -1, 10.7));
        JobSnapshot noUnit = counting with { Request = new JobRequest("Scan", "", "test.scan", "Test") };

        await Assert.That(JobsPage.RateOf(idle)).IsEmpty();
        await Assert.That(JobsPage.RateOf(counting)).IsEqualTo("10/s steps");
        await Assert.That(JobsPage.RateOf(noUnit)).IsEqualTo("10/s");
        await Assert.That(() => JobsPage.RateOf(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task ClearEndedTooltipsSaySingularAndPluralInBothLanguages()
    {
        BaseTextsGerman de = new();

        await Assert.That(_En.ClearEndedIdle(1)).IsEqualTo("Remove 1 ended job (asks once more)");
        await Assert.That(_En.ClearEndedIdle(2)).IsEqualTo("Remove 2 ended jobs (asks once more)");
        await Assert.That(_En.ClearEndedArmed(1)).IsEqualTo("Click again to remove 1 ended job; running jobs stay");
        await Assert.That(_En.ClearEndedArmed(1_500)).IsEqualTo(Invariant($"Click again to remove {DisplayFormat.Count(1_500)} ended jobs; running jobs stay"));
        await Assert.That(de.ClearEndedIdle(1)).IsEqualTo("1 beendeten Auftrag entfernen (fragt noch einmal)");
        await Assert.That(de.ClearEndedArmed(2)).IsEqualTo("Erneut klicken, um 2 beendete Aufträge zu entfernen; laufende Aufträge bleiben");
        await Assert.That(_En.NoMatch(_En.JobsWord)).IsEqualTo("No jobs match; clear the filter to see all.");
    }

    #endregion
}

/// <summary>The narrowing of the Jobs page: the bar's state as a narrowing (<see cref="JobsPage.NarrowingOf"/>,
/// <see cref="JobNarrowing"/>),
/// the chip counts (<see cref="JobsPage.CountsOf"/>), and the chip groups (<see cref="JobsPage.FacetsOf"/>).</summary>
/// <remarks>Host effect: Contained (in-process values, no browser).</remarks>
public sealed class JobsPageNarrowTests
{
    #region Helpers

    /// <summary>The English texts.</summary>
    private static readonly BaseTexts _En = new();

    /// <summary>An instance label that names the text.</summary>
    private static readonly Func<string, string> _Label = static instance => "label of " + instance;

    /// <summary>A bar state of a text and pressed values.</summary>
    /// <param name="text">The text.</param>
    /// <param name="picked">Facet id and value pairs.</param>
    /// <returns>The state.</returns>
    private static NarrowState _State(string text, params (string Facet, string Value)[] picked)
    {
        Dictionary<string, IReadOnlySet<string>> map = new(StringComparer.Ordinal);
        foreach (IGrouping<string, (string Facet, string Value)> facet in picked.GroupBy(static pair => pair.Facet))
        {
            map[facet.Key] = facet.Select(static pair => pair.Value).ToHashSet(StringComparer.Ordinal);
        }

        return TestMatchers.State(text, map);
    }

    /// <summary>The chips of a facet as <c>value=label count</c>.</summary>
    /// <param name="facets">The facets.</param>
    /// <param name="id">The facet id.</param>
    /// <returns>The chips, or null when the facet is absent.</returns>
    private static string[]? _Chips(IReadOnlyList<NarrowFacet> facets, string id) =>
        facets.FirstOrDefault(facet => facet.Id == id) is { } found
            ? [.. found.Choices.Select(static choice => Invariant($"{choice.Value}={choice.Label} {choice.Count}"))]
            : null;

    /// <summary>A job with a name, a status, and a failure reason.</summary>
    /// <param name="id">The id.</param>
    /// <param name="state">The state.</param>
    /// <param name="instance">The instance text, or null.</param>
    /// <param name="name">The UI name.</param>
    /// <param name="status">The status text, or null.</param>
    /// <param name="failure">The failure reason, or null.</param>
    /// <returns>The snapshot.</returns>
    private static JobSnapshot _Job(long id, JobState state, string? instance = null, string name = "Count", string? status =
        null,
        string? failure = null) =>
        JobsPageEntryTests.Job(id, state, new JobProgressSnapshot(status, null, 0, -1, 0), instance, failure) with
        {
            Request = new JobRequest(name, "", "sample.count", "Sample") { Instance = instance },
        };

    #endregion

    #region The bar's state as a narrowing

    [Test]
    public async Task AnEmptyStateNarrowsNothingAndHasNoMatch()
    {
        JobNarrowing narrowing = JobsPage.NarrowingOf(NarrowState.Empty);

        await Assert.That(narrowing.IsEmpty).IsTrue();
        await Assert.That(JobsPage.MatchOf(narrowing)).IsNull();
        await Assert.That(() => JobsPage.NarrowingOf(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => JobsPage.MatchOf(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task PressedStatesInstanceAndTextNarrow()
    {
        JobNarrowing narrowing = JobsPage.NarrowingOf(_State("cOuNt", ("state", "running"), ("state", "failed"), ("instance", "counter:1")));

        await Assert.That(narrowing.IsEmpty).IsFalse();
        await Assert.That(JobsPage.MatchOf(narrowing)).IsNotNull();
        await Assert.That(narrowing.Matcher?.Text).IsEqualTo("cOuNt");
        await Assert.That(narrowing.Instance).IsEqualTo("counter:1");
        await Assert.That(narrowing.StatePasses(JobState.Running)).IsTrue();
        await Assert.That(narrowing.StatePasses(JobState.Failed)).IsTrue();
        await Assert.That(narrowing.StatePasses(JobState.Completed)).IsFalse();
        await Assert.That(narrowing.StatePasses((JobState)99)).IsFalse();
    }

    [Test]
    public async Task AStateValueThePageDoesNotOfferIsIgnored()
    {
        JobNarrowing narrowing = JobsPage.NarrowingOf(_State("", ("state", "nope"), ("other", "x")));

        await Assert.That(narrowing.IsEmpty).IsTrue();
    }

    [Test]
    public async Task TheTextMatchesNameKindStatusAndFailureIgnoringCaseAsPlainCharacters()
    {
        JobNarrowing disk = new(TestMatchers.Of("DISK"), [], null);
        JobNarrowing kind = new(TestMatchers.Of("sample."), [], null);
        JobNarrowing pattern = new(TestMatchers.Of(".*"), [], null);
        JobNarrowing markup = new(TestMatchers.Of("<b>"), [], null);

        await Assert.That(disk.TextPasses(_Job(1, JobState.Running, name: "Disk scan"))).IsTrue();
        await Assert.That(disk.TextPasses(_Job(1, JobState.Running, status: "reading disk 2"))).IsTrue();
        await Assert.That(disk.TextPasses(_Job(1, JobState.Failed, failure: "IOException: disk full"))).IsTrue();
        await Assert.That(disk.TextPasses(_Job(1, JobState.Running))).IsFalse();
        await Assert.That(kind.TextPasses(_Job(1, JobState.Running))).IsTrue();
        await Assert.That(pattern.TextPasses(_Job(1, JobState.Running, name: "anything"))).IsFalse();
        await Assert.That(markup.TextPasses(_Job(1, JobState.Running, name: "a <b> b"))).IsTrue();
        await Assert.That(JobNarrowing.None.TextPasses(_Job(1, JobState.Running))).IsTrue();
    }

    [Test]
    public async Task EachModeMatchesTheNameTheKindTheStatusOrTheFailure()
    {
        JobSnapshot scan = _Job(1, JobState.Running, name: "Disk scan", status: "reading disk 2");
        JobSnapshot failed = _Job(2, JobState.Failed, name: "Copy", failure: "IOException: disk full");

        await Assert.That(new JobNarrowing(TestMatchers.Of("disk", TextMatchMode.StartsWith), [], null).TextPasses(scan)).IsTrue();
        await Assert.That(new JobNarrowing(TestMatchers.Of("disk", TextMatchMode.StartsWith), [], null).TextPasses(failed)).IsFalse();
        await Assert.That(new JobNarrowing(TestMatchers.Of("FULL", TextMatchMode.EndsWith), [], null).TextPasses(failed)).IsTrue();
        await Assert.That(new JobNarrowing(TestMatchers.Of(".count", TextMatchMode.EndsWith), [], null).TextPasses(failed)).IsTrue();
        await Assert.That(new JobNarrowing(TestMatchers.Of("scan", TextMatchMode.EndsWith), [], null).TextPasses(failed)).IsFalse();
        await Assert.That(new JobNarrowing(TestMatchers.Of("^reading disk \\d$", TextMatchMode.Pattern), [], null).TextPasses(scan)).IsTrue();
        await Assert.That(new JobNarrowing(TestMatchers.Of("^reading disk \\d$", TextMatchMode.Pattern), [], null).TextPasses(failed)).IsFalse();
    }

    [Test]
    public async Task APatternSeesOnlyTheShownPartOfAStatusUnderTheLimit()
    {
        JobSnapshot status = JobsPageEntryTests.Job(1, JobState.Running, new JobProgressSnapshot(new string('a', 100) + "needle", null, 0, -1, 0));
        Limit bounded = Agents.TestLimits.Set(BaseAppLimits.JobsTextLength, "100").Limit;
        TextMatcher? tail = TestMatchers.Of("a{100}$", TextMatchMode.Pattern);

        await Assert.That(new JobNarrowing(tail, [], null, bounded).TextPasses(status)).IsTrue();
        await Assert.That(new JobNarrowing(tail, [], null).TextPasses(status)).IsFalse();
    }

    [Test]
    public async Task APressedInstancePassesOnlyItsOwnJobs()
    {
        JobNarrowing narrowing = new(null, [], "counter:1");

        await Assert.That(narrowing.InstancePasses("counter:1")).IsTrue();
        await Assert.That(narrowing.InstancePasses("counter:2")).IsFalse();
        await Assert.That(narrowing.InstancePasses(null)).IsFalse();
        await Assert.That(JobNarrowing.None.InstancePasses(null)).IsTrue();
    }

    [Test]
    public async Task PassesNeedsEveryPart()
    {
        // The text "copy" is in the name only (the kind of every job here is sample.count).
        JobNarrowing narrowing = new(TestMatchers.Of("copy"), [JobState.Running], "counter:1");

        await Assert.That(narrowing.Passes(_Job(1, JobState.Running, "counter:1", name: "Copy"))).IsTrue();
        await Assert.That(narrowing.Passes(_Job(1, JobState.Completed, "counter:1", name: "Copy"))).IsFalse();
        await Assert.That(narrowing.Passes(_Job(1, JobState.Running, "counter:2", name: "Copy"))).IsFalse();
        await Assert.That(narrowing.Passes(_Job(1, JobState.Running, "counter:1", name: "Scan"))).IsFalse();
    }

    [Test]
    public async Task TheNarrowingRefusesNullStatesAndIsEmptyWithoutAMatcher()
    {
        await Assert.That(() => new JobNarrowing(null, null!, null)).Throws<ArgumentNullException>();
        await Assert.That(new JobNarrowing(null, [], null).IsEmpty).IsTrue();
        await Assert.That(new JobNarrowing(TestMatchers.Of("a"), [], null).IsEmpty).IsFalse();
    }

    #endregion

    #region Counts

    [Test]
    public async Task NoJobsCountNothing()
    {
        JobCounts counts = JobsPage.CountsOf([], JobNarrowing.None);

        await Assert.That(counts.States).IsEquivalentTo(new long[5], CollectionOrdering.Matching);
        await Assert.That(counts.Instances).IsEmpty();
        await Assert.That(counts.Ended).IsEqualTo(0);
        await Assert.That(counts.AnyActive).IsFalse();
        await Assert.That(JobCounts.Empty.StateCount(JobState.Running)).IsEqualTo(0);
        await Assert.That(JobCounts.Empty.StateCount((JobState)99)).IsEqualTo(0);
    }

    [Test]
    public async Task OneRunningJobCountsItsStateItsInstanceAndIsActive()
    {
        JobCounts counts = JobsPage.CountsOf([_Job(1, JobState.Running, "counter:1")], JobNarrowing.None);

        await Assert.That(counts.StateCount(JobState.Running)).IsEqualTo(1);
        await Assert.That(counts.Instances["counter:1"]).IsEqualTo(1);
        await Assert.That(counts.Ended).IsEqualTo(0);
        await Assert.That(counts.AnyActive).IsTrue();
    }

    [Test]
    public async Task EachChipCountsTheJobsThatPassEveryOtherPart()
    {
        JobSnapshot[] jobs =
        [
            _Job(1, JobState.Running, "counter:1"),
            _Job(2, JobState.Running, "counter:2"),
            _Job(3, JobState.Completed, "counter:1"),
            _Job(4, JobState.Failed, null, name: "Scan"),
        ];
        JobNarrowing narrowing = new(TestMatchers.Of("count"), [JobState.Running], "counter:1");

        JobCounts counts = JobsPage.CountsOf(jobs, narrowing);

        // State chips pass the text and the instance: running 1 (job 1), completed 1 (job 3); Scan has no instance, so failed 0.
        await Assert.That(counts.StateCount(JobState.Running)).IsEqualTo(1);
        await Assert.That(counts.StateCount(JobState.Completed)).IsEqualTo(1);
        await Assert.That(counts.StateCount(JobState.Failed)).IsEqualTo(0);

        // Instance chips pass the text and the states: counter:1 has job 1, counter:2 has job 2; both keys exist.
        await Assert.That(counts.Instances.Count).IsEqualTo(2);
        await Assert.That(counts.Instances["counter:1"]).IsEqualTo(1);
        await Assert.That(counts.Instances["counter:2"]).IsEqualTo(1);

        // The ended count and the active flag ignore the narrowing.
        await Assert.That(counts.Ended).IsEqualTo(2);
        await Assert.That(counts.AnyActive).IsTrue();
    }

    [Test]
    public async Task AnInstanceWhoseJobsAllFailTheNarrowingStaysAtZero()
    {
        JobCounts counts = JobsPage.CountsOf([_Job(1, JobState.Completed, "counter:3")], new JobNarrowing(null, [JobState.Running], null));

        await Assert.That(counts.Instances["counter:3"]).IsEqualTo(0);
        await Assert.That(counts.AnyActive).IsFalse();
        await Assert.That(counts.Ended).IsEqualTo(1);
    }

    [Test]
    public async Task CountsOfRefusesNullArguments()
    {
        await Assert.That(() => JobsPage.CountsOf(null!, JobNarrowing.None)).Throws<ArgumentNullException>();
        await Assert.That(() => JobsPage.CountsOf([], null!)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Chip groups

    [Test]
    public async Task FiveStateChipsWithTheirWordsAndNoInstanceGroupWithoutInstances()
    {
        JobCounts counts = JobsPage.CountsOf([_Job(1, JobState.Running), _Job(2, JobState.Failed)], JobNarrowing.None);

        IReadOnlyList<NarrowFacet> facets = JobsPage.FacetsOf(counts, NarrowState.Empty, _En, _Label);

        await Assert.That(facets.Select(static facet => facet.Id)).IsEquivalentTo(["state"], CollectionOrdering.Matching);
        await Assert.That(facets[0].Label).IsEqualTo("State");
        await Assert.That(facets[0].Multiple).IsTrue();
        await Assert.That(_Chips(facets, "state")).IsEquivalentTo(["pending=pending 0", "running=running 1", "completed=completed 0",
            "cancelled=cancelled 0", "failed=failed 1"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task InstanceChipsAreSingleChoiceInOrdinalOrderWithTheirLabels()
    {
        JobCounts counts = JobsPage.CountsOf([_Job(1, JobState.Running, "counter:2"), _Job(2, JobState.Running, "counter:1"),
            _Job(3, JobState.Running, "counter:1")], JobNarrowing.None);

        IReadOnlyList<NarrowFacet> facets = JobsPage.FacetsOf(counts, NarrowState.Empty, _En, _Label);
        NarrowFacet instance = facets.Single(static facet => facet.Id == "instance");

        await Assert.That(instance.Multiple).IsFalse();
        await Assert.That(instance.Label).IsEqualTo("Instance");
        await Assert.That(_Chips(facets, "instance")).IsEquivalentTo(["counter:1=label of counter:1 2", "counter:2=label of counter:2 1"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task APressedInstanceTheListNoLongerHoldsStaysAtZero()
    {
        JobCounts counts = JobsPage.CountsOf([_Job(1, JobState.Running, "counter:2")], JobNarrowing.None);

        IReadOnlyList<NarrowFacet> facets = JobsPage.FacetsOf(counts, _State("", ("instance", "counter:9")), _En, _Label);

        await Assert.That(_Chips(facets, "instance")).IsEquivalentTo(["counter:2=label of counter:2 1", "counter:9=label of counter:9 0"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task ABlankInstanceLabelShowsTheDash()
    {
        JobCounts counts = JobsPage.CountsOf([_Job(1, JobState.Running, "counter:1")], JobNarrowing.None);

        IReadOnlyList<NarrowFacet> facets = JobsPage.FacetsOf(counts, NarrowState.Empty, _En, static _ => " ");

        await Assert.That(_Chips(facets, "instance")).IsEquivalentTo(["counter:1=— 1"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task GermanChipsUseTheGermanWords()
    {
        IReadOnlyList<NarrowFacet> facets = JobsPage.FacetsOf(JobCounts.Empty, NarrowState.Empty, new BaseTextsGerman(), _Label);

        await Assert.That(facets[0].Label).IsEqualTo("Zustand");
        await Assert.That(facets[0].Choices.Select(static choice => choice.Label))
            .IsEquivalentTo(["wartend", "läuft", "fertig", "abgebrochen", "fehlgeschlagen"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task FacetsOfRefusesNullArguments()
    {
        await Assert.That(() => JobsPage.FacetsOf(null!, NarrowState.Empty, _En, _Label)).Throws<ArgumentNullException>();
        await Assert.That(() => JobsPage.FacetsOf(JobCounts.Empty, null!, _En, _Label)).Throws<ArgumentNullException>();
        await Assert.That(() => JobsPage.FacetsOf(JobCounts.Empty, NarrowState.Empty, null!, _Label)).Throws<ArgumentNullException>();
        await Assert.That(() => JobsPage.FacetsOf(JobCounts.Empty, NarrowState.Empty, _En, null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task TextMatchesOnlyTheShownPartOfAStatusOrReasonUnderTheLimit()
    {
        JobSnapshot status = JobsPageEntryTests.Job(1, JobState.Running, new JobProgressSnapshot(new string('a', 100) + "needle", null, 0, -1, 0));
        JobSnapshot reason = JobsPageEntryTests.Job(2, JobState.Failed, failure: new string('a', 100) + "needle");
        Limit bounded = Agents.TestLimits.Set(BaseAppLimits.JobsTextLength, "100").Limit;
        Limit off = Agents.TestLimits.Set(BaseAppLimits.JobsTextLength, "off").Limit;

        JobNarrowing atLimit = JobsPage.NarrowingOf(_State("needle"), bounded);
        JobNarrowing shown = JobsPage.NarrowingOf(_State("AAA"), bounded);
        JobNarrowing whenOff = JobsPage.NarrowingOf(_State("needle"), off);
        JobNarrowing whole = JobsPage.NarrowingOf(_State("needle"));

        await Assert.That(atLimit.TextPasses(status) || atLimit.TextPasses(reason)).IsFalse();
        await Assert.That(shown.TextPasses(status) && shown.TextPasses(reason)).IsTrue();
        await Assert.That(whenOff.TextPasses(status) && whenOff.TextPasses(reason)).IsTrue();
        await Assert.That(whole.TextPasses(status) && whole.TextPasses(reason)).IsTrue();
    }

    #endregion
}

/// <summary>The job texts of the Jobs page under <c>jobs.textLength</c>: the cut (<see cref="JobsPage.CutLength"/>,
/// <see cref="JobsPage.TextsOf"/>), the cache (<see cref="JobTextCache"/>), and the entry, copy line, and details that show the cut.</summary>
/// <remarks>Host effect: Contained (in-process values, no browser).</remarks>
public sealed class JobsPageTextTests
{
    #region Helpers

    /// <summary>The English texts.</summary>
    private static readonly BaseTexts _En = new();

    /// <summary>A running job with a status text.</summary>
    /// <param name="id">The id.</param>
    /// <param name="status">The status text.</param>
    /// <returns>The snapshot.</returns>
    private static JobSnapshot _Reporting(long id, string status) =>
        JobsPageEntryTests.Job(id, JobState.Running, new JobProgressSnapshot(status, null, 0, -1, 0));

    #endregion

    #region Cut

    [Test]
    [Arguments(0, 0)]
    [Arguments(100, 100)]
    [Arguments(101, 100)]
    public async Task TheShownLengthIsTheTextWithinTheLimitElseTheLimit(int characters, int shown) =>
        await Assert.That(JobsPage.CutLength(new string('a', characters), 100)).IsEqualTo(shown);

    [Test]
    public async Task TheShownLengthKeepsAPairWhole()
    {
        int split = JobsPage.CutLength(new string('a', 99) + "😀", 100);
        int whole = JobsPage.CutLength(new string('a', 98) + "😀" + "b", 100);
        int first = JobsPage.CutLength("😀", 1);

        await Assert.That(split).IsEqualTo(99);
        await Assert.That(whole).IsEqualTo(100);
        await Assert.That(first).IsEqualTo(0);
    }

    [Test]
    public async Task TheShownLengthRefusesNullAndALimitBelowOne()
    {
        await Assert.That(() => JobsPage.CutLength(null!, 100)).Throws<ArgumentNullException>();
        await Assert.That(() => JobsPage.CutLength("a", 0)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task AWholeTextIsTheSameStringWithoutAMark()
    {
        string status = new('a', 100);
        JobSnapshot job = _Reporting(1, status);

        JobTexts texts = JobsPage.TextsOf(job, 100, _En);

        await Assert.That(ReferenceEquals(texts.Status, status)).IsTrue();
        await Assert.That(texts.StatusMark).IsNull();
        await Assert.That(texts.Reason).IsNull();
        await Assert.That(texts.ReasonMark).IsNull();
    }

    [Test]
    public async Task ACutTextKeepsItsStartAndCarriesTheMarkInTheWindowLanguage()
    {
        JobSnapshot failed = JobsPageEntryTests.Job(1, JobState.Failed, new JobProgressSnapshot(new string('s', 2_001), null, 0, -1, 0),
            failure: new string('r', 1_000_000));

        JobTexts english = JobsPage.TextsOf(failed, 2_000, _En);
        JobTexts german = JobsPage.TextsOf(failed, 2_000, new BaseTextsGerman());

        await Assert.That(english.Status).IsEqualTo(new string('s', 2_000));
        await Assert.That(english.StatusMark).IsEqualTo(Invariant($"shortened · {DisplayFormat.Count(2_000)} of {DisplayFormat.Count(2_001)} characters kept · jobs.textLength"));
        await Assert.That(english.Reason).IsEqualTo(new string('r', 2_000));
        await Assert.That(english.ReasonMark).IsEqualTo(Invariant($"shortened · {DisplayFormat.Count(2_000)} of {DisplayFormat.Count(1_000_000)} characters kept · jobs.textLength"));
        await Assert.That(german.StatusMark).IsEqualTo(Invariant($"gekürzt · {DisplayFormat.Count(2_000)} von {DisplayFormat.Count(2_001)} Zeichen behalten · jobs.textLength"));
    }

    [Test]
    public async Task TheTextsRefuseNullAndALimitBelowOne()
    {
        JobSnapshot job = _Reporting(1, "a");

        await Assert.That(() => JobsPage.TextsOf(null!, 100, _En)).Throws<ArgumentNullException>();
        await Assert.That(() => JobsPage.TextsOf(job, 100, null!)).Throws<ArgumentNullException>();
        await Assert.That(() => JobsPage.TextsOf(job, 0, _En)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => JobTexts.Whole(null!)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Cache

    [Test]
    public async Task AnUnchangedJobReturnsTheStoredTextsAndAChangeCutsAgain()
    {
        JobTextCache cache = new();
        string first = new('a', 300);
        string second = new('b', 300);

        JobTexts stored = cache.Get(_Reporting(1, first), 100, _En);
        JobTexts again = cache.Get(_Reporting(1, first), 100, _En);
        JobTexts changed = cache.Get(_Reporting(1, second), 100, _En);
        JobTexts wider = cache.Get(_Reporting(1, second), 200, _En);
        JobTexts german = cache.Get(_Reporting(1, second), 200, new BaseTextsGerman());

        await Assert.That(ReferenceEquals(again.Status, stored.Status)).IsTrue();
        await Assert.That(changed.Status).IsEqualTo(new string('b', 100));
        await Assert.That(wider.Status).IsEqualTo(new string('b', 200));
        await Assert.That(german.StatusMark).StartsWith("gekürzt");
        await Assert.That(cache.Count).IsEqualTo(1);
    }

    [Test]
    public async Task KeepDropsTheJobsThatLeftTheListAndKeepsTheListedOnes()
    {
        JobTextCache cache = new();
        JobSnapshot one = _Reporting(1, "one");
        JobSnapshot two = _Reporting(2, "two");
        JobSnapshot three = _Reporting(3, "three");
        _ = cache.Get(one, 100, _En);
        _ = cache.Get(two, 100, _En);
        _ = cache.Get(three, 100, _En);

        cache.Keep([one, three]);
        int afterOne = cache.Count;
        cache.Keep([]);
        int afterNone = cache.Count;

        await Assert.That(afterOne).IsEqualTo(2);
        await Assert.That(afterNone).IsEqualTo(0);
        await Assert.That(() => cache.Keep(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => cache.Get(null!, 100, _En)).Throws<ArgumentNullException>();
        await Assert.That(() => cache.Get(one, 100, null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task AnUnchangedMillionCharacterStatusAllocatesNothing()
    {
        JobTextCache cache = new();
        JobSnapshot job = _Reporting(1, new string('a', 1_000_000));
        _ = cache.Get(job, 2_000, _En);

        // Several rounds, the smallest counts: a real allocation per read shows in every round, one by the runtime in one only.
        long smallest = long.MaxValue;
        for (int round = 0; round < 5; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int read = 0; read < 100; read++)
            {
                _ = cache.Get(job, 2_000, _En);
            }

            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        await Assert.That(smallest).IsEqualTo(0);
    }

    #endregion

    #region Entry, copy line, details

    [Test]
    public async Task EntryCopyLineAndDetailsShowTheCutTextAndTheDetailsTheMarkFirst()
    {
        JobSnapshot running = _Reporting(1, new string('s', 150));
        JobSnapshot failed = JobsPageEntryTests.Job(2, JobState.Failed, failure: new string('r', 150));
        JobTexts runningTexts = JobsPage.TextsOf(running, 100, _En);
        JobTexts failedTexts = JobsPage.TextsOf(failed, 100, _En);

        EntryView entry = JobsPage.EntryOf(running, _En, DateTimeOffset.UnixEpoch, [], runningTexts);
        EntryView failedEntry = JobsPage.EntryOf(failed, _En, DateTimeOffset.UnixEpoch, [], failedTexts);
        string copy = JobsPage.CopyLineOf(running, _En, runningTexts);
        IReadOnlyList<DetailsField> details = JobsPage.DetailsOf(running, _En, TimeZoneInfo.Utc, runningTexts);
        IReadOnlyList<DetailsField> failedDetails = JobsPage.DetailsOf(failed, _En, TimeZoneInfo.Utc, failedTexts);
        DetailsField status = details.Single(static field => field.Id == "status");
        DetailsField reason = failedDetails.Single(static field => field.Id == "failure");

        await Assert.That(entry.Detail).IsEqualTo(new string('s', 100));
        await Assert.That(failedEntry.Detail).IsEqualTo(new string('r', 100));
        await Assert.That(copy).EndsWith("\t" + new string('s', 100));
        await Assert.That(status.Label).IsEqualTo("Status");
        await Assert.That(status.Long).IsTrue();
        await Assert.That(status.Value).IsEqualTo("shortened · 100 of 150 characters kept · jobs.textLength\n" + new string('s', 100));
        await Assert.That(reason.Value).IsEqualTo("shortened · 100 of 150 characters kept · jobs.textLength\n" + new string('r', 100));
    }

    [Test]
    public async Task WithoutCutTextsTheEntryAndTheDetailsShowTheWholeTexts()
    {
        JobSnapshot running = _Reporting(1, new string('s', 150));
        JobSnapshot quiet = JobsPageEntryTests.Job(2, JobState.Running);

        EntryView entry = JobsPage.EntryOf(running, _En, DateTimeOffset.UnixEpoch, []);
        DetailsField status = JobsPage.DetailsOf(running, _En, TimeZoneInfo.Utc).Single(static field => field.Id == "status");
        DetailsField absent = JobsPage.DetailsOf(quiet, _En, TimeZoneInfo.Utc).Single(static field => field.Id == "status");

        await Assert.That(entry.Detail).IsEqualTo(new string('s', 150));
        await Assert.That(status.Value).IsEqualTo(new string('s', 150));
        await Assert.That(absent.Value).IsEqualTo(DetailsField.Absent);
    }

    #endregion
}
