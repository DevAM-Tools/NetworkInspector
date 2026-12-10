// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The path editor's members of <see cref="SettingEditor"/>: the move tool states at one and two entries with
/// their reasons,
/// the refused arguments, the file browser parameters of a path list (the key in the head, the <c>*.dll</c> filter of
/// <c>plugins.paths</c> only), and the scale note of the UI scale row (which row, when it is filled, its
/// template).</summary>
/// <remarks>Host effect: Contained (pure members, no I/O).</remarks>
public sealed class SettingEditorCodeTests
{
    /// <summary>The English texts.</summary>
    private static readonly BaseTexts _En = new();

    /// <summary>The German texts.</summary>
    private static readonly BaseTexts _De = new BaseTextsGerman();

    [Test]
    public async Task OneEntryHasBothMovesDisabledWithTheirReasons()
    {
        ToolState up = SettingEditor.MoveState(0, 1, -1, _En);
        ToolState down = SettingEditor.MoveState(0, 1, 1, _En);

        await Assert.That(up).IsEqualTo(new ToolState(false, "Already the first entry"));
        await Assert.That(down).IsEqualTo(new ToolState(false, "Already the last entry"));
    }

    [Test]
    public async Task TwoEntriesDisableOnlyTheOuterMoves()
    {
        ToolState firstUp = SettingEditor.MoveState(0, 2, -1, _En);
        ToolState firstDown = SettingEditor.MoveState(0, 2, 1, _En);
        ToolState secondUp = SettingEditor.MoveState(1, 2, -1, _En);
        ToolState secondDown = SettingEditor.MoveState(1, 2, 1, _En);

        await Assert.That(firstUp).IsEqualTo(new ToolState(false, "Already the first entry"));
        await Assert.That(firstDown.Enabled).IsTrue();
        await Assert.That(firstDown.Reason).IsNull();
        await Assert.That(secondUp.Enabled).IsTrue();
        await Assert.That(secondUp.Reason).IsNull();
        await Assert.That(secondDown).IsEqualTo(new ToolState(false, "Already the last entry"));
    }

    [Test]
    public async Task MiddleEntryMovesBothWaysAndReasonsFollowTheLanguage()
    {
        ToolState middleUp = SettingEditor.MoveState(1, 3, -1, _En);
        ToolState middleDown = SettingEditor.MoveState(1, 3, 1, _En);
        ToolState germanUp = SettingEditor.MoveState(0, 3, -1, _De);
        ToolState germanDown = SettingEditor.MoveState(2, 3, 1, _De);

        await Assert.That(middleUp.Enabled).IsTrue();
        await Assert.That(middleDown.Enabled).IsTrue();
        await Assert.That(germanUp.Reason).IsEqualTo("Bereits der erste Eintrag");
        await Assert.That(germanDown.Reason).IsEqualTo("Bereits der letzte Eintrag");
    }

    [Test]
    public async Task MoveStateRefusesAnEntryOutsideTheListAStepOtherThanOneAndNoTexts()
    {
        await Assert.That(() => SettingEditor.MoveState(0, 0, 1, _En)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => SettingEditor.MoveState(-1, 2, 1, _En)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => SettingEditor.MoveState(2, 2, -1, _En)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => SettingEditor.MoveState(0, 2, 0, _En)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => SettingEditor.MoveState(0, 2, 2, _En)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => SettingEditor.MoveState(0, 2, 1, null!)).Throws<ArgumentNullException>();
    }

    private static SettingRow _PathRow(string key, SettingPathKind? kind, IReadOnlyList<string>? filters = null,
        bool isArray = false) =>
        new(key, key, "A path.", "sample", "Sample", "Sample", SettingScopeId.Application,
            isArray ? "PathArray" : "Path", isArray ? "[]" : string.Empty, isArray ? "[]" : string.Empty,
            null, SettingRowState.Default, null, null, null)
        {
            PathKind = kind,
            PathFilters = filters,
            AllowsRelativePath = false,
        };

    [Test]
    public async Task ThePickersFollowThePathKind()
    {
        await Assert.That(SettingEditor.PickersOf(SettingPathKind.ExistingFile))
            .IsEquivalentTo([FileBrowserMode.Open], CollectionOrdering.Matching);
        await Assert.That(SettingEditor.PickersOf(SettingPathKind.NewFile))
            .IsEquivalentTo([FileBrowserMode.Save], CollectionOrdering.Matching);
        await Assert.That(SettingEditor.PickersOf(SettingPathKind.Folder))
            .IsEquivalentTo([FileBrowserMode.Folder], CollectionOrdering.Matching);
        await Assert.That(SettingEditor.PickersOf(SettingPathKind.FileOrFolder))
            .IsEquivalentTo([FileBrowserMode.Folder, FileBrowserMode.Open], CollectionOrdering.Matching);
        await Assert.That(SettingEditor.PickersOf(null)).IsEmpty();
        await Assert.That(SettingEditor.PickersOf((SettingPathKind)99)).IsEmpty();
    }

    [Test]
    public async Task StartFolderOfReturnsContainingFolderForLocalFullPathOnly()
    {
        string sample = OperatingSystem.IsWindows()
            ? @"C:\work\sub\config.json"
            : "/work/sub/config.json";
        string expected = OperatingSystem.IsWindows()
            ? @"C:\work\sub"
            : "/work/sub";
        string root = OperatingSystem.IsWindows()
            ? @"C:\"
            : "/";

        await Assert.That(SettingEditor.StartFolderOf(sample)).IsEqualTo(expected);
        await Assert.That(SettingEditor.StartFolderOf(null)).IsNull();
        await Assert.That(SettingEditor.StartFolderOf(string.Empty)).IsNull();
        await Assert.That(SettingEditor.StartFolderOf("   ")).IsNull();
        await Assert.That(SettingEditor.StartFolderOf("relative/file.json")).IsNull();
        await Assert.That(SettingEditor.StartFolderOf(root)).IsNull();
        if (OperatingSystem.IsWindows())
        {
            await Assert.That(SettingEditor.StartFolderOf(@"\\server\share\sub\file.json"))
                .IsEqualTo(@"\\server\share\sub");
            await Assert.That(SettingEditor.StartFolderOf(@"\\?\C:\work\file.json"))
                .IsEqualTo(@"\\?\C:\work");
        }
    }

    [Test]
    public async Task PickerValueSelectsSingleTextOrLastListEntry()
    {
        await Assert.That(SettingEditor.PickerValue("C:/a/b.json", [], isList: false)).IsEqualTo("C:/a/b.json");
        await Assert.That(SettingEditor.PickerValue("   ", [], isList: false)).IsNull();
        await Assert.That(SettingEditor.PickerValue(string.Empty, [], isList: true)).IsNull();
        await Assert.That(SettingEditor.PickerValue(string.Empty, ["C:/first"], isList: true)).IsEqualTo("C:/first");
        await Assert.That(SettingEditor.PickerValue(string.Empty, ["C:/first", "C:/second"], isList: true))
            .IsEqualTo("C:/second");
        await Assert.That(() => SettingEditor.PickerValue(null!, [], isList: false)).Throws<ArgumentNullException>();
        await Assert.That(() => SettingEditor.PickerValue(string.Empty, null!, isList: true))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task PickerTipCoversEveryModeInEnglishAndGerman()
    {
        await Assert.That(SettingEditor.PickerTip(FileBrowserMode.Open, isList: false, _En)).IsEqualTo("Choose a file");
        await Assert.That(SettingEditor.PickerTip(FileBrowserMode.Open, isList: true, _En)).IsEqualTo("Add a file");
        await Assert.That(SettingEditor.PickerTip(FileBrowserMode.Folder, isList: false, _En)).IsEqualTo("Choose a folder");
        await Assert.That(SettingEditor.PickerTip(FileBrowserMode.Folder, isList: true, _En)).IsEqualTo("Add a folder");
        await Assert.That(SettingEditor.PickerTip(FileBrowserMode.Save, isList: false, _En)).IsEqualTo("Choose where to save");
        await Assert.That(SettingEditor.PickerTip(FileBrowserMode.Open, isList: false, _De)).IsEqualTo("Datei auswählen");
        await Assert.That(SettingEditor.PickerTip(FileBrowserMode.Folder, isList: false, _De)).IsEqualTo("Ordner auswählen");
        await Assert.That(SettingEditor.PickerTip(FileBrowserMode.Save, isList: false, _De)).IsEqualTo("Speicherort auswählen");
        await Assert.That(() => SettingEditor.PickerTip(FileBrowserMode.Open, isList: false, null!))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task BrowseParametersFollowRowFiltersStartFolderAndSaveSuggestion()
    {
        SettingRow plugins = _PathRow("plugins.paths", SettingPathKind.FileOrFolder, ["*.dll"], isArray: true);
        FileBrowserParameters open = SettingEditor.BrowseParameters(plugins, FileBrowserMode.Open, null);
        FileBrowserParameters folder = SettingEditor.BrowseParameters(plugins, FileBrowserMode.Folder, null);

        await Assert.That(open.ForSetting).IsEqualTo("plugins.paths");
        await Assert.That(open.Filters).IsEquivalentTo(["*.dll"], CollectionOrdering.Matching);
        await Assert.That(folder.Filters).IsEquivalentTo(["*.dll"], CollectionOrdering.Matching);
        await Assert.That(open.SuggestedName).IsNull();

        SettingRow saveRow = _PathRow("test.export.file", SettingPathKind.NewFile, ["*.csv"]);
        string fileValue = OperatingSystem.IsWindows()
            ? @"C:\work\report.csv"
            : "/work/report.csv";
        string folderValue = OperatingSystem.IsWindows()
            ? @"C:\work\"
            : "/work/";
        FileBrowserParameters save = SettingEditor.BrowseParameters(saveRow, FileBrowserMode.Save, fileValue);
        FileBrowserParameters saveEmpty = SettingEditor.BrowseParameters(saveRow, FileBrowserMode.Save, null);
        FileBrowserParameters saveFolderOnly =
            SettingEditor.BrowseParameters(saveRow, FileBrowserMode.Save, folderValue);

        await Assert.That(save.Filters).IsEquivalentTo(["*.csv"], CollectionOrdering.Matching);
        await Assert.That(save.StartFolder).IsEqualTo(OperatingSystem.IsWindows() ? @"C:\work" : "/work");
        await Assert.That(save.SuggestedName).IsEqualTo("report.csv");
        await Assert.That(saveEmpty.SuggestedName).IsNull();
        await Assert.That(saveFolderOnly.SuggestedName).IsNull();

        SettingRow noFilters = _PathRow("access.agentReadFolders", SettingPathKind.Folder, [], isArray: true);
        FileBrowserParameters read = SettingEditor.BrowseParameters(noFilters, FileBrowserMode.Folder, null);
        await Assert.That(read.Filters).IsNull();
        await Assert.That(() => SettingEditor.BrowseParameters(null!, FileBrowserMode.Open, null))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task OnlyTheUiScaleRowCarriesTheScaleNote()
    {
        bool scale = SettingEditor.IsScaleRow("ui.scale");
        bool theme = SettingEditor.IsScaleRow("ui.theme");
        bool upper = SettingEditor.IsScaleRow("UI.SCALE");
        bool empty = SettingEditor.IsScaleRow(string.Empty);
        bool none = SettingEditor.IsScaleRow(null);

        await Assert.That(scale).IsTrue();
        await Assert.That(theme).IsFalse();
        await Assert.That(upper).IsFalse();
        await Assert.That(empty).IsFalse();
        await Assert.That(none).IsFalse();
    }

    [Test]
    public async Task TheScaleNoteIsFilledAtTheFirstRenderAndAgainOnlyForANewTemplate()
    {
        string english = _En.ScaleShownNote;
        string german = _De.ScaleShownNote;

        bool first = SettingEditor.ShouldFillScaleNote(true, "ui.scale", english, null);
        bool same = SettingEditor.ShouldFillScaleNote(true, "ui.scale", english, english);
        bool language = SettingEditor.ShouldFillScaleNote(true, "ui.scale", german, english);
        bool otherKey = SettingEditor.ShouldFillScaleNote(true, "ui.theme", english, null);
        bool noChoice = SettingEditor.ShouldFillScaleNote(false, "ui.scale", english, null);

        await Assert.That(first).IsTrue();
        await Assert.That(same).IsFalse();
        await Assert.That(language).IsTrue();
        await Assert.That(otherKey).IsFalse();
        await Assert.That(noChoice).IsFalse();
    }

    [Test]
    public async Task TheScaleNoteTemplateNamesShownAndChosenScaleInBothLanguages()
    {
        await Assert.That(_En.ScaleShownNote).IsEqualTo("This window shows {0} because it is too narrow for {1}.");
        await Assert.That(_De.ScaleShownNote).IsEqualTo("Dieses Fenster zeigt {0}, weil es für {1} zu schmal ist.");
    }

    [Test]
    public async Task BrowseParametersEnablesMultiSelectForPathArrayOpenAndFolderOnly()
    {
        SettingRow pathArray = _PathRow("plugins.paths", SettingPathKind.FileOrFolder, ["*.dll"], isArray: true);
        SettingRow singlePath = _PathRow("sample.importFile", SettingPathKind.ExistingFile, ["*.json"], isArray: false);

        FileBrowserParameters arrayOpen = SettingEditor.BrowseParameters(pathArray, FileBrowserMode.Open, null);
        FileBrowserParameters arrayFolder = SettingEditor.BrowseParameters(pathArray, FileBrowserMode.Folder, null);
        FileBrowserParameters arraySave = SettingEditor.BrowseParameters(pathArray, FileBrowserMode.Save, null);
        FileBrowserParameters singleOpen = SettingEditor.BrowseParameters(singlePath, FileBrowserMode.Open, null);
        FileBrowserParameters singleFolder = SettingEditor.BrowseParameters(singlePath, FileBrowserMode.Folder, null);

        await Assert.That(arrayOpen.MultiSelect).IsTrue();
        await Assert.That(arrayFolder.MultiSelect).IsTrue();
        await Assert.That(arraySave.MultiSelect).IsFalse();
        await Assert.That(singleOpen.MultiSelect).IsFalse();
        await Assert.That(singleFolder.MultiSelect).IsFalse();
    }

    [Test]
    public async Task MergePickedPathsSkipsDuplicatesRefusesAllDuplicateAndValidatesAtomically()
    {
        string a = OperatingSystem.IsWindows() ? @"C:\work\alpha" : "/work/alpha";
        string aSlash = a + Path.DirectorySeparatorChar;
        string b = OperatingSystem.IsWindows() ? @"C:\work\beta" : "/work/beta";
        string share = @"\\server\share\x";

        // Mixed new + duplicate (trailing separator variant): adds new and counts skipped.
        (IReadOnlyList<string>? merged, int skipped, string? refusal) = SettingEditor.MergePickedPaths(
            [a], [aSlash, b], static _ => null, _En);
        await Assert.That(refusal).IsNull();
        await Assert.That(skipped).IsEqualTo(1);
        await Assert.That(merged).IsEquivalentTo([a, b], CollectionOrdering.Matching);
        await Assert.That(_En.SkippedDuplicatePaths(1))
            .IsEqualTo("1 duplicate path was already in the list and skipped.");
        await Assert.That(_De.SkippedDuplicatePaths(2))
            .IsEqualTo("2 doppelte Pfade waren bereits in der Liste und wurden übersprungen.");

        // Windows forward-slash vs backslash variant counts as duplicate.
        if (OperatingSystem.IsWindows())
        {
            (IReadOnlyList<string>? slashMerged, int slashSkipped, string? slashRefusal) =
                SettingEditor.MergePickedPaths(["C:/work/alpha"], [@"C:\work\alpha", b], static _ => null, _En);
            await Assert.That(slashRefusal).IsNull();
            await Assert.That(slashSkipped).IsEqualTo(1);
            await Assert.That(slashMerged).IsEquivalentTo(["C:/work/alpha", b], CollectionOrdering.Matching);
        }

        // All duplicates: refuses without modifying.
        (IReadOnlyList<string>? allDupMerged, int allDupSkipped, string? allDupRefusal) =
            SettingEditor.MergePickedPaths([a], [aSlash], static _ => null, _En);
        await Assert.That(allDupMerged).IsNull();
        await Assert.That(allDupSkipped).IsEqualTo(1);
        await Assert.That(allDupRefusal).IsNotNull();

        // Any network violation in the batch refuses atomically without adding the valid path.
        (IReadOnlyList<string>? netMerged, int netSkipped, string? netRefusal) = SettingEditor.MergePickedPaths(
            [a], [b, share],
            path => string.Equals(path, share, StringComparison.Ordinal) ? "Network path refused." : null,
            _En);
        await Assert.That(netMerged).IsNull();
        await Assert.That(netSkipped).IsEqualTo(0);
        await Assert.That(netRefusal).IsEqualTo("Network path refused.");
    }
}
