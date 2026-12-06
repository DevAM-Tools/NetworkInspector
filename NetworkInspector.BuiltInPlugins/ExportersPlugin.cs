// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BuiltInPlugins;

/// <summary>
/// Registers the nine export formats: three frame exporters (BLF, PCAPNG, ASC) and six packet exporters (CSV, JSON,
/// Text,
/// PBF, Parquet, DuckDB). Stateless; thread-safe.
/// </summary>
[PluginEntry("NetworkInspector.Exporters", "Exporters", "Writes frames as BLF, PCAPNG, or ASC and parsed packets as CSV, JSON, text, PBF, Parquet, or DuckDB.")]
public sealed class ExportersPlugin : IPlugin
{
    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddSettings(NetworkInspector.Core.Settings.SettingScope.Profile, static settings =>
        {
            foreach (LimitDefinition definition in ExporterLimits.All)
            {
                settings.RegisterLimit(definition);
            }
        });

        // Frame exporters first, then packet exporters; the order is the order the application lists the formats in.
        builder.AddFrameExporter(BlfExporterRegistration.Create());
        builder.AddFrameExporter(PcapngExporterRegistration.Create());
        builder.AddFrameExporter(AscExporterRegistration.Create());
        builder.AddPacketExporter(CsvExporterRegistration.Create());
        builder.AddPacketExporter(JsonExporterRegistration.Create());
        builder.AddPacketExporter(TextExporterRegistration.Create());
        builder.AddPacketExporter(PbfExporterRegistration.Create());
        builder.AddPacketExporter(ParquetExporterRegistration.Create());
        builder.AddPacketExporter(DuckDbExporterRegistration.Create());
    }
}
