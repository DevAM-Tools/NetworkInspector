// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Lists;

/// <summary>A source that fails rows 100 to 109 shows the reason on exactly those rows, and Retry reads them after
/// healing.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class ListSourceJourneyTests : JourneyTest
{
    [Test, Property("Card", "TEST-LIST-SOURCE")]
    public async Task FailedRowsShowTheReasonAndRetryReadsThemAfterHealing()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 1080);
        await ListJourneys.OpenAsync(Page, sample);
        await Page.Locator("[data-test=list-fail]").CheckAsync();

        // Rows 95 to 115 into view: go to row number 96 (0-based row 95 at the top).
        await ListJourneys.GoToAsync(Page, "96");
        string failedText = (await ListJourneys.Row(Page, 100).TextContentAsync())!;
        List<string> failedStates = [];
        List<string> neighborStates = [];
        for (long row = 95; row <= 115; row++)
        {
            string state = (await ListJourneys.Row(Page, row).GetAttributeAsync("data-state"))!;
            (row is >= 100 and <= 109 ? failedStates : neighborStates).Add(state);
        }

        int retryButtons = await Page.Locator(".ni-list-row[data-state=failed] .ni-list-retry").CountAsync();
        await ShotAsync(Page, "list-1280-failed-rows");

        // Heal the source, then Retry on row 100.
        await Page.Locator("[data-test=list-fail]").UncheckAsync();
        await ListJourneys.Row(Page, 100).Locator(".ni-list-retry").ClickAsync();
        await Assertions.Expect(Page.Locator(".ni-list-row[data-state=failed]")).ToHaveCountAsync(0);
        string healedText = (await ListJourneys.Row(Page, 105).TextContentAsync())!;

        await Assert.That(failedText).Contains("Could not read rows: disk gone");
        await Assert.That(failedStates.TrueForAll(static state => state == "failed")).IsTrue().Because(string.Join(',',
            failedStates));
        await Assert.That(neighborStates.TrueForAll(static state => state == "ready")).IsTrue().Because(string.Join(',',
            neighborStates));
        await Assert.That(retryButtons).IsEqualTo(10);
        await Assert.That(healedText).Contains("Item 106");
    }
}
