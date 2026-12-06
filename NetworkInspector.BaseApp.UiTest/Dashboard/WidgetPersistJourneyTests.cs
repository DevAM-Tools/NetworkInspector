// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Dashboard;

/// <summary>The arranged layout survives restarts, keeps the entry of a missing plugin, and Reset restores the
/// default.</summary>
[Category("Slow")] // Slow by design: a browser and four in-process samples on one settings folder.
public sealed class WidgetPersistJourneyTests : JourneyTest
{
    [Test, Property("Card", "TEST-WIDGET-PERSIST")]
    public async Task LayoutReturnsKeepsMissingPluginEntryAndResets()
    {
        // One settings folder for every run (the test owns it); the runs differ only in their plugin folder.
        string folder = TestRunTemp.CreateFolder("ni-persist-").FullName;
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        try
        {
            await using (UiSample first = await _StartAsync(folder, plugins.Set))
            {
                await DashboardJourneys.CloseAllAsync(first);
                foreach (string json in (string[])["{\"type\":\"testplugins.gauge\"}", "{\"type\":\"sample.counter\",\"state\":{\"value\":7}}",
                    "{\"type\":\"sample.clock\"}"])
                {
                    using JsonDocument created = await first.PostCommandAsync("widget.create", json);
                    UiSample.ThrowUnlessOk(created);
                }

                IReadOnlyList<(long Id, string Type, double Share, string State)> made = await DashboardJourneys
                    .ReadAsync(first);
                using JsonDocument widened = await first.PostCommandAsync("dashboard.resize",
                    Invariant($"{{\"left\":{made[1].Id},\"right\":{made[2].Id},\"leftShare\":0.6}}"));
                UiSample.ThrowUnlessOk(widened);
            }

            IReadOnlyList<(long Id, string Type, double Share, string State)> restored;
            string[] shownRestored;
            await using (UiSample second = await _StartAsync(folder, plugins.Set))
            {
                restored = await DashboardJourneys.ReadAsync(second);
                shownRestored = await _ShownTypesAsync(second, 3);
            }

            IReadOnlyList<(long Id, string Type, double Share, string State)> without;
            string[] shownWithout;
            await using (UiSample third = await _StartAsync(folder, "plugins.paths=[]"))
            {
                without = await DashboardJourneys.ReadAsync(third);
                shownWithout = await _ShownTypesAsync(third, 2);
            }

            string[] shownAgain;
            IReadOnlyList<(long Id, string Type, double Share, string State)> reset;
            await using (UiSample fourth = await _StartAsync(folder, plugins.Set))
            {
                shownAgain = await _ShownTypesAsync(fourth, 3);
                await Page.Locator("[data-tool=dash-menu]").ClickAsync();
                await Page.Locator("[data-test=dash-reset]").ClickAsync();
                await Page.Locator("[data-test=confirm-ok]").ClickAsync();
                await Assertions.Expect(Page.Locator(".ni-dash-cols > .ni-widget")).ToHaveCountAsync(4);
                reset = await DashboardJourneys.ReadAsync(fourth);
            }

            await Assert.That(restored.Select(static item => item.Type)).IsEquivalentTo(["testplugins.gauge", "sample.counter", "sample.clock"]);
            await Assert.That(restored[1].State).IsEqualTo("{\"value\":7}");
            await Assert.That(restored[1].Share).IsGreaterThan(restored[2].Share);
            await Assert.That(shownRestored).IsEquivalentTo(["testplugins.gauge", "sample.counter", "sample.clock"]);
            await Assert.That(without.Select(static item => item.Type)).IsEquivalentTo(["sample.counter", "sample.clock"]);
            await Assert.That(shownWithout).IsEquivalentTo(["sample.counter", "sample.clock"]);
            await Assert.That(shownAgain).IsEquivalentTo(["testplugins.gauge", "sample.counter", "sample.clock"]);
            await Assert.That(reset.Select(static item => item.Type)).IsEquivalentTo(["sample.counter", "sample.clock", "sample.counter", "sample.clock"]);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Starts a run on the folder with one plugin setting and accepts the licenses.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="plugins">The <c>plugins.paths</c> assignment.</param>
    /// <returns>The run.</returns>
    private static async Task<UiSample> _StartAsync(string folder, string plugins)
    {
        UiSample sample = await UiSample.StartInAsync(folder, "--set", plugins);
        await sample.AcceptLicensesAsync();
        await Shells.WaitSettledAsync(sample);
        return sample;
    }

    /// <summary>Opens the dashboard and reads the shown column types once <paramref name="count"/> show.</summary>
    /// <param name="sample">The run.</param>
    /// <param name="count">The expected count.</param>
    /// <returns>The types, left to right.</returns>
    private async Task<string[]> _ShownTypesAsync(UiSample sample, int count)
    {
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        await Assertions.Expect(Page.Locator(".ni-dash-cols > .ni-widget")).ToHaveCountAsync(count);
        return [.. await Page.Locator(".ni-dash-cols > .ni-widget").EvaluateAllAsync<string[]>("cols => cols.map(c => c.dataset.type)")];
    }
}
