// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.TestPlugins.Burst;

/// <summary>A test plugin that acts at start: eight threads each emit the Warning <c>Disk slow</c> 125 times, so the
/// message list
/// shows one row counted 1,000. Its own assembly: it acts at start, so it cannot sit in the passive test plugin
/// assembly.</summary>
[PluginEntry("testplugins.burst", "Burst Plugin", "Emits one Warning 1,000 times from eight threads at start.")]
public sealed class BurstPlugin : ISamplePlugin
{
    /// <summary>Where the messages go, set at configure.</summary>
    private IMessageSink? _Messages;

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        _Messages = builder.Messages;
    }

    /// <inheritdoc/>
    public async ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        IMessageSink messages = _Messages!; // Non-null: the host configures before it starts.
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (int i = 0; i < 125; i++)
            {
                messages.Emit(MessageType.Warning, "Burst Plugin", "Disk slow");
            }
        }, cancellationToken))).ConfigureAwait(false);
    }
}
