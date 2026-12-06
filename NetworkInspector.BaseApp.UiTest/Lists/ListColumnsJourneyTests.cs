// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Lists;

/// <summary>Columns: resize by drag and by keys, a sort the owner applies, and cards at 320 px without sideways
/// scroll.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class ListColumnsJourneyTests : JourneyTest
{
    [Test, Property("Card", "TEST-LIST-COLUMNS")]
    public async Task ResizeByDragAndKeysSortAndCards()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListJourneys.OpenAsync(Page, sample);
        ILocator time = Page.Locator(".ni-list-colhead[data-column='0']");
        double before = (await time.BoundingBoxAsync())!.Width;

        // Drag the right edge of the Time header 80 px to the right.
        LocatorBoundingBoxResult handle = (await Page.Locator(".ni-list-colresize[data-column='0']").BoundingBoxAsync())!;
        float x = handle.X + (handle.Width / 2);
        float y = handle.Y + (handle.Height / 2);
        await Page.Mouse.MoveAsync(x, y);
        await Page.Mouse.DownAsync();
        await Page.Mouse.MoveAsync(x + 80, y, new() { Steps = 8 });
        await Page.Mouse.UpAsync();
        await ListJourneys.SettledAsync(Page);
        double dragged = (await time.BoundingBoxAsync())!.Width;

        // Focus the edge and press ArrowRight once: one rem wider.
        await Page.Locator(".ni-list-colresize[data-column='0']").FocusAsync();
        await Page.Keyboard.PressAsync("ArrowRight");
        await ListJourneys.SettledAsync(Page);
        double keyed = (await time.BoundingBoxAsync())!.Width;
        double rem = await Page.EvaluateAsync<double>("() => parseFloat(getComputedStyle(document.documentElement).fontSize)");

        // Click the Size header: the sample sorts, the smallest size comes first, the header says ascending.
        ILocator size = Page.Locator(".ni-list-colhead[data-column='1']");
        await size.Locator(".ni-list-sort").ClickAsync();
        await Assertions.Expect(size).ToHaveAttributeAsync("aria-sort", "ascending");
        await ListJourneys.SettledAsync(Page);
        string? firstSize = await ListJourneys.Row(Page, 0).Locator(".ni-list-cell").Nth(1).TextContentAsync();
        await ShotAsync(Page, "list-1920-columns");

        // At 320 × 568 every row is a card with label and value pairs, and the page does not scroll sideways.
        await Page.SetViewportSizeAsync(320, 568);
        await ListJourneys.OpenAsync(Page, sample);
        string display = await ListJourneys.Row(Page, 0).EvaluateAsync<string>("(row) => getComputedStyle(row).display");
        string label = await ListJourneys.Row(Page, 0).Locator(".ni-list-cell").Nth(0)
            .EvaluateAsync<string>("(cell) => getComputedStyle(cell, '::before').content");
        bool fits = await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth");
        await ShotAsync(Page, "list-320-cards");

        await Assert.That(Math.Abs(dragged - before - 80)).IsLessThanOrEqualTo(1).Because(Invariant(
            $"{before} → {dragged}"));
        await Assert.That(Math.Abs(keyed - dragged - rem)).IsLessThanOrEqualTo(1).Because(Invariant(
            $"{dragged} → {keyed}"));
        await Assert.That(firstSize?.Trim()).IsEqualTo("40");
        await Assert.That(display).IsEqualTo("block");
        await Assert.That(label).IsEqualTo("\"Time\"");
        await Assert.That(fits).IsTrue();
    }

    [Test]
    public async Task GripLeavesTheNextTitleReadable()
    {
        // The sample's Lists page at 1920 × 1080: the columns Size, Description are the headers 1, 2; Size is
        // end-aligned, so its title
        // and its grip both sit at its end, right before the start of the Description title.
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListJourneys.OpenAsync(Page, sample);
        GripFacts mouse = await _GripFactsAsync(Page);

        // Touch: the coarse pointer widens the grip to the coarse target; it stays inside its header all the same.
        await using IBrowserContext touch = await Browser.NewContextAsync(
            new() { HasTouch = true, ViewportSize = new() { Width = 1920, Height = 1080 } });
        IPage touchPage = await touch.NewPageAsync();
        await ListJourneys.OpenAsync(touchPage, sample);
        GripFacts coarse = await _GripFactsAsync(touchPage);

        await Assert.That(mouse.Inside).IsTrue().Because(mouse.Boxes);
        await Assert.That(mouse.Hit).IsEqualTo(_NextTitle).Because(mouse.Boxes);
        await Assert.That(mouse.GripWidth).IsGreaterThanOrEqualTo(24).Because(mouse.Boxes);
        await Assert.That(coarse.Inside).IsTrue().Because(coarse.Boxes);
        await Assert.That(coarse.Hit).IsEqualTo(_NextTitle).Because(coarse.Boxes);
        await Assert.That(coarse.GripWidth).IsGreaterThanOrEqualTo(40).Because(coarse.Boxes);
        await Assert.That(mouse.EndOffset).IsLessThanOrEqualTo(2).Because(mouse.Boxes);
        await Assert.That(coarse.EndOffset).IsLessThanOrEqualTo(2).Because(coarse.Boxes);
    }

    /// <summary>The title of the column after Size, in English. Sync: <c>SampleTexts.ColumnDescription</c>.</summary>
    private const string _NextTitle = "Description of the frame";

    /// <summary>What the grip test reads on one page.</summary>
    /// <param name="Inside">Whether the Size grip lies inside the Size header (± 0.5 px).</param>
    /// <param name="Hit">The text of the column title at the start of the Description title (2 px in, vertical center);
    /// empty when
    /// the point hits no title.</param>
    /// <param name="GripWidth">The width of the Size grip, in CSS px.</param>
    /// <param name="EndOffset">How far the end of the first row's Size value lies from the end of the Size title, in
    /// CSS px.</param>
    /// <param name="Boxes">The header, grip, and title boxes as text, for the failure message.</param>
    private sealed record GripFacts(bool Inside, string Hit, double GripWidth, double EndOffset, string Boxes);

    /// <summary>Reads the Size grip and the Description title of the sample's Lists page in table form.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The facts.</returns>
    /// <remarks>
    /// Sync: samples/Sample.Application/Lists/ListsPage.razor (the end-aligned column <c>size</c> before
    /// <c>description</c>,
    /// the columns 1 and 2 after <c>time</c>).</remarks>
    private static async Task<GripFacts> _GripFactsAsync(IPage page)
    {
        ILocator size = page.Locator(".ni-list-colhead[data-column='1']");
        ILocator nextTitle = page.Locator(".ni-list-colhead[data-column='2'] .ni-list-coltitle");
        await Assertions.Expect(nextTitle).ToBeVisibleAsync();
        LocatorBoundingBoxResult head = (await size.BoundingBoxAsync())!;
        LocatorBoundingBoxResult grip = (await size.Locator(".ni-list-colresize").BoundingBoxAsync())!;
        LocatorBoundingBoxResult title = (await nextTitle.BoundingBoxAsync())!;
        bool inside = grip.X >= head.X - 0.5 && grip.X + grip.Width <= head.X + head.Width + 0.5
            && grip.Y >= head.Y - 0.5 && grip.Y + grip.Height <= head.Y + head.Height + 0.5;

        // The topmost element at the start of the Description title must belong to a title, not to the Size grip above
        // it.
        string hit = await nextTitle.EvaluateAsync<string>("(title) => { const box = title.getBoundingClientRect();"
            + " return document.elementFromPoint(box.left + 2, box.top + (box.height / 2))"
            + "?.closest('.ni-list-coltitle')?.textContent?.trim() ?? ''; }");
        // The end-aligned Size value ends where the Size title ends: the cell keeps the header's end padding for the
        // grip.
        double sizeTitleEnd = await size.Locator(".ni-list-coltitle").EvaluateAsync<double>("(title) => title.getBoundingClientRect().right");
        double sizeValueEnd = await page.Locator(".ni-list-window .ni-list-row").First.EvaluateAsync<double>(
            "(row) => row.querySelectorAll('[role=gridcell]')[1].querySelector('.ni-list-text').getBoundingClientRect().right");
        string boxes = Invariant($"head {head.X:F1}+{head.Width:F1}, grip {grip.X:F1}+{grip.Width:F1}, title {title.X:F1}+{title.Width:F1},")
            + Invariant($" size title end {sizeTitleEnd:F1}, size value end {sizeValueEnd:F1}");
        return new GripFacts(inside, hit, grip.Width, Math.Abs(sizeTitleEnd - sizeValueEnd), boxes);
    }
}

/// <summary>The accessibility contract of a 64-bit list: name, headers, row count and positions, and the focus ring
/// under owner styles.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class ListAccessibilityJourneyTests : JourneyTest
{
    [Test, Property("Card", "TEST-LIST-A11Y")]
    public async Task RowPositionsHeadersAndFocusRing()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 1080);
        await ListJourneys.OpenAsync(Page, sample);
        ILocator list = ListJourneys.List(Page);

        // 10^10 rows, scrolled to row 5,000,000,000 (0-based), the keyboard row there.
        await ListJourneys.SetCountAsync(Page, 10_000_000_000);
        await ListJourneys.GoToAsync(Page, "5,000,000,001");
        string snapshot = await Page.Locator(".ni-list-frame").AriaSnapshotAsync();
        string? count = await list.GetAttributeAsync("data-count");
        string? rowCount = await list.GetAttributeAsync("aria-rowcount");
        string? description = await list.GetAttributeAsync("aria-description");
        int bigRowIndexes = await Page.Locator(".ni-list-row[aria-rowindex]").CountAsync();

        // 1,000 rows: the row count and each rendered row's position.
        await ListJourneys.SetCountAsync(Page, 1_000);
        string? smallCount = await list.GetAttributeAsync("aria-rowcount");
        bool positions = await Page.EvaluateAsync<bool>(
            "() => [...document.querySelectorAll('.ni-list-row')].every((row) => Number(row.getAttribute('aria-rowindex')) === Number(row.dataset.index) + 1)");

        // The styled variant keeps the focus ring after ArrowDown.
        await Page.Locator("[data-test=list-styled]").CheckAsync();
        await ListJourneys.FocusAsync(Page);
        await ListJourneys.PressAsync(Page, "ArrowDown");
        ILocator active = Page.Locator(".ni-list-row[data-active=true]");
        string ring = await active.EvaluateAsync<string>("(row) => getComputedStyle(row, '::after').boxShadow");
        string outline = await active.EvaluateAsync<string>("(row) => getComputedStyle(row).outlineStyle");
        await ShotAsync(Page, "list-1280-styled-focus");

        await Assert.That(snapshot).Contains("grid \"Lists\"");
        foreach (string header in new[] { "#", "Time", "Size", "Info" })
        {
            await Assert.That(snapshot).Contains(Invariant($"columnheader \"{header}"));
        }

        await Assert.That(count).IsEqualTo("10000000000");
        await Assert.That(rowCount).IsEqualTo("-1");
        await Assert.That(description).IsEqualTo("Row 5,000,000,001 of 10,000,000,000");
        await Assert.That(bigRowIndexes).IsEqualTo(0);
        await Assert.That(smallCount).IsEqualTo("1000");
        await Assert.That(positions).IsTrue();
        await Assert.That(ring).IsNotEqualTo("none");
        await Assert.That(outline).IsEqualTo("none");
    }
}

/// <summary>Rows of one to three lines: the exact end below the threshold, a thumb jump to the middle of 10^9 rows
/// above it.</summary>
/// <remarks>Not in parallel: measures time in the page; other sample processes break the budget.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
[NotInParallel]
public sealed class ListRowHeightJourneyTests : JourneyTest
{
    [Test, Property("Card", "TEST-LIST-ROW-HEIGHT")]
    public async Task ExactEndAndAFastJumpWithoutGaps()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Context.AddInitScriptAsync(ListProbes.Script);
        await Page.SetViewportSizeAsync(1280, 1080);
        await ListJourneys.OpenAsync(Page, sample);
        _ = await Page.Locator("[data-test=list-kind]").SelectOptionAsync("mixed");
        await Assertions.Expect(ListJourneys.List(Page)).ToHaveAttributeAsync("data-heights", "measured");
        await ListJourneys.SettledAsync(Page);

        // 1,000 rows: End shows row 1,000 with its bottom on the view's bottom.
        await ListJourneys.FocusAsync(Page);
        await ListJourneys.PressAsync(Page, "End");
        (string _, string last, double overhang) = await ListJourneys.VisibleAsync(Page);

        // 10^9 rows: a thumb drag to the middle shows rows around 500,000,000 within 200 ms, without gaps.
        _ = await Page.Locator("[data-test=mixed-count]").SelectOptionAsync("1000000000");
        await Assertions.Expect(ListJourneys.List(Page)).ToHaveAttributeAsync("data-count", "1000000000");
        await ListJourneys.SettledAsync(Page);
        await ListProbes.ResetAsync(Page);
        LocatorBoundingBoxResult track = (await Page.Locator(".ni-list-track").BoundingBoxAsync())!;
        LocatorBoundingBoxResult thumb = (await Page.Locator(".ni-list-thumb").BoundingBoxAsync())!;
        float x = thumb.X + (thumb.Width / 2);
        await Page.Mouse.MoveAsync(x, thumb.Y + 2);
        await Page.Mouse.DownAsync();
        // The grab point moves so the thumb's middle lands on the track's middle (share 0.5).
        await Page.Mouse.MoveAsync(x, track.Y + (track.Height / 2) - (thumb.Height / 2) + 2, new() { Steps = 4 });
        await Page.Mouse.UpAsync();
        await ListJourneys.SettledAsync(Page);
        (string first, string _, double _) = await ListJourneys.VisibleAsync(Page);
        (int acks, double slowest) = await ListProbes.AcksAsync(Page);
        (int frames, int bad, string problem) = await ListProbes.FramesAsync(Page);
        string state = await ListJourneys.StateAsync(Page);
        await ShotAsync(Page, "list-1280-mixed-middle");

        await Assert.That(last).IsEqualTo("999").Because(state);
        await Assert.That(Math.Abs(overhang)).IsLessThanOrEqualTo(0.5);
        await Assert.That(Math.Abs(long.Parse(first, CultureInfo.InvariantCulture) - 500_000_000)).IsLessThanOrEqualTo(
            5_000_000);
        await Assert.That(acks).IsGreaterThan(0);
        await Assert.That(slowest).IsLessThanOrEqualTo(200);
        await Assert.That(frames).IsGreaterThan(0);
        await Assert.That(bad).IsEqualTo(0).Because(problem);
    }
}

/// <summary>Lists and Ten lists never scroll sideways at the four widths of the width policy.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class ListWidthJourneyTests : JourneyTest
{
    [Test]
    [Arguments(320, 568)]
    [Arguments(744, 900)]
    [Arguments(1440, 900)]
    [Arguments(1920, 1080)]
    public async Task NoSidewaysScroll(int width, int height)
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(width, height);
        List<string> wide = [];
        foreach (string page in new[] { "lists", "ten-lists" })
        {
            await JourneyTest.OpenInteractiveAsync(Page, new Uri(sample.Root, page).AbsoluteUri);
            await Page.Locator(".ni-list").First.WaitForAsync();
            if (!await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth"))
            {
                wide.Add(page);
            }
        }

        await Assert.That(wide).IsEmpty();
    }
}
