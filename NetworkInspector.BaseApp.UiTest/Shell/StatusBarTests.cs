// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using BaseApplicationBuilder = NetworkInspector.BaseApp.BaseApplicationBuilder;
using BaseStatusItems = NetworkInspector.BaseApp.Components.Shell.BaseStatusItems;
using StatusItem = NetworkInspector.BaseApp.Components.Shell.StatusItem;
using StatusValue = NetworkInspector.BaseApp.Components.Shell.StatusValue;

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>The status bar shows declared information only: an item follows its source in every window, shows its
/// tooltip on hover
/// and on keyboard focus, and does nothing on a click or a key; a failing item is left out with one Error; the bar
/// stays one line
/// and drops the lowest priorities; a flood of sets repaints a bounded number of times; the base items follow their
/// sources.</summary>
/// <remarks>
/// Sync: the class names and data-* hooks of NetworkInspector.BaseApp/Components/Shell/StatusBar.razor
/// (.ni-status-row,
/// .ni-status-item, data-status, .ni-status-text), the base item ids of BaseStatusItems, the sample's item
/// <c>sample.counter</c>,
/// and the throwing item of samples/Sample.Application.TestPlugins/ShellTestPlugins.cs
/// (<c>testplugins.throwing</c>).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class StatusBarTests : JourneyTest
{
    #region Cards

    [Test, Property("Card", "TEST-UI-TOOLBAR-STATUS")]
    [NotInParallel] // Measures a one-second bound: tests beside it would stretch the measured time.
    public async Task ItemFollowsShowsItsTooltipIgnoresClicksAndAFailingItemIsLeftOut()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);

        // The sample plugin raised the counter during its start: it starts at 0 again, then 3.
        _ = await Shells.RunAsync(sample, "sample.counter.reset");
        _ = await Shells.RunAsync(sample, "sample.counter.add", "{\"amount\":3}");
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        IPage other = await OpenWindowAsync(sample.Root.AbsoluteUri);
        ILocator counter = Page.Locator("[data-status='sample.counter']");
        ILocator otherCounter = other.Locator("[data-status='sample.counter']");
        await Assertions.Expect(counter).ToHaveTextAsync("Counter 3");
        await Assertions.Expect(otherCounter).ToHaveTextAsync("Counter 3");
        await Assertions.Expect(Page.Locator("[data-status='testplugins.throwing']")).ToHaveTextAsync("Armed: no");

        // One more on the Counter page: the item follows within one second in both windows.
        await Page.Locator("[data-counter-add]").ClickAsync();
        await Assertions.Expect(counter).ToHaveTextAsync("Counter 4", new() { Timeout = 1_000 });
        await Assertions.Expect(otherCounter).ToHaveTextAsync("Counter 4", new() { Timeout = 1_000 });

        // The tooltip on hover, then on keyboard focus.
        ILocator tip = Page.Locator("#ni-tip");
        await counter.HoverAsync();
        await Assertions.Expect(tip).ToHaveTextAsync("The sample counter's value");
        await Page.Mouse.MoveAsync(1, 1);
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(tip).ToBeHiddenAsync();
        await counter.FocusAsync();
        await Assertions.Expect(tip).ToHaveTextAsync("The sample counter's value");

        // A click and Enter change nothing: no popover, the same page, no command of the window in the log.
        int uiBefore = await _UiCommandCountAsync(sample);
        await counter.ClickAsync();
        await counter.FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Page.Keyboard.PressAsync(" ");
        int popovers = await Page.Locator(".ni-popover").CountAsync();
        string? shown = await Shells.Host(Page).GetAttributeAsync("data-page");
        int uiAfter = await _UiCommandCountAsync(sample);

        // Armed, the item's value function throws: the item is left out in both windows, the others stay, one Error
        // names it.
        _ = await Shells.RunAsync(sample, "testplugins.throwing.arm");
        await Assertions.Expect(Page.Locator("[data-status='testplugins.throwing']")).ToHaveCountAsync(0);
        await Assertions.Expect(other.Locator("[data-status='testplugins.throwing']")).ToHaveCountAsync(0);
        IPage third = await OpenWindowAsync(sample.Root.AbsoluteUri);
        await Assertions.Expect(third.Locator("[data-status='sample.counter']")).ToHaveTextAsync("Counter 4");
        int thirdThrowing = await third.Locator("[data-status='testplugins.throwing']").CountAsync();
        bool counterStays = await counter.IsVisibleAsync();
        IReadOnlyList<ListedMessage> errors = [.. (await Shells.MessagesAsync(sample))
            .Where(static message => message.Type == "error" && message.Text.Contains("testplugins.throwing", StringComparison.Ordinal))];

        await Assert.That(popovers).IsEqualTo(0);
        await Assert.That(shown).IsEqualTo("counter");
        await Assert.That(uiAfter).IsEqualTo(uiBefore);
        await Assert.That(thirdThrowing).IsEqualTo(0);
        await Assert.That(counterStays).IsTrue();
        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0].Text).StartsWith("Status item testplugins.throwing failed: status item test failure");
        await Assert.That(errors[0].Source).IsEqualTo("Throwing Status Plugin");
    }

    [Test, Property("Card", "TEST-UI-STATUS-INFO-NARROW")]
    public async Task OneLineDropsTheLowestPrioritiesFirst()
    {
        // Six items of priorities 1 to 6 with long texts; the base items are hidden, so only the sample's counter
        // (priority 400)
        // outranks them and the six decide what the narrow bands keep.
        await using UiSample sample = await UiSample.StartAsync(static builder => _SixItems(builder));
        await sample.AcceptLicensesAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator bar = Page.Locator(".ni-statusbar");

        // 1920 px: all six in one line.
        await Assertions.Expect(Page.Locator("[data-status='test.p1']")).ToBeVisibleAsync();
        int wideShown = await _ShownSixAsync(Page);
        double wideHeight = (await bar.BoundingBoxAsync())!.Height;
        IReadOnlyList<string> wideCuts = await _CutsAsync(Page);

        // 744 px and 320 px: still one line of the same height; the lowest priorities leave first, priority 6 stays.
        List<(int Width, double Height, int Shown, bool P6, bool P1, IReadOnlyList<string> Cuts)> narrow = [];
        foreach ((int width, int height) in new[] { (744, 1133), (320, 568) })
        {
            await Page.SetViewportSizeAsync(width, height);
            await Assertions.Expect(Page.Locator("[data-status='test.p1']")).ToBeHiddenAsync();
            await Assertions.Expect(Page.Locator("[data-status='test.p6']")).ToBeVisibleAsync();
            await ShotAsync(Page, Invariant($"statusbar-{width}-priorities"));
            narrow.Add((width, (await bar.BoundingBoxAsync())!.Height, await _ShownSixAsync(Page),
                await Page.Locator("[data-status='test.p6']").IsVisibleAsync(), await Page.Locator("[data-status='test.p1']").IsVisibleAsync(),
                await _CutsAsync(Page)));
        }

        await Assert.That(wideShown).IsEqualTo(6);
        await Assert.That(wideCuts).IsEmpty();
        foreach ((int width, double height, int shown, bool p6, bool p1, IReadOnlyList<string> cuts) in narrow)
        {
            await Assert.That(Math.Abs(height - wideHeight)).IsLessThanOrEqualTo(1).Because(Invariant($"the bar height at {width} px"));
            await Assert.That(shown).IsLessThan(6).Because(Invariant($"the shown items at {width} px"));
            await Assert.That(p6).IsTrue().Because(Invariant($"priority 6 at {width} px"));
            await Assert.That(p1).IsFalse().Because(Invariant($"priority 1 at {width} px"));
            await Assert.That(cuts).IsEmpty().Because(Invariant($"the cut items at {width} px"));
        }
    }

    [Test, Property("Card", "TEST-UI-STATUS-INFO-RATE")]
    [NotInParallel] // Eight threads set the item as fast as they can: tests beside it would compete for the processors.
    public async Task HundredThousandSetsShowTheLastValueAfterFewRepaints()
    {
        RateItem rate = new();
        await using UiSample sample = await UiSample.StartAsync(rate.Register);
        await sample.AcceptLicensesAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator item = Page.Locator("[data-status='test.rate']");
        await Assertions.Expect(item).ToHaveTextAsync("Rate 0");

        // Every DOM change of the bar is one repaint the observer counts, with the number the item shows after it.
        await Page.EvaluateAsync(_CountRepaints);
        Stopwatch watch = Stopwatch.StartNew();
        await rate.SetFromEightThreadsAsync(RateItem.Sets);
        TimeSpan setting = watch.Elapsed;
        await Assertions.Expect(item).ToHaveTextAsync(Invariant($"Rate {RateItem.Sets}"));
        double[] seen = await Page.EvaluateAsync<double[]>("() => window.__niStatusSeen");
        bool rising = seen.Zip(seen.Skip(1)).All(static pair => pair.First <= pair.Second);

        await Assert.That(seen.Length).IsGreaterThan(0);
        await Assert.That(seen.Length).IsLessThan(100).Because(Invariant($"{seen.Length} repaints for {RateItem.Sets} sets in {setting}"));
        await Assert.That(seen[^1]).IsEqualTo(RateItem.Sets);
        await Assert.That(rising).IsTrue().Because(string.Join(", ", seen));
    }

    [Test, Property("Card", "TEST-UI-STATUS-BASE-ITEMS")]
    public async Task BaseItemsFollowJobsAgentsAndLanguageAndCanBeHidden()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator activity = Page.Locator(_Item(BaseStatusItems.Activity));
        ILocator jobs = Page.Locator(_Item(BaseStatusItems.Jobs));
        ILocator agents = Page.Locator(_Item(BaseStatusItems.Agents));

        // Idle: the harness's own REST connection (start, license accept) is an agent too: closed, the bar shows no
        // agents item.
        sample.CloseConnections();
        await Assertions.Expect(activity).ToHaveTextAsync("idle");
        await Assertions.Expect(Page.Locator(_Item(BaseStatusItems.Profile))).ToHaveTextAsync("default");
        await Assertions.Expect(Page.Locator(_Item(BaseStatusItems.Language))).ToHaveTextAsync("EN");
        await Assertions.Expect(jobs).ToHaveCountAsync(0);
        await Assertions.Expect(agents).ToHaveCountAsync(0);

        // The demo job: busy and 1 job; a second: 2 jobs; both stopped: idle and no jobs item.
        await Shells.OpenFromRailAsync(Page, "demo");
        await Page.Locator("[data-test=demo-job-start]").ClickAsync();
        await Assertions.Expect(activity).ToHaveTextAsync("busy");
        await Assertions.Expect(jobs).ToHaveTextAsync("1 job");
        await Page.Locator("[data-test=demo-job-start]").ClickAsync();
        await Assertions.Expect(jobs).ToHaveTextAsync("2 jobs");
        await Page.Locator("[data-test=demo-job-stop-all]").ClickAsync();
        await Assertions.Expect(activity).ToHaveTextAsync("idle");
        await Assertions.Expect(jobs).ToHaveCountAsync(0);

        // A REST client: 1 agent, the tooltip names it with its surface; closed, the item leaves.
        string tipText;
        using (HttpClient client = new(new SocketsHttpHandler()) { BaseAddress = sample.Root })
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd("status-bar-test/1.0");
            _ = await client.GetStringAsync("api/status");
            await Assertions.Expect(agents).ToHaveTextAsync("1 agent");
            await agents.HoverAsync();
            ILocator tip = Page.Locator("#ni-tip");
            await Assertions.Expect(tip).ToContainTextAsync("status-bar-test/1.0");
            tipText = await tip.InnerTextAsync();
        }

        await Assertions.Expect(agents).ToHaveCountAsync(0);

        // German: the language item reads DE.
        _ = await Shells.RunAsync(sample, "ui.language.set", "{\"value\":\"de\"}");
        await Assertions.Expect(Page.Locator(_Item(BaseStatusItems.Language))).ToHaveTextAsync("DE");

        // A test application that hides the language item shows none.
        await using UiSample hiding = await UiSample.StartAsync(static builder => builder.Shell.HideStatusItem(
            BaseStatusItems.Language));
        await hiding.AcceptLicensesAsync();
        await OpenInteractiveAsync(Page, hiding.Root.AbsoluteUri);
        await Assertions.Expect(Page.Locator(_Item(BaseStatusItems.Profile))).ToHaveTextAsync("default");
        int hiddenLanguage = await Page.Locator(_Item(BaseStatusItems.Language)).CountAsync();

        await Assert.That(tipText).Contains("REST · status-bar-test/1.0");
        await Assert.That(hiddenLanguage).IsEqualTo(0);
    }

    #endregion

    #region Fold

    [Test]
    public async Task TopItemWiderThanTheRowStaysAloneWithAnEllipsis()
    {
        // One item of the highest priority and 200 characters, the base items and the others below it: at 320 px it
        // stays alone,
        // inside the row, its text ending with an ellipsis.
        string text = string.Concat(Enumerable.Repeat("Wide item text ", 14)).TrimEnd();
        await using UiSample sample = await UiSample.StartAsync(builder => _ = builder.Shell.AddStatusItem("test.wide", 1000,
            () => new StatusValue(text)));
        await sample.AcceptLicensesAsync();
        await Page.SetViewportSizeAsync(320, 568);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator wide = Page.Locator("[data-status='test.wide']");
        await Assertions.Expect(wide).ToBeVisibleAsync();
        await Assertions.Expect(Page.Locator(_Item(BaseStatusItems.Activity))).ToBeHiddenAsync();
        int shown = await Page.EvaluateAsync<int>("() => [...document.querySelectorAll('.ni-status-row > [data-status]')].filter(e => e.checkVisibility()).length");
        bool cut = await wide.Locator(".ni-status-text").EvaluateAsync<bool>("e => e.scrollWidth > e.clientWidth");
        IReadOnlyList<string> cuts = await _CutsAsync(Page);

        await Assert.That(shown).IsEqualTo(1);
        await Assert.That(cut).IsTrue();
        await Assert.That(cuts).IsEmpty();
    }

    #endregion

    #region Steps

    /// <summary>The script that counts the bar's repaints: one MutationObserver callback is one rendered batch; it
    /// records the number
    /// the rate item shows after each.</summary>
    private const string _CountRepaints = """
        () => {
          window.__niStatusSeen = [];
          const bar = document.querySelector('.ni-statusbar');
          new MutationObserver(() => {
            const item = bar.querySelector("[data-status='test.rate']");
            const match = item ? /Rate (\d+)/.exec(item.textContent) : null;
            if (match) {
              window.__niStatusSeen.push(Number(match[1]));
            }
          }).observe(bar, { childList: true, subtree: true, characterData: true });
        }
        """;

    /// <summary>The selector of a status item.</summary>
    /// <param name="id">The item id.</param>
    /// <returns>The selector.</returns>
    private static string _Item(string id) => Invariant($"[data-status='{id}']");

    /// <summary>The test application of the priority card: the five base items hidden, six items of priorities 1 to 6
    /// with long
    /// texts.</summary>
    /// <param name="builder">The builder after the sample's configuration.</param>
    private static void _SixItems(BaseApplicationBuilder builder)
    {
        foreach (string id in (string[])[BaseStatusItems.Activity, BaseStatusItems.Jobs, BaseStatusItems.Agents,
            BaseStatusItems.Profile,
            BaseStatusItems.Language])
        {
            builder.Shell.HideStatusItem(id);
        }

        for (int priority = 1; priority <= 6; priority++)
        {
            StatusValue value = new(Invariant($"Priority {priority} item with a long text"));
            _ = builder.Shell.AddStatusItem(Invariant($"test.p{priority}"), priority, () => value);
        }
    }

    /// <summary>How many of the six items show.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The count.</returns>
    private static Task<int> _ShownSixAsync(IPage page) => page.EvaluateAsync<int>(
        "() => [...document.querySelectorAll(\".ni-statusbar [data-status^='test.p']\")].filter(e => e.checkVisibility()).length");

    /// <summary>The shown items that are cut without an ellipsis: their box passes the bar's row, or their text is
    /// wider than its box
    /// without <c>text-overflow: ellipsis</c>.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The ids of such items.</returns>
    private static async Task<IReadOnlyList<string>> _CutsAsync(IPage page) => await page.EvaluateAsync<string[]>("""
        () => {
          const row = document.querySelector('.ni-status-row').getBoundingClientRect();
          return [...document.querySelectorAll('.ni-status-row > [data-status]')].filter(e => e.checkVisibility()).filter(e => {
            const box = e.getBoundingClientRect();
            const text = e.querySelector('.ni-status-text');
            const passes = box.left < row.left - 0.5 || box.right > row.right + 0.5;
            const cut = text && text.scrollWidth > text.clientWidth && getComputedStyle(text).textOverflow !== 'ellipsis';
            return passes || cut;
          }).map(e => e.dataset.status);
        }
        """);

    /// <summary>The commands of origin <c>ui</c> in the command log.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The count.</returns>
    private static async Task<int> _UiCommandCountAsync(UiSample sample)
    {
        using JsonDocument log = JsonDocument.Parse(await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":1000}"));
        return log.RootElement.GetProperty("entries").EnumerateArray().Count(static entry => entry.GetProperty("origin").GetString()
            == "ui");
    }

    /// <summary>The item of the rate card: <c>Rate {n}</c> with the highest number any setter set; eight threads raise
    /// it.</summary>
    /// <remarks>Thread safety: the number is raised with a compare-and-swap loop (the highest wins, never a lower late
    /// one); the
    /// item's <see cref="StatusItem.Refresh"/> is thread-safe.</remarks>
    private sealed class RateItem
    {
        /// <summary>The sets of all threads together.</summary>
        internal const int Sets = 100_000;

        /// <summary>The setters.</summary>
        private const int _Threads = 8;

        /// <summary>The highest number set.</summary>
        private long _Value;

        /// <summary>The declared item, after <see cref="Register"/>.</summary>
        private StatusItem? _Item;

        /// <summary>Declares <c>test.rate</c> on a builder.</summary>
        /// <param name="builder">The builder after the sample's configuration.</param>
        internal void Register(BaseApplicationBuilder builder) =>
            _Item = builder.Shell.AddStatusItem("test.rate", 400, () => new StatusValue(Invariant(
                $"Rate {Interlocked.Read(ref _Value)}")));

        /// <summary>Sets the numbers 1 to <paramref name="sets"/> from eight threads at once: thread t sets t + 1, t +
        /// 9, …, each set
        /// raises the number and refreshes the item.</summary>
        /// <param name="sets">The sets of all threads together.</param>
        /// <returns>A task that ends when every thread set its numbers.</returns>
        internal async Task SetFromEightThreadsAsync(int sets)
        {
            StatusItem item = _Item ?? throw new InvalidOperationException("The rate item is not registered.");
            using Barrier start = new(_Threads);
            Task[] threads = [.. Enumerable.Range(0, _Threads).Select(thread => Task.Factory.StartNew(() =>
            {
                start.SignalAndWait();
                for (long number = thread + 1; number <= sets; number += _Threads)
                {
                    _RaiseTo(number);
                    item.Refresh();
                }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default))];
            await Task.WhenAll(threads);
        }

        /// <summary>Raises the number to <paramref name="number"/> unless it is higher already.</summary>
        /// <param name="number">The number.</param>
        private void _RaiseTo(long number)
        {
            long current = Interlocked.Read(ref _Value);
            while (current < number)
            {
                long seen = Interlocked.CompareExchange(ref _Value, number, current);
                if (seen == current)
                {
                    return;
                }

                current = seen;
            }
        }
    }

    #endregion
}
