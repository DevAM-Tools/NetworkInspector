// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Lists;

/// <summary>Shared steps of the list journeys: open the sample's Lists page, choose a list, wait until the list is
/// settled, and
/// read the visible rows.</summary>
/// <remarks>
/// Stateless; thread-safe. Sync: the data-* hooks of <c>VirtualList.razor</c> (data-count, data-seq, data-loading,
/// data-index), <c>data-pending</c> of <c>VirtualList.razor.js</c> (rendered only with the list probes on, which every
/// <see cref="UiSample"/> start turns on), and the data-test hooks of the sample's <c>ListsPage.razor</c>.</remarks>
internal static class ListJourneys
{
    /// <summary>The script that reads the 0-based indexes of the rows inside the view: first and last as decimal
    /// text.</summary>
    private const string _VisibleScript = """
        () => {
          const list = document.querySelector('.ni-list');
          const view = list.querySelector('.ni-list-viewport').getBoundingClientRect();
          const rows = [...list.querySelectorAll('.ni-list-row[data-index]')].filter((row) => {
            const box = row.getBoundingClientRect();
            return box.bottom > view.top + 0.5 && box.top < view.bottom - 0.5;
          });
          return rows.length === 0 ? ['', '', '0'] : [rows[0].dataset.index, rows[rows.length - 1].dataset.index,
            String(rows[rows.length - 1].getBoundingClientRect().bottom - view.bottom)];
        }
        """;

    /// <summary>The list root.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The locator.</returns>
    internal static ILocator List(IPage page) => page.Locator(".ni-list").First;

    /// <summary>A rendered row by its 0-based index.</summary>
    /// <param name="page">The page.</param>
    /// <param name="index">The index.</param>
    /// <returns>The locator.</returns>
    internal static ILocator Row(IPage page, long index) =>
        page.Locator(Invariant($".ni-list .ni-list-row[data-index='{index}']"));

    /// <summary>Opens the Lists page interactive and waits until the list is settled.</summary>
    /// <param name="page">The page.</param>
    /// <param name="sample">The sample.</param>
    /// <returns>A task.</returns>
    internal static async Task OpenAsync(IPage page, ISampleRun sample)
    {
        await JourneyTest.OpenInteractiveAsync(page, new Uri(sample.Root, "lists").AbsoluteUri);
        await List(page).WaitForAsync();
        await SettledAsync(page);
    }

    /// <summary>Sets the synthetic row count and waits until the list shows it.</summary>
    /// <param name="page">The page.</param>
    /// <param name="count">One of the page's counts.</param>
    /// <returns>A task.</returns>
    internal static async Task SetCountAsync(IPage page, long count)
    {
        string text = count.ToString(CultureInfo.InvariantCulture);
        _ = await page.Locator("[data-test=list-count]").SelectOptionAsync(text);
        await Assertions.Expect(List(page)).ToHaveAttributeAsync("data-count", text);
        await SettledAsync(page);
    }

    /// <summary>Waits until every call of the module is answered and no rendered row is still read.</summary>
    /// <param name="page">The page.</param>
    /// <returns>A task.</returns>
    internal static async Task SettledAsync(IPage page) => _ = await page.WaitForFunctionAsync("""
        () => {
          const list = document.querySelector('.ni-list');
          return list && (list.dataset.pending ?? '0') === '0' && list.dataset.loading === '0';
        }
        """, null, new() { Timeout = 15_000 });

    /// <summary>The first and last visible rows (0-based decimal text) and how far the last row's bottom is below the
    /// view.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The indexes and the overhang in px.</returns>
    internal static async Task<(string First, string Last, double Overhang)> VisibleAsync(IPage page)
    {
        string[] visible = await page.EvaluateAsync<string[]>(_VisibleScript);
        return (visible[0], visible[1], double.Parse(visible[2], CultureInfo.InvariantCulture));
    }

    /// <summary>Types a 1-based row number into the go-to input, presses Enter, and waits until the list is
    /// settled.</summary>
    /// <param name="page">The page.</param>
    /// <param name="number">The typed text.</param>
    /// <returns>A task.</returns>
    internal static async Task GoToAsync(IPage page, string number)
    {
        ILocator input = page.Locator("[data-test=list-goto]");
        await input.FillAsync(number);
        await input.PressAsync("Enter");
        await Assertions.Expect(input).ToHaveValueAsync(string.Empty);
        await SettledAsync(page);
    }

    /// <summary>The server's view of the list (its data-* attributes) and the module's shift, for assertion
    /// messages.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The state text.</returns>
    internal static Task<string> StateAsync(IPage page) => page.EvaluateAsync<string>("""
        () => {
          const list = document.querySelector('.ni-list');
          const rows = list.querySelector('.ni-list-window');
          const data = Object.entries(list.dataset).map(([k, v]) => `${k}=${v}`).join(' ');
          return `${data} view=${list.querySelector('.ni-list-viewport').clientHeight} y=${rows ? rows.style.getPropertyValue('--ni-y') : ''}`
            + ` window=${rows ? rows.offsetHeight : 0}`;
        }
        """);

    /// <summary>Focuses the list.</summary>
    /// <param name="page">The page.</param>
    /// <returns>A task.</returns>
    internal static Task FocusAsync(IPage page) => List(page).FocusAsync();

    /// <summary>Presses a key on the focused list and waits until the list is settled.</summary>
    /// <param name="page">The page.</param>
    /// <param name="key">The key, for example <c>End</c>.</param>
    /// <returns>A task.</returns>
    internal static async Task PressAsync(IPage page, string key)
    {
        await page.Keyboard.PressAsync(key);
        await SettledAsync(page);
    }

    /// <summary>The tallest bounding height of any element of the page.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The height in px.</returns>
    internal static Task<double> TallestElementAsync(IPage page) =>
        page.EvaluateAsync<double>("() => Math.max(...[...document.querySelectorAll('*')].map((e) => e.getBoundingClientRect().height))");
}
