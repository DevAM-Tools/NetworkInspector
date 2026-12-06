// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Ui;

/// <summary>The checks of a file browser answer.</summary>
[Category("Slow")] // Slow by design: one test composes the core for the agent part.
public sealed class FileBrowserRulesTests
{
    [Test]
    public async Task EachShapeAndExistenceRefusal()
    {
        using TempFolder folder = new();
        string a = Path.Combine(folder.Path, "a.json");
        string b = Path.Combine(folder.Path, "b.json");
        await File.WriteAllTextAsync(a, "{}");
        await File.WriteAllTextAsync(b, "{}");
        string sub = Directory.CreateDirectory(Path.Combine(folder.Path, "sub")).FullName;
        string other = Path.Combine(sub, "c.json");
        await File.WriteAllTextAsync(other, "{}");
        AgentFileAccess files = new();
        FileBrowserParameters open = new(FileBrowserMode.Open, MultiSelect: true);

        (FileBrowserParameters? Parameters, string[] Paths, string? Problem)[] cases =
        [
            (open, [], "Choose at least one path."),
            (open, ["relative.json"], "relative.json is no fully qualified path."),
            (new FileBrowserParameters(FileBrowserMode.Open), [a, b], "This file browser takes one path."),
            (open, [a, other], "The chosen files must lie in one folder."),
            (open, [Path.Combine(folder.Path, "x.json")], Invariant($"{Path.Combine(folder.Path, "x.json")} does not exist.")),
            (new FileBrowserParameters(FileBrowserMode.Save), [Path.Combine(folder.Path, "missing", "y.json")],
                Invariant($"The folder of {Path.Combine(folder.Path, "missing", "y.json")} does not exist.")),
            (new FileBrowserParameters(FileBrowserMode.Folder), [Path.Combine(folder.Path, "nope")], Invariant(
                $"{Path.Combine(folder.Path, "nope")} does not exist.")),
            (open, [a, b], null),
            (new FileBrowserParameters(FileBrowserMode.Save), [Path.Combine(folder.Path, "new.json")], null),
            (new FileBrowserParameters(FileBrowserMode.Folder), [sub], null),
        ];
        foreach ((FileBrowserParameters? parameters, string[] paths, string? problem) in cases)
        {
            CommandError? error = FileBrowserRules.Check(parameters, new FileBrowserResult(paths), CommandOrigin.Rest,
                files);
            // Long paths are clipped in the sentence: the start of each sentence is compared.
            await Assert.That(error is null).IsEqualTo(problem is null).Because(string.Join(";", paths));
            if (problem is not null)
            {
                await Assert.That(error!.Value.Message).StartsWith(problem[..Math.Min(problem.Length, 60)]);
            }
            if (error is { } refused)
            {
                await Assert.That(refused.Parameter).IsEqualTo("paths");
            }
        }
    }
}

/// <summary>The agent file rule: off, origins, equal folder, empty list, prefix, traversal.</summary>
[Category("Slow")] // Slow by design: every test composes the core.
public sealed class AgentFileAccessTests
{
    /// <summary>Composes the core with the restriction set by run overrides.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="restrict">The switch.</param>
    /// <param name="read">The read folders.</param>
    /// <returns>The composition.</returns>
    private static ValueTask<CoreComposition> _ComposeAsync(string folder, bool restrict, params string[] read) =>
        TestComposition.BuildAsync(folder, overrides: [new RunOverride("access.restrictAgentFiles", restrict ? "true" : "false"),
            new RunOverride("access.agentReadFolders", JsonSerializer.Serialize(read))]);

    [Test]
    public async Task OffAllowsEveryOriginAndUiAndPluginAreNeverRestricted()
    {
        using TempFolder folder = new();
        await using (CoreComposition open = await _ComposeAsync(folder.Path, false))
        {
            await Assert.That(open.Files.TryCheckRead(Path.Combine(folder.Path, "x"), CommandOrigin.Rest, "path", out _))
                .IsTrue();
        }

        using TempFolder second = new();
        await using CoreComposition core = await _ComposeAsync(second.Path, true);
        string anywhere = Path.Combine(second.Path, "x");
        await Assert.That(core.Files.TryCheckRead(anywhere, CommandOrigin.Ui, "path", out _)).IsTrue();
        await Assert.That(core.Files.TryCheckRead(anywhere, CommandOrigin.Plugin, "path", out _)).IsTrue();
        foreach (CommandOrigin origin in (CommandOrigin[])[CommandOrigin.Rest, CommandOrigin.Mcp, CommandOrigin.Cli,
            CommandOrigin.Replay])
        {
            bool allowed = core.Files.TryCheckRead(anywhere, origin, "path", out CommandError? error);
            await Assert.That(allowed).IsFalse().Because(origin.ToString());
            await Assert.That(error!.Value.Code).IsEqualTo(CommandErrorCode.NotAllowed);
            await Assert.That(error.Value.Message).IsEqualTo(Invariant($"{anywhere} is outside the folders of access.agentReadFolders."));
        }
    }

    [Test]
    public async Task EqualFolderPrefixTraversalAndWriteRules()
    {
        using TempFolder folder = new();
        string allowed = Directory.CreateDirectory(Path.Combine(folder.Path, "allowed")).FullName;
        _ = Directory.CreateDirectory(Path.Combine(folder.Path, "allowedX"));
        _ = Directory.CreateDirectory(Path.Combine(folder.Path, "secret"));
        using TempFolder settings = new();
        await using CoreComposition core = await _ComposeAsync(settings.Path, true, allowed);

        await Assert.That(core.Files.TryCheckRead(allowed, CommandOrigin.Rest, "path", out _)).IsTrue();
        await Assert.That(core.Files.TryCheckRead(Path.Combine(allowed, "sub", "f.json"), CommandOrigin.Rest, "path", out _))
            .IsTrue();
        await Assert.That(core.Files.TryCheckRead(Path.Combine(folder.Path, "allowedX"), CommandOrigin.Rest, "path", out _))
            .IsFalse();
        await Assert.That(core.Files.TryCheckRead(Path.Combine(allowed, "..", "secret"), CommandOrigin.Rest, "path", out _))
            .IsFalse();
        await Assert.That(core.Files.TryCheckWrite(Path.Combine(allowed, "new.json"), CommandOrigin.Rest, "path",
            out CommandError? write)).IsFalse();
        await Assert.That(write!.Value.Message).Contains("access.agentWriteFolders");
        bool caseRule = core.Files.TryCheckRead(allowed.ToUpperInvariant(), CommandOrigin.Rest, "path", out _);
        await Assert.That(caseRule).IsEqualTo(!OperatingSystem.IsLinux());
    }

    [Test]
    public async Task EmptyListRefusesEveryAgentPath()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeAsync(folder.Path, true);
        await Assert.That(core.Files.TryCheckRead(folder.Path, CommandOrigin.Mcp, "path", out _)).IsFalse();
    }
}

/// <summary>The handler of <c>files.list</c>.</summary>
[Category("Slow")] // Slow by design: the tests compose the core.
public sealed class FileListingTests
{
    [Test]
    public async Task OutsideTheListsExistingAndMissingFoldersAnswerTheSame()
    {
        using TempFolder settings = new();
        using TempFolder allowed = new();
        using TempFolder outside = new();
        await using CoreComposition core = await TestComposition.BuildAsync(settings.Path, overrides:
            [new RunOverride("access.restrictAgentFiles", "true"), new RunOverride("access.agentReadFolders", JsonSerializer.Serialize(new[] { allowed.Path }))]);
        await TestComposition.AcceptAndLoadAsync(core);

        CommandError existing = Expect.Error(await core.Commands.Run("files.list", _Json(outside.Path)));
        CommandError missing = Expect.Error(await core.Commands.Run("files.list", _Json(Path.Combine(outside.Path, "nope"))));
        CommandError missingInside = Expect.Error(await core.Commands.Run("files.list", _Json(Path.Combine(allowed.Path, "nope"))));

        await Assert.That(existing.Code).IsEqualTo(CommandErrorCode.NotAllowed);
        await Assert.That(missing.Code).IsEqualTo(CommandErrorCode.NotAllowed);
        await Assert.That(missing.Message).EndsWith("is outside the folders of access.agentReadFolders.");
        await Assert.That(missingInside.Code).IsEqualTo(CommandErrorCode.NotFound);
        await Assert.That(missingInside.Message).EndsWith("does not exist.");
    }

    [Test]
    public async Task PathFilterSortSizesAndCursors()
    {
        using TempFolder settings = new();
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(settings.Path);
        await TestComposition.AcceptAndLoadAsync(core);
        string empty = Directory.CreateDirectory(Path.Combine(folder.Path, "empty")).FullName;
        _ = Directory.CreateDirectory(Path.Combine(folder.Path, "Zeta"));
        await File.WriteAllTextAsync(Path.Combine(folder.Path, "b.json"), "{}");
        await File.WriteAllTextAsync(Path.Combine(folder.Path, "A.json"), "{ }");
        await File.WriteAllTextAsync(Path.Combine(folder.Path, "c.txt"), "x");

        CommandError relative = Expect.Error(await core.Commands.Run("files.list", "{\"path\":\"relative\"}"));
        CommandError missing = Expect.Error(await core.Commands.Run("files.list", _Json(Path.Combine(folder.Path, "nope"))));
        FilesListResult none = _Read(await core.Commands.Run("files.list", _Json(empty)));
        FilesListResult filtered = _Read(await core.Commands.Run("files.list", _Json(folder.Path, "*.json")));
        FilesListResult first = _Read(await core.Commands.Run("files.list", _Json(folder.Path, null, pageSize: 2)));
        FilesListResult next = _Read(await core.Commands.Run("files.list", _Json(folder.Path, null, first.Cursor, 2)));
        CommandError foreign = Expect.Error(await core.Commands.Run("files.list", _Json(empty, null, first.Cursor)));
        CommandError tampered = Expect.Error(await core.Commands.Run("files.list", _Json(folder.Path, null, first.Cursor![..^2]
            + "AA")));
        CommandError tooLarge = Expect.Error(await core.Commands.Run("files.list", _Json(folder.Path, null,
            pageSize: 100_000_000)));

        await Assert.That(relative.Parameter).IsEqualTo("path");
        await Assert.That(missing.Parameter).IsEqualTo("path");
        await Assert.That(none.Entries).IsEmpty();
        await Assert.That(none.Total).IsEqualTo(0);
        await Assert.That(filtered.Entries.Select(static entry => entry.Name)).IsEquivalentTo(["empty", "Zeta", "A.json", "b.json"],
            CollectionOrdering.Matching);
        await Assert.That(filtered.Entries.Single(static entry => entry.Name == "A.json").Size).IsEqualTo(3);
        await Assert.That(filtered.Entries.Single(static entry => entry.Name == "Zeta").Size).IsNull();
        await Assert.That(first.Entries.Count).IsEqualTo(2);
        await Assert.That(first.Total).IsEqualTo(5);
        await Assert.That(next.Entries.Select(static entry => entry.Name)).IsEquivalentTo(["A.json", "b.json"], CollectionOrdering
            .Matching);
        await Assert.That(foreign.Parameter).IsEqualTo("cursor");
        await Assert.That(tampered.Parameter).IsEqualTo("cursor");
        await Assert.That(tooLarge.Parameter).IsEqualTo("pageSize");
    }

    [Test]
    public async Task FilteredOutCountsOnlyTheFilesTheFilterLeftOutOnEveryPage()
    {
        using TempFolder settings = new();
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(settings.Path);
        await TestComposition.AcceptAndLoadAsync(core);
        foreach (string name in new[] { "a.dll", "b.txt", "c.json", "d.pdb" })
        {
            await File.WriteAllTextAsync(Path.Combine(folder.Path, name), "x");
        }

        // A sub-folder always shows; a hidden file is skipped by the listing before the filter, so neither counts as
        // left out.
        _ = Directory.CreateDirectory(Path.Combine(folder.Path, "sub"));
        string hidden = Path.Combine(folder.Path, ".hidden.txt");
        await File.WriteAllTextAsync(hidden, "x");
        File.SetAttributes(hidden, File.GetAttributes(hidden) | FileAttributes.Hidden);

        FilesListResult all = _Read(await core.Commands.Run("files.list", _Json(folder.Path)));
        FilesListResult everyFile = _Read(await core.Commands.Run("files.list", _Json(folder.Path, "*")));
        FilesListResult dll = _Read(await core.Commands.Run("files.list", _Json(folder.Path, "*.dll")));
        FilesListResult two = _Read(await core.Commands.Run("files.list", _Json(folder.Path, "*.dll;*.txt")));
        FilesListResult first = _Read(await core.Commands.Run("files.list", _Json(folder.Path, "*.dll", pageSize: 1)));
        FilesListResult second = _Read(await core.Commands.Run("files.list", _Json(folder.Path, "*.dll", first.Cursor, 1)));

        await Assert.That(all.FilteredOut).IsEqualTo(0);
        await Assert.That(all.Entries.Select(static entry => entry.Name)).IsEquivalentTo(["sub", "a.dll", "b.txt", "c.json", "d.pdb"],
            CollectionOrdering.Matching);
        await Assert.That(everyFile.FilteredOut).IsEqualTo(0);
        await Assert.That(dll.FilteredOut).IsEqualTo(3);
        await Assert.That(dll.Entries.Select(static entry => entry.Name)).IsEquivalentTo(["sub", "a.dll"], CollectionOrdering
            .Matching);
        await Assert.That(two.FilteredOut).IsEqualTo(2);
        await Assert.That(first.FilteredOut).IsEqualTo(3);
        await Assert.That(second.FilteredOut).IsEqualTo(3);
        await Assert.That(second.Cursor).IsNull();
    }

    /// <summary>The parameters JSON.</summary>
    /// <param name="path">The path.</param>
    /// <param name="filter">The filter.</param>
    /// <param name="cursor">The cursor.</param>
    /// <param name="pageSize">The page size.</param>
    /// <returns>The JSON.</returns>
    internal static string _Json(string path, string? filter = null, string? cursor = null, int? pageSize = null) =>
        JsonSerializer.Serialize(new FilesListParameters(path, filter, cursor, pageSize), BaseJson.Options);

    /// <summary>The result of an ok answer.</summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The result.</returns>
    internal static FilesListResult _Read(JsonCommandAnswer answer) =>
        Expect.NotNull(JsonSerializer.Deserialize<FilesListResult>(Expect.NotNull(answer.ResultJson), BaseJson
            .Options));
}
