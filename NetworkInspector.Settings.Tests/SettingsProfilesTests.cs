// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Settings.Tests;

/// <summary>Profile folders under a settings base: list, create, copy, rename, delete, and their refusals.</summary>
internal sealed class SettingsProfilesTests
{
    #region Helpers

    private static string[] _Snapshot(string folder) =>
        [.. Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(folder, path).Replace('\\', '/') + (Directory.Exists(path)
                ? "/"
                : File.ReadAllText(path)))
            .Order(StringComparer.Ordinal)];

    private static string _Create(string settingsBase, string name, string? copyFrom = null)
    {
        if (!SettingsProfiles.TryCreate(settingsBase, TestLayout.Default, name, copyFrom, out string? error))
        {
            throw new InvalidOperationException(error);
        }

        return name;
    }

    #endregion

    #region List and create

    [Test]
    public async Task AnEmptyOrMissingBaseHasNoProfiles()
    {
        using SettingsTempFolder folder = new();

        await Assert.That(SettingsProfiles.List(folder.Path, TestLayout.Default)).IsEmpty();
        await Assert.That(SettingsProfiles.List(folder.Combine("missing"), TestLayout.Default)).IsEmpty();
        await Assert.That(SettingsProfiles.Exists(folder.Path, TestLayout.Default, "CAN")).IsFalse();
    }

    [Test]
    public async Task CreateMakesAFolderAndListShowsIt()
    {
        using SettingsTempFolder folder = new();

        bool created = SettingsProfiles.TryCreate(folder.Path, TestLayout.Default, "CAN", null, out string? error);

        await Assert.That(created).IsTrue();
        await Assert.That(error).IsNull();
        await Assert.That(Directory.Exists(Path.Combine(folder.Path, SettingsStorageLayout.ProfilesFolderName, "CAN")))
            .IsTrue();
        await Assert.That(SettingsProfiles.List(folder.Path, TestLayout.Default)).IsEquivalentTo(["CAN"],
            CollectionOrdering.Matching);
        await Assert.That(SettingsProfiles.Exists(folder.Path, TestLayout.Default, "can")).IsTrue();
    }

    [Test, Property("Card", "TEST-SETTING-LAYOUT-ISOLATION")]
    public async Task TopLevelAndHiddenOrInvalidFoldersAreNeverListed()
    {
        using SettingsTempFolder folder = new();
        foreach (string name in new[] { "application", "logs", "plugins-data", "app", "webview" })
        {
            Directory.CreateDirectory(folder.Combine(name));
        }

        string profilesDir = folder.Combine(SettingsStorageLayout.ProfilesFolderName);
        Directory.CreateDirectory(Path.Combine(profilesDir, ".hidden"));
        Directory.CreateDirectory(Path.Combine(profilesDir, "bad@name"));

        _Create(folder.Path, "CAN");

        await Assert.That(SettingsProfiles.List(folder.Path, TestLayout.Default)).IsEquivalentTo(["CAN"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task ProfilesAreListedSortedIgnoringCase()
    {
        using SettingsTempFolder folder = new();
        _Create(folder.Path, "lab");
        _Create(folder.Path, "Bench");
        _Create(folder.Path, "CAN");

        await Assert.That(SettingsProfiles.List(folder.Path, TestLayout.Default)).IsEquivalentTo(["Bench", "CAN", "lab"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task ACreateOfAnExistingNameIgnoringCaseIsRefused()
    {
        using SettingsTempFolder folder = new();
        _Create(folder.Path, "CAN");
        string[] before = _Snapshot(folder.Path);

        bool created = SettingsProfiles.TryCreate(folder.Path, TestLayout.Default, "can", null, out string? error);

        await Assert.That(created).IsFalse();
        await Assert.That(error).IsEqualTo("Profile 'can' already exists.");
        await Assert.That(_Snapshot(folder.Path)).IsEquivalentTo(before, CollectionOrdering.Matching);
    }

    [Test]
    public async Task InvalidNamesGiveTheRuleMessages()
    {
        using SettingsTempFolder folder = new();

        SettingsProfiles.TryCreate(folder.Path, TestLayout.Default, "a/b", null, out string? slash);
        SettingsProfiles.TryCreate(folder.Path, TestLayout.Default, "NUL", null, out string? device);

        await Assert.That(slash).IsEqualTo("Profile name 'a/b': letters, digits, space, dot, dash, and underscore only.");
        await Assert.That(device).IsEqualTo("Profile name 'NUL': NUL is reserved by the operating system.");
        await Assert.That(Directory.EnumerateFileSystemEntries(folder.Path).Any()).IsFalse();
    }

    #endregion

    #region Copy

    [Test]
    public async Task ACopyHasEveryFileOfTheSourceByteEqual()
    {
        using SettingsTempFolder folder = new();
        _Create(folder.Path, "CAN");
        string canDir = Path.Combine(folder.Path, SettingsStorageLayout.ProfilesFolderName, "CAN");
        string labDir = Path.Combine(folder.Path, SettingsStorageLayout.ProfilesFolderName, "Lab");
        File.WriteAllText(Path.Combine(canDir, "tcp.json"), """{"tcp.x": 1}""");
        Directory.CreateDirectory(Path.Combine(canDir, "deep", "er"));
        File.WriteAllBytes(Path.Combine(canDir, "deep", "er", "blob.bin"), [1, 2, 3, 0, 255]);
        File.WriteAllText(Path.Combine(canDir, ".settings.lock"), "locked");

        bool created = SettingsProfiles.TryCreate(folder.Path, TestLayout.Default, "Lab", "CAN", out string? error);

        await Assert.That(created).IsTrue();
        await Assert.That(error).IsNull();
        await Assert.That(File.ReadAllText(Path.Combine(labDir, "tcp.json"))).IsEqualTo("""{"tcp.x": 1}""");
        await Assert.That(File.ReadAllBytes(Path.Combine(labDir, "deep", "er", "blob.bin")))
            .IsEquivalentTo(new byte[] { 1, 2, 3, 0, 255 }, CollectionOrdering.Matching);
        await Assert.That(File.Exists(Path.Combine(labDir, ".settings.lock"))).IsFalse();
    }

    [Test]
    public async Task ACopyOfAMissingProfileIsRefusedAndNothingChanges()
    {
        using SettingsTempFolder folder = new();
        _Create(folder.Path, "CAN");
        string[] before = _Snapshot(folder.Path);

        bool created = SettingsProfiles.TryCreate(folder.Path, TestLayout.Default, "Lab", "Nope", out string? error);

        await Assert.That(created).IsFalse();
        await Assert.That(error).IsEqualTo("Profile 'Nope' does not exist.");
        await Assert.That(_Snapshot(folder.Path)).IsEquivalentTo(before, CollectionOrdering.Matching);
    }

    #endregion

    #region Rename

    [Test]
    public async Task RenameMovesTheProfile()
    {
        using SettingsTempFolder folder = new();
        _Create(folder.Path, "Lab");
        string profilesDir = folder.Combine(SettingsStorageLayout.ProfilesFolderName);
        File.WriteAllText(Path.Combine(profilesDir, "Lab", "tcp.json"), "{}");

        bool renamed = SettingsProfiles.TryRename(folder.Path, TestLayout.Default, "Lab", "Bench", out string? error);

        await Assert.That(renamed).IsTrue();
        await Assert.That(error).IsNull();
        await Assert.That(SettingsProfiles.Exists(folder.Path, TestLayout.Default, "Bench")).IsTrue();
        await Assert.That(SettingsProfiles.Exists(folder.Path, TestLayout.Default, "Lab")).IsFalse();
        await Assert.That(File.Exists(Path.Combine(profilesDir, "Bench", "tcp.json"))).IsTrue();
    }

    [Test]
    public async Task RenameToAnExistingNameOrFromAMissingOneIsRefused()
    {
        using SettingsTempFolder folder = new();
        _Create(folder.Path, "Lab");
        _Create(folder.Path, "Bench");
        string[] before = _Snapshot(folder.Path);

        bool toExisting = SettingsProfiles.TryRename(folder.Path, TestLayout.Default, "Lab", "bench", out string? existing);
        bool fromMissing = SettingsProfiles.TryRename(folder.Path, TestLayout.Default, "Nope", "X", out string? missing);
        bool toInvalid = SettingsProfiles.TryRename(folder.Path, TestLayout.Default, "Lab", "NUL", out string? invalid);

        await Assert.That(toExisting).IsFalse();
        await Assert.That(existing).IsEqualTo("Profile 'bench' already exists.");
        await Assert.That(fromMissing).IsFalse();
        await Assert.That(missing).IsEqualTo("Profile 'Nope' does not exist.");
        await Assert.That(toInvalid).IsFalse();
        await Assert.That(invalid).IsEqualTo("Profile name 'NUL': NUL is reserved by the operating system.");
        await Assert.That(_Snapshot(folder.Path)).IsEquivalentTo(before, CollectionOrdering.Matching);
    }

    [Test]
    public async Task ACaseOnlyRenameWorksOnEveryOperatingSystem()
    {
        using SettingsTempFolder folder = new();
        _Create(folder.Path, "Bench");
        string profilesDir = folder.Combine(SettingsStorageLayout.ProfilesFolderName);
        File.WriteAllText(Path.Combine(profilesDir, "Bench", "tcp.json"), "{}");

        bool renamed = SettingsProfiles.TryRename(folder.Path, TestLayout.Default, "Bench", "BENCH", out string? error);

        await Assert.That(renamed).IsTrue();
        await Assert.That(error).IsNull();
        await Assert.That(SettingsProfiles.List(folder.Path, TestLayout.Default)).IsEquivalentTo(["BENCH"],
            CollectionOrdering.Matching);
        await Assert.That(File.Exists(Path.Combine(profilesDir, "BENCH", "tcp.json"))).IsTrue();
    }

    #endregion

    #region Long names

    [Test]
    public async Task ALongNameCreatesAMappedFolderWithItsSidecarAndRenameRemovesTheOldSidecar()
    {
        using SettingsTempFolder folder = new();
        string longName = string.Concat(Enumerable.Repeat("long name ", 26))[..256].TrimEnd();
        string storage = StorageNames.ToStorageName(longName);
        string profilesDir = folder.Combine(SettingsStorageLayout.ProfilesFolderName);

        bool created = SettingsProfiles.TryCreate(folder.Path, TestLayout.Default, longName, null, out string? error);

        await Assert.That(created).IsTrue();
        await Assert.That(error).IsNull();
        await Assert.That(Directory.Exists(Path.Combine(profilesDir, storage))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(profilesDir, storage + ".name"))).IsTrue();
        await Assert.That(SettingsProfiles.List(folder.Path, TestLayout.Default)).IsEquivalentTo([longName],
            CollectionOrdering.Matching);

        bool renamed = SettingsProfiles.TryRename(folder.Path, TestLayout.Default, longName, "Short",
            out string? renameError);

        await Assert.That(renamed).IsTrue();
        await Assert.That(renameError).IsNull();
        await Assert.That(File.Exists(Path.Combine(profilesDir, storage + ".name"))).IsFalse();
        await Assert.That(Directory.Exists(Path.Combine(profilesDir, storage))).IsFalse();
        await Assert.That(SettingsProfiles.List(folder.Path, TestLayout.Default)).IsEquivalentTo(["Short"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task AMappedFolderWithoutAReadableSidecarIsNotListed()
    {
        using SettingsTempFolder folder = new();
        string longName = new('z', 200);
        string storage = StorageNames.ToStorageName(longName);
        SettingsProfiles.TryCreate(folder.Path, TestLayout.Default, longName, null, out _);
        File.Delete(Path.Combine(folder.Path, SettingsStorageLayout.ProfilesFolderName, storage + ".name"));

        await Assert.That(SettingsProfiles.List(folder.Path, TestLayout.Default)).IsEmpty();
    }

    #endregion

    #region Delete

    [Test]
    public async Task DeleteRemovesFolderAndSidecarButNotTheLastProfile()
    {
        using SettingsTempFolder folder = new();
        string longName = new('q', 150);
        _Create(folder.Path, "CAN");
        _Create(folder.Path, longName);
        string storage = StorageNames.ToStorageName(longName);
        string profilesDir = folder.Combine(SettingsStorageLayout.ProfilesFolderName);

        bool deletedLong = SettingsProfiles.TryDelete(folder.Path, TestLayout.Default, longName, out string? error);
        bool deletedLast = SettingsProfiles.TryDelete(folder.Path, TestLayout.Default, "CAN", out string? lastError);
        bool deletedMissing = SettingsProfiles.TryDelete(folder.Path, TestLayout.Default, "Nope", out string? missingError);

        await Assert.That(deletedLong).IsTrue();
        await Assert.That(error).IsNull();
        await Assert.That(File.Exists(Path.Combine(profilesDir, storage + ".name"))).IsFalse();
        await Assert.That(deletedLast).IsFalse();
        await Assert.That(lastError).IsEqualTo("Profile 'CAN' is the last profile and cannot be deleted.");
        await Assert.That(Directory.Exists(Path.Combine(profilesDir, "CAN"))).IsTrue();
        await Assert.That(deletedMissing).IsFalse();
        await Assert.That(missingError).IsEqualTo("Profile 'Nope' does not exist.");
    }

    #endregion

    #region Concurrency

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TwoThreadsCreatingOneNameEndWithExactlyOneSuccess(bool mapped)
    {
        string firstName = mapped
            ? new string('X', StorageNames.MaxDirectLength + 1)
            : "X";
        using SettingsTempFolder folder = new();
        using Barrier barrier = new(2);
        string?[] errors = new string?[2];
        bool[] results = new bool[2];

        Task[] tasks = [.. Enumerable.Range(0, 2).Select(index => Task.Run(() =>
        {
            barrier.SignalAndWait();
            string name = index == 0
                ? firstName
                : firstName.ToLowerInvariant();
            results[index] = SettingsProfiles.TryCreate(folder.Path, TestLayout.Default, name, null, out errors[index]);
        }))];
        await Task.WhenAll(tasks);

        await Assert.That(results.Count(static r => r)).IsEqualTo(1);
        await Assert.That(errors.Count(static e => e is null)).IsEqualTo(1);
        string winner = results[0]
            ? firstName
            : firstName.ToLowerInvariant();
        await Assert.That(SettingsProfiles.List(folder.Path, TestLayout.Default)).IsEquivalentTo([winner],
            CollectionOrdering.Matching);
        string profilesDir = folder.Combine(SettingsStorageLayout.ProfilesFolderName);
        await Assert.That(Directory.EnumerateDirectories(profilesDir).Count()).IsEqualTo(1);
        string storageName = StorageNames.ToStorageName(winner);
        if (StorageNames.IsMapped(storageName))
        {
            await Assert.That(File.ReadAllText(Path.Combine(profilesDir, storageName + ".name"))).IsEqualTo(winner);
        }
        await Assert.That(Directory.EnumerateFiles(profilesDir, "*.tmp")).IsEmpty();
    }

    [Test]
    public async Task TwoThreadsDeletingTheLastTwoProfilesNeverLeaveNone()
    {
        // The last-profile check and the delete are separate steps: without care both deleters count two profiles and
        // both
        // delete. The round repeats because the interleaving cannot be controlled; it can only fail, never hang.
        int emptyRounds = 0;
        for (int round = 0; round < 25; round++)
        {
            using SettingsTempFolder folder = new();
            _Create(folder.Path, "A");
            _Create(folder.Path, "B");
            using Barrier barrier = new(2);

            Task first = Task.Run(() =>
            {
                barrier.SignalAndWait();
                _ = SettingsProfiles.TryDelete(folder.Path, TestLayout.Default, "A", out _);
            });
            Task second = Task.Run(() =>
            {
                barrier.SignalAndWait();
                _ = SettingsProfiles.TryDelete(folder.Path, TestLayout.Default, "B", out _);
            });
            await Task.WhenAll(first, second);

            if (SettingsProfiles.List(folder.Path, TestLayout.Default).Count == 0)
            {
                emptyRounds++;
            }
        }

        await Assert.That(emptyRounds).IsEqualTo(0);
    }

    [Test]
    public async Task ARenameRollbackThatCannotPutTheFolderBackReportsFailureInsteadOfThrowing()
    {
        using SettingsTempFolder folder = new();
        string work = folder.Combine(".work-moved");
        string occupied = folder.Combine("old");
        Directory.CreateDirectory(work);
        File.WriteAllText(occupied, "a file occupies the old path");

        bool restored = SettingsProfiles.TryRestoreFolder(work, occupied);

        await Assert.That(restored).IsFalse();
        await Assert.That(Directory.Exists(work)).IsTrue();
    }

    #endregion

    #region Arguments

    [Test]
    public async Task AnEmptyBaseIsAnArgumentError()
    {
        await Assert.That(() => SettingsProfiles.List(" ", TestLayout.Default)).Throws<ArgumentException>();
        await Assert.That(() => SettingsProfiles.Exists(string.Empty, TestLayout.Default, "x"))
            .Throws<ArgumentException>();
        await Assert.That(() => SettingsProfiles.TryCreate(" ", TestLayout.Default, "x", null, out _))
            .Throws<ArgumentException>();
    }

    #endregion
}
