// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Cached;

/// <summary>
/// Internal storage engine contract behind <see cref="CachedFrameSource"/>. Implemented by
/// <see cref="InMemoryCacheBackend"/> (default zero-copy RAM store) and <see cref="TieredSpillBackend"/> (RAM-first +
/// 2Q +
/// disk spill).
/// </summary>
/// <remarks>
/// Thread-safety: <see cref="Bind"/> and <see cref="Append"/> run on the single writer thread;
/// <see cref="TryGet(FrameId, FrameInterfaceRegistry, CancellationToken)"/>, <see cref="ReadRange"/>, and all metric
/// getters are safe to call concurrently from any thread; <see cref="IDisposable.Dispose"/>
/// is idempotent and drains active readers before releasing unmanaged storage handles.
/// </remarks>
/// <seealso cref="CachedFrameSource"/>
/// <seealso cref="TieredSpillBackend"/>
internal interface ICachedFrameStore : IDisposable
{
    /// <summary>Whether frame caching stopped at a payload/spill ceiling or storage failure.</summary>
    bool IsCapped { get; }

    /// <summary>Whether at least one block has been spilled to temporary disk storage.</summary>
    bool IsSpillingToDisk { get; }

    /// <summary>Total published payload bytes observed across all appended frames.</summary>
    long TotalPayloadBytes { get; }

    /// <summary>Estimated payload and block bytes currently resident in RAM.</summary>
    long ResidentPayloadBytes { get; }

    /// <summary>Total serialized block bytes written to temporary disk storage.</summary>
    long SpilledBytes { get; }

    /// <summary>Estimated index backing memory in bytes.</summary>
    long EstimatedIndexBytes { get; }

    /// <summary>Number of shared-cache block hits in tiered mode (0 in RAM-only mode).</summary>
    long CacheHitCount { get; }

    /// <summary>Number of shared-cache misses served from disk in tiered mode (0 in RAM-only mode).</summary>
    long CacheMissCount { get; }

    /// <summary>Number of spilled disk blocks rejected due to CRC32C corruption (0 in RAM-only mode).</summary>
    long CorruptedBlockCount { get; }

    /// <summary>Binds the active <see cref="FrameInterfaceRegistry"/> when the owning source starts.</summary>
    /// <param name="registry">The non-null interface registry bound at <see cref="IFrameSource.Start"/>.</param>
    void Bind(FrameInterfaceRegistry registry);

    /// <summary>Throws the latched capping exception before pulling another frame from the inner source.</summary>
    void ThrowIfCapped();

    /// <summary>Appends one frame produced by the single writer thread.</summary>
    /// <param name="frame">The frame yielded by the inner source.</param>
    void Append(in Frame frame);

    /// <summary>Reads a previously appended frame by <paramref name="id"/>, or <see langword="null"/> if absent or
    /// unreadable.</summary>
    /// <param name="id">Requested frame identifier.</param>
    /// <param name="registry">Registry bound to the owning source.</param>
    /// <param name="cancellationToken">Cancellation token observed before I/O.</param>
    /// <returns>The frame if published and valid; otherwise <see langword="null"/>.</returns>
    Frame? TryGet(FrameId id, FrameInterfaceRegistry registry, CancellationToken cancellationToken) =>
        TryGet(id, registry, out _, cancellationToken);

    /// <summary>Reads a previously appended frame by <paramref name="id"/>, reporting whether a spilled block failed
    /// CRC32C verification.</summary>
    /// <param name="id">Requested frame identifier.</param>
    /// <param name="registry">Registry bound to the owning source.</param>
    /// <param name="corrupted">Set to <see langword="true"/> when the frame's spilled block failed CRC32C integrity
    /// verification.</param>
    /// <param name="cancellationToken">Cancellation token observed before I/O.</param>
    /// <returns>The frame if published and valid; otherwise <see langword="null"/>.</returns>
    Frame? TryGet(FrameId id, FrameInterfaceRegistry registry, out bool corrupted, CancellationToken cancellationToken);

    /// <summary>
    /// Reads a contiguous range of frames starting at <paramref name="first"/> into <paramref name="destination"/>,
    /// reusing chunk/block lookups across consecutive IDs.
    /// </summary>
    /// <param name="first">First frame identifier in the requested range.</param>
    /// <param name="destination">Output span to populate.</param>
    /// <param name="registry">Registry bound to the owning source.</param>
    /// <param name="fallbackInner">Optional opted-in inner random-access source for uncached slots.</param>
    /// <param name="cancellationToken">Cancellation token checked periodically across the range.</param>
    /// <returns>The number of non-null frames written into <paramref name="destination"/>.</returns>
    int ReadRange(
        FrameId first,
        Span<Frame?> destination,
        FrameInterfaceRegistry registry,
        IRandomAccessFrameSource? fallbackInner,
        CancellationToken cancellationToken);
}
