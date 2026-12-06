// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Dashboard;

/// <summary>The columns of the dashboard: a double click on a divider evens its two neighbors, the drag mark shows
/// where a widget
/// lands, Escape cancels a header drag, a narrow header folds the widget's own controls into its menu before the title
/// shortens, and
/// a widget color from the palette marks the frame's top edge and is stored with the layout.</summary>
[Category("Slow")] // Slow by design: a browser with one or two windows and an in-process sample per test.
[NotInParallel] // It counts the commands of its sample's log after each gesture.
public sealed class WidgetColumnsTests : JourneyTest
{
    #region Equal widths

    [Test, Property("Card", "TEST-WIDGET-EQUAL-WIDTHS")]
    public async Task DoubleClickGivesEqualWidths()
    {
        // Shares are relative (flex grow) and dashboard.resize keeps a pair's total, so 3 : 1 : 1 is set as 3u, u, u of
        // the three
        // columns' total; u is C's share.
        await using UiSample sample = await _StartThreeAsync();
        await _SetSharesAsync(sample, 3, 1, 1);
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        IPage other = await Context.NewPageAsync();
        await other.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(other, sample);
        await DashboardJourneys.ExpectColumnsAsync(other, DashboardJourneys.A, DashboardJourneys.B, DashboardJourneys
            .C);
        double unit = (await _SharesAsync(sample))[2];
        int resizesBefore = await _CountAsync(sample, "dashboard.resize");

        // Double click the divider between A and B; the other window follows.
        await Page.Locator(Invariant($".ni-divider[data-left='{DashboardJourneys.A}']")).DblClickAsync();
        await _ExpectEqualAsync(other, DashboardJourneys.A, DashboardJourneys.B);
        await _ExpectEqualAsync(Page, DashboardJourneys.A, DashboardJourneys.B);
        double[] first = await _SharesAsync(sample);
        int resizesAfter = await _CountAsync(sample, "dashboard.resize");
        float gapPage = await _WidthGapAsync(Page, DashboardJourneys.A, DashboardJourneys.B);
        float gapOther = await _WidthGapAsync(other, DashboardJourneys.A, DashboardJourneys.B);

        // Then the divider between B and C.
        await Page.Locator(Invariant($".ni-divider[data-left='{DashboardJourneys.B}']")).DblClickAsync();
        await _ExpectEqualAsync(other, DashboardJourneys.B, DashboardJourneys.C);
        double[] second = await _SharesAsync(sample);

        await Assert.That(Math.Abs((first[0] / unit) - 2)).IsLessThan(0.001).Because(Invariant($"{first[0] / unit} units"));
        await Assert.That(Math.Abs((first[1] / unit) - 2)).IsLessThan(0.001).Because(Invariant($"{first[1] / unit} units"));
        await Assert.That(Math.Abs((first[2] / unit) - 1)).IsLessThan(0.001).Because(Invariant($"{first[2] / unit} units"));
        await Assert.That(resizesAfter - resizesBefore).IsEqualTo(1);
        await Assert.That(gapPage).IsLessThanOrEqualTo(1f);
        await Assert.That(gapOther).IsLessThanOrEqualTo(1f);
        await Assert.That(Math.Abs((second[1] / unit) - 1.5)).IsLessThan(0.001).Because(Invariant(
            $"{second[1] / unit} units"));
        await Assert.That(Math.Abs((second[2] / unit) - 1.5)).IsLessThan(0.001).Because(Invariant(
            $"{second[2] / unit} units"));
        await Assert.That(Math.Abs((second[0] / unit) - 2)).IsLessThan(0.001).Because(Invariant($"{second[0] / unit} units"));
    }

    /// <summary>Code test of the divider's guards: a click, a 1 px drag, and a double click on a pair with equal shares
    /// send no
    /// <c>dashboard.resize</c>.</summary>
    [Test]
    public async Task DividerGesturesWithoutChangeSendNoResize()
    {
        await using UiSample sample = await _StartThreeAsync();
        await _SetSharesAsync(sample, 1, 1, 1);
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        int before = await _CountAsync(sample, "dashboard.resize");
        ILocator divider = Page.Locator(Invariant($".ni-divider[data-left='{DashboardJourneys.A}']"));
        LocatorBoundingBoxResult box = (await divider.BoundingBoxAsync())!;
        float x = box.X + (box.Width / 2);
        float y = box.Y + (box.Height / 2);

        await divider.ClickAsync();
        await Page.Mouse.MoveAsync(x, y);
        await Page.Mouse.DownAsync();
        await Page.Mouse.MoveAsync(x + 1, y);
        await Page.Mouse.UpAsync();
        await divider.DblClickAsync();
        await _SettleAsync(Page);
        int after = await _CountAsync(sample, "dashboard.resize");

        await Assert.That(after - before).IsEqualTo(0);
    }

    #endregion

    #region Drop mark

    [Test, Property("Card", "TEST-WIDGET-DROP-MARK")]
    public async Task DragShowsWhereTheWidgetLands()
    {
        await using UiSample sample = await _StartThreeAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.A, DashboardJourneys.B, DashboardJourneys.C);
        ILocator marker = Page.Locator(".ni-drop-marker");
        LocatorBoundingBoxResult a = (await DashboardJourneys.Frame(Page, DashboardJourneys.A).BoundingBoxAsync())!;
        LocatorBoundingBoxResult c = (await DashboardJourneys.Frame(Page, DashboardJourneys.C).BoundingBoxAsync())!;

        // Press C's header and drag over the left half of A, then the right half, then C itself.
        await _PressHeaderAsync(DashboardJourneys.C);
        await Page.Mouse.MoveAsync(a.X + (a.Width / 4), a.Y + 40, new() { Steps = 20 });
        bool leftShown = await marker.IsVisibleAsync();
        float leftCenter = await _CenterAsync(marker);
        await Page.Mouse.MoveAsync(a.X + (a.Width * 3 / 4), a.Y + 40, new() { Steps = 10 });
        float rightCenter = await _CenterAsync(marker);
        await Page.Mouse.MoveAsync(c.X + (c.Width / 2), c.Y + (c.Height / 2), new() { Steps = 10 });
        bool overSelfShown = await marker.IsVisibleAsync();

        // Drop on the left half of A.
        await Page.Mouse.MoveAsync(a.X + (a.Width / 4), a.Y + 40, new() { Steps = 10 });
        await Page.Mouse.UpAsync();
        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.C, DashboardJourneys.A, DashboardJourneys.B);

        // A second drag of C over B, cancelled with Escape: the mark goes, the order stays.
        LocatorBoundingBoxResult b = (await DashboardJourneys.Frame(Page, DashboardJourneys.B).BoundingBoxAsync())!;
        await _PressHeaderAsync(DashboardJourneys.C);
        await Page.Mouse.MoveAsync(b.X + (b.Width / 4), b.Y + 40, new() { Steps = 20 });
        bool beforeEscape = await marker.IsVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");
        bool afterEscape = await marker.IsVisibleAsync();
        await Page.Mouse.UpAsync();
        await _SettleAsync(Page);
        long[] order = await DashboardJourneys.ColumnsAsync(Page);

        await Assert.That(leftShown).IsTrue();
        await Assert.That(Math.Abs(leftCenter - a.X)).IsLessThanOrEqualTo(3f).Because(Invariant($"mark at {leftCenter}, edge at {a.X}"));
        await Assert.That(Math.Abs(rightCenter - (a.X + a.Width))).IsLessThanOrEqualTo(3f).Because(Invariant(
            $"mark at {rightCenter}, edge at {a.X + a.Width}"));
        await Assert.That(overSelfShown).IsFalse();
        await Assert.That(beforeEscape).IsTrue();
        await Assert.That(afterEscape).IsFalse();
        await Assert.That(order).IsEquivalentTo([DashboardJourneys.C, DashboardJourneys.A, DashboardJourneys.B],
            CollectionOrdering.Matching);
    }

    /// <summary>Code test of the Escape path: a header drag cancelled with Escape sends no <c>dashboard.move</c>, also
    /// when the
    /// pointer is released over another column.</summary>
    [Test]
    public async Task EscapeDuringHeaderDragSendsNoMove()
    {
        await using UiSample sample = await _StartThreeAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        int before = await _CountAsync(sample, "dashboard.move");
        LocatorBoundingBoxResult a = (await DashboardJourneys.Frame(Page, DashboardJourneys.A).BoundingBoxAsync())!;

        await _PressHeaderAsync(DashboardJourneys.C);
        await Page.Mouse.MoveAsync(a.X + (a.Width / 4), a.Y + 40, new() { Steps = 20 });
        await Page.Keyboard.PressAsync("Escape");
        await Page.Mouse.MoveAsync(a.X + (a.Width / 4) + 10, a.Y + 40, new() { Steps = 5 });
        await Page.Mouse.UpAsync();
        await _SettleAsync(Page);
        int after = await _CountAsync(sample, "dashboard.move");
        bool markerShown = await Page.Locator(".ni-drop-marker").IsVisibleAsync();

        await Assert.That(after - before).IsEqualTo(0);
        await Assert.That(markerShown).IsFalse();
    }

    #endregion

    #region Title first

    [Test, Property("Card", "TEST-WIDGET-TITLE-FIRST")]
    public async Task TitleStaysReadableFirst()
    {
        await using UiSample sample = await UiSample.StartAsync(LongOwnerWidget.Register);
        await sample.AcceptLicensesAsync();
        await _CloseAsync(sample, DashboardJourneys.B, DashboardJourneys.C, DashboardJourneys.D);
        ILocator counter = DashboardJourneys.Frame(Page, DashboardJourneys.A);
        ILocator title = counter.Locator(".ni-widget-title");
        ILocator reset = counter.Locator("[data-tool=counter-widget-reset]:visible");
        ILocator menu = counter.Locator("[data-test=widget-menu]");

        // 1920: everything inline; the counter is the application's own widget, so it has no plugin badge.
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        await Assertions.Expect(reset).ToBeVisibleAsync();
        bool menuAt1920 = await menu.IsVisibleAsync();
        int badgesAt1920 = await counter.Locator(".ni-badge").CountAsync();
        bool titleFullAt1920 = await _FullAsync(title);
        string[] missingAt1920 = await _UnreachableAsync(counter, 1920);

        // 744: the title is still whole.
        await Page.SetViewportSizeAsync(744, 900);
        await Assertions.Expect(Page.Locator(".ni-dash[data-phone='false']")).ToHaveCountAsync(1);
        bool titleFullAt744 = await _FullAsync(title);
        string[] missingAt744 = await _UnreachableAsync(counter, 744);

        // 390: the own controls fold into the header menu; the title is whole; move, detach, and close stay reachable.
        await Page.SetViewportSizeAsync(390, 844);
        await Assertions.Expect(menu).ToBeVisibleAsync();
        string titleText = await title.InnerTextAsync();
        bool titleFullAt390 = await _FullAsync(title);
        bool resetHiddenAt390 = !await reset.IsVisibleAsync();
        await menu.ClickAsync();
        await Assertions.Expect(reset).ToBeVisibleAsync();
        bool resetInMenu = await reset.EvaluateAsync<bool>("e => e.closest('.ni-widget-own[data-open=\"true\"]') !== null");
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(reset).ToBeHiddenAsync();
        string[] missingAt390 = await _UnreachableAsync(counter, 390);

        // A widget whose owner has a 60-character name: its badge shortens, its title stays whole.
        using JsonDocument created = await sample.PostCommandAsync("widget.create", Invariant($"{{\"type\":\"{LongOwnerWidget.TypeId}\"}}"));
        UiSample.ThrowUnlessOk(created);
        await _CloseAsync(sample, DashboardJourneys.A);
        ILocator probe = DashboardJourneys.FrameOfType(Page, LongOwnerWidget.TypeId);
        await Assertions.Expect(probe.Locator(".ni-badge")).ToHaveTextAsync(LongOwnerWidget.Owner);
        bool badgeShortened = !await _FullAsync(probe.Locator(".ni-badge"));
        bool probeTitleFull = await _FullAsync(probe.Locator(".ni-widget-title"));

        await Assert.That(menuAt1920).IsFalse();
        await Assert.That(badgesAt1920).IsEqualTo(0);
        await Assert.That(titleFullAt1920).IsTrue();
        await Assert.That(missingAt1920).IsEmpty();
        await Assert.That(titleFullAt744).IsTrue();
        await Assert.That(missingAt744).IsEmpty();
        await Assert.That(titleText).IsEqualTo("Counter");
        await Assert.That(titleFullAt390).IsTrue();
        await Assert.That(resetHiddenAt390).IsTrue();
        await Assert.That(resetInMenu).IsTrue();
        await Assert.That(missingAt390).IsEmpty();
        await Assert.That(badgeShortened).IsTrue();
        await Assert.That(probeTitleFull).IsTrue();
    }

    /// <summary>Code test of the header menu: a control run from it closes it, and a widget without own controls shows
    /// no menu
    /// button.</summary>
    [Test]
    public async Task HeaderMenuClosesAfterItsControlAndNeedsOwnControls()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(390, 844);
        await DashboardJourneys.OpenAsync(Page, sample);
        ILocator counter = DashboardJourneys.Frame(Page, DashboardJourneys.A);
        ILocator reset = counter.Locator("[data-tool=counter-widget-reset]:visible");
        await counter.Locator("[data-test=counter-widget-add]").ClickAsync();
        await Assertions.Expect(counter.Locator("[data-test=counter-widget-value]")).ToHaveTextAsync("Counter 1");

        await counter.Locator("[data-test=widget-menu]").ClickAsync();
        await reset.ClickAsync();
        await Assertions.Expect(counter.Locator("[data-test=counter-widget-value]")).ToHaveTextAsync("Counter 0");
        await Assertions.Expect(reset).ToBeHiddenAsync();
        string pressed = (await counter.Locator("[data-test=widget-menu]").GetAttributeAsync("aria-pressed"))!;

        // The clock has no own controls.
        await Page.Locator("[data-test=dash-chooser]").ClickAsync();
        await Page.Locator(Invariant($"[data-popover='dash-chooser'] [data-widget-id='{DashboardJourneys.B}']")).ClickAsync();
        ILocator clock = DashboardJourneys.Frame(Page, DashboardJourneys.B);
        await Assertions.Expect(clock).ToBeVisibleAsync();
        bool clockMenu = await clock.Locator("[data-test=widget-menu]").IsVisibleAsync();

        await Assert.That(pressed).IsEqualTo("false");
        await Assert.That(clockMenu).IsFalse();
    }

    #endregion

    #region Color

    /// <summary>Code test of the palette's None: the color goes from the frame and from <c>dashboard.read</c>, and the
    /// pressed swatch
    /// follows the stored color.</summary>
    [Test]
    public async Task PaletteNoneRemovesTheColor()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        ILocator palette = Page.Locator(Invariant($"[data-popover='widget-color-{DashboardJourneys.A}']"));
        ILocator button = DashboardJourneys.Frame(Page, DashboardJourneys.A).Locator("[data-test=widget-color]");

        await button.ClickAsync();
        await palette.Locator("[data-color='3']").ClickAsync();
        await _ExpectEdgeAsync(Page, DashboardJourneys.A, 3);
        await button.ClickAsync();
        string pressedThree = (await palette.Locator("[data-color='3']").GetAttributeAsync("aria-pressed"))!;
        await palette.Locator("[data-color='none']").ClickAsync();
        await Assertions.Expect(DashboardJourneys.Frame(Page, DashboardJourneys.A)).Not.ToHaveAttributeAsync("data-color", "3");
        string edgeOfA = await _EdgeAsync(Page, DashboardJourneys.A);
        string edgeOfB = await _EdgeAsync(Page, DashboardJourneys.B);
        using JsonDocument read = JsonDocument.Parse(await Shells.RunAsync(sample, "dashboard.read"));
        JsonValueKind stored = read.RootElement.GetProperty("widgets")[0].GetProperty("color").ValueKind;

        await Assert.That(pressedThree).IsEqualTo("true");
        await Assert.That(edgeOfA).IsEqualTo(edgeOfB);
        await Assert.That(stored).IsEqualTo(JsonValueKind.Null);
    }

    [Test, Property("Card", "TEST-WIDGET-COLOR")]
    public async Task ColorIsPickedStoredAndRestored()
    {
        await using UiSample first = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, first);
        IPage other = await Context.NewPageAsync();
        await other.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(other, first);
        string edgeOfBBefore = await _EdgeAsync(Page, DashboardJourneys.B);

        // Pick the third color in A's palette: both windows, dark then light.
        await DashboardJourneys.Frame(Page, DashboardJourneys.A).Locator("[data-test=widget-color]").ClickAsync();
        await Page.Locator(Invariant($"[data-popover='widget-color-{DashboardJourneys.A}'] [data-color='3']")).ClickAsync();
        await _ExpectEdgeAsync(other, DashboardJourneys.A, 3);
        await _ExpectEdgeAsync(Page, DashboardJourneys.A, 3);
        string edgeOfBAfter = await _EdgeAsync(Page, DashboardJourneys.B);
        _ = await Shells.RunAsync(first, "ui.theme.set", "{\"value\":\"light\"}");
        await Assertions.Expect(Shells.Html(other)).ToHaveAttributeAsync("data-theme", "light");
        await _ExpectEdgeAsync(other, DashboardJourneys.A, 3);
        await _ExpectEdgeAsync(Page, DashboardJourneys.A, 3);
        await other.CloseAsync();

        // After a restart A still has it.
        await using UiSample second = await first.RestartAsync();
        await DashboardJourneys.OpenAsync(Page, second);
        await _ExpectEdgeAsync(Page, DashboardJourneys.A, 3);

        // A stored color that is unknown: A restores with the default color and one Warning.
        string folder = second.SettingsPath;
        _ = await second.StopAsync();
        _SetStoredColor(folder, DashboardJourneys.A, 11);
        await using UiSample third = await UiSample.StartInAsync(folder);
        await third.AcceptLicensesAsync();
        await DashboardJourneys.OpenAsync(Page, third);
        string edgeOfADefault = await _EdgeAsync(Page, DashboardJourneys.A);
        string edgeOfBDefault = await _EdgeAsync(Page, DashboardJourneys.B);
        int colorWarnings = (await Shells.MessagesAsync(third)).Count(static message =>
            string.Equals(message.Type, "warning", StringComparison.OrdinalIgnoreCase) && message.Text.Contains("color",
                StringComparison.Ordinal));

        await Assert.That(edgeOfBAfter).IsEqualTo(edgeOfBBefore);
        await Assert.That(edgeOfADefault).IsEqualTo(edgeOfBDefault);
        await Assert.That(colorWarnings).IsEqualTo(1);
    }

    #endregion

    #region Shared steps

    /// <summary>Starts the sample with the default widgets A, B, C and closes D, so three columns remain.</summary>
    /// <returns>The sample.</returns>
    private static async Task<UiSample> _StartThreeAsync()
    {
        UiSample sample = await Shells.StartAcceptedAsync();
        using JsonDocument closed = await sample.PostCommandAsync("widget.close", Invariant($"{{\"widget\":{DashboardJourneys.D}}}"), "confirm=true");
        UiSample.ThrowUnlessOk(closed);
        return sample;
    }

    /// <summary>Closes widgets over REST (no question: the command never asks).</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="widgets">The widgets.</param>
    /// <returns>A task.</returns>
    private static async Task _CloseAsync(UiSample sample, params long[] widgets)
    {
        foreach (long widget in widgets)
        {
            using JsonDocument closed = await sample.PostCommandAsync("widget.close", Invariant($"{{\"widget\":{widget}}}"), "confirm=true");
            UiSample.ThrowUnlessOk(closed);
        }
    }

    /// <summary>Whether an element shows its whole text (<c>scrollWidth &lt;= clientWidth</c>).</summary>
    /// <param name="element">The element.</param>
    /// <returns><see langword="true"/> when nothing is cut.</returns>
    private static Task<bool> _FullAsync(ILocator element) => element.EvaluateAsync<bool>("e => e.scrollWidth <= e.clientWidth");

    /// <summary>The frame controls (move left and right, detach, close) that are not visible inside the
    /// window.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="width">The window width in px.</param>
    /// <returns>The <c>data-test</c> names of the unreachable controls.</returns>
    private static async Task<string[]> _UnreachableAsync(ILocator frame, int width)
    {
        List<string> missing = [];
        foreach (string name in (string[])["widget-move-left", "widget-move-right", "widget-detach", "widget-close"])
        {
            LocatorBoundingBoxResult? box = await frame.Locator(Invariant($"[data-test={name}]")).BoundingBoxAsync();
            if (box is null || box.Width < 1 || box.X < 0 || box.X + box.Width > width)
            {
                missing.Add(name);
            }
        }

        return [.. missing];
    }

    /// <summary>The color of a frame's top edge (computed <c>border-top-color</c>).</summary>
    /// <param name="page">The page.</param>
    /// <param name="widget">The widget.</param>
    /// <returns>The CSS color.</returns>
    private static Task<string> _EdgeAsync(IPage page, long widget) =>
        DashboardJourneys.Frame(page, widget).EvaluateAsync<string>("e => getComputedStyle(e).borderTopColor");

    /// <summary>Waits until a frame's top edge has the palette color <paramref name="color"/> of the current theme (the
    /// token
    /// <c>--data-{n}</c> resolved on a probe element); polls on an interval, since animation frames do not run in a
    /// background
    /// tab.</summary>
    /// <param name="page">The page.</param>
    /// <param name="widget">The widget.</param>
    /// <param name="color">The palette color, 1 to 10.</param>
    /// <returns>A task.</returns>
    private static async Task _ExpectEdgeAsync(IPage page, long widget, int color) => _ = await page
        .WaitForFunctionAsync(
        "([id, n]) => { const token = `--data-${n}`; if (getComputedStyle(document.documentElement).getPropertyValue(token).trim() === '') return false; "
        + "const probe = document.createElement('span'); probe.style.color = `var(${token})`; document.body.appendChild(probe); "
        + "const want = getComputedStyle(probe).color; probe.remove(); const frame = document.querySelector(`.ni-widget[data-widget-id='${id}']`); "
        + "return frame !== null && getComputedStyle(frame).borderTopColor === want; }",
        new object[] { widget.ToString(CultureInfo.InvariantCulture), color }, new() { Timeout = 10_000,
            PollingInterval = 100 });

    /// <summary>Writes a color value into a widget's entry of the stored UI state file (the run is stopped).</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="widget">The widget.</param>
    /// <param name="color">The value to store.</param>
    private static void _SetStoredColor(string folder, long widget, int color)
    {
        string path = Path.Combine(folder, "ui-state.json");
        System.Text.Json.Nodes.JsonNode root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(
            path))!; // The run wrote a valid file.
        foreach (System.Text.Json.Nodes.JsonNode? entry in root["dashboard"]!.AsArray())
        {
            if (entry is not null && (long)entry["widget"]! == widget)
            {
                entry["color"] = color;
            }
        }

        File.WriteAllText(path, root.ToJsonString());
    }

    /// <summary>Gives A, B, C the relative shares <paramref name="a"/> : <paramref name="b"/> : <paramref name="c"/>
    /// with two
    /// <c>dashboard.resize</c> calls over REST (each keeps its pair's total, so the three columns keep
    /// theirs).</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="a">A's relative share.</param>
    /// <param name="b">B's relative share.</param>
    /// <param name="c">C's relative share.</param>
    /// <returns>A task.</returns>
    private static async Task _SetSharesAsync(UiSample sample, double a, double b, double c)
    {
        double[] shares = await _SharesAsync(sample);
        double total = shares[0] + shares[1] + shares[2];
        double targetA = total * a / (a + b + c);
        string first = (targetA / (shares[0] + shares[1])).ToString("R", CultureInfo.InvariantCulture);
        _ = await Shells.RunAsync(sample, "dashboard.resize", Invariant($"{{\"left\":{DashboardJourneys.A},\"right\":{DashboardJourneys.B},\"leftShare\":{first}}}"));
        string second = (b / (b + c)).ToString("R", CultureInfo.InvariantCulture);
        _ = await Shells.RunAsync(sample, "dashboard.resize", Invariant($"{{\"left\":{DashboardJourneys.B},\"right\":{DashboardJourneys.C},\"leftShare\":{second}}}"));
    }

    /// <summary>The width shares of <c>dashboard.read</c> in column order.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The shares.</returns>
    private static async Task<double[]> _SharesAsync(UiSample sample) => [.. (await DashboardJourneys.ReadAsync(sample))
        .Select(static item => item.Share)];

    /// <summary>Counts the entries of one command in the command log.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="name">The command name.</param>
    /// <returns>The count.</returns>
    private static async Task<int> _CountAsync(UiSample sample, string name)
    {
        using JsonDocument log = JsonDocument.Parse(await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":1000}"));
        return log.RootElement.GetProperty("entries").EnumerateArray().Count(entry => entry.GetProperty("name").GetString()
            == name);
    }

    /// <summary>Waits until two frames are equally wide (± 1 px); polls on an interval, since animation frames do not
    /// run in a
    /// background tab.</summary>
    /// <param name="page">The page.</param>
    /// <param name="left">The left widget.</param>
    /// <param name="right">The right widget.</param>
    /// <returns>A task.</returns>
    private static async Task _ExpectEqualAsync(IPage page, long left, long right) => _ = await page
        .WaitForFunctionAsync(
        "([l, r]) => { const w = (id) => document.querySelector(`.ni-widget[data-widget-id='${id}']`).getBoundingClientRect().width; "
        + "return Math.abs(w(l) - w(r)) <= 1; }",
        new object[] { left.ToString(CultureInfo.InvariantCulture), right.ToString(CultureInfo.InvariantCulture) },
        new() { Timeout = 10_000, PollingInterval = 100 });

    /// <summary>The width difference of two frames in px.</summary>
    /// <param name="page">The page.</param>
    /// <param name="left">The left widget.</param>
    /// <param name="right">The right widget.</param>
    /// <returns>The absolute difference.</returns>
    private static async Task<float> _WidthGapAsync(IPage page, long left, long right) =>
        Math.Abs((await DashboardJourneys.Frame(page, left).BoundingBoxAsync())!.Width
            - (await DashboardJourneys.Frame(page, right).BoundingBoxAsync())!.Width);

    /// <summary>Moves the pointer onto a widget's title and presses it (the start of a header drag).</summary>
    /// <param name="widget">The widget.</param>
    /// <returns>A task.</returns>
    private async Task _PressHeaderAsync(long widget)
    {
        LocatorBoundingBoxResult title = (await DashboardJourneys.Frame(Page, widget).Locator(".ni-widget-title").BoundingBoxAsync())!;
        await Page.Mouse.MoveAsync(title.X + 4, title.Y + (title.Height / 2));
        await Page.Mouse.DownAsync();
    }

    /// <summary>The horizontal center of the drop marker in page px.</summary>
    /// <param name="marker">The marker.</param>
    /// <returns>The center, or NaN while the marker is hidden.</returns>
    private static async Task<float> _CenterAsync(ILocator marker) => await marker.BoundingBoxAsync() is { } box
        ? box.X + (box.Width / 2)
        : float.NaN;

    /// <summary>A round trip through the window's circuit after a gesture: the dashboard menu opens and closes. A
    /// bridge call the
    /// gesture sent reaches the circuit before this click, so its command has started when the menu shows
    /// pressed.</summary>
    /// <param name="page">The page.</param>
    /// <returns>A task.</returns>
    private static async Task _SettleAsync(IPage page)
    {
        ILocator menu = page.Locator("[data-tool=dash-menu]");
        await menu.ClickAsync();
        await Assertions.Expect(menu).ToHaveAttributeAsync("aria-pressed", "true");
        await menu.ClickAsync();
        await Assertions.Expect(menu).ToHaveAttributeAsync("aria-pressed", "false");
    }

    #endregion
}
