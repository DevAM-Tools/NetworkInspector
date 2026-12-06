// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// The containment of a plugin exception that cannot even be described (the description itself: PluginFailuresTests).
/// </summary>
internal sealed class PluginActivatorTests
{
    #region Containment

    [Test]
    public async Task AConfigureThatThrowsAnExceptionWithAHostileMessageFailsOnlyThatPlugin()
    {
        using LoaderHarness harness = new("activator-hostile");
        ScriptedPlugin hostile = new("Hostile.Configure", static _ => throw new HostileException());
        ScriptedPlugin healthy = new("Healthy.Configure", static _ => { });

        PluginLoadReport report = await harness.LoadAsync([], [hostile, healthy]);

        PluginRecord failed = report.Plugins.Single(static record => record.Identity.Name == "Hostile.Configure");
        await Assert.That(failed.State).IsEqualTo(PluginState.Failed);
        await Assert.That(failed.Reason).IsEqualTo("Configure (networkinspector) failed: HostileException: (the message could not be read)");
        await Assert.That(report.Plugins.Single(static record => record.Identity.Name == "Healthy.Configure").State).IsEqualTo(
            PluginState.Loaded);
    }

    [Test]
    public async Task AStartThatThrowsAnExceptionWithAHostileMessageFailsOnlyThatPlugin()
    {
        using LoaderHarness harness = new("activator-hostile-start");
        using LifecycleContexts contexts = new();
        PluginLoadReport loaded = await harness.LoadAsync([], [new HostileStartPlugin(), new LifePlugin("Life.After", [])]);

        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, contexts.For,
            TimeSpan.FromSeconds(5),
            LoaderHarness.Texts, CancellationToken.None);

        PluginRecord failed = started.Plugins.Single(static record => record.Identity.Name == "Hostile.Start");
        await Assert.That(failed.State).IsEqualTo(PluginState.Failed);
        await Assert.That(failed.Reason).IsEqualTo("StartAsync failed: HostileException: (the message could not be read)");
        await Assert.That(started.Plugins.Single(static record => record.Identity.Name == "Life.After").State).IsEqualTo(
            PluginState.Loaded);
    }

    // A plugin whose start throws the hostile exception.
    private sealed class HostileStartPlugin : INamedTestPlugin
    {
        public string Name => "Hostile.Start";

        public void Configure(IPluginBuilder builder)
        {
        }

        public ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken) =>
            throw new HostileException();
    }

    #endregion
}
