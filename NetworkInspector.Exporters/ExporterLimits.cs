// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters;

/// <summary>
/// Exporter trust-boundary limit catalog and optional live limit bundle shared across an export.
/// <para>
/// Precedence for every limit is uniform: an explicit builder value overrides a bound live <see cref="Limit"/>, which
/// overrides the catalog default. <see cref="LimitValue.Off"/> is distinct from <c>0</c> and strictly disables the
/// bound without falling back to any default.
/// </para>
/// </summary>
public sealed class ExporterLimits
{
    #region Defaults and ceilings

    /// <summary>Default packets accumulated per batch (50,000).</summary>
    public const int DefaultMaxPacketsPerBatch = 50_000;

    /// <summary>Default estimated bytes accumulated per batch (16 MiB).</summary>
    public const long DefaultMaxBatchSize = 16L * 1024 * 1024;

    /// <summary>Hard upper bound for estimated bytes per batch (1 GiB).</summary>
    public const long MaxBatchSizeCeiling = 1L * 1024 * 1024 * 1024;

    /// <summary>Default inclusive maximum nesting depth exported by hierarchy formats (16).</summary>
    public const int DefaultNestingDepth = 16;

    /// <summary>Hard upper bound for hierarchy nesting depth (1,024).</summary>
    public const int MaxNestingDepthCeiling = 1_024;

    /// <summary>Default maximum text length in UTF-16 code units for human-readable text export (256).</summary>
    public const int DefaultMaxTextLength = 256;

    /// <summary>Hard upper bound for maximum text length (16,777,216).</summary>
    public const int MaxTextLengthCeiling = 16_777_216;

    /// <summary>Minimum uncompressed BLF log container size (64 KiB).</summary>
    public const long MinBlfMaxContainerSize = 64L * 1024;

    /// <summary>Default uncompressed BLF log container size (10 MiB).</summary>
    public const long DefaultBlfMaxContainerSize = 10L * 1024 * 1024;

    /// <summary>Hard upper bound for uncompressed BLF log container size (64 MiB).</summary>
    public const long MaxBlfMaxContainerSize = 64L * 1024 * 1024;

    /// <summary>Default PCAPNG snap length in bytes (128 MiB, aligned with <c>pcapng.maxBlockSize</c>).</summary>
    public const long DefaultPcapngSnapLength = 128L * 1024 * 1024;

    /// <summary>Hard upper bound for PCAPNG snap length in bytes (2,147,483,612 B = max EPB payload).</summary>
    public const long MaxPcapngSnapLength = 2_147_483_612L;

    #endregion

    #region Catalog definitions

    /// <summary>
    /// Maximum packets buffered per batch before flushing (default 50,000, range 1–2,147,483,647, off allowed).
    /// </summary>
    public static LimitDefinition BatchPackets { get; } = new(
        "export.maxBatchPackets",
        LimitUnits.Count,
        DefaultMaxPacketsPerBatch,
        1,
        int.MaxValue,
        new LimitTexts(
            "Packets per export batch",
            "Flushes a pending batch once it holds 50,000 packets (default) or the configured count.",
            "Buffered rows stay in memory until written; background mode holds up to 2 batches at once.",
            "Prevents batch memory exhaustion across PBF, Parquet, and DuckDB exports.",
            "Lowering to 5,000 reduces peak RAM at the cost of more frequent block or row-group writes.",
            "Raising to 200,000 creates larger blocks and row groups while increasing RAM per batch.",
            "Only the batch byte ceiling or wire block ceiling flushes pending packets."));

    /// <summary>
    /// Maximum estimated bytes buffered per batch before flushing (default 16 MiB, range 1 B–1 GiB, off allowed).
    /// </summary>
    public static LimitDefinition BatchBytes { get; } = new(
        "export.maxBatchSize",
        LimitUnits.Bytes,
        DefaultMaxBatchSize,
        1,
        MaxBatchSizeCeiling,
        new LimitTexts(
            "Estimated bytes per export batch",
            "Flushes a pending batch once its memory estimate reaches 16 MiB (default) or the configured size.",
            "Large packets can consume megabytes each; background mode holds up to 2 batches simultaneously.",
            "Bounds pending batch RAM and stays within single-array buffer limits (up to 1 GiB).",
            "Lowering to 4 MiB keeps RAM tight and produces smaller blocks or row groups.",
            "Raising to 128 MiB improves compression ratios while holding more memory per batch.",
            "Only the packet count ceiling or wire block ceiling flushes pending batches."));

    /// <summary>
    /// Inclusive maximum field nesting depth exported by hierarchy formats (default 16, range 1–1,024, off allowed).
    /// </summary>
    public static LimitDefinition NestingDepth { get; } = new(
        "export.maxNestingDepth",
        LimitUnits.Count,
        DefaultNestingDepth,
        1,
        MaxNestingDepthCeiling,
        new LimitTexts(
            "Export field nesting depth",
            "Exports nested fields up to depth 16 (default; depth 1 is top-level fields) and omits deeper subtrees.",
            "Deep protocol trees multiply work and output size across PBF Standard, JSON, Text, CSV, and Columnar.",
            "Prevents deep-tree denial of service while keeping iterative traversal bounded.",
            "Lowering to 4 omits deeply nested subtrees and shrinks hierarchical outputs.",
            "Raising to 64 exports deeper protocol encapsulations with higher CPU and memory use.",
            "All nested field depths are exported iteratively without truncation."));

    /// <summary>
    /// Maximum UTF-16 code units per rendered value in text export (default 256, range 1–16,777,216, off allowed).
    /// </summary>
    public static LimitDefinition MaxTextLength { get; } = new(
        "export.maxTextLength",
        LimitUnits.Count,
        DefaultMaxTextLength,
        1,
        MaxTextLengthCeiling,
        new LimitTexts(
            "Maximum text export value length",
            "Truncates rendered values and byte hex strings in text export after 256 characters (default).",
            "Unbounded payloads or strings can flood terminal output and single-line buffers.",
            "Prevents giant-string output floods and memory spikes during human-readable text export.",
            "Lowering to 64 keeps terminal lines compact by truncating longer values earlier.",
            "Raising to 4,096 prints longer strings and hex previews at the cost of larger text files.",
            "Values and byte hex strings are written in full without truncation."));

    /// <summary>
    /// Maximum uncompressed BLF container size in bytes (default 10 MiB, range 64 KiB–64 MiB, off disallowed).
    /// </summary>
    public static LimitDefinition BlfMaxContainerSize { get; } = new(
        "export.blfMaxContainerSize",
        LimitUnits.Bytes,
        DefaultBlfMaxContainerSize,
        MinBlfMaxContainerSize,
        MaxBlfMaxContainerSize,
        new LimitTexts(
            "BLF uncompressed container size",
            "Flushes a BLF log container once uncompressed objects reach 10 MiB (default; range 64 KiB to 64 MiB).",
            "Each container rents a compression buffer up to the configured ceiling.",
            "Bounds rented zlib compression buffer memory to at most 64 MiB.",
            "Lowering to 1 MiB reduces rented memory and produces more seekable BLF containers.",
            "Raising to 32 MiB improves zlib compression ratio while renting a larger buffer.",
            "Cannot be switched off because BLF containers require a bounded compression buffer."),
        allowOff: false);

    /// <summary>
    /// Maximum captured bytes per PCAPNG frame (default 128 MiB, range 1 B–2,147,483,612 B, off allowed).
    /// </summary>
    public static LimitDefinition PcapngSnapLength { get; } = new(
        "export.pcapngSnapLength",
        LimitUnits.Bytes,
        DefaultPcapngSnapLength,
        1,
        MaxPcapngSnapLength,
        new LimitTexts(
            "PCAPNG frame snap length",
            "Truncates PCAPNG frame payloads longer than 128 MiB (default) while recording the original length.",
            "Each Interface Description Block writes the snap length and bounds per-frame payload bytes.",
            "Prevents oversized frames from inflating captures while matching pcapng.maxBlockSize (128 MiB).",
            "Lowering to 262,144 B (256 KiB) trims jumbo frames and reduces capture disk size.",
            "Raising to 512 MiB preserves unusually large frames up to the 2,147,483,612 B EPB ceiling.",
            "Writes IDB snaplen 0 so frames are exported untruncated up to the EPB block ceiling."));

    /// <summary>All six trust-boundary limit definitions owned by the exporters.</summary>
    public static IReadOnlyList<LimitDefinition> All { get; } = Array.AsReadOnly([
        BatchPackets,
        BatchBytes,
        NestingDepth,
        MaxTextLength,
        BlfMaxContainerSize,
        PcapngSnapLength,
    ]);

    #endregion

    #region Live limit bundle

    /// <summary>Optional live holder for <see cref="BatchPackets"/>.</summary>
    public Limit? Packets { get; }

    /// <summary>Optional live holder for <see cref="BatchBytes"/>.</summary>
    public Limit? Bytes { get; }

    /// <summary>Optional live holder for <see cref="NestingDepth"/>.</summary>
    public Limit? Depth { get; }

    /// <summary>Optional live holder for <see cref="MaxTextLength"/>.</summary>
    public Limit? TextLength { get; }

    /// <summary>Optional live holder for <see cref="BlfMaxContainerSize"/>.</summary>
    public Limit? BlfContainerSize { get; }

    /// <summary>Optional live holder for <see cref="PcapngSnapLength"/>.</summary>
    public Limit? SnapLength { get; }

    /// <summary>
    /// Creates a live exporter limit bundle. Omitted settings defer to explicit builder options or catalog defaults.
    /// </summary>
    /// <param name="packets">Live holder for <see cref="BatchPackets"/>.</param>
    /// <param name="bytes">Live holder for <see cref="BatchBytes"/>.</param>
    /// <param name="depth">Live holder for <see cref="NestingDepth"/>.</param>
    /// <param name="textLength">Live holder for <see cref="MaxTextLength"/>.</param>
    /// <param name="blfContainerSize">Live holder for <see cref="BlfMaxContainerSize"/>.</param>
    /// <param name="pcapngSnapLength">Live holder for <see cref="PcapngSnapLength"/>.</param>
    /// <exception cref="ArgumentException">
    /// Any supplied <see cref="Limit"/> belongs to a different definition.
    /// </exception>
    public ExporterLimits(
        Limit? packets = null,
        Limit? bytes = null,
        Limit? depth = null,
        Limit? textLength = null,
        Limit? blfContainerSize = null,
        Limit? pcapngSnapLength = null)
    {
        Packets = _Validate(packets, BatchPackets);
        Bytes = _Validate(bytes, BatchBytes);
        Depth = _Validate(depth, NestingDepth);
        TextLength = _Validate(textLength, MaxTextLength);
        BlfContainerSize = _Validate(blfContainerSize, BlfMaxContainerSize);
        SnapLength = _Validate(pcapngSnapLength, PcapngSnapLength);
    }

    /// <summary>
    /// Registers all six exporter limits in <paramref name="settings"/> idempotently. Existing keys are left untouched.
    /// </summary>
    /// <param name="settings">Target settings manager.</param>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> is <see langword="null"/>.</exception>
    public static void Register(SettingsManager settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        SettingsRegistrar registrar = new(settings);
        foreach (LimitDefinition definition in All)
        {
            if (!settings.TryGetSetting(definition.Key, out _))
            {
                registrar.RegisterLimit(definition);
            }
        }
    }

    /// <summary>
    /// Resolves the effective <see cref="LimitValue"/> with uniform precedence:
    /// <paramref name="explicitValue"/> &gt; <paramref name="live"/> &gt; <paramref name="definition"/> default.
    /// </summary>
    /// <param name="explicitValue">Explicit builder override, if any.</param>
    /// <param name="live">Optional live limit holder.</param>
    /// <param name="definition">Catalog definition supplying the default.</param>
    /// <returns>The effective limit value (preserving <see cref="LimitValue.Off"/>).</returns>
    internal static LimitValue Resolve(LimitValue? explicitValue, Limit? live, LimitDefinition definition)
    {
        if (explicitValue.HasValue)
        {
            return explicitValue.Value;
        }

        if (live is not null)
        {
            return live.Value;
        }

        return definition.DefaultValue;
    }

    /// <summary>
    /// Validates a builder-provided <see cref="LimitValue"/> against <paramref name="definition"/>.
    /// </summary>
    /// <param name="value">The value to validate.</param>
    /// <param name="definition">The owning catalog definition.</param>
    /// <param name="paramName">Caller parameter name for exceptions.</param>
    /// <returns>The validated <see cref="LimitValue"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The value is outside the hard range or off when disallowed.
    /// </exception>
    internal static LimitValue ValidateValue(LimitValue value, LimitDefinition definition, string paramName)
    {
        if (value.IsOff)
        {
            if (!definition.AllowOff)
            {
                throw new ArgumentOutOfRangeException(
                    paramName,
                    value,
                    Invariant($"Limit '{definition.Key}' cannot be switched off (range {definition.FormatRange()})."));
            }

            return value;
        }

        if (value.Value < definition.Minimum || value.Value > definition.Maximum)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                value,
                Invariant($"Limit '{definition.Key}' must be within {definition.FormatRange()}."));
        }

        return value;
    }

    /// <summary>Verifies that <paramref name="setting"/> matches <paramref name="expected"/>.</summary>
    /// <param name="setting">Optional live limit holder.</param>
    /// <param name="expected">Expected definition.</param>
    /// <returns><paramref name="setting"/> when valid.</returns>
    private static Limit? _Validate(Limit? setting, LimitDefinition expected)
    {
        if (setting is not null && setting.Definition != expected)
        {
            throw new ArgumentException(Invariant($"Expected limit {expected.Key}."), nameof(setting));
        }

        return setting;
    }

    #endregion
}
