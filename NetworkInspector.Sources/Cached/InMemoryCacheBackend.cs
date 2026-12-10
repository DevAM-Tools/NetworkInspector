// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Cached;

/// <summary>
/// Lock-free chunked zero-copy in-memory storage backend for <see cref="CachedFrameSource"/> when
/// <see cref="CachedFrameSourceOptions.EnableDiskSpill"/> is <see langword="false"/>.
/// </summary>
/// <remarks>
/// Retains the exact inner <see cref="Frame"/> structs in lazily allocated 16,384-slot chunks without copying payload
/// bytes, bounded by <see cref="CoreLimits.MaxCachedPayload"/> (<c>frames.maxCachedPayload</c>) on the bound
/// <see cref="FrameInterfaceRegistry"/>.
/// <para>
/// <b>Thread-safety:</b> <see cref="Append"/> runs on the single writer thread; <see cref="TryGet"/> and
/// <see cref="ReadRange"/> are lock-free and safe from any number of concurrent reader threads via the release/acquire
/// valid-flag handshake.
/// </para>
/// </remarks>
/// <seealso cref="ICachedFrameStore"/>
/// <seealso cref="CachedFrameSource"/>
internal sealed class InMemoryCacheBackend : ICachedFrameStore
{
    #region Configuration and state

    /// <summary>
    /// Log₂ of slots per chunk (2^14 = 16,384 frames per <c>Frame[]</c> and <c>bool[]</c> chunk). Tuning constant.
    /// </summary>
    private const int _ChunkShift = 14;

    /// <summary>Number of frame slots per chunk (16,384).</summary>
    private const int _ChunkSize = 1 << _ChunkShift;

    /// <summary>Number of IDs processed between cancellation checks inside <see cref="ReadRange"/>. Tuning
    /// constant.</summary>
    private const int _CancellationCheckInterval = 64;

    /// <summary>Cached static delegate for frame chunks so <see cref="Append"/> allocates zero bytes inside an
    /// allocated chunk.</summary>
    private static readonly Func<Frame[]> _NewFrameChunk = static () => new Frame[_ChunkSize];

    /// <summary>Cached static delegate for valid-flag chunks; see <see cref="_NewFrameChunk"/>.</summary>
    private static readonly Func<bool[]> _NewValidChunk = static () => new bool[_ChunkSize];

    /// <summary>Frame slots indexed by <see cref="FrameId"/>, lazily chunked.</summary>
    private readonly ChunkedOuterArray<Frame[]> _FrameChunks = new(_ChunkShift);

    /// <summary>Publication flags parallel to <see cref="_FrameChunks"/>; release-written after storing the frame
    /// struct.</summary>
    private readonly ChunkedOuterArray<bool[]> _ValidChunks = new(_ChunkShift);

    /// <summary>Bound registry supplying <see cref="FrameInterfaceRegistry.CachedPayloadLimit"/>.</summary>
    private FrameInterfaceRegistry? _Registry;

    /// <summary>Total retained payload bytes across published slots.</summary>
    private long _PayloadBytes;

    /// <summary>Highest cached frame ID (<c>-1</c> when empty).</summary>
    private volatile int _HighestFrameId = -1;

    /// <summary>Whether caching stopped at <c>frames.maxCachedPayload</c> or an
    /// <see cref="OutOfMemoryException"/>.</summary>
    private volatile bool _CacheCapped;

    /// <summary>Latched failure rethrown on subsequent <see cref="ThrowIfCapped"/> / <see cref="Append"/>
    /// calls.</summary>
    private Exception? _CacheFailure;

    /// <inheritdoc/>
    public bool IsCapped => _CacheCapped;

    /// <inheritdoc/>
    public bool IsSpillingToDisk => false;

    /// <inheritdoc/>
    public long TotalPayloadBytes => Volatile.Read(ref _PayloadBytes);

    /// <inheritdoc/>
    public long ResidentPayloadBytes => Volatile.Read(ref _PayloadBytes);

    /// <inheritdoc/>
    public long SpilledBytes => 0L;

    /// <inheritdoc/>
    public long EstimatedIndexBytes => _EstimateHoldIndexBytes();

    /// <inheritdoc/>
    public long CacheHitCount => 0L;

    /// <inheritdoc/>
    public long CacheMissCount => 0L;

    /// <inheritdoc/>
    public long CorruptedBlockCount => 0L;

    #endregion

    #region Writer path

    /// <inheritdoc/>
    public void Bind(FrameInterfaceRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        _Registry = registry;
    }

    /// <inheritdoc/>
    public void ThrowIfCapped()
    {
        if (_CacheFailure is not null)
        {
            throw _CreateCappedException(_CacheFailure);
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Append(in Frame frame)
    {
        if (_CacheFailure is not null)
        {
            throw _CreateCappedException(_CacheFailure);
        }

        if (!frame.Id.IsValid)
        {
            return;
        }

        ChunkedOuterArray<Frame[]> frames = _FrameChunks;
        ChunkedOuterArray<bool[]> valid = _ValidChunks;
        (int chunkIdx, int slotIdx) = frames.DecomposeIndex(frame.Id.Value);
        long proposed = _PayloadBytes + frame.Data.Length;
        LimitValue budget = _Registry!.CachedPayloadLimit.Value; // Start binds the registry before the first frame.
        if (proposed > budget.Ceiling)
        {
            string message = CoreLimits.MaxCachedPayload.HitMessage(
                Invariant($"Frame cache would retain {proposed} payload bytes"),
                budget);
            _CacheFailure = new InvalidOperationException(message);
            _CacheCapped = true;
            throw _CacheFailure;
        }

        try
        {
            // Perf: static delegates prevent closure allocation on every Append while a chunk allocates once per 16,384
            // frames.
            Frame[] chunk = frames.GetOrAllocateChunk(chunkIdx, _NewFrameChunk);
            bool[] validChunk = valid.GetOrAllocateChunk(chunkIdx, _NewValidChunk);
            if (Volatile.Read(ref validChunk[slotIdx]))
            {
                throw new InvalidOperationException(
                    Invariant($"Frame ID {frame.Id.Value} is already present in the cache."));
            }

            // Invariant: store the non-atomic Frame struct before release-writing validChunk[slotIdx] = true so
            // concurrent
            // readers never observe a torn struct.
            chunk[slotIdx] = frame;
            int id = frame.Id.Value;
            if (id > _HighestFrameId)
            {
                _HighestFrameId = id;
            }

            Volatile.Write(ref validChunk[slotIdx], true);
            Volatile.Write(ref _PayloadBytes, proposed);
        }
        catch (OutOfMemoryException error)
        {
            _CacheFailure = error;
            _CacheCapped = true;
            throw;
        }
    }

    /// <summary>Creates a fresh <see cref="InvalidOperationException"/> preserving the original inner cause without
    /// double-wrapping.</summary>
    private static InvalidOperationException _CreateCappedException(Exception failure) =>
        failure is InvalidOperationException inv
            ? new InvalidOperationException(inv.Message, inv.InnerException)
            : new InvalidOperationException(failure.Message, failure);

    #endregion

    #region Reader path

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Frame? TryGet(
        FrameId id,
        FrameInterfaceRegistry registry,
        out bool corrupted,
        CancellationToken cancellationToken)
    {
        _ = registry;
        _ = cancellationToken;
        corrupted = false;
        if (!id.IsValid)
        {
            return null;
        }

        ChunkedOuterArray<Frame[]> frames = _FrameChunks;
        ChunkedOuterArray<bool[]> valid = _ValidChunks;
        (int chunkIdx, int slotIdx) = frames.DecomposeIndex(id.Value);
        Frame[]? chunk = frames.GetChunk(chunkIdx);
        if (chunk is null)
        {
            return null;
        }

        // Acquire-read the valid flag BEFORE reading the Frame struct.
        bool[]? validChunk = valid.GetChunk(chunkIdx);
        if (validChunk is null || !Volatile.Read(ref validChunk[slotIdx]))
        {
            return null;
        }

        return chunk[slotIdx];
    }

    /// <inheritdoc/>
    public int ReadRange(
        FrameId first,
        Span<Frame?> destination,
        FrameInterfaceRegistry registry,
        IRandomAccessFrameSource? fallbackInner,
        CancellationToken cancellationToken)
    {
        _ = registry;
        if (destination.IsEmpty)
        {
            return 0;
        }

        cancellationToken.ThrowIfCancellationRequested();
        int startValue = first.Value;
        int index = 0;
        if (startValue < 0)
        {
            // FrameId.Invalid (-1) yields null at slot 0; slot 1 corresponds to FrameId 0, matching
            // IRandomAccessFrameSource.FramesById.
            destination[0] = null;
            index = 1;
        }

        ChunkedOuterArray<Frame[]> frames = _FrameChunks;
        ChunkedOuterArray<bool[]> valid = _ValidChunks;
        int count = 0;

        // Perf: walk one 16,384-slot chunk at a time so contiguous ranges perform a single chunk lookup per chunk.
        while (index < destination.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            long rawStart = (long)startValue + index;
            if (rawStart > ArrayIndexIdRange.MaxValue)
            {
                destination.Slice(index).Clear();
                break;
            }

            (int chunkIdx, int slotIdx) = frames.DecomposeIndex((int)rawStart);
            int remainingInDestination = destination.Length - index;
            int remainingInChunk = _ChunkSize - slotIdx;
            int maxByIdRange = (int)Math.Min(remainingInDestination, (long)ArrayIndexIdRange.MaxValue - rawStart + 1);
            int runLength = Math.Min(maxByIdRange, remainingInChunk);

            Frame[]? chunk = frames.GetChunk(chunkIdx);
            bool[]? validChunk = chunk is not null
                ? valid.GetChunk(chunkIdx)
                : null;

            if (chunk is not null && validChunk is not null)
            {
                for (int offset = 0; offset < runLength; offset++)
                {
                    if ((offset & (_CancellationCheckInterval - 1)) == 0 && offset != 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    int slot = slotIdx + offset;
                    if (Volatile.Read(ref validChunk[slot]))
                    {
                        destination[index + offset] = chunk[slot];
                        count++;
                    }
                    else if (fallbackInner is not null)
                    {
                        Frame? fallback = fallbackInner.FrameById(new FrameId((int)(rawStart + offset)),
                            cancellationToken);
                        destination[index + offset] = fallback;
                        if (fallback.HasValue)
                        {
                            count++;
                        }
                    }
                    else
                    {
                        destination[index + offset] = null;
                    }
                }
            }
            else if (fallbackInner is not null)
            {
                count += fallbackInner.FramesById(
                    new FrameId((int)rawStart),
                    destination.Slice(index, runLength),
                    cancellationToken);
            }
            else
            {
                destination.Slice(index, runLength).Clear();
            }

            index += runLength;
        }

        return count;
    }

    /// <summary>Sums allocated <see cref="Frame"/> slot and valid-flag chunk sizes up to the highest cached
    /// ID.</summary>
    private long _EstimateHoldIndexBytes()
    {
        ChunkedOuterArray<Frame[]> frames = _FrameChunks;
        ChunkedOuterArray<bool[]> valid = _ValidChunks;
        long total = 0;
        int highest = _HighestFrameId;
        if (highest < 0)
        {
            return 0;
        }

        (int maxOuter, _) = frames.DecomposeIndex(highest);
        for (int outer = 0; outer <= maxOuter; outer++)
        {
            Frame[]? chunk = frames.GetChunk(outer);
            if (chunk is not null)
            {
                total += (long)chunk.Length * Unsafe.SizeOf<Frame>();
            }

            bool[]? validChunk = valid.GetChunk(outer);
            if (validChunk is not null)
            {
                total += validChunk.Length;
            }
        }

        return total;
    }

    /// <summary>No unmanaged resources to release; retained chunks stay readable to in-flight readers until
    /// GC.</summary>
    public void Dispose()
    {
    }

    #endregion
}
