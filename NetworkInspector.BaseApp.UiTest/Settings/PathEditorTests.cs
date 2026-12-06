// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Settings;

/// <summary>The path editor of <c>plugins.paths</c> and its file browser: the add field's placeholder, move tools that
/// say why they are
/// disabled at the ends, picker tooltips that say what they add, a browser head that names the setting, and a line that
/// counts the
/// files the type filter hides.</summary>
/// <remarks>Host effect: Contained. Each test runs the sample in the test process and drives headless Edge; the folders
/// and files are
/// made under <see cref="TestRunTemp"/>. Sync: the hooks of Components/Shared/SettingEditor.razor (ni-list-editor-row,
/// ni-list-editor-text, ni-list-editor-add, the Move up and Move down tools by name with aria-disabled and data-tip,
/// the Folder… and
/// File… buttons), of Components/Shared/FileBrowser.razor (file-browser, file-path, file-list, data-file,
/// filter-hidden), of the popup
/// frame (ni-popup-title), and the texts of BaseTexts named at each constant.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class PathEditorTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>The declared placeholder of <c>plugins.paths</c>, which replaces the generic path-editor placeholder
    /// (<c>REQ-SETTINGS-PLACEHOLDER-SHOWN</c>).</summary>
    private static string _PluginsPlaceholder => OperatingSystem.IsWindows()
        ? @"e.g. C:\plugins\my.dll"
        : "e.g. /opt/plugins/my.dll";

    /// <summary>Why Move up is disabled on the first entry. Sync: BaseTexts.</summary>
    private const string _AlreadyFirst = "Already the first entry";

    /// <summary>Why Move down is disabled on the last entry. Sync: BaseTexts.</summary>
    private const string _AlreadyLast = "Already the last entry";

    /// <summary>The Move up tool of an entry.</summary>
    /// <param name="entry">The entry row.</param>
    /// <returns>The locator.</returns>
    private static ILocator _MoveUp(ILocator entry) => entry.GetByRole(AriaRole.Button, new() { Name = "Move up", Exact =
        true });

    /// <summary>The Move down tool of an entry.</summary>
    /// <param name="entry">The entry row.</param>
    /// <returns>The locator.</returns>
    private static ILocator _MoveDown(ILocator entry) => entry.GetByRole(AriaRole.Button, new() { Name = "Move down", Exact =
        true });

    /// <summary>The disabled mark and the tooltip of a tool, as one text for an assertion: <c>disabled: {reason}</c> or
    /// <c>enabled</c>.</summary>
    /// <param name="tool">The tool.</param>
    /// <returns>The text.</returns>
    private static async Task<string> _StateAsync(ILocator tool)
    {
        string? disabled = await tool.GetAttributeAsync("aria-disabled");
        string? tip = await tool.GetAttributeAsync("data-tip");
        return disabled == "true"
            ? "disabled: " + tip
            : "enabled";
    }

    /// <summary>Types a path into the add field and adds it with Enter; waits for the entry count.</summary>
    /// <param name="paths">The row of <c>plugins.paths</c>.</param>
    /// <param name="path">The path.</param>
    /// <param name="count">The entry count after the add.</param>
    /// <returns>A task.</returns>
    private static async Task _AddAsync(ILocator paths, string path, int count)
    {
        ILocator add = paths.Locator(".ni-list-editor-add input");
        await add.FillAsync(path);
        await add.PressAsync("Enter");
        await Assertions.Expect(paths.Locator(".ni-list-editor-row")).ToHaveCountAsync(count);
    }

    #endregion

    #region Placeholder, move tools, picker tooltips

    /// <summary>Empty: the placeholder and no move tool; one entry: both moves disabled with their reasons; two
    /// entries: the outer
    /// moves disabled with their reasons, the inner ones move; the pickers say what they add.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-SETTINGS-PATH-EDITOR")]
    public async Task PlaceholderMoveToolsAtTheEndsAndPickerTooltips()
    {
        string first = TestRunTemp.CreateFolder("ni-move-a-").FullName;
        string second = TestRunTemp.CreateFolder("ni-move-b-").FullName;
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "application", "plugins.paths");
        ILocator paths = SettingsJourneys.Row(Page, "plugins.paths");
        ILocator entries = paths.Locator(".ni-list-editor-row");

        // Empty: the placeholder, no move tool.
        string? placeholder = await paths.Locator(".ni-list-editor-add input").GetAttributeAsync("placeholder");
        int emptyMoves = await _MoveUp(paths).CountAsync() + await _MoveDown(paths).CountAsync();

        // One entry: both moves disabled with their reasons.
        await _AddAsync(paths, first, 1);
        string oneUp = await _StateAsync(_MoveUp(entries.Nth(0)));
        string oneDown = await _StateAsync(_MoveDown(entries.Nth(0)));

        // Two entries: the outer moves disabled, the inner ones enabled and moving.
        await _AddAsync(paths, second, 2);
        string firstUp = await _StateAsync(_MoveUp(entries.Nth(0)));
        string firstDown = await _StateAsync(_MoveDown(entries.Nth(0)));
        string secondUp = await _StateAsync(_MoveUp(entries.Nth(1)));
        string secondDown = await _StateAsync(_MoveDown(entries.Nth(1)));
        await _MoveDown(entries.Nth(0)).ClickAsync();
        await Assertions.Expect(paths.Locator(".ni-list-editor-text")).ToHaveTextAsync([second, first]);
        await _MoveUp(entries.Nth(1)).ClickAsync();
        await Assertions.Expect(paths.Locator(".ni-list-editor-text")).ToHaveTextAsync([first, second]);

        // The pickers say what they add.
        string? folderTip = await paths.Locator("button", new() { HasText = "Folder…" }).GetAttributeAsync("data-tip");
        string? fileTip = await paths.Locator("button", new() { HasText = "File…" }).GetAttributeAsync("data-tip");

        await Assert.That(placeholder).IsEqualTo(_PluginsPlaceholder);
        await Assert.That(emptyMoves).IsEqualTo(0);
        await Assert.That(oneUp).IsEqualTo("disabled: " + _AlreadyFirst);
        await Assert.That(oneDown).IsEqualTo("disabled: " + _AlreadyLast);
        await Assert.That(firstUp).IsEqualTo("disabled: " + _AlreadyFirst);
        await Assert.That(firstDown).IsEqualTo("enabled");
        await Assert.That(secondUp).IsEqualTo("enabled");
        await Assert.That(secondDown).IsEqualTo("disabled: " + _AlreadyLast);
        await Assert.That(folderTip).IsEqualTo("Add a folder");
        await Assert.That(fileTip).IsEqualTo("Add a file");
    }

    #endregion

    #region File browser for a setting

    /// <summary>The file browser opened from <c>plugins.paths</c> names the setting in its head, lists the sub-folder
    /// and the one
    /// <c>.dll</c>, and says that 3 files are hidden by the type filter; a folder with no hidden file shows no such
    /// line.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-SETTINGS-PATH-BROWSER")]
    public async Task BrowserNamesItsSettingAndCountsTheFilesItsFilterHides()
    {
        string folder = TestRunTemp.CreateFolder("ni-browser-").FullName;
        foreach (string name in new[] { "a.dll", "b.txt", "c.json", "d.pdb" })
        {
            await File.WriteAllTextAsync(Path.Combine(folder, name), "x");
        }

        string sub = Directory.CreateDirectory(Path.Combine(folder, "sub")).FullName;
        await File.WriteAllTextAsync(Path.Combine(sub, "e.dll"), "x");
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "application", "plugins.paths");

        // The file picker of plugins.paths: the head names the setting.
        await SettingsJourneys.Row(Page, "plugins.paths").Locator("button", new() { HasText = "File…" }).ClickAsync();
        ILocator browser = Page.Locator("[data-test=file-browser]");
        await Assertions.Expect(Page.Locator(".ni-popup", new() { Has = browser }).Locator(".ni-popup-title"))
            .ToHaveTextAsync("Choose a file for plugins.paths");

        // The folder: the sub-folder and a.dll; three files hidden by the type filter.
        // Sync: BaseTexts (the hidden-files line).
        await browser.Locator("[data-test=file-path]").FillAsync(folder);
        await browser.Locator("[data-test=file-path]").PressAsync("Tab");
        ILocator list = browser.Locator("[data-test=file-list]");
        await Assertions.Expect(list.Locator("[data-file='a.dll']")).ToBeVisibleAsync();
        await Assertions.Expect(browser.Locator("[data-test=filter-hidden]")).ToHaveTextAsync(new Regex(@"^3 files are hidden by the type filter \*?\.dll$"));
        string[] shown = await list.Locator(".ni-file-entry").EvaluateAllAsync<string[]>("(all) => all.map((entry) => entry.dataset.file)");

        // The sub-folder hides nothing: no line.
        await list.Locator("[data-file='sub']").DblClickAsync();
        await Assertions.Expect(list.Locator("[data-file='e.dll']")).ToBeVisibleAsync();
        int hiddenInSub = await browser.Locator("[data-test=filter-hidden]").CountAsync();

        await Assert.That(shown).IsEquivalentTo(["sub", "a.dll"], CollectionOrdering.Matching);
        await Assert.That(hiddenInSub).IsEqualTo(0);
    }

    [Test, Property("Card", "TEST-SETTINGS-PATH-EDITORS")]
    public async Task SinglePathAndFolderListUsePickersAndFiltersFromTheirDeclaredKind()
    {
        string work = TestRunTemp.CreateFolder("ni-path-edit-").FullName;
        string jsonFile = Path.Combine(work, "a.json");
        string secondFile = Path.Combine(work, "b.json");
        await File.WriteAllTextAsync(jsonFile, "{}");
        await File.WriteAllTextAsync(secondFile, "{}");
        await File.WriteAllTextAsync(Path.Combine(work, "ignore.txt"), "x");

        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "application", "sample.importFile");

        // Single ExistingFile setting: only File… button; starts in documents when empty.
        ILocator importRow = SettingsJourneys.Row(Page, "sample.importFile");
        await Assertions.Expect(importRow.Locator("button", new() { HasText = "File…" })).ToHaveCountAsync(1);
        await Assertions.Expect(importRow.Locator("button", new() { HasText = "Folder…" })).ToHaveCountAsync(0);
        await importRow.Locator("button", new() { HasText = "File…" }).ClickAsync();
        ILocator browser = Page.Locator("[data-test=file-browser]");
        await Assertions.Expect(browser).ToBeVisibleAsync();
        string initialPath = await browser.Locator("[data-test=file-path]").InputValueAsync();
        await Assert.That(initialPath).IsNotEmpty();
        await browser.Locator("[data-test=file-path]").FillAsync(work);
        await browser.Locator("[data-test=file-path]").PressAsync("Tab");
        ILocator list = browser.Locator("[data-test=file-list]");
        await Assertions.Expect(list.Locator("[data-file='a.json']")).ToBeVisibleAsync();
        await Assertions.Expect(list.Locator("[data-file='ignore.txt']")).ToHaveCountAsync(0);
        await list.Locator("[data-file='a.json']").ClickAsync();
        ILocator popup = Page.Locator(".ni-popup", new() { Has = browser });
        await popup.GetByRole(AriaRole.Button, new() { Name = "Open", Exact = true }).ClickAsync();
        await Assertions.Expect(browser).ToHaveCountAsync(0);
        await Assertions.Expect(importRow.Locator("input.ni-input")).ToHaveValueAsync(jsonFile);

        // Re-opening starts in the current file's folder.
        await importRow.Locator("button", new() { HasText = "File…" }).ClickAsync();
        await Assertions.Expect(browser).ToBeVisibleAsync();
        await Assertions.Expect(browser.Locator("[data-test=file-path]")).ToHaveValueAsync(work);
        await popup.GetByRole(AriaRole.Button, new() { Name = "Cancel", Exact = true }).ClickAsync();
        await Assertions.Expect(browser).ToHaveCountAsync(0);

        // Folder list: only Folder… button (no File…).
        await SettingsJourneys.OpenAsync(Page, sample, "application", "sample.exportFolders");
        ILocator exportRow = SettingsJourneys.Row(Page, "sample.exportFolders");
        await Assertions.Expect(exportRow.Locator("button", new() { HasText = "Folder…" })).ToHaveCountAsync(1);
        await Assertions.Expect(exportRow.Locator("button", new() { HasText = "File…" })).ToHaveCountAsync(0);
    }

    [Test, Property("Card", "TEST-SETTINGS-PATH-BOTH-PICKERS")]
    public async Task FileOrFolderOffersBothPickersAndNewFileSuggestsCurrentFileName()
    {
        string work = TestRunTemp.CreateFolder("ni-path-save-").FullName;
        string current = Path.Combine(work, "report.csv");
        await using UiSample sample = await UiSample.StartAsync(builder =>
        {
            builder.Core.Settings.Add(
                NetworkInspector.BaseApp.Core.UserSettings.SettingScopeId.Application,
                "Test",
                registrar =>
                {
                    registrar.RegisterGroup("test", "Test", "Test path settings.");
                    _ = registrar.RegisterSetting(NetworkInspector.Settings.Setting.Path(
                        "test.export.file", "Export file", "test", current,
                        NetworkInspector.Settings.SettingPathKind.NewFile, ["*.csv"],
                        description: "CSV export destination."));
                });
        });
        await sample.AcceptLicensesAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "application", "plugins.paths");

        ILocator pluginsRow = SettingsJourneys.Row(Page, "plugins.paths");
        await Assertions.Expect(pluginsRow.Locator("button", new() { HasText = "Folder…" })).ToHaveCountAsync(1);
        await Assertions.Expect(pluginsRow.Locator("button", new() { HasText = "File…" })).ToHaveCountAsync(1);

        await SettingsJourneys.OpenAsync(Page, sample, "application", "test.export.file");
        ILocator saveRow = SettingsJourneys.Row(Page, "test.export.file");
        await Assertions.Expect(saveRow.Locator("button", new() { HasText = "File…" })).ToHaveCountAsync(1);
        await Assertions.Expect(saveRow.Locator("button", new() { HasText = "Folder…" })).ToHaveCountAsync(0);
        await saveRow.Locator("button", new() { HasText = "File…" }).ClickAsync();

        ILocator browser = Page.Locator("[data-test=file-browser]");
        await Assertions.Expect(browser).ToBeVisibleAsync();
        await Assertions.Expect(browser.Locator("[data-test=file-path]")).ToHaveValueAsync(work);
        await Assertions.Expect(browser.Locator("[data-test=file-name]")).ToHaveValueAsync("report.csv");
        await browser.Locator("[data-test=file-name]").FillAsync("next.csv");
        ILocator savePopup = Page.Locator(".ni-popup", new() { Has = browser });
        await savePopup.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await Assertions.Expect(browser).ToHaveCountAsync(0);
        await Assertions.Expect(saveRow.Locator("input.ni-input")).ToHaveValueAsync(Path.Combine(work, "next.csv"));
    }

    #endregion
}
