// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BuiltInPlugins;

/// <summary>
/// Registers the capture file sources: Vector BLF, PCAPNG, legacy PCAP, and Vector ASC. Stateless; thread-safe.
/// </summary>
[PluginEntry("NetworkInspector.FileSources", "File sources", "Reads Vector BLF, PCAPNG, legacy PCAP, and Vector ASC capture files.")]
public sealed class FileSourcesPlugin : IPlugin
{
    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddSource(BlfSourceRegistration.Create());
        builder.AddSource(PcapngSourceRegistration.Create());
        builder.AddSource(PcapSourceRegistration.Create());
        builder.AddSource(AscSourceRegistration.Create());
        builder.AddSettings(Core.Settings.SettingScope.Profile, static settings =>
        {
            foreach (IReadOnlyList<LimitDefinition> group in new[] { SourcesLimits.Asc, SourcesLimits.Blf, SourcesLimits
                .Cache, SourcesLimits.Pcapng })
            {
                foreach (LimitDefinition definition in group)
                {
                    settings.RegisterLimit(definition);
                }
            }
        });
    }
}
