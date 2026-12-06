// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>Shared steps of the base list page journeys: open a page, read a row's cells, wait for a row count, and
/// reach an entry's
/// actions through its menu.</summary>
/// <remarks>
/// Stateless; thread-safe. Sync: the data-test hooks of Components/Pages/*Page.razor, the list's data-* hooks,
/// data-test=list-more
/// of Lists/EntryList.razor, and the classes of Components/Shared/ContextMenu.razor (context-menu, ni-context-label,
/// ni-context-submenu).</remarks>
internal static class ListPageJourneys
{
    /// <summary>The open context menu of the window.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The locator.</returns>
    internal static ILocator Menu(IPage page) => page.Locator("[data-test=context-menu]");

    /// <summary>The top-level item of the open menu whose label is exactly <paramref name="label"/> (a submenu's items
    /// not included).</summary>
    /// <param name="page">The page.</param>
    /// <param name="label">The label in the window language, for example <c>Details</c>.</param>
    /// <returns>The locator.</returns>
    internal static ILocator MenuItem(IPage page, string label) =>
        Menu(page).Locator(":scope > .ni-context-entry, :scope > .ni-context-group > .ni-context-entry").Filter(new()
        {
            Has = page.Locator(".ni-context-label", new() { HasTextRegex = new Regex("^" + Regex.Escape(label) + "$") }),
        });

    /// <summary>Opens an entry's menu with its More button and waits for the menu.</summary>
    /// <param name="row">The entry's row.</param>
    /// <param name="tap">Whether a finger taps More (a touch context) instead of a click.</param>
    /// <returns>A task.</returns>
    internal static async Task OpenMenuAsync(ILocator row, bool tap = false)
    {
        ILocator more = row.Locator("[data-test=list-more]");
        if (tap)
        {
            await more.TapAsync();
        }
        else
        {
            await more.ClickAsync();
        }

        await Assertions.Expect(Menu(row.Page)).ToBeVisibleAsync();
    }

    /// <summary>Runs one action of an entry through its menu: More, then the menu item
    /// <paramref name="label"/>.</summary>
    /// <param name="row">The entry's row.</param>
    /// <param name="label">The label of the action in the window language, for example <c>Delete</c>.</param>
    /// <param name="tap">Whether a finger taps (a touch context) instead of clicks.</param>
    /// <returns>A task.</returns>
    internal static async Task RunFromMenuAsync(ILocator row, string label, bool tap = false)
    {
        await OpenMenuAsync(row, tap);
        ILocator item = MenuItem(row.Page, label);
        if (tap)
        {
            await item.TapAsync();
        }
        else
        {
            await item.ClickAsync();
        }
    }

    /// <summary>Opens an entry's details through its menu (its last item, Details, in English).</summary>
    /// <param name="row">The entry's row.</param>
    /// <param name="tap">Whether a finger taps (a touch context) instead of clicks.</param>
    /// <returns>A task.</returns>
    internal static Task OpenDetailsAsync(ILocator row, bool tap = false) => RunFromMenuAsync(row, "Details", tap);

    /// <summary>Copies an entry through its menu: More, the list's <c>Copy</c>, then <c>Text</c> in its submenu (in
    /// English).</summary>
    /// <param name="row">The entry's row.</param>
    /// <returns>A task.</returns>
    /// <remarks>The keys open the submenu: a pointer that rests on Copy opens it, and a click then would close it
    /// again.</remarks>
    internal static async Task CopyFromMenuAsync(ILocator row)
    {
        await OpenMenuAsync(row);
        await MenuItem(row.Page, "Copy").FocusAsync();
        await row.Page.Keyboard.PressAsync("ArrowRight");
        ILocator text = Menu(row.Page).Locator(".ni-context-submenu [role=menuitem]", new() { HasText = "Text" });
        await Assertions.Expect(text).ToBeFocusedAsync();
        await row.Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(Menu(row.Page)).ToHaveCountAsync(0);
    }

    /// <summary>Opens a base page by address and waits for its list.</summary>
    /// <param name="page">The page.</param>
    /// <param name="sample">The sample.</param>
    /// <param name="id">The page id.</param>
    /// <returns>A task.</returns>
    internal static async Task OpenAsync(IPage page, ISampleRun sample, string id)
    {
        await JourneyTest.OpenInteractiveAsync(page, new Uri(sample.Root, id).AbsoluteUri);
        await page.Locator(Invariant($"[data-test={id}-page]")).WaitForAsync();
    }

    /// <summary>The cell texts of a rendered row by its index, once the row is read.</summary>
    /// <param name="page">The page.</param>
    /// <param name="row">The row index.</param>
    /// <returns>The texts, by column order.</returns>
    internal static async Task<string[]> CellsAsync(IPage page, long row)
    {
        // A placeholder row has no cells yet: wait until the row is read.
        await page.Locator(Invariant($".ni-list-row[data-index='{row}'][data-state='ready']")).First.WaitForAsync();
        IReadOnlyList<string> texts = await page.Locator(Invariant($".ni-list-row[data-index='{row}'] .ni-list-cell")).AllInnerTextsAsync();
        return [.. texts.Select(static text => text.Trim())];
    }

    /// <summary>Waits until the list shows <paramref name="count"/> rows.</summary>
    /// <param name="page">The page.</param>
    /// <param name="count">The count.</param>
    /// <returns>A task.</returns>
    internal static Task CountAsync(IPage page, long count) =>
        Assertions.Expect(page.Locator(".ni-list").First).ToHaveAttributeAsync("data-count", count.ToString(CultureInfo.InvariantCulture),
            new() { Timeout = 15_000 });
}
