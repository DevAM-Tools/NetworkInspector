// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>Pages get the full height between the toolbar and the status bar: the base list pages, the dashboard
/// columns, and the
/// sample's Lists and Ten lists fill it at a desktop, a notebook, and a phone viewport, also at a UI scale of 140
/// %.</summary>
/// <remarks>Collects every measurement first and asserts once at the end, so one run names every page and viewport that
/// fails.
/// Sync: the class names <c>ni-page-area</c>, <c>ni-list-frame</c>, <c>ni-list-page-list</c>, <c>ni-dash-body</c>,
/// <c>ni-statusbar</c> and the data-test
/// hooks of the sample's <c>ListsPage.razor</c> and <c>TenListsPage.razor</c>.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class FillHeightTests : JourneyTest
{
    /// <summary>The most a filling box may end above the status bar's top, or the lowest ten list above the bottom of
    /// its grid, in CSS
    /// px.</summary>
    private const double _Gap = 16;

    /// <summary>The most a list box may differ from the bottom of the page area's content box, in CSS px.</summary>
    private const double _Slot = 2;

    /// <summary>The viewports of the card: desktop, notebook, phone.</summary>
    private static readonly (int Width, int Height)[] _Viewports = [(1920, 1080), (1366, 768), (390, 844)];

    /// <summary>The base list pages whose list fills the page.</summary>
    private static readonly string[] _ListPages = ["messages", "jobs", "commands"];

    [Test, Property("Card", "TEST-UI-FILL-HEIGHT")]
    public async Task PagesListsAndColumnsFillTheHeight()
    {
        // One row in each list: a message, a finished job, and the REST calls themselves on Commands.
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"fill\",\"count\":1,\"distinct\":true}");
        _ = await Shells.RunAsync(sample, "sample.job.count", "{\"to\":1,\"stepMilliseconds\":1}");
        List<string> failures = [];

        // Every viewport with the default dashboard of four widgets; the sample's list pages only where they share the
        // page (not on
        // a phone, where the ten lists stack in one column and the page scrolls by design).
        foreach ((int width, int height) in _Viewports)
        {
            await Page.SetViewportSizeAsync(width, height);
            string at = Invariant($"{width}×{height}");
            await _CheckListPagesAsync(sample, at, true, failures);
            await _CheckDashboardAsync(sample, at + " with four widgets", failures);
            if (width >= 1366)
            {
                await _CheckTenListsAsync(sample, at, width == 1920, failures);
                await _CheckListsAsync(sample, at, failures);
            }
        }

        // One widget: the single column is as high as the body too.
        foreach (long widget in new[] { Dashboard.DashboardJourneys.B, Dashboard.DashboardJourneys.C, Dashboard
            .DashboardJourneys.D })
        {
            using JsonDocument closed = await sample.PostCommandAsync("widget.close", Invariant($"{{\"widget\":{widget}}}"), "confirm=true");
            UiSample.ThrowUnlessOk(closed);
        }

        foreach ((int width, int height) in _Viewports)
        {
            await Page.SetViewportSizeAsync(width, height);
            await _CheckDashboardAsync(sample, Invariant($"{width}×{height} with one widget"), failures);
        }

        // A larger UI scale: the base list pages still fill at the notebook viewport.
        _ = await Shells.RunAsync(sample, "ui.scale.set", "{\"value\":140}");
        await Page.SetViewportSizeAsync(1366, 768);
        await _CheckListPagesAsync(sample, "1366×768 at 140 %", false, failures);

        await Assert.That(failures).IsEmpty().Because(string.Join(" | ", failures));
    }

    [Test]
    public async Task TallWidgetBodyScrollsInsideTheWidget()
    {
        await using UiSample sample = await UiSample.StartAsync(AnchorProbeWidget.Register);
        await sample.AcceptLicensesAsync();
        using JsonDocument created = await sample.PostCommandAsync("widget.create", Invariant($"{{\"type\":\"{AnchorProbeWidget.TypeId}\",\"state\":{{}}}}"));
        UiSample.ThrowUnlessOk(created);
        await Page.SetViewportSizeAsync(1920, 1080);
        await Dashboard.DashboardJourneys.OpenAsync(Page, sample);
        ILocator probe = Dashboard.DashboardJourneys.FrameOfType(Page, AnchorProbeWidget.TypeId);
        await probe.Locator("[data-test=anchor-probe]").WaitForAsync();
        await _SettledAsync(Page);

        // The tall content scrolls in the widget body; the page area does not scroll, and the column is as high as the
        // dashboard body.
        double[] widgetBody = await probe.Locator(".ni-widget-body").EvaluateAsync<double[]>("b => [b.scrollHeight, b.clientHeight]");
        double[] area = await Page.Locator(".ni-page-area").EvaluateAsync<double[]>("a => [a.scrollHeight, a.clientHeight]");
        double column = (await _BoxAsync(probe)).Height;
        double dashBody = (await _BoxAsync(Page.Locator(".ni-dash-body"))).Height;

        await Assert.That(widgetBody[0]).IsGreaterThan(widgetBody[1]).Because(Invariant(
            $"widget body {widgetBody[0]} over {widgetBody[1]} px"));
        await Assert.That(area[0]).IsLessThanOrEqualTo(area[1] + 1).Because(Invariant($"page area {area[0]} over {area[1]} px"));
        await Assert.That(Math.Abs(column - dashBody)).IsLessThanOrEqualTo(1).Because(Invariant($"column {column} px, dashboard body {dashBody} px"));
    }

    /// <summary>Opens each base list page and books a failure when its list box (the list frame with its go-to bar)
    /// does not end at
    /// the bottom of the page area's content box (± 2 px), or, at a UI scale of 100 %, ends 16 px or more above the
    /// status bar.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="at">The viewport text of the failure lines.</param>
    /// <param name="normalText"><see langword="true"/> at a UI scale of 100 %, where the 16 px distance to the status
    /// bar holds too; at
    /// 140 % the page area's padding alone is larger.</param>
    /// <param name="failures">Receives one line per failed measurement.</param>
    /// <returns>A task.</returns>
    private async Task _CheckListPagesAsync(UiSample sample, string at, bool normalText, List<string> failures)
    {
        foreach (string id in _ListPages)
        {
            await Pages.ListPageJourneys.OpenAsync(Page, sample, id);
            await Page.Locator(".ni-list-page-list .ni-list-row").First.WaitForAsync();
            await _SettledAsync(Page);
            double bottom = _Bottom(await _BoxAsync(Page.Locator(".ni-list-page-list .ni-list-frame")));
            double missing = await _ContentBottomAsync(Page) - bottom;
            if (Math.Abs(missing) > _Slot)
            {
                failures.Add(Invariant($"{at} {id}: the list ends {missing:F1} px above the page area's content bottom"));
            }

            double above = await _StatusTopAsync(Page) - bottom;
            if (normalText && above >= _Gap)
            {
                failures.Add(Invariant($"{at} {id}: the list ends {above:F1} px above the status bar"));
            }
        }
    }

    /// <summary>Opens the dashboard and books a failure for each shown column that is not as high as the dashboard body
    /// (± 1 px).</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="at">The viewport and layout text of the failure lines.</param>
    /// <param name="failures">Receives one line per failed measurement.</param>
    /// <returns>A task.</returns>
    private async Task _CheckDashboardAsync(UiSample sample, string at, List<string> failures)
    {
        await Dashboard.DashboardJourneys.OpenAsync(Page, sample);
        await Page.Locator(".ni-dash-cols > .ni-widget").First.WaitForAsync();
        await _SettledAsync(Page);
        double body = (await _BoxAsync(Page.Locator(".ni-dash-body"))).Height;
        double[] columns = await Page.Locator(".ni-dash-cols > .ni-widget").EvaluateAllAsync<double[]>("all => all.map(c => c.getBoundingClientRect().height)");
        foreach (double column in columns)
        {
            if (Math.Abs(column - body) > 1)
            {
                failures.Add(Invariant($"{at} dashboard: a column is {column:F1} px high, the body {body:F1} px"));
            }
        }
    }

    /// <summary>Opens Ten lists and books a failure when the lists do not share the page body: the lowest list ends 16
    /// px or more
    /// above the bottom of the grid, the grid 16 px or more above the status bar, the heights differ by more than 2 px,
    /// or (at the
    /// desktop viewport) a list is lower than 120 px.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="at">The viewport text of the failure lines.</param>
    /// <param name="desktop"><see langword="true"/> at 1920 × 1080, where each list must be at least 120 px
    /// high.</param>
    /// <param name="failures">Receives one line per failed measurement.</param>
    /// <returns>A task.</returns>
    private async Task _CheckTenListsAsync(UiSample sample, string at, bool desktop, List<string> failures)
    {
        await JourneyTest.OpenInteractiveAsync(Page, new Uri(sample.Root, "ten-lists").AbsoluteUri);
        await Page.Locator("[data-test=ten-list] .ni-list").First.WaitForAsync();
        await _SettledAsync(Page);
        double[][] boxes = await Page.Locator("[data-test=ten-list]").EvaluateAllAsync<double[][]>(
            "all => all.map(l => { const box = l.getBoundingClientRect(); return [box.bottom, box.height]; })");
        LocatorBoundingBoxResult grid = await _BoxAsync(Page.Locator(".sample-ten-grid"));
        double lowest = boxes.Max(static box => box[0]);
        double tallest = boxes.Max(static box => box[1]);
        double shortest = boxes.Min(static box => box[1]);
        double gridAbove = await _StatusTopAsync(Page) - _Bottom(grid);
        if (_Bottom(grid) - lowest >= _Gap)
        {
            failures.Add(Invariant($"{at} ten lists: the lowest list ends {_Bottom(grid) - lowest:F1} px above the grid's bottom"));
        }

        if (gridAbove >= _Gap)
        {
            failures.Add(Invariant($"{at} ten lists: the grid ends {gridAbove:F1} px above the status bar"));
        }

        if (tallest - shortest > 2)
        {
            failures.Add(Invariant($"{at} ten lists: heights from {shortest:F1} to {tallest:F1} px"));
        }

        if (desktop && shortest < 120)
        {
            failures.Add(Invariant($"{at} ten lists: a list is only {shortest:F1} px high"));
        }
    }

    /// <summary>Opens the sample's Lists page and books a failure when its list does not end at the bottom of the page
    /// area's content
    /// box (± 2 px).</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="at">The viewport text of the failure lines.</param>
    /// <param name="failures">Receives one line per failed measurement.</param>
    /// <returns>A task.</returns>
    private async Task _CheckListsAsync(UiSample sample, string at, List<string> failures)
    {
        await Lists.ListJourneys.OpenAsync(Page, sample);
        await _SettledAsync(Page);
        double missing = await _ContentBottomAsync(Page) - _Bottom(await _BoxAsync(Page.Locator("[data-test=lists-list]")));
        if (Math.Abs(missing) > _Slot)
        {
            failures.Add(Invariant($"{at} lists: the list ends {missing:F1} px above the page area's content bottom"));
        }
    }

    /// <summary>The bottom of the page area's content box as the window shows it: its visible inner bottom minus its
    /// computed
    /// bottom padding, in CSS px from the top of the viewport. The padding is in rem, so it grows with the UI
    /// scale.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The bottom.</returns>
    private static Task<double> _ContentBottomAsync(IPage page) => page.Locator(".ni-page-area").EvaluateAsync<double>(
        "(area) => area.getBoundingClientRect().top + area.clientTop + area.clientHeight - parseFloat(getComputedStyle(area).paddingBottom)");

    /// <summary>Waits two animation frames, so the layout of the last render (container rules, measured columns) is
    /// applied.</summary>
    /// <param name="page">The page.</param>
    /// <returns>A task.</returns>
    private static async Task _SettledAsync(IPage page) =>
        _ = await page.EvaluateAsync("() => new Promise((resolve) => requestAnimationFrame(() => requestAnimationFrame(resolve)))");

    /// <summary>The top of the status bar, in CSS px from the top of the viewport.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The top.</returns>
    private static async Task<double> _StatusTopAsync(IPage page) => (await _BoxAsync(page.Locator(".ni-statusbar"))).Y;

    /// <summary>The box of the first element of a locator; throws when it has none (the element is not
    /// rendered).</summary>
    /// <param name="locator">The locator.</param>
    /// <returns>The box.</returns>
    /// <exception cref="InvalidOperationException">The element has no box.</exception>
    private static async Task<LocatorBoundingBoxResult> _BoxAsync(ILocator locator) =>
        await locator.First.BoundingBoxAsync()
            ?? throw new InvalidOperationException(Invariant($"{locator} has no box."));

    /// <summary>The bottom edge of a box, in CSS px from the top of the viewport.</summary>
    /// <param name="box">The box.</param>
    /// <returns>The bottom.</returns>
    private static double _Bottom(LocatorBoundingBoxResult box) => box.Y + box.Height;
}
