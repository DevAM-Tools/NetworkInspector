// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The details panel of the base list pages: it folds out at the bottom of the page at every width, follows
/// the selection,
/// gives long text a scroll area and a Copy tool, keeps a share of the page height per page, keeps the list usable
/// above it on a
/// phone, opens from Details in each entry's menu, and says when its entry is gone.</summary>
/// <remarks>Host effect: Contained. Each test runs the sample in the test process and drives a headless browser; the
/// clipboard is the
/// in-page stand-in (<see cref="PageClipboard"/>), so the person's clipboard stays untouched.
/// Sync: the data-test hooks of
/// Components/Shared/DetailsPanel.razor (details-split, details-panel, details-divider, details-close, details-copy,
/// details-gone,
/// details-none), the top-row tool data-tool=details, and the entry's menu of the base pages
/// (<see cref="ListPageJourneys"/>).</remarks>
[Category("Slow")] // Slow by design: a browser and in-process samples.
public sealed class DetailsPanelTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>Replaces the browser clipboard with the in-page stand-in before the first page loads.</summary>
    /// <returns>A task.</returns>
    [Before(Test)]
    public Task UseThePageClipboardAsync() => PageClipboard.InstallAsync(Context);

    /// <summary>The root of the list and its details panel; <c>data-open</c> says whether the panel is open.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Split(IPage page) => page.Locator("[data-test=details-split]");

    /// <summary>The details panel at the bottom of the page.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Panel(IPage page) => page.Locator("[data-test=details-panel]");

    /// <summary>The divider above the panel; <c>aria-valuenow</c> is the panel's share of the page height in
    /// percent.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Divider(IPage page) => page.Locator("[data-test=details-divider]");

    /// <summary>The value of one field in the panel.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="field">The field id, for example <c>exception</c>.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Field(IPage page, string field) => _Panel(page).Locator(Invariant($"dd[data-field={field}]"));

    /// <summary>The first read row of the list that shows <paramref name="text"/>.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="text">A text of the row.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Row(IPage page, string text) => page.Locator(".ni-list-row[data-state='ready']", new() { HasText = text }).First;

    /// <summary>Starts the sample with accepted licenses, waits until its own plugin finished its start (so no greeting
    /// arrives later),
    /// and, for a positive <paramref name="notes"/>, replaces the messages by the distinct Infos <c>note 1</c> to
    /// <c>note {notes}</c>.</summary>
    /// <param name="notes">The count of notes; 0 keeps the messages of the start.</param>
    /// <param name="stackTraces">Whether the run starts with <c>messages.stackTraces</c> on, so a message keeps the
    /// stack trace of its
    /// exception; off like the default otherwise.</param>
    /// <returns>The sample.</returns>
    private static async Task<UiSample> _StartAsync(int notes, bool stackTraces = false)
    {
        UiSample sample = stackTraces
            ? await Shells.StartAcceptedAsync("--set", "messages.stackTraces=true")
            : await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        if (notes > 0)
        {
            using (JsonDocument cleared = await sample.PostCommandAsync("messages.clear", "{}", "confirm=true"))
            {
                UiSample.ThrowUnlessOk(cleared);
            }

            _ = await Shells.RunAsync(sample, "sample.messages.emit", Invariant($"{{\"text\":\"note\",\"count\":{notes},\"distinct\":true}}"));
        }

        return sample;
    }

    /// <summary>Waits until the panel of the shown page is open and visible.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>A task.</returns>
    private static async Task _ExpectOpenAsync(IPage page)
    {
        await Assertions.Expect(_Split(page)).ToHaveAttributeAsync("data-open", "true");
        await Assertions.Expect(_Panel(page)).ToBeVisibleAsync();
    }

    /// <summary>Waits until the panel of the shown page is closed: the root says so and no panel renders.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>A task.</returns>
    private static async Task _ExpectClosedAsync(IPage page)
    {
        await Assertions.Expect(_Split(page)).ToHaveAttributeAsync("data-open", "false");
        await Assertions.Expect(_Panel(page)).ToHaveCountAsync(0);
    }

    /// <summary>Waits until the list has the focus with the row <paramref name="rowId"/> as its active descendant (the
    /// list moves the
    /// focus by <c>aria-activedescendant</c>, so the row itself is never the focused element).</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="rowId">The id of the row.</param>
    /// <returns>A task.</returns>
    private static async Task _ExpectFocusOnRowAsync(IPage page, string? rowId)
    {
        await Assert.That(rowId).IsNotNull();
        ILocator list = page.Locator(".ni-list").First;
        await Assertions.Expect(list).ToBeFocusedAsync();
        await Assertions.Expect(list).ToHaveAttributeAsync("aria-activedescendant", rowId!); // Non-null: asserted above.
    }

    /// <summary>The box of a shown element.</summary>
    /// <param name="locator">The element.</param>
    /// <returns>The box in CSS px of the viewport.</returns>
    /// <exception cref="InvalidOperationException">The element is not shown.</exception>
    private static async Task<LocatorBoundingBoxResult> _BoxAsync(ILocator locator) =>
        await locator.BoundingBoxAsync()
            ?? throw new InvalidOperationException("The element has no box: it is not shown.");

    /// <summary>Checks that the open panel lies below the list: its top is at or under the bottom of the list
    /// frame.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>A task.</returns>
    private static async Task _AssertBelowTheListAsync(IPage page)
    {
        LocatorBoundingBoxResult list = await _BoxAsync(page.Locator(".ni-list-frame").First);
        LocatorBoundingBoxResult panel = await _BoxAsync(_Panel(page));

        await Assert.That(list.Height).IsGreaterThan(0);
        await Assert.That(panel.Y).IsGreaterThanOrEqualTo(list.Y + list.Height - 1)
            .Because(Invariant($"panel top {panel.Y}, list {list.Y} to {list.Y + list.Height}"));
    }

    /// <summary>Checks that the open panel takes the lower half of the split: it ends at the split's bottom, and its
    /// height is
    /// between 40 % and 60 % of the split's (the divider's track and the rounding of the rows stay inside that
    /// band).</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>A task.</returns>
    private static async Task _AssertLowerHalfAsync(IPage page)
    {
        LocatorBoundingBoxResult split = await _BoxAsync(_Split(page));
        LocatorBoundingBoxResult panel = await _BoxAsync(_Panel(page));
        string boxes = Invariant($"split {split.Y} + {split.Height}, panel {panel.Y} + {panel.Height}");

        await Assert.That(panel.Y + panel.Height).IsGreaterThanOrEqualTo(split.Y + split.Height - 1).Because(boxes);
        await Assert.That((double)panel.Height).IsGreaterThanOrEqualTo(split.Height * 0.4).Because(boxes);
        await Assert.That((double)panel.Height).IsLessThanOrEqualTo(split.Height * 0.6).Because(boxes);
    }

    /// <summary>The script that finds the smallest index of the rows that show inside the list's box, or -1 when none
    /// shows.</summary>
    private const string _FirstShownRowScript = """
        () => {
          const list = document.querySelector('[data-test=details-split] .ni-list').getBoundingClientRect();
          const shown = [...document.querySelectorAll('[data-test=details-split] .ni-list-row')]
            .filter((row) => { const box = row.getBoundingClientRect(); return box.height > 0 && box.bottom > list.top + 1 && box.top < list.bottom - 1; })
            .map((row) => Number(row.dataset.index));
          return shown.length > 0 ? Math.min(...shown) : -1;
        }
        """;

    /// <summary>Counts the list rows that show above the panel at least in part: at least a quarter of the row's height
    /// lies inside
    /// the list's box and above the panel's top. A phone card is three lines high, so at 320 × 568 the lower half of
    /// the page leaves
    /// one card in full and the next one in part; a sliver of a row at the edge does not count.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The count.</returns>
    private static Task<int> _RowsVisibleAboveThePanelAsync(IPage page) => page.EvaluateAsync<int>("""
        () => {
          const split = document.querySelector('[data-test=details-split]');
          const panel = split.querySelector('[data-test=details-panel]').getBoundingClientRect();
          const list = split.querySelector('.ni-list').getBoundingClientRect();
          const bottom = Math.min(list.bottom, panel.top);
          return [...split.querySelectorAll('.ni-list-row')].filter((row) => {
            const box = row.getBoundingClientRect();
            return box.height > 0 && Math.min(box.bottom, bottom) - Math.max(box.top, list.top) >= box.height / 4;
          }).length;
        }
        """);

    /// <summary>The boxes of the page area, the split, the list, the panel, and the first rendered rows, as text for a
    /// failure
    /// message, so a layout that fails a size check says why without a trace.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The text: <c>name top+height</c> per box, in CSS px of the viewport.</returns>
    private static Task<string> _LayoutAsync(IPage page) => page.EvaluateAsync<string>("""
        () => {
          const box = (name, e) => {
            if (!e) { return `${name} none`; }
            const b = e.getBoundingClientRect();
            return `${name} ${Math.round(b.top)}+${Math.round(b.height)}`;
          };
          const rows = [...document.querySelectorAll('[data-test=details-split] .ni-list-row')].slice(0, 4).map((row) => box(`row ${row.dataset.index}`, row));
          return [box('area', document.querySelector('.ni-page-area')), box('split', document.querySelector('[data-test=details-split]')),
            box('list', document.querySelector('[data-test=details-split] .ni-list')), box('panel', document.querySelector('[data-test=details-panel]')),
            ...rows].join(', ');
        }
        """);

    /// <summary>The shape of a newest-first list: the top row's title and the count of ready rows; a new entry changes
    /// it.</summary>
    /// <param name="rows">The ready rows of the list.</param>
    /// <returns>The top title and the row count.</returns>
    private static async Task<(string Top, int Count)> _ListShapeAsync(ILocator rows) =>
        ((await rows.First.Locator(".ni-entry-title").InnerTextAsync()).Trim(), await rows.CountAsync());

    /// <summary>The first read row that shows in full inside the list's box (a cut row at the top would take no
    /// click).</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The row.</returns>
    /// <exception cref="InvalidOperationException">No row shows in full.</exception>
    private static async Task<ILocator> _FirstWholeRowAsync(IPage page)
    {
        int index = await page.EvaluateAsync<int>("""
            () => {
              const list = document.querySelector('[data-test=details-split] .ni-list').getBoundingClientRect();
              const whole = [...document.querySelectorAll('[data-test=details-split] .ni-list-row[data-state=ready]')]
                .filter((row) => {
                  const box = row.getBoundingClientRect();
                  return box.height > 0 && box.top >= list.top - 1 && box.bottom <= list.bottom + 1;
                })
                .map((row) => Number(row.dataset.index));
              return whole.length > 0 ? Math.min(...whole) : -1;
            }
            """);
        return index >= 0
            ? page.Locator(Invariant($"[data-test=details-split] .ni-list-row[data-index='{index}'][data-state='ready']"))
            : throw new InvalidOperationException("No row of the list shows in full.");
    }

    /// <summary>Scrolls the list above the open panel with the wheel and waits until its first shown row is a later
    /// one.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The first shown row before and after the scroll.</returns>
    private static async Task<(int Before, int After)> _ScrollTheListAsync(IPage page)
    {
        int before = await page.EvaluateAsync<int>(_FirstShownRowScript);
        await page.Locator("[data-test=details-split] .ni-list").First.HoverAsync(new() { Position = new() { X = 8, Y = 8 } });
        await page.Mouse.WheelAsync(0, 400);
        _ = await page.WaitForFunctionAsync(Invariant($"(before) => ({_FirstShownRowScript})() > before"), before, new() { Timeout = 5_000 });
        return (before, await page.EvaluateAsync<int>(_FirstShownRowScript));
    }

    #endregion

    #region Opening, following, and copying

    [Test, Property("Card", "TEST-UI-MASTER-DETAIL")]
    public async Task PanelOpensAtTheBottomFollowsTheSelectionAndCopies()
    {
        // The three entries of the card: the sample plugin's Error with an exception, a failed job, and a refused call;
        // with
        // messages.stackTraces on, so the thrown exception's message keeps its stack trace.
        await using UiSample sample = await _StartAsync(0, stackTraces: true);
        _ = await Shells.RunAsync(sample, "sampleplugin.fail");
        _ = await Shells.RunAsync(sample, "sample.job.fail");
        string amount = new('7', 400);
        using JsonDocument refused = await sample.PostCommandAsync("sample.counter.add", "{\"amount\":\"" + amount + "\"}");

        // A command that throws: the pipeline emits its thrown exception, so this message carries a stack trace.
        using JsonDocument thrown = await sample.PostCommandAsync("sample.counter.fail", "{}");
        await Page.SetViewportSizeAsync(1920, 1080);

        // The job fails on its own thread after three steps: wait for its failed row, so whatever it emits is in before
        // Messages opens.
        await ListPageJourneys.OpenAsync(Page, sample, "jobs");
        ILocator failedJob = _Row(Page, "Failing demo");
        await Assertions.Expect(failedJob.Locator(".ni-entry[data-tone='failed'] .ni-entry-state", new() { HasTextRegex = new Regex("^failed$") }))
            .ToHaveCountAsync(1);

        // Messages: no panel at first.
        await ListPageJourneys.OpenAsync(Page, sample, "messages");
        await _ExpectClosedAsync(Page);

        // Enter on the selected Error: the panel opens below the list with the full text and the exception in a scroll
        // area of its own.
        ILocator error = _Row(Page, "Sample failed");
        await error.ClickAsync();
        await Page.Keyboard.PressAsync("Enter");
        await _ExpectOpenAsync(Page);
        await Assertions.Expect(Page.GetByRole(AriaRole.Complementary, new() { Name = "Message details" })).ToBeVisibleAsync();
        await Assertions.Expect(_Field(Page, "text")).ToHaveTextAsync("Sample failed");
        await Assertions.Expect(_Field(Page, "exception")).ToContainTextAsync("sample failure");
        await _AssertBelowTheListAsync(Page);
        bool ownScrollArea = await _Field(Page, "exception").EvaluateAsync<bool>(
            "dd => [dd, ...dd.querySelectorAll('*')].some(e => ['auto', 'scroll'].includes(getComputedStyle(e).overflowY))");
        int clipped = await _Panel(Page).EvaluateAsync<int>(
            "p => [...p.querySelectorAll('dd, pre')].filter(e => e.scrollWidth > e.clientWidth + 1).length");

        // The list stays usable above the panel: a click on another row shows that row, a click back shows the Error
        // again.
        await _Row(Page, "Sample plugin recovered").ClickAsync();
        await Assertions.Expect(_Field(Page, "text")).ToHaveTextAsync("Sample plugin recovered");
        await error.ClickAsync();
        await Assertions.Expect(_Field(Page, "text")).ToHaveTextAsync("Sample failed");

        // Copy puts the exception with its stack trace on the clipboard: the whole text the field shows.
        await _Panel(Page).Locator("[data-test=details-copy][data-field=exception]").ClickAsync();
        _ = await PageClipboard.WaitForTextAsync(Page);
        string copied = (await PageClipboard.ReadAsync(Page)).ReplaceLineEndings("\n").Trim();
        string shownException = (await _Field(Page, "exception").InnerTextAsync()).ReplaceLineEndings("\n");

        // Arrow down moves the selection: the panel shows the next entry. Escape closes it; the focus is on the
        // selected row.
        await Page.Locator(".ni-list").First.FocusAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        ILocator selected = Page.Locator(".ni-list-row[aria-selected='true']");
        await Assertions.Expect(selected).ToHaveCountAsync(1);
        await Assertions.Expect(selected).Not.ToContainTextAsync("Sample failed");
        string nextText = (await selected.Locator(".ni-entry-title").InnerTextAsync()).Trim();
        await Assertions.Expect(_Field(Page, "text")).ToHaveTextAsync(nextText);
        string? nextId = await selected.GetAttributeAsync("id");
        await Page.Keyboard.PressAsync("Escape");
        await _ExpectClosedAsync(Page);
        await _ExpectFocusOnRowAsync(Page, nextId);

        // A double click and the context menu entry Details open the same panel.
        await error.DblClickAsync();
        await _ExpectOpenAsync(Page);
        await Assertions.Expect(_Field(Page, "text")).ToHaveTextAsync("Sample failed");
        await Page.Keyboard.PressAsync("Escape");
        await _ExpectClosedAsync(Page);
        await error.ClickAsync(new() { Button = MouseButton.Right });
        await Page.Locator("[data-test=context-menu] [role=menuitem]", new() { HasText = "Details" }).ClickAsync();
        await _ExpectOpenAsync(Page);
        await Assertions.Expect(_Field(Page, "text")).ToHaveTextAsync("Sample failed");

        // The thrown exception's message: the field stack shows its frames, and Copy on it puts the stack trace on the
        // clipboard.
        await _Row(Page, "sample.counter.fail").ClickAsync();
        await Assertions.Expect(_Field(Page, "stack")).ToContainTextAsync("at ");
        await PageClipboard.WriteAsync(Page, string.Empty);
        await _Panel(Page).Locator("[data-test=details-copy][data-field=stack]").ClickAsync();
        _ = await PageClipboard.WaitForTextAsync(Page);
        string copiedStack = (await PageClipboard.ReadAsync(Page)).ReplaceLineEndings("\n").Trim();
        string shownStack = (await _Field(Page, "stack").InnerTextAsync()).ReplaceLineEndings("\n");

        // Jobs: the failed job's panel shows the failure reason, below the list.
        await ListPageJourneys.OpenAsync(Page, sample, "jobs");
        await failedJob.ClickAsync();
        await Assertions.Expect(failedJob).ToHaveAttributeAsync("aria-selected", "true");
        await Page.Keyboard.PressAsync("Enter");
        await _ExpectOpenAsync(Page);
        await Assertions.Expect(_Field(Page, "failure")).ToContainTextAsync("The failing demo job failed after three steps, as it was asked to.");
        await _AssertBelowTheListAsync(Page);

        // Commands: the refused call's panel shows its full parameters, below the list.
        // The entry shows the call's name and outcome; its parameters show in the panel.
        await ListPageJourneys.OpenAsync(Page, sample, "commands");
        ILocator refusedRow = Page.Locator(".ni-list-row[data-state='ready']")
            .Filter(new() { Has = Page.Locator(".ni-entry-title", new() { HasTextRegex = new Regex("^sample\\.counter\\.add$") }) })
            .Filter(new() { Has = Page.Locator(".ni-entry-state", new() { HasTextRegex = new Regex("^refused$") }) });
        await refusedRow.ClickAsync();
        if (await refusedRow.GetAttributeAsync("aria-selected") != "true")
        {
            await refusedRow.ClickAsync();
        }

        await Assertions.Expect(refusedRow).ToHaveAttributeAsync("aria-selected", "true");
        await Page.Keyboard.PressAsync("Enter");
        await _ExpectOpenAsync(Page);
        await Assertions.Expect(_Field(Page, "parameters")).ToContainTextAsync(amount);
        await _AssertBelowTheListAsync(Page);

        await Assert.That(refused.RootElement.GetProperty("ok").GetBoolean()).IsFalse();
        await Assert.That(ownScrollArea).IsTrue();
        await Assert.That(clipped).IsEqualTo(0);
        await Assert.That(copied).Contains("sample failure");
        await Assert.That(shownException).Contains(copied);
        await Assert.That(thrown.RootElement.GetProperty("ok").GetBoolean()).IsFalse();
        await Assert.That(copiedStack).Contains("at ");
        await Assert.That(shownStack).Contains(copiedStack);
    }

    #endregion

    #region Share, stored state, and phone form

    [Test, Property("Card", "TEST-UI-MASTER-DETAIL-NARROW")]
    public async Task ShareIsBoundedStoredPerPageAndKeepsTheListAboveOnAPhone()
    {
        await using UiSample sample = await _StartAsync(10);
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "messages");
        await _Row(Page, "note 2").ClickAsync();
        await Page.Keyboard.PressAsync("Enter");
        await _ExpectOpenAsync(Page);

        // Dragged up to the top of the window: the largest share the page allows, and at least three list rows stay in
        // full above.
        await _DragDividerToAsync(Page, 0);
        await Assertions.Expect(_Divider(Page)).ToHaveAttributeAsync("aria-valuenow", "85");
        int rowsAbove = await _RowsShownAboveThePanelAsync(Page);

        // Dragged down to the bottom of the window: the smallest share; the close tool and one text line stay visible
        // in the panel.
        await _DragDividerToAsync(Page, 1080);
        await Assertions.Expect(_Divider(Page)).ToHaveAttributeAsync("aria-valuenow", "15");
        LocatorBoundingBoxResult smallest = await _BoxAsync(_Panel(Page));
        LocatorBoundingBoxResult close = await _BoxAsync(_Panel(Page).Locator("[data-test=details-close]"));
        LocatorBoundingBoxResult line = await _BoxAsync(_Panel(Page).Locator("dt").First);

        // After a reload the panel is closed; Enter opens it at the last share.
        _ = await Page.ReloadAsync();
        await Page.Locator(InteractiveShell).First.WaitForAsync();
        await Page.Locator("[data-test=messages-page]").WaitForAsync();
        await _ExpectClosedAsync(Page);
        await _Row(Page, "note 2").ClickAsync();
        await Page.Keyboard.PressAsync("Enter");
        await _ExpectOpenAsync(Page);
        await Assertions.Expect(_Divider(Page)).ToHaveAttributeAsync("aria-valuenow", "15");

        // Jobs keeps its own state: closed, and opened at its own share, the default: half of the page height.
        await ListPageJourneys.OpenAsync(Page, sample, "jobs");
        await _ExpectClosedAsync(Page);
        await Page.Locator(".ni-list-row[data-state='ready']").First.ClickAsync();
        await Page.Keyboard.PressAsync("Enter");
        await _ExpectOpenAsync(Page);
        await Assertions.Expect(_Divider(Page)).ToHaveAttributeAsync("aria-valuenow", "50");

        // At 390 × 844 the panel opens below the list at half the page height. Messages keep the smallest share the
        // drag above stored,
        // so an agent sets their share back to half first (the stored share is the person's, the phone form is what
        // this part proves).
        _ = await Shells.RunAsync(sample, "ui.details.resize", "{\"page\":\"messages\",\"share\":0.5}");
        await Page.SetViewportSizeAsync(390, 844);
        await ListPageJourneys.OpenAsync(Page, sample, "messages");

        // Ten cards are taller than the phone's list view: Home on the focused list shows the newest one at the top
        // first.
        await Page.Locator(".ni-list").First.FocusAsync();
        await Page.Keyboard.PressAsync("Home");
        await Assertions.Expect(Page.Locator(".ni-list").First).ToHaveAttributeAsync("data-anchor", "0");
        await Assertions.Expect(Page.Locator(".ni-list").First).ToHaveAttributeAsync("data-offset", "0");
        await Assertions.Expect(_Row(Page, "note 10")).ToBeInViewportAsync(new() { Ratio = 1 });
        await _Row(Page, "note 10").ClickAsync();
        await Page.Keyboard.PressAsync("Enter");
        await _ExpectOpenAsync(Page);
        await Assertions.Expect(_Field(Page, "text")).ToHaveTextAsync("note 10");
        await _AssertBelowTheListAsync(Page);
        await _AssertLowerHalfAsync(Page);
        LocatorBoundingBoxResult list = await _BoxAsync(Page.Locator(".ni-list-frame").First);
        bool listOnTop = await Page.EvaluateAsync<bool>("([x, y]) => !!document.elementFromPoint(x, y)?.closest('.ni-details-list')",
            new[] { (double)(list.X + (list.Width / 2)), (double)(list.Y + (list.Height
                / 2)) }); // Doubles: Playwright sends a float as an object.
        int phoneRowsAbove = await _RowsShownAboveThePanelAsync(Page);

        // The list above the panel scrolls, and a click on a row it shows now shows that row in the panel; the page
        // does not scroll
        // sideways; Escape returns the focus to the row.
        (int firstBefore, int firstAfter) = await _ScrollTheListAsync(Page);
        ILocator row = await _FirstWholeRowAsync(Page);
        string rowText = (await row.Locator(".ni-entry-title").InnerTextAsync()).Trim();
        await row.Locator(".ni-entry-title").ClickAsync();
        await Assertions.Expect(_Field(Page, "text")).ToHaveTextAsync(rowText);
        string? rowId = await row.GetAttributeAsync("id");
        int sideways = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
        await Page.Keyboard.PressAsync("Escape");
        await _ExpectClosedAsync(Page);
        await _ExpectFocusOnRowAsync(Page, rowId);

        await Assert.That(rowsAbove).IsGreaterThanOrEqualTo(3);
        await Assert.That(close.Y).IsGreaterThanOrEqualTo(smallest.Y - 1);
        await Assert.That(close.Y + close.Height).IsLessThanOrEqualTo(Math.Min(smallest.Y + smallest.Height, 1080) + 1);
        await Assert.That(line.Y).IsGreaterThanOrEqualTo(smallest.Y - 1);
        await Assert.That(line.Y + line.Height).IsLessThanOrEqualTo(smallest.Y + smallest.Height + 1);
        await Assert.That(listOnTop).IsTrue();
        await Assert.That(phoneRowsAbove).IsGreaterThanOrEqualTo(1);
        await Assert.That(firstAfter).IsGreaterThan(firstBefore);
        await Assert.That(sideways).IsLessThanOrEqualTo(0);
    }

    /// <summary>Drags the divider of the open panel with the mouse from its middle to the window height
    /// <paramref name="y"/>.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="y">The target height in CSS px of the viewport; outside the page area the share stops at its
    /// bound.</param>
    /// <returns>A task.</returns>
    private static async Task _DragDividerToAsync(IPage page, float y)
    {
        LocatorBoundingBoxResult divider = await _BoxAsync(_Divider(page));
        float x = divider.X + (divider.Width / 2);
        await page.Mouse.MoveAsync(x, divider.Y + (divider.Height / 2));
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x, y, new() { Steps = 10 });
        await page.Mouse.UpAsync();
    }

    /// <summary>Counts the list rows shown in full above the panel: inside the list's box and above the panel's
    /// top.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The count.</returns>
    private static Task<int> _RowsShownAboveThePanelAsync(IPage page) => page.EvaluateAsync<int>("""
        () => {
          const split = document.querySelector('[data-test=details-split]');
          const panel = split.querySelector('[data-test=details-panel]').getBoundingClientRect();
          const list = split.querySelector('.ni-list').getBoundingClientRect();
          const bottom = Math.min(list.bottom, panel.top) + 1;
          return [...split.querySelectorAll('.ni-list-row')].filter((row) => {
            const box = row.getBoundingClientRect();
            return box.height > 0 && box.top >= list.top - 1 && box.bottom <= bottom;
          }).length;
        }
        """);

    #endregion

    #region Phone: Details in the menu and a long word

    [Test, Property("Card", "TEST-UI-DETAILS-BOTTOM-PHONE")]
    public async Task OnAPhoneDetailsInTheMenuOpensTheLowerHalfBelowAListThatStaysUsable()
    {
        // Thirty notes so the list above the panel can scroll, and, newest, an Error whose text is one word of 5,000
        // characters with
        // an exception.
        await using UiSample sample = await _StartAsync(30);
        string word = "L" + new string('o', 4998) + "g";
        _ = await Shells.RunAsync(sample, "sample.messages.emit",
            "{\"text\":\"" + word + "\",\"count\":1,\"type\":\"error\",\"exception\":true}");

        foreach ((int width, int height) in new[] { (390, 844), (320, 568) })
        {
            // A finger in its own context per size: taps, no mouse hover.
            await using IBrowserContext touch = await Browser.NewContextAsync(new()
            {
                HasTouch = true,
                ViewportSize = new() { Width = width, Height = height },
            });
            IPage phone = await touch.NewPageAsync();
            await ListPageJourneys.OpenAsync(phone, sample, "messages");
            string size = Invariant($"{width} × {height}");

            // Details in the long message's menu opens the panel over the lower half; the panel shows the complete
            // text.
            ILocator entry = _Row(phone, word[..64]);
            await ListPageJourneys.OpenDetailsAsync(entry, tap: true);
            await _ExpectOpenAsync(phone);
            await Assertions.Expect(_Field(phone, "text")).ToHaveTextAsync(word);
            await Assertions.Expect(_Field(phone, "exception")).ToContainTextAsync("Demo failure raised by sample.messages.emit.");
            await _AssertBelowTheListAsync(phone);
            await _AssertLowerHalfAsync(phone);

            // Above it at least two entries show; the panel scrolls only up and down; the page does not scroll
            // sideways.
            int rowsAbove = await _RowsVisibleAboveThePanelAsync(phone);
            string layout = await _LayoutAsync(phone);
            int wide = await _Panel(phone).EvaluateAsync<int>(
                "p => [p, ...p.querySelectorAll('.ni-details-body, dl, dt, dd, pre')].filter(e => e.scrollWidth > e.clientWidth + 1).length");
            int sideways = await phone.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");

            // The list scrolls above the open panel; a tap on another entry shows that entry.
            (int firstBefore, int firstAfter) = await _ScrollTheListAsync(phone);
            ILocator other = await _FirstWholeRowAsync(phone);
            string otherText = (await other.Locator(".ni-entry-title").InnerTextAsync()).Trim();
            await other.Locator(".ni-entry-title").TapAsync();
            await Assertions.Expect(_Field(phone, "text")).ToHaveTextAsync(otherText);
            string? otherId = await other.GetAttributeAsync("id");

            // The close tool closes the panel and returns the focus to the entry.
            await _Panel(phone).Locator("[data-test=details-close]").TapAsync();
            await _ExpectClosedAsync(phone);
            await _ExpectFocusOnRowAsync(phone, otherId);

            await Assert.That(rowsAbove).IsGreaterThanOrEqualTo(2).Because(Invariant($"{size}: {layout}"));
            await Assert.That(wide).IsEqualTo(0).Because(size);
            await Assert.That(sideways).IsLessThanOrEqualTo(0).Because(size);
            await Assert.That(firstAfter).IsGreaterThan(firstBefore).Because(size);
            await Assert.That(otherText).StartsWith("note ").Because(size);
        }
    }

    /// <summary>On Messages, Jobs, and Commands Details in the last entry's menu opens the panel with that entry, whose
    /// fields show each
    /// name over its value.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task DetailsInAnEntrysMenuOpensItsOwnDetails()
    {
        await using UiSample sample = await _StartAsync(3);
        await Page.SetViewportSizeAsync(1280, 900);
        List<string> problems = [];
        foreach ((string page, string field) in new[] { ("messages", "text"), ("jobs", "name"), ("commands", "name") })
        {
            await ListPageJourneys.OpenAsync(Page, sample, page);
            ILocator rows = Page.Locator(".ni-list-row[data-state='ready']");
            await rows.First.WaitForAsync();

            // Details in the last entry's menu opens the panel with that entry. The lists show the newest entry first,
            // so an
            // entry the sample still logs under load moves every row down by one between reading the title and opening
            // the
            // menu: a mismatch counts only when the list stood still, and a moved list is tried again (at most three
            // tries).
            for (int attempt = 1; ; attempt++)
            {
                (string topBefore, int countBefore) = await _ListShapeAsync(rows);
                ILocator last = rows.Last;
                string title = (await last.Locator(".ni-entry-title").InnerTextAsync()).Trim();
                await ListPageJourneys.OpenDetailsAsync(last);
                await _ExpectOpenAsync(Page);
                string shown = (await _Field(Page, field).InnerTextAsync()).Trim();
                bool moved = await _ListShapeAsync(rows) != (topBefore, countBefore);
                if (title.Contains(shown, StringComparison.Ordinal) || !moved || attempt == 3)
                {
                    if (!title.Contains(shown, StringComparison.Ordinal))
                    {
                        problems.Add(Invariant($"{page}: the row {title} opened the details of {shown}"));
                    }

                    break;
                }

                await Page.Keyboard.PressAsync("Escape");
                await _ExpectClosedAsync(Page);
            }

            // Each field shows its name over its value: the name ends above the value and starts at the same left edge.
            string[] sideBySide = await _Panel(Page).Locator(".ni-details-field").EvaluateAllAsync<string[]>("""
                fields => fields.filter((f) => {
                  const name = f.querySelector('dt').getBoundingClientRect(), value = f.querySelector('dd').getBoundingClientRect();
                  return name.bottom > value.top + 1 || Math.abs(name.left - value.left) > 1;
                }).map((f) => f.querySelector('dd').dataset.field)
                """);
            problems.AddRange(sideBySide.Select(id => Invariant($"{page}: field {id} is not its name over its value")));
            await Page.Keyboard.PressAsync("Escape");
            await _ExpectClosedAsync(Page);
        }

        await Assert.That(problems).IsEmpty().Because(string.Join('\n', problems));
    }

    /// <summary>Details in an entry's menu selects that entry as a click does: with the first entry selected, Details
    /// in the third's
    /// menu marks the third as selected and makes it the keyboard row, so arrow down shows the fourth in the
    /// panel.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task DetailsInTheMenuSelectsItsEntryAndMakesItTheKeyboardRow()
    {
        await using UiSample sample = await _StartAsync(6);
        await Page.SetViewportSizeAsync(1280, 900);
        await ListPageJourneys.OpenAsync(Page, sample, "messages");
        ILocator first = Page.Locator(".ni-list-row[data-index='0'][data-state='ready']");
        ILocator third = Page.Locator(".ni-list-row[data-index='2'][data-state='ready']");
        ILocator fourth = Page.Locator(".ni-list-row[data-index='3'][data-state='ready']");
        await first.Locator(".ni-entry-title").ClickAsync();
        await Assertions.Expect(first).ToHaveAttributeAsync("aria-selected", "true");
        string thirdTitle = (await third.Locator(".ni-entry-title").InnerTextAsync()).Trim();
        string fourthTitle = (await fourth.Locator(".ni-entry-title").InnerTextAsync()).Trim();

        await ListPageJourneys.OpenDetailsAsync(third);
        await _ExpectOpenAsync(Page);
        await Assertions.Expect(_Field(Page, "text")).ToHaveTextAsync(thirdTitle);
        await Assertions.Expect(third).ToHaveAttributeAsync("aria-selected", "true");
        int selected = await Page.Locator(".ni-list-row[aria-selected='true']").CountAsync();
        await Page.Locator(".ni-list").First.FocusAsync();
        await Page.Keyboard.PressAsync("ArrowDown");

        await Assertions.Expect(_Field(Page, "text")).ToHaveTextAsync(fourthTitle);
        await Assertions.Expect(Page.Locator(".ni-list-row[aria-selected='true'] .ni-entry-title")).ToHaveTextAsync(fourthTitle);
        await Assert.That(selected).IsEqualTo(1);
    }

    #endregion

    #region The same panel on four pages

    [Test, Property("Card", "TEST-UI-DETAILS-BOTTOM")]
    public async Task FourPagesOpenTheSamePanelAtHalfHeightFollowTheSelectionAndKeepTheirShare()
    {
        // Notes on Messages, two failed jobs, calls on Commands, and three plugins (the sample's two and the marker
        // test plugin).
        TestPluginCopy plugins = UiSample.CopyTestPlugins("Marker");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"note\",\"count\":3,\"distinct\":true}");
        _ = await Shells.RunAsync(sample, "sample.job.fail");
        _ = await Shells.RunAsync(sample, "sample.job.fail");
        await Page.SetViewportSizeAsync(1920, 1080);
        List<string> problems = [];
        foreach (string pageId in new[] { "messages", "jobs", "commands", "plugins" })
        {
            await ListPageJourneys.OpenAsync(Page, sample, pageId);
            ILocator rows = Page.Locator(".ni-list-row[data-state='ready']");
            await rows.Nth(1).WaitForAsync();

            // Enter on the selected entry: the panel below the list at half the page height, every field its name over
            // its value.
            await rows.Nth(0).Locator(".ni-entry-title").ClickAsync();
            await Page.Keyboard.PressAsync("Enter");
            await _ExpectOpenAsync(Page);
            await _AssertBelowTheListAsync(Page);
            await _AssertLowerHalfAsync(Page);
            problems.AddRange((await _SideBySideAsync(Page)).Select(id => Invariant($"{pageId}: field {id} is not its name over its value")));

            // Arrow down shows the next entry in the panel.
            await Page.Locator(".ni-list").First.FocusAsync();
            await Page.Keyboard.PressAsync("ArrowDown");
            await Assertions.Expect(rows.Nth(1)).ToHaveAttributeAsync("aria-selected", "true");
            string secondTitle = (await rows.Nth(1).Locator(".ni-entry-title").InnerTextAsync()).Trim();
            await Assertions.Expect(_Panel(Page)).ToContainTextAsync(_Core(secondTitle));

            // Dragged taller; Escape closes it with the focus on the selected row; after a reload Enter opens it at the
            // new height. A
            // list that grows at its top (Commands logs the window's own calls) moves the selected row, so its id is
            // read after the close.
            await _DragDividerToAsync(Page, 300);
            string taller = await _Divider(Page).GetAttributeAsync("aria-valuenow") ?? "none";
            await Page.Keyboard.PressAsync("Escape");
            await _ExpectClosedAsync(Page);
            string? rowId = await Page.Locator(".ni-list-row[aria-selected='true']").GetAttributeAsync("id");
            await _ExpectFocusOnRowAsync(Page, rowId);
            _ = await Page.ReloadAsync();
            await Page.Locator(InteractiveShell).First.WaitForAsync();
            await Page.Locator(Invariant($"[data-test={pageId}-page]")).WaitForAsync();
            await rows.Nth(0).Locator(".ni-entry-title").ClickAsync();
            await Page.Keyboard.PressAsync("Enter");
            await _ExpectOpenAsync(Page);
            string reopened = await _Divider(Page).GetAttributeAsync("aria-valuenow") ?? "none";
            if (int.Parse(taller, CultureInfo.InvariantCulture) <= 50 || reopened != taller)
            {
                problems.Add(Invariant($"{pageId}: dragged to {taller} %, reopened at {reopened} %"));
            }

            // A double click, the page's Details tool, and Details in the entry's menu open it the same way.
            await Page.Keyboard.PressAsync("Escape");
            await _ExpectClosedAsync(Page);
            await rows.Nth(1).Locator(".ni-entry-title").DblClickAsync();
            await _ExpectOpenAsync(Page);
            await Page.Keyboard.PressAsync("Escape");
            await _ExpectClosedAsync(Page);
            // The page's Details tool is a toggle: a second press closes the panel (the focus stays on the tool, not in
            // the panel).
            await Page.Locator("[data-tool=details]").ClickAsync();
            await _ExpectOpenAsync(Page);
            await _AssertBelowTheListAsync(Page);
            await Page.Locator("[data-tool=details]").ClickAsync();
            await _ExpectClosedAsync(Page);
            await ListPageJourneys.OpenDetailsAsync(rows.Nth(0));
            await _ExpectOpenAsync(Page);
            await _AssertBelowTheListAsync(Page);
            await Page.Keyboard.PressAsync("Escape");
            await _ExpectClosedAsync(Page);
        }

        await Assert.That(problems).IsEmpty().Because(string.Join('\n', problems));
    }

    /// <summary>The part of an entry title that its details show as a field or as the panel's title: a job's title is
    /// <c>kind · name</c>, the details show the name.</summary>
    /// <param name="title">The entry's title.</param>
    /// <returns>The part after the last <c> · </c>, or the title.</returns>
    private static string _Core(string title)
    {
        int separator = title.LastIndexOf(" · ", StringComparison.Ordinal);
        return separator < 0
            ? title
            : title[(separator + 3)..];
    }

    /// <summary>The fields of the open panel whose name does not stand over its value.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The ids of those fields.</returns>
    private static async Task<string[]> _SideBySideAsync(IPage page) => await _Panel(page).Locator(".ni-details-field")
        .EvaluateAllAsync<string[]>("""
        fields => fields.filter((f) => {
          const name = f.querySelector('dt').getBoundingClientRect(), value = f.querySelector('dd').getBoundingClientRect();
          return name.bottom > value.top + 1 || Math.abs(name.left - value.left) > 1;
        }).map((f) => f.querySelector('dd').dataset.field)
        """);

    #endregion

    #region No entry opens in place

    [Test, Property("Card", "TEST-UI-DETAILS-NO-INPLACE")]
    public async Task NoEntryOpensInPlaceEveryEntryHasDetailsAndAnOldStateWithOpenedEntriesStartsClosed()
    {
        string folder = TestRunTemp.CreateFolder("ni-noinplace-").FullName;
        try
        {
            // An older version stored the window's state with opened entries: the members no reader of this version
            // knows.
            await using (UiSample first = await UiSample.StartInAsync(folder))
            {
                await first.AcceptLicensesAsync();
                await ListPageJourneys.OpenAsync(Page, first, "commands");
            }

            string file = Path.Combine(folder, "ui-state.json");
            System.Text.Json.Nodes.JsonObject root = File.Exists(file)
                ? System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(file))!
                    .AsObject() // The run wrote a valid file.
                : new System.Text.Json.Nodes.JsonObject { ["formatVersion"] = 1 };
            root["expanded"] = System.Text.Json.Nodes.JsonNode.Parse("{\"commands\":[3,4],\"plugins\":[0]}");
            if (root["parts"] is not System.Text.Json.Nodes.JsonObject parts)
            {
                parts = [];
                root["parts"] = parts;
            }

            parts["base.entries.expanded"] = System.Text.Json.Nodes.JsonNode.Parse("{\"messages\":[1],\"jobs\":[2]}");
            await File.WriteAllTextAsync(file, root.ToJsonString());

            await using UiSample sample = await UiSample.StartInAsync(folder);
            await sample.AcceptLicensesAsync();
            await Shells.WaitSettledAsync(sample);
            _ = await Shells.RunAsync(sample, "sample.job.fail");
            List<string> problems = [];
            foreach (int width in new[] { 1280, 390 })
            {
                await Page.SetViewportSizeAsync(width, 900);
                foreach (string pageId in new[] { "messages", "jobs", "commands", "plugins" })
                {
                    await ListPageJourneys.OpenAsync(Page, sample, pageId);
                    ILocator rows = Page.Locator(".ni-list-row[data-state='ready']");
                    await rows.First.WaitForAsync();
                    int inPlace = await Page.Locator(".ni-list-row :is([data-test=entry-expand], .ni-entry-expand, .ni-entry-more)").CountAsync();

                    // Every entry in view offers Details in its menu, once. The list scrolls itself, so only the rows
                    // inside its box are
                    // pressed; a rendered row outside it is no entry a person reaches without scrolling.
                    string[] shown = await Page.Locator(".ni-list").First.EvaluateAsync<string[]>("""
                        list => {
                          const box = list.getBoundingClientRect();
                          return [...list.querySelectorAll(".ni-list-row[data-state='ready']")].filter((row) => {
                            const at = row.getBoundingClientRect();
                            return at.top >= box.top - 0.5 && at.bottom <= box.bottom + 0.5;
                          }).map((row) => row.dataset.index);
                        }
                        """);
                    int rendered = shown.Length;
                    List<string> withoutDetails = [];
                    foreach (string index in shown)
                    {
                        await ListPageJourneys.OpenMenuAsync(Page.Locator(Invariant($".ni-list-row[data-index='{index}']")));
                        if (await ListPageJourneys.MenuItem(Page, "Details").CountAsync() != 1)
                        {
                            withoutDetails.Add(index);
                        }

                        await Page.Keyboard.PressAsync("Escape");
                        await Assertions.Expect(ListPageJourneys.Menu(Page)).ToHaveCountAsync(0);
                    }

                    if (inPlace > 0 || withoutDetails.Count > 0 || rendered == 0)
                    {
                        problems.Add(Invariant(
                            $"{width} px {pageId}: {inPlace} in-place controls, rows {rendered}, without Details: {string.Join(',', withoutDetails)}"));
                    }
                }
            }

            IReadOnlyList<ListedMessage> messages = await Shells.MessagesAsync(sample);
            string[] warnings = [.. messages.Where(static message => message.Type is "warning" or "error").Select(static message =>
                message.Text)];

            await Assert.That(problems).IsEmpty().Because(string.Join('\n', problems));
            await Assert.That(warnings.Where(static text => text.Contains("ui-state", StringComparison.OrdinalIgnoreCase)
                || text.Contains("UI state", StringComparison.OrdinalIgnoreCase))).IsEmpty().Because(string.Join('\n', warnings));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    #endregion

    #region Gone entry and no selection

    [Test, Property("Card", "TEST-UI-DETAILS-PANEL-GONE")]
    public async Task DeletedEntrySaysItIsGoneAndNoSelectionOpensNothing()
    {
        await using UiSample sample = await _StartAsync(3);
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "messages");
        await _Row(Page, "note 2").ClickAsync();
        await Page.Keyboard.PressAsync("Enter");
        await _ExpectOpenAsync(Page);
        await Assertions.Expect(_Field(Page, "text")).ToHaveTextAsync("note 2");

        // An agent deletes the shown message: within one second the panel says so, keeps its close tool, and shows no
        // other message.
        long id = await _MessageIdAsync(sample, "note 2");
        _ = await Shells.RunAsync(sample, "messages.delete", Invariant($"{{\"id\":{id}}}"));
        await Assertions.Expect(_Panel(Page).Locator("[data-test=details-gone]")).ToBeVisibleAsync(new() { Timeout = 1_000 });
        await Assertions.Expect(_Panel(Page).Locator("[data-test=details-close]")).ToBeVisibleAsync();
        int fields = await _Panel(Page).Locator("dd").CountAsync();
        string shown = await _Panel(Page).InnerTextAsync();

        // A fresh document of the page has no selection: Enter on the list and the Details tool open nothing.
        await _Panel(Page).Locator("[data-test=details-close]").ClickAsync();
        await _ExpectClosedAsync(Page);
        await ListPageJourneys.OpenAsync(Page, sample, "messages");
        await _Row(Page, "note 1").WaitForAsync();
        int selectedRows = await Page.Locator(".ni-list-row[aria-selected='true']").CountAsync();
        await Page.Locator(".ni-list").First.FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Page.Locator("[data-tool=details]").ClickAsync(new() { Force = true });
        await _ExpectClosedAsync(Page);

        await Assert.That(fields).IsEqualTo(0);
        await Assert.That(shown).DoesNotContain("note 1");
        await Assert.That(shown).DoesNotContain("note 3");
        await Assert.That(selectedRows).IsEqualTo(0);
    }

    /// <summary>The id of the message with the text <paramref name="text"/>, read with <c>messages.list</c>.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="text">The message text.</param>
    /// <returns>The id.</returns>
    /// <exception cref="InvalidOperationException">No message has the text.</exception>
    private static async Task<long> _MessageIdAsync(ISampleRun sample, string text)
    {
        using JsonDocument list = JsonDocument.Parse(await Shells.RunAsync(sample, "messages.list", "{\"pageSize\":1000}"));
        foreach (JsonElement entry in list.RootElement.GetProperty("entries").EnumerateArray())
        {
            if (entry.GetProperty("text").GetString() == text)
            {
                return entry.GetProperty("id").GetInt64();
            }
        }

        throw new InvalidOperationException(Invariant($"No message has the text {text}."));
    }

    #endregion
}
