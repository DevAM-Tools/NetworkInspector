// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Settings.Tests;

/// <summary>Unit tests covering Unicode quoting, profile fail-closed/symlink guards, JSON symlink confinement, UNC
/// boundary checks, JSON depth clamping, description/placeholder validation, surrogate-safe storage names, and
/// registrar/factory shortcuts.</summary>
internal sealed class SettingsParityTests
{
    #region Quoting (S-E1)

    [Test, Property("Card", "TEST-SETTING-QUOTE-SHORT")]
    public async Task QuoteAndQuoteMessageCountRunesWithoutSplittingSurrogatesAndSanitizeUnsafeChars()
    {
        string exact32 = new string('a', 31) + "\U0001F600";
        string over32 = exact32 + "z";
        string exact200 = new string('b', 199) + "\U0001F600";
        string over200 = exact200 + "z";
        string unsafeChars = "a\u2028b\u2029c\u202Ad\u202Ee\u2066f\u2069g\uD800h";

        await Assert.That(SettingValidation.Quote(exact32)).IsEqualTo(exact32);
        await Assert.That(SettingValidation.Quote(over32)).IsEqualTo(exact32 + "…");
        await Assert.That(SettingValidation.Quote(unsafeChars))
            .IsEqualTo("a\uFFFDb\uFFFDc\uFFFDd\uFFFDe\uFFFDf\uFFFDg\uFFFDh");
        await Assert.That(SettingValidation.QuoteMessage(exact200)).IsEqualTo(exact200);
        await Assert.That(SettingValidation.QuoteMessage(over200)).IsEqualTo(exact200 + "…");
        await Assert.That(SettingValidation.QuoteMessage(unsafeChars))
            .IsEqualTo("a\uFFFDb\uFFFDc\uFFFDd\uFFFDe\uFFFDf\uFFFDg\uFFFDh");
    }

    #endregion

    #region Profiles fail-closed and symlinks (S-E2)

    [Test, Property("Card", "TEST-SETTING-PROFILES-NONDIR")]
    public async Task ProfilesFailClosedWhenBaseOrProfilesPathIsARegularFile()
    {
        using SettingsTempFolder temp = new();
        string baseAsFile = temp.Combine("base-file");
        File.WriteAllText(baseAsFile, "not a directory");

        await Assert.That(() => SettingsProfiles.List(baseAsFile, TestLayout.Default)).Throws<IOException>();
        await Assert.That(() => SettingsProfiles.Exists(baseAsFile, TestLayout.Default, "default")).Throws<IOException>();
        await Assert.That(SettingsProfiles.TryCreate(baseAsFile, TestLayout.Default, "alpha", null, out string? cErr))
            .IsFalse();
        await Assert.That(cErr).Contains(baseAsFile);

        string baseDir = temp.Combine("base-dir");
        Directory.CreateDirectory(baseDir);
        string profilesAsFile = Path.Combine(baseDir, SettingsStorageLayout.ProfilesFolderName);
        File.WriteAllText(profilesAsFile, "not a directory");

        await Assert.That(() => SettingsProfiles.List(baseDir, TestLayout.Default)).Throws<IOException>();
        await Assert.That(() => SettingsProfiles.Exists(baseDir, TestLayout.Default, "default")).Throws<IOException>();
        await Assert.That(SettingsProfiles.TryCreate(baseDir, TestLayout.Default, "alpha", null, out string? pCreateErr))
            .IsFalse();
        await Assert.That(pCreateErr).Contains(profilesAsFile);
        await Assert.That(SettingsProfiles.TryRename(baseDir, TestLayout.Default, "alpha", "beta", out string? pRenErr))
            .IsFalse();
        await Assert.That(pRenErr).Contains(profilesAsFile);
        await Assert.That(SettingsProfiles.TryDelete(baseDir, TestLayout.Default, "alpha", out string? pDelErr))
            .IsFalse();
        await Assert.That(pDelErr).Contains(profilesAsFile);
    }

    [Test]
    public async Task ProfilesSkipSymlinksDuringListingAndCopyWhenSymlinksAreSupported()
    {
        using SettingsTempFolder temp = new();
        string baseDir = temp.Combine("base");
        string outsideDir = temp.Combine("outside");
        Directory.CreateDirectory(outsideDir);
        File.WriteAllText(Path.Combine(outsideDir, "secret.json"), "{}");

        await Assert.That(SettingsProfiles.TryCreate(baseDir, TestLayout.Default, "alpha", null, out _)).IsTrue();
        string profilesDir = Path.Combine(baseDir, SettingsStorageLayout.ProfilesFolderName);
        string alphaDir = Path.Combine(profilesDir, "alpha");
        File.WriteAllText(Path.Combine(alphaDir, "app.json"), "{}");

        string linkedProfile = Path.Combine(profilesDir, "linked");
        string linkedSubdir = Path.Combine(alphaDir, "escape");
        if (!_TryCreateDirSymlink(linkedProfile, outsideDir) || !_TryCreateDirSymlink(linkedSubdir, outsideDir))
        {
            return;
        }

        IReadOnlyList<string> listed = SettingsProfiles.List(baseDir, TestLayout.Default);
        await Assert.That(listed).IsEquivalentTo(["alpha"]);

        await Assert.That(SettingsProfiles.TryCreate(baseDir, TestLayout.Default, "copy", "alpha", out string? copyErr))
            .IsTrue();
        await Assert.That(copyErr).IsNull();
        string copyDir = Path.Combine(profilesDir, "copy");
        await Assert.That(File.Exists(Path.Combine(copyDir, "app.json"))).IsTrue();
        await Assert.That(Directory.Exists(Path.Combine(copyDir, "escape"))).IsFalse();
    }

    #endregion

    #region JsonConfigFile symlink confinement (S-E3)

    [Test, Property("Card", "TEST-SETTING-EXTJSON-SYMLINK")]
    public async Task JsonConfigFileRefusesSymlinkTargetResolvingOutsideBaseDirectory()
    {
        using SettingsTempFolder temp = new();
        string baseDir = temp.Combine("base");
        string outsideDir = temp.Combine("outside");
        Directory.CreateDirectory(baseDir);
        Directory.CreateDirectory(outsideDir);
        string outsideFile = Path.Combine(outsideDir, "secret.json");
        File.WriteAllText(outsideFile, """{"Label":"outside","Count":7}""");

        string linkedDir = Path.Combine(baseDir, "linkdir");
        if (!_TryCreateDirSymlink(linkedDir, outsideDir))
        {
            return;
        }

        bool loaded = JsonConfigFile.TryLoad(
            Path.Combine("linkdir", "secret.json"),
            baseDir,
            TestJsonContext.Default.TestSimpleConfig,
            SettingsLimits.MaxFileSize.DefaultValue,
            SettingsLimits.MaxJsonDepth.DefaultValue,
            out TestSimpleConfig? value,
            out string? error);

        await Assert.That(loaded).IsFalse();
        await Assert.That(value).IsNull();
        await Assert.That(error).Contains("resolves outside the allowed base directory");
    }

    #endregion

    #region PathRules UNC, JsonDepthProbe, descriptions, placeholders, storage names, shortcuts (S-E4 to S-E8)

    [Test, Property("Card", "TEST-SETTING-PATH-UNC")]
    [Arguments(@"\\?\UNC", false)]
    [Arguments(@"\\.\UNC", false)]
    [Arguments(@"\\?\UNC\", false)]
    [Arguments(@"\\?\UNC\server", false)]
    [Arguments(@"\\?\UNC\server\share", true)]
    [Arguments(@"\\?\UNC\server\share\dir", true)]
    [Arguments(@"\\?\UNC_Volume\file", true)]
    public async Task PathRulesWindowsDeviceUncBoundaryIsAccurate(string path, bool expected)
    {
        await Assert.That(PathRules.IsFullyQualified(path, windows: true)).IsEqualTo(expected);
    }

    [Test, Property("Card", "TEST-SETTING-JSONDEPTH-CLAMP")]
    public async Task JsonDepthProbeClampsLeadingClosingBracketsAtZero()
    {
        using SettingsTempFolder temp = new();
        string path = temp.Combine("depth.json");
        File.WriteAllText(path, "}}}}[[[[]]]]");

        bool exceedsThree = JsonDepthProbe.FileExceeds(path, 4096, LimitValue.Of(3));
        bool exceedsFour = JsonDepthProbe.FileExceeds(path, 4096, LimitValue.Of(4));

        await Assert.That(exceedsThree).IsTrue();
        await Assert.That(exceedsFour).IsFalse();
    }

    [Test]
    public async Task DescriptionAndPlaceholderValidationRejectForbiddenCharacters()
    {
        await Assert.That(SettingNames.IsValidDescription("")).IsTrue();
        await Assert.That(SettingNames.IsValidDescription("100% & flags\nLine 2\r\nDone.")).IsTrue();
        await Assert.That(SettingNames.IsValidDescription("bad\0desc")).IsFalse();
        await Assert.That(SettingNames.IsValidDescription("bad\tdesc")).IsFalse();
        await Assert.That(SettingNames.IsValidDescription("bad\u001Bdesc")).IsFalse();
        await Assert.That(SettingNames.IsValidDescription("bad\u007Fdesc")).IsFalse();
        await Assert.That(SettingNames.IsValidDescription("bad\u0085desc")).IsFalse();

        await Assert.That(() => Setting.String("app.x", "X", "app", "v", description: "bad\0desc"))
            .Throws<ValidationSettingsException>();
        await Assert.That(() => new SettingGroup("app", "App", description: "bad\tdesc"))
            .Throws<ValidationSettingsException>();
        await Assert.That(() => Setting.String("app.x", "X", "app", "v", placeholder: "line\u2028break"))
            .Throws<ArgumentException>();
        await Assert.That(() => Setting.String("app.x", "X", "app", "v", placeholder: "line\u2029break"))
            .Throws<ArgumentException>();
    }

    [Test, Property("Card", "TEST-SETTING-STORAGE-SURROGATE")]
    public async Task StorageNamesNeverSplitsUtf16SurrogatePairAtMappedPrefixBoundary()
    {
        string name = new string('a', 99) + "\U0001F600" + new string('b', 30);

        string storageName = StorageNames.ToStorageName(name);
        int tilde = storageName.IndexOf('~');
        string prefix = storageName[..tilde];

        await Assert.That(StorageNames.IsMapped(storageName)).IsTrue();
        await Assert.That(prefix.Length).IsEqualTo(99);
        await Assert.That(prefix.Any(char.IsSurrogate)).IsFalse();
    }

    [Test, Property("Card", "TEST-SETTING-DECLARE")]
    public async Task RegistrarPathShortcutsAndCreateApplicationWorkEndToEnd()
    {
        using SettingsTempFolder temp = new();
        SettingsManager manager = SettingsManagerFactory.CreateApplication(TestLayout.Default, temp.Path);
        SettingsRegistrar registrar = new(manager);
        string validPath = OperatingSystem.IsWindows()
            ? @"C:\data\sample.pcap"
            : "/data/sample.pcap";

        SettingRegistrationResult single = registrar.RegisterPathSetting(
            "app.inputFile",
            "Input file",
            "app",
            validPath,
            SettingPathKind.ExistingFile,
            filters: ["*.pcap"],
            allowRelative: false,
            description: "Source capture.",
            placeholder: "Choose a file");
        SettingRegistrationResult list = registrar.RegisterPathArraySetting(
            "app.extraFiles",
            "Extra files",
            "app",
            [validPath],
            SettingPathKind.ExistingFile,
            filters: ["*.pcap"],
            description: "Extra captures.",
            placeholder: "Add file");

        await Assert.That(manager.StoragePath).IsEqualTo(Path.Combine(temp.Path, SettingsStorageLayout
            .ApplicationFolderName));
        await Assert.That(single.Value.TryGetAsString(out string singleValue)).IsTrue();
        await Assert.That(singleValue).IsEqualTo(validPath);
        await Assert.That(list.Value.TryGetAsStringArray(out string[] listValues)).IsTrue();
        await Assert.That(listValues).IsEquivalentTo([validPath]);
    }

    #endregion

    #region Helpers

    /// <summary>Creates a directory symlink when permitted by the host OS; returns <see langword="false"/> if the
    /// process lacks symlink creation rights.</summary>
    private static bool _TryCreateDirSymlink(string linkPath, string targetPath)
    {
        try
        {
            Directory.CreateSymbolicLink(linkPath, targetPath);
            return true;
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    #endregion
}
