// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Pcapng;

/// <summary>
/// Configuration options for <see cref="PcapngSource"/> and <see cref="PcapngStreamSource"/>. Immutable after
/// initialisation;
/// safe to share between sources and threads.
/// Stream readers use <see cref="ErrorTolerance"/>, <see cref="FrameSlabSize"/>, and the limits
/// <see cref="MaxBlockSize"/>,
/// <see cref="MaxRecordSize"/>, <see cref="MaxRecordSizeWithoutSnapLength"/>, and <see cref="MaxInterfaces"/>; they
/// ignore
/// the file-only members (<see cref="ScanMode"/>, <see cref="MaxPreloadSize"/>, <see cref="MaxReportedSkips"/>,
/// <see cref="UiName"/>).
/// </summary>
/// <remarks>
/// Every trust-boundary bound is a <see cref="LimitValue"/> of a limit that <see cref="PcapngSource"/> declares (its
/// <c>…Limit</c> properties, for PCAPNG and legacy PCAP alike); the default is the default of the declaration, an
/// <c>init</c>
/// accessor refuses a value outside its range with the refusal text of the declaration, and <c>0</c> never means off. A
/// source reads the values once when it opens.
/// </remarks>
public sealed class PcapngSourceOptions : IFileSourceOptions
{
    private readonly Limit? _LiveMaxPreloadSize;
    private readonly Limit? _LiveMaxBlockSize;
    private readonly Limit? _LiveMaxRecordSize;
    private readonly Limit? _LiveMaxRecordSizeWithoutSnapLength;
    private readonly Limit? _LiveMaxInterfaces;
    private readonly Limit? _LiveMaxReportedSkips;

    private readonly bool _HasExplicitMaxPreloadSize;
    private readonly bool _HasExplicitMaxBlockSize;
    private readonly bool _HasExplicitMaxRecordSize;
    private readonly bool _HasExplicitMaxRecordSizeWithoutSnapLength;
    private readonly bool _HasExplicitMaxInterfaces;
    private readonly bool _HasExplicitMaxReportedSkips;

    /// <summary>Binds the reader to live limits. A missing holder uses the value configured on these options.</summary>
    public Func<LimitDefinition, Limit?> LiveLimits
    {
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _LiveMaxPreloadSize = value(PcapngSource.MaxPreloadSizeLimit);
            _LiveMaxBlockSize = value(PcapngSource.MaxBlockSizeLimit);
            _LiveMaxRecordSize = value(PcapngSource.MaxRecordSizeLimit);
            _LiveMaxRecordSizeWithoutSnapLength = value(PcapngSource.MaxRecordSizeWithoutSnapLengthLimit);
            _LiveMaxInterfaces = value(PcapngSource.MaxInterfacesLimit);
            _LiveMaxReportedSkips = value(PcapngSource.MaxReportedSkipsLimit);
        }
    }

    #region Properties

    /// <summary>Optional override for the UI display name.</summary>
    public string? UiName
    {
        get; init;
    }

    /// <summary>
    /// Scan mode: Full scans the entire file upfront, Lazy scans on demand.
    /// Both modes return the same frames and raise <c>FrameSkipped</c> at the same positions.
    /// Default: Lazy.
    /// </summary>
    public ScanMode ScanMode { get; init; } = ScanMode.Lazy;

    /// <summary>
    /// The largest file in bytes that is read into memory (limit <see cref="PcapngSource.MaxPreloadSizeLimit"/>,
    /// <c>pcapng.maxPreloadSize</c>, default 256 MiB). Larger files use memory-mapped I/O; so do files above
    /// <see cref="Array.MaxLength"/> bytes, whatever the value. <c>0</c> preloads only empty files;
    /// <see cref="LimitValue.Off"/>
    /// preloads every file that fits one array.
    /// <para>
    /// Trade-off: a preloaded file lives on the managed heap as one array, and its frames alias that array (zero-copy);
    /// a memory-mapped file keeps its bytes off the managed heap and copies each frame out of the mapping. A larger
    /// value therefore spends memory (the whole file) to save the copy; a smaller one bounds the heap a single open can
    /// claim.
    /// </para>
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
            _MaxPreloadSize = LimitOptionValue.Check(PcapngSource.MaxPreloadSizeLimit, value, nameof(MaxPreloadSize));
            _HasExplicitMaxPreloadSize = true;
        }
    }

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

    private readonly LimitValue _MaxPreloadSize = PcapngSource.MaxPreloadSizeLimit.DefaultValue;

    /// <summary>
    /// The largest PCAPNG block that is read (limit <see cref="PcapngSource.MaxBlockSizeLimit"/>,
    /// <c>pcapng.maxBlockSize</c>,
    /// default 134,348,832 bytes, range 4 KiB to 2,147,483,644). A larger block is skipped and reported.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside the range of the limit.</exception>
    public LimitValue MaxBlockSize
    {
        get => _HasExplicitMaxBlockSize
            ? _MaxBlockSize
            : _LiveMaxBlockSize?.Value
                ?? _MaxBlockSize;
        init
        {
            _MaxBlockSize = LimitOptionValue.Check(PcapngSource.MaxBlockSizeLimit, value, nameof(MaxBlockSize));
            _HasExplicitMaxBlockSize = true;
        }
    }

    /// <summary>Backing field of <see cref="MaxBlockSize"/>; validated by the <c>init</c> accessor.</summary>
    private readonly LimitValue _MaxBlockSize = PcapngSource.MaxBlockSizeLimit.DefaultValue;

    /// <summary>
    /// The largest packet record of a legacy PCAP file that is read (limit
    /// <see cref="PcapngSource.MaxRecordSizeLimit"/>,
    /// <c>pcap.maxRecordSize</c>, default 134,348,832 bytes, range 4 KiB to <see cref="Array.MaxLength"/>). A larger
    /// record is
    /// skipped and reported.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside the range of the limit.</exception>
    public LimitValue MaxRecordSize
    {
        get => _HasExplicitMaxRecordSize
            ? _MaxRecordSize
            : _LiveMaxRecordSize?.Value
                ?? _MaxRecordSize;
        init
        {
            _MaxRecordSize = LimitOptionValue.Check(PcapngSource.MaxRecordSizeLimit, value, nameof(MaxRecordSize));
            _HasExplicitMaxRecordSize = true;
        }
    }

    /// <summary>Backing field of <see cref="MaxRecordSize"/>; validated by the <c>init</c> accessor.</summary>
    private readonly LimitValue _MaxRecordSize = PcapngSource.MaxRecordSizeLimit.DefaultValue;

    /// <summary>
    /// The largest packet record of a legacy PCAP file whose header declares no snap length (limit
    /// <see cref="PcapngSource.MaxRecordSizeWithoutSnapLengthLimit"/>, <c>pcap.maxRecordSizeWithoutSnapLength</c>,
    /// default
    /// 262,144 bytes, range 65,535 to <see cref="Array.MaxLength"/>). The smaller of it and <see cref="MaxRecordSize"/>
    /// applies.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside the range of the limit.</exception>
    public LimitValue MaxRecordSizeWithoutSnapLength
    {
        get => _HasExplicitMaxRecordSizeWithoutSnapLength
            ? _MaxRecordSizeWithoutSnapLength
            : _LiveMaxRecordSizeWithoutSnapLength?.Value
                ?? _MaxRecordSizeWithoutSnapLength;
        init
        {
            _MaxRecordSizeWithoutSnapLength = LimitOptionValue.Check(
                PcapngSource.MaxRecordSizeWithoutSnapLengthLimit, value, nameof(MaxRecordSizeWithoutSnapLength));
            _HasExplicitMaxRecordSizeWithoutSnapLength = true;
        }
    }

    /// <summary>Backing field of <see cref="MaxRecordSizeWithoutSnapLength"/>; validated by the <c>init</c>
    /// accessor.</summary>
    private readonly LimitValue _MaxRecordSizeWithoutSnapLength = PcapngSource.MaxRecordSizeWithoutSnapLengthLimit
        .DefaultValue;

    /// <summary>
    /// How many interface description blocks a PCAPNG file or stream may declare over all sections, broken ones
    /// included
    /// (limit <see cref="PcapngSource.MaxInterfacesLimit"/>, <c>pcapng.maxInterfaces</c>, default 1,048,576). Reading
    /// stops
    /// at the first block above it, with a report.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside the range of the limit.</exception>
    public LimitValue MaxInterfaces
    {
        get => _HasExplicitMaxInterfaces
            ? _MaxInterfaces
            : _LiveMaxInterfaces?.Value
                ?? _MaxInterfaces;
        init
        {
            _MaxInterfaces = LimitOptionValue.Check(PcapngSource.MaxInterfacesLimit, value, nameof(MaxInterfaces));
            _HasExplicitMaxInterfaces = true;
        }
    }

    /// <summary>Backing field of <see cref="MaxInterfaces"/>; validated by the <c>init</c> accessor.</summary>
    private readonly LimitValue _MaxInterfaces = PcapngSource.MaxInterfacesLimit.DefaultValue;

    /// <summary>
    /// How many problems the scan of a file reports one by one (limit <see cref="PcapngSource.MaxReportedSkipsLimit"/>,
    /// <c>pcapng.maxReportedSkips</c>, default 100,000); later problems are counted with one summary event. Not used by
    /// <see cref="PcapngStreamSource"/>, which keeps no reports.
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
            _MaxReportedSkips = LimitOptionValue.Check(PcapngSource.MaxReportedSkipsLimit, value, nameof(
                MaxReportedSkips));
            _HasExplicitMaxReportedSkips = true;
        }
    }

    /// <summary>Backing field of <see cref="MaxReportedSkips"/>; validated by the <c>init</c> accessor.</summary>
    private readonly LimitValue _MaxReportedSkips = PcapngSource.MaxReportedSkipsLimit.DefaultValue;

    /// <summary>
    /// Error tolerance mode for frame reading.
    /// Default: <see cref="ErrorToleranceMode.Tolerant"/> (skip errors and continue).
    /// </summary>
    public ErrorToleranceMode ErrorTolerance { get; init; } = ErrorToleranceMode.Tolerant;

    /// <summary>
    /// Slab size in bytes for the frame copies of sequential reads (<c>NextFrame</c>). 0 (default) allocates one
    /// array per frame. Values from 1 024 to 16 777 216 group consecutive frames into shared slabs: fewer GC objects,
    /// but a consumer that keeps one frame alive keeps its whole slab alive. Frames above a quarter of the slab get
    /// their own array.
    /// <para>
    /// Applies where frames are copied: the memory-mapped file backend and <see cref="PcapngStreamSource"/>. Preloaded
    /// files are never copied (frames alias the loaded file). <see cref="PcapngSource.FrameById"/> always allocates one
    /// array per frame.
    /// </para>
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is neither 0 nor in 1 024 … 16 777 216.</exception>
    public int FrameSlabSize
    {
        get => _FrameSlabSize;
        init => _FrameSlabSize = FrameSlabAllocator.ValidateOption(value);
    }

    /// <summary>Backing field of <see cref="FrameSlabSize"/>; validated by
    /// <see cref="FrameSlabAllocator.ValidateOption"/>.</summary>
    private readonly int _FrameSlabSize;

    #endregion
}
