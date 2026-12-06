// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Settings;

/// <summary>UI tests for network-path refusal and notes in path editors and the file browser.</summary>
/// <remarks>Host effect: Contained (headless Edge, temporary settings folder; no real share contacted).</remarks>
[Category("Slow")]
public sealed class NetworkEditorTests : JourneyTest
{
    [Test, Property("Card", "TEST-SETTINGS-NETWORK-EDITORS")]
    public async Task PathEditorsRefuseNewSharesShowNotesForStoredSharesAndOpenLocalFallback()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string shareFile = @"\\server\share\in.json";
        string shareFolder = @"\\server\share\exports";
        await using UiSample sample = await UiSample.StartAsync(
            "--set", Invariant($"sample.exportFolders={JsonSerializer.Serialize(new[] { shareFolder })}"));
        await sample.AcceptLicensesAsync();
        await Page.SetViewportSizeAsync(1280, 900);

        // 1. Typing a share into sample.importFile is refused naming access.networkPaths.
        await SettingsJourneys.OpenAsync(Page, sample, "application", "sample.importFile");
        ILocator importRow = SettingsJourneys.Row(Page, "sample.importFile");
        ILocator importInput = importRow.Locator("input.ni-input");
        await importInput.FillAsync(shareFile);
        await importInput.PressAsync("Tab");
        await Assertions.Expect(importRow.Locator(".ni-problem")).ToContainTextAsync("access.networkPaths");

        // 2. Stored share in sample.exportFolders shows a note, opens browser in local fallback with note, and stays
        // removable.
        await SettingsJourneys.OpenAsync(Page, sample, "application", "sample.exportFolders");
        ILocator exportRow = SettingsJourneys.Row(Page, "sample.exportFolders");
        await Assertions.Expect(exportRow.Locator("[data-test=setting-network-note]"))
            .ToContainTextAsync("access.networkPaths");

        await exportRow.Locator("button", new() { HasText = "Folder…" }).ClickAsync();
        ILocator browser = Page.Locator("[data-test=file-browser]");
        await Assertions.Expect(browser).ToBeVisibleAsync();
        await Assertions.Expect(browser.Locator("[data-test=file-note]")).ToContainTextAsync("access.networkPaths");
        string fallbackPath = await browser.Locator("[data-test=file-path]").InputValueAsync();
        await Assert.That(fallbackPath.StartsWith(@"\\", StringComparison.Ordinal)).IsFalse();
        await Page.Locator(".ni-popup", new() { Has = browser })
            .GetByRole(AriaRole.Button, new() { Name = "Cancel", Exact = true }).ClickAsync();
        await Assertions.Expect(browser).ToHaveCountAsync(0);

        // Stored network entry remains removable.
        await exportRow.Locator(".ni-list-editor-row").First
            .GetByRole(AriaRole.Button, new() { Name = "Remove", Exact = true }).ClickAsync();
        await Assertions.Expect(exportRow.Locator(".ni-list-editor-row")).ToHaveCountAsync(0);

        // 3. Turning access.networkPaths on removes the refusal when typing a share.
        await SettingsJourneys.OpenAsync(Page, sample, "application", "access.networkPaths");
        ILocator switchRow = SettingsJourneys.Row(Page, "access.networkPaths");
        await switchRow.Locator("button[role=switch]").ClickAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true }).ClickAsync();
        await Assertions.Expect(switchRow.Locator("button[role=switch]")).ToHaveAttributeAsync("aria-checked", "true");

        await SettingsJourneys.OpenAsync(Page, sample, "application", "sample.importFile");
        importRow = SettingsJourneys.Row(Page, "sample.importFile");
        importInput = importRow.Locator("input.ni-input");
        await importInput.FillAsync(shareFile);
        await importInput.PressAsync("Tab");
        await Assertions.Expect(importRow.Locator(".ni-problem")).ToHaveCountAsync(0);
    }

    [Test, Property("Card", "TEST-POPUP-FILE-NETWORK")]
    public async Task FileBrowserRefusesTypedShareWhileSwitchIsOff()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "application", "sample.importFile");
        await SettingsJourneys.Row(Page, "sample.importFile")
            .Locator("button", new() { HasText = "File…" }).ClickAsync();

        ILocator browser = Page.Locator("[data-test=file-browser]");
        await Assertions.Expect(browser).ToBeVisibleAsync();
        ILocator pathInput = browser.Locator("[data-test=file-path]");
        await pathInput.FillAsync(@"\\server\share\dir");
        await pathInput.PressAsync("Tab");
        await Assertions.Expect(browser.Locator("[data-test=file-problem]"))
            .ToContainTextAsync("access.networkPaths");
    }
}
