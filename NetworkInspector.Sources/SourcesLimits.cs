// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources;

/// <summary>Settings available for capture readers, grouped by source format.</summary>
public static class SourcesLimits
{
    /// <summary>Limits for Asc readers.</summary>
    public static IReadOnlyList<LimitDefinition> Asc { get; } = Array.AsReadOnly<LimitDefinition>([
        NetworkInspector.Sources.Asc.AscSource.MaxPreloadSizeLimit,
        NetworkInspector.Sources.Asc.AscSource.MaxLineLengthLimit,
        NetworkInspector.Sources.Asc.AscSource.MaxEthernetRecordSizeLimit,
        NetworkInspector.Sources.Asc.AscSource.MaxReportedSkipsLimit,
    ]);

    /// <summary>Limits for Pcapng readers.</summary>
    public static IReadOnlyList<LimitDefinition> Pcapng { get; } = Array.AsReadOnly<LimitDefinition>([
        NetworkInspector.Sources.Pcapng.PcapngSource.MaxPreloadSizeLimit,
        NetworkInspector.Sources.Pcapng.PcapngSource.MaxBlockSizeLimit,
        NetworkInspector.Sources.Pcapng.PcapngSource.MaxRecordSizeLimit,
        NetworkInspector.Sources.Pcapng.PcapngSource.MaxRecordSizeWithoutSnapLengthLimit,
        NetworkInspector.Sources.Pcapng.PcapngSource.MaxInterfacesLimit,
        NetworkInspector.Sources.Pcapng.PcapngSource.MaxReportedSkipsLimit,
    ]);

    /// <summary>Limits for Blf readers.</summary>
    public static IReadOnlyList<LimitDefinition> Blf { get; } = Array.AsReadOnly<LimitDefinition>([
        NetworkInspector.Sources.Blf.BlfSource.MaxPreloadSizeLimit,
        NetworkInspector.Sources.Blf.BlfSource.MaxContainerSizeLimit,
        NetworkInspector.Sources.Blf.BlfSource.ContainerCacheSizeLimit,
        NetworkInspector.Sources.Blf.BlfSource.MaxParallelDecompressionsLimit,
        NetworkInspector.Sources.Blf.BlfSource.MaxChannelNameLengthLimit,
        NetworkInspector.Sources.Blf.BlfSource.MaxReportedSkipsLimit,
    ]);

    /// <summary>Limits for tiered and disk-spilling <see cref="Cached.CachedFrameSource"/> instances.</summary>
    public static IReadOnlyList<LimitDefinition> Cache { get; } = Array.AsReadOnly<LimitDefinition>([
        NetworkInspector.Sources.Cached.CachedFrameSource.MaxSpillSizeLimit,
        NetworkInspector.Sources.Cached.CachedFrameSource.MemoryBudgetLimit,
    ]);

    /// <summary>All 18 limits declared across <c>NetworkInspector.Sources</c>.</summary>
    public static IReadOnlyList<LimitDefinition> All { get; } = Array.AsReadOnly<LimitDefinition>([
        .. Asc,
        .. Pcapng,
        .. Blf,
        .. Cache,
    ]);
}
