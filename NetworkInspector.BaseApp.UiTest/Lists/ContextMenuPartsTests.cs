// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Lists;

/// <summary>The parts of a context menu on the sample's lists and Gallery: the header line, icons, the Copy submenu
/// with its detail
/// and tooltip, the text block, the fly-out that flips at the window edges, the inline submenu on a phone, and the More
/// button of a
/// card.</summary>
/// <remarks>Contained: an in-process sample and headless Edge. The clipboard is a stand-in in the page (an init script
/// replaces
/// <c>navigator.clipboard</c>), so no clipboard of the machine is written.
/// Sync: the classes of ContextMenu.razor (ni-context-header,
/// ni-context-text, ni-context-detail, ni-context-icon, ni-context-submenu, ni-context-flip), data-test=list-more of
/// VirtualList.razor
/// and EntryList.razor, and data-test=gallery-target of the sample's GalleryPage.razor.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample per test.
public sealed class ContextMenuPartsTests : JourneyTest
{
    #region Helpers

    /// <summary>Replaces the page's clipboard with a recorder: the last written text lands in
    /// <c>window.__niCopied</c>.</summary>
    private const string _ClipboardStandIn = """
        Object.defineProperty(navigator, 'clipboard', { configurable: true, value: {
          writeText: async (text) => { window.__niCopied = String(text); },
          readText: async () => '',
        } });
        """;

    /// <summary>The tooltip of the More button, in English. Sync: <c>BaseTexts.MoreActionsTip</c>.</summary>
    private const string _MoreTip = "More actions";

    /// <summary>The menu of the window.</summary>
    private ILocator _Menu => Page.Locator("[data-test=context-menu]");

    /// <summary>The Copy submenu of the open menu.</summary>
    private ILocator _CopySubmenu => _Menu.Locator(".ni-context-submenu[aria-label='Copy']");

    /// <summary>The Copy entry of the open menu (the submenu's opener).</summary>
    private ILocator _CopyEntry => _Menu.Locator(".ni-context-group > [role=menuitem]", new() { HasText = "Copy" });

    /// <summary>The copy text of a row of the sample's synthetic list.</summary>
    /// <param name="index">The 0-based row.</param>
    /// <returns>The text the list copies.</returns>
    private static string _RowText(long index) => new Sample.Application.Lists.SampleRow(index).CopyLine;

    /// <summary>The box of an element.</summary>
    /// <param name="element">The element.</param>
    /// <returns>Its bounding box (left, top, right, bottom in CSS px).</returns>
    private static Task<double[]> _BoxAsync(ILocator element) =>
        element.EvaluateAsync<double[]>("(e) => { const b = e.getBoundingClientRect(); return [b.left, b.top, b.right, b.bottom]; }");

    /// <summary>Opens the row menu of a rendered row with a synthetic right click at client coordinates.</summary>
    /// <param name="row">The row.</param>
    /// <param name="x">Client x.</param>
    /// <param name="y">Client y.</param>
    /// <returns>A task.</returns>
    private async Task _RightClickAtAsync(ILocator row, double x, double y)
    {
        // A MouseEvent built in the page: the list's handler reads clientX and clientY, which a generic event lacks.
        await row.EvaluateAsync("(e, at) => e.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true, button: 2, "
            + "clientX: at[0], clientY: at[1] }))", new[] { x, y });
        await Assertions.Expect(_Menu).ToBeVisibleAsync();
    }

    /// <summary>The labels of the open menu's top-level entries.</summary>
    /// <returns>The labels.</returns>
    private Task<string[]> _TopLabelsAsync() => _Menu.EvaluateAsync<string[]>(
        "(menu) => [...menu.querySelectorAll(':scope > .ni-context-entry .ni-context-label, :scope > .ni-context-group > .ni-context-entry .ni-context-label')]"
        + ".map((label) => label.textContent.trim())");

    #endregion

    [Test, Property("Card", "TEST-UI-CONTEXT-MENU-PARTS")]
    public async Task RowMenuShowsHeaderIconsAndACopySubmenuWithDetailAndTooltip()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Context.AddInitScriptAsync(_ClipboardStandIn);
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListJourneys.OpenAsync(Page, sample);
        string text = _RowText(6);

        // Row 7: the header line is no menu item, the first item gets the focus, Copy has an icon.
        await ListJourneys.Row(Page, 6).ClickAsync(new() { Button = MouseButton.Right });
        await Assertions.Expect(_Menu.Locator(".ni-context-header")).ToHaveTextAsync("Row 7");
        await Assertions.Expect(_Menu.Locator(".ni-context-header")).ToHaveAttributeAsync("role", "presentation");
        await Assertions.Expect(_CopyEntry).ToBeFocusedAsync();
        await Assertions.Expect(_CopyEntry.Locator(".ni-context-icon svg")).ToHaveCountAsync(1);

        // The submenu opens to the side on hover, closes and opens on a click, and opens on ArrowRight with its first
        // entry focused.
        await _CopyEntry.HoverAsync();
        await Assertions.Expect(_CopySubmenu).ToBeVisibleAsync();
        double[] copyBox = await _BoxAsync(_CopyEntry);
        double[] sideBox = await _BoxAsync(_CopySubmenu);
        await _CopyEntry.ClickAsync();
        await Assertions.Expect(_CopySubmenu).ToBeHiddenAsync();
        await _CopyEntry.ClickAsync();
        await Assertions.Expect(_CopySubmenu).ToBeVisibleAsync();
        await _CopyEntry.ClickAsync();
        await Assertions.Expect(_CopySubmenu).ToBeHiddenAsync();
        await _CopyEntry.FocusAsync();
        await Page.Keyboard.PressAsync("ArrowRight");
        ILocator textEntry = _CopySubmenu.Locator("[role=menuitem]", new() { HasText = "Text" });
        await Assertions.Expect(textEntry).ToBeFocusedAsync();

        // Text: its detail is the character count, its tooltip the row's text; Enter copies the text and a toast names
        // it.
        await Assertions.Expect(textEntry.Locator(".ni-context-detail")).ToHaveTextAsync(Invariant($"{text.Length} ch"));
        await Assertions.Expect(Page.Locator("#ni-tip")).ToHaveTextAsync(text);
        await Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(_Menu).ToHaveCountAsync(0);
        await Assertions.Expect(Page.Locator("#ni-toast")).ToHaveTextAsync("Copied 1 row.");
        string? copied = await Page.EvaluateAsync<string?>("() => window.__niCopied ?? null");

        // The keys and a press outside work as before: ArrowDown moves, Escape closes, a press outside closes.
        await ListJourneys.Row(Page, 6).ClickAsync(new() { Button = MouseButton.Right });
        await Assertions.Expect(_CopyEntry).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        await Assertions.Expect(_Menu.Locator("[role=menuitem]", new() { HasText = "Show row number" })).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(_Menu).ToHaveCountAsync(0);
        await ListJourneys.Row(Page, 6).ClickAsync(new() { Button = MouseButton.Right });
        await Assertions.Expect(_Menu).ToBeVisibleAsync();
        await Page.Mouse.ClickAsync(5, 5);
        await Assertions.Expect(_Menu).ToHaveCountAsync(0);

        await Assert.That(sideBox[0]).IsGreaterThanOrEqualTo(copyBox[2] - 1);
        await Assert.That(copied).IsEqualTo(text);
    }

    [Test]
    public async Task TableFormHasNoMoreButtonALargerSelectionCountsRowsAndHoverElsewhereClosesTheFlyOut()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListJourneys.OpenAsync(Page, sample);

        // The table form: no More button (a right click opens the menu there).
        await Assertions.Expect(ListJourneys.Row(Page, 6).Locator("[data-test=list-more]")).ToBeHiddenAsync();

        // Rows 7 and 8 selected: Text names the row count and has no tooltip.
        await ListJourneys.Row(Page, 6).ClickAsync();
        await ListJourneys.Row(Page, 7).ClickAsync(new() { Modifiers = [KeyboardModifier.Shift] });
        await ListJourneys.SettledAsync(Page);
        await ListJourneys.Row(Page, 6).ClickAsync(new() { Button = MouseButton.Right });
        await _CopyEntry.HoverAsync();
        await Assertions.Expect(_CopySubmenu).ToBeVisibleAsync();
        ILocator textEntry = _CopySubmenu.Locator("[role=menuitem]", new() { HasText = "Text" });
        await Assertions.Expect(textEntry.Locator(".ni-context-detail")).ToHaveTextAsync("2 rows");
        string? tip = await textEntry.GetAttributeAsync("data-tip");

        // The pointer resting on another entry closes the open fly-out.
        await _Menu.Locator("[role=menuitem]", new() { HasText = "Show row number" }).HoverAsync();
        await Assertions.Expect(_CopySubmenu).ToBeHiddenAsync();

        await Assert.That(tip).IsNull();
    }

    [Test, Property("Card", "TEST-UI-CONTEXT-MENU-PARTS")]
    public async Task LongValueShowsAsAWrappingTextBlockAboveTheEntries()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "gallery").AbsoluteUri);
        ILocator target = Page.Locator("[data-test=gallery-target]");

        await target.ClickAsync(new() { Button = MouseButton.Right });
        ILocator block = _Menu.Locator(".ni-context-text");
        await Assertions.Expect(block).ToHaveTextAsync(
            "Entry 1 in full: a synthetic entry whose tools run a sample command with the entry as its target.");
        string firstChild = await _Menu.EvaluateAsync<string>("(menu) => menu.firstElementChild.className");
        string wrap = await block.EvaluateAsync<string>("(e) => getComputedStyle(e).whiteSpace");
        double[] blockBox = await _BoxAsync(block);
        double[] menuBox = await _BoxAsync(_Menu);
        int lines = await block.EvaluateAsync<int>("(e) => Math.round(e.getBoundingClientRect().height / parseFloat(getComputedStyle(e).lineHeight))");

        await Assert.That(firstChild).IsEqualTo("ni-context-text");
        await Assert.That(wrap).IsEqualTo("pre-wrap");
        await Assert.That(blockBox[2]).IsLessThanOrEqualTo(menuBox[2] + 0.5);
        await Assert.That(lines).IsGreaterThan(1);
    }

    [Test, Property("Card", "TEST-UI-CONTEXT-MENU-FLIP")]
    public async Task SubmenuFlipsAtTheRightEdgeAndTheMenuMovesUpAtTheBottom()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await ListJourneys.OpenAsync(Page, sample);
        double[] row = await _BoxAsync(ListJourneys.Row(Page, 3));

        // 20 px from the right edge: the menu flips left and the submenu opens to the left, inside the window.
        await _RightClickAtAsync(ListJourneys.Row(Page, 3), 1260, (row[1] + row[3]) / 2);
        await _CopyEntry.FocusAsync();
        await Page.Keyboard.PressAsync("ArrowRight");
        await Assertions.Expect(_CopySubmenu).ToBeVisibleAsync();
        await Assertions.Expect(_CopySubmenu).ToHaveClassAsync(new Regex("ni-context-flip"));
        double[] menuBox = await _BoxAsync(_Menu);
        double[] sideBox = await _BoxAsync(_CopySubmenu);
        double[] entryBox = await _BoxAsync(_CopyEntry);
        await Page.Keyboard.PressAsync("Escape");
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(_Menu).ToHaveCountAsync(0);

        // 20 px from the bottom edge: the menu moves up and stays inside.
        await _RightClickAtAsync(ListJourneys.Row(Page, 3), 640, 880);
        double[] lowBox = await _BoxAsync(_Menu);

        await Assert.That(sideBox[2]).IsLessThanOrEqualTo(entryBox[0] + 1);
        await Assert.That(sideBox[0]).IsGreaterThanOrEqualTo(0);
        await Assert.That(sideBox[2]).IsLessThanOrEqualTo(1280);
        await Assert.That(menuBox[2]).IsLessThanOrEqualTo(1280);
        await Assert.That(lowBox[3]).IsLessThanOrEqualTo(900);
        await Assert.That(lowBox[1]).IsLessThan(880);
    }

    [Test, Property("Card", "TEST-UI-CONTEXT-MENU-FLIP")]
    public async Task OnAPhoneTheSubmenuIsInlineAndTheCardsMoreButtonOpensTheSameMenu()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(390, 844);
        await ListJourneys.OpenAsync(Page, sample);
        ILocator row = ListJourneys.Row(Page, 2);
        ILocator more = row.Locator("[data-test=list-more]");

        // The right click's menu, for comparison.
        await row.ClickAsync(new() { Button = MouseButton.Right });
        string[] byRightClick = await _TopLabelsAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(_Menu).ToHaveCountAsync(0);

        // The card's More button: its tooltip, and the same menu.
        await Assertions.Expect(more).ToBeVisibleAsync();
        await more.HoverAsync();
        await Assertions.Expect(Page.Locator("#ni-tip")).ToHaveTextAsync(_MoreTip);
        await more.ClickAsync();
        await Assertions.Expect(_Menu.Locator(".ni-context-header")).ToHaveTextAsync("Row 3");
        string[] byMore = await _TopLabelsAsync();

        // The submenu shows inline below its entry, indented, inside the window.
        await _CopyEntry.FocusAsync();
        await Page.Keyboard.PressAsync("ArrowRight");
        await Assertions.Expect(_CopySubmenu).ToBeVisibleAsync();
        double[] entryBox = await _BoxAsync(_CopyEntry);
        double[] sideBox = await _BoxAsync(_CopySubmenu);
        double[] itemBox = await _BoxAsync(_CopySubmenu.Locator("[role=menuitem]").First);
        string flipped = await _CopySubmenu.EvaluateAsync<string>("(e) => e.className");
        await ShotAsync(Page, "context-menu-390-inline-submenu");

        await Assert.That(byMore).IsEquivalentTo(byRightClick, CollectionOrdering.Matching);
        await Assert.That(byMore).Contains("Copy");
        await Assert.That(sideBox[1]).IsGreaterThanOrEqualTo(entryBox[3] - 1);
        await Assert.That(itemBox[0]).IsGreaterThan(entryBox[0]);
        await Assert.That(sideBox[2]).IsLessThanOrEqualTo(390);
        await Assert.That(flipped).DoesNotContain("ni-context-flip");
    }

    /// <summary>An entry list offers More in its one-line form and in its card form; More opens the row menu, which
    /// names no row
    /// number for an entry (the list passes <c>NumberRowsInMenu</c> false).</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-UI-CONTEXT-MENU-FLIP")]
    public async Task EntryListOffersMoreAtEveryWidthAndItsMenuNamesNoRow()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "gallery").AbsoluteUri);
        _ = await Page.Locator("[data-test=entry-list-card] [data-test=entry-list-size]").SelectOptionAsync("one");
        ILocator narrow = Page.Locator("[data-test=entry-list-card] [data-test=entry-list-narrow] .ni-list-row[data-index='0']");
        ILocator wide = Page.Locator("[data-test=entry-list-card] [data-test=entry-list-wide] .ni-list-row[data-index='0']");
        await narrow.Locator(".ni-entry").WaitForAsync();
        await wide.Locator(".ni-entry").WaitForAsync();

        await Assertions.Expect(wide.Locator("[data-test=list-more]")).ToBeVisibleAsync();
        await Assertions.Expect(narrow.Locator("[data-test=list-more]")).ToBeVisibleAsync();
        await narrow.Locator("[data-test=list-more]").ClickAsync();
        await Assertions.Expect(_CopyEntry).ToBeVisibleAsync();
        await Assertions.Expect(_Menu.Locator(".ni-context-header")).ToHaveCountAsync(0);
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(_Menu).ToHaveCountAsync(0);
        await wide.Locator("[data-test=list-more]").ClickAsync();
        await Assertions.Expect(_CopyEntry).ToBeVisibleAsync();
    }
}
