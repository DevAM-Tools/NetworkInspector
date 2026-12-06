// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Plugins;

/// <summary>The plugin opt-in switch end to end: turning plugins on keeps every plugin surface, while off removes all
/// plugin surfaces and leaves stored plugin files unread and untouched.</summary>
/// <remarks>Host effect: Contained (in-process sample or owned child process in temporary folders; headless
/// Edge).</remarks>
[Category("Slow")] // Slow by design: browser and application processes.
[ParallelLimiter<ProcessTestLimit>]
public sealed class PluginSwitchTests : JourneyTest
{
    [Test, Property("Card", "TEST-PLUGIN-ENABLE")]
    public async Task SampleTurnsPluginsOnAndEveryPluginSurfaceAppears()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSettledAsync(sample);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        // Rail has Plugins and the sample plugin's page.
        IReadOnlyList<string> rail = await Shells.MenuIdsAsync(Page);
        await Assert.That(rail).Contains("plugins");

        // Plugins page lists the sample plugin as loaded.
        await Shells.OpenFromRailAsync(Page, "plugins");
        await Assertions.Expect(Page.Locator(".ni-list-row", new() { HasText = "Sample plugin" }))
            .ToContainTextAsync("loaded");

        // Settings shows the Plugins group with plugins.paths and the five plugin limits.
        await Shells.OpenFromRailAsync(Page, "settings");
        await Page.Locator("[data-scope='application']").ClickAsync();
        ILocator pluginsGroup = Page.Locator("[data-group='plugins']");
        await Assertions.Expect(pluginsGroup).ToBeVisibleAsync();
        await pluginsGroup.Locator("button").First.ClickAsync();
        await Assertions.Expect(pluginsGroup.Locator("[data-setting='plugins.paths']")).ToBeVisibleAsync();

        // About shows the Plugins row.
        await Shells.OpenFromRailAsync(Page, "about");
        await Assertions.Expect(Page.Locator("[data-test=about-page]")).ToContainTextAsync("Plugins");

        // Agent surfaces: plugins.list and app.status (plugins.settled).
        using JsonDocument list = await sample.PostCommandAsync("plugins.list", "{}");
        UiSample.ThrowUnlessOk(list);
        using JsonDocument status = await sample.PostCommandAsync("app.status", "{}");
        UiSample.ThrowUnlessOk(status);
        bool hasSettled = status.RootElement.GetProperty("result").GetProperty("fields").EnumerateArray()
            .Any(static field => field.GetProperty("name").GetString() == "plugins.settled");
        await Assert.That(hasSettled).IsTrue();
    }

    [Test, Property("Card", "TEST-PLUGIN-OFF-SET")]
    public async Task PluginsOffRefusesPluginPathsViaCliAndRest()
    {
        string folder = TestRunTemp.CreateFolder("ni-minimal-off-set-").FullName;
        try
        {
            ProcessResult cli = await RunningSample.RunAppToEndAsync("MinimalApplicationPath", folder,
                "--set", "plugins.paths=[]");
            await Assert.That(cli.ExitCode).IsEqualTo(2);
            await Assert.That(cli.Error).Contains("plugins.paths");

            await using RunningSample app = await RunningSample.StartAppInFolderAsync("MinimalApplicationPath", folder);
            await app.AcceptLicensesAsync();

            using JsonDocument set = await app.PostCommandAsync("settings.set",
                "{\"scope\":\"application\",\"key\":\"plugins.paths\",\"value\":\"[]\"}");
            await Assert.That(set.RootElement.GetProperty("ok").GetBoolean()).IsFalse();
            JsonElement error = set.RootElement.GetProperty("error");
            await Assert.That(error.GetProperty("code").GetString()).IsEqualTo("InvalidParameters");
            await Assert.That(error.GetProperty("message").GetString()).Contains("plugins.paths");
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Test, Property("Card", "TEST-PLUGIN-OFF-SURFACES")]
    public async Task PluginsOffExposesNoPluginPartAndLeavesStoredFilesUnreadAndUntouched()
    {
        TestPluginCopy marker = RunningSample.CopyTestPlugins("Marker");
        string markerFolder = marker.Folders["Marker"];
        string markerFile = Path.Combine(markerFolder, "ctor-ran.txt");
        string settingsFolder = TestRunTemp.CreateFolder("ni-minimal-off-surfaces-").FullName;
        string appFolder = Path.Combine(settingsFolder, "application");
        _ = Directory.CreateDirectory(appFolder);
        string storedPath = Path.Combine(appFolder, "plugins.json");
        string storedContent = JsonSerializer.Serialize(new Dictionary<string, string[]>
        {
            ["plugins.paths"] = [markerFolder],
        });
        await File.WriteAllTextAsync(storedPath, storedContent, Encoding.UTF8);
        byte[] beforeBytes = await File.ReadAllBytesAsync(storedPath);

        try
        {
            await using RunningSample app = await RunningSample.StartAppInFolderAsync("MinimalApplicationPath",
                settingsFolder);
            await Page.SetViewportSizeAsync(1280, 900);
            await OpenInteractiveAsync(Page, app.Root.AbsoluteUri);
            await Page.Locator("[data-test=license-accept]").ClickAsync();
            await Assertions.Expect(Page.Locator("[data-test=license-popup]")).ToHaveCountAsync(0);

            // No plugin code ran and no scan cache was created.
            await Assert.That(File.Exists(markerFile)).IsFalse();
            await Assert.That(Directory.Exists(Path.Combine(settingsFolder, "plugin-scan-cache"))).IsFalse();

            // Rail has no plugins entry.
            IReadOnlyList<string> rail = await Shells.MenuIdsAsync(Page);
            await Assert.That(rail).DoesNotContain("plugins");

            // Settings has no Plugins group or plugin limits.
            await Shells.OpenFromRailAsync(Page, "settings");
            await Page.Locator("[data-scope='application']").ClickAsync();
            await Assertions.Expect(Page.Locator("[data-group='plugins']")).ToHaveCountAsync(0);
            await Assertions.Expect(Page.Locator("[data-setting^='plugins.']")).ToHaveCountAsync(0);

            // About has no Plugins row in program info and no Plugins license group.
            await Shells.OpenFromRailAsync(Page, "about");
            string infoText = await Page.Locator("[data-test=about-page] dl").First.InnerTextAsync();
            await Assert.That(infoText).DoesNotContain("Plugins");
            IReadOnlyList<string> licenseGroups = await Page.Locator("[data-test=about-page] #licenses h3")
                .AllInnerTextsAsync();
            await Assert.That(licenseGroups).DoesNotContain("Plugins");

            // Agent surfaces: plugins.list is unknown, app.status omits plugins.settled.
            using JsonDocument list = await app.PostCommandAsync("plugins.list", "{}");
            await Assert.That(list.RootElement.GetProperty("ok").GetBoolean()).IsFalse();
            await Assert.That(list.RootElement.GetProperty("error").GetProperty("code").GetString())
                .IsEqualTo("UnknownCommand");

            using JsonDocument status = await app.PostCommandAsync("app.status", "{}");
            RunningSample.ThrowUnlessOk(status);
            bool hasSettled = status.RootElement.GetProperty("result").GetProperty("fields").EnumerateArray()
                .Any(static field => field.GetProperty("name").GetString() == "plugins.settled");
            await Assert.That(hasSettled).IsFalse();

            // /_plugins/ route is not mapped (returns 404).
            using HttpResponseMessage asset = await app.Http.GetAsync(
                new Uri("_plugins/test.marker/marker.js", UriKind.Relative));
            await Assert.That(asset.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

            // Changing and applying another application setting leaves application/plugins.json byte-for-byte
            // unchanged.
            await app.SetSettingAsync("log.level", "debug", "application");
            byte[] afterBytes = await File.ReadAllBytesAsync(storedPath);
            await Assert.That(afterBytes).IsEquivalentTo(beforeBytes, CollectionOrdering.Matching);
        }
        finally
        {
            if (Directory.Exists(settingsFolder))
            {
                Directory.Delete(settingsFolder, recursive: true);
            }

            if (Directory.Exists(markerFolder))
            {
                Directory.Delete(markerFolder, recursive: true);
            }
        }
    }
}
