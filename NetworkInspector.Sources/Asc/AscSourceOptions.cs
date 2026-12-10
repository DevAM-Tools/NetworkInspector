// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Asc;

/// <summary>
/// Configuration options for <see cref="AscStreamSource"/> and <see cref="AscSource"/>.
/// <see cref="AscStreamSource"/> reads only <see cref="ErrorTolerance"/>, <see cref="TimestampTimeZone"/>,
/// <see cref="FrameSlabSize"/>, <see cref="LineLengthLimitValue"/> and <see cref="MaxEthernetRecordSize"/>; the other
/// options
/// (preload size, UI name) apply to <see cref="AscSource"/> alone.
/// Immutable after construction (init-only properties), so one instance can be shared by several sources.
/// </summary>
/// <remarks>
/// Every trust-boundary bound is a <see cref="LimitValue"/> of a limit that <see cref="AscSource"/> declares (its
/// <c>…Limit</c> properties); the default is the default of the declaration, an <c>init</c> accessor refuses a value
/// outside its
/// range, and <c>0</c> never means off. Live holders are sampled by the reader at its decisions.
/// </remarks>
/// <seealso cref="AscSource"/>
public sealed class AscSourceOptions : IFileSourceOptions
{
    private readonly Limit? _LiveMaxPreloadSize;
    private readonly Limit? _LiveLineLengthLimitValue;
    private readonly Limit? _LiveMaxEthernetRecordSize;
    private readonly Limit? _LiveMaxReportedSkips;

    private readonly bool _HasExplicitMaxPreloadSize;
    private readonly bool _HasExplicitLineLengthLimitValue;
    private readonly bool _HasExplicitMaxEthernetRecordSize;
    private readonly bool _HasExplicitMaxReportedSkips;

    /// <summary>Binds the reader to live limits. A missing holder uses the value configured on these options.</summary>
    public Func<LimitDefinition, Limit?> LiveLimits
    {
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _LiveMaxPreloadSize = value(AscSource.MaxPreloadSizeLimit);
            _LiveLineLengthLimitValue = value(AscSource.MaxLineLengthLimit);
            _LiveMaxEthernetRecordSize = value(AscSource.MaxEthernetRecordSizeLimit);
            _LiveMaxReportedSkips = value(AscSource.MaxReportedSkipsLimit);
        }
    }

    /// <summary>Default preload budget in bytes, shared by file sources.</summary>
    public static long DefaultPreloadBudget => PreloadDecision.DefaultMaxPreloadSize;

    #region Constants

    /// <summary>
    /// Buffer size used by the disk-based backend when reading ASC lines
    /// for files that exceed <see cref="MaxPreloadSize"/>: 4 MiB. Also the read buffer of
    /// <see cref="AscStreamSource"/>.
    /// One buffer per source, allocated once (large object heap); it only sets how many bytes each read call fetches,
    /// not
    /// how much of the file is held, and no line bound depends on it (<see cref="LineLengthLimitValue"/> is the bound).
    /// </summary>
    /// <remarks>Tuning value, not a limit: results are identical for every buffer size.</remarks>
    public const int MaxLineLength = 64 * 1024;

    /// <summary>Read-ahead buffer size for disk and stream sources.</summary>
    public const int DiskReadBufferSize = 4 * 1024 * 1024;

    #endregion

    #region Properties

    /// <summary>
    /// ASC files are always fully scanned at open time to build the frame index.
    /// This property is part of <see cref="IFileSourceOptions"/> for interface uniformity
    /// and always returns <see cref="ScanMode.Full"/>.
    /// </summary>
    public ScanMode ScanMode { get; } = ScanMode.Full;

    /// <summary>Legacy preload budget. Null disables preloading.</summary>
    public long? PreloadBudget
    {
        get => MaxPreloadSize.IsOff
            ? long.MaxValue
            : MaxPreloadSize.Ceiling == 0
                ? null
                : MaxPreloadSize.Ceiling;
        init
        {
            if (value.HasValue)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(value.Value);
            }

            _MaxPreloadSize = LimitValue.Of(Math.Min(value ?? 0, Array.MaxLength));
            _HasExplicitMaxPreloadSize = true;
        }
    }

    private readonly LimitValue _MaxPreloadSize = AscSource.MaxPreloadSizeLimit.DefaultValue;

    /// <summary>
    /// The largest file in bytes that is read into memory as one array for zero-seek random access (limit
    /// <see cref="AscSource.MaxPreloadSizeLimit"/>, <c>asc.maxPreloadSize</c>, default 256 MiB). A larger file uses the
    /// disk backend: only line byte offsets are stored in the index, and each line is re-read from disk when a frame is
    /// requested. A file larger than one .NET array can hold (<see cref="Array.MaxLength"/>) always uses the disk
    /// backend,
    /// whatever the value. <c>0</c> disables preloading; <see cref="LimitValue.Off"/> preloads every file that
    /// fits one array.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside the range of the limit.</exception>
    public LimitValue MaxPreloadSize
    {
        get => _HasExplicitMaxPreloadSize
            ? _MaxPreloadSize
            : _LiveMaxPreloadSize?.Value
                ?? _MaxPreloadSize;
        init
        {
            _MaxPreloadSize = LimitOptionValue.Check(AscSource.MaxPreloadSizeLimit, value, nameof(MaxPreloadSize));
            _HasExplicitMaxPreloadSize = true;
        }
    }

    /// <summary>
    /// UI display name for this source.
    /// If null, the file name is used.
    /// </summary>
    public string? UiName
    {
        get; init;
    }

    /// <summary>
    /// Error tolerance mode for frame reading.
    /// Default: <see cref="ErrorToleranceMode.Tolerant"/> (skip errors and continue).
    /// </summary>
    public ErrorToleranceMode ErrorTolerance { get; init; } = ErrorToleranceMode.Tolerant;

    /// <summary>
    /// Timezone in which the ASC <c>date</c> header field is interpreted.
    /// <para>
    /// Vector ASC writes a free-form local-time date string with no timezone marker, so
    /// the same file produces different absolute timestamps depending on the host
    /// timezone unless the caller pins the interpretation explicitly.
    /// </para>
    /// <para>
    /// Default: <see cref="TimeZoneInfo.Utc"/> — produces deterministic, machine-independent
    /// timestamps. Set to <see cref="TimeZoneInfo.Local"/> for Vector-compatible behaviour,
    /// or to a fixed <see cref="TimeZoneInfo"/> if the capture's source timezone is known.
    /// </para>
    /// </summary>
    public TimeZoneInfo TimestampTimeZone { get; init; } = TimeZoneInfo.Utc;

    /// <summary>
    /// Slab size in bytes for the frame buffers of sequential reads (<c>NextFrame</c> of <see cref="AscSource"/> and
    /// <see cref="AscStreamSource"/>). 0 (default) allocates one array per frame. Values from 1 024 to 16 777 216 group
    /// consecutive frames into shared slabs: fewer GC objects, but a consumer that keeps one frame alive keeps its
    /// whole
    /// slab alive. Frames above a quarter of the slab get their own array. CAN XL and FlexRay frames, and
    /// <see cref="AscSource.FrameById"/>, always use one array per frame.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is neither 0 nor in 1 024 … 16 777 216.</exception>
    public int FrameSlabSize
    {
        get => _FrameSlabSize;
        init => _FrameSlabSize = FrameSlabAllocator.ValidateOption(value);
    }

    /// <summary>Backing field of <see cref="FrameSlabSize"/>; validated by the <c>init</c> accessor.</summary>
    private readonly int _FrameSlabSize;

    #endregion

    #region Limits

    /// <summary>Backing field of <see cref="LineLengthLimitValue"/>; validated by the <c>init</c> accessor.</summary>
    private readonly LimitValue _LineLengthLimitValue = AscSource.MaxLineLengthLimit.DefaultValue;

    /// <summary>
    /// The longest line in bytes, without its line end (limit <see cref="AscSource.MaxLineLengthLimit"/>,
    /// <c>asc.maxLineLength</c>, default 64 KiB, range 8 KiB to 64 MiB). It applies to every line, header lines
    /// included,
    /// wherever the line lies in the read chunks: a longer line is skipped and reported with the hit sentence (Strict
    /// stops the
    /// read), and the buffer that joins a line split across two chunks grows only up to it. Used by both readers.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside the range of the limit.</exception>
    public LimitValue LineLengthLimitValue
    {
        get => _HasExplicitLineLengthLimitValue
            ? _LineLengthLimitValue
            : _LiveLineLengthLimitValue?.Value
                ?? _LineLengthLimitValue;
        init
        {
            _LineLengthLimitValue = LimitOptionValue.Check(AscSource.MaxLineLengthLimit, value, nameof(
                LineLengthLimitValue));
            _HasExplicitLineLengthLimitValue = true;
        }
    }

    /// <summary>Backing field of <see cref="MaxEthernetRecordSize"/>; validated by the <c>init</c> accessor.</summary>
    private readonly LimitValue _MaxEthernetRecordSize = AscSource.MaxEthernetRecordSizeLimit.DefaultValue;

    /// <summary>
    /// The most bytes of text of one Ethernet packet: its line and its hex continuation lines, joined by one line feed
    /// each,
    /// without carriage returns (limit <see cref="AscSource.MaxEthernetRecordSizeLimit"/>,
    /// <c>asc.maxEthernetRecordSize</c>,
    /// default 32 KiB, range 8 KiB to 16 MiB). A larger packet is skipped and reported with the same hit sentence in
    /// every
    /// reader; its continuation lines are still consumed. Used by both readers; the buffer of
    /// <see cref="AscStreamSource"/>
    /// grows only up to it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside the range of the limit.</exception>
    public LimitValue MaxEthernetRecordSize
    {
        get => _HasExplicitMaxEthernetRecordSize
            ? _MaxEthernetRecordSize
            : _LiveMaxEthernetRecordSize?.Value
                ?? _MaxEthernetRecordSize;
        init
        {
            _MaxEthernetRecordSize = LimitOptionValue.Check(
                AscSource.MaxEthernetRecordSizeLimit, value, nameof(MaxEthernetRecordSize));
            _HasExplicitMaxEthernetRecordSize = true;
        }
    }

    /// <summary>Backing field of <see cref="MaxReportedSkips"/>; validated by the <c>init</c> accessor.</summary>
    private readonly LimitValue _MaxReportedSkips = AscSource.MaxReportedSkipsLimit.DefaultValue;

    /// <summary>
    /// How many problems an ASC reader reports one by one (limit <see cref="AscSource.MaxReportedSkipsLimit"/>,
    /// <c>asc.maxReportedSkips</c>, default 100 000); later problems are counted with one summary event.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside the range of the limit.</exception>
    public LimitValue MaxReportedSkips
    {
        get => _HasExplicitMaxReportedSkips
            ? _MaxReportedSkips
            : _LiveMaxReportedSkips?.Value
                ?? _MaxReportedSkips;
        init
        {
            _MaxReportedSkips = LimitOptionValue.Check(
                AscSource.MaxReportedSkipsLimit, value, nameof(MaxReportedSkips));
            _HasExplicitMaxReportedSkips = true;
        }
    }

    #endregion
}
