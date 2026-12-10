// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Cached;

/// <summary>
/// A decorator that wraps any <see cref="IFrameSource"/> and adds random-access capability (<see cref="FrameById"/> and
/// <see cref="FramesById"/>) over frames read through <see cref="NextFrame"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Modes:</b> When constructed without disk spill (default, <see cref="CachedFrameSourceOptions.EnableDiskSpill"/>
/// is
/// <see langword="false"/>), each slot retains the inner <see cref="Frame"/> directly without copying payload bytes up
/// to <see cref="CoreLimits.MaxCachedPayload"/> (<c>frames.maxCachedPayload</c>, default 4 GiB). When
/// <see cref="CachedFrameSourceOptions.EnableDiskSpill"/> is <see langword="true"/>, the source stays purely in RAM up
/// to <see cref="MemoryBudgetLimit"/> (<c>cache.memoryBudget</c>, default 256 MiB) and lazily spills sealed
/// CRC32C-verified
/// blocks sequentially to an exclusive temporary file up to <see cref="MaxSpillSizeLimit"/> (<c>cache.maxSpillSize</c>,
/// default 64 GiB) while keeping hot blocks in a scan-resistant 2Q cache plus per-thread block memo.
/// </para>
/// <para>
/// <b>Thread-safety:</b> <see cref="NextFrame"/> is the single cache writer (the source job thread). Any number of
/// threads may call <see cref="FrameById"/> and <see cref="FramesById"/> concurrently while <see cref="NextFrame"/> is
/// ingesting. <see cref="Dispose"/> is idempotent and synchronizes disk spill handle shutdown via
/// <see cref="ReaderGate"/>.
/// </para>
/// </remarks>
/// <seealso cref="CachedFrameSourceOptions"/>
/// <seealso cref="SourcesLimits.Cache"/>
public sealed class CachedFrameSource : IRandomAccessFrameSource, IErrorTolerantFrameSource
{
    #region Limits

    /// <summary>
    /// Maximum resident working-set memory in bytes retained per disk-spilling <see cref="CachedFrameSource"/>
    /// (key <c>cache.memoryBudget</c>, default 256 MiB, range 1 MiB to 64 GiB, <c>off</c> allowed).
    /// </summary>
    /// <remarks>
    /// Limit record: 268,435,456 bytes (256 MiB), range 1 MiB to 64 GiB, <c>off</c> allowed · threat: long-running live
    /// or stream captures wrapped for random access would otherwise grow memory until the process is killed · RESOURCE,
    /// configurable by every front end (settings file, <c>ni settings set</c>, <c>--set</c>) and through
    /// <see cref="CachedFrameSourceOptions.MemoryBudget"/> · secure by default: ~1.5 % of the 16 GB reference machine,
    /// matching <c>pcapng.maxPreloadSize</c>, holding hundreds of thousands of hot frames in RAM while spilling older
    /// blocks sequentially to disk when <see cref="EnableDiskSpill"/> is <see langword="true"/>. Pure in-memory
    /// wrappers
    /// (<see cref="EnableDiskSpill"/> is <see langword="false"/>) use <see cref="CoreLimits.MaxCachedPayload"/>
    /// instead.
    /// <c>off</c> keeps every block resident in RAM without spilling to disk and can exhaust host memory on unbounded
    /// streams.
    /// </remarks>
    public static LimitDefinition MemoryBudgetLimit { get; } = new(
        "cache.memoryBudget",
        LimitUnits.Bytes,
        defaultValue: 256L << 20,
        minimum: 1L << 20,
        maximum: 64L << 30,
        new LimitTexts(
            Title: "Frame cache memory budget",
            Description: "The RAM working set one disk-spilling frame cache keeps before flushing older blocks to disk.",
            Reason: "A continuous live or stream capture with random access enabled would otherwise fill RAM until the "
                + "process stops.",
            Benefit: "Hot packets stay in RAM while older blocks spill to disk automatically without interrupting capture.",
            SmallerValues: "More disk I/O during re-reads: 16 MiB spills earlier and keeps fewer hot blocks in RAM.",
            LargerValues: "Fewer disk reads at higher RAM cost: 2 GiB keeps a 2 GiB working set resident per spilling source.",
            OffEffect: "Blocks stay in RAM without spilling to disk and a long capture can consume all available memory."));

    /// <summary>
    /// Maximum temporary spill file size in bytes written per disk-spilling <see cref="CachedFrameSource"/>
    /// (key <c>cache.maxSpillSize</c>, default 64 GiB, range 16 MiB to 16 TiB, <c>off</c> allowed).
    /// </summary>
    /// <remarks>
    /// Limit record: 68,719,476,736 bytes (64 GiB), range 16 MiB to 16 TiB, <c>off</c> allowed · threat: an unattended
    /// high-rate live or stream capture spilling to temporary storage could otherwise fill the host disk · RESOURCE,
    /// configurable by every front end (settings file, <c>ni settings set</c>, <c>--set</c>) and through
    /// <see cref="CachedFrameSourceOptions.MaxSpillSize"/> · secure by default: 16 times the 4 GiB in-memory cap while
    /// bounding temporary storage growth. When exceeded, <see cref="IsCacheCapped"/> becomes <see langword="true"/> and
    /// <see cref="NextFrame"/> throws <see cref="InvalidOperationException"/> with the hit message while all previously
    /// published frames remain readable. <c>off</c> lets the spill file grow until the underlying volume runs out of
    /// space.
    /// </remarks>
    public static LimitDefinition MaxSpillSizeLimit { get; } = new(
        "cache.maxSpillSize",
        LimitUnits.Bytes,
        defaultValue: 64L << 30,
        minimum: 16L << 20,
        maximum: 16L << 40,
        new LimitTexts(
            Title: "Frame cache disk spill ceiling",
            Description: "The largest temporary spill file one disk-spilling frame cache may write on disk.",
            Reason: "An unattended live or stream capture spilling to disk could otherwise fill the host volume.",
            Benefit: "Capture stops cleanly at the configured disk ceiling while all previously captured frames stay "
                + "readable.",
            SmallerValues: "Capture stops earlier on disk: 1 GiB caps the temporary spill file at 1 GiB per source.",
            LargerValues: "Longer unattended captures: 512 GiB allows half a terabyte of spilled packets per source.",
            OffEffect: "Only free disk space bounds the temporary spill file until writes fail with a disk-full error."));

    #endregion

    #region Configuration and state

    /// <summary>The wrapped source; pulled sequentially by <see cref="NextFrame"/>.</summary>
    private readonly IFrameSource _Inner;

    /// <summary>Inner source cast to <see cref="IFrameSourceStatistics"/>, or <see langword="null"/> if
    /// unsupported.</summary>
    private readonly IFrameSourceStatistics? _InnerStatistics;

    /// <summary>Fallback returned-frame counter used when <see cref="_Inner"/> does not implement
    /// <see cref="IFrameSourceStatistics"/>.</summary>
    private readonly SaturatingVolatileCounter _ReturnedFrames = new();

    /// <summary>Inner source cast to <see cref="IErrorTolerantFrameSource"/>, or <see langword="null"/> if
    /// unsupported.</summary>
    private readonly IErrorTolerantFrameSource? _InnerErrorTolerant;

    /// <summary>
    /// Inner source cast to <see cref="IRandomAccessFrameSource"/> when
    /// <see cref="CachedFrameSourceOptions.AllowRandomAccessInner"/>
    /// was enabled; <see langword="null"/> otherwise.
    /// </summary>
    private readonly IRandomAccessFrameSource? _InnerRandomAccess;

    /// <summary>Active storage engine (<see cref="InMemoryCacheBackend"/> or
    /// <see cref="TieredSpillBackend"/>).</summary>
    private readonly ICachedFrameStore _Store;

    /// <summary>Registry captured at <see cref="Start"/>; read by concurrent random-access lookups.</summary>
    private FrameInterfaceRegistry? _Registry;

    /// <summary>Whether <see cref="Start"/> has completed.</summary>
    private volatile bool _Started;

    /// <summary>Atomic dispose latch (0 = live, 1 = disposed).</summary>
    private volatile int _Disposed;

    /// <summary>
    /// Creates a new pure in-memory <see cref="CachedFrameSource"/> wrapping <paramref name="inner"/>.
    /// The inner source must not already implement <see cref="IRandomAccessFrameSource"/>.
    /// </summary>
    /// <param name="inner">Source to wrap. Must not be <see langword="null"/>, a <see cref="CachedFrameSource"/>, or
    /// random-access.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="inner"/> is a <see cref="CachedFrameSource"/> or
    /// random-access.</exception>
    public CachedFrameSource(IFrameSource inner)
        : this(inner, options: null)
    {
    }

    /// <summary>
    /// Creates a pure in-memory cache wrapper, optionally allowing an inner <see cref="IRandomAccessFrameSource"/>.
    /// </summary>
    /// <param name="inner">Source to wrap. Must not be <see langword="null"/> or a
    /// <see cref="CachedFrameSource"/>.</param>
    /// <param name="allowRandomAccessInner">When <see langword="true"/>, wrapping an
    /// <see cref="IRandomAccessFrameSource"/> is allowed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="inner"/> is a <see cref="CachedFrameSource"/>, or an <see cref="IRandomAccessFrameSource"/> when
    /// <paramref name="allowRandomAccessInner"/> is <see langword="false"/>.
    /// </exception>
    public CachedFrameSource(IFrameSource inner, bool allowRandomAccessInner)
        : this(inner, new CachedFrameSourceOptions { AllowRandomAccessInner = allowRandomAccessInner })
    {
    }

    /// <summary>
    /// Creates a <see cref="CachedFrameSource"/> wrapping <paramref name="inner"/> with optional
    /// <see cref="CachedFrameSourceOptions.EnableDiskSpill"/> tiered caching and disk spill.
    /// </summary>
    /// <param name="inner">Source to wrap. Must not be <see langword="null"/> or another
    /// <see cref="CachedFrameSource"/>.</param>
    /// <param name="options">Cache and spill options; <see langword="null"/> uses pure in-memory defaults.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="inner"/> is a <see cref="CachedFrameSource"/>, or an <see cref="IRandomAccessFrameSource"/> when
    /// <see cref="CachedFrameSourceOptions.AllowRandomAccessInner"/> is <see langword="false"/>.
    /// </exception>
    public CachedFrameSource(IFrameSource inner, CachedFrameSourceOptions? options)
        : this(inner, options, spillStorageOverride: null)
    {
    }

    /// <summary>Internal constructor allowing unit tests to inject a deterministic <see cref="ISpillStorage"/> test
    /// double.</summary>
    /// <param name="inner">Underlying frame source.</param>
    /// <param name="options">Optional cache options.</param>
    /// <param name="spillStorageOverride">Optional spill storage override used only when <c>EnableDiskSpill</c> is
    /// true.</param>
    internal CachedFrameSource(IFrameSource inner, CachedFrameSourceOptions? options,
        ISpillStorage? spillStorageOverride)
    {
        ArgumentNullException.ThrowIfNull(inner);
        CachedFrameSourceOptions resolved = options ?? new CachedFrameSourceOptions();

        if (inner is CachedFrameSource)
        {
            throw new ArgumentException(
                "A CachedFrameSource cannot wrap another CachedFrameSource.",
                nameof(inner));
        }

        if (inner is IRandomAccessFrameSource && !resolved.AllowRandomAccessInner)
        {
            throw new ArgumentException(
                Invariant($"The source '{inner.UiName}' already supports random access. ")
                + "Wrapping it in CachedFrameSource is unnecessary — use the source directly.",
                nameof(inner));
        }

        _Inner = inner;
        _InnerStatistics = inner as IFrameSourceStatistics;
        _InnerErrorTolerant = inner as IErrorTolerantFrameSource;
        _InnerRandomAccess = resolved.AllowRandomAccessInner
            ? inner as IRandomAccessFrameSource
            : null;
        EnableDiskSpill = resolved.EnableDiskSpill;
        _Store = resolved.EnableDiskSpill
            ? new TieredSpillBackend(resolved, spillStorageOverride)
            : new InMemoryCacheBackend();
    }

    #endregion

    #region Properties

    /// <inheritdoc/>
    public string UiName => _Inner.UiName;

    /// <inheritdoc/>
    public string? Description => _Inner.Description;

    /// <inheritdoc/>
    public int? EstimatedFrameCount => _Inner.EstimatedFrameCount;

    /// <inheritdoc/>
    public bool IsRunning => _Started && !_Store.IsCapped && _Disposed == 0;

    /// <summary>Whether disk spill mode was enabled on this <see cref="CachedFrameSource"/>.</summary>
    public bool EnableDiskSpill { get; }

    /// <summary>Whether at least one block has spilled to temporary disk storage (<see langword="false"/> while fitting
    /// in RAM).</summary>
    public bool IsSpillingToDisk => _Store.IsSpillingToDisk;

    /// <summary>Whether capture stopped at the payload/spill budget or due to a storage or allocation
    /// failure.</summary>
    public bool IsCacheCapped => _Store.IsCapped;

    /// <summary>Sum of published <see cref="Frame.Data"/> lengths across all frames read through
    /// <see cref="NextFrame"/>.</summary>
    public long EstimatedPayloadBytes => _Store.TotalPayloadBytes;

    /// <summary>Estimated frame payload and block bytes currently resident in RAM.</summary>
    public long ResidentPayloadBytes => _Store.ResidentPayloadBytes;

    /// <summary>Total serialized block bytes written to temporary disk storage (<c>0</c> while purely in
    /// RAM).</summary>
    public long SpilledBytes => _Store.SpilledBytes;

    /// <summary>
    /// Allocated index backing in bytes: <see cref="Frame"/> slots plus valid flags in RAM-only mode, or compact
    /// bit-sliced offsets plus block metadata in disk-spill mode.
    /// </summary>
    public long EstimatedIndexBytes => _Store.EstimatedIndexBytes;

    /// <summary>Number of shared 2Q block cache hits in disk-spill mode (<c>0</c> in RAM-only mode).</summary>
    public long CacheHitCount => _Store.CacheHitCount;

    /// <summary>Number of shared 2Q block cache misses served from disk in disk-spill mode (<c>0</c> in RAM-only
    /// mode).</summary>
    public long CacheMissCount => _Store.CacheMissCount;

    /// <summary>Number of spilled disk blocks rejected due to CRC32C integrity failure (<c>0</c> in RAM-only
    /// mode).</summary>
    public long CorruptedBlockCount => _Store.CorruptedBlockCount;

    /// <summary>Internal access to the active store for white-box diagnostics in tests.</summary>
    internal ICachedFrameStore Store => _Store;

    #endregion

    #region IFrameSource Implementation

    /// <inheritdoc/>
    public void Start(FrameSourceId sourceId, FrameInterfaceRegistry registry)
    {
        ObjectDisposedException.ThrowIf(_Disposed != 0, this);
        if (_Started)
        {
            throw new InvalidOperationException("The source has already been started.");
        }

        ArgumentNullException.ThrowIfNull(registry);

        _Inner.Start(sourceId, registry);
        _Store.Bind(registry);
        Volatile.Write(ref _Registry, registry);
        _Started = true;
    }

    /// <inheritdoc/>
    public Frame? NextFrame(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_Disposed != 0, this);

        if (!_Started)
        {
            throw new InvalidOperationException("CachedFrameSource.Start() must be called before NextFrame().");
        }

        cancellationToken.ThrowIfCancellationRequested();
        _Store.ThrowIfCapped();

        // Pull from the inner source outside any spill ReaderGate section so a FrameSkipped subscriber calling
        // Dispose()
        // never self-deadlocks ReaderGate.Close(). If disposal occurred during the callback, stop cleanly without
        // mutating or spilling into the disposed store.
        Frame? frame = _Inner.NextFrame(cancellationToken);

        if (frame is not null)
        {
            if (_Disposed != 0)
            {
                return null;
            }

            Frame value = frame.Value;
            _Store.Append(in value);
            if (_InnerStatistics is null)
            {
                _ReturnedFrames.Increment();
            }
        }

        return frame;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Idempotent (interlocked latch). Closes any active spill storage via <see cref="ReaderGate"/> (deleting temporary
    /// spill files) and disposes the inner source.
    /// </remarks>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _Disposed, 1) != 0)
        {
            return;
        }

        GC.SuppressFinalize(this);
        _Store.Dispose();
        _Inner.Dispose();
    }

    #endregion

    #region IErrorTolerantFrameSource Implementation

    /// <inheritdoc/>
    public int ReadFrameCount => _InnerStatistics?.ReadFrameCount
        ?? _ReturnedFrames.Value;

    /// <inheritdoc/>
    public int SkippedFrameCount => _InnerStatistics?.SkippedFrameCount
        ?? 0;

    /// <inheritdoc/>
    public int ErrorCount => _InnerStatistics?.ErrorCount
        ?? 0;

    /// <inheritdoc/>
    public bool HasErrors => _InnerStatistics?.HasErrors
        ?? false;

    /// <inheritdoc/>
    public ErrorToleranceMode ErrorTolerance
    {
        get => _InnerErrorTolerant is null
            ? ErrorToleranceMode.Tolerant
            : _InnerErrorTolerant.ErrorTolerance;
        set
        {
            if (_InnerErrorTolerant is not null)
            {
                _InnerErrorTolerant.ErrorTolerance = value;
            }
        }
    }

    /// <inheritdoc/>
    public event EventHandler<FrameReadErrorEventArgs>? FrameSkipped
    {
        add
        {
            if (_InnerErrorTolerant is null)
            {
                throw new InvalidOperationException(
                    "The wrapped frame source does not implement IErrorTolerantFrameSource; "
                    + "FrameSkipped subscriptions would never fire.");
            }

            _InnerErrorTolerant.FrameSkipped += value;
        }
        remove
        {
            if (_InnerErrorTolerant is null)
            {
                throw new InvalidOperationException(
                    "The wrapped frame source does not implement IErrorTolerantFrameSource; "
                    + "FrameSkipped subscriptions would never fire.");
            }

            _InnerErrorTolerant.FrameSkipped -= value;
        }
    }

    #endregion

    #region IRandomAccessFrameSource Implementation

    /// <inheritdoc/>
    public Frame? FrameById(FrameId id, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_Disposed != 0, this);

        if (!id.IsValid)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();

        FrameInterfaceRegistry? registry = Volatile.Read(ref _Registry);
        if (registry is not null)
        {
            Frame? held = _Store.TryGet(id, registry, out _, cancellationToken);
            if (held is not null)
            {
                return held;
            }
        }

        return _TryInnerFrameById(id, cancellationToken);
    }

    /// <summary>
    /// Reads a cached frame by <paramref name="id"/>, distinguishing a CRC32C-corrupted spilled block
    /// (<paramref name="corrupted"/> is <see langword="true"/>) from an absent or out-of-range frame ID.
    /// </summary>
    /// <param name="id">Requested frame identifier.</param>
    /// <param name="frame">The frame when returning <see langword="true"/>; <see langword="null"/> otherwise.</param>
    /// <param name="corrupted"><see langword="true"/> when the frame's spilled block failed CRC32C
    /// verification.</param>
    /// <param name="cancellationToken">Cancellation token observed before disk I/O.</param>
    /// <returns><see langword="true"/> when a valid frame was returned; <see langword="false"/> when absent or
    /// corrupted.</returns>
    public bool TryFrameById(
        FrameId id,
        [NotNullWhen(true)] out Frame? frame,
        out bool corrupted,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_Disposed != 0, this);
        corrupted = false;

        if (!id.IsValid)
        {
            frame = null;
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();

        FrameInterfaceRegistry? registry = Volatile.Read(ref _Registry);
        if (registry is not null)
        {
            Frame? held = _Store.TryGet(id, registry, out corrupted, cancellationToken);
            if (held is not null)
            {
                frame = held;
                return true;
            }

            if (corrupted)
            {
                frame = null;
                return false;
            }
        }

        frame = _TryInnerFrameById(id, cancellationToken);
        return frame is not null;
    }

    /// <inheritdoc/>
    public int FramesById(FrameId first, Span<Frame?> frames, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_Disposed != 0, this);
        if (frames.IsEmpty)
        {
            return 0;
        }

        cancellationToken.ThrowIfCancellationRequested();
        FrameInterfaceRegistry? registry = Volatile.Read(ref _Registry);
        if (registry is null)
        {
            if (_InnerRandomAccess is not null)
            {
                return _InnerRandomAccess.FramesById(first, frames, cancellationToken);
            }

            frames.Clear();
            return 0;
        }

        return _Store.ReadRange(first, frames, registry, _InnerRandomAccess, cancellationToken);
    }

    /// <summary>Delegates to the opted-in inner random-access source when present; <see langword="null"/>
    /// otherwise.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Frame? _TryInnerFrameById(FrameId id, CancellationToken cancellationToken)
    {
        if (_InnerRandomAccess is null)
        {
            return null;
        }

        return _InnerRandomAccess.FrameById(id, cancellationToken);
    }

    #endregion
}
