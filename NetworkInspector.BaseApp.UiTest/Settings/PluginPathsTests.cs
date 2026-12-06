// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Settings;

/// <summary>Plugin paths from the Settings page: folders, a file, a subfolder that is not searched, a missing path, the
/// restart.</summary>
[Category("Slow")] // Slow by design: a browser and two sample runs with test plugins.
public sealed class PluginPathsTests : JourneyTest
{
    [Test, Property("Card", "TEST-PLUGIN-PATHS")]
    public async Task AddFoldersFileAndMissingPathRestartShowsRows()
    {
        TestPluginCopy folders = UiSample.CopyTestPlugins("Marker", "NoInventory");
        TestPluginCopy file = UiSample.CopyTestPlugins("SamplePlugin");
        TestPluginCopy nested = UiSample.CopyTestPlugins("GuardedBystanderPlugin");
        string marker = folders.Folders["Marker"];
        string inside = Path.Combine(marker, "nested");
        _ = Directory.CreateDirectory(inside);
        foreach (string dll in Directory.EnumerateFiles(nested.Folders["GuardedBystanderPlugin"], "*.dll"))
        {
            File.Copy(dll, Path.Combine(inside, Path.GetFileName(dll)));
        }

        string missing = Path.Combine(TestRunTemp.Root, "does-not-exist");
        string[] entries = [marker, folders.Folders["NoInventory"], Path.Combine(file.Folders["SamplePlugin"], "Sample.Application.Plugin.dll"), missing];

        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "application", "plugins.paths");
        ILocator paths = SettingsJourneys.Row(Page, "plugins.paths");
        ILocator add = paths.Locator(".ni-list-editor-add input");
        await add.FillAsync("plugins/x");
        await add.PressAsync("Enter");
        string relative = await paths.Locator(".ni-problem").InnerTextAsync();
        for (int index = 0; index < entries.Length; index++)
        {
            await add.FillAsync(entries[index]);
            await add.PressAsync("Enter");
            await Assertions.Expect(paths.Locator(".ni-list-editor-row")).ToHaveCountAsync(index + 1);
        }

        await SettingsJourneys.ApplyAsync(Page);
        string notice = await Page.Locator("[data-test=notices] [data-notice='settings.restart'] .ni-notice-text").InnerTextAsync();

        await using UiSample restarted = await sample.RestartAsync();
        await restarted.AcceptLicensesAsync();
        await Shells.WaitSettledAsync(restarted);
        string list = await Shells.RunAsync(restarted, "plugins.list", "{\"pageSize\":100}");
        using JsonDocument rows = JsonDocument.Parse(list);
        JsonElement[] plugins = [.. rows.RootElement.GetProperty("entries").EnumerateArray()];
        string[] names = [.. plugins.Select(static row => row.GetProperty("name").GetString() ?? string.Empty)];
        JsonElement[] failed = [.. plugins.Where(static row => row.GetProperty("state").GetString() == "failed")];

        // The Plugins page shows the same rows: one per listed plugin, the missing path failed.
        await Page.SetViewportSizeAsync(2560, 1440);
        await JourneyTest.OpenInteractiveAsync(Page, new Uri(restarted.Root, "plugins").AbsoluteUri);
        await Page.Locator("[data-test=plugins-page]").WaitForAsync();
        await Assertions.Expect(Page.Locator(".ni-list").First).ToHaveAttributeAsync("data-count", plugins.Length.ToString(CultureInfo
            .InvariantCulture));
        ILocator failedRow = Page.Locator(".ni-list-row", new() { Has = Page.Locator(".ni-entry-state", new() { HasTextRegex = new Regex("^\\s*failed\\s*$") }) });
        await Assertions.Expect(failedRow).ToHaveCountAsync(1);
        string failedText = await failedRow.InnerTextAsync();
        int bystanderRows = await Page.Locator(".ni-list-row", new() { HasText = "Guarded Bystander Plugin" }).CountAsync();

        await Assert.That(relative).Contains("plugins/x");
        await Assert.That(notice).Contains("plugins.paths");
        await Assert.That(names).Contains("testplugins.marker");
        await Assert.That(names).Contains("test.licensevariant");
        await Assert.That(names).Contains("sample.plugin");
        await Assert.That(names).DoesNotContain("test.bystander");
        await Assert.That(failed.Length).IsEqualTo(1).Because(list);
        await Assert.That(failed[0].GetRawText()).Contains("does-not-exist");
        await Assert.That(failedText).Contains("does-not-exist");
        await Assert.That(bystanderRows).IsEqualTo(0);
    }
}
