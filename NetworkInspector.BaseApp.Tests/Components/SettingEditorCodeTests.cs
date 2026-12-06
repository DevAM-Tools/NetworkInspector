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

    [Test]
    public async Task PluginPathsBrowseWithTheDllFilterAndTheKeyInBothModes()
    {
        FileBrowserParameters file = SettingEditor.BrowseParameters("plugins.paths", FileBrowserMode.Open);
        FileBrowserParameters folder = SettingEditor.BrowseParameters("plugins.paths", FileBrowserMode.Folder);

        await Assert.That(file.Mode).IsEqualTo(FileBrowserMode.Open);
        await Assert.That(file.ForSetting).IsEqualTo("plugins.paths");
        await Assert.That(file.Filters).IsEquivalentTo(["*.dll"], CollectionOrdering.Matching);
        await Assert.That(folder.Mode).IsEqualTo(FileBrowserMode.Folder);
        await Assert.That(folder.Filters).IsEquivalentTo(["*.dll"], CollectionOrdering.Matching);
        await Assert.That(file.MultiSelect).IsFalse();
        await Assert.That(file.StartFolder).IsNull();
    }

    [Test]
    public async Task OtherPathListsBrowseEveryFileWithTheirKey()
    {
        FileBrowserParameters read = SettingEditor.BrowseParameters("access.agentReadFolders", FileBrowserMode.Folder);
        FileBrowserParameters write = SettingEditor.BrowseParameters("access.agentWriteFolders", FileBrowserMode.Open);

        await Assert.That(read.Filters).IsNull();
        await Assert.That(read.ForSetting).IsEqualTo("access.agentReadFolders");
        await Assert.That(write.Filters).IsNull();
        await Assert.That(write.ForSetting).IsEqualTo("access.agentWriteFolders");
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
    public async Task BrowseParametersRefuseAMissingKey()
    {
        await Assert.That(() => SettingEditor.BrowseParameters(string.Empty, FileBrowserMode.Open))
            .Throws<ArgumentException>();
        await Assert.That(() => SettingEditor.BrowseParameters(null!, FileBrowserMode.Open))
            .Throws<ArgumentException>();
    }
}
