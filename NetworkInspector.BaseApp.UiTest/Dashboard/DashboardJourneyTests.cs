// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Dashboard;

/// <summary>The dashboard shows the longest prefix of the order that fits from 744 px and one widget below; the widget
/// chooser brings a
/// hidden widget into view at both.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class DashboardJourneyTests : JourneyTest
{
    /// <summary>Records the widget count of every animation frame, split by the measured flag, from the first frame of
    /// the page.</summary>
    private const string _FrameSampler = "window.__dashFrames = { before: [], after: [] }; (function sample() {"
        + " const dash = document.querySelector('.ni-dash'); if (dash) { const count = dash.querySelectorAll('.ni-dash-cols > .ni-widget').length;"
        + " (dash.dataset.measured === 'true' ? window.__dashFrames.after : window.__dashFrames.before).push(count); }"
        + " requestAnimationFrame(sample); })();";

    /// <summary>Code test of the view per width: no frame before the first measure shows a column, the 744 px band
    /// boundary for one
    /// column, a hidden widget chosen at 1280 and at 320 px, no sideways scroll, and the divider's hit area for mouse
    /// and touch.</summary>
    [Test]
    public async Task VisiblePrefixAndOneColumnBelowTheTabletBand()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.AddInitScriptAsync(_FrameSampler);
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.A, DashboardJourneys.B, DashboardJourneys.C,
            DashboardJourneys.D);
        int[] before = await Page.EvaluateAsync<int[]>("() => window.__dashFrames.before");
        int[] after = await Page.EvaluateAsync<int[]>("() => window.__dashFrames.after");
        float[] divider = await _DividerBoxAsync(Page);

        // The widths below are those of the page beside the expanded rail (the rail starts collapsed, which gives the
        // page more width).
        await Shells.ExpandRailAsync(sample, Page);

        // 1280: A to C; the chooser lists D as hidden, and choosing it shows D first.
        await Page.SetViewportSizeAsync(1280, 1080);
        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.A, DashboardJourneys.B, DashboardJourneys.C);
        await Page.Locator("[data-test=dash-chooser]").ClickAsync();
        ILocator hiddenEntries = Page.Locator("[data-popover=dash-chooser] [role=menuitem][data-shown=false]");
        await hiddenEntries.First.WaitForAsync();
        string[] hidden = [.. await hiddenEntries.EvaluateAllAsync<string[]>("entries => entries.map(e => e.dataset.widgetId)")];
        await hiddenEntries.First.ClickAsync();
        long[] fronted = await _WaitFirstAsync(Page, DashboardJourneys.D);

        // 744: still columns; 743 and 320: one widget, and the chooser picks which.
        await Page.SetViewportSizeAsync(744, 1080);
        await Assertions.Expect(Page.Locator(".ni-dash")).ToHaveAttributeAsync("data-phone", "false");
        await Page.SetViewportSizeAsync(743, 1080);
        await Assertions.Expect(Page.Locator(".ni-dash")).ToHaveAttributeAsync("data-phone", "true");
        int shownAt743 = (await DashboardJourneys.ColumnsAsync(Page)).Length;
        await Page.SetViewportSizeAsync(320, 1080);
        await Page.Locator("[data-test=dash-chooser]").ClickAsync();
        await Page.Locator(Invariant($"[data-popover=dash-chooser] [data-widget-id='{DashboardJourneys.C}']")).ClickAsync();
        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.C);
        bool sideways = await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth");

        // Touch: the divider's hit area is the coarse floor.
        await using IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true, ViewportSize =
            new() { Width = 1920, Height = 1080 } });
        IPage touchPage = await touch.NewPageAsync();
        await DashboardJourneys.OpenAsync(touchPage, sample);
        await DashboardJourneys.ExpectColumnsAsync(touchPage, DashboardJourneys.A, DashboardJourneys.B,
            DashboardJourneys.C, DashboardJourneys.D);
        float[] coarse = await _DividerBoxAsync(touchPage);

        await Assert.That(before.All(static count => count == 0)).IsTrue().Because(string.Join(',', before));
        await Assert.That(after.Length).IsGreaterThan(0);
        await Assert.That(after.All(static count => count == 4)).IsTrue().Because(string.Join(',', after));
        await Assert.That(hidden).IsEquivalentTo(["4"]);
        await Assert.That(fronted[0]).IsEqualTo(DashboardJourneys.D);
        await Assert.That(shownAt743).IsEqualTo(1);
        await Assert.That(sideways).IsFalse();
        await Assert.That(divider[0] >= 24 && divider[1] >= 24).IsTrue().Because(string.Join('×', divider));
        await Assert.That(coarse[0] >= 40 && coarse[1] >= 40).IsTrue().Because(string.Join('×', coarse));
    }

    /// <summary>Code test of full-width fill when visible shares sum below 1: two visible columns at medium and wide
    /// viewports stay on one row and fill the container, and a single remaining widget fills 100 % at desktop, tablet,
    /// and phone widths.</summary>
    [Test]
    public async Task ColumnsFillFullWidthWhenSharesSumBelowOne()
    {
        // Narrow A against B (A ~ 0.22) and then B against C (B ~ 0.318), so A + B ~ 0.538 < 1.
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "dashboard.resize",
            Invariant($"{{\"left\":{DashboardJourneys.A},\"right\":{DashboardJourneys.B},\"leftShare\":0.1}}"));
        _ = await Shells.RunAsync(sample, "dashboard.resize",
            Invariant($"{{\"left\":{DashboardJourneys.B},\"right\":{DashboardJourneys.C},\"leftShare\":0.1}}"));
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        await Shells.ExpandRailAsync(sample, Page);

        // Medium width (tablet band): only A and B fit, on one row, filling the full container width.
        await Page.SetViewportSizeAsync(900, 900);
        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.A, DashboardJourneys.B);
        double[] mediumTwo = await _RowFillGapAsync(Page);

        // Close C and D: at 1920 px the two remaining columns (share sum ~ 0.538 < 1) still fill the full width.
        await _CloseAsync(sample, DashboardJourneys.C, DashboardJourneys.D);
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.A, DashboardJourneys.B);
        double[] wideTwo = await _RowFillGapAsync(Page);

        // Close B: only A (share ~ 0.22 < 1) remains; it fills the full width at desktop, tablet, and phone widths.
        await _CloseAsync(sample, DashboardJourneys.B);
        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.A);
        double[] desktopOne = await _RowFillGapAsync(Page);
        await Page.SetViewportSizeAsync(900, 900);
        await Assertions.Expect(Page.Locator(".ni-dash")).ToHaveAttributeAsync("data-phone", "false");
        double[] tabletOne = await _RowFillGapAsync(Page);
        await Page.SetViewportSizeAsync(390, 844);
        await Assertions.Expect(Page.Locator(".ni-dash")).ToHaveAttributeAsync("data-phone", "true");
        double[] phoneOne = await _RowFillGapAsync(Page);
        bool sideways = await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth");

        await Assert.That(mediumTwo[0]).IsLessThanOrEqualTo(2).Because(Invariant($"medium two right gap {mediumTwo[0]:F1} px"));
        await Assert.That(mediumTwo[1]).IsLessThanOrEqualTo(1).Because(Invariant($"medium two top delta {mediumTwo[1]:F1} px"));
        await Assert.That(wideTwo[0]).IsLessThanOrEqualTo(2).Because(Invariant($"wide two right gap {wideTwo[0]:F1} px"));
        await Assert.That(wideTwo[1]).IsLessThanOrEqualTo(1).Because(Invariant($"wide two top delta {wideTwo[1]:F1} px"));
        await Assert.That(desktopOne[0]).IsLessThanOrEqualTo(2).Because(Invariant($"desktop one right gap {desktopOne[0]:F1} px"));
        await Assert.That(tabletOne[0]).IsLessThanOrEqualTo(2).Because(Invariant($"tablet one right gap {tabletOne[0]:F1} px"));
        await Assert.That(phoneOne[0]).IsLessThanOrEqualTo(2).Because(Invariant($"phone one right gap {phoneOne[0]:F1} px"));
        await Assert.That(sideways).IsFalse();
    }

    /// <summary>Closes widgets over REST without confirmation.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="widgets">The widgets to close.</param>
    /// <returns>A task.</returns>
    private static async Task _CloseAsync(UiSample sample, params long[] widgets)
    {
        foreach (long widget in widgets)
        {
            using JsonDocument closed = await sample.PostCommandAsync("widget.close", Invariant($"{{\"widget\":{widget}}}"), "confirm=true");
            UiSample.ThrowUnlessOk(closed);
        }
    }

    /// <summary>Waits two animation frames, then measures how far the rightmost shown column falls short of the
    /// container's right edge and the largest vertical offset between shown columns (0 when all stand on one
    /// row).</summary>
    /// <param name="page">The page.</param>
    /// <returns>The right-edge gap and the top-edge spread, in CSS px.</returns>
    private static Task<double[]> _RowFillGapAsync(IPage page) => page.EvaluateAsync<double[]>("""
        () => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(() => {
            const cols = document.querySelector('.ni-dash-cols');
            const items = [...cols.querySelectorAll(':scope > .ni-widget')];
            const host = cols.getBoundingClientRect();
            const boxes = items.map(e => e.getBoundingClientRect());
            const rightGap = Math.abs(host.right - boxes[boxes.length - 1].right);
            const tops = boxes.map(b => b.top);
            const topSpread = Math.max(...tops) - Math.min(...tops);
            done([rightGap, topSpread]);
        })))
        """);

    /// <summary>The box of the first divider.</summary>
    /// <param name="page">The page.</param>
    /// <returns>Width and height.</returns>
    private static async Task<float[]> _DividerBoxAsync(IPage page)
    {
        LocatorBoundingBoxResult box = (await page.Locator(".ni-divider").First.BoundingBoxAsync())!;
        return [box.Width, box.Height];
    }

    /// <summary>Waits until <paramref name="widget"/> shows first.</summary>
    /// <param name="page">The page.</param>
    /// <param name="widget">The widget.</param>
    /// <returns>The shown columns.</returns>
    private static async Task<long[]> _WaitFirstAsync(IPage page, long widget)
    {
        _ = await page.WaitForFunctionAsync("(id) => document.querySelector('.ni-dash-cols > .ni-widget')?.dataset.widgetId === id",
            widget.ToString(CultureInfo.InvariantCulture));
        return await DashboardJourneys.ColumnsAsync(page);
    }
}
