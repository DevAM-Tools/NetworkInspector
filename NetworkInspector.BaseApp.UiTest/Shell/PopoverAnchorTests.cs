// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using DashboardJourneys = NetworkInspector.BaseApp.UiTest.Dashboard.DashboardJourneys;

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>Popovers open at their trigger, flip or shrink to stay inside the window, follow scrolls, and are never
/// clipped by a
/// scroll box: the dashboard's add-widget menu and the popovers of the test widget
/// <see cref="AnchorProbeWidget"/> (the rightmost of four widgets).</summary>
/// <remarks>
/// Sync: NetworkInspector.BaseApp/wwwroot/shell.js anchorPopover (<c>data-placed</c>, the gap and the edge margin);
/// Infrastructure/AnchorProbeWidget (the <c>data-test</c> hook of its block).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class PopoverAnchorTests : JourneyTest
{
    #region Card

    [Test, Property("Card", "TEST-UI-POPOVER-ANCHOR")]
    public async Task PopoversOpenAtTheirTriggerFlipAndAreNeverClipped()
    {
        await using UiSample sample = await _StartAsync();

        // The add-widget menu at the desktop and the phone size: touching its button and inside the window.
        List<(int Width, double Gap, bool Overlap, bool Inside)> adds = [];
        foreach ((int width, int height) in new[] { (1920, 1080), (390, 844) })
        {
            await Page.SetViewportSizeAsync(width, height);
            await DashboardJourneys.OpenAsync(Page, sample);
            (Box trigger, Box popover, Box window) = await _OpenAsync(Page, "dash-add");
            adds.Add((width, _Gap(trigger, popover), _Overlap(trigger, popover), _Inside(popover, window)));
        }

        // The header tool of the rightmost widget, run from its header menu: its popover opens to the left, ending at
        // the header
        // menu's button (the shown stand-in of the hidden tool), fully inside the window.
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);

        // Four columns at 1920 px beside the expanded rail leave the probe's header below 24 rem: its tools are in its
        // header menu
        // (the rail starts collapsed, which gives the page more width).
        await Shells.ExpandRailAsync(sample, Page);
        ILocator probe = DashboardJourneys.FrameOfType(Page, AnchorProbeWidget.TypeId);
        ILocator headMenu = probe.Locator("[data-test=widget-menu]");
        await headMenu.ClickAsync();
        await probe.Locator(Invariant($"[data-tool={AnchorProbeWidget.Head}]:visible")).ClickAsync();
        await Assertions.Expect(_Popover(Page, AnchorProbeWidget.Head)).ToBeVisibleAsync();
        Box headTrigger = await _BoxAsync(headMenu);
        Box head = await _BoxAsync(_Popover(Page, AnchorProbeWidget.Head));
        double[] headSize = await Page.EvaluateAsync<double[]>("() => [window.innerWidth, window.innerHeight]");
        Box headWindow = new(0, 0, headSize[0], headSize[1]);
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(_Popover(Page, AnchorProbeWidget.Head)).ToHaveCountAsync(0);

        // The widget body scrolled down by 400 px, its last line at the body's bottom edge: the bottom popover shows
        // whole.
        double[] scroll = await _Body(Page).EvaluateAsync<double[]>("b => { b.scrollTop = 400; return [b.scrollTop, b.scrollHeight, b.clientHeight]; }");
        await _ToLastLineAsync(Page);
        (_, Box bottom, Box bottomWindow) = await _OpenAsync(Page, AnchorProbeWidget.Bottom);
        bool[] corners = await _CornersAsync(_Popover(Page, AnchorProbeWidget.Bottom));

        foreach ((int width, double gap, bool overlap, bool inside) in adds)
        {
            await Assert.That(gap).IsGreaterThanOrEqualTo(-1).And.IsLessThanOrEqualTo(8).Because(Invariant($"the add menu touches its button at {width} px"));
            await Assert.That(overlap).IsTrue().Because(Invariant($"the add menu lies beside its button at {width} px"));
            await Assert.That(inside).IsTrue().Because(Invariant($"the add menu lies inside the window at {width} px"));
        }

        await Assert.That(Math.Abs(head.Right - headTrigger.Right)).IsLessThanOrEqualTo(8);
        await Assert.That(head.Left).IsLessThan(headTrigger.Left);
        await Assert.That(head.Right).IsLessThanOrEqualTo(headWindow.Right - 8 + 0.5);
        await Assert.That(_Inside(head, headWindow)).IsTrue();
        await Assert.That(scroll[0]).IsEqualTo(400).Because(Invariant($"the body scrolls: scroll height {scroll[1]}, client height {scroll[2]}"));
        await Assert.That(_Inside(bottom, bottomWindow)).IsTrue();
        await Assert.That(corners).IsEquivalentTo([true, true, true, true]);
    }

    #endregion

    #region Placement branches

    [Test]
    public async Task FlipsAboveWhenBelowHasNoRoom()
    {
        await using UiSample sample = await _StartAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        await _ToLastLineAsync(Page);

        // The body ends just above the status bar, so a trigger on its last line leaves the ten lines no room below.
        (Box trigger, Box popover, _) = await _OpenAsync(Page, AnchorProbeWidget.Bottom);
        string? placed = await _Popover(Page, AnchorProbeWidget.Bottom).GetAttributeAsync("data-placed");

        await Assert.That(placed).IsEqualTo("above");
        await Assert.That(trigger.Top - popover.Bottom).IsGreaterThanOrEqualTo(-1).And.IsLessThanOrEqualTo(8);
        await Assert.That(popover.Top).IsGreaterThanOrEqualTo(8 - 0.5);
    }

    [Test]
    public async Task CapsTheHeightWhenNeitherSideFits()
    {
        await using UiSample sample = await _StartAsync();
        await Page.SetViewportSizeAsync(1920, 300);
        await DashboardJourneys.OpenAsync(Page, sample);

        (_, Box popover, Box window) = await _OpenAsync(Page, AnchorProbeWidget.Top);
        double[] sizes = await _Popover(Page, AnchorProbeWidget.Top).EvaluateAsync<double[]>(
            "e => [parseFloat(getComputedStyle(e).maxHeight), e.scrollHeight, e.clientHeight]");

        await Assert.That(sizes[0]).IsLessThan(300).Because(Invariant($"max-height {sizes[0]} px"));
        await Assert.That(sizes[1]).IsGreaterThan(sizes[2]);
        await Assert.That(_Inside(popover, window)).IsTrue();
    }

    [Test]
    public async Task FollowsTheTriggerOnScroll()
    {
        await using UiSample sample = await _StartAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        _ = await _OpenAsync(Page, AnchorProbeWidget.Top);

        // One script: the top before, a 50 px scroll of the widget body, two animation frames, the top after.
        double[] tops = await Page.EvaluateAsync<double[]>(
            "async () => { const box = document.querySelector('[data-test=anchor-probe]').closest('.ni-widget-body');"
            + " const popover = document.querySelector('[data-popover=probe-top]'); const before = popover.getBoundingClientRect().top;"
            + " box.scrollTop += 50; await new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(done)));"
            + " return [before, popover.getBoundingClientRect().top, box.scrollTop]; }");

        await Assert.That(tops[2]).IsEqualTo(50);
        await Assert.That(tops[0] - tops[1]).IsGreaterThanOrEqualTo(49).And.IsLessThanOrEqualTo(51);
    }

    [Test]
    public async Task AbovePlacementOpensAbove()
    {
        await using UiSample sample = await _StartAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);

        (Box trigger, Box popover, Box window) = await _OpenAsync(Page, AnchorProbeWidget.Above);
        string? placed = await _Popover(Page, AnchorProbeWidget.Above).GetAttributeAsync("data-placed");

        await Assert.That(placed).IsEqualTo("above");
        await Assert.That(popover.Bottom).IsLessThanOrEqualTo(trigger.Top);
        await Assert.That(_Inside(popover, window)).IsTrue();
    }

    [Test]
    public async Task OriginOfATransformedAncestorIsSubtracted()
    {
        await using UiSample sample = await _StartAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);

        // A transform makes the probe's block the containing block of the fixed popover, with its origin 100 px further
        // right.
        await Page.Locator("[data-test=anchor-probe]").EvaluateAsync("block => { block.style.transform = 'translateX(100px)'; }");
        (Box trigger, Box popover, _) = await _OpenAsync(Page, AnchorProbeWidget.Top);

        await Assert.That(_Gap(trigger, popover)).IsGreaterThanOrEqualTo(-1).And.IsLessThanOrEqualTo(8);
        await Assert.That(_Overlap(trigger, popover)).IsTrue();
    }

    #endregion

    #region Steps

    /// <summary>A box in viewport coordinates (CSS pixels).</summary>
    /// <param name="Left">The left edge.</param>
    /// <param name="Top">The top edge.</param>
    /// <param name="Right">The right edge.</param>
    /// <param name="Bottom">The bottom edge.</param>
    private readonly record struct Box(double Left, double Top, double Right, double Bottom);

    /// <summary>Starts the sample with the probe widget and the layout counter, clock, counter, probe (the probe
    /// rightmost).</summary>
    /// <returns>The running sample, licenses accepted.</returns>
    private static async Task<UiSample> _StartAsync()
    {
        UiSample sample = await UiSample.StartAsync(AnchorProbeWidget.Register);
        await sample.AcceptLicensesAsync();
        using JsonDocument closed = await sample.PostCommandAsync("widget.close", Invariant($"{{\"widget\":{DashboardJourneys.D}}}"), "confirm=true");
        UiSample.ThrowUnlessOk(closed);
        using JsonDocument created = await sample.PostCommandAsync("widget.create", Invariant($"{{\"type\":\"{AnchorProbeWidget.TypeId}\",\"state\":{{}}}}"));
        UiSample.ThrowUnlessOk(created);
        return sample;
    }

    /// <summary>The probe's widget body (the scroll box of its tall block).</summary>
    /// <param name="page">The page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Body(IPage page) => DashboardJourneys.FrameOfType(page, AnchorProbeWidget.TypeId).Locator(
        ".ni-widget-body");

    /// <summary>Scrolls the probe's widget body until its bottom trigger is the last visible line.</summary>
    /// <param name="page">The page.</param>
    /// <returns>A task.</returns>
    private static async Task _ToLastLineAsync(IPage page) =>
        await page.Locator(_TriggerSelector(AnchorProbeWidget.Bottom)).EvaluateAsync("t => t.scrollIntoView({ block: 'end' })");

    /// <summary>The selector of the trigger of a popover.</summary>
    /// <param name="id">The popover id.</param>
    /// <returns>The selector.</returns>
    private static string _TriggerSelector(string id) => Invariant($"[data-popover-trigger='{id}']");

    /// <summary>The popover of an id.</summary>
    /// <param name="page">The page.</param>
    /// <param name="id">The popover id.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Popover(IPage page, string id) => page.Locator(Invariant($"[data-popover='{id}']"));

    /// <summary>Clicks the trigger of a popover, waits until the popover shows, and reads both boxes and the
    /// window.</summary>
    /// <param name="page">The page.</param>
    /// <param name="id">The popover id.</param>
    /// <returns>The trigger's box, the popover's box, and the window as a box from 0,0.</returns>
    private static async Task<(Box Trigger, Box Popover, Box Window)> _OpenAsync(IPage page, string id)
    {
        ILocator trigger = page.Locator(_TriggerSelector(id));
        ILocator popover = _Popover(page, id);
        await trigger.ClickAsync();
        await Assertions.Expect(popover).ToBeVisibleAsync();
        double[] window = await page.EvaluateAsync<double[]>("() => [0, 0, window.innerWidth, window.innerHeight]");
        return (await _BoxAsync(trigger), await _BoxAsync(popover), new Box(window[0], window[1], window[2], window[
            3]));
    }

    /// <summary>Reads the bounding box of an element.</summary>
    /// <param name="locator">The element.</param>
    /// <returns>The box.</returns>
    private static async Task<Box> _BoxAsync(ILocator locator)
    {
        double[] edges = await locator.EvaluateAsync<double[]>("e => { const r = e.getBoundingClientRect(); return [r.left, r.top, r.right, r.bottom]; }");
        return new Box(edges[0], edges[1], edges[2], edges[3]);
    }

    /// <summary>Whether the topmost element at each corner of a popover (inset 2 px) belongs to it: top left, top
    /// right, bottom left,
    /// bottom right. A clip or a layer above shows as false.</summary>
    /// <param name="popover">The popover.</param>
    /// <returns>Four answers.</returns>
    private static Task<bool[]> _CornersAsync(ILocator popover) => popover.EvaluateAsync<bool[]>(
        "e => { const r = e.getBoundingClientRect(); return [[r.left + 2, r.top + 2], [r.right - 2, r.top + 2], [r.left + 2, r.bottom - 2],"
        + " [r.right - 2, r.bottom - 2]].map(([x, y]) => { const hit = document.elementFromPoint(x, y); return !!hit && e.contains(hit); }); }");

    /// <summary>The gap between a trigger and its popover on the popover's side: below, the popover's top minus the
    /// trigger's bottom;
    /// above, the trigger's top minus the popover's bottom. Negative when they overlap.</summary>
    /// <param name="trigger">The trigger.</param>
    /// <param name="popover">The popover.</param>
    /// <returns>The gap in pixels.</returns>
    private static double _Gap(Box trigger, Box popover) => popover.Top >= trigger.Top
        ? popover.Top - trigger.Bottom
        : trigger.Top - popover.Bottom;

    /// <summary>Whether the horizontal ranges of two boxes overlap.</summary>
    /// <param name="trigger">The trigger.</param>
    /// <param name="popover">The popover.</param>
    /// <returns><see langword="true"/> when they share a column of pixels.</returns>
    private static bool _Overlap(Box trigger, Box popover) => popover.Left < trigger.Right && trigger.Left < popover
        .Right;

    /// <summary>Whether a box lies inside the window (half a pixel of rounding allowed).</summary>
    /// <param name="box">The box.</param>
    /// <param name="window">The window.</param>
    /// <returns><see langword="true"/> when inside.</returns>
    private static bool _Inside(Box box, Box window) => box.Left >= window.Left - 0.5 && box.Top >= window.Top - 0.5
        && box.Right <= window.Right + 0.5 && box.Bottom <= window.Bottom + 0.5;

    #endregion
}
