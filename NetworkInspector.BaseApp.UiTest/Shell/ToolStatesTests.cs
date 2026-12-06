// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using DashboardJourneys = NetworkInspector.BaseApp.UiTest.Dashboard.DashboardJourneys;

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>The states of declared tools: a disabled tool gives its reason and runs nothing, and a toggle carries its
/// pressed state,
/// its tooltip names that state and what a click does, and a click changes what it names.</summary>
/// <remarks>
/// Sync: the data-* hooks of NetworkInspector.BaseApp/Components/Shared/ToolRow.razor (data-tool), the adding-rows
/// tool of
/// samples/Sample.Application/Lists/ListsPage.razor.cs (id lists-adding, its two tooltips), and the counter widget's
/// tools of
/// samples/Sample.Application/Widgets/CounterWidget.razor.cs (id counter-widget-reset, its tooltip and
/// reason).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class ToolStatesTests : JourneyTest
{
    [Test, Property("Card", "TEST-UI-ICON-ACTIONS-STATES")]
    public async Task AddingRowsToolIsAToggleThatPausesAndResumesTheRows()
    {
        // The growing list at 10,000 rows per second.
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "lists").AbsoluteUri);
        _ = await Page.Locator("[data-test=list-kind]").SelectOptionAsync("growing");
        _ = await Page.Locator("[data-test=list-rate]").SelectOptionAsync("10000");
        ILocator adding = Page.Locator("[data-test=top-row] [data-tool=lists-adding]");
        ILocator tip = Page.Locator("#ni-tip");
        await _WaitCountAboveAsync(Page, 0);

        // On: pressed, and the tooltip says what a click does.
        await Assertions.Expect(adding).ToHaveAttributeAsync("aria-pressed", "true");
        await adding.HoverAsync();
        await Assertions.Expect(tip).ToHaveTextAsync("Adding rows: on — click to pause");
        string? onTip = await adding.GetAttributeAsync("data-tip");

        // A click pauses: not pressed, the tooltip names the pause, and the count stands still.
        await adding.ClickAsync();
        await Assertions.Expect(adding).ToHaveAttributeAsync("aria-pressed", "false");
        string? pausedTip = await adding.GetAttributeAsync("data-tip");
        await Page.Mouse.MoveAsync(0, 0);
        await adding.HoverAsync();
        await Assertions.Expect(tip).ToHaveTextAsync("Adding rows: paused — click to resume");

        // Real-time waits the card demands: a pause shows only over time (the list hears of new rows every 100 ms).
        await Task.Delay(300);
        long pausedAt = await _CountAsync(Page);
        await Task.Delay(700);
        long pausedLater = await _CountAsync(Page);

        // A second click resumes: pressed again, and the count grows past the paused one.
        await adding.ClickAsync();
        await Assertions.Expect(adding).ToHaveAttributeAsync("aria-pressed", "true");
        string? againTip = await adding.GetAttributeAsync("data-tip");
        await _WaitCountAboveAsync(Page, pausedLater);

        await Assert.That(onTip).IsEqualTo("Adding rows: on — click to pause");
        await Assert.That(pausedTip).IsEqualTo("Adding rows: paused — click to resume");
        await Assert.That(againTip).IsEqualTo(onTip);
        await Assert.That(pausedLater).IsEqualTo(pausedAt);
    }

    [Test, Property("Card", "TEST-UI-ICON-ACTIONS-STATES")]
    public async Task CounterWidgetResetAtZeroGivesItsReasonAndRunsNothing()
    {
        // One counter widget at 0, alone on the dashboard, so its header shows its tools inline.
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await DashboardJourneys.CloseAllAsync(sample);
        using (JsonDocument created = await sample.PostCommandAsync("widget.create", "{\"type\":\"sample.counter\"}"))
        {
            UiSample.ThrowUnlessOk(created);
        }

        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        ILocator counter = DashboardJourneys.FrameOfType(Page, "sample.counter");
        ILocator value = counter.Locator("[data-test=counter-widget-value]");
        ILocator reset = counter.Locator(".ni-widget-head .ni-tool-row > [data-tool=counter-widget-reset]");
        await Assertions.Expect(value).ToHaveTextAsync("Counter 0");

        // At 0: disabled with the reason as tooltip; a click and Enter run nothing.
        await Assertions.Expect(reset).ToHaveAttributeAsync("aria-disabled", "true");
        string? reason = await reset.GetAttributeAsync("data-tip");
        await reset.HoverAsync();
        await Assertions.Expect(Page.Locator("#ni-tip")).ToHaveTextAsync("Already 0");
        await reset.ClickAsync(new() { Force =
            true }); // Force: Playwright refuses to click an element with aria-disabled.
        await reset.FocusAsync();
        await Page.Keyboard.PressAsync("Enter");

        // Add one: once its state command is in the log, a Reset the click or Enter had run would be there too; Reset
        // is enabled now
        // with the action as tooltip.
        await counter.Locator("[data-test=counter-widget-add]").ClickAsync();
        await Assertions.Expect(value).ToHaveTextAsync("Counter 1");
        await Assertions.Expect(reset).Not.ToHaveAttributeAsync("aria-disabled", "true");
        string? action = await reset.GetAttributeAsync("data-tip");
        using JsonDocument log = JsonDocument.Parse(await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":1000}"));
        int stateCommands = log.RootElement.GetProperty("entries").EnumerateArray()
            .Count(static entry => entry.GetProperty("name").GetString() == "widget.setState");

        await Assert.That(reason).IsEqualTo("Already 0");
        await Assert.That(action).IsEqualTo("Reset this counter to 0");
        await Assert.That(stateCommands).IsEqualTo(1);
    }

    /// <summary>The row count the list shows.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The count.</returns>
    private static async Task<long> _CountAsync(IPage page) =>
        long.Parse((await page.Locator(".ni-list").GetAttributeAsync("data-count"))!, CultureInfo.InvariantCulture);

    /// <summary>Waits until the list shows more than <paramref name="count"/> rows.</summary>
    /// <param name="page">The page.</param>
    /// <param name="count">The count to pass.</param>
    /// <returns>A task.</returns>
    private static async Task _WaitCountAboveAsync(IPage page, long count) => _ = await page.WaitForFunctionAsync(
        "(count) => Number(document.querySelector('.ni-list').dataset.count) > count", count, new() { Timeout = 15_000 });
}
