// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Dashboard;

/// <summary>The UI state saved at exit restores the open page and the layout; a damaged file gives the default with a
/// kept copy.</summary>
[Category("Slow")] // Slow by design: a browser and three in-process samples on one settings folder.
public sealed class UiStateSavedJourneyTests : JourneyTest
{
    [Test, Property("Card", "TEST-APP-UI-STATE-SAVED")]
    public async Task PageAndLayoutReturnAndDamagedFileIsKept()
    {
        string folder = TestRunTemp.CreateFolder("ni-uistate-").FullName;
        try
        {
            await Page.SetViewportSizeAsync(1920, 1080);
            await using (UiSample first = await UiSample.StartInAsync(folder))
            {
                await first.AcceptLicensesAsync();
                await DashboardJourneys.OpenAsync(Page, first);
                await DashboardJourneys.Frame(Page, DashboardJourneys.A).Locator("[data-test=widget-move-right]").ClickAsync();
                await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.B, DashboardJourneys.A,
                    DashboardJourneys.C, DashboardJourneys.D);
                await Shells.Entry(Page, "jobs").ClickAsync();
                await Shells.ExpectShownAsync(Page, "jobs");
            }

            IReadOnlyList<(long Id, string Type, double Share, string State)> restored;
            await using (UiSample second = await UiSample.StartInAsync(folder))
            {
                await second.AcceptLicensesAsync();
                await OpenInteractiveAsync(Page, second.Root.AbsoluteUri);
                await Shells.ExpectShownAsync(Page, "jobs");
                restored = await DashboardJourneys.ReadAsync(second);
            }

            // A damaged file: the default layout, one Warning, and the damaged bytes kept next to it.
            string file = Directory.EnumerateFiles(folder, "ui-state.json", SearchOption.AllDirectories).Single();
            await File.WriteAllTextAsync(file, "{\"pages\":");
            IReadOnlyList<(long Id, string Type, double Share, string State)> fresh;
            IReadOnlyList<ListedMessage> messages;
            await using (UiSample third = await UiSample.StartInAsync(folder))
            {
                await third.AcceptLicensesAsync();
                fresh = await DashboardJourneys.ReadAsync(third);
                messages = await Shells.MessagesAsync(third);
            }

            string kept = await File.ReadAllTextAsync(file + ".damaged");
            ListedMessage[] warnings = [.. messages.Where(static message => message.Type == "warning"
                && message.Text.Contains("ui-state", StringComparison.OrdinalIgnoreCase))];

            await Assert.That(restored.Select(static item => item.Id)).IsEquivalentTo(new[] { DashboardJourneys.B,
                DashboardJourneys.A, DashboardJourneys.C,
                DashboardJourneys.D });
            await Assert.That(fresh.Select(static item => item.Id)).IsEquivalentTo(new[] { DashboardJourneys.A,
                DashboardJourneys.B, DashboardJourneys.C,
                DashboardJourneys.D });
            await Assert.That(warnings.Length).IsEqualTo(1).Because(string.Join(" | ", messages.Select(static message =>
                message.Type + ": " + message.Text)));
            await Assert.That(kept).IsEqualTo("{\"pages\":");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
