// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The declared status items: the id and priority rules, the duplicate sentence that names both owners, hiding
/// base items,
/// the order of the bar, and a refresh that is thread-safe and allocation-free.</summary>
public sealed class StatusItemsTests
{
    #region Declaration rules

    [Test]
    [Arguments("a")]
    [Arguments("sample.counter")]
    [Arguments("a.b_c-1")]
    [Arguments("abcdefghijklmnopqrstuvwxyz0123456789.abcdefghijklmnopqrstuvwxyz0")]
    public async Task IdOfTheRuleIsAccepted(string id)
    {
        StatusItem item = _Item(id);

        await Assert.That(item.Id).IsEqualTo(id);
        await Assert.That(id.Length).IsLessThanOrEqualTo(64);
    }

    [Test]
    [Arguments("")]
    [Arguments("Sample.Counter")]
    [Arguments("sample counter")]
    [Arguments("sample/counter")]
    [Arguments("abcdefghijklmnopqrstuvwxyz0123456789.abcdefghijklmnopqrstuvwxyz01")]
    public async Task IdAgainstTheRuleIsRefusedWithTheRule(string id)
    {
        ArgumentException? refused = await Assert.That(() => _Item(id)).Throws<ArgumentException>();

        await Assert.That(refused!.ParamName).IsEqualTo("id");
        await Assert.That(refused.Message).StartsWith("A status item id has 1 to 64 characters of a-z, 0-9, dot, underscore, and hyphen:");
    }

    [Test]
    [Arguments(0)]
    [Arguments(1000)]
    public async Task PriorityAtTheEndsIsAccepted(int priority) => await Assert.That(_Item("a", priority).Priority)
        .IsEqualTo(priority);

    [Test]
    [Arguments(-1)]
    [Arguments(1001)]
    public async Task PriorityOutsideTheRangeIsRefused(int priority) =>
        await Assert.That(() => _Item("a", priority)).Throws<ArgumentOutOfRangeException>();

    [Test]
    public async Task NullArgumentsAreRefused()
    {
        await Assert.That(() => new StatusItem(null!, 1, static () => null, "o", "O", static () => { }))
            .Throws<ArgumentNullException>();
        await Assert.That(() => new StatusItem("a", 1, null!, "o", "O", static () => { })).Throws<ArgumentNullException>();
        await Assert.That(() => new StatusItem("a", 1, static () => null, null!, "O", static () => { }))
            .Throws<ArgumentNullException>();
        await Assert.That(() => new StatusItem("a", 1, static () => null, "o", null!, static () => { }))
            .Throws<ArgumentNullException>();
        await Assert.That(() => new StatusItem("a", 1, static () => null, "o", "O", null!))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task ValueWithoutTextIsRefused() => await Assert.That(() => new StatusValue(null!))
        .Throws<ArgumentNullException>();

    [Test]
    public async Task ValueKeepsItsParts()
    {
        StatusValue value = new("Counter 3", Icons.Hash, StatusState.Live, "The value");

        await Assert.That(value.Text).IsEqualTo("Counter 3");
        await Assert.That(value.Icon).IsEqualTo(Icons.Hash);
        await Assert.That(value.State).IsEqualTo(StatusState.Live);
        await Assert.That(value.Tooltip).IsEqualTo("The value");
        await Assert.That(new StatusValue("x")).IsEqualTo(new StatusValue("x", null, StatusState.None, null));
    }

    #endregion

    #region Builder

    [Test]
    public async Task ApplicationItemIsDeclaredWithTheApplicationAsOwner()
    {
        ShellBuilder shell = new(new WebRegistrations(), "Sample Application");

        StatusItem item = shell.AddStatusItem("sample.counter", 400, static () => new StatusValue("Counter 0"));

        await Assert.That(item.Id).IsEqualTo("sample.counter");
        await Assert.That(item.Owner).IsEqualTo("Application");
        await Assert.That(item.OwnerName).IsEqualTo("Sample Application");
        await Assert.That(item.Read()).IsEqualTo(new StatusValue("Counter 0"));
    }

    [Test]
    public async Task SecondItemOfAnIdIsRefusedNamingBothOwners()
    {
        ShellBuilder shell = new(new WebRegistrations(), "Sample Application");
        _ = shell.AddStatusItem("sample.counter", 400, static () => null);

        ArgumentException? refused = await Assert.That(() => shell.AddStatusItem("sample.counter", 300, static () => null))
            .Throws<ArgumentException>();

        await Assert.That(refused!.Message).StartsWith("The status item sample.counter of Sample Application is taken by Sample Application.");
    }

    [Test]
    public async Task ApplicationItemWithABaseIdFailsTheBuildNamingBothOwners()
    {
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(["--no-browser"], SampleApplication.CreateIdentity());
        _ = builder.Shell.AddStatusItem(BaseStatusItems.Jobs, 400, static () => null);

        ArgumentException? refused = await Assert.That(() => builder.Build()).Throws<ArgumentException>();

        await Assert.That(refused!.Message).StartsWith("The status item base.jobs of NetworkInspector.BaseApp is taken by Sample Application.");
    }

    [Test]
    public async Task BuildDeclaresTheBaseItemsByPriorityBeforeTheApplicationsItems()
    {
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(["--no-browser"], SampleApplication.CreateIdentity());
        _ = builder.Shell.AddStatusItem("app.low", 1, static () => null);
        _ = builder.Shell.AddStatusItem("app.high", 1000, static () => null);
        _ = builder.Shell.AddStatusItem("app.tie", 1, static () => null);

        _ = builder.Build();
        string[] ids = [.. builder.Web.Shell.Status.Select(static item => item.Id)];

        await Assert.That(ids).IsEquivalentTo(["app.high", "base.activity", "base.jobs", "base.agents", "base.profile", "base.language", "app.low",
            "app.tie"], CollectionOrdering.Matching);
        await Assert.That(builder.Web.Shell.Status.Where(static item => item.Id.StartsWith("base.", StringComparison
            .Ordinal))
            .All(static item => item.OwnerName == "NetworkInspector.BaseApp")).IsTrue();
    }

    [Test]
    public async Task HiddenBaseItemsAreNotDeclaredAndHidingTwiceIsAllowed()
    {
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(["--no-browser"], SampleApplication.CreateIdentity());
        builder.Shell.HideStatusItem(BaseStatusItems.Language);
        builder.Shell.HideStatusItem(BaseStatusItems.Language);
        builder.Shell.HideStatusItem(BaseStatusItems.Agents);

        _ = builder.Build();
        string[] ids = [.. builder.Web.Shell.Status.Select(static item => item.Id)];

        await Assert.That(ids).IsEquivalentTo(["base.activity", "base.jobs", "base.profile"], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("sample.counter")]
    [Arguments("base.other")]
    [Arguments("")]
    public async Task HidingAnIdThatIsNoBaseItemIsRefused(string id)
    {
        ShellBuilder shell = new(new WebRegistrations(), "Sample Application");

        ArgumentException? refused = await Assert.That(() => shell.HideStatusItem(id)).Throws<ArgumentException>();

        await Assert.That(refused!.Message).StartsWith(
            "Only a base status item can be hidden (base.activity, base.jobs, base.agents, base.profile, base.language):");
        await Assert.That(() => shell.HideStatusItem(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task DeclaringAndHidingAfterBuildAreRefused()
    {
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(["--no-browser"], SampleApplication.CreateIdentity());
        _ = builder.Build();

        await Assert.That(() => builder.Shell.AddStatusItem("late", 1, static () => null))
            .Throws<InvalidOperationException>();
        await Assert.That(() => builder.Shell.HideStatusItem(BaseStatusItems.Jobs)).Throws<InvalidOperationException>();
    }

    [Test]
    public async Task IdsAreTakenAcrossTheBarAndWithinOneCommit()
    {
        ShellContributions contributions = new();
        StatusItem first = new("a", 1, static () => null, "Application", "Sample Application", contributions.SignalStatus);
        StatusItem second = new("a", 1, static () => null, "test.plugin", "Test Plugin", contributions.SignalStatus);
        StatusItem third = new("b", 1, static () => null, "test.plugin", "Test Plugin", contributions.SignalStatus);
        contributions.Add([first], [], [], raise: false);

        ArgumentException? taken = await Assert.That(() => contributions.Add([third, second], [], [], raise: true))
            .Throws<ArgumentException>();
        ArgumentException? twice = await Assert.That(() => ShellContributions.CheckStatusIds([], [third, third]))
            .Throws<ArgumentException>();

        await Assert.That(taken!.Message).StartsWith("The status item a of Test Plugin is taken by Sample Application.");
        await Assert.That(twice!.Message).StartsWith("The status item b of Test Plugin is taken by Test Plugin.");
        await Assert.That(contributions.Status.Select(static item => item.Id)).IsEquivalentTo(["a"]);
    }

    #endregion

    #region Refresh

    [Test]
    public async Task RefreshFromEightThreadsSignalsEveryCall()
    {
        ShellContributions contributions = new();
        int first = 0;
        int second = 0;
        contributions.StatusRefresh += () => Interlocked.Increment(ref first);
        contributions.StatusRefresh += () => Interlocked.Increment(ref second);
        StatusItem item = new("a", 1, static () => null, "o", "O", contributions.SignalStatus);
        using Barrier start = new(8);

        Task[] threads = [.. Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            start.SignalAndWait();
            for (int call = 0; call < 10_000; call++)
            {
                item.Refresh();
            }
        }))];
        await Task.WhenAll(threads);

        await Assert.That(first).IsEqualTo(80_000);
        await Assert.That(second).IsEqualTo(80_000);
    }

    [Test]
    public async Task RefreshWithoutAWindowDoesNothing()
    {
        ShellContributions contributions = new();
        StatusItem item = new("a", 1, static () => null, "o", "O", contributions.SignalStatus);

        item.Refresh();

        await Assert.That(contributions.Status.IsEmpty).IsTrue();
    }

    [Test]
    public async Task RefreshAllocatesNothing()
    {
        ShellContributions contributions = new();
        Counter counter = new();
        contributions.StatusRefresh += counter.Count;
        StatusItem item = new("a", 1, static () => null, "o", "O", contributions.SignalStatus);
        item.Refresh();

        // Several rounds, the smallest counts: a real per-call allocation shows in every round, a stray one under load
        // does not.
        long smallest = long.MaxValue;
        for (int round = 0; round < 5; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int call = 0; call < 1_000; call++)
            {
                item.Refresh();
            }

            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        await Assert.That(smallest).IsEqualTo(0);
        await Assert.That(counter.Calls).IsEqualTo(5_001);
    }

    #endregion

    #region Helpers

    /// <summary>An item of the owner Sample that shows nothing.</summary>
    /// <param name="id">The id.</param>
    /// <param name="priority">The priority.</param>
    /// <returns>The item.</returns>
    private static StatusItem _Item(string id, int priority = 1) => new(id, priority, static () => null, "Sample", "Sample",
        static () => { });

    /// <summary>Counts the signals it receives. Not thread-safe: one test thread.</summary>
    private sealed class Counter
    {
        /// <summary>The signals so far.</summary>
        internal int Calls { get; private set; }

        /// <summary>One signal.</summary>
        internal void Count() => Calls++;
    }

    #endregion
}

/// <summary>How the bar reads its items: null hides, a throw leaves the item out with one Error, an unknown icon is
/// removed with one
/// Warning, and a read that changed nothing renders nothing.</summary>
public sealed class StatusBarReadTests
{
    [Test]
    public async Task ItemsShowInTheirOrderAndNullHides()
    {
        ShellContributions contributions = new();
        RecordingSink messages = new();
        ImmutableArray<StatusItem> items = [_Item(contributions, "a", static () => new StatusValue("A")), _Item(
            contributions, "b", static () => null),
            _Item(contributions, "c", static () => new StatusValue("C", Icons.Jobs))];

        IReadOnlyList<StatusBar.ShownStatus> shown = StatusBar.Read(items, contributions, messages);

        await Assert.That(shown.Select(static item => item.Item.Id)).IsEquivalentTo(["a", "c"], CollectionOrdering
            .Matching);
        await Assert.That(shown[1].Value.Icon).IsEqualTo(Icons.Jobs);
        await Assert.That(messages.Entries).IsEmpty();
        await Assert.That(StatusBar.Read([], contributions, messages)).IsEmpty();
    }

    [Test]
    public async Task ThrowingReadIsLeftOutWithOneErrorAndNotReadAgain()
    {
        ShellContributions contributions = new();
        RecordingSink messages = new();
        int reads = 0;
        StatusItem failing = new("test.failing", 1, () =>
        {
            reads++;
            throw new InvalidOperationException("read failed");
        }, "test.plugin", "Test Plugin", contributions.SignalStatus);
        ImmutableArray<StatusItem> items = [failing, _Item(contributions, "ok", static () => new StatusValue("OK"))];

        IReadOnlyList<StatusBar.ShownStatus> first = StatusBar.Read(items, contributions, messages);
        IReadOnlyList<StatusBar.ShownStatus> second = StatusBar.Read(items, contributions, messages);

        await Assert.That(first.Select(static item => item.Item.Id)).IsEquivalentTo(["ok"]);
        await Assert.That(second.Select(static item => item.Item.Id)).IsEquivalentTo(["ok"]);
        await Assert.That(reads).IsEqualTo(1);
        await Assert.That(messages.Entries.Count).IsEqualTo(1);
        await Assert.That(messages.Entries.Single()).IsEqualTo((MessageType.Error, "Test Plugin", "Status item test.failing failed: read failed"));
    }

    [Test]
    public async Task UnknownIconShowsTheNeutralIconWithOneWarningPerName()
    {
        ShellContributions contributions = new();
        RecordingSink messages = new();
        ImmutableArray<StatusItem> items = [_Item(contributions, "a", static () => new StatusValue("A", "no-such-icon")),
            _Item(contributions, "b", static () => new StatusValue("B", "no-such-icon"))];

        IReadOnlyList<StatusBar.ShownStatus> shown = StatusBar.Read(items, contributions, messages);
        _ = StatusBar.Read(items, contributions, messages);

        await Assert.That(shown.Select(static item => item.Value.Icon)).IsEquivalentTo([(string?)Icons.File, Icons
            .File]);
        await Assert.That(shown[0].Value.Text).IsEqualTo("A");
        await Assert.That(messages.Entries.Count).IsEqualTo(1);
        await Assert.That(messages.Entries.Single()).IsEqualTo((MessageType.Warning, "Sample",
            "Status item a: unknown icon 'no-such-icon'; the neutral icon is shown."));
    }

    [Test]
    public async Task AnApplicationIconOfTheRunsCatalogIsKeptWithoutAWarning()
    {
        ShellContributions contributions = new();
        RecordingSink messages = new();
        IconCatalog icons = new(new Dictionary<string, IconDrawing>(StringComparer.Ordinal)
        {
            ["test.mark"] = new(IconCatalog.DefaultViewBox, "<path d=\"M4 12h16\"/>"),
        });
        ImmutableArray<StatusItem> items = [_Item(contributions, "a", static () => new StatusValue("A", "test.mark"))];

        IReadOnlyList<StatusBar.ShownStatus> withCatalog = StatusBar.Read(items, contributions, messages, icons);
        IReadOnlyList<StatusBar.ShownStatus> bundledOnly = StatusBar.Read(items, contributions, messages);

        await Assert.That(withCatalog.Single().Value.Icon).IsEqualTo("test.mark");
        await Assert.That(bundledOnly.Single().Value.Icon).IsEqualTo(Icons.File);
        await Assert.That(messages.Entries.Count).IsEqualTo(1);
    }

    [Test]
    public async Task NullArgumentsAreRefused()
    {
        ShellContributions contributions = new();

        await Assert.That(() => StatusBar.Read([], null!, new RecordingSink())).Throws<ArgumentNullException>();
        await Assert.That(() => StatusBar.Read([], contributions, null!)).Throws<ArgumentNullException>();
        await Assert.That(() => StatusBar.Same(null!, [])).Throws<ArgumentNullException>();
        await Assert.That(() => StatusBar.Same([], null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task SameComparesItemsAndValues()
    {
        ShellContributions contributions = new();
        StatusItem a = _Item(contributions, "a", static () => null);
        StatusItem otherA = _Item(contributions, "a", static () => null);
        StatusBar.ShownStatus shown = new(a, new StatusValue("1"));

        await Assert.That(StatusBar.Same([], [])).IsTrue();
        await Assert.That(StatusBar.Same([shown], [new(a, new StatusValue("1"))])).IsTrue();
        await Assert.That(StatusBar.Same([shown], [new(a, new StatusValue("2"))])).IsFalse();
        await Assert.That(StatusBar.Same([shown], [new(otherA, new StatusValue("1"))])).IsFalse();
        await Assert.That(StatusBar.Same([shown], [])).IsFalse();
    }

    [Test]
    [Arguments(StatusState.None, null)]
    [Arguments(StatusState.Idle, "idle")]
    [Arguments(StatusState.Busy, "busy")]
    [Arguments(StatusState.Live, "live")]
    [Arguments(StatusState.Ok, "ok")]
    [Arguments(StatusState.Warning, "warning")]
    [Arguments(StatusState.Error, "error")]
    [Arguments((StatusState)200, null)]
    public async Task StateNameIsTheDataStateWord(StatusState state, string? word) => await Assert.That(StatusBar
        .StateName(state)).IsEqualTo(word);

    /// <summary>An item of the owner Sample.</summary>
    /// <param name="contributions">The holder whose signal it refreshes.</param>
    /// <param name="id">The id.</param>
    /// <param name="read">Its read.</param>
    /// <returns>The item.</returns>
    private static StatusItem _Item(ShellContributions contributions, string id, Func<StatusValue?> read) =>
        new(id, 1, read, "Sample", "Sample", contributions.SignalStatus);
}

/// <summary>The read functions of the base items before the run composed.</summary>
public sealed class BaseStatusReadsTests
{
    [Test]
    public async Task EveryReadIsNullBeforeTheComposition()
    {
        BaseStatusReads reads = new(new WebRegistrations());

        await Assert.That(reads.Activity()).IsNull();
        await Assert.That(reads.Jobs()).IsNull();
        await Assert.That(reads.Agents()).IsNull();
        await Assert.That(reads.Profile()).IsNull();
        await Assert.That(reads.Language()).IsNull();
    }

    [Test]
    public async Task BaseIdsAreKnown()
    {
        await Assert.That(BaseStatusItems.All).IsEquivalentTo(["base.activity", "base.jobs", "base.agents", "base.profile", "base.language"],
            CollectionOrdering.Matching);
        await Assert.That(BaseStatusItems.IsBase("base.jobs")).IsTrue();
        await Assert.That(BaseStatusItems.IsBase("BASE.JOBS")).IsFalse();
    }
}

/// <summary>The base items of a running sample follow jobs, agents, the profile, and the language, in English and
/// German; a plugin
/// whose status item id is taken fails to load and adds nothing.</summary>
[Category("Slow")] // Slow by design: a whole application in process.
public sealed class BaseStatusItemsRunTests
{
    [Test]
    public async Task BaseReadsFollowTheirSourcesInEnglishAndGerman()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        BaseStatusReads reads = new(sample.App.Services.GetRequiredService<WebRegistrations>());
        await _NoJobsAsync(sample);
        StatusValue idle = reads.Activity()!;
        StatusValue? noJobs = reads.Jobs();

        // One job: busy and 1 job; two: 2 jobs.
        long first = await _StartDemoAsync(sample);
        StatusValue busy = reads.Activity()!;
        StatusValue oneJob = reads.Jobs()!;
        long second = await _StartDemoAsync(sample);
        StatusValue twoJobs = reads.Jobs()!;

        // One REST client with a stated name: 1 agent, the tooltip lists it (the harness's own client counts too:
        // closed first).
        sample.Http.Dispose();
        using HttpClient client = new(new SocketsHttpHandler()) { BaseAddress = sample.App.Address };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("status-reads/1.0");
        _ = await client.GetStringAsync(new Uri("api/status", UriKind.Relative));
        StatusValue? agent = await _UntilAsync(() => reads.Agents() is { Text: "1 agent" } value ? value : null);
        StatusValue profile = reads.Profile()!;
        StatusValue language = reads.Language()!;

        // German: the same items in German.
        _ = await client.PostAsync(new Uri("api/commands/ui.language.set", UriKind.Relative), new StringContent("{\"value\":\"de\"}", Encoding.UTF8,
            "application/json"));
        StatusValue? german = await _UntilAsync(() => reads.Language() is { Text: "DE" } value ? value : null);
        StatusValue germanBusy = reads.Activity()!;
        StatusValue germanJobs = reads.Jobs()!;
        _ = await client.PostAsync(new Uri("api/commands/jobs.cancel", UriKind.Relative), new StringContent(Invariant($"{{\"id\":{first}}}"),
            Encoding.UTF8, "application/json"));
        StatusValue? germanOneJob = await _UntilAsync(() => reads.Jobs() is { Text: "1 Auftrag" } value ? value : null);
        _ = await client.PostAsync(new Uri("api/commands/jobs.cancel", UriKind.Relative), new StringContent(Invariant($"{{\"id\":{second}}}"),
            Encoding.UTF8, "application/json"));
        StatusValue? germanIdle = await _UntilAsync(() => reads.Activity() is { Text: "bereit" } value ? value : null);

        await Assert.That(idle).IsEqualTo(new StatusValue("idle", null, StatusState.Idle, "Activity: busy while a job is pending or running"));
        await Assert.That(noJobs).IsNull();
        await Assert.That(busy).IsEqualTo(new StatusValue("busy", null, StatusState.Busy, "Activity: busy while a job is pending or running"));
        await Assert.That(oneJob).IsEqualTo(new StatusValue("1 job", Icons.Jobs, StatusState.None, "Pending and running jobs"));
        await Assert.That(twoJobs.Text).IsEqualTo("2 jobs");
        await Assert.That(agent).IsNotNull();
        await Assert.That(agent!.Icon).IsEqualTo(Icons.Commands);
        await Assert.That(agent.Tooltip).IsEqualTo("Connected agents\nREST · status-reads/1.0");
        await Assert.That(profile).IsEqualTo(new StatusValue("default", Icons.Profile, StatusState.None,
            new BaseTexts().StatusProfileTip));
        await Assert.That(language).IsEqualTo(new StatusValue("EN", null, StatusState.None, "Language"));
        await Assert.That(german!.Tooltip).IsEqualTo("Sprache");
        await Assert.That(germanBusy.Text).IsEqualTo("beschäftigt");
        await Assert.That(germanJobs.Text).IsEqualTo("2 Aufträge");
        await Assert.That(germanOneJob).IsNotNull();
        await Assert.That(germanIdle!.State).IsEqualTo(StatusState.Idle);
    }

    [Test]
    public async Task AgentsOverTheListedRowsAreCountedAndNamedAsUnlisted()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(null, null, null, "--set", "agent.clientsListed=1");
        await sample.AcceptLicensesAsync();
        BaseStatusReads reads = new(sample.App.Services.GetRequiredService<WebRegistrations>());

        // The harness's own connection closed first; then the first client is the listed one, and a second connection
        // is served
        // but not listed.
        sample.Http.Dispose();
        _ = await _UntilAsync(() => reads.Agents() is null ? "none" : null);
        using HttpClient first = new(new SocketsHttpHandler()) { BaseAddress = sample.App.Address };
        first.DefaultRequestHeaders.UserAgent.ParseAdd("first/1.0");
        _ = await first.GetStringAsync(new Uri("api/status", UriKind.Relative));
        using HttpClient second = new(new SocketsHttpHandler()) { BaseAddress = sample.App.Address };
        second.DefaultRequestHeaders.UserAgent.ParseAdd("second/1.0");
        _ = await second.GetStringAsync(new Uri("api/status", UriKind.Relative));
        StatusValue? agents = await _UntilAsync(() => reads.Agents() is { Text: "2 agents" } value ? value : null);
        string[] lines = agents?.Tooltip?.Split('\n') ?? [];

        await Assert.That(agents).IsNotNull().Because(reads.Agents()?.ToString() ?? "no agents item");
        await Assert.That(lines).IsEquivalentTo(["Connected agents", "REST · first/1.0", "1 more connected agent is not listed (agent.clientsListed)"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task PluginWhoseStatusIdIsTakenFailsToLoadAndAddsNothing()
    {
        TestPluginCopy plugins = RunningSample.CopyTestPlugins("AgentTestPlugin");
        await using InProcessSample sample = await InProcessSample.StartAsync(
            static builder => _ = builder.Shell.AddStatusItem("testplugins.throwing", 400, static () => null), null, null, "--set", plugins.Set);
        await sample.AcceptLicensesAsync();
        WebRegistrations web = sample.App.Services.GetRequiredService<WebRegistrations>();
        string? reason = await _UntilAsync(() => _FailureOf(sample, "testplugins.throwingstatus"));
        (int armStatus, JsonDocument armBody) = await sample.PostCommandAsync("testplugins.throwing.arm", "{}");
        armBody.Dispose();

        await Assert.That(reason).IsNotNull();
        await Assert.That(reason!).Contains("The status item testplugins.throwing of Throwing Status Plugin is taken by Sample Application.");
        await Assert.That(web.Shell.Status.Count(static item => item.Id == "testplugins.throwing")).IsEqualTo(1);
        await Assert.That(armStatus).IsNotEqualTo(200);
    }

    /// <summary>Waits until the sample's own plugin finished its warm-up job; bounded, 20 s.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>A task.</returns>
    private static async Task _NoJobsAsync(InProcessSample sample) =>
        _ = await _UntilAsync(() => sample.Composition.Plugins.AllSettled && BaseBadges.RunningJobs(sample.Composition)
            == 0
            ? "settled"
            : null);

    /// <summary>Starts the demo job and returns its id.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The job id.</returns>
    private static async Task<long> _StartDemoAsync(InProcessSample sample)
    {
        (int status, JsonDocument body) = await sample.PostCommandAsync("sample.demo.start", "{}");
        using (body)
        {
            return status == 200
                ? body.RootElement.GetProperty("result").GetProperty("jobId").GetInt64()
                : throw new InvalidOperationException(body.RootElement.GetRawText());
        }
    }

    /// <summary>The failure reason of a plugin, or null while it has none.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="name">The plugin's unique name.</param>
    /// <returns>The reason, or null.</returns>
    private static string? _FailureOf(InProcessSample sample, string name) =>
        sample.Composition.Plugins.Rows().FirstOrDefault(row => row.Name == name) is { State: PluginState.Failed } row
            ? row.Reason
            : null;

    /// <summary>Polls a condition every 20 ms until it answers non-null; bounded, 20 s.</summary>
    /// <typeparam name="T">The answer.</typeparam>
    /// <param name="probe">The condition.</param>
    /// <returns>The answer, or default after 20 s.</returns>
    /// <remarks>Polls: the run's state changes on its own threads without an event this test can await.</remarks>
    private static async Task<T?> _UntilAsync<T>(Func<T?> probe)
        where T : class
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(20))
        {
            if (probe() is { } answer)
            {
                return answer;
            }

            await Task.Delay(20);
        }

        return null;
    }
}
