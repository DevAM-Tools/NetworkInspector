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

        CoreStartResult result = await _Builder(folder.Path).BuildAsync(CancellationToken.None);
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
    public async Task RunFolderIsReservedAndNeverListsAsProfile()
    {
        using TempFolder folder = new();
        CoreStartResult result = await _Builder(folder.Path).BuildAsync(CancellationToken.None);
        await using CoreComposition composition = Expect.NotNull(result.Composition);
        _ = Directory.CreateDirectory(folder.Combine("run"));
        _ = Directory.CreateDirectory(folder.Combine("Work"));

        IReadOnlyList<string> profiles = SettingsProfiles.List(folder.Path, composition.Parts.Layout);

        await Assert.That(profiles).DoesNotContain("run");
        await Assert.That(profiles).Contains("Work");
        await Assert.That(ProfileNames.TryValidate("run", composition.Parts.Layout, out _)).IsFalse();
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

    #endregion
}
