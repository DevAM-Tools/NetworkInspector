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
