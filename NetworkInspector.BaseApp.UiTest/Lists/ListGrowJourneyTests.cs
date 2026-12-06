// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Lists;

/// <summary>A list growing by 1,000,000 rows per second follows its end, keeps the rows when scrolled up, resumes on
/// End, and keeps
/// the selected item in place when all rows are replaced.</summary>
/// <remarks>Not in parallel: measures time in the page; other sample processes break the budget.</remarks>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and a writer at 1,000,000 rows per second.
[NotInParallel]
public sealed class ListGrowJourneyTests : JourneyTest
{
    [Test, Property("Card", "TEST-LIST-GROW")]
    public async Task FollowsKeepsResumesAndKeepsTheSelectedItemOnReplace()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await ListJourneys.OpenAsync(Page, sample);
        _ = await Page.Locator("[data-test=list-kind]").SelectOptionAsync("growing");
        _ = await Page.Locator("[data-test=list-rate]").SelectOptionAsync("1000000");
        await _WaitCountAboveAsync(Page, 100_000);

        // At the end: the last visible row rises with the count in three samples 300 ms apart.
        await ListJourneys.FocusAsync(Page);
        await Page.Keyboard.PressAsync("End");
        List<long> lastRows = [];
        for (int probe = 0; probe < 3; probe++)
        {
            // Real-time wait the card demands: the samples are 300 ms apart while the writer runs.
            await Task.Delay(300);
            lastRows.Add(long.Parse((await ListJourneys.VisibleAsync(Page)).Last, CultureInfo.InvariantCulture));
        }

        // One notch up: the first visible row and its top stay while the count grows by 1,000,000 or more.
        LocatorBoundingBoxResult listBox = (await ListJourneys.List(Page).BoundingBoxAsync())!;
        await Page.Mouse.MoveAsync(listBox.X + 40, listBox.Y + 40);
        await Page.Mouse.WheelAsync(0, -100);
        await ListJourneys.SettledAsync(Page);
        (string firstUp, double topUp) = await _FirstAsync(Page);
        long countUp = await _CountAsync(Page);
        await _WaitCountAboveAsync(Page, countUp + 1_000_000);
        (string firstLater, double topLater) = await _FirstAsync(Page);

        // End resumes following.
        await ListJourneys.FocusAsync(Page);
        await Page.Keyboard.PressAsync("End");
        await ListJourneys.SettledAsync(Page);
        long lastAtEnd = long.Parse((await ListJourneys.VisibleAsync(Page)).Last, CultureInfo.InvariantCulture);
        await _WaitCountAboveAsync(Page, await _CountAsync(Page) + 200_000);
        await ListJourneys.SettledAsync(Page);
        long lastFollowing = long.Parse((await ListJourneys.VisibleAsync(Page)).Last, CultureInfo.InvariantCulture);

        // Select row 42 in view, reverse the order: the same item stays selected at the same height.
        await ListJourneys.GoToAsync(Page, "41");
        await ListJourneys.Row(Page, 42).ClickAsync();
        await ListJourneys.SettledAsync(Page);
        // The item is the row's own cell: the row also shows its number, which moves with the row on a replace.
        string itemBefore = (await ListJourneys.Row(Page, 42).Locator(".ni-list-span").TextContentAsync())!.Trim();
        double topBefore = (await ListJourneys.Row(Page, 42).BoundingBoxAsync())!.Y;
        string generation = (await ListJourneys.List(Page).GetAttributeAsync("data-generation"))!;
        await Page.Locator("[data-test=list-reverse]").ClickAsync();
        await Assertions.Expect(ListJourneys.List(Page)).Not.ToHaveAttributeAsync("data-generation", generation);
        await ListJourneys.SettledAsync(Page);
        ILocator selected = Page.Locator(".ni-list-row[aria-selected=true]");
        await Assertions.Expect(selected).ToHaveCountAsync(1);
        string itemAfter = (await selected.Locator(".ni-list-span").TextContentAsync())!.Trim();
        double topAfter = (await selected.BoundingBoxAsync())!.Y;
        string state = await ListJourneys.StateAsync(Page);

        await Assert.That(lastRows[1]).IsGreaterThan(lastRows[0]).Because(string.Join(',', lastRows));
        await Assert.That(lastRows[2]).IsGreaterThan(lastRows[1]).Because(string.Join(',', lastRows));
        await Assert.That(firstLater).IsEqualTo(firstUp);
        await Assert.That(Math.Abs(topLater - topUp)).IsLessThanOrEqualTo(0.5);
        await Assert.That(lastFollowing).IsGreaterThan(lastAtEnd);
        await Assert.That(itemAfter).IsEqualTo(itemBefore).Because(state);
        await Assert.That(Math.Abs(topAfter - topBefore)).IsLessThanOrEqualTo(1).Because(state);
    }

    /// <summary>The count the list shows.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The count.</returns>
    private static async Task<long> _CountAsync(IPage page) =>
        long.Parse((await ListJourneys.List(page).GetAttributeAsync("data-count"))!, CultureInfo.InvariantCulture);

    /// <summary>Waits until the list shows more than <paramref name="count"/> rows.</summary>
    /// <param name="page">The page.</param>
    /// <param name="count">The count to pass.</param>
    /// <returns>A task.</returns>
    private static async Task _WaitCountAboveAsync(IPage page, long count) => _ = await page.WaitForFunctionAsync(
        "(count) => Number(document.querySelector('.ni-list').dataset.count) > count", count, new() { Timeout = 15_000 });

    /// <summary>The first visible row and its top relative to the view.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The index text and the top.</returns>
    private static async Task<(string Index, double Top)> _FirstAsync(IPage page)
    {
        string first = (await ListJourneys.VisibleAsync(page)).First;
        double top = await ListJourneys.Row(page, long.Parse(first, CultureInfo.InvariantCulture))
            .EvaluateAsync<double>(
            "(row) => row.getBoundingClientRect().top - row.closest('.ni-list-viewport').getBoundingClientRect().top");
        return (first, top);
    }
}
