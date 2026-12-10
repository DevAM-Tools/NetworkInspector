// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Settings.Tests;

/// <summary>The storage layout of an application: the names it writes, the names it refuses, and the folders it
/// resolves.</summary>
internal sealed class SettingsStorageLayoutTests
{
    #region Helpers

    /// <summary>A second layout, for tests that compare two layouts.</summary>
    private static SettingsStorageLayout _Beta { get; } =
        SettingsStorageLayout.Create("Beta", ".beta.lock", ".beta-owned");

    /// <summary>A layout for tests with names that are not the defaults of the library.</summary>
    private static SettingsStorageLayout _Alpha { get; } =
        SettingsStorageLayout.Create("Alpha", ".alpha.lock", ".alpha-owned");

    /// <summary>Saves one changed setting of the group <c>demo</c> into <paramref name="folder"/> with the given
    /// layout.</summary>
    /// <param name="folder">The storage folder.</param>
    /// <param name="layout">The layout of the manager.</param>
    private static void _SaveOneValue(string folder, SettingsStorageLayout layout)
    {
        using SettingsManager manager = new(folder, layout);
        Setting setting = Setting.String("demo.name", "Name", "demo", "default");
        manager.RegisterSetting(setting);
        manager.Load();
        setting.SetPendingValue(SettingValue.String("changed"));
        manager.ApplyChanges();
        manager.Save();
    }

    /// <summary>Lists the file names of a folder, sorted, for one comparison.</summary>
    /// <param name="folder">The folder.</param>
    /// <returns>The file names without the folder path.</returns>
    private static string[] _FileNames(string folder) =>
        [.. Directory.EnumerateFiles(folder).Select(static path => Path.GetFileName(path)).Order(StringComparer
            .Ordinal)];

    #endregion

    #region Names of the files

    [Test, Property("Card", "TEST-SETTING-LAYOUT")]
    public async Task AManagerWritesTheLockAndTheManifestNamesOfItsLayoutAndNoOthers()
    {
        using SettingsTempFolder alpha = new();
        using SettingsTempFolder beta = new();

        _SaveOneValue(alpha.Path, _Alpha);
        _SaveOneValue(beta.Path, _Beta);

        await Assert.That(_FileNames(alpha.Path)).IsEquivalentTo([".alpha-owned", ".alpha.lock", "demo.json"]);
        await Assert.That(_FileNames(beta.Path)).IsEquivalentTo([".beta-owned", ".beta.lock", "demo.json"]);
    }

    [Test]
    public async Task ATrashFileNamedLikeTheDefaultNamesOfTheLibraryIsLeftAlone()
    {
        using SettingsTempFolder folder = new();
        folder.Write(SettingsStorageLayout.DefaultOwnedManifestFileName, "[\"stale.json\"]");
        folder.Write("stale.json", "{}");

        _SaveOneValue(folder.Path, _Alpha);

        await Assert.That(File.Exists(folder.Combine("stale.json"))).IsTrue();
        await Assert.That(File.ReadAllText(folder.Combine(SettingsStorageLayout.DefaultOwnedManifestFileName)))
            .IsEqualTo("[\"stale.json\"]");
    }

    [Test]
    public async Task TheProfileCopySkipsTheLockFileOfItsOwnLayoutAndKeepsAFileNamedLikeAnotherLayoutsLockFile()
    {
        using SettingsTempFolder folder = new();
        string source = Path.Combine(folder.Path, SettingsStorageLayout.ProfilesFolderName, "source");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, ".alpha.lock"), string.Empty);
        File.WriteAllText(Path.Combine(source, ".beta.lock"), "kept");
        File.WriteAllText(Path.Combine(source, "demo.json"), "{}");

        bool created = SettingsProfiles.TryCreate(folder.Path, _Alpha, "copy", "source", out string? error);

        await Assert.That(created).IsTrue();
        await Assert.That(error).IsNull();
        string copyFolder = Path.Combine(folder.Path, SettingsStorageLayout.ProfilesFolderName, "copy");
        await Assert.That(_FileNames(copyFolder)).IsEquivalentTo([".beta.lock", "demo.json"]);
    }

    #endregion

    #region Invalid layouts

    [Test]
    [Arguments("", "applicationName")]
    [Arguments("   ", "applicationName")]
    [Arguments("a/b", "applicationName")]
    [Arguments("a\\b", "applicationName")]
    [Arguments("a..b", "applicationName")]
    [Arguments("CON", "applicationName")]
    [Arguments("name.", "applicationName")]
    public async Task AnInvalidApplicationNameIsRefusedAndTheMessageNamesTheArgument(string applicationName,
        string argument)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => SettingsStorageLayout.Create(
            applicationName));

        await Assert.That(exception.ParamName).IsEqualTo(argument);
    }

    [Test]
    public async Task AnApplicationNameOfMoreThanOneHundredTwentyCharactersIsRefusedAndOneHundredTwentyIsAccepted()
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => SettingsStorageLayout.Create(new string('a',
            121)));
        SettingsStorageLayout accepted = SettingsStorageLayout.Create(new string('a', 120));

        await Assert.That(exception.ParamName).IsEqualTo("applicationName");
        await Assert.That(accepted.ApplicationName.Length).IsEqualTo(120);
    }

    [Test]
    [Arguments("alpha.lock", "lockFileName")]
    [Arguments(".a/b", "lockFileName")]
    [Arguments(".a..b", "lockFileName")]
    [Arguments(".settings.json", "lockFileName")]
    [Arguments(".settings.JSON", "lockFileName")]
    [Arguments("application", "lockFileName")]
    [Arguments("APPLICATION", "lockFileName")]
    [Arguments("profiles", "lockFileName")]
    [Arguments("PROFILES", "lockFileName")]
    [Arguments(".profiles.lock", "lockFileName")]
    [Arguments(".PROFILES.LOCK", "lockFileName")]
    public async Task AnInvalidLockFileNameIsRefused(string lockFileName, string argument)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => SettingsStorageLayout.Create(
            "Alpha",
            lockFileName));

        await Assert.That(exception.ParamName).IsEqualTo(argument);
    }

    [Test]
    [Arguments("alpha-owned", "ownedManifestFileName")]
    [Arguments(".owned.json", "ownedManifestFileName")]
    [Arguments(".a\\b", "ownedManifestFileName")]
    [Arguments("application", "ownedManifestFileName")]
    [Arguments("profiles", "ownedManifestFileName")]
    [Arguments(".profiles.lock", "ownedManifestFileName")]
    public async Task AnInvalidManifestFileNameIsRefused(string manifestFileName, string argument)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => SettingsStorageLayout.Create(
            "Alpha",
            ".alpha.lock",
            manifestFileName));

        await Assert.That(exception.ParamName).IsEqualTo(argument);
    }

    [Test]
    public async Task TheLockFileAndTheManifestNeedTwoDifferentNames()
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => SettingsStorageLayout.Create(
            "Alpha",
            ".same",
            ".SAME"));

        await Assert.That(exception.ParamName).IsEqualTo("ownedManifestFileName");
    }

    [Test]
    public async Task TheDefaultFileNamesAreUsedWhenALayoutChoosesNone()
    {
        SettingsStorageLayout layout = SettingsStorageLayout.Create("Alpha");

        await Assert.That(layout.LockFileName).IsEqualTo(SettingsStorageLayout.DefaultLockFileName);
        await Assert.That(layout.OwnedManifestFileName).IsEqualTo(SettingsStorageLayout.DefaultOwnedManifestFileName);
    }

    [Test]
    public async Task TwoLayoutsWithTheSameNamesAreEqual()
    {
        SettingsStorageLayout one = SettingsStorageLayout.Create("Alpha", ".alpha.lock", ".alpha-owned");
        SettingsStorageLayout two = SettingsStorageLayout.Create("Alpha", ".alpha.lock", ".alpha-owned");

        await Assert.That(one).IsEqualTo(two);
        await Assert.That(one.GetHashCode()).IsEqualTo(two.GetHashCode());
        await Assert.That(one).IsNotEqualTo(_Beta);
    }

    [Test]
    public async Task APersistingManagerCannotBeCreatedWithoutALayout()
    {
        await Assert.That(() => new SettingsManager("folder", null!))
            .Throws<ArgumentNullException>(); // null! is the input under test
        // null! is the input under test
        await Assert.That(() => new SettingsManager("folder", null!, SettingsLimitValues.Default))
            .Throws<ArgumentNullException>();
        using SettingsManager inMemory = new();

        await Assert.That(inMemory.Layout).IsNull();
        await Assert.That(inMemory.StoragePath).IsNull();
    }

    #endregion

    #region Profiles folder layout

    [Test, Property("Card", "TEST-PROFILE-FOLDER-LAYOUT")]
    public async Task ProfilesOperateOnlyInsideProfilesFolderAndIgnoreTopLevelFolders()
    {
        Assert.Throws<ArgumentException>(() => SettingsStorageLayout.Create("Alpha", "application"));
        Assert.Throws<ArgumentException>(() => SettingsStorageLayout.Create("Alpha", "profiles"));
        Assert.Throws<ArgumentException>(() => SettingsStorageLayout.Create("Alpha", ".profiles.lock"));
        Assert.Throws<ArgumentException>(() => SettingsStorageLayout.Create("Alpha", ".ok.lock", "application"));
        Assert.Throws<ArgumentException>(() => SettingsStorageLayout.Create("Alpha", ".ok.lock", "profiles"));
        Assert.Throws<ArgumentException>(() => SettingsStorageLayout.Create("Alpha", ".ok.lock", ".profiles.lock"));

        using SettingsTempFolder folder = new();
        Directory.CreateDirectory(folder.Combine("webview"));
        Directory.CreateDirectory(folder.Combine("developer"));
        Directory.CreateDirectory(folder.Combine("application"));

        await Assert.That(SettingsManagerFactory.ResolveApplicationPath(_Alpha, folder.Path))
            .IsEqualTo(folder.Combine(SettingsStorageLayout.ApplicationFolderName));
        await Assert.That(SettingsManagerFactory.ResolvePath(_Alpha, folder.Path))
            .IsEqualTo(folder.Path);
        await Assert.That(SettingsManagerFactory.ResolvePath(_Alpha, folder.Path, "work"))
            .IsEqualTo(Path.Combine(folder.Path, SettingsStorageLayout.ProfilesFolderName, "work"));

        string longName = new('p', 200);
        await Assert.That(SettingsProfiles.TryCreate(folder.Path, _Alpha, "application", null, out string? e1)).IsTrue();
        await Assert.That(e1).IsNull();
        await Assert.That(SettingsProfiles.TryCreate(folder.Path, _Alpha, "logs", null, out string? e2)).IsTrue();
        await Assert.That(e2).IsNull();
        await Assert.That(SettingsProfiles.TryCreate(folder.Path, _Alpha, longName, null, out string? e3)).IsTrue();
        await Assert.That(e3).IsNull();

        string profilesDir = folder.Combine(SettingsStorageLayout.ProfilesFolderName);
        Directory.CreateDirectory(Path.Combine(profilesDir, ".work-hidden"));
        Directory.CreateDirectory(Path.Combine(profilesDir, "bad name!"));

        IReadOnlyList<string> listed = SettingsProfiles.List(folder.Path, _Alpha);
        await Assert.That(listed).IsEquivalentTo(["application", "logs", longName], CollectionOrdering.Matching);

        string mapped = StorageNames.ToStorageName(longName);
        await Assert.That(Directory.Exists(Path.Combine(profilesDir, mapped))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(profilesDir, mapped + StorageNames.NameFileExtension))).IsTrue();
        await Assert.That(File.Exists(folder.Combine(mapped + StorageNames.NameFileExtension))).IsFalse();
        await Assert.That(File.Exists(folder.Combine(".profiles.lock"))).IsTrue();

        await Assert.That(SettingsProfiles.TryRename(folder.Path, _Alpha, "logs", "renamed", out _)).IsTrue();
        await Assert.That(SettingsProfiles.TryDelete(folder.Path, _Alpha, "renamed", out _)).IsTrue();
        await Assert.That(SettingsProfiles.List(folder.Path, _Alpha))
            .IsEquivalentTo(["application", longName], CollectionOrdering.Matching);
    }

    #endregion

    #region Default base folder

    [Test]
    public async Task WithoutAPathTheApplicationDataFolderPlusTheApplicationNameIsTheBase()
    {
        string expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Alpha");

        await Assert.That(SettingsManagerFactory.ResolvePath(_Alpha)).IsEqualTo(expected);
        await Assert.That(SettingsManagerFactory.ResolveApplicationPath(_Alpha))
            .IsEqualTo(Path.Combine(expected, SettingsStorageLayout.ApplicationFolderName));
    }

    [Test]
    public async Task AnExplicitPathWinsAndAProfileAddsProfilesAndStorageNameAsSubFolder()
    {
        string basePath = Path.Combine(TestRunTemp.Root, "alpha-base");

        await Assert.That(SettingsManagerFactory.ResolvePath(_Alpha, basePath)).IsEqualTo(basePath);
        await Assert.That(SettingsManagerFactory.ResolvePath(_Alpha, basePath, "work"))
            .IsEqualTo(Path.Combine(basePath, SettingsStorageLayout.ProfilesFolderName, "work"));
    }

    [Test]
    public async Task ALongProfileNameMapsToTheHashedStorageNameInsideProfiles()
    {
        string basePath = Path.Combine(TestRunTemp.Root, "alpha-base");
        string longName = new('x', 200);

        string path = SettingsManagerFactory.ResolvePath(_Alpha, basePath, longName);

        await Assert.That(path)
            .IsEqualTo(Path.Combine(
                basePath,
                SettingsStorageLayout.ProfilesFolderName,
                StorageNames.ToStorageName(longName)));
        await Assert.That(Path.GetFileName(path)).IsNotEqualTo(longName);
    }

    [Test]
    public async Task TwoLayoutsWithDifferentApplicationNamesResolveToDifferentFolders()
    {
        SettingsStorageLayout beta = SettingsStorageLayout.Create("Beta");

        await Assert.That(SettingsManagerFactory.ResolvePath(_Alpha))
            .IsNotEqualTo(SettingsManagerFactory.ResolvePath(beta));
    }

    [Test]
    public async Task TheFactoryRefusesANullLayoutAndPassesTheLayoutToTheManager()
    {
        using SettingsTempFolder folder = new();

        await Assert.That(() => SettingsManagerFactory.ResolvePath(null!))
            .Throws<ArgumentNullException>(); // null! is the input under test
        await Assert.That(() => SettingsManagerFactory.ResolveApplicationPath(null!))
            .Throws<ArgumentNullException>(); // null! is the input under test

        using SettingsManager manager = SettingsManagerFactory.Create(_Alpha, folder.Path, "work");

        await Assert.That(manager.Layout).IsEqualTo(_Alpha);
        await Assert.That(manager.StoragePath)
            .IsEqualTo(Path.Combine(folder.Path, SettingsStorageLayout.ProfilesFolderName, "work"));
    }

    #endregion
}
