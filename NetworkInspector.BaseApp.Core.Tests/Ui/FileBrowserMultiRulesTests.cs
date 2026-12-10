// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Ui;

/// <summary>Unit and command-rule tests for <c>Save</c> + <c>MultiSelect</c> refusal and <c>Folder</c> multi-select
/// validation in <see cref="BasePopups.FileBrowser"/> and <see cref="FileBrowserRules"/>.</summary>
/// <remarks>Host effect: Contained (temporary folders under <see cref="TestRunTemp"/>).</remarks>
[Category("Slow")]
public sealed class FileBrowserMultiRulesTests
{
    [Test, Property("Card", "TEST-POPUP-FOLDER-MULTI-RULES")]
    public async Task SaveMultiSelectIsRefusedAndFolderMultiSelectEnforcesParentDuplicateAndRootRules()
    {
        // 1. Opening base.fileBrowser with Save + MultiSelect = true fails directly and through ui.popup.open
        // with InvalidParameters naming multiSelect.
        CommandError? directRefusal = BasePopups.FileBrowser.CheckParametersInline(
            new FileBrowserParameters(FileBrowserMode.Save, MultiSelect: true));
        await Assert.That(directRefusal).IsNotNull();
        await Assert.That(directRefusal!.Value.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(directRefusal.Value.Parameter).IsEqualTo("multiSelect");

        using TempFolder settings = new();
        await using CoreComposition core = await TestComposition.BuildAsync(settings.Path,
            configure: builder => _ = builder.Popups.TryAdd(BasePopups.FileBrowser, out _));
        await TestComposition.AcceptAndLoadAsync(core);

        JsonCommandAnswer saveMultiOpen = await core.Commands.Run("ui.popup.open", JsonSerializer.Serialize(new
        {
            type = BasePopups.FileBrowser.Id,
            parameters = new { mode = "save", multiSelect = true },
        }));
        await Assert.That(saveMultiOpen.Ok).IsFalse();
        await Assert.That(saveMultiOpen.Error!.Value.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(saveMultiOpen.Error.Value.Parameter).IsEqualTo("multiSelect");

        // 2. Folder multi-select rules: create temp tree with two sibling subfolders, a nested folder, and a file.
        using TempFolder root = new();
        string alpha = Directory.CreateDirectory(Path.Combine(root.Path, "alpha")).FullName;
        string beta = Directory.CreateDirectory(Path.Combine(root.Path, "beta")).FullName;
        string nested = Directory.CreateDirectory(Path.Combine(alpha, "nested")).FullName;
        string note = Path.Combine(root.Path, "note.txt");
        await File.WriteAllTextAsync(note, "hello");

        AgentFileAccess files = new();
        FileBrowserParameters folderMulti = new(FileBrowserMode.Folder, MultiSelect: true);
        FileBrowserParameters folderSingle = new(FileBrowserMode.Folder, MultiSelect: false);
        FileBrowserParameters saveSingle = new(FileBrowserMode.Save, MultiSelect: false);

        // Accepts two existing subfolders in the same parent (including trailing path separators).
        string alphaSlash = alpha + Path.DirectorySeparatorChar;
        string betaSlash = beta + Path.DirectorySeparatorChar;
        CommandError? validMulti = FileBrowserRules.Check(folderMulti,
            new FileBrowserResult([alphaSlash, betaSlash]), CommandOrigin.Ui, files);
        await Assert.That(validMulti).IsNull();

        // Refuses duplicate paths (including trailing-separator and OS case variants).
        CommandError? dupSeparator = FileBrowserRules.Check(folderMulti,
            new FileBrowserResult([alpha, alphaSlash]), CommandOrigin.Ui, files);
        await Assert.That(dupSeparator).IsNotNull();
        await Assert.That(dupSeparator!.Value.Parameter).IsEqualTo("paths");

        string alphaUpper = Path.Combine(root.Path, "ALPHA");
        if (!OperatingSystem.IsLinux())
        {
            CommandError? dupCase = FileBrowserRules.Check(folderMulti,
                new FileBrowserResult([alpha, alphaUpper]), CommandOrigin.Ui, files);
            await Assert.That(dupCase).IsNotNull();
            await Assert.That(dupCase!.Value.Parameter).IsEqualTo("paths");
        }

        // Refuses two folders in different parents.
        CommandError? diffParents = FileBrowserRules.Check(folderMulti,
            new FileBrowserResult([alpha, nested]), CommandOrigin.Ui, files);
        await Assert.That(diffParents).IsNotNull();
        await Assert.That(diffParents!.Value.Parameter).IsEqualTo("paths");

        // Refuses two drive roots (C:\, D:\) on Windows.
        if (OperatingSystem.IsWindows())
        {
            CommandError? twoRoots = FileBrowserRules.Check(folderMulti,
                new FileBrowserResult([@"C:\", @"D:\"]), CommandOrigin.Ui, files);
            await Assert.That(twoRoots).IsNotNull();
            await Assert.That(twoRoots!.Value.Parameter).IsEqualTo("paths");
        }

        // Refuses file paths in Folder mode.
        CommandError? fileInFolderMode = FileBrowserRules.Check(folderMulti,
            new FileBrowserResult([note]), CommandOrigin.Ui, files);
        await Assert.That(fileInFolderMode).IsNotNull();
        await Assert.That(fileInFolderMode!.Value.Parameter).IsEqualTo("paths");

        // Refuses two folders when MultiSelect is false.
        CommandError? singleMulti = FileBrowserRules.Check(folderSingle,
            new FileBrowserResult([alpha, beta]), CommandOrigin.Ui, files);
        await Assert.That(singleMulti).IsNotNull();
        await Assert.That(singleMulti!.Value.Parameter).IsEqualTo("paths");

        // Refuses two paths in Save mode.
        CommandError? saveTwo = FileBrowserRules.Check(saveSingle,
            new FileBrowserResult([Path.Combine(root.Path, "a.json"), Path.Combine(root.Path, "b.json")]),
            CommandOrigin.Ui, files);
        await Assert.That(saveTwo).IsNotNull();
        await Assert.That(saveTwo!.Value.Parameter).IsEqualTo("paths");

        // Through ui.popup.answer: accepts two subfolders in Folder + MultiSelect mode.
        JsonCommandAnswer folderOpen = await core.Commands.Run("ui.popup.open", JsonSerializer.Serialize(new
        {
            type = BasePopups.FileBrowser.Id,
            parameters = new { mode = "folder", multiSelect = true },
        }));
        await Assert.That(folderOpen.Ok).IsTrue();
        using JsonDocument openDoc = JsonDocument.Parse(Expect.NotNull(folderOpen.ResultJson));
        long popupId = openDoc.RootElement.GetProperty("id").GetInt64();
        JsonCommandAnswer answered = await core.Commands.Run("ui.popup.answer", JsonSerializer.Serialize(new
        {
            id = popupId,
            button = BasePopups.ChooseButton,
            values = new { paths = new[] { alphaSlash, beta } },
        }));
        await Assert.That(answered.Ok).IsTrue();
    }
}
