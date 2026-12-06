// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>The app menu in the phone drawer is one node, Menu, above the heading Pages and the pages: Menu opens
/// closed each time
/// the drawer opens, it unfolds one level at a time (a branch shows only its direct children, one branch per level is
/// open), focus
/// stays in the tree when the focused branch goes away, and the keyboard opens and closes the nodes like a tap and
/// walks on into the
/// pages.</summary>
/// <remarks>Contained: a headless browser (a touch context of its own for the taps) and the in-process sample with the
/// sample plugin
/// and its own settings folder.
/// Sync: the node keys of NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs, the hooks of
/// AppMenu.razor (data-menu, the Menu node <c>data-menu=menu</c>, aria-expanded), the drawer of Shell.razor
/// (data-test=drawer, the
/// heading Pages), RailExit.razor (data-test=rail-exit), and the inline toggle, the page walk, and the focus keeper of
/// wwwroot/shell.js
/// (initMenu).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample with a plugin.
public sealed class DrawerMenuNodeTests : JourneyTest
{
    #region Helpers

    /// <summary>The key of the drawer's Menu node.</summary>
    private const string _Menu = Shells.DrawerMenuKey;

    /// <summary>The key of the branch Sample.</summary>
    private const string _Sample = "app/sample";

    /// <summary>The key of the live branch Sample ▸ Counters.</summary>
    private const string _Counters = "app/sample/counters";

    /// <summary>The key of the entry Sample ▸ New counter.</summary>
    private const string _NewCounter = "app/sample/new counter";

    /// <summary>The top level of the app menu in order: the application's branch, the plugin's, Profiles,
    /// Help.</summary>
    private static readonly string[] _TopLevel = [_Sample, "plugin/sample.plugin", "profiles", "help"];

    /// <summary>The shown nodes of the drawer's app menu in document order as <c>[key, label, aria-expanded]</c> (the
    /// last is empty
    /// for a leaf).</summary>
    private const string _ShownScript = """
        (drawer) => [...drawer.querySelectorAll('.ni-app-menu [data-menu]')].filter((e) => e.checkVisibility())
          .map((e) => [e.dataset.menu, e.querySelector('.ni-menu-item-label')?.textContent.trim() ?? '', e.getAttribute('aria-expanded') ?? ''])
        """;

    /// <summary>The layout of the drawer around the heading Pages, as four texts: the app-menu node keys after the
    /// heading and the
    /// shown page ids after it (each joined by <c>|</c>), whether the heading stands below the Menu node, and whether
    /// the drawer's last
    /// control is the Exit control below the box of the pages.</summary>
    private const string _LayoutScript = """
        (drawer) => {
          const heading = [...drawer.querySelectorAll('h2')].find((e) => e.textContent.trim() === 'Pages');
          const after = (e) => !!(heading.compareDocumentPosition(e) & Node.DOCUMENT_POSITION_FOLLOWING);
          const commands = [...drawer.querySelectorAll('[data-menu]')].filter(after).map((e) => e.dataset.menu);
          const pages = [...drawer.querySelectorAll('.ni-menu-entry')].filter((e) => after(e) && e.checkVisibility()).map((e) => e.dataset.page);
          const menu = drawer.querySelector('[data-menu="menu"]');
          const controls = [...drawer.querySelectorAll('a[href], button')].filter((e) => e.checkVisibility());
          const exit = drawer.querySelector('[data-test=rail-exit]');
          const last = [...drawer.querySelectorAll('.ni-menu-entry')].at(-1);
          // The pages may scroll below the fold: the Exit control stands below the box that holds them, after the last page.
          const box = exit.parentElement.previousElementSibling;
          return [commands.join('|'), pages.join('|'), String(heading.getBoundingClientRect().top >= menu.getBoundingClientRect().bottom),
            String(controls.at(-1) === exit && box.contains(last) && exit.getBoundingClientRect().top >= box.getBoundingClientRect().bottom)];
        }
        """;

    /// <summary>Reads the shown nodes of the drawer's app menu.</summary>
    /// <param name="drawer">The drawer.</param>
    /// <returns>The nodes as <c>[key, label, aria-expanded]</c> in document order.</returns>
    private static async Task<string[][]> _ShownAsync(ILocator drawer) => await drawer.EvaluateAsync<string[][]>(
        _ShownScript);

    /// <summary>The keys of shown nodes.</summary>
    /// <param name="nodes">The nodes of <see cref="_ShownAsync"/>.</param>
    /// <returns>The keys in order.</returns>
    private static string[] _Keys(string[][] nodes) => [.. nodes.Select(static node => node[0])];

    /// <summary>The labels of the shown nodes below a node, at any depth.</summary>
    /// <param name="nodes">The nodes of <see cref="_ShownAsync"/>.</param>
    /// <param name="parent">The key of the node.</param>
    /// <returns>The labels in order.</returns>
    private static string[] _LabelsUnder(string[][] nodes, string parent) =>
        [.. nodes.Where(node => node[0].StartsWith(parent + "/", StringComparison.Ordinal)).Select(static node => node[
            1])];

    /// <summary>The shown branches that are not closed, as <c>key=aria-expanded</c>.</summary>
    /// <param name="nodes">The nodes of <see cref="_ShownAsync"/>.</param>
    /// <returns>The open (or otherwise marked) branches; empty when every shown branch reads <c>false</c>.</returns>
    private static string[] _NotClosed(string[][] nodes) =>
        [.. nodes.Where(static node => node[2].Length > 0 && node[2] != "false").Select(static node => node[0] + "=" + node[
            2])];

    /// <summary>The app-menu node key of the focused element of a page, else its page id, else its
    /// <c>data-test</c>.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The key, or null.</returns>
    private static Task<string?> _FocusedAsync(IPage page) => page.EvaluateAsync<string?>(
        "() => document.activeElement?.dataset?.menu ?? document.activeElement?.dataset?.page ?? document.activeElement?.dataset?.test ?? null");

    /// <summary>Presses a key and returns what has the focus afterwards.</summary>
    /// <param name="page">The page.</param>
    /// <param name="key">The key, for example <c>ArrowDown</c>.</param>
    /// <returns>The focused node key, page id, or <c>data-test</c>.</returns>
    private static async Task<string?> _PressAsync(IPage page, string key)
    {
        await page.Keyboard.PressAsync(key);
        return await _FocusedAsync(page);
    }

    #endregion

    [Test, Property("Card", "TEST-UI-DRAWER-MENU-NODE")]
    public async Task DrawerShowsMenuClosedAbovePagesOpensOneLevelAtATimeAndStartsClosedAgain()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("SamplePlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.counter.create", "{\"name\":\"Counter 1\",\"startValue\":0}");
        _ = await Shells.RunAsync(sample, "sample.counter.create", "{\"name\":\"Counter 2\",\"startValue\":0}");
        using JsonDocument listed = JsonDocument.Parse(await Shells.RunAsync(sample, "ui.pages"));
        string[] pageIds = [.. listed.RootElement.GetProperty("pages").EnumerateArray().Select(static page => page
            .GetProperty("id").GetString()!)];
        await using IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true, ViewportSize =
            new() { Width = 390, Height = 844 } });
        IPage phone = await touch.NewPageAsync();
        await OpenInteractiveAsync(phone, sample.Root.AbsoluteUri);
        ILocator drawer = phone.Locator("[data-test=drawer]");
        ILocator menu = drawer.Locator(Invariant($"[data-menu='{_Menu}']"));

        // The drawer opens with Menu closed and, below it, the heading Pages with every page of the rail and no
        // command.
        await Shells.AppMenuButton(phone).TapAsync();
        await Assertions.Expect(menu).ToBeVisibleAsync();
        await Assertions.Expect(drawer.GetByRole(AriaRole.Heading, new() { Name = "Pages", Exact = true }))
            .ToBeVisibleAsync();
        string[][] opened = await _ShownAsync(drawer);
        string[] layout = await drawer.EvaluateAsync<string[]>(_LayoutScript);
        await ShotAsync(phone, "shell-390-drawer-menu-closed");

        // Menu shows the top level with every branch closed; the drawer ends with the Exit control below the pages.
        await menu.TapAsync();
        await Assertions.Expect(Shells.AppMenuNode(phone, "help")).ToBeVisibleAsync();
        string[][] menuOpen = await _ShownAsync(drawer);

        // Sample shows its direct children, Counters closed and no counter entry; Counters shows the two counter
        // entries.
        await Shells.AppMenuNode(phone, _Sample).TapAsync();
        await Assertions.Expect(Shells.AppMenuNode(phone, _NewCounter)).ToBeVisibleAsync();
        string[][] sampleOpen = await _ShownAsync(drawer);
        await Shells.AppMenuNode(phone, _Counters).TapAsync();
        await Assertions.Expect(drawer.Locator(Invariant($"[data-menu^='{_Counters}/']:visible"))).ToHaveCountAsync(2);
        string[][] countersOpen = await _ShownAsync(drawer);

        // Help shows the guides and closes Sample; Sample again closes Help.
        await Shells.AppMenuNode(phone, "help").TapAsync();
        await Assertions.Expect(drawer.Locator("[data-menu^='help/']:visible").First).ToBeVisibleAsync();
        string[][] helpOpen = await _ShownAsync(drawer);
        await Shells.AppMenuNode(phone, _Sample).TapAsync();
        await Assertions.Expect(Shells.AppMenuNode(phone, _NewCounter)).ToBeVisibleAsync();
        string[][] sampleAgain = await _ShownAsync(drawer);

        // Sample ▸ New counter runs its command: the drawer closes and the option form opens.
        await Shells.AppMenuNode(phone, _NewCounter).TapAsync();
        ILocator form = phone.Locator("[data-popup-type='sample.counter.new']");
        await Assertions.Expect(form).ToBeVisibleAsync();
        await Assertions.Expect(drawer).ToHaveCountAsync(0);
        await phone.Keyboard.PressAsync("Escape");
        await Assertions.Expect(form).ToHaveCountAsync(0);

        // The next opening shows Menu closed again and nothing below it.
        await Shells.AppMenuButton(phone).TapAsync();
        await Assertions.Expect(menu).ToBeVisibleAsync();
        string[][] reopened = await _ShownAsync(drawer);

        // With Menu ▸ Sample ▸ Counters open, the sample removes both counters: Counters goes, focus moves to Sample,
        // which stays open.
        await menu.TapAsync();
        await Shells.AppMenuNode(phone, _Sample).TapAsync();
        await Shells.AppMenuNode(phone, _Counters).TapAsync();
        await Assertions.Expect(drawer.Locator(Invariant($"[data-menu^='{_Counters}/']:visible"))).ToHaveCountAsync(2);
        _ = await Shells.RunAsync(sample, "sample.counter.remove", "{\"name\":\"Counter 1\"}");
        _ = await Shells.RunAsync(sample, "sample.counter.remove", "{\"name\":\"Counter 2\"}");
        await Assertions.Expect(drawer.Locator(Invariant($"[data-menu='{_Counters}']"))).ToHaveCountAsync(0);
        await Assertions.Expect(drawer.Locator(Invariant($"[data-menu='{_Sample}']"))).ToBeFocusedAsync();
        string[][] afterRemoval = await _ShownAsync(drawer);

        await Assert.That(opened.Select(static node => string.Join("=", node))).IsEquivalentTo([_Menu + "=Menu=false"],
            CollectionOrdering.Matching);
        await Assert.That(layout[0]).IsEmpty();
        await Assert.That(layout[1].Split('|')).IsEquivalentTo(pageIds);
        await Assert.That(layout[2]).IsEqualTo("true");
        await Assert.That(layout[3]).IsEqualTo("true");
        await Assert.That(_Keys(menuOpen)).IsEquivalentTo([_Menu, .. _TopLevel], CollectionOrdering.Matching);
        await Assert.That(_NotClosed(menuOpen)).IsEquivalentTo([_Menu + "=true"], CollectionOrdering.Matching);
        await Assert.That(_LabelsUnder(sampleOpen, _Sample)).Contains("New counter").And.Contains("Reset to 0").And.Contains("Count on start")
            .And.Contains("Counters");
        await Assert.That(_Keys(sampleOpen).Where(static key => key.Count(static c => c == '/') > 2)).IsEmpty();
        await Assert.That(_NotClosed(sampleOpen)).IsEquivalentTo([_Menu + "=true", _Sample + "=true"], CollectionOrdering
            .Matching);
        await Assert.That(_LabelsUnder(countersOpen, _Counters)).IsEquivalentTo(["Counter 1", "Counter 2"], CollectionOrdering.Matching);
        await Assert.That(_NotClosed(helpOpen)).IsEquivalentTo([_Menu + "=true", "help=true"], CollectionOrdering.Matching);
        await Assert.That(_LabelsUnder(helpOpen, _Sample)).IsEmpty();
        await Assert.That(_NotClosed(sampleAgain)).IsEquivalentTo([_Menu + "=true", _Sample + "=true"], CollectionOrdering
            .Matching);
        await Assert.That(_LabelsUnder(sampleAgain, "help")).IsEmpty();
        await Assert.That(reopened.Select(static node => string.Join("=", node))).IsEquivalentTo([_Menu + "=Menu=false"],
            CollectionOrdering.Matching);
        await Assert.That(_NotClosed(afterRemoval)).IsEquivalentTo([_Menu + "=true", _Sample + "=true"], CollectionOrdering
            .Matching);
        await Assert.That(_Keys(afterRemoval)).Contains(_NewCounter);
    }

    [Test, Property("Card", "TEST-UI-DRAWER-NODE-KEYS")]
    public async Task KeyboardOpensMenuWalksItsEntriesIntoThePagesClosesItAndLeavesTheDrawer()
    {
        // The sample's own plugin loads by default: Menu holds Sample, Sample plugin, Profiles, and Help once the
        // plugins settled.
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSettledAsync(sample);
        await Page.SetViewportSizeAsync(390, 844);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator drawer = Page.Locator("[data-test=drawer]");
        ILocator menu = drawer.Locator(Invariant($"[data-menu='{_Menu}']"));

        // Enter on the app-menu button opens the drawer with the focus on Menu.
        await Shells.AppMenuButton(Page).FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        _ = await Page.WaitForFunctionAsync("() => !!document.activeElement?.closest('[data-test=drawer]')");
        string? onOpen = await _FocusedAsync(Page);

        // Enter opens Menu and moves into it; ArrowLeft closes it again; ArrowRight opens it once more.
        string? enterInto = await _PressAsync(Page, "Enter");
        string? enterExpanded = await menu.GetAttributeAsync("aria-expanded");
        string? leftBack = await _PressAsync(Page, "ArrowLeft");
        string? leftExpanded = await menu.GetAttributeAsync("aria-expanded");
        string? rightInto = await _PressAsync(Page, "ArrowRight");
        await Assertions.Expect(menu).ToHaveAttributeAsync("aria-expanded", "true");

        // ArrowDown walks Menu's entries and then the pages; ArrowUp from the first page returns to the last entry.
        List<string> walk = [rightInto ?? string.Empty];
        for (int i = 0; i < 5; i++)
        {
            walk.Add(await _PressAsync(Page, "ArrowDown") ?? string.Empty);
        }

        string? upBack = await _PressAsync(Page, "ArrowUp");
        string? upAgain = await _PressAsync(Page, "ArrowUp");

        // ArrowLeft on an entry of Menu closes the open branch, Menu; Escape closes the drawer with the focus on the
        // app-menu button.
        string? onLeft = await _PressAsync(Page, "ArrowLeft");
        string? closedExpanded = await menu.GetAttributeAsync("aria-expanded");
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(drawer).ToHaveCountAsync(0);
        await Assertions.Expect(Shells.AppMenuButton(Page)).ToBeFocusedAsync();

        await Assert.That(onOpen).IsEqualTo(_Menu);
        await Assert.That(enterInto).IsEqualTo(_Sample);
        await Assert.That(enterExpanded).IsEqualTo("true");
        await Assert.That(leftBack).IsEqualTo(_Menu);
        await Assert.That(leftExpanded).IsEqualTo("false");
        await Assert.That(walk).IsEquivalentTo([_Sample, "plugin/sample.plugin", "profiles", "help", "welcome", "dashboard"], CollectionOrdering.Matching);
        await Assert.That(upBack).IsEqualTo("welcome");
        await Assert.That(upAgain).IsEqualTo("help");
        await Assert.That(onLeft).IsEqualTo(_Menu);
        await Assert.That(closedExpanded).IsEqualTo("false");
    }
}
