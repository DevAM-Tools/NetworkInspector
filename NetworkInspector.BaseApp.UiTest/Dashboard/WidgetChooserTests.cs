// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Dashboard;

/// <summary>The widget chooser in the dashboard's top row: one control at every width with the widgets icon and the
/// shown and total
/// count, whose list names every widget with its colour, its title, and whether it shows, and brings the chosen one
/// into view.</summary>
/// <remarks>
/// Sync: the hooks of Dashboard/DashboardPage.razor (<c>data-test=dash-chooser</c>, the popover <c>dash-chooser</c>,
/// the entries'
/// <c>data-widget-id</c> and <c>data-shown</c>).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample per test.
public sealed class WidgetChooserTests : JourneyTest
{
    /// <summary>The chooser's selector.</summary>
    private const string _Chooser = "[data-test=dash-chooser]";

    /// <summary>The selector of the chooser list's entries.</summary>
    private const string _Entries = "[data-popover=dash-chooser] [role=menuitem]";

    /// <summary>The classes and hooks of an overflow strip and of a phone switcher beside the chooser; none may show at
    /// any width.</summary>
    private const string _OldControls = ".ni-dash-strip, .ni-dash-switch, [data-test=dash-strip], [data-test=dash-switch]";

    #region Every width

    [Test, Property("Card", "TEST-WIDGET-COLUMNS")]
    public async Task ChooserListsEveryWidgetWithItsColourAtEveryWidth()
    {
        // Four widgets with four colours.
        await using UiSample sample = await Shells.StartAcceptedAsync();
        foreach (long widget in new[] { DashboardJourneys.A, DashboardJourneys.B, DashboardJourneys.C, DashboardJourneys
            .D })
        {
            _ = await Shells.RunAsync(sample, "widget.setColor", Invariant($"{{\"widget\":{widget},\"color\":{widget}}}"));
        }

        ILocator chooser = Page.Locator(_Chooser);

        // 1920: all four show and the chooser reads 4/4 with its icon and tooltip.
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.A, DashboardJourneys.B, DashboardJourneys.C,
            DashboardJourneys.D);
        await Assertions.Expect(chooser).ToHaveTextAsync("4/4");
        string iconAt1920 = await _IconAsync(chooser);
        await chooser.HoverAsync();
        await Assertions.Expect(Page.Locator(".ni-tip")).ToHaveTextAsync("4 of 4 widgets shown");
        int oldAt1920 = await Page.Locator(_OldControls).CountAsync();

        // 1280 beside the expanded rail: three show, 3/4; the list names the four in column order with their colours
        // and marks the
        // three that show; choosing the fourth brings it into view.
        await Shells.ExpandRailAsync(sample, Page);
        await Page.SetViewportSizeAsync(1280, 1080);
        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.A, DashboardJourneys.B, DashboardJourneys.C);
        await Assertions.Expect(chooser).ToHaveTextAsync("3/4");
        string iconAt1280 = await _IconAsync(chooser);
        int oldAt1280 = await Page.Locator(_OldControls).CountAsync();
        await chooser.ClickAsync();
        Entry[] listAt1280 = await _EntriesAsync(Page);
        await Page.Locator(Invariant($"{_Entries}[data-widget-id='{DashboardJourneys.D}']")).ClickAsync();
        await Assertions.Expect(DashboardJourneys.Frame(Page, DashboardJourneys.D)).ToBeVisibleAsync();
        long[] afterPick = await DashboardJourneys.ColumnsAsync(Page);
        await Assertions.Expect(chooser).ToHaveTextAsync("3/4");
        await chooser.ClickAsync();
        Entry[] listAfterPick = await _EntriesAsync(Page);
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(Page.Locator("[data-popover=dash-chooser]")).ToHaveCountAsync(0);

        // 390: one shows, 1/4, the same icon and the same list; choosing C shows C.
        await Page.SetViewportSizeAsync(390, 844);
        await Assertions.Expect(Page.Locator(".ni-dash")).ToHaveAttributeAsync("data-phone", "true");
        await Assertions.Expect(chooser).ToHaveTextAsync("1/4");
        string iconAt390 = await _IconAsync(chooser);
        int oldAt390 = await Page.Locator(_OldControls).CountAsync();
        await chooser.ClickAsync();
        Entry[] listAt390 = await _EntriesAsync(Page);
        await Page.Locator(Invariant($"{_Entries}[data-widget-id='{DashboardJourneys.C}']")).ClickAsync();
        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.C);
        await Assertions.Expect(chooser).ToHaveTextAsync("1/4");
        bool sideways = await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth");

        // No widget: the chooser is disabled and says why; a press opens nothing.
        await DashboardJourneys.CloseAllAsync(sample);
        await Assertions.Expect(chooser).ToHaveAttributeAsync("aria-disabled", "true");
        await Assertions.Expect(chooser).ToHaveTextAsync("0/0");
        await chooser.HoverAsync();
        await Assertions.Expect(Page.Locator(".ni-tip")).ToHaveTextAsync("No widget on the dashboard");
        // Forced: Playwright itself refuses to press an element that says it is disabled; the press must still open
        // nothing.
        await chooser.ClickAsync(new() { Force = true });
        int popoversWhenEmpty = await Page.Locator("[data-popover=dash-chooser]").CountAsync();

        string[] titles = ["Counter", "Clock", "Counter", "Clock"];
        string[] swatches = ["ni-swatch-c1", "ni-swatch-c2", "ni-swatch-c3", "ni-swatch-c4"];
        bool[] shownAt1280 = [true, true, true, false];
        await Assert.That(iconAt1920).IsNotEmpty();
        await Assert.That(iconAt1280).IsEqualTo(iconAt1920);
        await Assert.That(iconAt390).IsEqualTo(iconAt1920);
        await Assert.That(oldAt1920 + oldAt1280 + oldAt390).IsEqualTo(0);
        await Assert.That(listAt1280.Select(static entry => entry.Id)).IsEquivalentTo(new long[] { 1, 2, 3, 4 },
            CollectionOrdering.Matching);
        await Assert.That(listAt1280.Select(static entry => entry.Title)).IsEquivalentTo(titles, CollectionOrdering
            .Matching);
        await Assert.That(listAt1280.Select(static entry => entry.Swatch)).IsEquivalentTo(swatches, CollectionOrdering
            .Matching);
        await Assert.That(listAt1280.Select(static entry => entry.Colour).Distinct().Count()).IsEqualTo(4);
        await Assert.That(listAt1280.Select(static entry => entry.Shown)).IsEquivalentTo(shownAt1280, CollectionOrdering
            .Matching);
        await Assert.That(afterPick).Contains(DashboardJourneys.D);
        await Assert.That(listAfterPick.Single(static entry => entry.Id == DashboardJourneys.D).Shown).IsTrue();
        await Assert.That(listAt390.Select(static entry => entry.Id)).IsEquivalentTo(new long[] { 1, 2, 3, 4 },
            CollectionOrdering.Matching);
        await Assert.That(listAt390.Select(static entry => entry.Swatch)).IsEquivalentTo(swatches, CollectionOrdering
            .Matching);
        await Assert.That(listAt390.Count(static entry => entry.Shown)).IsEqualTo(1);
        await Assert.That(sideways).IsFalse();
        await Assert.That(popoversWhenEmpty).IsEqualTo(0);
    }

    #endregion

    #region Many widgets

    [Test, Property("Card", "TEST-WIDGET-COLUMNS-MANY")]
    public async Task SixtyFourWidgetsScrollAndTheLastIsChosenByKeys()
    {
        // 64 widgets (the default of ui.widgets): the sample's four, then clocks and widgets with 200-character titles
        // in turn; the
        // last one has a long title.
        await using UiSample sample = await UiSample.StartAsync(LongTitleWidget.Register);
        await sample.AcceptLicensesAsync();
        for (int i = 0; i < 60; i++)
        {
            string type = i % 2 == 1
                ? LongTitleWidget.TypeId
                : "sample.clock";
            _ = await Shells.RunAsync(sample, "widget.create", Invariant($"{{\"type\":\"{type}\"}}"));
        }

        long last = (await DashboardJourneys.ReadAsync(sample))[^1].Id;
        ILocator chooser = Page.Locator(_Chooser);
        ILocator popover = Page.Locator("[data-popover=dash-chooser]");

        // 390: the count stays in the top row and the page never scrolls sideways.
        await Page.SetViewportSizeAsync(390, 844);
        await DashboardJourneys.OpenAsync(Page, sample);
        await Assertions.Expect(chooser).ToHaveTextAsync("1/64");
        bool chooserInRow = await chooser.EvaluateAsync<bool>("""
            c => { const row = c.closest('[data-test=page-top]').getBoundingClientRect(); const box = c.getBoundingClientRect();
                   return box.left >= row.left && box.right <= row.right && box.top >= row.top && box.bottom <= row.bottom
                       && box.right <= window.innerWidth && c.scrollWidth <= c.clientWidth; }
            """);
        bool sideways = await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth");

        // The list holds 64 entries and scrolls inside the window.
        await chooser.ClickAsync();
        await Assertions.Expect(Page.Locator(_Entries)).ToHaveCountAsync(64);
        await Assertions.Expect(popover).ToHaveAttributeAsync("data-placed", new Regex("^(below|above)$"));
        bool insideWindow = await popover.EvaluateAsync<bool>(
            "p => { const box = p.getBoundingClientRect(); return box.top >= 0 && box.bottom <= window.innerHeight && box.left >= 0 && box.right <= window.innerWidth; }");
        bool scrolls = await popover.EvaluateAsync<bool>("p => p.scrollHeight > p.clientHeight");

        // A long title is shortened and shows whole as a tooltip.
        ILocator longLabel = Page.Locator(Invariant($"{_Entries}[data-widget-id='{last}'] .ni-context-label"));
        await longLabel.ScrollIntoViewIfNeededAsync();
        bool cut = await longLabel.EvaluateAsync<bool>("l => l.scrollWidth > l.clientWidth");
        // The list keeps the place it was scrolled to: the popover's own scroll never re-places it (which reset its
        // scroll).
        bool stays = await longLabel.EvaluateAsync<bool>("""
            l => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(() => {
                const box = l.getBoundingClientRect(); done(box.top >= 0 && box.bottom <= window.innerHeight); })))
            """);
        await longLabel.HoverAsync();
        await Assertions.Expect(Page.Locator(".ni-tip")).ToHaveTextAsync(LongTitleWidget.Title);

        // Keys: the first entry has the focus; ArrowDown moves on, ArrowUp twice wraps to the last entry, Enter chooses
        // it.
        await Assertions.Expect(Page.Locator(Invariant($"{_Entries}[data-widget-id='{DashboardJourneys.A}']"))).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        await Assertions.Expect(Page.Locator(Invariant($"{_Entries}[data-widget-id='{DashboardJourneys.B}']"))).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("ArrowUp");
        await Page.Keyboard.PressAsync("ArrowUp");
        await Assertions.Expect(Page.Locator(Invariant($"{_Entries}[data-widget-id='{last}']"))).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Enter");
        await DashboardJourneys.ExpectColumnsAsync(Page, last);
        await Assertions.Expect(popover).ToHaveCountAsync(0);

        await Assert.That(last).IsEqualTo(64);
        await Assert.That(chooserInRow).IsTrue();
        await Assert.That(sideways).IsFalse();
        await Assert.That(insideWindow).IsTrue();
        await Assert.That(scrolls).IsTrue();
        await Assert.That(stays).IsTrue();
        await Assert.That(cut).IsTrue();
    }

    #endregion

    #region Choosing

    /// <summary>Code test of the choice of a widget that already shows: the columns keep their order and the list
    /// closes.</summary>
    [Test]
    public async Task ChoosingAShownWidgetKeepsTheColumns()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.A, DashboardJourneys.B, DashboardJourneys.C,
            DashboardJourneys.D);

        await Page.Locator(_Chooser).ClickAsync();
        await Page.Locator(Invariant($"{_Entries}[data-widget-id='{DashboardJourneys.C}']")).ClickAsync();
        await Assertions.Expect(Page.Locator("[data-popover=dash-chooser]")).ToHaveCountAsync(0);
        long[] columns = await DashboardJourneys.ColumnsAsync(Page);

        await Assert.That(columns).IsEquivalentTo(new long[] { 1, 2, 3, 4 }, CollectionOrdering.Matching);
    }

    /// <summary>Code test of the list's keys on a second opening: each opening draws a new list, whose arrow keys start
    /// again.</summary>
    [Test]
    public async Task ArrowKeysWalkTheListAfterItOpensAgain()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        ILocator chooser = Page.Locator(_Chooser);
        ILocator first = Page.Locator(Invariant($"{_Entries}[data-widget-id='{DashboardJourneys.A}']"));

        await chooser.ClickAsync();
        await Assertions.Expect(first).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(Page.Locator("[data-popover=dash-chooser]")).ToHaveCountAsync(0);
        await chooser.ClickAsync();
        await Assertions.Expect(first).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("ArrowDown");

        await Assertions.Expect(Page.Locator(Invariant($"{_Entries}[data-widget-id='{DashboardJourneys.B}']"))).ToBeFocusedAsync();
    }

    /// <summary>Code test of a detached widget in the list: it is listed with the mark <c>Detached</c>, and a widget
    /// without a colour
    /// has the neutral swatch.</summary>
    [Test]
    public async Task DetachedWidgetIsListedWithItsMark()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "widget.detach", Invariant($"{{\"widget\":{DashboardJourneys.B}}}"));
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);

        await Page.Locator(_Chooser).ClickAsync();
        Entry[] list = await _EntriesAsync(Page);

        string[] marks = ["", "Detached", "", ""];
        string[] neutral = ["", "", "", ""];
        await Assert.That(list.Select(static entry => entry.Mark)).IsEquivalentTo(marks, CollectionOrdering.Matching);
        await Assert.That(list.Select(static entry => entry.Swatch)).IsEquivalentTo(neutral, CollectionOrdering
            .Matching);
    }

    #endregion

    #region Reading the chooser

    /// <summary>One entry of the chooser's list as the person sees it.</summary>
    /// <param name="Id">The widget id.</param>
    /// <param name="Title">The title.</param>
    /// <param name="Swatch">The palette class of the colour mark (<c>ni-swatch-c3</c>), empty for the neutral
    /// swatch.</param>
    /// <param name="Colour">The computed background of the colour mark.</param>
    /// <param name="Shown">Whether the entry carries the shown mark.</param>
    /// <param name="Mark">The text of the detached mark, empty without one.</param>
    private sealed record Entry(long Id, string Title, string Swatch, string Colour, bool Shown, string Mark);

    /// <summary>Reads the open list's entries in order.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The entries.</returns>
    private static async Task<Entry[]> _EntriesAsync(IPage page)
    {
        await page.Locator(_Entries).First.WaitForAsync();
        string[][] rows = await page.Locator(_Entries).EvaluateAllAsync<string[][]>("""
            entries => entries.map(e => {
                const swatch = e.querySelector('.ni-widget-swatch');
                const palette = swatch ? [...swatch.classList].find(c => c.startsWith('ni-swatch-c')) || '' : 'missing';
                const mark = e.querySelector('[data-test=chooser-detached]');
                return [e.dataset.widgetId, e.querySelector('.ni-context-label').textContent, palette,
                    swatch ? getComputedStyle(swatch).backgroundColor : '', e.querySelector('[data-test=chooser-shown]') ? 'true' : 'false',
                    mark ? mark.textContent : ''];
            })
            """);
        return [.. rows.Select(static row => new Entry(long.Parse(row[0], CultureInfo.InvariantCulture), row[1], row[2],
            row[3], row[4] == "true", row[5]))];
    }

    /// <summary>The drawing of the chooser's icon.</summary>
    /// <param name="chooser">The chooser.</param>
    /// <returns>The outer markup of its icon, empty without one.</returns>
    private static Task<string> _IconAsync(ILocator chooser) => chooser.EvaluateAsync<string>("c => c.querySelector('svg.ni-icon')?.outerHTML ?? ''");

    #endregion
}
