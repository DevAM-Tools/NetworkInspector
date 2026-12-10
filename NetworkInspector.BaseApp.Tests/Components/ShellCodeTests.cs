// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The per-view refresh: many signals from any thread become at most ten refreshes per second.</summary>
public sealed class RefreshCoalescerTests
{
    [Test]
    public async Task NoSignalNoRefresh()
    {
        ManualTimers time = new();
        int refreshes = 0;
        using RefreshCoalescer coalescer = new(time, () => _Count(ref refreshes));

        time.Advance(TimeSpan.FromSeconds(1));

        await Assert.That(refreshes).IsEqualTo(0);
        await Assert.That(time.Armed).IsEqualTo(0);
    }

    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public async Task SignalsBeforeTheFirstFireBecomeOneRefreshAtOnce(int signals)
    {
        ManualTimers time = new();
        int refreshes = 0;
        using RefreshCoalescer coalescer = new(time, () => _Count(ref refreshes));
        for (int i = 0; i < signals; i++)
        {
            coalescer.Signal();
        }

        time.Advance(TimeSpan.Zero);

        await Assert.That(refreshes).IsEqualTo(1);
    }

    [Test]
    public async Task ThousandSignalsInOneSecondGiveAtMostElevenRefreshes()
    {
        ManualTimers time = new();
        int refreshes = 0;
        using RefreshCoalescer coalescer = new(time, () => _Count(ref refreshes));
        for (int i = 0; i < 1000; i++)
        {
            coalescer.Signal();
            time.Advance(TimeSpan.FromMilliseconds(1));
        }

        time.Advance(TimeSpan.FromMilliseconds(100));

        await Assert.That(refreshes).IsBetween(10, 11);
        await Assert.That(time.Armed).IsEqualTo(0);
    }

    [Test]
    public async Task SignalDuringARefreshIsRefreshedOneIntervalLater()
    {
        ManualTimers time = new();
        int refreshes = 0;
        RefreshCoalescer? coalescer = null;
        coalescer = new RefreshCoalescer(time, () =>
        {
            if (Interlocked.Increment(ref refreshes) == 1)
            {
                coalescer!.Signal();
            }

            return Task.CompletedTask;
        });
        coalescer.Signal();
        time.Advance(TimeSpan.Zero);
        int afterFirst = refreshes;
        time.Advance(TimeSpan.FromMilliseconds(99));
        int beforeInterval = refreshes;
        time.Advance(TimeSpan.FromMilliseconds(1));
        coalescer.Dispose();

        await Assert.That(afterFirst).IsEqualTo(1);
        await Assert.That(beforeInterval).IsEqualTo(1);
        await Assert.That(refreshes).IsEqualTo(2);
    }

    [Test]
    public async Task EightThreadsSignallingEndWithTheLastChangeRefreshed()
    {
        ManualTimers time = new();
        int refreshes = 0;
        using RefreshCoalescer coalescer = new(time, () => _Count(ref refreshes));
        using Barrier start = new(8);
        Task[] threads = [.. Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            start.SignalAndWait();
            for (int i = 0; i < 1000; i++)
            {
                coalescer.Signal();
            }
        }))];
        await Task.WhenAll(threads);
        time.Advance(TimeSpan.FromSeconds(1));
        int afterBurst = refreshes;
        time.Advance(TimeSpan.FromSeconds(1));

        await Assert.That(afterBurst).IsEqualTo(1);
        await Assert.That(refreshes).IsEqualTo(1);
    }

    [Test]
    public async Task GoneCircuitEndsQuietlyAndOtherFailuresBecomeOneError()
    {
        ManualTimers time = new();
        RecordingSink messages = new();
        using RefreshCoalescer gone = new(time, static () => Task.FromException(new ObjectDisposedException("circuit")), 10,
            null, messages);
        using RefreshCoalescer broken = new(time, static () => Task.FromException(new InvalidOperationException("view bug")),
            10, null, messages);
        gone.Signal();
        broken.Signal();
        time.Advance(TimeSpan.Zero);

        await Assert.That(messages.Entries.Count).IsEqualTo(1);
        await Assert.That(messages.Entries.Single().Text).Contains("view bug");
    }

    [Test]
    public async Task HiddenWindowKeepsTheChangeUntilVisible()
    {
        ManualTimers time = new();
        ShellSession session = new();
        int refreshes = 0;
        using RefreshCoalescer coalescer = new(time, () => _Count(ref refreshes), 10, session);
        session.SetVisible(false);
        coalescer.Signal();
        time.Advance(TimeSpan.FromSeconds(1));
        int hidden = refreshes;
        session.SetVisible(true);
        time.Advance(TimeSpan.FromSeconds(1));

        await Assert.That(hidden).IsEqualTo(0);
        await Assert.That(refreshes).IsEqualTo(1);
    }

    /// <summary>Counts one refresh.</summary>
    /// <param name="refreshes">The counter.</param>
    /// <returns>A completed task.</returns>
    private static Task _Count(ref int refreshes)
    {
        _ = Interlocked.Increment(ref refreshes);
        return Task.CompletedTask;
    }
}

/// <summary>Deep-link queries ↔ page parameters JSON.</summary>
public sealed class PageQueryTests
{
    /// <summary>Parameters with one property of each supported type.</summary>
    /// <param name="Count">An int.</param>
    /// <param name="Size">A long.</param>
    /// <param name="Ratio">A double.</param>
    /// <param name="On">A bool.</param>
    /// <param name="Name">A string.</param>
    /// <param name="Mode">An enum.</param>
    internal sealed record AllTypes(int Count = 0, long Size = 0, double Ratio = 0, bool On = false, string? Name =
        null, MenuPlace Mode = MenuPlace.Base);

    [Test]
    public async Task EveryTypeMapsToItsJsonForm()
    {
        bool ok = PageQuery.TryToJson("p", typeof(AllTypes), "?count=-2&size=9000000000&ratio=1.5&on=true&name=a%20b&mode=Application",
            out string? json, out string? problem);

        await Assert.That(ok).IsTrue().Because(problem ?? string.Empty);
        await Assert.That(json).IsEqualTo("{\"count\":-2,\"size\":9000000000,\"ratio\":1.5,\"on\":true,\"name\":\"a b\",\"mode\":\"Application\"}");
    }

    [Test]
    [Arguments("?nope=1", "nope")]
    [Arguments("?count=x", "count")]
    [Arguments("?count=1.5", "count")]
    [Arguments("?on=yes", "on")]
    [Arguments("?count=1&count=2", "count")]
    public async Task UnknownKeyOrBadValueIsRefusedWithTheKey(string query, string key)
    {
        bool ok = PageQuery.TryToJson("counter", typeof(AllTypes), query, out _, out string? problem);

        await Assert.That(ok).IsFalse();
        await Assert.That(problem).IsEqualTo(Invariant($"Page counter: query parameter {key} is not valid."));
    }

    [Test]
    public async Task PageWithoutParametersRefusesAQueryAndTakesNone()
    {
        bool refused = PageQuery.TryToJson("about", null, "?a=1", out _, out _);
        bool empty = PageQuery.TryToJson("about", null, string.Empty, out string? json, out _);

        await Assert.That(refused).IsFalse();
        await Assert.That(empty).IsTrue();
        await Assert.That(json).IsNull();
    }

    [Test]
    public async Task RoundTrip()
    {
        string query = PageQuery.ToQuery("{\"count\":2,\"name\":\"a&b\",\"on\":false}");
        bool ok = PageQuery.TryToJson("p", typeof(AllTypes), query, out string? json, out _);

        await Assert.That(query).IsEqualTo("?count=2&name=a%26b&on=false");
        await Assert.That(ok).IsTrue();
        await Assert.That(json).IsEqualTo("{\"count\":2,\"name\":\"a\\u0026b\",\"on\":false}");
        await Assert.That(PageQuery.ToQuery(null)).IsEmpty();
    }
}

/// <summary>The menu order: Welcome; application pages; plugin pages; other base pages.</summary>
public sealed class MenuOrderTests
{
    [Test]
    public async Task WelcomeThenApplicationThenPluginThenBase()
    {
        PageDeclaration plugin = _Page("plugin-page", 0, "sample.plugin", MenuPlace.Application);
        PageDeclaration late = _Page("app-late", 200, "Sample", MenuPlace.Application);
        PageDeclaration early = _Page("app-early", 100, "Sample", MenuPlace.Application);
        PageDeclaration tie = _Page("app-tie", 100, "Sample", MenuPlace.Application);
        List<PageDeclaration> pages = [.. BasePages.All, plugin, late, early, tie];

        IReadOnlyList<PageDeclaration> sorted = MenuOrder.Sort(pages, static owner => owner == "sample.plugin");

        await Assert.That(sorted.Select(static page => page.Id)).IsEquivalentTo(
            ["welcome", "app-early", "app-tie", "app-late", "plugin-page", "messages", "jobs", "commands", "plugins", "settings", "about"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task EveryBasePageButWelcomeHasTheBaseRankAndOthersRankBelowIt()
    {
        PageDeclaration welcome = BasePages.All.Single(static page => page.Id == BasePages.WelcomeId);
        PageDeclaration application = _Page("app-page", 0, "Sample", MenuPlace.Application);
        PageDeclaration plugin = _Page("plugin-page", 0, "sample.plugin", MenuPlace.Application);
        PageDeclaration welcomeOfApplication = _Page(BasePages.WelcomeId, 0, "Sample", MenuPlace.Application);

        int[] baseRanks = [.. BasePages.All.Where(static page => page.Id != BasePages.WelcomeId).Select(static page =>
            MenuOrder.Rank(page, false))];

        await Assert.That(baseRanks.All(static rank => rank == 3)).IsTrue();
        await Assert.That(baseRanks.All(static rank => rank == MenuOrder.BaseRank)).IsTrue();
        await Assert.That(baseRanks.Length).IsEqualTo(BasePages.All.Count - 1);
        await Assert.That(MenuOrder.Rank(welcome, false)).IsEqualTo(0);
        await Assert.That(MenuOrder.Rank(application, false)).IsEqualTo(1);
        await Assert.That(MenuOrder.Rank(plugin, true)).IsEqualTo(2);
        await Assert.That(MenuOrder.Rank(welcomeOfApplication, false)).IsEqualTo(1);
    }

    [Test]
    public async Task RankWithoutPageThrows() =>
        await Assert.That(static () => MenuOrder.Rank(null!, false)).Throws<ArgumentNullException>();

    /// <summary>A page.</summary>
    /// <param name="id">The id.</param>
    /// <param name="order">The order.</param>
    /// <param name="owner">The owner.</param>
    /// <param name="place">The place.</param>
    /// <returns>The declaration.</returns>
    private static PageDeclaration _Page(string id, int order, string owner, MenuPlace place) =>
        new(id, LocalText.Fixed(id), "file", place, order, false, null, owner);
}

/// <summary>Rail groups: ungrouped pages first, one heading per group above its first page, groups by their English
/// text.</summary>
public sealed class RailGroupsTests
{
    /// <summary>The English text of a group in these tests (a fixed text resolves without a registry).</summary>
    private static readonly Func<LocalText, string> _English = static text => text.Resolve(new(), "en");

    [Test]
    public async Task UngroupedFirstThenEachGroupOnceInTheOrderOfItsFirstPage()
    {
        PageDeclaration a1 = _Page("a1", "A");
        PageDeclaration plain1 = _Page("plain1", null);
        PageDeclaration b1 = _Page("b1", "B");
        PageDeclaration a2 = _Page("a2", "A");
        PageDeclaration plain2 = _Page("plain2", null);

        IReadOnlyList<RailEntry> entries = RailGroups.Arrange([a1, plain1, b1, a2, plain2], _English);

        await Assert.That(entries.Select(_Shown)).IsEquivalentTo(["plain1", "plain2", "#A a1", "a2", "#B b1"], CollectionOrdering.Matching);
    }

    /// <summary>An entry as the rail reads it: <c>#Group id</c> on a group's first page, else the id.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The text.</returns>
    private static string _Shown(RailEntry entry) => entry.GroupKey is { } key
        ? "#" + key + " " + entry.Page.Id
        : entry.Page.Id;

    [Test]
    public async Task TwoTextsThatReadTheSameAreOneGroup()
    {
        PageDeclaration first = _Page("first", "Demo");
        PageDeclaration second = _Page("second", "Demo");

        IReadOnlyList<RailEntry> entries = RailGroups.Arrange([first, second], _English);

        await Assert.That(entries.Count(static entry => entry.Group is not null)).IsEqualTo(1);
        await Assert.That(entries[0].GroupKey).IsEqualTo("Demo");
        await Assert.That(entries[1].Group).IsNull();
    }

    [Test]
    public async Task NoPagesAndNoGroupsGiveThePagesUnchanged()
    {
        PageDeclaration only = _Page("only", null);

        IReadOnlyList<RailEntry> none = RailGroups.Arrange([], _English);
        IReadOnlyList<RailEntry> one = RailGroups.Arrange([only], _English);

        await Assert.That(none.Count).IsEqualTo(0);
        await Assert.That(one.Single()).IsEqualTo(new RailEntry(only, null, null));
    }

    [Test]
    public async Task NullArgumentsAreRefused()
    {
        await Assert.That(() => RailGroups.Arrange(null!, _English)).Throws<ArgumentNullException>();
        await Assert.That(() => RailGroups.Arrange([], null!)).Throws<ArgumentNullException>();
        await Assert.That(() => RailGroups.ArrangeByBlock(null!, _IsPlugin, _English)).Throws<ArgumentNullException>();
        await Assert.That(() => RailGroups.ArrangeByBlock([], null!, _English)).Throws<ArgumentNullException>();
        await Assert.That(() => RailGroups.ArrangeByBlock([], _IsPlugin, null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task ByBlockAnApplicationGroupComesBeforeAPluginPage()
    {
        PageDeclaration welcome = BasePages.All.Single(static page => page.Id == BasePages.WelcomeId);
        PageDeclaration counter = _Page("counter", null);
        PageDeclaration demo = _Page("demo", "Demo");
        PageDeclaration plugin = _Page("plugin-page", null, _PluginOwner);

        IReadOnlyList<RailEntry> entries = RailGroups.ArrangeByBlock([welcome, counter, demo, plugin], _IsPlugin,
            _English);

        await Assert.That(entries.Select(_Shown)).IsEquivalentTo(["welcome", "counter", "#Demo demo", "plugin-page"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ByBlockEachBlockHasItsOwnGroupsAndAGroupOfBothBlocksHeadsEach()
    {
        PageDeclaration demo = _Page("demo", "Demo");
        PageDeclaration pluginDemo = _Page("plugin-demo", "Demo", _PluginOwner);
        PageDeclaration pluginTool = _Page("plugin-tool", "Tools", _PluginOwner);
        PageDeclaration pluginPlain = _Page("plugin-plain", null, _PluginOwner);

        IReadOnlyList<RailEntry> entries = RailGroups.ArrangeByBlock([demo, pluginDemo, pluginTool, pluginPlain],
            _IsPlugin, _English);

        await Assert.That(entries.Select(_Shown)).IsEquivalentTo(["#Demo demo", "plugin-plain", "#Demo plugin-demo", "#Tools plugin-tool"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task ByBlockWithOneBlockOrNoPagesKeepsThePlainArrangement()
    {
        PageDeclaration pluginA = _Page("plugin-a", "Tools", _PluginOwner);
        PageDeclaration pluginB = _Page("plugin-b", null, _PluginOwner);
        PageDeclaration counter = _Page("counter", null);

        IReadOnlyList<RailEntry> none = RailGroups.ArrangeByBlock([], _IsPlugin, _English);
        IReadOnlyList<RailEntry> pluginsOnly = RailGroups.ArrangeByBlock([pluginA, pluginB], _IsPlugin, _English);
        IReadOnlyList<RailEntry> applicationOnly = RailGroups.ArrangeByBlock([counter], _IsPlugin, _English);

        await Assert.That(none.Count).IsEqualTo(0);
        await Assert.That(pluginsOnly.Select(_Shown)).IsEquivalentTo(["plugin-b", "#Tools plugin-a"], CollectionOrdering.Matching);
        await Assert.That(applicationOnly.Single()).IsEqualTo(new RailEntry(counter, null, null));
    }

    /// <summary>The unique name of the plugin that owns the plugin pages of these tests.</summary>
    private const string _PluginOwner = "sample.plugin";

    /// <summary>Whether an owner is the test plugin.</summary>
    private static readonly Func<string, bool> _IsPlugin = static owner => owner == _PluginOwner;

    /// <summary>A page with an optional group.</summary>
    /// <param name="id">The id.</param>
    /// <param name="group">The group's fixed text, or null.</param>
    /// <param name="owner">The owner: the application by default.</param>
    /// <returns>The declaration.</returns>
    private static PageDeclaration _Page(string id, string? group, string owner = "Sample") =>
        new(id, LocalText.Fixed(id), "file", MenuPlace.Application, 100, false, null, owner, Group: group is null
            ? null
            : LocalText.Fixed(group));
}

/// <summary>The contributions holder: copy-on-write, one Error per failed item, one Warning per unknown icon.</summary>
public sealed class ShellContributionsTests
{
    [Test]
    public async Task MarksAreTrueOnceUnderEightThreads()
    {
        ShellContributions contributions = new();
        int failedFirst = 0;
        int iconFirst = 0;
        using Barrier start = new(8);
        Task[] threads = [.. Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            start.SignalAndWait();
            for (int i = 0; i < 100; i++)
            {
                if (contributions.TryMarkFailed("item"))
                {
                    _ = Interlocked.Increment(ref failedFirst);
                }

                if (contributions.TryMarkIconWarned("no-such-icon"))
                {
                    _ = Interlocked.Increment(ref iconFirst);
                }
            }
        }))];
        await Task.WhenAll(threads);

        await Assert.That(failedFirst).IsEqualTo(1);
        await Assert.That(iconFirst).IsEqualTo(1);
        await Assert.That(contributions.IsFailed("item")).IsTrue();
        await Assert.That(contributions.IsFailed("other")).IsFalse();
    }

    [Test]
    public async Task CommitSwapIsVisibleInOrderAndRaisesChanged()
    {
        ShellContributions contributions = new();
        int changed = 0;
        contributions.Changed += (_, _) => changed++;
        ImmutableArray<StatusItem> before = contributions.Status;
        contributions.Add([_Item(contributions, "b", 10), _Item(contributions, "a", 20)], [], [], raise: false);
        contributions.Add([_Item(contributions, "c", 20)], [], [], raise: true);

        await Assert.That(before.IsEmpty).IsTrue();
        await Assert.That(contributions.Status.Select(static item => item.Id)).IsEquivalentTo(["a", "c", "b"],
            CollectionOrdering.Matching);
        await Assert.That(changed).IsEqualTo(1);
        await Assert.That(() => contributions.Add([_Item(contributions, "a", 1)], [], [], raise: false))
            .Throws<ArgumentException>();
    }

    /// <summary>One status item of the owner Sample that shows nothing.</summary>
    /// <param name="contributions">The holder whose signal the item refreshes.</param>
    /// <param name="id">The id.</param>
    /// <param name="priority">The priority.</param>
    /// <returns>The item.</returns>
    private static StatusItem _Item(ShellContributions contributions, string id, int priority) =>
        new(id, priority, static () => null, "Sample", "Sample", contributions.SignalStatus);
}

/// <summary>The browser callbacks: untrusted input changes nothing but what the window may already do.</summary>
public sealed class ShellCallbacksTests
{
    [Test]
    public async Task BadContextMenuRequestsChangeNothing()
    {
        (ShellCallbacks callbacks, ShellSession _, ContextMenuService menus, PopoverService _) = _Create();
        menus.Register("key", static () => [new ContextMenuEntry(LocalText.Fixed("Entry"))]);
        int changed = 0;
        menus.Changed += () => changed++;

        await callbacks.OpenContextMenu(string.Empty, 1, 1, "x");
        await callbacks.OpenContextMenu(new string('k', 10_000), 1, 1, "x");
        await callbacks.OpenContextMenu("key", double.NaN, 1, "x");
        await callbacks.OpenContextMenu("key", 1, double.PositiveInfinity, "x");
        await callbacks.OpenContextMenu("unknown", 1, 1, "x");
        int afterBad = changed;
        await callbacks.OpenContextMenu("key", 3, 4, new string('f', 10_000));

        await Assert.That(afterBad).IsEqualTo(0);
        await Assert.That(changed).IsEqualTo(1);
        await Assert.That(menus.Current!.ReturnFocusId).IsEmpty();
    }

    [Test]
    public async Task SessionCallbacksChangeTheSessionAndRaiseChangedOnce()
    {
        (ShellCallbacks callbacks, ShellSession session, ContextMenuService _, PopoverService popovers) = _Create();
        popovers.Toggle("p");
        session.SetDrawer(true);
        int changed = 0;
        session.Changed += () => changed++;

        callbacks.ClosePopover();
        int afterPopover = changed;
        callbacks.CloseDrawer();
        int afterDrawer = changed;
        callbacks.SetVisible(false);

        await Assert.That(afterPopover).IsEqualTo(1);
        await Assert.That(afterDrawer).IsEqualTo(2);
        await Assert.That(changed).IsEqualTo(3);
        await Assert.That(session.OpenPopover).IsNull();
        await Assert.That(session.DrawerOpen).IsFalse();
        await Assert.That(session.Visible).IsFalse();
    }

    [Test]
    public async Task CancelRequestedRunsTheTopPopupCancelOnceOrNothing()
    {
        (ShellCallbacks callbacks, ShellSession _, ContextMenuService _, PopoverService _) = _Create();
        await callbacks.CancelRequested();
        int cancels = 0;
        callbacks.CancelTopPopup = () =>
        {
            cancels++;
            return ValueTask.CompletedTask;
        };
        await callbacks.CancelRequested();

        await Assert.That(cancels).IsEqualTo(1);
    }

    /// <summary>The callbacks of one window.</summary>
    /// <returns>The parts.</returns>
    private static (ShellCallbacks Callbacks, ShellSession Session, ContextMenuService Menus,
        PopoverService Popovers) _Create()
    {
        ShellSession session = new();
        ContextMenuService menus = new();
        PopoverService popovers = new(session);
        return (new ShellCallbacks(session, menus, popovers, new TipSources(new RecordingSink())), session, menus,
            popovers);
    }
}

/// <summary>One popover per window.</summary>
public sealed class PopoverServiceTests
{
    [Test]
    public async Task SecondIdClosesTheFirstAndCloseRaisesChangedOnce()
    {
        PopoverService popovers = new(new ShellSession());
        popovers.Toggle("a");
        popovers.Toggle("b");
        bool aOpen = popovers.IsOpen("a");
        bool bOpen = popovers.IsOpen("b");
        int changed = 0;
        popovers.Changed += () => changed++;
        popovers.Close();
        popovers.Close();

        await Assert.That(aOpen).IsFalse();
        await Assert.That(bOpen).IsTrue();
        await Assert.That(popovers.IsOpen("b")).IsFalse();
        await Assert.That(changed).IsEqualTo(1);
    }
}

/// <summary>The copied program information: exactly the rows, never a path or a token.</summary>
public sealed class ProgramInfoTests
{
    [Test]
    public async Task CopyHoldsTheRowsAndNoPathOrToken()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments: ["--set", "access.requireToken=true"]);
        CoreComposition composition = sample.App.Composition;
        BaseTexts english = new();
        IReadOnlyList<AboutRow> rows = ProgramInfo.Rows(english, composition.Identity, StartMode.Web, composition
            .Licenses, composition.Plugins.Rows());
        string text = ProgramInfo.Build(rows);
        string token = sample.PrintedToken()!;

        await Assert.That(text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(rows.Count);
        await Assert.That(text).Contains(Invariant($"Version: {composition.Identity.Version}"));
        await Assert.That(text).Contains("Runtime: .NET");
        await Assert.That(text).DoesNotContain(token);
        await Assert.That(text).DoesNotContain(composition.SettingsFolder);
        await Assert.That(text).DoesNotContain(Environment.UserName);
        await Assert.That(text).DoesNotContain(Environment.MachineName);
        await Assert.That(text).DoesNotContain(AppContext.BaseDirectory);
    }

    [Test]
    [Category("Slow")] // Slow by design: starts the sample in process and accepts its licenses.
    public async Task TheLicenseRowNamesTheStateAndTheShortHashWithSha256Once()
    {
        // Accepted first, as About is: no window shows a page before acceptance.
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        CoreComposition composition = sample.App.Composition;
        BaseTexts english = new();

        IReadOnlyList<AboutRow> rows = ProgramInfo.Rows(english, composition.Identity, StartMode.Web, composition
            .Licenses, composition.Plugins.Rows());
        AboutRow license = rows.Single(row => row.Name == english.LicenseState);

        await Assert.That(license.Value).IsEqualTo(english.Accepted + " · " + LicenseHash.Short(composition.Licenses
            .Hash));
        await Assert.That(Regex.Count(license.Value, "sha256")).IsEqualTo(1).Because(license.Value);
    }

    [Test]
    [Category("Slow")] // Slow by design: starts the sample in process.
    public async Task RowsAreFoundByKeyAndUnknownKeyIsNull()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        CoreComposition composition = sample.App.Composition;
        BaseTexts english = new();
        IReadOnlyList<AboutRow> rows = ProgramInfo.Rows(english, composition.Identity, StartMode.Web, composition
            .Licenses, []);

        AboutRow? license = ProgramInfo.Find(rows, ProgramInfo.LicenseKey);
        AboutRow? version = ProgramInfo.Find(rows, ProgramInfo.VersionKey);
        AboutRow? unknown = ProgramInfo.Find(rows, "nothing");

        await Assert.That(license?.Name).IsEqualTo(english.LicenseState);
        await Assert.That(version?.Value).IsEqualTo(composition.Identity.Version);
        await Assert.That(unknown).IsNull();
        await Assert.That(string.Join(",", rows.Select(static row => row.Key)))
            .IsEqualTo("version,application,displayName,runtime,operatingSystem,startMode,license,plugins");
    }

    [Test]
    public async Task FindRefusesNullArguments()
    {
        await Assert.That(() => ProgramInfo.Find(null!, ProgramInfo.LicenseKey)).Throws<ArgumentNullException>();
        await Assert.That(() => ProgramInfo.Find([], null!)).Throws<ArgumentNullException>();
    }

    [Test]
    [Category("Slow")] // Slow by design: starts the sample in process.
    public async Task ThePluginsRowCountsLoadedFailedAndSkipped()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        CoreComposition composition = sample.App.Composition;
        BaseTexts english = new();
        PluginRow[] plugins = [_Plugin("Loaded One", PluginState.Loaded, null), _Plugin("Failed One", PluginState.Failed, "broken")];

        string counts = ProgramInfo.Find(ProgramInfo.Rows(english, composition.Identity, StartMode.Web, composition
            .Licenses, plugins),
            ProgramInfo.PluginsKey)!.Value; // Rows always holds the counts row

        await Assert.That(counts).IsEqualTo("1 loaded · 1 failed · 0 skipped");
    }

    [Test]
    [Category("Slow")] // Slow by design: starts the sample in process.
    public async Task EachPluginIsARowWithItsStateAndAPathFreeReasonIndentedInTheCopy()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        CoreComposition composition = sample.App.Composition;
        BaseTexts english = new();
        PluginRow[] plugins =
        [
            _Plugin("Path Plugin", PluginState.Failed, @"plugin p failed to start: cannot open C:\Users\jane\plugins\p.dll"),
            _Plugin("Quiet Plugin", PluginState.Loaded, null),
            _Plugin("Blank Plugin", PluginState.Skipped, "   "),
        ];

        IReadOnlyList<AboutRow> rows = ProgramInfo.Rows(english, composition.Identity, StartMode.Web, composition
            .Licenses, plugins);
        AboutRow[] pluginRows = [.. rows.Where(static row => row.Key == ProgramInfo.PluginKey)];
        string text = ProgramInfo.Build(rows);

        await Assert.That(pluginRows.Length).IsEqualTo(3);
        await Assert.That(pluginRows[0]).IsEqualTo(new AboutRow(ProgramInfo.PluginKey, "Path Plugin", "failed · plugin p failed to start: cannot open p.dll"));
        await Assert.That(pluginRows[1]).IsEqualTo(new AboutRow(ProgramInfo.PluginKey, "Quiet Plugin", "loaded"));
        await Assert.That(pluginRows[2]).IsEqualTo(new AboutRow(ProgramInfo.PluginKey, "Blank Plugin", "skipped"));
        await Assert.That(text).Contains("\n  Path Plugin: failed · plugin p failed to start: cannot open p.dll\n");
        await Assert.That(text).StartsWith(english.Version + ": ");
        await Assert.That(text).DoesNotContain("jane");
    }

    [Test]
    [Category("Slow")] // Slow by design: starts the web host in process.
    public async Task ThePrerenderedPreviewIsTheCopyTextNextToTheSentenceAndTheLicenseCard()
    {
        // Accepted first (the plugins settled, so the rows stay put): before acceptance the shell renders no page.
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        CoreComposition composition = sample.App.Composition;
        BaseTexts english = new();
        StartMode mode = sample.App.Services.GetRequiredService<WebRegistrations>().Mode;
        string expected = ProgramInfo.Build(ProgramInfo.Rows(english, composition.Identity, mode, composition.Licenses,
            composition.Plugins.Rows()));
        LicenseEntry application = AboutPage.FirstApplicationEntry(composition.Licenses.Inventory
            .Entries)!; // the sample ships one

        string html = await sample.Http.GetStringAsync(new Uri("/about", UriKind.Relative));
        Match preview = Regex.Match(html, "data-test=\"copy-preview\"[^>]*>(.*?)</pre>", RegexOptions.Singleline);

        await Assert.That(preview.Success).IsTrue();
        await Assert.That(WebUtility.HtmlDecode(preview.Groups[1].Value)).IsEqualTo(expected);
        await Assert.That(WebUtility.HtmlDecode(html)).Contains(english.NeverCopied);
        await Assert.That(WebUtility.HtmlDecode(html)).Contains(english.ApplicationLicense(application.License));
    }

    [Test]
    [Arguments("cannot open C:\\Users\\jane\\p.dll", "cannot open p.dll")]
    [Arguments("cannot open C:/Users/jane/p.dll", "cannot open p.dll")]
    [Arguments("cannot open \\\\server\\share\\jane\\p.dll", "cannot open p.dll")]
    [Arguments("cannot open //server/share/jane/p.dll", "cannot open p.dll")]
    [Arguments("cannot open \\\\?\\C:\\Users\\jane\\p.dll", "cannot open p.dll")]
    [Arguments("cannot open /home/jane/p.so", "cannot open p.so")]
    [Arguments("error:/home/jane/p.so", "error:p.so")]
    [Arguments("file '/home/jane/p.so' missing", "file 'p.so' missing")]
    [Arguments("cannot open C:\\Users\\Jane Doe\\My Plugins\\p.dll now", "cannot open p.dll now")]
    [Arguments("copy C:\\a\\x.dll to /tmp/b/y.so failed", "copy x.dll to y.so failed")]
    [Arguments("C:\\a\\x.dll D:\\b\\y.dll", "x.dll y.dll")]
    [Arguments("cannot open C:\\Users\\jane\\", "cannot open …")]
    [Arguments("cannot open C:\\a\\x.dll\nnext/line", "cannot open x.dll\nnext/line")]
    [Arguments("file:///C:/Users/jane/p.dll", "file:///p.dll")]
    public async Task WithoutPathsKeepsOnlyTheFileNameOfEveryAbsolutePath(string text, string expected)
    {
        string reduced = ProgramInfo.WithoutPaths(text);

        await Assert.That(reduced).IsEqualTo(expected);
    }

    [Test]
    [Arguments("missing setting x")]
    [Arguments("see https://example.org/a/b for help")]
    [Arguments("3/4 loaded, a/b and Users\\jane\\p.dll stay")]
    [Arguments("")]
    [Arguments("/")]
    public async Task WithoutPathsReturnsATextWithoutAbsolutePathAsItIs(string text)
    {
        string reduced = ProgramInfo.WithoutPaths(text);

        await Assert.That(ReferenceEquals(reduced, text)).IsTrue().Because(reduced);
    }

    [Test]
    public async Task WithoutPathsRefusesNull() =>
        await Assert.That(() => ProgramInfo.WithoutPaths(null!)).Throws<ArgumentNullException>();

    [Test]
    public async Task FirstApplicationEntryIsTheFirstOfItsKindOrNull()
    {
        LicenseEntry component = new(LicenseEntryKind.Component, "Lib", "1.0.0", "MIT", "Copyright (c) Lib", "MIT text", null, null);
        LicenseEntry first = new(LicenseEntryKind.Application, "App", "2.0.0", "MIT", "Copyright (c) App", "App text", null, null);
        LicenseEntry second = new(LicenseEntryKind.Application, "Other", "3.0.0", "Apache-2.0", "Copyright (c) Other", "Other text", null, null);

        LicenseEntry? none = AboutPage.FirstApplicationEntry([]);
        LicenseEntry? onlyComponent = AboutPage.FirstApplicationEntry([component]);
        LicenseEntry? found = AboutPage.FirstApplicationEntry([component, first, second]);

        await Assert.That(none).IsNull();
        await Assert.That(onlyComponent).IsNull();
        await Assert.That(found).IsSameReferenceAs(first);
        await Assert.That(() => AboutPage.FirstApplicationEntry(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>A plugin row with a UI name, a state, and a reason; every other fact fixed.</summary>
    /// <param name="uiName">The UI name.</param>
    /// <param name="state">The state.</param>
    /// <param name="reason">The reason, or null.</param>
    /// <returns>The row.</returns>
    private static PluginRow _Plugin(string uiName, PluginState state, string? reason) =>
        new(uiName, "test." + uiName.Replace(' ', '.'), "1.0.0", string.Empty, ["sample"], @"C:\plugins\p.dll", state, reason, "MIT", [], null, 0,
            PluginOrigin.Setting);
}

/// <summary>The German base texts.</summary>
public sealed class BaseTextsTests
{
    /// <summary>Members whose German word equals the English one (<c>StatusOk</c>: "ok" is the word German shows for an
    /// ok outcome too; <c>CopyTextEntry</c>: "Text" is the German word as well; <c>FilterPlaceholder</c>,
    /// <c>NarrowTool</c>: "Filter" is the German word too; <c>DriveKindCdRom</c> and <c>DriveKindRam</c>: "CD-ROM" and
    /// "RAM" are identical in both languages).</summary>
    private static readonly HashSet<string> _SameWord = new(StringComparer.Ordinal)
    {
        "PluginsTitle", "Version", "GroupPlugins", "DashboardTitle", "ColorOrange",
        "StatusOk", "CopyTextEntry", "FilterPlaceholder", "NarrowTool", "DriveKindCdRom", "DriveKindRam",
    };

    [Test]
    public async Task EveryGermanMemberDiffersFromEnglishOrIsTheSameWord()
    {
        BaseTexts english = new();
        BaseTextsGerman german = new();
        PropertyInfo[] properties = typeof(BaseTexts).GetProperties(BindingFlags.Public | BindingFlags.Instance);
        foreach (PropertyInfo property in properties.Where(static p => p.PropertyType == typeof(string)))
        {
            string en = (string)property.GetValue(english)!;
            string de = (string)property.GetValue(german)!;
            if (!_SameWord.Contains(property.Name))
            {
                await Assert.That(de).IsNotEqualTo(en).Because(property.Name);
            }
        }

        await Assert.That(german.Ended("Sample Application")).IsEqualTo("Sample Application wurde beendet.");
        await Assert.That(german.Reconnecting).IsEqualTo("Verbindung wird wiederhergestellt…");
    }
}

/// <summary>Every base text set has German for every member.</summary>
public sealed class BaseTextsCoverageTests
{
    [Test, Property("Card", "TEST-I18N-BASE-COVERAGE")]
    public async Task EveryBaseSetHasGermanForEveryMember()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        TextRegistry texts = sample.App.Composition.Texts;
        IReadOnlyList<UntranslatedText> untranslated = texts.Untranslated("de");
        string[] baseSets = [nameof(BaseTexts)];

        await Assert.That(untranslated.Where(item => baseSets.Contains(item.Set, StringComparer.Ordinal))).IsEmpty();
        await Assert.That(texts.Get<BaseTexts>("de")).IsTypeOf<BaseTextsGerman>();
    }
}
