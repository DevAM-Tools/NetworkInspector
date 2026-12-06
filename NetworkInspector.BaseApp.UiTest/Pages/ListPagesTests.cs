// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>A flood of 100,000 messages keeps the Messages page responsive and shows the removed note.</summary>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and a flood.
[NotInParallel] // A timing card: frame budgets and refresh rates hold only without other journeys loading the machine.
public sealed class MessagesFloodTests : JourneyTest
{
    [Test, Property("Card", "TEST-MSG-HIGH-RATE-UI")]
    public async Task FloodKeepsThePageResponsiveAndShowsTheRemovedNote()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", "messages.entries=50000", "--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "messages");
        _ = await Page.EvaluateAsync("() => { window.__renders = []; const list = document.querySelector('.ni-list');"
            + " new MutationObserver(() => window.__renders.push(performance.now())).observe(list, { attributes: true, attributeFilter: ['data-generation'] }); }");

        // The flood from four threads, while the page renders and the wheel scrolls.
        Task<JsonDocument> flood = sample.PostCommandAsync("test.messages.emit", "{\"count\":25000,\"threads\":4,\"prefix\":\"flood\"}");
        LocatorBoundingBoxResult box = (await Page.Locator(".ni-list").First.BoundingBoxAsync())!;
        await Page.Mouse.MoveAsync(box.X + 100, box.Y + 100);
        List<double> steps = [];
        while (!flood.IsCompleted)
        {
            double started = await Page.EvaluateAsync<double>("() => performance.now()");
            await Page.Mouse.WheelAsync(0, 100);
            double painted = await Page.EvaluateAsync<double>("() => new Promise((resolve) => requestAnimationFrame(() => resolve(performance.now())))");
            steps.Add(painted - started);

            // Real-time pacing the card demands: wheel steps spread over the flood.
            await Task.Delay(100);
        }

        using JsonDocument answered = await flood;
        UiSample.ThrowUnlessOk(answered);

        // The wheel steps moved the view away from the top: Home brings row 0 back before it is read.
        await Page.Locator(".ni-list").First.FocusAsync();
        await Page.Keyboard.PressAsync("Home");
        await Assertions.Expect(Page.Locator(".ni-list-row[data-index='0']")).ToContainTextAsync("flood", new() { Timeout = 1_000 });
        await ListPageJourneys.CountAsync(Page, 50_000);

        // The ring is full long before the flood ends, so the count settles first; the note follows with the last
        // refresh.
        _ = await Page.WaitForFunctionAsync("() => { const note = document.querySelector('[data-test=messages-removed]');"
            + " return note && Number(note.textContent.split(' older')[0].replaceAll(' ', '')) >= 50001; }", null, new() { Timeout = 1_000 });
        string note = await Page.Locator("[data-test=messages-removed]").InnerTextAsync();
        double[] renders = await Page.EvaluateAsync<double[]>("() => window.__renders");
        // The seen mark runs at most once per second, so the trailing mark of the trim Warning may take up to a second
        // more.
        await Assertions.Expect(Shells.Entry(Page, "messages").Locator(".ni-badge")).ToHaveCountAsync(0, new() { Timeout = 2_000 });
        int badges = await Shells.Entry(Page, "messages").Locator(".ni-badge").CountAsync();
        Match removed = Regex.Match(note, "^([0-9 ]+) older messages were removed; the list keeps the newest 50 000 \\(messages.entries\\)\\.$");
        int busiestSecond = renders.Length == 0
            ? 0
            : renders.GroupBy(static at => (long)(at / 1000)).Max(static second => second.Count());

        await Assert.That(removed.Success).IsTrue().Because(note);
        await Assert.That(long.Parse(removed.Groups[1].Value.Replace(" ", string.Empty, StringComparison.Ordinal),
            CultureInfo.InvariantCulture))
            .IsGreaterThanOrEqualTo(50_001);
        await Assert.That(busiestSecond).IsLessThanOrEqualTo(11);
        await Assert.That(steps.Count == 0 || steps.Max() <= 100).IsTrue().Because(string.Join(',', steps));
        await Assert.That(badges).IsEqualTo(0);
    }
}

/// <summary>A plugin whose hung calls reached the abandoned-call limit turns failed live in every window.</summary>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and calls that time out.
public sealed class PluginFaultsPageTests : JourneyTest
{
    [Test, Property("Card", "TEST-BASE-CALLS-PLUGINS-PAGE")]
    [NotInParallel] // Measures a short bound: tests beside it would stretch the measured time.
    public async Task HungCallsDisableThePluginLiveInEveryWindow()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("GuardedCallsPlugin", "GuardedBystanderPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", "plugins.callTimeout=1 s", "--set", "plugins.abandonedCalls=2",
            "--set", plugins.Set);
        await Page.SetViewportSizeAsync(2560, 1440);
        await ListPageJourneys.OpenAsync(Page, sample, "plugins");
        IPage other = await Context.NewPageAsync();
        await other.SetViewportSizeAsync(2560, 1440);
        await ListPageJourneys.OpenAsync(other, sample, "plugins");
        ILocator calls = Page.Locator(".ni-list-row", new() { HasText = "Guarded Calls Plugin" });
        ILocator callsOther = other.Locator(".ni-list-row", new() { HasText = "Guarded Calls Plugin" });
        ILocator bystander = Page.Locator(".ni-list-row", new() { HasText = "Guarded Bystander Plugin" });
        await Assertions.Expect(calls.Locator(".ni-entry-state")).ToHaveTextAsync("loaded", new() { Timeout = 15_000 });
        await Assertions.Expect(bystander.Locator(".ni-entry-state")).ToHaveTextAsync("loaded");

        // The fault count is a field of the plugin's details: the faulting plugin's details are open in both windows.
        // The open details
        // follow the plugin while its state and faults change.
        ILocator panel = Page.Locator("[data-test=details-panel]");
        ILocator panelOther = other.Locator("[data-test=details-panel]");
        await ListPageJourneys.OpenDetailsAsync(calls);
        await ListPageJourneys.OpenDetailsAsync(callsOther);
        using JsonDocument thrown = await sample.PostCommandAsync("test.guarded.throw", "{}");
        await Assertions.Expect(panel.Locator("dd[data-field=faults]")).ToHaveTextAsync("1");
        await Assertions.Expect(panelOther.Locator("dd[data-field=faults]")).ToHaveTextAsync("1");
        await Assertions.Expect(calls.Locator(".ni-entry-state")).ToHaveTextAsync("loaded");
        for (int call = 0; call < 3; call++)
        {
            using JsonDocument hung = await sample.PostCommandAsync("test.guarded.hang", "{}");
        }

        await Assertions.Expect(calls.Locator(".ni-entry-state")).ToHaveTextAsync("failed", new() { Timeout = 2_000 });
        await Assertions.Expect(callsOther.Locator(".ni-entry-state")).ToHaveTextAsync("failed", new() { Timeout = 2_000 });
        await Assertions.Expect(panel.Locator("dd[data-field=faults]")).ToHaveTextAsync("3");
        string faults = await panel.Locator("dd[data-field=faults]").InnerTextAsync();
        string state = await calls.Locator("[data-test=plugin-reason]").InnerTextAsync();
        string reason = await panel.Locator("dd[data-field=reason]").InnerTextAsync();
        using JsonDocument ping = await sample.PostCommandAsync("test.bystander.ping", "{}");

        // The bystander's details: no fault counted.
        await ListPageJourneys.OpenDetailsAsync(bystander);
        await Assertions.Expect(panel.Locator("dd[data-field=name]")).ToHaveTextAsync(new Regex("bystander", RegexOptions.IgnoreCase));
        string bystanderFaults = await panel.Locator("dd[data-field=faults]").InnerTextAsync();

        await Assert.That(faults.Trim()).IsEqualTo("3");
        await Assert.That(state).Contains("plugins.abandonedCalls");
        await Assert.That(reason).Contains("plugins.abandonedCalls");
        await Assert.That(ping.RootElement.GetProperty("ok").GetBoolean()).IsTrue();
        await Assert.That(bystanderFaults.Trim()).IsEqualTo("0");
        await Assert.That((await bystander.Locator(".ni-entry-state").InnerTextAsync()).Trim()).IsEqualTo("loaded");
    }
}

/// <summary>The confirm popup of a destructive action (the Dashboard's Reset layout): Cancel keeps the added widget,
/// Confirm resets,
/// the confirm button says what it does and is marked destructive visibly and in its accessible description.</summary>
/// <remarks>
/// Sync: the hooks of Dashboard/DashboardPage.razor (data-tool=dash-menu, data-test=dash-reset, data-widget-id), of
/// Components/Shared/ConfirmPopup.razor (confirm-popup, confirm-ok, confirm-cancel, ni-destructive-fill), and the texts
/// <c>BaseTexts.ResetLayoutTitle</c>, <c>ResetLayoutStatement</c>, <c>ResetLayout</c>, <c>Cancel</c>,
/// <c>DestructiveAction</c>.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class ConfirmPopupTests : JourneyTest
{
    [Test, Property("Card", "TEST-POPUP-CONFIRM")]
    public async Task ResetLayoutCancelKeepsTheAddedWidgetConfirmRemovesIt()
    {
        // The default layout plus one added clock (seeded over REST: the add control is not what this card proves).
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSettledAsync(sample);
        using JsonDocument created = await sample.PostCommandAsync("widget.create", "{\"type\":\"sample.clock\"}");
        UiSample.ThrowUnlessOk(created);
        long added = created.RootElement.GetProperty("result").GetProperty("widget").GetInt64();

        // 1920: all five columns fit, so the added widget is a column on the page (a hidden one is drawn only in the
        // chooser's list).
        await Page.SetViewportSizeAsync(1920, 900);
        await Dashboard.DashboardJourneys.OpenAsync(Page, sample);
        ILocator addedWidget = Page.Locator(Invariant($"[data-test=dashboard-page] [data-widget-id='{added}']")).First;
        await Assertions.Expect(addedWidget).ToBeAttachedAsync();

        // Reset layout, then Cancel: the popup goes and the added widget stays.
        await Page.Locator("[data-tool=dash-menu]").ClickAsync();
        await Page.Locator("[data-test=dash-reset]").ClickAsync();
        ILocator popup = Page.GetByRole(AriaRole.Dialog, new() { Name = "Reset the dashboard?" });
        await Assertions.Expect(popup).ToHaveCountAsync(1);
        await Assertions.Expect(popup.Locator("[data-test=confirm-popup]")).ToContainTextAsync(
            "Every widget returns to the application's default layout.");
        string cancelText = (await popup.Locator("[data-test=confirm-cancel]").InnerTextAsync()).Trim();
        await popup.Locator("[data-test=confirm-cancel]").ClickAsync();
        await Assertions.Expect(popup).ToHaveCountAsync(0);
        await Assertions.Expect(addedWidget).ToBeAttachedAsync();
        bool keptAfterCancel = (await Dashboard.DashboardJourneys.ReadAsync(sample)).Any(widget => widget.Id == added);

        // Reset layout again and confirm: the button says what it does and is destructive; the added widget is gone.
        await Page.Locator("[data-tool=dash-menu]").ClickAsync();
        await Page.Locator("[data-test=dash-reset]").ClickAsync();
        await Assertions.Expect(popup).ToHaveCountAsync(1);
        ILocator ok = popup.Locator("[data-test=confirm-ok]");
        string okText = (await ok.InnerTextAsync()).Trim();
        string? classes = await ok.GetAttributeAsync("class");
        string description = await ok.EvaluateAsync<string>("(button) => [...(button.getAttribute('aria-describedby') || '').split(' ')]"
            + ".map((id) => document.getElementById(id)?.textContent ?? '').join(' ')");
        await ok.ClickAsync();
        await Assertions.Expect(popup).ToHaveCountAsync(0);
        await Assertions.Expect(addedWidget).ToHaveCountAsync(0);
        IReadOnlyList<(long Id, string Type, double Share, string State)> reset = await Dashboard.DashboardJourneys
            .ReadAsync(sample);

        await Assert.That(cancelText).IsEqualTo("Cancel");
        await Assert.That(keptAfterCancel).IsTrue();
        await Assert.That(okText).IsEqualTo("Reset layout");
        await Assert.That(classes).Contains("ni-destructive");
        await Assert.That(description).Contains("This cannot be undone.");
        await Assert.That(reset.Any(widget => widget.Id == added)).IsFalse().Because(string.Join(',', reset.Select(
            static w => w.Id)));
    }
}

/// <summary>The minimal application opens each of the six base pages without application content; About shows the
/// licenses.</summary>
/// <remarks>Host effect: Contained (an application process the test owns, without a window; headless Edge).</remarks>
[Category("Slow")] // Slow by design: a browser and an application process.
[ParallelLimiter<ProcessTestLimit>] // Process test: the minimal application is its own executable.
public sealed class MinimalStartTests : JourneyTest
{
    /// <summary>The six base pages in rail order (plugins are off until the application calls
    /// <c>EnablePlugins</c>).</summary>
    private static readonly string[] _BasePages = ["welcome", "messages", "jobs", "commands", "settings", "about"];

    [Test, Property("Card", "TEST-BASE-MINIMAL-START")]
    public async Task MinimalApplicationOpensEveryBasePage()
    {
        await using RunningSample app = await RunningSample.StartAppAsync("MinimalApplicationPath", []);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, app.Root.AbsoluteUri);
        await Page.Locator("[data-test=license-accept]").ClickAsync();
        List<string> faults = [];
        List<string> headings = [];
        foreach (string id in _BasePages)
        {
            // Every page from the rail, one click each.
            await Shells.OpenFromRailAsync(Page, id);

            await Shells.ExpectShownAsync(Page, id);
            if (await Page.Locator("[data-test=page-fault]").CountAsync() > 0)
            {
                faults.Add(id);
            }

            // The heading of the page: the shown title of its top row.
            string heading = (await Page.Locator("[data-test=top-row] .ni-page-title:visible").InnerTextAsync()).Trim();
            headings.Add(Invariant($"{id}={heading}"));
        }

        // The rail holds exactly the six base pages (no Plugins); About, the last page, lists the licenses.
        IReadOnlyList<string> rail = await Shells.MenuIdsAsync(Page);
        int licenseEntries = await Page.Locator("[data-test=about-page] #licenses [data-test=license-entry]").CountAsync();

        await Assert.That(rail).IsEquivalentTo(_BasePages, CollectionOrdering.Matching);
        await Assert.That(faults).IsEmpty();
        await Assert.That(headings).IsEquivalentTo(["welcome=Welcome", "messages=Messages", "jobs=Jobs", "commands=Commands",
            "settings=Settings", "about=About"], CollectionOrdering.Matching);
        await Assert.That(licenseEntries).IsGreaterThan(0);
    }
}
