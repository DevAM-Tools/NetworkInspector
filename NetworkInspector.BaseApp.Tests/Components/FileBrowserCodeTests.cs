// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The head of a file browser for a setting (<see cref="FileBrowser.SettingTitle"/>) per mode and language,
/// none without a
/// setting, and the line that counts the files the type filter hides, singular and plural.</summary>
/// <remarks>Host effect: Contained (pure members, no I/O).</remarks>
public sealed class FileBrowserCodeTests
{
    /// <summary>The English texts.</summary>
    private static readonly BaseTexts _En = new();

    /// <summary>The German texts.</summary>
    private static readonly BaseTexts _De = new BaseTextsGerman();

    [Test]
    public async Task HeadNamesTheSettingPerMode()
    {
        string? open = FileBrowser.SettingTitle(new FileBrowserParameters(FileBrowserMode.Open, ForSetting: "plugins.paths"), _En);
        string? save = FileBrowser.SettingTitle(new FileBrowserParameters(FileBrowserMode.Save, ForSetting: "plugins.paths"), _En);
        string? folder = FileBrowser.SettingTitle(new FileBrowserParameters(FileBrowserMode.Folder, ForSetting: "plugins.paths"),
            _En);
        string? german = FileBrowser.SettingTitle(new FileBrowserParameters(FileBrowserMode.Folder, ForSetting: "plugins.paths"),
            _De);

        await Assert.That(open).IsEqualTo("Choose a file for plugins.paths");
        await Assert.That(save).IsEqualTo("Choose a file for plugins.paths");
        await Assert.That(folder).IsEqualTo("Choose a folder for plugins.paths");
        await Assert.That(german).IsEqualTo("Ordner für plugins.paths wählen");
        await Assert.That(_De.FileBrowserForSetting("plugins.paths")).IsEqualTo("Datei für plugins.paths wählen");
    }

    [Test]
    public async Task NoHeadWithoutASetting()
    {
        string? none = FileBrowser.SettingTitle(new FileBrowserParameters(FileBrowserMode.Open), _En);
        string? empty = FileBrowser.SettingTitle(new FileBrowserParameters(FileBrowserMode.Folder, ForSetting: string
            .Empty), _En);

        await Assert.That(none).IsNull();
        await Assert.That(empty).IsNull();
    }

    [Test]
    public async Task HeadKeepsAMarkupKeyAsText()
    {
        string? head = FileBrowser.SettingTitle(new FileBrowserParameters(FileBrowserMode.Open, ForSetting: "<b>x</b>"), _En);

        await Assert.That(head).IsEqualTo("Choose a file for <b>x</b>");
    }

    [Test]
    public async Task SettingTitleRefusesNullArguments()
    {
        await Assert.That(() => FileBrowser.SettingTitle(null!, _En)).Throws<ArgumentNullException>();
        await Assert.That(() => FileBrowser.SettingTitle(new FileBrowserParameters(FileBrowserMode.Open), null!))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task HiddenFilesLineSingularAndPluralInEnglishAndGerman()
    {
        await Assert.That(_En.FilesHiddenByFilter(1, "*.dll")).IsEqualTo("1 file is hidden by the type filter *.dll");
        await Assert.That(_En.FilesHiddenByFilter(3, "*.dll")).IsEqualTo("3 files are hidden by the type filter *.dll");
        await Assert.That(_De.FilesHiddenByFilter(1, "*.dll")).IsEqualTo("1 Datei ist durch den Typfilter *.dll ausgeblendet");
        await Assert.That(_De.FilesHiddenByFilter(3, "*.dll")).IsEqualTo("3 Dateien sind durch den Typfilter *.dll ausgeblendet");
    }
}
