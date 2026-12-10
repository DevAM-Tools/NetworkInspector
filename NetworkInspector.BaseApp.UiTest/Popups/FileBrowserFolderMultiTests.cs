// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Popups;

/// <summary>UI tests for <c>Folder</c> mode multi-select, disabled file rows in <c>Folder</c> mode, <c>PathArray</c>
/// multi-pick wiring, and duplicate-skip / refusal handling.</summary>
/// <remarks>Host effect: Contained (in-process sample + temporary folders under <see cref="TestRunTemp"/>).</remarks>
[Category("Slow")]
public sealed class FileBrowserFolderMultiTests : JourneyTest
{
    [Test, Property("Card", "TEST-POPUP-FILE-FOLDER-MULTI")]
    public async Task FolderMultiSelectDisabledFilesAndPathArrayDuplicateHandlingWorkEndToEnd()
    {
        string work = TestRunTemp.CreateFolder("ni-fmulti-").FullName;
        string alpha = Directory.CreateDirectory(Path.Combine(work, "alpha")).FullName;
        string beta = Directory.CreateDirectory(Path.Combine(work, "beta")).FullName;
        await File.WriteAllTextAsync(Path.Combine(work, "note.txt"), "text");

        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "application", "sample.importFile");

        // 1. Single Path setting keeps MultiSelect disabled (no selection checkboxes).
        ILocator importRow = SettingsJourneys.Row(Page, "sample.importFile");
        await importRow.Locator("button", new() { HasText = "File…" }).ClickAsync();
        ILocator browser = Page.Locator("[data-test=file-browser]");
        await Assertions.Expect(browser).ToBeVisibleAsync();
        await browser.Locator("[data-test=file-path]").FillAsync(work);
        await browser.Locator("[data-test=file-path]").PressAsync("Tab");
        await Assertions.Expect(browser.Locator("[data-file='alpha']")).ToBeVisibleAsync();
        await Assertions.Expect(browser.Locator("[data-test=file-check]")).ToHaveCountAsync(0);
        await browser.Locator("[data-test=file-cancel]").ClickAsync();
        await Assertions.Expect(browser).ToHaveCountAsync(0);

        // 2. PathArray setting (plugins.paths) opens Folder picker with MultiSelect enabled.
        await SettingsJourneys.OpenAsync(Page, sample, "application", "plugins.paths");
        ILocator pluginsRow = SettingsJourneys.Row(Page, "plugins.paths");
        await pluginsRow.Locator("button", new() { HasText = "Folder…" }).ClickAsync();
        await Assertions.Expect(browser).ToBeVisibleAsync();
        await browser.Locator("[data-test=file-path]").FillAsync(work);
        await browser.Locator("[data-test=file-path]").PressAsync("Tab");
        await browser.Locator("[data-test=file-filter]").SelectOptionAsync(string.Empty);

        // note.txt in Folder mode carries aria-disabled on its row button (never on <li> listitem) with localized
        // tooltip and aria-description, and ignores actions.
        ILocator noteRow = browser.Locator("[data-file='note.txt']");
        ILocator noteButton = noteRow.Locator(".ni-file-row-button");
        await Assertions.Expect(noteRow).ToBeVisibleAsync();
        await Assert.That(await noteRow.GetAttributeAsync("aria-disabled")).IsNull();
        await Assertions.Expect(noteButton).ToHaveAttributeAsync("aria-disabled", "true");
        string? noteTip = await noteButton.GetAttributeAsync("data-tip");
        string? noteDesc = await noteButton.GetAttributeAsync("aria-description");
        await Assert.That(noteTip).IsNotNull();
        await Assert.That(noteTip!).IsNotEmpty();
        await Assert.That(noteDesc).IsEqualTo(noteTip);
        await Assertions.Expect(noteRow.Locator("[data-test=file-check]")).ToHaveCountAsync(0);

        await noteButton.ClickAsync(new() { Force = true });
        await noteButton.DblClickAsync(new() { Force = true });
        await noteButton.PressAsync("Space");
        await noteButton.PressAsync("Enter");
        await Assertions.Expect(browser).ToBeVisibleAsync();
        await Assertions.Expect(noteRow).ToHaveAttributeAsync("data-selected", "false");

        // Select alpha via checkbox and beta via keyboard Space, then Choose -> adds both alpha and beta.
        await browser.Locator("[data-file='alpha'] [data-test=file-check] input").CheckAsync();
        await browser.Locator("[data-file='beta'] button").FocusAsync();
        await Page.Keyboard.PressAsync("Space");
        await Assertions.Expect(browser.Locator("[data-file='alpha']")).ToHaveAttributeAsync("data-selected", "true");
        await Assertions.Expect(browser.Locator("[data-file='beta']")).ToHaveAttributeAsync("data-selected", "true");
        await browser.Locator("[data-test=file-choose]").ClickAsync();
        await Assertions.Expect(browser).ToHaveCountAsync(0);
        await Assertions.Expect(pluginsRow.Locator(".ni-list-editor-text")).ToHaveTextAsync([alpha, beta]);

        // Remove beta so only alpha remains, then multi-pick [alpha, beta] via Ctrl-click -> adds beta and shows
        // localized skipped-count note.
        await pluginsRow.Locator(".ni-list-editor-row").Nth(1).GetByRole(AriaRole.Button, new() { Name = "Remove" })
            .ClickAsync();
        await Assertions.Expect(pluginsRow.Locator(".ni-list-editor-text")).ToHaveTextAsync([alpha]);

        await pluginsRow.Locator("button", new() { HasText = "Folder…" }).ClickAsync();
        await Assertions.Expect(browser).ToBeVisibleAsync();
        await browser.Locator("[data-test=file-path]").FillAsync(work);
        await browser.Locator("[data-test=file-path]").PressAsync("Tab");
        await Assertions.Expect(browser.Locator("[data-file='alpha']")).ToBeVisibleAsync();
        await browser.Locator("[data-file='alpha'] button").ClickAsync();
        await browser.Locator("[data-file='beta'] button").ClickAsync(new() { Modifiers = [KeyboardModifier.Control] });
        await browser.Locator("[data-test=file-choose]").ClickAsync();
        await Assertions.Expect(browser).ToHaveCountAsync(0);
        await Assertions.Expect(pluginsRow.Locator(".ni-list-editor-text")).ToHaveTextAsync([alpha, beta]);
        await Assertions.Expect(pluginsRow.Locator("[data-test=setting-pick-note]")).ToBeVisibleAsync();

        // Multi-picking only already-present [alpha] clears the note and shows the duplicate refusal.
        await pluginsRow.Locator("button", new() { HasText = "Folder…" }).ClickAsync();
        await Assertions.Expect(pluginsRow.Locator("[data-test=setting-pick-note]")).ToHaveCountAsync(0);
        await browser.Locator("[data-test=file-path]").FillAsync(work);
        await browser.Locator("[data-test=file-path]").PressAsync("Tab");
        await browser.Locator("[data-file='alpha'] [data-test=file-check] input").CheckAsync();
        await browser.Locator("[data-test=file-choose]").ClickAsync();
        await Assertions.Expect(browser).ToHaveCountAsync(0);
        await Assertions.Expect(pluginsRow.Locator(".ni-problem")).ToBeVisibleAsync();
        await Assertions.Expect(pluginsRow.Locator(".ni-list-editor-text")).ToHaveTextAsync([alpha, beta]);

        // Choosing in Folder mode with no subfolder selected returns the current parent folder (work).
        await pluginsRow.Locator("button", new() { HasText = "Folder…" }).ClickAsync();
        await browser.Locator("[data-test=file-path]").FillAsync(work);
        await browser.Locator("[data-test=file-path]").PressAsync("Tab");
        await Assertions.Expect(browser.Locator("[data-file='alpha']")).ToBeVisibleAsync();
        await browser.Locator("[data-test=file-choose]").ClickAsync();
        await Assertions.Expect(browser).ToHaveCountAsync(0);
        await Assertions.Expect(pluginsRow.Locator(".ni-list-editor-text")).ToHaveTextAsync([alpha, beta, work]);

        // External Discard clears any displayed duplicate-skip note.
        await pluginsRow.Locator(".ni-list-editor-row").Nth(1).GetByRole(AriaRole.Button, new() { Name = "Remove" })
            .ClickAsync();
        await pluginsRow.Locator("button", new() { HasText = "Folder…" }).ClickAsync();
        await browser.Locator("[data-test=file-path]").FillAsync(work);
        await browser.Locator("[data-test=file-path]").PressAsync("Tab");
        await browser.Locator("[data-file='alpha'] [data-test=file-check] input").CheckAsync();
        await browser.Locator("[data-file='beta'] [data-test=file-check] input").CheckAsync();
        await browser.Locator("[data-test=file-choose]").ClickAsync();
        await Assertions.Expect(pluginsRow.Locator("[data-test=setting-pick-note]")).ToBeVisibleAsync();
        await Page.Locator("[data-test=discard]").ClickAsync();
        await Assertions.Expect(pluginsRow.Locator("[data-test=setting-pick-note]")).ToHaveCountAsync(0);
    }
}
