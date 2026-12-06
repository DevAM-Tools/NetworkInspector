// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Dashboard;

/// <summary>The add control and an agent create widgets the same way, with new ids, up to <c>ui.widgets</c>.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class WidgetTypesJourneyTests : JourneyTest
{
    [Test, Property("Card", "TEST-WIDGET-TYPES")]
    public async Task AddControlAndAgentCreateUpToTheLimit()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", "ui.widgets=2");
        await DashboardJourneys.CloseAllAsync(sample);
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        await Assertions.Expect(Page.Locator(".ni-dash-empty")).ToBeVisibleAsync();

        // The add control: the creation popup asks for the start value.
        await _AddCounterAsync(Page, "3");
        await Assertions.Expect(Page.Locator(".ni-dash-cols > .ni-widget")).ToHaveCountAsync(1);

        // An agent creates the second one.
        using JsonDocument created = await sample.PostCommandAsync("widget.create", "{\"type\":\"sample.counter\",\"state\":{\"value\":7}}");
        UiSample.ThrowUnlessOk(created);
        await Assertions.Expect(Page.Locator(".ni-dash-cols > .ni-widget")).ToHaveCountAsync(2);
        IReadOnlyList<(long Id, string Type, double Share, string State)> read = await DashboardJourneys.ReadAsync(
            sample);

        // A third add is refused with the hit sentence of ui.widgets.
        await _AddCounterAsync(Page, "5");
        await Assertions.Expect(Page.Locator("#ni-toast")).ToContainTextAsync("ui.widgets");
        string toast = await Page.Locator("#ni-toast").InnerTextAsync();
        int shown = await Page.Locator(".ni-dash-cols > .ni-widget").CountAsync();
        string[] values = [.. await Page.Locator("[data-test=counter-widget-value]").AllInnerTextsAsync()];

        await Assert.That(read.Count).IsEqualTo(2);
        await Assert.That(read[0].Id).IsNotEqualTo(read[1].Id);
        await Assert.That(read.Select(static item => item.State)).IsEquivalentTo(["{\"value\":3}", "{\"value\":7}"], CollectionOrdering.Any);
        await Assert.That(toast).Contains("2");
        await Assert.That(shown).IsEqualTo(2);
        await Assert.That(values).IsEquivalentTo(["Counter 3", "Counter 7"], CollectionOrdering.Any);
    }

    /// <summary>Adds a counter through the add control and its creation popup.</summary>
    /// <param name="page">The page.</param>
    /// <param name="start">The start value.</param>
    /// <returns>A task.</returns>
    private static async Task _AddCounterAsync(IPage page, string start)
    {
        await page.Locator("[data-tool=dash-add]").ClickAsync();
        await page.Locator("[data-popover=dash-add] [data-type='sample.counter']").ClickAsync();
        ILocator value = page.Locator("[data-test=counter-start-value]");
        await value.FillAsync(start);
        await page.Locator("[data-test=counter-start-ok]").ClickAsync();
        await Assertions.Expect(page.Locator("[data-test=counter-start-popup]")).ToHaveCountAsync(0);
    }
}
