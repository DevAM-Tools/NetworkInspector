// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>The Exit control at the foot of the page rail and of the drawer: drawn as a control below a line and a gap,
/// never a page
/// entry; it asks the close question before it ends the application, it is the only exit of the shell, the keyboard
/// reaches it, it
/// stays at the foot while the pages scroll, and the rail lists the pages above it and nothing else.</summary>
/// <remarks>Contained: a headless browser and the in-process sample with its own settings folder; the run ends through
/// <c>app.exit</c> after the close question (the stop seam of the in-process sample), no process and no window.
/// Sync: the hooks of
/// NetworkInspector.BaseApp/Components/Shell/RailExit.razor (<c>data-test=rail-exit</c>), Shell.razor (<c>.ni-rail</c>,
/// <c>data-test=drawer</c>, <c>data-test=menu-collapse</c>), PageRail.razor (<c>.ni-menu-entry</c>, <c>data-page</c>,
/// <c>data-test=rail-base</c>), the close question popup (<c>data-popup-type=base.closeQuestion</c>,
/// <c>close-section</c>,
/// <c>close-nothing</c>, <c>confirm-ok</c>, <c>confirm-cancel</c>), and the tooltip element <c>#ni-tip</c> of
/// shell.js.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample per test.
public sealed class RailExitTests : JourneyTest
{
    #region Hooks

    /// <summary>The label of the Exit control of the sample: <c>Exit {display name}</c>.</summary>
    private const string _ExitLabel = "Exit Sample Application";

    /// <summary>The working pages of the sample with its plugin in rail order: Welcome and the sample's pages (its
    /// ungrouped pages, then
    /// its Demo group), then the plugin's page.</summary>
    private static readonly string[] _Working = ["welcome", "dashboard", "counter", "demo", "lists", "ten-lists", "gallery", "developer",
        "sample-plugin"];

    /// <summary>The base pages of the lower block in rail order: they end with Plugins, Settings, and About.</summary>
    private static readonly string[] _Base = ["messages", "jobs", "commands", "plugins", "settings", "about"];

    /// <summary>The facts of the Exit control as drawn: its tag, its role attribute, its <c>aria-current</c>, whether
    /// its icon is the
    /// power drawing, the width and style of the line above it, its distance to the element above against the rail's
    /// own gap, and
    /// whether it is a page entry.</summary>
    private const string _ExitFacts = """
        (button) => {
          const foot = button.parentElement;
          const style = getComputedStyle(foot);
          const above = foot.previousElementSibling.getBoundingClientRect().bottom;
          const gap = foot.getBoundingClientRect().top - above;
          const railGap = parseFloat(getComputedStyle(foot.parentElement).rowGap) || 0;
          return [button.tagName, button.getAttribute('role') ?? '', button.getAttribute('aria-current') ?? '',
            String(!!button.querySelector('svg path[d="M12 2v10"]')), String(parseFloat(style.borderTopWidth) > 0), style.borderTopStyle,
            String(gap > railGap), String(button.matches('.ni-menu-entry, [data-page]'))];
        }
        """;

    /// <summary>The shown controls of the shell whose name or command is the exit: the accessible name or text says
    /// Exit, or the
    /// app-menu node key is <c>exit</c>; each as its <c>data-test</c>, its node key, or its markup.</summary>
    private const string _ExitControls = """
        () => [...document.querySelectorAll('a[href], button, [role^=menuitem]')]
          .filter((e) => e.checkVisibility() && !e.closest('#ni-page')
            && (e.dataset.menu === 'exit' || /\bexit\b/i.test(e.getAttribute('aria-label') || e.textContent || '')))
          .map((e) => e.dataset.test || e.dataset.menu || e.outerHTML.slice(0, 120))
        """;

    /// <summary>The app-menu nodes of the whole tree, shown or not, whose key or label is the exit.</summary>
    private const string _MenuExits = """
        () => [...document.querySelectorAll('.ni-app-menu [data-menu]')]
          .filter((e) => e.dataset.menu === 'exit' || /\bexit\b/i.test(e.querySelector('.ni-menu-item-label')?.textContent ?? ''))
          .map((e) => e.dataset.menu)
        """;

    /// <summary>The page id or the <c>data-test</c> of the focused element.</summary>
    /// <returns>The value, or null.</returns>
    private Task<string?> _FocusedAsync() =>
        Page.EvaluateAsync<string?>("() => document.activeElement?.dataset?.page ?? document.activeElement?.dataset?.test ?? null");

    /// <summary>Presses a key up to three times until the focused element is <paramref name="target"/> and records each
    /// stop.</summary>
    /// <param name="key">The key, for example <c>Tab</c>.</param>
    /// <param name="target">The page id or <c>data-test</c> to reach.</param>
    /// <returns>The focused elements after each press.</returns>
    private async Task<IReadOnlyList<string>> _WalkAsync(string key, string target)
    {
        List<string> stops = [];
        for (int i = 0; i < 3 && (stops.Count == 0 || stops[^1] != target); i++)
        {
            await Page.Keyboard.PressAsync(key);
            stops.Add(await _FocusedAsync() ?? string.Empty);
        }

        return stops;
    }

    #endregion

    [Test, Property("Card", "TEST-UI-RAIL-EXIT")]
    public async Task FootControlAsksTheCloseQuestionAndEndsTheRunAndEndsTheDrawer()
    {
        // The sample with the demo job running, at 1920 × 1080 with the rail collapsed (its default).
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        using JsonDocument started = JsonDocument.Parse(await Shells.RunAsync(sample, "sample.demo.start"));
        long job = started.RootElement.GetProperty("jobId").GetInt64();
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator exit = Shells.RailExit(Page);
        await Assertions.Expect(exit).ToBeVisibleAsync();
        string? collapsed = await Page.Locator(".ni-shell").GetAttributeAsync("data-menu-collapsed");

        // The last control of the rail: a button with the power icon below a line and a gap, no current mark, named for
        // the
        // assistive technology as a button and not a link; its tooltip is the label.
        IReadOnlyList<string> controls = await Shells.RailControlsAsync(Page);
        string[] facts = await exit.EvaluateAsync<string[]>(_ExitFacts);
        int asButton = await Page.Locator(".ni-rail").GetByRole(AriaRole.Button, new() { Name = _ExitLabel, Exact = true })
            .CountAsync();
        int asLink = await Page.Locator(".ni-rail").GetByRole(AriaRole.Link, new() { Name = _ExitLabel, Exact = true })
            .CountAsync();
        ILocator tip = Page.Locator("#ni-tip");
        await exit.HoverAsync();
        await Assertions.Expect(tip).ToHaveTextAsync(new Regex("^" + Regex.Escape(_ExitLabel) + "\n"));
        await ShotAsync(Page, "shell-1920-rail-exit-collapsed");

        // Expanded, the control shows the label.
        await Shells.ExpandRailAsync(sample, Page);
        await Assertions.Expect(exit).ToHaveTextAsync(_ExitLabel);

        // A press asks the close question with the running job; Keep open leaves the run going.
        ILocator question = Page.Locator("[data-popup-type='base.closeQuestion']");
        await exit.ClickAsync();
        await Assertions.Expect(question.Locator("[data-test=close-section][data-kind='jobs']")).ToContainTextAsync("1 running job");
        await question.Locator("[data-test=confirm-cancel]").ClickAsync();
        await Assertions.Expect(question).ToHaveCountAsync(0);
        bool runningAfterCancel = !sample.Run.IsCompleted;

        // At 390 × 844 the drawer ends with the same control below the pages.
        await Page.SetViewportSizeAsync(390, 844);
        await Shells.AppMenuButton(Page).ClickAsync();
        ILocator drawer = Page.Locator("[data-test=drawer]");
        ILocator drawerExit = drawer.Locator("[data-test=rail-exit]");
        await Assertions.Expect(drawerExit).ToBeVisibleAsync();
        bool drawerEnds = await drawer.EvaluateAsync<bool>("""
            (drawer) => {
              const controls = [...drawer.querySelectorAll('a[href], button')].filter((e) => e.checkVisibility());
              const pages = [...drawer.querySelectorAll('.ni-menu-entry')].filter((e) => e.checkVisibility());
              const exit = drawer.querySelector('[data-test=rail-exit]');
              // The pages may scroll below the fold: the Exit control stands below the box that holds them, after the last page.
              const box = exit.parentElement.previousElementSibling;
              return controls[controls.length - 1] === exit && box.contains(pages[pages.length - 1])
                && exit.getBoundingClientRect().top >= box.getBoundingClientRect().bottom;
            }
            """);
        string drawerLabel = (await drawerExit.InnerTextAsync()).Trim();
        await ShotAsync(Page, "shell-390-drawer-exit");
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(drawer).ToHaveCountAsync(0);
        await Page.SetViewportSizeAsync(1920, 1080);

        // With the job ended and nothing else affected (counter at 0, the harness's REST connection closed), a press
        // still asks.
        _ = await Shells.RunAsync(sample, "jobs.cancel", Invariant($"{{\"id\":{job}}}"));
        await Shells.WaitSamplePluginStartedAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.counter.reset", "{}");
        sample.CloseConnections();
        await Assertions.Expect(Page.Locator("[data-status='base.agents']")).ToHaveCountAsync(0);
        await exit.ClickAsync();
        await Assertions.Expect(question.Locator("[data-test=close-nothing]")).ToBeVisibleAsync();
        int sectionsWhenNothing = await question.Locator("[data-test=close-section]").CountAsync();
        await question.Locator("[data-test=confirm-cancel]").ClickAsync();
        await Assertions.Expect(question).ToHaveCountAsync(0);

        // Pressing again and confirming ends the run with exit code 0.
        await exit.ClickAsync();
        await question.Locator("[data-test=confirm-ok]").ClickAsync();
        int code = await sample.WaitForExitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(collapsed).IsEqualTo("true");
        await Assert.That(controls.Count).IsGreaterThan(0);
        await Assert.That(controls[^1]).IsEqualTo("rail-exit");
        await Assert.That(facts).IsEquivalentTo(["BUTTON", "", "", "true", "true", "solid", "true", "false"], CollectionOrdering.Matching);
        await Assert.That(asButton).IsEqualTo(1);
        await Assert.That(asLink).IsEqualTo(0);
        await Assert.That(runningAfterCancel).IsTrue();
        await Assert.That(drawerEnds).IsTrue();
        await Assert.That(drawerLabel).IsEqualTo(_ExitLabel);
        await Assert.That(sectionsWhenNothing).IsEqualTo(0);
        await Assert.That(code).IsEqualTo(0);
    }

    [Test, Property("Card", "TEST-UI-RAIL-EXIT-ONLY")]
    public async Task OneExitInEveryBandKeyboardReachesItAndItStaysAtTheFootWhileThePagesScroll()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Assertions.Expect(Shells.RailExit(Page)).ToBeVisibleAsync();

        // 1920: every shown exit of the shell with the app menu open, and every node of its tree; Tab from the last
        // page entry
        // reaches the Exit control (past the collapse button, the one stop between them), Shift+Tab returns.
        await Shells.AppMenuButton(Page).ClickAsync();
        await Assertions.Expect(Shells.AppMenuNode(Page, "profiles")).ToBeVisibleAsync();
        string[] wideExits = await Page.EvaluateAsync<string[]>(_ExitControls);
        string[] wideMenu = await Page.EvaluateAsync<string[]>(_MenuExits);
        await Page.Locator(".ni-page-area").FocusAsync();
        await Shells.Entry(Page, "about").FocusAsync();
        IReadOnlyList<string> wideTab = await _WalkAsync("Tab", "rail-exit");
        IReadOnlyList<string> wideBack = await _WalkAsync("Shift+Tab", "about");

        // 390: the drawer holds the one exit at its foot; Tab from its last page entry reaches it, Shift+Tab returns.
        await Page.SetViewportSizeAsync(390, 844);
        await Shells.AppMenuButton(Page).ClickAsync();
        ILocator drawer = Page.Locator("[data-test=drawer]");
        await Assertions.Expect(drawer.Locator("[data-test=rail-exit]")).ToBeVisibleAsync();
        string[] phoneExits = await Page.EvaluateAsync<string[]>(_ExitControls);
        string[] phoneMenu = await Page.EvaluateAsync<string[]>(_MenuExits);
        await drawer.Locator(".ni-menu-entry[data-page='about']").FocusAsync();
        IReadOnlyList<string> phoneTab = await _WalkAsync("Tab", "rail-exit");
        IReadOnlyList<string> phoneBack = await _WalkAsync("Shift+Tab", "about");
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(drawer).ToHaveCountAsync(0);

        // 1280 × 400 with a page added while running: the pages scroll in their box and the Exit control stays whole at
        // the foot.
        await Page.SetViewportSizeAsync(1280, 400);
        _ = await Shells.RunAsync(sample, "sample.page.add", "{\"id\":\"counter-2\",\"title\":\"Counter 2\"}");
        await Assertions.Expect(Shells.Entry(Page, "counter-2")).ToHaveCountAsync(1);
        ILocator exit = Shells.RailExit(Page);
        float before = (await exit.BoundingBoxAsync())!.Y;
        int scrolled = await Page.Locator(".ni-rail .ni-menu-entries:not(.ni-rail-base)").EvaluateAsync<int>(
            "box => { box.scrollTop = box.scrollHeight; return box.scrollTop; }");
        await Assertions.Expect(exit).ToBeInViewportAsync(new() { Ratio = 1 });
        float after = (await exit.BoundingBoxAsync())!.Y;
        bool atFoot = await exit.EvaluateAsync<bool>("""
            (button) => {
              const rail = button.closest('.ni-rail').getBoundingClientRect();
              const box = button.getBoundingClientRect();
              return box.bottom <= rail.bottom && box.bottom <= window.innerHeight;
            }
            """);
        await ShotAsync(Page, "shell-1280x400-rail-exit");

        await Assert.That(wideExits).IsEquivalentTo(["rail-exit"], CollectionOrdering.Matching);
        await Assert.That(wideMenu).IsEmpty();
        await Assert.That(wideTab).IsEquivalentTo(["menu-collapse", "rail-exit"], CollectionOrdering.Matching);
        await Assert.That(wideBack).IsEquivalentTo(["menu-collapse", "about"], CollectionOrdering.Matching);
        await Assert.That(phoneExits).IsEquivalentTo(["rail-exit"], CollectionOrdering.Matching);
        await Assert.That(phoneMenu).IsEmpty();
        await Assert.That(phoneTab).IsEquivalentTo(["rail-exit"], CollectionOrdering.Matching);
        await Assert.That(phoneBack).IsEquivalentTo(["about"], CollectionOrdering.Matching);
        await Assert.That(scrolled).IsGreaterThan(0);
        await Assert.That(after).IsEqualTo(before);
        await Assert.That(atFoot).IsTrue();
    }

    [Test]
    public async Task ExitLabelAndTooltipFollowTheWindowLanguage()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator exit = Shells.RailExit(Page);
        await Assertions.Expect(exit).ToHaveAttributeAsync("data-tip", new Regex("^" + Regex.Escape(_ExitLabel) + "\n"));

        // German: the name and tooltip (title + description) follow at once, both collapsed and expanded.
        _ = await Shells.RunAsync(sample, "ui.language.set", "{\"value\":\"de\"}");
        await Assertions.Expect(exit).ToHaveAttributeAsync("aria-label", "Sample Application beenden");
        string? germanTip = await exit.GetAttributeAsync("data-tip");
        await Shells.ExpandRailAsync(sample, Page);
        await Assertions.Expect(exit).ToHaveTextAsync("Sample Application beenden");
        string? expandedTip = await exit.GetAttributeAsync("data-tip");

        await Assert.That(germanTip).StartsWith("Sample Application beenden\n");
        await Assert.That(expandedTip).IsEqualTo(germanTip);
    }

    [Test, Property("Card", "TEST-UI-RAIL-ENTRIES")]
    public async Task RailListsThePagesThenTheExitSetApartAndAnAddedPageLandsAboveIt()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("SamplePlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        IPage other = await OpenWindowAsync(sample.Root.AbsoluteUri);
        await Shells.ExpandRailAsync(sample, Page);
        await Assertions.Expect(other.Locator(".ni-shell")).ToHaveAttributeAsync("data-menu-collapsed", "false");

        // The rail's controls after the app menu: the pages in order, then, below the collapse button, the Exit control
        // set apart (a
        // line above it); the rail holds no other part.
        IReadOnlyList<string> controls = await Shells.RailControlsAsync(Page);
        string[] parts = await Page.Locator(".ni-rail").EvaluateAsync<string[]>("""
            rail => [...rail.children].map((e) => e.className)
            """);
        string exitLine = await Shells.RailExit(Page).EvaluateAsync<string>("button => getComputedStyle(button.parentElement).borderTopStyle");
        string? current = await Shells.Entry(Page, "counter").GetAttributeAsync("aria-current");
        string badge = await Shells.Entry(Page, "sample-plugin").Locator(".ni-badge-plugin").InnerTextAsync();

        // A page added while running shows in both windows at its declared place, above the Exit control, without a
        // reload.
        await Page.EvaluateAsync("() => window.__niMarker = 1");
        _ = await Shells.RunAsync(sample, "sample.page.add", "{\"id\":\"counter-2\",\"title\":\"Counter 2\"}");
        await Assertions.Expect(Shells.Entry(Page, "counter-2")).ToBeVisibleAsync();
        await Assertions.Expect(Shells.Entry(other, "counter-2")).ToBeVisibleAsync();
        IReadOnlyList<string> afterAdd = await Shells.RailControlsAsync(other);
        float addedBottom = (await Shells.Entry(other, "counter-2").BoundingBoxAsync())!.Y;
        float exitTop = (await Shells.RailExit(other).BoundingBoxAsync())!.Y;
        int marker = await Page.EvaluateAsync<int>("() => window.__niMarker || 0");
        await ShotAsync(Page, "shell-1280-rail-entries-exit");

        await Assert.That(controls).IsEquivalentTo([.. _Working, .. _Base, "menu-collapse", "rail-exit"], CollectionOrdering.Matching);
        await Assert.That(parts).IsEquivalentTo(["ni-app-menu", "ni-menu-entries", "ni-menu-entries ni-rail-base", "ni-rail-foot", "ni-rail-exit"],
            CollectionOrdering.Matching);
        await Assert.That(exitLine).IsEqualTo("solid");
        await Assert.That(current).IsEqualTo("page");
        await Assert.That(badge).IsEqualTo("Sample plugin");
        await Assert.That(afterAdd).IsEquivalentTo(["welcome", "dashboard", "counter", "counter-2", .. _Working[3..], .. _Base, "menu-collapse", "rail-exit"],
            CollectionOrdering.Matching);
        await Assert.That(addedBottom).IsLessThan(exitTop);
        await Assert.That(marker).IsEqualTo(1);
    }
}
