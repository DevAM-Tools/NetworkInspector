// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Blf;

/// <summary>
/// Configuration options for <see cref="BlfSource"/> and <see cref="BlfStreamSource"/>. Immutable after initialisation;
/// safe to
/// share between threads.
/// </summary>
/// <remarks>
/// Every trust-boundary bound is a <see cref="LimitValue"/> of a limit that <see cref="BlfSource"/> declares (its
/// <c>…Limit</c> properties); the default is the default of the declaration, an <c>init</c> accessor refuses a value
/// outside its
/// range, and <c>0</c> never means off. Live holders are sampled by the reader at its decisions.
/// </remarks>
/// <seealso cref="BlfSource"/>
public sealed class BlfSourceOptions : IFileSourceOptions
{
    private readonly Limit? _LiveMaxPreloadSize;
    private readonly Limit? _LiveMaxContainerSize;
    private readonly Limit? _LiveContainerCacheSize;
    private readonly Limit? _LiveMaxParallelDecompressions;
    private readonly Limit? _LiveMaxChannelNameLength;
    private readonly Limit? _LiveMaxReportedSkips;

    private readonly bool _HasExplicitMaxPreloadSize;
    private readonly bool _HasExplicitMaxContainerSize;
    private readonly bool _HasExplicitContainerCacheSize;
    private readonly bool _HasExplicitMaxParallelDecompressions;
    private readonly bool _HasExplicitMaxChannelNameLength;
    private readonly bool _HasExplicitMaxReportedSkips;

    /// <summary>Binds the reader to live limits. A missing holder uses the value configured on these options.</summary>
    public Func<LimitDefinition, Limit?> LiveLimits
    {
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _LiveMaxPreloadSize = value(BlfSource.MaxPreloadSizeLimit);
            _LiveMaxContainerSize = value(BlfSource.MaxContainerSizeLimit);
            _LiveContainerCacheSize = value(BlfSource.ContainerCacheSizeLimit);
            _LiveMaxParallelDecompressions = value(BlfSource.MaxParallelDecompressionsLimit);
            _LiveMaxChannelNameLength = value(BlfSource.MaxChannelNameLengthLimit);
            _LiveMaxReportedSkips = value(BlfSource.MaxReportedSkipsLimit);
        }
    }

    #region Reading behaviour

    /// <summary>
    /// Scan mode: Full scans the entire file upfront, Lazy defers scanning.
    /// Default is <see cref="ScanMode.Lazy"/>.
    /// </summary>
    public ScanMode ScanMode { get; init; } = ScanMode.Lazy;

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
    /// Timezone in which the BLF file's <c>start_date</c> SYSTEMTIME fields are interpreted.
    /// <para>
    /// The BLF specification does not record a timezone with the SYSTEMTIME structure.
    /// Vector's reference tools write and read it as local civil time, so the
    /// same file produces different absolute timestamps depending on how these fields are
    /// interpreted versus the Unix epoch used by <see cref="BlfSource"/>.
    /// </para>
    /// <para>
    /// Default: <see cref="TimeZoneInfo.Utc"/> — deterministic, machine-independent timestamps, and the same default
    /// as <see cref="Asc.AscSourceOptions.TimestampTimeZone"/> and the BLF exporter. Set
    /// <see cref="TimeZoneInfo.Local"/> to read files written by Vector tools on this machine's zone, or the zone the
    /// capture was recorded in when it is known.
    /// </para>
    /// </summary>
    public TimeZoneInfo TimestampTimeZone { get; init; } = TimeZoneInfo.Utc;

    /// <summary>
    /// Slab size in bytes for the frame buffers of sequential reads (<c>NextFrame</c>). 0 (default) allocates one
    /// array per frame. Values from 1 024 to 16 777 216 group consecutive frames into shared slabs: fewer GC objects,
    /// but a consumer that keeps one frame alive keeps its whole slab alive. Frames above a quarter of the slab get
    /// their own array.
    /// <para>
    /// With 0, Ethernet frames of object types 102 and 120–123 alias the decompressed container (no copy), so a held
    /// Ethernet frame keeps its whole container (up to <see cref="MaxContainerSize"/>) alive. With a slab
    /// size set, they are copied into the slab as well, which bounds that retention to one slab.
    /// <see cref="BlfSource.FrameById"/> never uses slabs and allocates one array per frame, with one exception: an
    /// Ethernet frame of object types 102 and 120–123 that sits inside a container aliases the cached container
    /// memory (as with 0 here), so a held frame keeps that container alive whatever this option says.
    /// </para>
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

    /// <summary>Default container ceiling in bytes.</summary>
    public const long DefaultMaxUncompressedContainerSize = 128L << 20;

    /// <summary>Legacy cache budget in bytes. Zero disables caching.</summary>
    public int CacheBudget
    {
        get => (int)Math.Min(int.MaxValue, ContainerCacheSize.Ceiling);
        init
        {
            _ContainerCacheSize = LimitOptionValue.Check(
                BlfSource.ContainerCacheSizeLimit, LimitValue.Of(value), nameof(CacheBudget));
            _HasExplicitContainerCacheSize = true;
        }
    }

    internal int MaxObjectSize => (int)BlfSource.MaxObjectSizeFor(MaxContainerSize);
    private readonly bool _LegacySize;
    internal bool ThrowsOnContainerLimit =>
        _LegacySize && (_HasExplicitMaxContainerSize || _LiveMaxContainerSize is null);

    /// <summary>Legacy size limit in bytes. Zero disables the check.</summary>
    public long MaxUncompressedContainerSize
    {
        get
        {
            LimitValue size = MaxContainerSize;
            return size.IsOff
                ? 0
                : size.Ceiling;
        }
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, Array.MaxLength);
            _LegacySize = true;
            _MaxContainerSize = value == 0 ? LimitValue.Off : LimitValue.Of(value);
            _HasExplicitMaxContainerSize = true;
        }
    }

    /// <summary>Legacy parallel decompression count.</summary>
    public int MaxDecompressionConcurrency
    {
        get => (int)Math.Min(int.MaxValue, MaxParallelDecompressions.Ceiling);
        init
        {
            _MaxParallelDecompressions = LimitOptionValue.Check(
                BlfSource.MaxParallelDecompressionsLimit, LimitValue.Of(value), nameof(MaxDecompressionConcurrency));
            _HasExplicitMaxParallelDecompressions = true;
        }
    }

    /// <summary>Optional legacy preload override; <see langword="null"/> leaves live <c>blf.maxPreloadSize</c>
    /// active.</summary>
    public long? LegacyPreloadBudget
    {
        init
        {
            if (value is long budget)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(budget, nameof(LegacyPreloadBudget));
                _MaxPreloadSize = LimitValue.Of(Math.Min(budget, Array.MaxLength));
                _HasExplicitMaxPreloadSize = true;
            }
        }
    }

    /// <summary>Optional legacy cache budget override; <see langword="null"/> leaves live
    /// <c>blf.containerCacheSize</c> active.</summary>
    public int? LegacyCacheBudget
    {
        init
        {
            if (value is int budget)
            {
                _ContainerCacheSize = LimitOptionValue.Check(
                    BlfSource.ContainerCacheSizeLimit, LimitValue.Of(budget), nameof(LegacyCacheBudget));
                _HasExplicitContainerCacheSize = true;
            }
        }
    }

    /// <summary>Optional legacy container-size override; <see langword="null"/> leaves live
    /// <c>blf.maxContainerSize</c> active.</summary>
    public long? LegacyMaxUncompressedContainerSize
    {
        init
        {
            if (value is long size)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(size, nameof(LegacyMaxUncompressedContainerSize));
                ArgumentOutOfRangeException.ThrowIfGreaterThan(
                    size, Array.MaxLength, nameof(LegacyMaxUncompressedContainerSize));
                _LegacySize = true;
                _MaxContainerSize = size == 0
                    ? LimitValue.Off
                    : LimitValue.Of(size);
                _HasExplicitMaxContainerSize = true;
            }
        }
    }

    /// <summary>Optional legacy decompression concurrency override; <see langword="null"/> leaves live
    /// <c>blf.maxParallelDecompressions</c> active.</summary>
    public int? LegacyMaxDecompressionConcurrency
    {
        init
        {
            if (value is int concurrency)
            {
                _MaxParallelDecompressions = LimitOptionValue.Check(
                    BlfSource.MaxParallelDecompressionsLimit, LimitValue.Of(concurrency),
                    nameof(LegacyMaxDecompressionConcurrency));
                _HasExplicitMaxParallelDecompressions = true;
            }
        }
    }

    #region Limits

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

    private readonly LimitValue _MaxPreloadSize = BlfSource.MaxPreloadSizeLimit.DefaultValue;

    /// <summary>
    /// The largest file in bytes that is read into memory (limit <see cref="BlfSource.MaxPreloadSizeLimit"/>,
    /// <c>blf.maxPreloadSize</c>, default 256 MiB). Such a file is read into a byte array at open time (zero-copy
    /// random
    /// access); a larger file is memory-mapped, which avoids pinning a large LOH allocation at the cost of additional
    /// I/O
    /// syscalls. A file larger than <see cref="Array.MaxLength"/> is memory-mapped whatever the value
    /// (<c>PreloadDecision.ShouldPreload</c>). <c>0</c> disables preloading; <see cref="LimitValue.Off"/>
    /// preloads every
    /// file that fits one array. Not used by <see cref="BlfStreamSource"/>.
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
            _MaxPreloadSize = LimitOptionValue.Check(BlfSource.MaxPreloadSizeLimit, value, nameof(MaxPreloadSize));
            _HasExplicitMaxPreloadSize = true;
        }
    }

    /// <summary>Backing field of <see cref="MaxContainerSize"/>; validated by the <c>init</c> accessor.</summary>
    private readonly LimitValue _MaxContainerSize = BlfSource.MaxContainerSizeLimit.DefaultValue;

    /// <summary>
    /// The largest uncompressed size in bytes of one log container (limit
    /// <see cref="BlfSource.MaxContainerSizeLimit"/>,
    /// <c>blf.maxContainerSize</c>, default 128 MiB, range 64 KiB to <see cref="Array.MaxLength"/>). A container that
    /// declares more, a method-0 payload that carries more, or an object tail that would grow past it when joined with
    /// the
    /// next container is skipped before any allocation and reported with the hit sentence (Strict stops the read).
    /// Every BLF
    /// object may be at most this value plus 64 KiB and 32 bytes of headers. Used by both readers.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside the range of the limit.</exception>
    public LimitValue MaxContainerSize
    {
        get => _HasExplicitMaxContainerSize
            ? _MaxContainerSize
            : _LiveMaxContainerSize?.Value
                ?? _MaxContainerSize;
        init
        {
            _MaxContainerSize = LimitOptionValue.Check(BlfSource.MaxContainerSizeLimit, value, nameof(
                MaxContainerSize));
            _LegacySize = false;
            _HasExplicitMaxContainerSize = true;
        }
    }

    /// <summary>Backing field of <see cref="ContainerCacheSize"/>; validated by the <c>init</c> accessor.</summary>
    private readonly LimitValue _ContainerCacheSize = BlfSource.ContainerCacheSizeLimit.DefaultValue;

    /// <summary>
    /// Byte budget of the 2Q cache of decompressed containers for random access (limit
    /// <see cref="BlfSource.ContainerCacheSizeLimit"/>, <c>blf.containerCacheSize</c>, default 32 MiB, range 0 to 64
    /// GiB). <c>0</c> keeps no container (and no per-thread memo); <see cref="LimitValue.Off"/> keeps containers up to
    /// the cache capacity. Not used by <see cref="BlfStreamSource"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside the range of the limit.</exception>
    public LimitValue ContainerCacheSize
    {
        get => _HasExplicitContainerCacheSize
            ? _ContainerCacheSize
            : _LiveContainerCacheSize?.Value
                ?? _ContainerCacheSize;
        init
        {
            _ContainerCacheSize = LimitOptionValue.Check(BlfSource.ContainerCacheSizeLimit, value, nameof(
                ContainerCacheSize));
            _HasExplicitContainerCacheSize = true;
        }
    }

    /// <summary>Backing field of <see cref="MaxParallelDecompressions"/>; validated by the <c>init</c>
    /// accessor.</summary>
    private readonly LimitValue _MaxParallelDecompressions = BlfSource.MaxParallelDecompressionsLimit.DefaultValue;

    /// <summary>
    /// How many container decompressions of one file source run at the same time (limit
    /// <see cref="BlfSource.MaxParallelDecompressionsLimit"/>, <c>blf.maxParallelDecompressions</c>, default 8, range 1
    /// to
    /// 4 096). The transient peak is at most this number times <see cref="MaxContainerSize"/>, independent of the
    /// number of
    /// reading threads; a thread that needs a container another thread is already decompressing waits for that result
    /// and
    /// takes no slot. <see cref="LimitValue.Off"/> does not throttle. Not used by <see cref="BlfStreamSource"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside the range of the limit.</exception>
    public LimitValue MaxParallelDecompressions
    {
        get => _HasExplicitMaxParallelDecompressions
            ? _MaxParallelDecompressions
            : _LiveMaxParallelDecompressions?.Value
                ?? _MaxParallelDecompressions;
        init
        {
            _MaxParallelDecompressions = LimitOptionValue.Check(
                BlfSource.MaxParallelDecompressionsLimit, value, nameof(MaxParallelDecompressions));
            _HasExplicitMaxParallelDecompressions = true;
        }
    }

    /// <summary>Backing field of <see cref="MaxChannelNameLength"/>; validated by the <c>init</c> accessor.</summary>
    private readonly LimitValue _MaxChannelNameLength = BlfSource.MaxChannelNameLengthLimit.DefaultValue;

    /// <summary>
    /// The longest AppText channel name in characters that names an interface (limit
    /// <see cref="BlfSource.MaxChannelNameLengthLimit"/>, <c>blf.maxChannelNameLength</c>, default 256, range 16 to 65
    /// 536).
    /// A longer name is not used: the channel keeps its default name (<c>CAN 1</c>) and one event carries the hit
    /// sentence.
    /// Used by both readers.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside the range of the limit.</exception>
    public LimitValue MaxChannelNameLength
    {
        get => _HasExplicitMaxChannelNameLength
            ? _MaxChannelNameLength
            : _LiveMaxChannelNameLength?.Value
                ?? _MaxChannelNameLength;
        init
        {
            _MaxChannelNameLength = LimitOptionValue.Check(BlfSource.MaxChannelNameLengthLimit, value, nameof(
                MaxChannelNameLength));
            _HasExplicitMaxChannelNameLength = true;
        }
    }

    /// <summary>Backing field of <see cref="MaxReportedSkips"/>; validated by the <c>init</c> accessor.</summary>
    private readonly LimitValue _MaxReportedSkips = BlfSource.MaxReportedSkipsLimit.DefaultValue;

    /// <summary>
    /// How many problems the scan of one file keeps to report one by one (limit
    /// <see cref="BlfSource.MaxReportedSkipsLimit"/>,
    /// <c>blf.maxReportedSkips</c>, default 100 000). Later problems are counted only, and one summary event carries
    /// the hit
    /// sentence. Not used by <see cref="BlfStreamSource"/>, which reports each problem at once and keeps none.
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
            _MaxReportedSkips = LimitOptionValue.Check(BlfSource.MaxReportedSkipsLimit, value, nameof(
                MaxReportedSkips));
            _HasExplicitMaxReportedSkips = true;
        }
    }

    #endregion
}
