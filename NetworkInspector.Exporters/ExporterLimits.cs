// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters;

/// <summary>Exporter limit definitions and optional live settings shared by both batches of an export.</summary>
public sealed class ExporterLimits
{
    internal const int DefaultNestingDepth = 16;

    /// <summary>Number of packets before a batch is submitted.</summary>
    public static LimitDefinition BatchPackets { get; } = new("export.maxBatchPackets", LimitUnits.Count,
        BatchLimits.DefaultPacketsPerBatch, 1, int.MaxValue, new LimitTexts("Packets per batch",
            "Submit a batch after this many packets.", "Each queued packet keeps its rows in memory.",
            "Bounds the number of buffered packets.", "More frequent writes.", "Larger batches use more memory.",
            "Only the size threshold triggers a flush."));

    /// <summary>Estimated retained bytes before a batch is submitted.</summary>
    public static LimitDefinition BatchBytes { get; } = new("export.maxBatchSize", LimitUnits.Bytes,
        BatchLimits.DefaultBytesPerBatch, 1, long.MaxValue, new LimitTexts("Bytes per batch",
            "Submit a batch after its memory estimate reaches this size.", "Packet sizes vary.",
            "Bounds memory used by pending batches.", "Smaller writes.", "More memory per batch.",
            "Only the packet threshold triggers a flush."));

    /// <summary>First excluded field depth for PBF Standard, with the top-level fields at depth one.</summary>
    public static LimitDefinition NestingDepth { get; } = new("export.maxNestingDepth", LimitUnits.Count,
        DefaultNestingDepth, 2, ushort.MaxValue, new LimitTexts("PBF nesting depth", "First field depth omitted from a standard block.",
            "Each nested message requires scratch space.", "Bounds nested message construction.",
            "More subtrees may be omitted.", "More nested data can be exported.", "All available depths are exported."));

    /// <summary>All limit definitions owned by the exporters.</summary>
    public static IReadOnlyList<LimitDefinition> All { get; } = Array.AsReadOnly([BatchPackets, BatchBytes,
        NestingDepth]);

    internal Limit? Packets { get; }
    internal Limit? Bytes { get; }
    internal Limit? Depth { get; }

    /// <summary>Uses the supplied live settings. Omitted settings use the numeric builder options or their
    /// defaults.</summary>
    /// <param name="packets">Live packet count limit.</param>
    /// <param name="bytes">Live batch size limit.</param>
    /// <param name="depth">Live standard block nesting limit.</param>
    public ExporterLimits(Limit? packets = null, Limit? bytes = null, Limit? depth = null)
    {
        Packets = _Validate(packets, BatchPackets);
        Bytes = _Validate(bytes, BatchBytes);
        Depth = _Validate(depth, NestingDepth);
    }

    private static Limit? _Validate(Limit? setting, LimitDefinition expected)
    {
        if (setting is not null && setting.Definition != expected)
        {
            throw new ArgumentException(Invariant($"Expected limit {expected.Key}."), nameof(setting));
        }
        return setting;
    }
}
