// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Dashboard;

/// <summary>A detached widget runs in its own window, its placeholder follows it, the window follows the shared
/// appearance, and
/// closing the window returns the widget.</summary>
[Category("Slow")] // Slow by design: a browser with two windows and an in-process sample.
public sealed class WidgetDetachJourneyTests : JourneyTest
{
    [Test, Property("Card", "TEST-WIDGET-DETACH")]
    public async Task DetachUseCloseReturnsWithState()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        using (JsonDocument state = await sample.PostCommandAsync("widget.setState", "{\"widget\":1,\"state\":{\"value\":5}}"))
        {
            UiSample.ThrowUnlessOk(state);
        }

        using (JsonDocument moved = await sample.PostCommandAsync("dashboard.move", "{\"widget\":1,\"index\":1}"))
        {
            UiSample.ThrowUnlessOk(moved);
        }

        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.B, DashboardJourneys.A, DashboardJourneys.C,
            DashboardJourneys.D);

        // Detach opens the widget's own window from this window.
        IPage window = await Context.RunAndWaitForPageAsync(() =>
            DashboardJourneys.Frame(Page, DashboardJourneys.A).Locator("[data-test=widget-detach]").ClickAsync());
        await window.Locator(".ni-detached[data-interactive='true']").WaitForAsync();
        ILocator value = window.Locator("[data-test=counter-widget-value]");
        await Assertions.Expect(value).ToHaveTextAsync("Counter 5");
        int moveButtons = await window.Locator("[data-test=widget-move-left], [data-test=widget-detach], [data-test=widget-close]").CountAsync();

        // Plus in the window: the dashboard's placeholder follows.
        await window.Locator("[data-test=counter-widget-add]").ClickAsync();
        await Assertions.Expect(value).ToHaveTextAsync("Counter 6");
        ILocator placeholder = DashboardJourneys.Frame(Page, DashboardJourneys.A).Locator("[data-test=widget-placeholder-status]");
        await Assertions.Expect(placeholder).ToHaveTextAsync("Detached · idle · 6 counts");

        // Theme, UI scale, and language made over REST reach the open window without a reload.
        _ = await Shells.RunAsync(sample, "ui.theme.set", "{\"value\":\"light\"}");
        _ = await Shells.RunAsync(sample, "ui.scale.set", "{\"value\":120}");
        _ = await Shells.RunAsync(sample, "ui.language.set", "{\"value\":\"de\"}");
        await Assertions.Expect(window.Locator("html")).ToHaveAttributeAsync("data-theme", "light");
        await Assertions.Expect(window.Locator("html")).ToHaveAttributeAsync("style", new Regex("font-size:\\s*120%"));
        await Assertions.Expect(window.Locator("html")).ToHaveAttributeAsync("lang", "de");
        await Assertions.Expect(window.Locator(".ni-widget-title")).ToHaveTextAsync("Zähler");

        // The window fits 320, 744, and 1440 px without sideways scroll.
        List<int> sideways = [];
        foreach (int width in (int[])[320, 744, 1440])
        {
            await window.SetViewportSizeAsync(width, 760);
            if (await window.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth"))
            {
                sideways.Add(width);
            }
        }

        // Closing the window returns the widget to its column with its state.
        await window.CloseAsync(new() { RunBeforeUnload = true });
        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.B, DashboardJourneys.A, DashboardJourneys.C,
            DashboardJourneys.D);
        await Assertions.Expect(DashboardJourneys.Frame(Page, DashboardJourneys.A)).ToHaveAttributeAsync("data-state", "shown",
            new() { Timeout = 15_000 });
        string back = await DashboardJourneys.Frame(Page, DashboardJourneys.A).Locator("[data-test=counter-widget-value]").InnerTextAsync();
        IReadOnlyList<(long Id, string Type, double Share, string State)> read = await DashboardJourneys.ReadAsync(
            sample);

        await Assert.That(moveButtons).IsEqualTo(0);
        await Assert.That(sideways).IsEmpty();
        await Assert.That(back).IsEqualTo("Counter 6");
        await Assert.That(read[1].Id).IsEqualTo(DashboardJourneys.A);
        await Assert.That(read[1].State).IsEqualTo("{\"value\":6}");
    }
}
