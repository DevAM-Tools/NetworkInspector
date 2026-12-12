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

    [Test]
    public async Task FileSizeFormatsIecBoundariesPromotionAndMissingValues()
    {
        await Assert.That(DisplayFormat.FileSize(null)).IsEqualTo("—");
        await Assert.That(DisplayFormat.FileSize(-1)).IsEqualTo("—");
        await Assert.That(DisplayFormat.FileSize(0)).IsEqualTo("0 B");
        await Assert.That(DisplayFormat.FileSize(1_023)).IsEqualTo("1023 B");
        await Assert.That(DisplayFormat.FileSize(1_024)).IsEqualTo("1.0 KiB");
        await Assert.That(DisplayFormat.FileSize(2_048)).IsEqualTo("2.0 KiB");
        await Assert.That(DisplayFormat.FileSize(1_048_524)).IsEqualTo("1023.9 KiB");
        await Assert.That(DisplayFormat.FileSize(1_048_525)).IsEqualTo("1.0 MiB");
        await Assert.That(DisplayFormat.FileSize(1_572_864)).IsEqualTo("1.5 MiB");
        await Assert.That(DisplayFormat.FileSize(1L << 30)).IsEqualTo("1.0 GiB");
        await Assert.That(DisplayFormat.FileSize(1L << 40)).IsEqualTo("1.0 TiB");
        await Assert.That(DisplayFormat.FileSize(1L << 50)).IsEqualTo("1.0 PiB");
        await Assert.That(DisplayFormat.FileSize(1L << 60)).IsEqualTo("1.0 EiB");
        await Assert.That(DisplayFormat.FileSize(long.MaxValue)).IsEqualTo("8.0 EiB");
    }

    [Test]
    public async Task DriveKindLabelCoversAllWireKindsInEnglishAndGerman()
    {
        await Assert.That(FileBrowser.DriveKindLabel("fixed", _En)).IsEqualTo("Fixed");
        await Assert.That(FileBrowser.DriveKindLabel("removable", _En)).IsEqualTo("Removable");
        await Assert.That(FileBrowser.DriveKindLabel("network", _En)).IsEqualTo("Network");
        await Assert.That(FileBrowser.DriveKindLabel("cdRom", _En)).IsEqualTo("CD-ROM");
        await Assert.That(FileBrowser.DriveKindLabel("ram", _En)).IsEqualTo("RAM");
        await Assert.That(FileBrowser.DriveKindLabel("unknown", _En)).IsEqualTo("Unknown");
        await Assert.That(FileBrowser.DriveKindLabel("fixed", _De)).IsEqualTo("Festplatte");
        await Assert.That(FileBrowser.DriveKindLabel("removable", _De)).IsEqualTo("Wechseldatenträger");
        await Assert.That(FileBrowser.DriveKindLabel("network", _De)).IsEqualTo("Netzwerk");
        await Assert.That(FileBrowser.DriveKindLabel("cdRom", _De)).IsEqualTo("CD-ROM");
        await Assert.That(FileBrowser.DriveKindLabel("ram", _De)).IsEqualTo("RAM");
        await Assert.That(FileBrowser.DriveKindLabel("unknown", _De)).IsEqualTo("Unbekannt");
    }

    [Test]
    public async Task FilterDrivesHidesNetworkDrivesWhenCallerDeniesNetwork()
    {
        DriveEntry[] drives =
        [
            new DriveEntry(@"C:\", "fixed", "System"),
            new DriveEntry(@"Z:\", "network", null),
        ];

        IReadOnlyList<DriveEntry> follow = FileBrowser.FilterDrives(drives, NetworkPermission.FollowSwitch);
        IReadOnlyList<DriveEntry> deny = FileBrowser.FilterDrives(drives, NetworkPermission.Deny);

        await Assert.That(follow.Select(static d => d.Path)).IsEquivalentTo([@"C:\", @"Z:\"], CollectionOrdering.Matching);
        await Assert.That(deny.Select(static d => d.Path)).IsEquivalentTo([@"C:\"], CollectionOrdering.Matching);
    }

    [Test, Property("Card", "TEST-POPUP-FILE-BROWSER")]
    public async Task MatchTypedFilePrefersExactMatchAndRefusesAmbiguousCaseVariants()
    {
        FileEntry lower = new("report.txt", Folder: false, Size: 10, Modified: null);
        FileEntry upper = new("Report.txt", Folder: false, Size: 20, Modified: null);
        FileEntry folder = new("Report.txt", Folder: true, Size: null, Modified: null);

        // Exact match wins independently of enumeration order even under IgnoreCase.
        FileEntry? firstOrder = FileBrowser.MatchTypedFile([lower, upper], "Report.txt",
            StringComparison.OrdinalIgnoreCase, out bool firstAmbiguous);
        FileEntry? reverseOrder = FileBrowser.MatchTypedFile([upper, lower], "Report.txt",
            StringComparison.OrdinalIgnoreCase, out bool reverseAmbiguous);
        await Assert.That(firstOrder?.Name).IsEqualTo("Report.txt");
        await Assert.That(firstAmbiguous).IsFalse();
        await Assert.That(reverseOrder?.Name).IsEqualTo("Report.txt");
        await Assert.That(reverseAmbiguous).IsFalse();

        // Unambiguous case-folded fallback selects the single matching file (ignoring folders).
        FileEntry? folded = FileBrowser.MatchTypedFile([folder, lower], "REPORT.TXT",
            StringComparison.OrdinalIgnoreCase, out bool foldedAmbiguous);
        await Assert.That(folded?.Name).IsEqualTo("report.txt");
        await Assert.That(foldedAmbiguous).IsFalse();

        // Multiple case-folded matches with no exact match report ambiguity and select nothing.
        FileEntry? ambiguousMatch = FileBrowser.MatchTypedFile([lower, upper], "REPORT.TXT",
            StringComparison.OrdinalIgnoreCase, out bool isAmbiguous);
        await Assert.That(ambiguousMatch).IsNull();
        await Assert.That(isAmbiguous).IsTrue();

        // Ordinal comparison never case-folds.
        FileEntry? ordinalMiss = FileBrowser.MatchTypedFile([lower], "Report.txt",
            StringComparison.Ordinal, out bool ordinalAmbiguous);
        await Assert.That(ordinalMiss).IsNull();
        await Assert.That(ordinalAmbiguous).IsFalse();
    }
}
