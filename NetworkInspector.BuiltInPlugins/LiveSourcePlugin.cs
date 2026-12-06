// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BuiltInPlugins;

/// <summary>
/// Registers the <c>Live</c> network interface frame source and its profile limits (<see cref="LiveLimits.All"/>).
/// Stateless; thread-safe.
/// </summary>
[PluginEntry("NetworkInspector.LiveSource", "Live source", "Captures live network frames from local OS interfaces via Npcap or libpcap.")]
public sealed class LiveSourcePlugin : IPlugin
{
    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddSource(LiveSourceRegistration.Create());
        builder.AddSettings(Core.Settings.SettingScope.Profile, static settings =>
        {
            foreach (LimitDefinition definition in LiveLimits.All)
            {
                settings.RegisterLimit(definition);
            }
        });
    }
}
