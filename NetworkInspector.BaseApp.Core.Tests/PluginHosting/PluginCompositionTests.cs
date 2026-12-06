// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.PluginHosting;

/// <summary>The plugin setup: names and duplicates.</summary>
internal sealed class CorePluginSetupTests
{
    [Test]
    public async Task DuplicateKind()
    {
        CoreBuilder builder = new(new CoreOptions(TestComposition.Identity, StartMode.NoUi, null, null, [], null));
        CorePluginSetup plugins = builder.EnablePlugins();
        TestPluginBuilder.Define(plugins);

        await Assert.That(() => TestPluginBuilder.Define(plugins)).Throws<ArgumentException>();
    }

    [Test]
    public async Task InvalidName()
    {
        CoreBuilder builder = new(new CoreOptions(TestComposition.Identity, StartMode.NoUi, null, null, [], null));
        CorePluginSetup plugins = builder.EnablePlugins();

        await Assert.That(() => plugins.AddKind<ITestPlugin, TestPluginBuilder>("Test", TestPluginBuilder.Create))
            .Throws<ArgumentException>();
        await Assert.That(CorePluginSetup.IsValidName("test2")).IsTrue();
        await Assert.That(CorePluginSetup.IsValidName("2test")).IsFalse();
        await Assert.That(CorePluginSetup.IsValidName(new string('a', 65))).IsFalse();
    }
}

/// <summary>The base plugin builder: all or nothing, the configure guard, origin Plugin, and the unique plugin
/// name.</summary>
[Category(
    "Slow")] // Slow by design: every test composes the whole core with a settings folder, a log file, and a plugin scan.
internal sealed class BasePluginBuilderTests
{
    #region Helpers

    /// <summary>Composes with the given built-ins and the probe target; accepts and loads.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="plugins">Adds the built-ins.</param>
    /// <param name="origins">Receives the origin of each run of <c>sample.origin</c>.</param>
    /// <returns>The composition.</returns>
    private static async Task<CoreComposition> _ComposeAsync(TempFolder folder, Action<CorePluginSetup> plugins,
        List<CommandOrigin>? origins = null)
    {
        CoreComposition core = await TestComposition.BuildAsync(folder.Path, builder =>
        {
            TestComposition.WithTestKind(builder, plugins);
            builder.Commands.Add(OriginProbePlugin.Target, (_, context) =>
            {
                origins?.Add(context.Origin);
                return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
            }, "Sample Application");
        });
        await TestComposition.AcceptAndLoadAsync(core);
        return core;
    }

    /// <summary>The row of a plugin.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="name">The unique name.</param>
    /// <returns>The row.</returns>
    private static PluginRow _Row(CoreComposition core, string name) => core.Plugins.Rows().Single(row => row.Name
        == name);

    #endregion

    [Test]
    public async Task ACommitInsideConfigureThrowsAndPublishesNothing()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeAsync(folder, static kinds => kinds
            .AddBuiltIn<CommitInConfigurePlugin>());

        JsonCommandAnswer early = await core.Commands.Run("early.command");

        PluginRow row = _Row(core, "Test.CommitInConfigure");
        await Assert.That(row.State).IsEqualTo(PluginState.Failed);
        await Assert.That(row.Reason).Contains("Commit is the application's call");
        await Assert.That(Expect.Error(early).Code).IsEqualTo(CommandErrorCode.UnknownCommand);
    }

    [Test]
    public async Task DuplicateCommandFailsConfigure()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeAsync(folder, static kinds => kinds
            .AddBuiltIn<DuplicateCommandPlugin>());

        JsonCommandAnswer twice = await core.Commands.Run("duplicate.command");

        await Assert.That(_Row(core, "Test.DuplicateCommand").State).IsEqualTo(PluginState.Failed);
        await Assert.That(Expect.Error(twice).Code).IsEqualTo(CommandErrorCode.UnknownCommand);
    }

    [Test]
    public async Task CommitPublishesCommandsTextsAndStatus()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeAsync(folder, static kinds =>
        {
            kinds.AddBuiltIn<OriginProbePlugin>();
            kinds.AddBuiltIn<HangingStatusPlugin>();
        });

        PluginRow probe = _Row(core, "Test.OriginProbe");
        PluginRow status = _Row(core, "Test.HangingStatus");

        await Assert.That(core.Commands.Catalog.TryGet("probe.run", out _)).IsTrue();
        await Assert.That(core.Texts.Get<ProbeTexts>("en").Title).IsEqualTo("Probe");
        await Assert.That(probe.Contributions).IsEquivalentTo([new ContributionCount("command", 1), new ContributionCount("texts",
            1)]);
        await Assert.That(status.Contributions).IsEquivalentTo([new ContributionCount("status", 2)]);
    }

    [Test]
    public async Task CommandsRunWithOriginPlugin()
    {
        using TempFolder folder = new();
        List<CommandOrigin> origins = [];
        await using CoreComposition core = await _ComposeAsync(folder, static kinds => kinds
            .AddBuiltIn<OriginProbePlugin>(), origins);

        JsonCommandAnswer run = await core.Commands.Run("probe.run", origin: CommandOrigin.Ui);

        await Assert.That(run.Ok).IsTrue();
        await Assert.That(origins).IsEquivalentTo([CommandOrigin.Plugin]);
    }

    [Test]
    public async Task CommandIsPluginOwnedByUniqueNameNotByOwnerText()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeAsync(folder, static kinds =>
        {
            kinds.AddBuiltIn<SameUiNameAPlugin>();
            kinds.AddBuiltIn<SameUiNameBPlugin>();
        });

        core.Parts.Runtime.Containment.MarkDisabled("Test.SameA", "a test disabled it");
        JsonCommandAnswer a = await core.Commands.Run("same.a");
        JsonCommandAnswer b = await core.Commands.Run("same.b");

        await Assert.That(Expect.Error(a).Message).IsEqualTo("plugin Same Name is disabled: a test disabled it");
        await Assert.That(b.Ok).IsTrue();
        await Assert.That(_Row(core, "Test.SameA").State).IsEqualTo(PluginState.Failed);
        await Assert.That(_Row(core, "Test.SameB").State).IsEqualTo(PluginState.Loaded);
    }

    [Test]
    public async Task StatusFieldIsAPluginField()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _ComposeAsync(folder, static kinds => kinds
            .AddBuiltIn<ThrowingCommandPlugin>());
        core.Parts.Runtime.Containment.MarkDisabled("Test.ThrowingCommand", "a test disabled it");

        JsonCommandAnswer status = await core.Commands.Run("app.status");

        // A plugin field of a disabled plugin is left out; a base field would stay.
        await Assert.That(status.ResultJson).DoesNotContain("throwing.status");
        await Assert.That(status.ResultJson).Contains("licenses.state");
    }
}

/// <summary>The plugin host: rows before and after the load, the fault count, and the display name fallback.</summary>
[Category(
    "Slow")] // Slow by design: every test composes the whole core with a settings folder, a log file, and a plugin scan.
internal sealed class PluginHostTests
{
    [Test]
    public async Task RowsBeforeLoadFromScan()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path,
            static builder => TestComposition.WithTestKind(builder, static kinds => kinds.AddBuiltIn<PathsPlugin>()));

        PluginRow row = core.Plugins.Rows().Single();

        await Assert.That(row.Name).IsEqualTo("Test.Paths");
        await Assert.That(row.UiName).IsEqualTo("Paths plugin");
        await Assert.That(row.State).IsEqualTo(PluginState.Waiting);
        await Assert.That(row.Contributions.Count).IsEqualTo(0);
        await Assert.That(row.LoadTime).IsNull();
        await Assert.That(core.Plugins.AllSettled).IsFalse();
    }

    [Test]
    public async Task RowsAfterLoadCountContributions()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path,
            static builder => TestComposition.WithTestKind(builder, static kinds => kinds
                .AddBuiltIn<ThrowingCommandPlugin>()));

        await TestComposition.AcceptAndLoadAsync(core);

        PluginRow row = core.Plugins.Rows().Single();
        await Assert.That(row.State).IsEqualTo(PluginState.Loaded);
        await Assert.That(row.Contributions).IsEquivalentTo([new ContributionCount("command", 3), new ContributionCount("status",
            1)]);
        await Assert.That(row.LoadTime).IsNotNull();
        await Assert.That(core.Plugins.AllSettled).IsTrue();
    }

    [Test]
    public async Task FaultCountChangeRaisesChanged()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path,
            static builder => TestComposition.WithTestKind(builder, static kinds => kinds
                .AddBuiltIn<ThrowingCommandPlugin>()));
        await TestComposition.AcceptAndLoadAsync(core);
        int changed = 0;
        core.Plugins.Changed += (_, _) => Interlocked.Increment(ref changed);

        _ = await core.Commands.Run("throwing.fail");

        await Assert.That(Volatile.Read(ref changed)).IsGreaterThanOrEqualTo(1);
        await Assert.That(core.Plugins.Rows().Single().Faults).IsEqualTo(1);
    }

    [Test]
    public async Task UiNameOfFallsBackToTheName()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path,
            static builder => TestComposition.WithTestKind(builder, static kinds => kinds.AddBuiltIn<PathsPlugin>()));

        await Assert.That(core.Plugins.UiNameOf("Test.Paths")).IsEqualTo("Paths plugin");
        await Assert.That(core.Plugins.UiNameOf("Test.Unknown")).IsEqualTo("Test.Unknown");
        await Assert.That(core.Plugins.TryGetDisabled("Test.Paths", out _)).IsFalse();
    }
}

/// <summary>The composition: <c>--accept-licenses</c>, shutdown, and the order of the parts.</summary>
[Category(
    "Slow")] // Slow by design: every test composes the whole core with a settings folder, a log file, and a plugin scan.
internal sealed class CoreCompositionTests
{
    [Test]
    public async Task AcceptLicensesOptionAcceptsAtStart()
    {
        using TempFolder probe = new();
        string hash;
        await using (CoreComposition first = await TestComposition.BuildAsync(probe.Path))
        {
            hash = first.Licenses.Hash;
        }

        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path, acceptHash: hash);

        await Assert.That(core.Licenses.State).IsEqualTo(LicenseGateState.Accepted);
    }

    [Test]
    public async Task WrongAcceptLicensesOptionExitsOne()
    {
        using TempFolder folder = new();

        CoreStartResult start = await TestComposition.StartAsync(folder.Path, acceptHash: new string('0', 64));

        await Assert.That(start.Composition).IsNull();
        await Assert.That(start.ExitCode).IsEqualTo(1);
        await Assert.That(start.Problem).StartsWith(Invariant($"--accept-licenses {new string('0', 64)}: The hash sha256 "));
        await Assert.That(start.Problem).Contains("read them with license show and accept that hash.");
    }

    [Test]
    public async Task DisposeAnswersQueuedCommands()
    {
        using TempFolder folder = new();
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        CommandDefinition<NoParameters, Done> slow = new("sample.slow", "Waits.", CommandKind.Change);
        CoreComposition core = await TestComposition.BuildAsync(folder.Path, builder => builder.Commands.Add(slow,
            async (_, _) =>
        {
            started.SetResult();
            await release.Task;
            return CommandResult.Ok<Done>(new());
        }, "Sample Application"));
        _ = await core.Licenses.AcceptAsync(core.Licenses.Hash, CommandOrigin.Ui);
        Task<JsonCommandAnswer> running = core.Commands.Run("sample.slow");
        await started.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Task<JsonCommandAnswer> queued = core.Commands.Run("sample.slow");

        ValueTask dispose = core.DisposeAsync();
        JsonCommandAnswer queuedAnswer = await queued.WaitAsync(TimeSpan.FromSeconds(30));
        release.SetResult();
        await dispose;
        _ = await running.WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(Expect.Error(queuedAnswer).Message).IsEqualTo("The application is shutting down; the command did not run.");
    }

    [Test]
    public async Task StartingThePluginsTwiceIsRefused()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path,
            static builder => TestComposition.WithTestKind(builder, static kinds => kinds.AddBuiltIn<PathsPlugin>()));
        await TestComposition.AcceptAndLoadAsync(core);

        await Assert.That(async () => await core.StartPluginsWhenAcceptedAsync(CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(core.Plugins.Rows().Single().State).IsEqualTo(PluginState.Loaded);
    }

    [Test]
    public async Task ContainmentIsBuiltBeforeAnyBuilder()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path,
            static builder => TestComposition.WithTestKind(builder, static kinds => kinds
                .AddBuiltIn<ThrowingCommandPlugin>()));

        // The containment exists before the load creates the first builder, and the host already uses it.
        PluginContainment containment = core.Parts.Runtime.Containment;
        await Assert.That(core.Plugins.Guard).IsSameReferenceAs(containment.Guard);
        await TestComposition.AcceptAndLoadAsync(core);
        await Assert.That(core.Plugins.Rows().Single().State).IsEqualTo(PluginState.Loaded);
    }
}
