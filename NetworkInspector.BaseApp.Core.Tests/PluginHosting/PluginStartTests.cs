// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.PluginHosting;

/// <summary>The plugin start and stop of a composition: the loading state, a failed start, and the stop
/// order.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core and loads plugins.
[NotInParallel("PluginLifecycle")]
public sealed class PluginStartTests
{
    #region Helpers

    /// <summary>Composes the core with the test kind and the given built-ins.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="plugins">Adds the built-ins.</param>
    /// <returns>The composition.</returns>
    internal static ValueTask<CoreComposition> ComposeAsync(string folder, Action<PluginKindRegistry> plugins) =>
        TestComposition.BuildAsync(folder, builder => TestComposition.WithTestKind(builder, plugins));

    /// <summary>Waits until the plugin rows satisfy a condition, re-checked on every change of the host.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="condition">The condition.</param>
    /// <returns>A task that completes when the condition holds (fails after 30 s).</returns>
    internal static async Task WaitUntil(CoreComposition core, Func<IReadOnlyList<PluginRow>, bool> condition)
    {
        TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void Check(object? sender, EventArgs args)
        {
            if (condition(core.Plugins.Rows()))
            {
                _ = reached.TrySetResult();
            }
        }

        core.Plugins.Changed += Check;
        try
        {
            Check(null, EventArgs.Empty);
            await reached.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }
        finally
        {
            core.Plugins.Changed -= Check;
        }
    }

    /// <summary>The row of a plugin by unique name.</summary>
    /// <param name="rows">The rows.</param>
    /// <param name="name">The unique name.</param>
    /// <returns>The row.</returns>
    private static PluginRow _Row(IReadOnlyList<PluginRow> rows, string name) => rows.Single(row => row.Name == name);

    #endregion

    #region Cards

    [Test, Property("Card", "TEST-APP-START-EARLY-FAILED")]
    public async Task LoadingStateEndsAfterEveryPluginSettled()
    {
        using TempFolder folder = new();
        StartGatedPlugin.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using CoreComposition core = await ComposeAsync(folder.Path, static kinds =>
        {
            kinds.AddBuiltIn<StartFailsPlugin>();
            kinds.AddBuiltIn<StartGatedPlugin>();
        });
        CommandResult<LicenseAcceptResult> accepted = await core.Licenses.AcceptAsync(core.Licenses.Hash, CommandOrigin
            .Ui);
        await Assert.That(accepted.IsOk).IsTrue();
        Task start = core.StartPluginsWhenAcceptedAsync(CancellationToken.None).AsTask();
        try
        {
            // The failed start does not end the loading state: the gated plugin is still starting.
            await WaitUntil(core, static rows => rows.Any(row => row.Name == "Test.StartFails" && row.State == PluginState.Failed));
            IReadOnlyList<PluginRow> loading = core.Plugins.Rows();
            await Assert.That(_Row(loading, "Test.StartGated").State).IsEqualTo(PluginState.Starting);
            await Assert.That(core.Plugins.AllSettled).IsFalse();
        }
        finally
        {
            _ = StartGatedPlugin.Gate.TrySetResult();
        }

        await start.WaitAsync(TimeSpan.FromSeconds(30));
        await Assert.That(core.Plugins.AllSettled).IsTrue();
        IReadOnlyList<PluginRow> settled = core.Plugins.Rows();
        await Assert.That(_Row(settled, "Test.StartGated").State).IsEqualTo(PluginState.Loaded);
        await Assert.That(_Row(settled, "Test.StartFails").State).IsEqualTo(PluginState.Failed);
        MessageEntry[] errors = [.. core.Messages.Read().Where(static entry => entry.Type == MessageType.Error && entry
            .Source == "plugin Start Fails Plugin")];
        await Assert.That(errors.Length).IsGreaterThanOrEqualTo(1);
    }

    #endregion

    #region Code tests

    [Test]
    public async Task StopRunsInReverseOrderAtDispose()
    {
        using TempFolder folder = new();
        LifecycleLog.Clear();
        CoreComposition core = await ComposeAsync(folder.Path, static kinds =>
        {
            kinds.AddBuiltIn<LifecycleAPlugin>();
            kinds.AddBuiltIn<LifecycleBPlugin>();
        });
        await TestComposition.AcceptAndLoadAsync(core);
        await core.DisposeAsync();
        await Assert.That(LifecycleLog.Lines).IsEquivalentTo(["start A", "start B", "stop B (stopping)", "stop A (stopping)"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task FailedStartDisablesTheContributionsOfThatPlugin()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await ComposeAsync(folder.Path, static kinds =>
        {
            kinds.AddBuiltIn<StartFailsPlugin>();
            kinds.AddBuiltIn<ThrowingCommandPlugin>();
        });
        await TestComposition.AcceptAndLoadAsync(core);
        await Assert.That(_Row(core.Plugins.Rows(), "Test.StartFails").State).IsEqualTo(PluginState.Failed);
        CommandError ping = Expect.Error(await core.Commands.Run("startfails.ping"));
        await Assert.That(ping.Code).IsEqualTo(CommandErrorCode.Failed);
        await Assert.That(ping.Message).StartsWith("plugin Start Fails Plugin is disabled: ");
        await Assert.That((await core.Commands.Run("throwing.ok")).Ok).IsTrue();
    }

    [Test]
    public async Task PluginSettingsJoinTheProfileAndAClashRefusesTheCommit()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await ComposeAsync(folder.Path, static kinds =>
        {
            kinds.AddBuiltIn<SettingsPlugin>();
            kinds.AddBuiltIn<SettingsClashPlugin>();
        });
        await TestComposition.AcceptAndLoadAsync(core);
        SettingRow level = SampleSettings.Row(core, SettingScopeId.Profile, SettingsPlugin.LevelKey);
        await Assert.That(level.Owner).IsEqualTo("Settings Plugin");
        await Assert.That(level.GroupUiName).IsEqualTo("Settings Plugin");
        PluginRow clash = _Row(core.Plugins.Rows(), "Test.SettingsClash");
        await Assert.That(clash.State).IsEqualTo(PluginState.Failed);
        await Assert.That(clash.Reason).Contains("ui.theme");

        // A new profile runs the plugin's declaration again.
        await Assert.That(core.Profiles.TryCreate("work", null, out _)).IsTrue();
        await Assert.That(core.Profiles.TrySwitch("work", out _)).IsTrue();
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, SettingsPlugin.LevelKey).ValueText)
            .IsEqualTo("1");
    }

    #endregion
}
