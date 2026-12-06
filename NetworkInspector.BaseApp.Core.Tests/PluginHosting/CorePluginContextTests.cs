// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.PluginHosting;

/// <summary>The plugin context of the base: data folder, live profile view, and contained settings-applied
/// handlers.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core over a temporary settings folder.
public sealed class CorePluginContextTests
{
    #region Helpers

    /// <summary>A context of a plugin of this composition.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="name">The unique plugin name.</param>
    /// <returns>The context.</returns>
    private static CorePluginContext _Context(CoreComposition core, string name) => new(name, name, core.SettingsFolder,
        core.Parts.ApplicationSettings,
        core.Settings, core.Profiles, core.Parts.Runtime.Containment, core.Messages);

    /// <summary>Applies one profile change, which raises the settings service's Applied once.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="theme">The theme to apply.</param>
    /// <returns>A task that ends when the change is applied.</returns>
    private static async Task _ApplyThemeAsync(CoreComposition core, string theme)
    {
        _ = core.Settings.TrySetPending(SettingScopeId.Profile, BaseSettings.Theme, theme, out _);
        _ = await core.Settings.ApplyAsync(SettingScopeId.Profile);
    }

    #endregion

    [Test]
    public async Task DataFolderUsesStorageName()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        string parent = folder.Combine(BaseFolders.PluginsData);
        // A long name is mapped to a shorter storage name with a name file next to it.
        string[] names = ["Test.Context", "Test." + new string('x', StorageNames.MaxDirectLength + 10)];
        foreach (string name in names)
        {
            using CorePluginContext context = _Context(core, name);
            string storage = StorageNames.ToStorageName(name);
            await Assert.That(context.DataDirectory).IsEqualTo(Path.Combine(parent, storage));
            await Assert.That(Directory.Exists(context.DataDirectory)).IsTrue();
            if (name.Length > StorageNames.MaxDirectLength)
            {
                await Assert.That(StorageNames.IsMapped(storage)).IsTrue();
                await Assert.That(StorageNames.TryReadName(parent, storage, out string? read)
                    ? read
                    : null).IsEqualTo(name);
            }
        }
    }

    [Test]
    public async Task ProfileViewFollowsSwitch()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        using CorePluginContext context = _Context(core, "Test.Context");
        await Assert.That(core.Profiles.TryCreate("work", null, out _)).IsTrue();
        await Assert.That(core.Profiles.TrySwitch("work", out _)).IsTrue();
        await _ApplyThemeAsync(core, "light");
        await Assert.That(context.ProfileSettings.GetEnumSetting(BaseSettings.Theme)!.Value.Name).IsEqualTo("light");
        await Assert.That(core.Profiles.TrySwitch("default", out _)).IsTrue();
        await Assert.That(context.ProfileSettings.GetEnumSetting(BaseSettings.Theme)!.Value.Name).IsEqualTo("dark");
    }

    [Test]
    public async Task ThrowingSettingsAppliedHandlerGivesOneErrorAndTheNextRuns()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        using CorePluginContext throwing = _Context(core, "Test.Throws");
        using CorePluginContext counting = _Context(core, "Test.Counts");
        TaskCompletionSource faulted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource counted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        core.Parts.Runtime.Containment.FaultCounted += name =>
        {
            if (name == "Test.Throws")
            {
                _ = faulted.TrySetResult();
            }
        };
        throwing.SettingsApplied += static (_, _) => throw new InvalidOperationException("handler boom");
        counting.SettingsApplied += (_, _) => counted.TrySetResult();

        await _ApplyThemeAsync(core, "light");
        await Task.WhenAll(faulted.Task, counted.Task).WaitAsync(TimeSpan.FromSeconds(30));
        MessageEntry[] errors = [.. core.Messages.Read().Where(static entry => entry.Type == MessageType.Error && entry
            .Source == "plugin Test.Throws")];
        await Assert.That(errors.Length).IsEqualTo(1);
    }

    [Test]
    public async Task RemovedHandlerIsNotCalled()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        using CorePluginContext context = _Context(core, "Test.Context");
        int removedCalls = 0;
        EventHandler<SettingsAppliedEventArgs> removed = (_, _) => Interlocked.Increment(ref removedCalls);
        TaskCompletionSource called = new(TaskCreationOptions.RunContinuationsAsynchronously);
        context.SettingsApplied += removed;
        context.SettingsApplied -= removed;
        context.SettingsApplied += (_, _) => called.TrySetResult();

        await _ApplyThemeAsync(core, "light");
        await called.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await Assert.That(removedCalls).IsEqualTo(0);
    }

    [Test]
    public async Task ApplyReturnsWhileAHandlerBlocksOnAGate()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        using CorePluginContext context = _Context(core, "Test.Context");
        using ManualResetEventSlim gate = new(false);
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        context.SettingsApplied += (_, _) =>
        {
            _ = entered.TrySetResult();
            _ = gate.Wait(TimeSpan.FromMinutes(1));
        };
        try
        {
            // Apply returns although the handler holds its pool thread.
            await _ApplyThemeAsync(core, "light");
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await Assert.That(gate.IsSet).IsFalse();
            await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Theme).ValueText).IsEqualTo(
                "light");
        }
        finally
        {
            gate.Set();
        }
    }

    [Test]
    public async Task HandlerOfADisabledPluginIsNotCalled()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        using CorePluginContext disabled = _Context(core, "Test.Disabled");
        using CorePluginContext active = _Context(core, "Test.Active");
        core.Parts.Runtime.Containment.MarkDisabled("Test.Disabled", "the test disabled it");
        int disabledCalls = 0;
        TaskCompletionSource called = new(TaskCreationOptions.RunContinuationsAsynchronously);
        disabled.SettingsApplied += (_, _) => Interlocked.Increment(ref disabledCalls);
        active.SettingsApplied += (_, _) => called.TrySetResult();

        await _ApplyThemeAsync(core, "light");
        await called.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await Assert.That(disabledCalls).IsEqualTo(0);
    }
}
