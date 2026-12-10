// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Composition;

/// <summary>The composition of the core foundation: refused starts, settings groups, the log file, and
/// shutdown.</summary>
[Category("Slow")] // Slow by design: every test composes the core with a settings folder and a log file.
internal sealed class CoreBuilderTests
{
    #region Helpers

    /// <summary>A valid identity.</summary>
    private static readonly ApplicationIdentity _Identity = new("Sample.App", "Sample Application", "SampleApp", "1.4.0");

    /// <summary>A builder for a settings folder with optional overrides.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="identity">The identity, or null for the valid one.</param>
    /// <param name="overrides">The run overrides.</param>
    /// <returns>The builder with a manual clock.</returns>
    private static CoreBuilder _Builder(string folder, ApplicationIdentity? identity = null,
        params RunOverride[] overrides) =>
        new(new CoreOptions(identity ?? _Identity, StartMode.NoUi, folder, null, overrides, null))
        {
            Time = new ManualTimeProvider(),
            ApplicationInventory = TestInventory.Stream,
        };

    #endregion

    #region Refused starts

    [Test]
    public async Task SecondBuildThrows()
    {
        using TempFolder folder = new();
        CoreBuilder builder = _Builder(folder.Path);
        CoreStartResult first = await builder.BuildAsync(CancellationToken.None);
        await using CoreComposition composition = Expect.NotNull(first.Composition);

        await Assert.That(async () => await builder.BuildAsync(CancellationToken.None))
            .Throws<InvalidOperationException>()
            .WithMessage("BuildAsync runs once per builder.");
    }

    [Test]
    public async Task InvalidIdentityExitsOne()
    {
        using TempFolder folder = new();

        CoreStartResult result = await _Builder(folder.Path, _Identity with { Version = "1.0" }).BuildAsync(
            CancellationToken.None);

        await Assert.That(result).IsEqualTo(new CoreStartResult(null, 1, "Version is not a semantic version."));
    }

    [Test]
    public async Task RefusedOverrideExitsTwo()
    {
        using TempFolder folder = new();

        CoreStartResult result = await _Builder(folder.Path, null, new RunOverride("messages.entries", "5")).BuildAsync(CancellationToken
            .None);

        await Assert.That(result.Composition).IsNull();
        await Assert.That(result.ExitCode).IsEqualTo(2);
        await Assert.That(result.Problem).StartsWith("--set messages.entries: ");
    }

    [Test]
    public async Task UnusableSettingsFolderExitsOneWithTheSentence()
    {
        using TempFolder folder = new();
        string file = folder.Combine("settings-is-a-file");
        File.WriteAllText(file, "x");

        CoreStartResult result = await _Builder(file).BuildAsync(CancellationToken.None);

        await Assert.That(result.ExitCode).IsEqualTo(1);
        await Assert.That(result.Problem).StartsWith("Settings folder " + file + " cannot be used: ");
    }

    [Test]
    public async Task InvalidSettingsPathExitsOneInsteadOfThrowing()
    {
        CoreStartResult result = await _Builder("bad\0path").BuildAsync(CancellationToken.None);

        await Assert.That(result.ExitCode).IsEqualTo(1);
        await Assert.That(result.Problem).StartsWith("Settings folder bad");
    }

    [Test]
    public async Task CancelledBuildThrows()
    {
        using TempFolder folder = new();
        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();

        await Assert.That(async () => await _Builder(folder.Path).BuildAsync(cancelled.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(() => new CoreBuilder(null!)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Settings and folders

    [Test]
    public async Task EveryGroupHasItsUiNameAndStartDoesNotThrow()
    {
        using TempFolder folder = new();
        CoreBuilder builder = _Builder(folder.Path);
        TestComposition.WithTestKindOnly(builder);

        CoreStartResult result = await builder.BuildAsync(CancellationToken.None);
        await using CoreComposition composition = Expect.NotNull(result.Composition);

        SettingsManager app = composition.Parts.ApplicationSettings;
        (string Name, string UiName)[] expected =
        [
            ("commands", "Commands"), ("messages", "Messages"), ("log", "Log"), ("jobs", "Jobs"), ("agent", "Agent"),
            ("access", "Agent access"), ("ui", "User interface"), ("licenses", "Licenses"), ("plugins", "Plugins"), ("settings", "Settings"),
        ];
        foreach ((string name, string uiName) in expected)
        {
            await Assert.That(Expect.NotNull(app.GetGroup(name)).UiName).IsEqualTo(uiName);
        }

        await Assert.That(composition.SettingsFolder).IsEqualTo(Path.GetFullPath(folder.Path));
        await Assert.That(composition.Identity).IsEqualTo(_Identity);
        await Assert.That(BaseAppLimits.All.All(definition => app.GetLiveLimit(definition.Key) is not null)).IsTrue();
        await Assert.That(composition.Messages.Read()).IsEmpty();
    }

    [Test]
    public async Task TopLevelRunFolderNeverListsAsProfile()
    {
        using TempFolder folder = new();
        CoreStartResult result = await _Builder(folder.Path).BuildAsync(CancellationToken.None);
        await using CoreComposition composition = Expect.NotNull(result.Composition);
        _ = Directory.CreateDirectory(folder.Combine("run"));
        _ = Directory.CreateDirectory(Path.Combine(folder.Path, SettingsStorageLayout.ProfilesFolderName, "Work"));

        IReadOnlyList<string> profiles = SettingsProfiles.List(folder.Path, composition.Parts.Layout);

        await Assert.That(profiles).DoesNotContain("run");
        await Assert.That(profiles).Contains("Work");
        await Assert.That(ProfileNames.TryValidate("run", composition.Parts.Layout, out _)).IsTrue();
    }

    [Test, Property("Card", "TEST-PROFILE-FOLDER-START")]
    public async Task ProfilesAsFileEndsStartAndTopLevelFolderCannotBeOpenedAsProfile()
    {
        using TempFolder fileBase = new();
        File.WriteAllText(fileBase.Combine(SettingsStorageLayout.ProfilesFolderName), "not a folder");
        CoreStartResult fileStart = await _Builder(fileBase.Path).BuildAsync(CancellationToken.None);

        await Assert.That(fileStart.Composition).IsNull();
        await Assert.That(fileStart.ExitCode).IsEqualTo(1);
        await Assert.That(fileStart.Problem).Contains(fileBase.Combine(SettingsStorageLayout.ProfilesFolderName));
        await Assert.That(fileStart.Problem).Contains("is a file");

        using TempFolder topBase = new();
        Directory.CreateDirectory(topBase.Combine("webview"));
        CoreBuilder withTopProfile = new(new CoreOptions(_Identity, StartMode.NoUi, topBase.Path, "webview", [], null))
        {
            ApplicationInventory = TestInventory.Stream,
        };
        CoreStartResult missingStart = await withTopProfile.BuildAsync(CancellationToken.None);

        await Assert.That(missingStart.Composition).IsNull();
        await Assert.That(missingStart.ExitCode).IsEqualTo(2);
        await Assert.That(missingStart.Problem).Contains("webview");
    }

    [Test, Property("Card", "TEST-PROFILE-FOLDER-UPGRADE")]
    public async Task EarlierTopLevelLayoutEmitsOneInfoAndLeavesFilesUntouched()
    {
        using TempFolder folder = new();
        Directory.CreateDirectory(folder.Combine("default"));
        string oldDefaultFile = Path.Combine(folder.Combine("default"), "appearance.json");
        const string OldDefaultBytes = "{\"ui.theme\":\"light\"}";
        File.WriteAllText(oldDefaultFile, OldDefaultBytes);
        Directory.CreateDirectory(folder.Combine("profiles"));
        string oldProfilesFile = Path.Combine(folder.Combine("profiles"), "appearance.json");
        const string OldProfilesBytes = "{\"ui.scale\":120}";
        File.WriteAllText(oldProfilesFile, OldProfilesBytes);
        File.WriteAllText(folder.Combine(ProfileService.ActiveFileName), "default");

        CoreStartResult start = await _Builder(folder.Path).BuildAsync(CancellationToken.None);
        await using CoreComposition composition = Expect.NotNull(start.Composition);

        MessageEntry[] infos = [.. composition.Messages.Read()
            .Where(static entry => entry.Type == MessageType.Info && entry.Source == "settings")];
        await Assert.That(infos.Length).IsEqualTo(1);
        await Assert.That(infos[0].Text).Contains(SettingsStorageLayout.ProfilesFolderName);
        await Assert.That(File.ReadAllText(oldDefaultFile)).IsEqualTo(OldDefaultBytes);
        await Assert.That(File.ReadAllText(oldProfilesFile)).IsEqualTo(OldProfilesBytes);
        await Assert.That(Directory.Exists(
            Path.Combine(folder.Path, SettingsStorageLayout.ProfilesFolderName, "default"))).IsTrue();
        await Assert.That(composition.Profiles.List()).IsEquivalentTo(["default"], CollectionOrdering.Matching);
    }

    [Test, Property("Card", "TEST-APP-SETTINGS-ROOT")]
    public async Task UseSettingsFolderChoosesLocationAndSettingsPathOverridesIt()
    {
        using TempFolder chosen = new();
        using TempFolder overrideFolder = new();
        using TempFolder blockerHost = new();
        string blocker = blockerHost.Combine("blocker");
        File.WriteAllText(blocker, "file");

        CoreBuilder invalid = new(new CoreOptions(_Identity, StartMode.NoUi, null, null, [], null));
        Assert.Throws<ArgumentException>(() => invalid.UseSettingsFolder(string.Empty));
        Assert.Throws<ArgumentException>(() => invalid.UseSettingsFolder("relative/path"));

        CoreBuilder chosenBuilder = new(new CoreOptions(_Identity, StartMode.NoUi, null, null, [], null))
        {
            ApplicationInventory = TestInventory.Stream,
        };
        chosenBuilder.UseSettingsFolder(chosen.Path);
        await Assert.That(chosenBuilder.SettingsFolder).IsEqualTo(Path.GetFullPath(chosen.Path));
        CoreStartResult chosenStart = await chosenBuilder.BuildAsync(CancellationToken.None);
        await using (CoreComposition composition = Expect.NotNull(chosenStart.Composition))
        {
            await Assert.That(composition.SettingsFolder).IsEqualTo(Path.GetFullPath(chosen.Path));
            await Assert.That(Directory.Exists(
                Path.Combine(chosen.Path, SettingsStorageLayout.ProfilesFolderName, "default"))).IsTrue();
        }

        CoreBuilder overrideBuilder = new(
            new CoreOptions(_Identity, StartMode.NoUi, overrideFolder.Path, null, [], null))
        {
            ApplicationInventory = TestInventory.Stream,
        };
        overrideBuilder.UseSettingsFolder(chosen.Path);
        CoreStartResult overrideStart = await overrideBuilder.BuildAsync(CancellationToken.None);
        await using (CoreComposition composition = Expect.NotNull(overrideStart.Composition))
        {
            await Assert.That(composition.SettingsFolder).IsEqualTo(Path.GetFullPath(overrideFolder.Path));
            await Assert.That(Directory.Exists(
                Path.Combine(overrideFolder.Path, SettingsStorageLayout.ProfilesFolderName, "default"))).IsTrue();
        }

        CoreBuilder unusable = new(new CoreOptions(_Identity, StartMode.NoUi, null, null, [], null))
        {
            ApplicationInventory = TestInventory.Stream,
        };
        unusable.UseSettingsFolder(blocker);
        CoreStartResult refused = await unusable.BuildAsync(CancellationToken.None);
        await Assert.That(refused.Composition).IsNull();
        await Assert.That(refused.ExitCode).IsEqualTo(1);

        // Network-drive clause: a settings folder whose drive reports Network still starts with the switch off.
        if (OperatingSystem.IsWindows())
        {
            using TempFolder netRoot = new();
            CoreBuilder netBuilder = new(new CoreOptions(_Identity, StartMode.NoUi, null, null, [], null))
            {
                ApplicationInventory = TestInventory.Stream,
                FileProbe = new NetworkDriveProbe(Path.GetPathRoot(netRoot.Path)!),
            };
            netBuilder.UseSettingsFolder(netRoot.Path);
            CoreStartResult netStart = await netBuilder.BuildAsync(CancellationToken.None);
            await using CoreComposition netComp = Expect.NotNull(netStart.Composition);
            await Assert.That(netComp.Files.NetworkAllowed).IsFalse();
            await Assert.That(Directory.Exists(
                Path.Combine(netRoot.Path, SettingsStorageLayout.ProfilesFolderName, "default"))).IsTrue();
        }
    }

    private sealed class NetworkDriveProbe(string networkDriveRoot) : IFileProbe
    {
        public IReadOnlyList<ProbeDrive> ListDrives() => SystemFileProbe.Instance.ListDrives();

        public DriveType DriveTypeOf(string driveRoot) =>
            string.Equals(driveRoot, networkDriveRoot, StringComparison.OrdinalIgnoreCase)
                ? DriveType.Network
                : SystemFileProbe.Instance.DriveTypeOf(driveRoot);

        public PathFact Read(string path) => SystemFileProbe.Instance.Read(path);

        public bool FileExists(string path) => SystemFileProbe.Instance.FileExists(path);

        public bool FolderExists(string path) => SystemFileProbe.Instance.FolderExists(path);

        public IEnumerable<ProbeEntry> List(string folder) => SystemFileProbe.Instance.List(folder);

        public DateTime FolderWrittenUtc(string folder) => SystemFileProbe.Instance.FolderWrittenUtc(folder);
    }

    [Test]
    public async Task OverrideIsAppliedForTheRun()
    {
        using TempFolder folder = new();

        CoreStartResult result = await _Builder(folder.Path, null, new RunOverride("messages.entries", "20")).BuildAsync(CancellationToken
            .None);
        await using CoreComposition composition = Expect.NotNull(result.Composition);

        await Assert.That(composition.Parts.LimitOf(BaseAppLimits.MessagesEntries).Ceiling).IsEqualTo(20);
        await Assert.That(composition.Parts.Overrides.IsSetForThisRun("messages.entries")).IsTrue();
    }

    #endregion

    #region Log file

    [Test]
    public async Task LogFolderFailureGivesWarningAndNoLog()
    {
        using TempFolder folder = new();
        File.WriteAllText(folder.Combine("logs"), "a file where the log folder belongs");

        CoreStartResult result = await _Builder(folder.Path).BuildAsync(CancellationToken.None);
        await using CoreComposition composition = Expect.NotNull(result.Composition);

        await Assert.That(composition.Log).IsNull();
        MessageEntry warning = composition.Messages.Read().Single();
        await Assert.That(warning.Type).IsEqualTo(MessageType.Warning);
        await Assert.That(warning.Source).IsEqualTo("log");
        await Assert.That(warning.Text).StartsWith("The log file " + Path.Combine(folder.Path, "logs"));
    }

    [Test]
    public async Task LogFileDeletionGivesOneWarningPerRun()
    {
        using TempFolder folder = new();
        string logs = folder.Combine("logs");
        _ = Directory.CreateDirectory(logs);
        foreach (string name in new[] { "SampleApp-20250101-000000-2147483001.log", "SampleApp-20250102-000000-2147483001.log", "SampleApp-20250103-000000-2147483001.log" })
        {
            File.WriteAllText(Path.Combine(logs, name), "earlier\n");
        }

        CoreStartResult result = await _Builder(folder.Path, null, new RunOverride("log.files", "2")).BuildAsync(CancellationToken
            .None);
        CoreComposition composition = Expect.NotNull(result.Composition);
        composition.Messages.Emit(MessageType.Info, "test", "first line");
        await composition.DisposeAsync();

        MessageEntry[] warnings = [.. composition.Messages.Read().Where(static entry => entry.Type == MessageType
            .Warning)];
        await Assert.That(warnings.Length).IsEqualTo(1);
        await Assert.That(warnings[0].Source).IsEqualTo("log");
        await Assert.That(warnings[0].Text).Contains("(setting log.files)");
        await Assert.That(Directory.GetFiles(logs).Length).IsEqualTo(2);
    }

    [Test]
    public async Task LogFileFollowsTheSettingAndNamesTheFile()
    {
        using TempFolder folder = new();
        CoreStartResult result = await _Builder(folder.Path).BuildAsync(CancellationToken.None);
        CoreComposition composition = Expect.NotNull(result.Composition);
        LogFile log = Expect.NotNull(composition.Log);
        bool before = log.Enabled;
        Setting enabled = Expect.NotNull(composition.Parts.ApplicationSettings.GetSetting("log.fileEnabled"));

        _ = enabled.TrySetPendingValue(SettingValue.Bool(false), out _);
        _ = composition.Parts.ApplicationSettings.ApplyChanges();

        bool after = log.Enabled;
        await composition.DisposeAsync();
        await composition.DisposeAsync();
        await Assert.That(before).IsTrue();
        await Assert.That(after).IsFalse();
        string file = Path.GetFileName(Directory.GetFiles(folder.Combine("logs")).Single());
        await Assert.That(file).StartsWith(Invariant($"SampleApp-20260101-000000-{Environment.ProcessId}"));
    }

    [Test]
    public async Task SettingsLoadWarningsBecomeWarnings()
    {
        using TempFolder folder = new();
        _ = Directory.CreateDirectory(folder.Combine("application"));
        File.WriteAllText(folder.Combine(Path.Combine("application", "log.json")), "{ \"log.fileEnabled\": \"maybe\" }");

        CoreStartResult result = await _Builder(folder.Path).BuildAsync(CancellationToken.None);
        await using CoreComposition composition = Expect.NotNull(result.Composition);

        MessageEntry[] warnings = [.. composition.Messages.Read().Where(static entry => entry.Source == "settings")];
        await Assert.That(warnings.Length).IsEqualTo(1);
        await Assert.That(warnings[0].Text).StartsWith("log/");
    }

    [Test]
    public async Task TextProblemsBeforeTheBuildAreEmittedAtTheEnd()
    {
        using TempFolder folder = new();
        CoreBuilder builder = _Builder(folder.Path);
        builder.Texts.Add<Texts.TextRegistryTests.SampleTexts>(new(), "Sample Application");
        builder.Texts.Add<Texts.TextRegistryTests.SampleTexts>(new(), "Test Plugin");

        CoreStartResult result = await builder.BuildAsync(CancellationToken.None);
        await using CoreComposition composition = Expect.NotNull(result.Composition);

        await Assert.That(composition.Messages.Read().Single().Source).IsEqualTo("texts");
        await Assert.That(composition.Texts).IsSameReferenceAs(builder.Texts);
    }

    [Test]
    public async Task WithoutEnablePluginsNoPluginPartIsComposed()
    {
        using TempFolder folder = new();
        CoreBuilder builder = _Builder(folder.Path);

        CoreStartResult result = await builder.BuildAsync(CancellationToken.None);
        await using CoreComposition composition = Expect.NotNull(result.Composition);

        SettingsManager app = composition.Parts.ApplicationSettings;
        await Assert.That(composition.PluginsEnabled).IsFalse();
        await Assert.That(composition.Parts.Runtime.Loader).IsNull();
        await Assert.That(app.GetGroup("plugins")).IsNull();
        await Assert.That(app.GetSetting(PluginPathsSetting.Name)).IsNull();
        foreach (LimitDefinition definition in PluginLimits.All)
        {
            await Assert.That(app.GetLiveLimit(definition.Key)).IsNull();
        }

        JsonCommandAnswer list = await composition.Commands.Run("plugins.list");
        await Assert.That(Expect.Error(list).Code).IsEqualTo(CommandErrorCode.UnknownCommand);
        await Assert.That(composition.Pages.Visible.Any(static page => page.Id == BasePages.PluginsId)).IsFalse();
        await Assert.That(composition.Plugins.AllSettled).IsTrue();
        await Assert.That(Directory.Exists(Path.Combine(folder.Path, "plugin-scan-cache"))).IsFalse();

        JsonCommandAnswer status = await composition.Commands.Run("app.status");
        await Assert.That(status.Ok).IsTrue();
        await Assert.That(status.ResultJson!).DoesNotContain("plugins.settled");
    }

    #endregion
}
