// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Hosting;

/// <summary>The parts of <see cref="CloseReport"/> from plain snapshots: the sections per kind at 0, 1, and 2, the
/// close-line groups,
/// the base's own jobs line, the job and agent entries, the lost edits per tab, the tab names, the saved list, and the
/// close texts in
/// singular and plural.</summary>
/// <remarks>Host effect: contained; no application, no window.</remarks>
public sealed class CloseReportCodeTests
{
    #region Inputs

    /// <summary>The English base texts.</summary>
    private static readonly BaseTexts _En = new();

    /// <summary>The German base texts.</summary>
    private static readonly BaseTextsGerman _De = new();

    /// <summary>A target registry with the kind <c>counter</c> and the instance <c>counter:1</c> named
    /// <c>Front door</c>.</summary>
    /// <returns>The registry.</returns>
    private static TargetRegistry _Targets()
    {
        TargetRegistry targets = new(new Dictionary<string, LocalText>(StringComparer.Ordinal) { ["counter"] = LocalText.Fixed(
            "Counter") },
            new Dictionary<string, string>(StringComparer.Ordinal), new RecordingSink());
        if (!targets.TryAdd(new TargetInstanceId("counter", "1"), new InstanceFace("Front door", null), out string? problem))
        {
            throw new InvalidOperationException(problem);
        }

        return targets;
    }

    /// <summary>A setting row of a scope, edited when <paramref name="pending"/> is set.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="key">The key.</param>
    /// <param name="pending">The pending value, or null for a row without one.</param>
    /// <returns>The row.</returns>
    private static SettingRow _Row(SettingScopeId scope, string key, string? pending) => new(key, key, string.Empty, "group",
        "Group", "Base", scope,
        "String", "old", "old", pending, pending is null ? SettingRowState.Default : SettingRowState.Edited, null, null, null);

    /// <summary>A job snapshot in a state, with an instance or none.</summary>
    /// <param name="id">The job id.</param>
    /// <param name="state">The state.</param>
    /// <param name="instance">The instance text, or null.</param>
    /// <returns>The snapshot.</returns>
    private static JobSnapshot _Job(long id, JobState state, string? instance) => new(new JobId(id),
        new JobRequest("Count to 0", "Counts.", "sample.job.count", "Sample Application") { Instance = instance }, state, JobEndReason.None,
        DateTimeOffset.UnixEpoch, null, null, null, new JobProgressSnapshot(null, null, 0, 0, 0));

    /// <summary>An agent client row with a stated name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The row.</returns>
    private static AgentClientItem _Agent(string name) => new(AgentSurface.Mcp, name, DateTimeOffset.UnixEpoch,
        DateTimeOffset.UnixEpoch, 1);

    /// <summary>The kinds of sections in their order.</summary>
    /// <param name="sections">The sections.</param>
    /// <returns>The kinds.</returns>
    private static string[] _Kinds(IReadOnlyList<CloseSection> sections) => [.. sections.Select(static section =>
        section.Kind)];

    #endregion

    #region Sections per kind

    [Test]
    public async Task NothingAffectedGivesNoSection()
    {
        IReadOnlyList<CloseSection> sections = CloseReport.SectionsOf(_En, [], [], 0, [], askingWindow: true);

        await Assert.That(sections.Count).IsEqualTo(0);
    }

    [Test]
    public async Task OneOfEachKindGivesSingularTitlesInTheFixedOrder()
    {
        IReadOnlyList<CloseSection> sections = CloseReport.SectionsOf(_En, ["sample.job.count · Count to 0 1 Front door"], ["agent/1.0"], 1,
            [new CloseImpactLine("Sample Application", "The counter value 3 is not kept")], askingWindow: true);

        await Assert.That(_Kinds(sections)).IsEquivalentTo(["jobs", "agents", "windows", "closeLine"], CollectionOrdering.Matching);
        await Assert.That(sections[0]).IsEqualTo(new CloseSection("jobs", 1, "1 running job", "Cancelled when the application closes.",
            sections[0].Items));
        await Assert.That(sections[0].Items).IsEquivalentTo(["sample.job.count · Count to 0 1 Front door"]);
        await Assert.That(sections[1].Title).IsEqualTo("1 agent");
        await Assert.That(sections[1].Consequence).IsEqualTo("The connection closes; later calls fail.");
        await Assert.That(sections[1].Items).IsEquivalentTo(["agent/1.0"]);
        await Assert.That(sections[2].Title).IsEqualTo("1 other window");
        await Assert.That(sections[2].Consequence).IsEqualTo("Closed with the application.");
        await Assert.That(sections[2].Items.Count).IsEqualTo(0);
        await Assert.That(sections[3].Count).IsEqualTo(1);
        await Assert.That(sections[3].Title).IsEqualTo("Sample Application");
        await Assert.That(sections[3].Consequence).IsEqualTo("The counter value 3 is not kept");
    }

    [Test]
    public async Task TwoOfEachKindGivesPluralTitlesAndCounts()
    {
        IReadOnlyList<CloseSection> sections = CloseReport.SectionsOf(_En, ["a · A", "b · B"], ["one", "two"], 2,
            [new CloseImpactLine("App", "First is lost"), new CloseImpactLine("Plugin", "Its cache is lost"), new CloseImpactLine("App", "Second is lost")],
            askingWindow: true);

        await Assert.That(_Kinds(sections)).IsEquivalentTo(["jobs", "agents", "windows", "closeLine", "closeLine"], CollectionOrdering.Matching);
        await Assert.That(sections[0].Count).IsEqualTo(2);
        await Assert.That(sections[0].Title).IsEqualTo("2 running jobs");
        await Assert.That(sections[1].Count).IsEqualTo(2);
        await Assert.That(sections[1].Title).IsEqualTo("2 agents");
        await Assert.That(sections[2].Count).IsEqualTo(2);
        await Assert.That(sections[2].Title).IsEqualTo("2 other windows");
        await Assert.That(sections[3]).IsEqualTo(new CloseSection("closeLine", 2, "App", "First is lost · Second is lost", sections[3].Items));
        await Assert.That(sections[4].Title).IsEqualTo("Plugin");
        await Assert.That(sections[4].Count).IsEqualTo(1);
    }

    [Test]
    [Arguments(1, "1 window")]
    [Arguments(2, "2 windows")]
    public async Task AgentsWindowsTitleHasNoOther(int windows, string title)
    {
        IReadOnlyList<CloseSection> sections = CloseReport.SectionsOf(_En, [], [], windows, [], askingWindow: false);

        await Assert.That(sections.Count).IsEqualTo(1);
        await Assert.That(sections[0]).IsEqualTo(new CloseSection("windows", windows, title, "Closed with the application.", sections[0].Items));
    }

    [Test]
    public async Task NegativeWindowsGiveNoWindowsSection()
    {
        IReadOnlyList<CloseSection> sections = CloseReport.SectionsOf(_En, [], [], -1, [], askingWindow: true);

        await Assert.That(sections.Count).IsEqualTo(0);
    }

    [Test]
    public async Task BaseJobsLineIsLeftOutAndAnotherJobsLineStays()
    {
        IReadOnlyList<CloseSection> sections = CloseReport.SectionsOf(_En, ["a · A"], [], 0,
            [new CloseImpactLine("Jobs", "1 running job will be stopped."), new CloseImpactLine("Jobs", "The import queue is dropped.")],
            askingWindow: true);

        await Assert.That(_Kinds(sections)).IsEquivalentTo(["jobs", "closeLine"], CollectionOrdering.Matching);
        await Assert.That(sections[1].Consequence).IsEqualTo("The import queue is dropped.");
        await Assert.That(sections[1].Count).IsEqualTo(1);
    }

    [Test]
    [Arguments("Jobs", "1 running job will be stopped.", true)]
    [Arguments("Jobs", "2 running jobs will be stopped.", true)]
    [Arguments("Jobs", "1 000 running jobs will be stopped.", true)]
    [Arguments("Jobs", "The import queue is dropped.", false)]
    [Arguments("Sample", "1 running job will be stopped.", false)]
    public async Task IsBaseJobsLineKnowsTheBaseSentenceOnly(string group, string text, bool expected)
    {
        bool isBase = CloseReport.IsBaseJobsLine(new CloseImpactLine(group, text));

        await Assert.That(isBase).IsEqualTo(expected);
    }

    [Test]
    public async Task SectionsRefuseNullArguments()
    {
        await Assert.That(() => CloseReport.SectionsOf(null!, [], [], 0, [], askingWindow: true))
            .Throws<ArgumentNullException>();
        await Assert.That(() => CloseReport.SectionsOf(_En, null!, [], 0, [], askingWindow: true))
            .Throws<ArgumentNullException>();
        await Assert.That(() => CloseReport.SectionsOf(_En, [], null!, 0, [], askingWindow: true))
            .Throws<ArgumentNullException>();
        await Assert.That(() => CloseReport.SectionsOf(_En, [], [], 0, null!, askingWindow: true))
            .Throws<ArgumentNullException>();
        await Assert.That(() => CloseReport.IsBaseJobsLine(null!)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Job and agent entries

    [Test]
    public async Task JobItemsNameRunningAndPendingJobsWithTheirInstance()
    {
        TargetRegistry targets = _Targets();
        JobSnapshot[] jobs = [_Job(1, JobState.Running, "counter:1"), _Job(2, JobState.Pending, null), _Job(3, JobState
            .Completed, "counter:1"),
            _Job(4, JobState.Running, "counter:9")];

        IReadOnlyList<string> items = CloseReport.JobItems(jobs, targets);

        await Assert.That(items).IsEquivalentTo(["sample.job.count · Count to 0 1 Front door", "sample.job.count · Count to 0",
            "sample.job.count · Count to 0 counter:9"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task JobItemsOfNoRunningJobAreEmpty()
    {
        IReadOnlyList<string> items = CloseReport.JobItems([_Job(1, JobState.Cancelled, null)], _Targets());

        await Assert.That(items.Count).IsEqualTo(0);
    }

    [Test]
    public async Task AgentNamesKeepTheOrderAtZeroOneAndTwo()
    {
        IReadOnlyList<string> none = CloseReport.AgentNames([]);
        IReadOnlyList<string> one = CloseReport.AgentNames([_Agent("first/1.0")]);
        IReadOnlyList<string> two = CloseReport.AgentNames([_Agent("first/1.0"), _Agent("second/2.0")]);

        await Assert.That(none.Count).IsEqualTo(0);
        await Assert.That(one).IsEquivalentTo(["first/1.0"]);
        await Assert.That(two).IsEquivalentTo(["first/1.0", "second/2.0"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task EntriesRefuseNullArguments()
    {
        await Assert.That(() => CloseReport.JobItems(null!, _Targets())).Throws<ArgumentNullException>();
        await Assert.That(() => CloseReport.JobItems([], null!)).Throws<ArgumentNullException>();
        await Assert.That(() => CloseReport.AgentNames(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => CloseReport.InstanceName(null!, new TargetInstanceId("counter", "1")))
            .Throws<ArgumentNullException>();
    }

    #endregion

    #region Lost edits and tab names

    [Test]
    public async Task NoPendingValueGivesNoLostEdits()
    {
        IReadOnlyList<CloseLost> lost = CloseReport.LostEdits([_Row(SettingScopeId.Profile, "ui.theme", null)], _En,
            _Targets());

        await Assert.That(lost.Count).IsEqualTo(0);
    }

    [Test]
    public async Task LostEditsCountPerTabWithTheFirstEditedKey()
    {
        SettingScopeId counter = new("counter", "1");
        SettingRow[] rows = [_Row(SettingScopeId.Application, "app.clean", null), _Row(SettingScopeId.Application, "app.first", "1"),
            _Row(SettingScopeId.Application, "app.second", "2"), _Row(SettingScopeId.Profile, "ui.theme", null), _Row(counter, "sample.counter.step", "7")];

        IReadOnlyList<CloseLost> lost = CloseReport.LostEdits(rows, _En, _Targets());

        await Assert.That(lost).IsEquivalentTo([new CloseLost("application", "Application", 2, "app.first"),
            new CloseLost("counter:1", "1 Front door", 1, "sample.counter.step")], CollectionOrdering.Matching);
    }

    [Test]
    public async Task TabNamesFollowTheSettingsPage()
    {
        TargetRegistry targets = _Targets();

        await Assert.That(CloseReport.TabName(SettingScopeId.Application, _En, targets)).IsEqualTo("Application");
        await Assert.That(CloseReport.TabName(SettingScopeId.Profile, _De, targets)).IsEqualTo("Profil");
        await Assert.That(CloseReport.TabName(new SettingScopeId("counter", "1"), _En, targets)).IsEqualTo("1 Front door");
        await Assert.That(CloseReport.TabName(new SettingScopeId("counter", "9"), _En, targets)).IsEqualTo("counter:9");
        await Assert.That(CloseReport.TabName(new SettingScopeId("counter", null), _En, targets)).IsEqualTo("counter");
    }

    [Test]
    public async Task LostEditsRefuseNullArguments()
    {
        await Assert.That(() => CloseReport.LostEdits(null!, _En, _Targets())).Throws<ArgumentNullException>();
        await Assert.That(() => CloseReport.LostEdits([], null!, _Targets())).Throws<ArgumentNullException>();
        await Assert.That(() => CloseReport.LostEdits([], _En, null!)).Throws<ArgumentNullException>();
        await Assert.That(() => CloseReport.TabName(SettingScopeId.Profile, null!, _Targets()))
            .Throws<ArgumentNullException>();
        await Assert.That(() => CloseReport.TabName(SettingScopeId.Profile, _En, null!))
            .Throws<ArgumentNullException>();
    }

    #endregion

    #region Saved list and texts

    [Test]
    public async Task SavedListNamesTheFiveKeptThingsInOrder()
    {
        IReadOnlyList<string> saved = CloseReport.SavedList(_En);

        await Assert.That(saved).IsEquivalentTo(["The open page", "The dashboard layout", "The heights of the details panels", "Applied settings",
            "The appearance"], CollectionOrdering.Matching);
        await Assert.That(() => CloseReport.SavedList(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    [Arguments(1, "1 running job", "1 agent", "1 other window", "1 window", "1 unapplied edit on Profile")]
    [Arguments(2, "2 running jobs", "2 agents", "2 other windows", "2 windows", "2 unapplied edits on Profile")]
    [Arguments(1000, "1 000 running jobs", "1 000 agents", "1 000 other windows", "1 000 windows", "1 000 unapplied edits on Profile")]
    public async Task EnglishCountTextsAreSingularOrPlural(int count, string jobs, string agents, string windows,
        string agentWindows, string edits)
    {
        await Assert.That(_En.CloseRunningJobs(count)).IsEqualTo(jobs);
        await Assert.That(_En.Agents(count)).IsEqualTo(agents);
        await Assert.That(_En.OtherWindows(count)).IsEqualTo(windows);
        await Assert.That(_En.Windows(count)).IsEqualTo(agentWindows);
        await Assert.That(_En.EditsOnTab(count, "Profile")).IsEqualTo(edits);
    }

    [Test]
    [Arguments(1, "1 laufender Auftrag", "1 Agent", "1 weiteres Fenster", "1 Fenster", "1 nicht übernommene Änderung in Profil")]
    [Arguments(2, "2 laufende Aufträge", "2 Agenten", "2 weitere Fenster", "2 Fenster", "2 nicht übernommene Änderungen in Profil")]
    public async Task GermanCountTextsAreSingularOrPlural(int count, string jobs, string agents, string windows,
        string agentWindows, string edits)
    {
        await Assert.That(_De.CloseRunningJobs(count)).IsEqualTo(jobs);
        await Assert.That(_De.Agents(count)).IsEqualTo(agents);
        await Assert.That(_De.OtherWindows(count)).IsEqualTo(windows);
        await Assert.That(_De.Windows(count)).IsEqualTo(agentWindows);
        await Assert.That(_De.EditsOnTab(count, "Profil")).IsEqualTo(edits);
    }

    #endregion
}

/// <summary><see cref="CloseReport.BuildAsync"/> and <see cref="AppExitCommand.ExitAsync"/> on a running sample and
/// without a
/// composition: the windows the asking window leaves out, a throwing close line of the application left out with one
/// Error, and the
/// answer before the composition exists.</summary>
/// <remarks>Host effect: contained. The sample runs in this process on a loopback port with a fresh settings folder;
/// every call runs in
/// process, so no agent connection is listed; no window, no browser.</remarks>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed class CloseReportBuildTests
{
    /// <summary>The owner of the throwing close-line provider the test adds.</summary>
    private const string _ThrowingOwner = "Close report test";

    /// <summary>The windows section of a report, or null when it has none.</summary>
    /// <param name="report">The report.</param>
    /// <returns>The section.</returns>
    private static CloseSection? _Windows(CloseReport report) => report.Sections.FirstOrDefault(static section =>
        section.Kind == "windows");

    [Test]
    public async Task AskingWindowIsLeftOutOfTheWindowsCount()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        WebRegistrations web = sample.App.Services.GetRequiredService<WebRegistrations>();
        BaseTexts texts = new();
        web.Windows.Opened();
        CloseReport oneAsking = await CloseReport.BuildAsync(sample.Composition, web, texts, askingWindow: true);
        web.Windows.Opened();
        CloseReport twoAsking = await CloseReport.BuildAsync(sample.Composition, web, texts, askingWindow: true);
        CloseReport twoAgent = await CloseReport.BuildAsync(sample.Composition, web, texts, askingWindow: false);
        web.Windows.Closed("test");
        web.Windows.Closed("test");

        await Assert.That(_Windows(oneAsking)).IsNull();
        await Assert.That(oneAsking.Windows).IsEqualTo(1);
        await Assert.That(_Windows(twoAsking)?.Count).IsEqualTo(1);
        await Assert.That(_Windows(twoAsking)?.Title).IsEqualTo("1 other window");
        await Assert.That(_Windows(twoAgent)?.Count).IsEqualTo(2);
        await Assert.That(_Windows(twoAgent)?.Title).IsEqualTo("2 windows");
        await Assert.That(twoAgent.Windows).IsEqualTo(2);
    }

    [Test]
    public async Task ThrowingApplicationLineIsLeftOutWithOneError()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(static builder =>
            builder.Core.CloseImpact.Add(static () => throw new InvalidOperationException("close line test failure"), _ThrowingOwner));
        await sample.AcceptLicensesAsync();
        WebRegistrations web = sample.App.Services.GetRequiredService<WebRegistrations>();
        CloseReport first = await CloseReport.BuildAsync(sample.Composition, web, new(), askingWindow: false);
        CloseReport second = await CloseReport.BuildAsync(sample.Composition, web, new(), askingWindow: false);
        using JsonDocument messages = await AgentHttp.InProcessAsync(sample, "messages.list", "{\"pageSize\":1000}");
        int errors = messages.RootElement.GetProperty("entries").EnumerateArray()
            .Count(static entry => entry.GetProperty("type").GetString() == "error" && entry.GetProperty("source").GetString()
                == _ThrowingOwner);

        await Assert.That(errors).IsEqualTo(1);
        await Assert.That(first.Saved.Count).IsEqualTo(5);
        await Assert.That(second.Lines.Any(static line => line.Group == _ThrowingOwner)).IsFalse();
        await Assert.That(second.Sections.Any(static section => section.Title == _ThrowingOwner)).IsFalse();
    }

    [Test]
    public async Task BuildRefusesNullArguments()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        WebRegistrations web = sample.App.Services.GetRequiredService<WebRegistrations>();

        await Assert.That(async () => await CloseReport.BuildAsync(null!, web, new(), false))
            .Throws<ArgumentNullException>();
        await Assert.That(async () => await CloseReport.BuildAsync(sample.Composition, null!, new(), false))
            .Throws<ArgumentNullException>();
        await Assert.That(async () => await CloseReport.BuildAsync(sample.Composition, web, null!, false))
            .Throws<ArgumentNullException>();
    }

    [Test]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task ExitWithoutCompositionAnswersTheWindowsLineAndEmptyLists(bool dryRun, bool exiting)
    {
        WebRegistrations web = new();
        CommandContext context = new(CommandOrigin.Ui, null, dryRun, !dryRun, 1, CancellationToken.None);

        CommandResult<AppExitResult> result = await AppExitCommand.ExitAsync(web, context);

        await Assert.That(result.IsOk).IsTrue();
        await Assert.That(result.Value!.Affected).IsEquivalentTo([new CloseImpactLine("Windows", "0 windows")]); // Non-null: IsOk held.
        await Assert.That(result.Value.Exiting).IsEqualTo(exiting);
        await Assert.That(result.Value.Sections?.Count).IsEqualTo(0);
        await Assert.That(result.Value.Lost?.Count).IsEqualTo(0);
        await Assert.That(result.Value.Saved?.Count).IsEqualTo(0);
    }
}
