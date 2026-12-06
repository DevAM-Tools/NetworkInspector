// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.TestPlugins.SlowStart;

/// <summary>A test plugin whose start takes three seconds, so a test sees the loading screen name it while the shell
/// already shows.</summary>
[PluginEntry("testplugins.slowstart", "Slow Start Plugin", "Its start takes three seconds.")]
public sealed class SlowStartPlugin : ISamplePlugin
{
    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder) => ArgumentNullException.ThrowIfNull(builder);

    /// <inheritdoc/>
    public async ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken) =>
        // Real time on purpose: the loading screen test watches a start that is still running.
        await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken).ConfigureAwait(false);
}
