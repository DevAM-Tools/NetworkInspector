// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Lists;

/// <summary>Go-to-row only where rows show their numbers: the four base list pages show neither the input nor numbers;
/// the sample's
/// Lists page shows a number on every row and the input, which reaches row 9,999,999,999, and a growing list keeps its
/// numbers whole
/// and true while it grows and refuses rows outside it with the range.</summary>
/// <remarks>Host effect: Contained. The sample runs in the test process and headless Edge draws it. Sync: the hooks of
/// Lists/VirtualList.razor (data-test=list-goto, ni-list-goto-help, ni-list-number, data-index, aria-selected,
/// data-count), the
/// data-test hooks of the sample's Lists/ListsPage.razor (list-kind, list-rate, list-count), and
/// <c>BaseTexts.ListGoToRange</c>.</remarks>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and a writer at up to 1,000,000 rows per second.
[NotInParallel]
public sealed class ListGoToTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>The base list pages that show no go-to-row input.</summary>
    private static readonly string[] _BasePages = ["plugins", "commands", "jobs", "messages"];

    /// <summary>The problems of the rendered rows as text, one per line: a row without its number, a number that is not
    /// its 1-based row
    /// (compared by digits, so the digit groups do not matter), or a number cut by its cell; empty when every row is
    /// right.</summary>
    private const string _NumbersScript = """
        () => {
          const problems = [];
          for (const row of document.querySelectorAll('.ni-list .ni-list-row[data-index]')) {
            const number = row.querySelector('.ni-list-number');
            if (!number) {
              problems.push(`row ${row.dataset.index}: no number`);
              continue;
            }

            const digits = number.textContent.replace(/\D/g, '');
            if (digits !== (BigInt(row.dataset.index) + 1n).toString()) {
              problems.push(`row ${row.dataset.index}: shows ${number.textContent}`);
            }

            if (number.scrollWidth > number.clientWidth + 0.5) {
              problems.push(`row ${row.dataset.index}: ${number.textContent} cut (${number.scrollWidth} > ${number.clientWidth})`);
            }
          }

          return problems.join('\n');
        }
        """;

    /// <summary>The digits of the number shown on the selected row.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The digits, without group separators.</returns>
    private static async Task<string> _SelectedNumberAsync(IPage page)
    {
        ILocator selected = page.Locator(".ni-list .ni-list-row[aria-selected=true]");
        await Assertions.Expect(selected).ToHaveCountAsync(1);
        string text = await selected.Locator(".ni-list-number").InnerTextAsync();
        return new string([.. text.Where(char.IsAsciiDigit)]);
    }

    /// <summary>The count of the list.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The count.</returns>
    private static async Task<long> _CountAsync(IPage page) =>
        long.Parse((await ListJourneys.List(page).GetAttributeAsync("data-count"))!, CultureInfo
            .InvariantCulture); // Non-null: always rendered.

    /// <summary>The width of the number cell of the first rendered row, in CSS px.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The width.</returns>
    private static Task<double> _NumberWidthAsync(IPage page) =>
        page.Locator(".ni-list .ni-list-row[data-index] .ni-list-number").First.EvaluateAsync<double>("(cell) => cell.getBoundingClientRect().width");

    /// <summary>Types a row number, presses Enter, and returns the go-to's problem text (empty when it went
    /// there).</summary>
    /// <param name="page">The page.</param>
    /// <param name="number">The typed text.</param>
    /// <returns>The problem text.</returns>
    private static async Task<string> _GoToRefusedAsync(IPage page, string number)
    {
        ILocator input = page.Locator("[data-test=list-goto]");
        await input.FillAsync(number);
        await input.PressAsync("Enter");
        ILocator help = page.Locator(".ni-list-goto-help");
        await Assertions.Expect(help).Not.ToBeEmptyAsync();
        return (await help.InnerTextAsync()).Trim();
    }

    #endregion

    #region Opt in

    [Test, Property("Card", "TEST-LIST-GOTO-OPT-IN")]
    public async Task BasePagesShowNoGoToAndTheListsPageNumbersItsRowsAndReachesRow9999999999()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();

        // The four base pages at 1920 px and at 390 px: no go-to input, no row numbers.
        List<string> shown = [];
        foreach ((int width, int height) in new[] { (1920, 1080), (390, 844) })
        {
            await Page.SetViewportSizeAsync(width, height);
            foreach (string id in _BasePages)
            {
                await NetworkInspector.BaseApp.UiTest.Pages.ListPageJourneys.OpenAsync(Page, sample, id);
                int inputs = await Page.Locator("[data-test=list-goto]").CountAsync();
                int numbers = await Page.Locator(".ni-list-number").CountAsync();
                if (inputs + numbers > 0)
                {
                    shown.Add(Invariant($"{id} at {width} px: {inputs} go-to input(s), {numbers} row number(s)"));
                }
            }
        }

        // The Lists page with 10^10 rows: a number on each row and the input; going to 9,999,999,999 selects the row
        // showing it.
        await Page.SetViewportSizeAsync(1280, 900);
        await ListJourneys.OpenAsync(Page, sample);
        await ListJourneys.SetCountAsync(Page, 10_000_000_000);
        int listInputs = await Page.Locator("[data-test=list-goto]").CountAsync();
        string atStart = await Page.EvaluateAsync<string>(_NumbersScript);
        int rendered = await Page.Locator(".ni-list .ni-list-row[data-index]").CountAsync();
        await ListJourneys.GoToAsync(Page, "9,999,999,999");
        string selected = await _SelectedNumberAsync(Page);
        string atTarget = await Page.EvaluateAsync<string>(_NumbersScript);

        await Assert.That(shown).IsEmpty().Because(string.Join('\n', shown));
        await Assert.That(listInputs).IsEqualTo(1);
        await Assert.That(rendered).IsGreaterThan(0);
        await Assert.That(atStart).IsEmpty().Because(atStart);
        await Assert.That(selected).IsEqualTo("9999999999");
        await Assert.That(atTarget).IsEmpty().Because(atTarget);
    }

    #endregion

    #region Numbers of a growing list

    [Test, Property("Card", "TEST-LIST-GOTO-NUMBERS")]
    public async Task AGrowingListKeepsItsNumbersWholeAndTrueAndGoToRefusesRowsOutsideIt()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await ListJourneys.OpenAsync(Page, sample);
        _ = await Page.Locator("[data-test=list-kind]").SelectOptionAsync("growing");

        // A slow writer first: the list passes 10 rows and is read with few digits.
        _ = await Page.Locator("[data-test=list-rate]").SelectOptionAsync("10000");
        await Page.WaitForFunctionAsync("() => Number(document.querySelector('.ni-list').dataset.count) >= 10", null, new() { Timeout = 15_000 });
        await ListJourneys.SettledAsync(Page);
        long earlyCount = await _CountAsync(Page);
        double earlyWidth = await _NumberWidthAsync(Page);
        List<string> problems = [];
        string early = await Page.EvaluateAsync<string>(_NumbersScript);
        if (early.Length > 0)
        {
            problems.Add(early);
        }

        // Then 1,000,000 rows per second up to 1,000,000 rows: the user reads the list at the end while it grows.
        _ = await Page.Locator("[data-test=list-rate]").SelectOptionAsync("1000000");
        await ListJourneys.FocusAsync(Page);
        await Page.Keyboard.PressAsync("End");
        Stopwatch growing = Stopwatch.StartNew();
        while (await _CountAsync(Page) < 1_000_000 && growing.Elapsed < TimeSpan.FromSeconds(30))
        {
            string now = await Page.EvaluateAsync<string>(_NumbersScript);
            if (now.Length > 0)
            {
                problems.Add(now);
            }
        }

        // The writer stops; the list settles at its last count: a batch the writer began before the stop still lands,
        // so the count
        // counts as last once it stayed the same for 300 ms.
        _ = await Page.Locator("[data-test=list-rate]").SelectOptionAsync("0");
        _ = await Page.WaitForFunctionAsync("""
            () => {
              const count = document.querySelector('.ni-list').dataset.count;
              const now = performance.now();
              if (window.__niLastCount !== count) {
                window.__niLastCount = count;
                window.__niSince = now;
                return false;
              }

              return now - window.__niSince >= 300;
            }
            """, null, new() { Timeout = 15_000, PollingInterval = 50 });
        await ListJourneys.SettledAsync(Page);
        long count = await _CountAsync(Page);
        double lateWidth = await _NumberWidthAsync(Page);
        string late = await Page.EvaluateAsync<string>(_NumbersScript);
        if (late.Length > 0)
        {
            problems.Add(late);
        }

        // Row 1 and the last row by the input; 0 and the row after the last are refused with the allowed range.
        await ListJourneys.GoToAsync(Page, "1");
        string first = await _SelectedNumberAsync(Page);
        await ListJourneys.GoToAsync(Page, count.ToString(CultureInfo.InvariantCulture));
        string last = await _SelectedNumberAsync(Page);
        string zero = await _GoToRefusedAsync(Page, "0");
        string above = await _GoToRefusedAsync(Page, (count + 1).ToString(CultureInfo.InvariantCulture));
        string range = Invariant($"Enter a row from 1 to {count:N0}.");

        await Assert.That(earlyCount).IsLessThan(1_000_000);
        await Assert.That(count).IsGreaterThanOrEqualTo(1_000_000);
        await Assert.That(problems).IsEmpty().Because(string.Join('\n', problems));
        await Assert.That(lateWidth).IsGreaterThan(earlyWidth).Because(Invariant(
            $"{earlyCount} rows: {earlyWidth} px; {count} rows: {lateWidth} px"));
        await Assert.That(first).IsEqualTo("1");
        await Assert.That(last).IsEqualTo(count.ToString(CultureInfo.InvariantCulture));
        await Assert.That(zero).IsEqualTo(range);
        await Assert.That(above).IsEqualTo(range);
    }

    #endregion
}
