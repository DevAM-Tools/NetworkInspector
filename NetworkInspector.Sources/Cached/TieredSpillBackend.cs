// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Cached;

/// <summary>
/// Tiered RAM-first + scan-resistant 2Q + sequential disk-spill storage backend for <see cref="CachedFrameSource"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>RAM-first invariant:</b> While retained block bytes stay at or below
/// <see cref="CachedFrameSourceOptions.MemoryBudget"/>,
/// all blocks remain pinned in <see cref="CompactSpillIndex"/> RAM slots and <see cref="ISpillStorage.EnsureOpen"/> is
/// never called.
/// </para>
/// <para>
/// <b>Thread-safety:</b> <see cref="Append"/> runs on the single writer thread;
/// <see cref="TryGet(FrameId, FrameInterfaceRegistry, out bool, CancellationToken)"/> and
/// <see cref="ReadRange"/> are safe from any number of concurrent reader threads. <see cref="_CacheLock"/> protects
/// only
/// in-memory <see cref="TwoQueueCache{TKey, TValue}"/> lookups and insertions (~30 ns) and is never held across disk
/// I/O
/// or allocations.
/// </para>
/// </remarks>
/// <seealso cref="ICachedFrameStore"/>
/// <seealso cref="CompactSpillIndex"/>
/// <seealso cref="FileSpillStorage"/>
internal sealed class TieredSpillBackend : ICachedFrameStore
{
    #region Configuration and state

    /// <summary>Number of IDs processed between cancellation checks inside <see cref="ReadRange"/>. Tuning
    /// constant.</summary>
    private const int _CancellationCheckInterval = 64;

    /// <summary>Maximum contiguous byte span coalesced into one positional disk read inside <see cref="ReadRange"/> (1
    /// MiB). Tuning constant.</summary>
    private const int _MaxCoalescedReadBytes = 1024 * 1024;

    /// <summary>Shared KiB weigher instance so <see cref="TwoQueueCache{TKey, TValue}"/> scales to 2,047 GiB without
    /// int overflow.</summary>
    private static readonly SpillBlockKiBWeigher _Weigher = new();

    /// <summary>Validated options captured at construction.</summary>
    private readonly CachedFrameSourceOptions _Options;

    /// <summary>Target normal block size in bytes (16 KiB..4 MiB, default 64 KiB).</summary>
    private readonly int _BlockSize;

    /// <summary>RAM working-set ceiling in bytes captured at open (<see cref="long.MaxValue"/> when
    /// <c>off</c>).</summary>
    private readonly long _MemoryCeilingBytes;

    /// <summary>Maximum single-block KiB weight eligible for 2Q admission (blocks heavier than A1in bypass
    /// 2Q).</summary>
    private readonly int _A1InMaxWeightKiB;

    /// <summary>Process-unique owner identifier for <see cref="SpillThreadMemo"/>.</summary>
    private readonly long _OwnerId = SpillThreadMemo.NewOwner();

    /// <summary>Compact frame-to-block and offset index (<c>&lt; 2 B/frame</c>).</summary>
    private readonly CompactSpillIndex _Index;

    /// <summary>Underlying spill storage (lazy <see cref="FileSpillStorage"/> in production or injected double in
    /// tests).</summary>
    private readonly ISpillStorage _Storage;

    /// <summary>Short mutual-exclusion lock guarding only <see cref="_BlockCache"/> operations; never held across
    /// I/O.</summary>
    private readonly Lock _CacheLock = new();

    /// <summary>Scan-resistant 2Q cache of immutable sealed spilled block buffers, weighed in KiB.</summary>
    private readonly TwoQueueCache<int, byte[]> _BlockCache;

    /// <summary>Current open write block buffer (also referenced by its
    /// <see cref="SpillBlockMeta.UnspilledBuffer"/>).</summary>
    private byte[]? _ActiveBlock;

    /// <summary>Block index of <see cref="_ActiveBlock"/>, or <c>-1</c> when no active block is open.</summary>
    private int _ActiveBlockIndex = -1;

    /// <summary>Next write byte offset inside <see cref="_ActiveBlock"/> (starts at
    /// <see cref="SpillBlockFormat.HeaderSize"/>).</summary>
    private int _ActiveWriteOffset;

    /// <summary>Number of frames packed into <see cref="_ActiveBlock"/> so far.</summary>
    private int _ActiveFrameCount;

    /// <summary>Next monotonic virtual stream offset to assign to the incoming frame.</summary>
    private long _NextVirtualOffset;

    /// <summary>Lowest sealed block index still pinned in RAM while unspilled.</summary>
    private int _FirstUnspilledBlock;

    /// <summary>Total bytes across sealed unspilled blocks pinned in RAM before first spill.</summary>
    private long _UnspilledRamBytes;

    /// <summary>Latest observed total weight of <see cref="_BlockCache"/> in KiB for lock-free metric reads.</summary>
    private long _CachedWeightKiB;

    /// <summary>Total published payload bytes across all frames.</summary>
    private long _TotalPayloadBytes;

    /// <summary>Total serialized block bytes written to <see cref="_Storage"/>.</summary>
    private long _SpilledBytes;

    /// <summary>Shared 2Q cache hits (Tier 2).</summary>
    private long _CacheHits;

    /// <summary>Shared 2Q cache misses served from disk (Tier 3).</summary>
    private long _CacheMisses;

    /// <summary>Lock-free per-thread memo hits (Tier 1 diagnostic counter).</summary>
    private long _ThreadMemoHits;

    /// <summary>Total spilled disk blocks rejected due to CRC32C verification failure.</summary>
    private long _CorruptedBlocks;

    /// <summary>Latched true once the first block is spilled to disk.</summary>
    private volatile bool _IsSpilling;

    /// <summary>Latched true when <c>cache.maxSpillSize</c> is hit or disk write fails.</summary>
    private volatile bool _IsCapped;

    /// <summary>Latched terminal exception rethrown on subsequent <see cref="Append"/> calls after capping.</summary>
    private Exception? _Failure;

    /// <summary>Atomic disposal latch (0 = live, 1 = disposed).</summary>
    private int _Disposed;

    /// <summary>Creates a tiered RAM + disk-spill backend configured by <paramref name="options"/>.</summary>
    /// <param name="options">Validated cache options.</param>
    /// <param name="storageOverride">Optional custom <see cref="ISpillStorage"/> for deterministic fault-injection
    /// tests.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    internal TieredSpillBackend(CachedFrameSourceOptions options, ISpillStorage? storageOverride = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        _Options = options;
        _MemoryCeilingBytes = options.MemoryBudget.Ceiling;
        // Ensure the effective block size leaves at least 75% of MemoryBudget for the 2Q working set so a small
        // MemoryBudget paired with a large SpillBlockSize never collapses the 2Q cache budget to 0.
        int maxBlockForBudget = _MemoryCeilingBytes == long.MaxValue
            ? CachedFrameSourceOptions.MaxSpillBlockSize
            : (int)Math.Clamp(
                _MemoryCeilingBytes / 4L,
                CachedFrameSourceOptions.MinSpillBlockSize,
                CachedFrameSourceOptions.MaxSpillBlockSize);
        _BlockSize = Math.Min(options.SpillBlockSize, maxBlockForBudget);
        _Index = new CompactSpillIndex(_BlockSize);

        string spillDir = options.SpillDirectory
            ?? _DefaultSpillDirectory();
        _Storage = storageOverride
            ?? new FileSpillStorage(spillDir);

        // Perf: weigh blocks in KiB so TwoQueueCache's int weight budget scales up to 2,047 GiB instead of overflowing
        // above 2 GiB. Reserve one active write block from the RAM ceiling so resident bytes stay within MemoryBudget.
        long cacheBudgetBytes = _MemoryCeilingBytes == long.MaxValue
            ? long.MaxValue
            : Math.Max(0, _MemoryCeilingBytes - _BlockSize);
        int cacheBudgetKiB = (int)Math.Clamp(cacheBudgetBytes >> 10, 0, int.MaxValue);
        int normalBlockWeightKiB = _WeighBytes(_BlockSize);
        int a1InKiB = cacheBudgetKiB == 0
            ? 0
            : Math.Min(cacheBudgetKiB, Math.Max(normalBlockWeightKiB, cacheBudgetKiB / 4));
        int ghostKiB = cacheBudgetKiB / 2;

        _A1InMaxWeightKiB = a1InKiB;
        _BlockCache = TwoQueueCache.Create2QCustom<int, byte[]>(cacheBudgetKiB, a1InKiB, ghostKiB, _Weigher);
    }

    /// <inheritdoc/>
    public bool IsCapped => _IsCapped;

    /// <inheritdoc/>
    public bool IsSpillingToDisk => _IsSpilling;

    /// <inheritdoc/>
    public long TotalPayloadBytes => Volatile.Read(ref _TotalPayloadBytes);

    /// <inheritdoc/>
    public long ResidentPayloadBytes =>
        Volatile.Read(ref _UnspilledRamBytes)
        + (Volatile.Read(ref _CachedWeightKiB) << 10)
        + Volatile.Read(ref _ActiveWriteOffset);

    /// <inheritdoc/>
    public long SpilledBytes => Volatile.Read(ref _SpilledBytes);

    /// <inheritdoc/>
    public long EstimatedIndexBytes => _Index.EstimatedBytes;

    /// <inheritdoc/>
    public long CacheHitCount => Volatile.Read(ref _CacheHits);

    /// <inheritdoc/>
    public long CacheMissCount => Volatile.Read(ref _CacheMisses);

    /// <inheritdoc/>
    public long CorruptedBlockCount => Volatile.Read(ref _CorruptedBlocks);

    /// <summary>Number of lock-free <see cref="SpillThreadMemo"/> hits (diagnostics and tests).</summary>
    internal long ThreadMemoHitCount => Volatile.Read(ref _ThreadMemoHits);

    /// <summary>Underlying storage instance (internal diagnostic seam for tests).</summary>
    internal ISpillStorage Storage => _Storage;

    #endregion

    #region Writer path

    /// <inheritdoc/>
    public void Bind(FrameInterfaceRegistry registry)
    {
        // TieredSpillBackend reads limits from CachedFrameSourceOptions rather than
        // FrameInterfaceRegistry.CachedPayloadLimit.
        _ = registry;
    }

    /// <inheritdoc/>
    public void ThrowIfCapped()
    {
        if (_Failure is not null)
        {
            throw _CreateCappedException(_Failure);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    /// <c>cache.maxSpillSize</c> was exceeded, disk spill failed with an <see cref="IOException"/> or
    /// <see cref="UnauthorizedAccessException"/>, or frame IDs are not dense.
    /// </exception>
    public void Append(in Frame frame)
    {
        if (_Failure is not null)
        {
            throw _CreateCappedException(_Failure);
        }

        if (!frame.Id.IsValid)
        {
            return;
        }

        if (frame.Id.Value != _Index.Count)
        {
            throw new InvalidOperationException(
                Invariant($"TieredSpillBackend expects dense sequential frame IDs (expected {_Index.Count}, got {frame.Id.Value})."));
        }

        int payloadLength = frame.Data.Length;
        int recordSize = SpillBlockFormat.RecordSize(payloadLength);
        int maxNormalRecordBytes = _BlockSize - SpillBlockFormat.HeaderSize;

        if (recordSize > maxNormalRecordBytes)
        {
            _AppendJumboFrame(in frame, recordSize, payloadLength);
            return;
        }

        _AppendNormalFrame(in frame, recordSize, payloadLength);
    }

    /// <summary>Appends a frame that fits inside a standard <see cref="_BlockSize"/> block.</summary>
    private void _AppendNormalFrame(in Frame frame, int recordSize, int payloadLength)
    {
        if (_ActiveBlock is null || _ActiveWriteOffset + recordSize > _BlockSize)
        {
            // Seal and commit the full active block before opening a fresh block so a cap failure never publishes the
            // new frame.
            if (_ActiveBlock is not null && _ActiveFrameCount > 0)
            {
                _CommitActiveBlock();
            }

            byte[] nextBlock = new byte[_BlockSize];
            int nextIndex = _Index.AddBlock(_NextVirtualOffset, nextBlock);
            _ActiveBlock = nextBlock;
            _ActiveBlockIndex = nextIndex;
            Volatile.Write(ref _ActiveWriteOffset, SpillBlockFormat.HeaderSize);
            _ActiveFrameCount = 0;
        }

        int writeOffset = _ActiveWriteOffset;
        int nextOffset = SpillBlockFormat.WriteRecord(_ActiveBlock, writeOffset, in frame);
        Volatile.Write(ref _ActiveWriteOffset, nextOffset);
        _ActiveFrameCount++;

        long frameVirtualOffset = _NextVirtualOffset;
        _NextVirtualOffset = checked(frameVirtualOffset + recordSize);
        _Index.AppendFrame(frameVirtualOffset, _ActiveBlockIndex);
        Volatile.Write(ref _TotalPayloadBytes, _TotalPayloadBytes + payloadLength);
    }

    /// <summary>Appends a single jumbo frame larger than <see cref="_BlockSize"/> minus block header in a dedicated
    /// block.</summary>
    private void _AppendJumboFrame(in Frame frame, int recordSize, int payloadLength)
    {
        if (_ActiveBlock is not null && _ActiveFrameCount > 0)
        {
            _CommitActiveBlock();
        }

        int sealedLength = checked(SpillBlockFormat.HeaderSize + recordSize);
        byte[] jumboBlock = new byte[sealedLength];
        _ = SpillBlockFormat.WriteRecord(jumboBlock, SpillBlockFormat.HeaderSize, in frame);
        SpillBlockFormat.SealBlockHeader(jumboBlock, recordSize, frameCount: 1);

        long frameVirtualOffset = _NextVirtualOffset;
        if (!_IsSpilling && _FitsInRamFirst(sealedLength))
        {
            int ramBlockIndex = _Index.AddBlock(frameVirtualOffset, jumboBlock);
            _Index.SealBlockInRam(ramBlockIndex, sealedLength);
            Volatile.Write(ref _UnspilledRamBytes, _UnspilledRamBytes + sealedLength);

            _NextVirtualOffset = checked(frameVirtualOffset + recordSize);
            _Index.AppendFrame(frameVirtualOffset, ramBlockIndex);
            Volatile.Write(ref _TotalPayloadBytes, _TotalPayloadBytes + payloadLength);
            return;
        }

        // Exceeds RAM budget (or spilling already active): flush older unspilled blocks first, then spill this jumbo
        // block
        // BEFORE publishing its FrameId so any cap/IOException leaves earlier frames readable and never publishes this
        // frame.
        _FlushPendingUnspilledBlocks();
        long fileOffset = _WriteBlockToSpillStorage(jumboBlock);

        int spilledBlockIndex = _Index.AddBlock(frameVirtualOffset, jumboBlock);
        _AdmitSpilledBlockIfEligible(spilledBlockIndex, jumboBlock);
        _Index.MarkBlockSpilled(spilledBlockIndex, fileOffset, sealedLength);
        _FirstUnspilledBlock = spilledBlockIndex + 1;

        _NextVirtualOffset = checked(frameVirtualOffset + recordSize);
        _Index.AppendFrame(frameVirtualOffset, spilledBlockIndex);
        Volatile.Write(ref _TotalPayloadBytes, _TotalPayloadBytes + payloadLength);
    }

    /// <summary>Seals the current active block and either keeps it in RAM (RAM-first) or flushes pending blocks to
    /// disk.</summary>
    private void _CommitActiveBlock()
    {
        byte[] block = _ActiveBlock!; // Caller checked _ActiveBlock is not null.
        int blockIndex = _ActiveBlockIndex;
        int sealedLength = _ActiveWriteOffset;
        int usedBytes = sealedLength - SpillBlockFormat.HeaderSize;

        SpillBlockFormat.SealBlockHeader(block, usedBytes, _ActiveFrameCount);
        _Index.SealBlockInRam(blockIndex, sealedLength);

        // Detach active write fields now that the block is sealed; its buffer remains safely referenced in
        // CompactSpillIndex.
        _ActiveBlock = null;
        _ActiveBlockIndex = -1;
        Volatile.Write(ref _ActiveWriteOffset, 0);
        _ActiveFrameCount = 0;

        Volatile.Write(ref _UnspilledRamBytes, _UnspilledRamBytes + sealedLength);

        // RAM-first check: stay completely in memory with zero disk files while below MemoryBudget (or when
        // MemoryBudget is off).
        if (!_IsSpilling && _FitsInRamFirst(0))
        {
            return;
        }

        _FlushPendingUnspilledBlocks();
    }

    /// <summary>Returns whether adding <paramref name="additionalBytes"/> keeps unspilled RAM blocks within
    /// <see cref="_MemoryCeilingBytes"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool _FitsInRamFirst(long additionalBytes)
    {
        if (_MemoryCeilingBytes == long.MaxValue)
        {
            return true;
        }

        return _UnspilledRamBytes + additionalBytes <= _MemoryCeilingBytes;
    }

    /// <summary>Flushes every sealed unspilled block from <see cref="_FirstUnspilledBlock"/> upward sequentially to
    /// disk.</summary>
    private void _FlushPendingUnspilledBlocks()
    {
        int blockCount = _Index.BlockCount;
        while (_FirstUnspilledBlock < blockCount)
        {
            int blockIndex = _FirstUnspilledBlock;
            byte[]? blockBuffer = _Index.GetUnspilledBuffer(blockIndex);
            if (blockBuffer is null)
            {
                _FirstUnspilledBlock++;
                continue;
            }

            int sealedLength = _Index.GetSealedByteLength(blockIndex);
            ReadOnlySpan<byte> sealedSlice = blockBuffer.AsSpan(0, sealedLength);
            long fileOffset = _WriteBlockToSpillStorage(sealedSlice);

            // Shrink-copy only when the sealed block is much smaller than its allocated buffer so 2Q weight matches
            // actual bytes.
            byte[] cacheBuffer = sealedLength == blockBuffer.Length
                ? blockBuffer
                : sealedSlice.ToArray();

            // Admit into 2Q BEFORE clearing UnspilledBuffer so concurrent readers transition seamlessly from RAM to 2Q.
            _AdmitSpilledBlockIfEligible(blockIndex, cacheBuffer);
            _Index.MarkBlockSpilled(blockIndex, fileOffset, sealedLength);

            long remaining = Math.Max(0, _UnspilledRamBytes - sealedLength);
            Volatile.Write(ref _UnspilledRamBytes, remaining);
            _FirstUnspilledBlock++;
        }
    }

    /// <summary>Checks <c>cache.maxSpillSize</c>, lazily opens storage, and appends
    /// <paramref name="sealedBlock"/>.</summary>
    /// <returns>The non-negative file offset where the block was written.</returns>
    private long _WriteBlockToSpillStorage(ReadOnlySpan<byte> sealedBlock)
    {
        LimitValue maxSpillLimit = _Options.MaxSpillSize;
        long proposedSpilled = checked(_SpilledBytes + sealedBlock.Length);
        if (proposedSpilled > maxSpillLimit.Ceiling)
        {
            string message = CachedFrameSource.MaxSpillSizeLimit.HitMessage(
                Invariant($"Frame cache spill file would reach {proposedSpilled} bytes"),
                maxSpillLimit);
            InvalidOperationException failure = new(message);
            _Failure = failure;
            _IsCapped = true;
            throw failure;
        }

        try
        {
            _Storage.EnsureOpen();
            long fileOffset = _Storage.AppendBlock(sealedBlock);
            _IsSpilling = true;
            Volatile.Write(ref _SpilledBytes, proposedSpilled);
            return fileOffset;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            InvalidOperationException failure = new(
                Invariant($"Frame cache disk spill failed: {ex.Message}"),
                ex);
            _Failure = failure;
            _IsCapped = true;
            throw failure;
        }
    }

    /// <summary>Creates a fresh <see cref="InvalidOperationException"/> preserving the original inner cause without
    /// double-wrapping.</summary>
    private static InvalidOperationException _CreateCappedException(Exception failure) =>
        failure is InvalidOperationException inv
            ? new InvalidOperationException(inv.Message, inv.InnerException)
            : new InvalidOperationException(failure.Message, failure);

    /// <summary>
    /// Inserts <paramref name="blockBuffer"/> into <see cref="_BlockCache"/> unless its KiB weight exceeds
    /// <see cref="_A1InMaxWeightKiB"/> (preventing one jumbo frame from flushing <c>A1in</c>).
    /// </summary>
    private void _AdmitSpilledBlockIfEligible(int blockIndex, byte[] blockBuffer)
    {
        int weightKiB = _WeighBytes(blockBuffer.Length);
        if (weightKiB > _A1InMaxWeightKiB)
        {
            return;
        }

        lock (_CacheLock)
        {
            _BlockCache.Put(blockIndex, blockBuffer);
            Volatile.Write(ref _CachedWeightKiB, _BlockCache.TotalWeight);
        }
    }

    #endregion

    #region Reader path

    /// <inheritdoc/>
    public Frame? TryGet(FrameId id, FrameInterfaceRegistry registry, CancellationToken cancellationToken) =>
        TryGet(id, registry, out _, cancellationToken);

    /// <inheritdoc/>
    public Frame? TryGet(
        FrameId id,
        FrameInterfaceRegistry registry,
        out bool corrupted,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        corrupted = false;
        if (!id.IsValid || Volatile.Read(ref _Disposed) != 0)
        {
            return null;
        }

        if (!_Index.TryLocate(id.Value, out int blockIndex, out int recordOffset))
        {
            return null;
        }

        byte[]? blockBuffer = _ResolveBlockBuffer(blockIndex, out corrupted);
        if (blockBuffer is null)
        {
            return null;
        }

        return SpillBlockFormat.TryReadFrame(blockBuffer, recordOffset, id, registry, out Frame frame)
            ? frame
            : null;
    }

    /// <inheritdoc/>
    public int ReadRange(
        FrameId first,
        Span<Frame?> destination,
        FrameInterfaceRegistry registry,
        IRandomAccessFrameSource? fallbackInner,
        CancellationToken cancellationToken)
    {
        if (destination.IsEmpty)
        {
            return 0;
        }

        if (Volatile.Read(ref _Disposed) != 0)
        {
            destination.Clear();
            return 0;
        }

        cancellationToken.ThrowIfCancellationRequested();
        int count = 0;
        int startValue = first.Value;
        int startIndex = 0;
        if (startValue < 0)
        {
            // FrameId.Invalid (-1) yields null at slot 0; slot 1 corresponds to FrameId 0, matching
            // IRandomAccessFrameSource.FramesById.
            destination[0] = null;
            startIndex = 1;
        }

        int lastRangeFrameId = (int)Math.Min((long)startValue + destination.Length - 1, ArrayIndexIdRange.MaxValue);
        int cachedBlockIndex = -1;
        byte[]? cachedBlockBuffer = null;
        byte[]?[]? prefetchedBlocks = null;
        int prefetchedStartBlock = -1;
        int prefetchedCount = 0;

        for (int i = startIndex; i < destination.Length; i++)
        {
            if ((i & (_CancellationCheckInterval - 1)) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            long rawId = (long)startValue + i;
            if (rawId > ArrayIndexIdRange.MaxValue)
            {
                destination.Slice(i).Clear();
                break;
            }

            FrameId currentId = new((int)rawId);
            if (_Index.TryLocate(currentId.Value, out int blockIndex, out int recordOffset))
            {
                // Perf: reuse the resolved block buffer across all consecutive frames inside the same block, and serve
                // prefetched blocks from a coalesced multi-block sequential disk read without extra I/O or locks.
                if (blockIndex != cachedBlockIndex)
                {
                    cachedBlockIndex = blockIndex;
                    if (prefetchedBlocks is not null
                        && blockIndex >= prefetchedStartBlock
                        && blockIndex < prefetchedStartBlock + prefetchedCount)
                    {
                        cachedBlockBuffer = prefetchedBlocks[blockIndex - prefetchedStartBlock];
                        if (cachedBlockBuffer is not null && cachedBlockBuffer.Length <= _BlockSize)
                        {
                            SpillThreadMemo.Remember(_OwnerId, blockIndex, cachedBlockBuffer);
                        }
                    }
                    else
                    {
                        cachedBlockBuffer = _ResolveOrCoalesceBlock(
                            blockIndex,
                            lastRangeFrameId,
                            out prefetchedBlocks,
                            out prefetchedStartBlock,
                            out prefetchedCount);
                    }
                }

                if (cachedBlockBuffer is not null
                    && SpillBlockFormat.TryReadFrame(cachedBlockBuffer, recordOffset, currentId, registry,
                        out Frame frame))
                {
                    destination[i] = frame;
                    count++;
                }
                else
                {
                    destination[i] = null;
                }
            }
            else if (fallbackInner is not null)
            {
                Frame? fallback = fallbackInner.FrameById(currentId, cancellationToken);
                destination[i] = fallback;
                if (fallback.HasValue)
                {
                    count++;
                }
            }
            else
            {
                destination[i] = null;
            }
        }

        return count;
    }

    /// <summary>
    /// Resolves the buffer of <paramref name="blockIndex"/> through the 4-tier hierarchy:
    /// Tier 0/1 resident RAM block → Tier 1 thread memo → Tier 2 2Q cache → Tier 3 CRC32C-verified disk read.
    /// </summary>
    private byte[]? _ResolveBlockBuffer(int blockIndex, out bool corrupted)
    {
        corrupted = false;
        if (_TryResolveFromMemoryOrCache(blockIndex, out byte[]? hitBuffer, out long fileOffset, out int byteLength))
        {
            return hitBuffer;
        }

        return _ReadAndAdmitSingleBlock(blockIndex, fileOffset, byteLength, out corrupted);
    }

    /// <summary>
    /// Resolves <paramref name="blockIndex"/> for <see cref="ReadRange"/>, coalescing contiguous uncached disk blocks
    /// spanned up to <paramref name="lastRangeFrameId"/> into one bounded sequential positional read.
    /// </summary>
    private byte[]? _ResolveOrCoalesceBlock(
        int blockIndex,
        int lastRangeFrameId,
        out byte[]?[]? prefetchedBlocks,
        out int prefetchedStartBlock,
        out int prefetchedCount)
    {
        prefetchedBlocks = null;
        prefetchedStartBlock = -1;
        prefetchedCount = 0;

        if (_TryResolveFromMemoryOrCache(blockIndex, out byte[]? hitBuffer, out long firstOffset, out int firstLength))
        {
            return hitBuffer;
        }

        if (firstOffset < 0 || firstLength < SpillBlockFormat.HeaderSize)
        {
            return null;
        }

        // Determine the highest indexed block covered by the caller's requested frame range.
        int indexedCount = _Index.Count;
        int clampedLastId = Math.Min(lastRangeFrameId, indexedCount - 1);
        int endBlock = blockIndex;
        int totalBytes = firstLength;
        long expectedNextOffset = firstOffset + firstLength;

        if (clampedLastId >= 0 && _Index.TryLocate(clampedLastId, out int limitBlock, out _) && limitBlock > blockIndex)
        {
            while (endBlock < limitBlock)
            {
                int candidate = endBlock + 1;
                if (_IsBlockResidentOrCached(candidate, out long nextOffset, out int nextLength)
                    || nextOffset != expectedNextOffset
                    || nextLength < SpillBlockFormat.HeaderSize
                    || (long)totalBytes + nextLength > _MaxCoalescedReadBytes)
                {
                    break;
                }

                endBlock = candidate;
                totalBytes += nextLength;
                expectedNextOffset += nextLength;
            }
        }

        if (endBlock == blockIndex)
        {
            return _ReadAndAdmitSingleBlock(blockIndex, firstOffset, firstLength, out _);
        }

        int runCount = (endBlock - blockIndex) + 1;
        byte[] scratch = ArrayPool<byte>.Shared.Rent(totalBytes);
        try
        {
            // Issue one sequential positional read across all contiguous cold spill blocks in [blockIndex .. endBlock].
            if (!_Storage.TryReadBlock(firstOffset, scratch.AsSpan(0, totalBytes)))
            {
                return null;
            }

            byte[]?[] blocks = new byte[]?[runCount];
            int cursor = 0;
            for (int offsetIndex = 0; offsetIndex < runCount; offsetIndex++)
            {
                int currentBlock = blockIndex + offsetIndex;
                _Index.ReadBlockLocation(currentBlock, out _, out _, out int blkLen);
                _ = Interlocked.Increment(ref _CacheMisses);

                byte[] blockArray = GC.AllocateUninitializedArray<byte>(blkLen);
                scratch.AsSpan(cursor, blkLen).CopyTo(blockArray);
                cursor += blkLen;

                if (SpillBlockFormat.TryVerifyBlock(blockArray))
                {
                    _AdmitSpilledBlockIfEligible(currentBlock, blockArray);
                    blocks[offsetIndex] = blockArray;
                }
                else
                {
                    _ = Interlocked.Increment(ref _CorruptedBlocks);
                }
            }

            prefetchedBlocks = blocks;
            prefetchedStartBlock = blockIndex;
            prefetchedCount = runCount;

            if (blocks[0] is not null && blocks[0]!.Length <= _BlockSize)
            {
                SpillThreadMemo.Remember(_OwnerId, blockIndex, blocks[0]!);
            }

            return blocks[0];
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
        }
    }

    /// <summary>Side-effect-free probe checking whether <paramref name="blockIndex"/> is already in RAM, the thread
    /// memo, or the 2Q cache so coalescing lookahead never double-counts hits or thrashes the thread memo.</summary>
    private bool _IsBlockResidentOrCached(int blockIndex, out long fileOffset, out int byteLength)
    {
        _Index.ReadBlockLocation(blockIndex, out byte[]? ramBuffer, out fileOffset, out byteLength);
        if (ramBuffer is not null || SpillThreadMemo.TryGet(_OwnerId, blockIndex, out _))
        {
            return true;
        }

        lock (_CacheLock)
        {
            return _BlockCache.TryGet(blockIndex, out _);
        }
    }

    /// <summary>Checks RAM slots, the per-thread memo, and the shared 2Q cache for <paramref name="blockIndex"/>
    /// without disk I/O.</summary>
    private bool _TryResolveFromMemoryOrCache(
        int blockIndex,
        out byte[]? buffer,
        out long fileOffset,
        out int byteLength)
    {
        // Tier 0 (active write block) and Tier 1 (unspilled RAM block): lock-free, zero copy, zero I/O.
        _Index.ReadBlockLocation(blockIndex, out byte[]? ramBuffer, out fileOffset, out byteLength);
        if (ramBuffer is not null)
        {
            buffer = ramBuffer;
            return true;
        }

        // Tier 1 (per-thread block memo): lock-free, zero allocation on sequential walks.
        if (SpillThreadMemo.TryGet(_OwnerId, blockIndex, out byte[]? memoBuffer))
        {
            _ = Interlocked.Increment(ref _ThreadMemoHits);
            buffer = memoBuffer;
            return true;
        }

        // Tier 2 (shared 2Q block cache): short lock with zero I/O inside.
        byte[]? cachedBuffer;
        lock (_CacheLock)
        {
            _ = _BlockCache.TryGet(blockIndex, out cachedBuffer);
        }

        if (cachedBuffer is not null)
        {
            _ = Interlocked.Increment(ref _CacheHits);
            if (cachedBuffer.Length <= _BlockSize)
            {
                SpillThreadMemo.Remember(_OwnerId, blockIndex, cachedBuffer);
            }

            buffer = cachedBuffer;
            return true;
        }

        buffer = null;
        return false;
    }

    /// <summary>Reads, CRC32C-verifies, and admits one spilled block from disk outside
    /// <see cref="_CacheLock"/>.</summary>
    private byte[]? _ReadAndAdmitSingleBlock(int blockIndex, long fileOffset, int byteLength, out bool corrupted)
    {
        corrupted = false;
        if (fileOffset < 0 || byteLength < SpillBlockFormat.HeaderSize)
        {
            return null;
        }

        _ = Interlocked.Increment(ref _CacheMisses);
        byte[] diskBuffer = GC.AllocateUninitializedArray<byte>(byteLength);
        if (!_Storage.TryReadBlock(fileOffset, diskBuffer))
        {
            return null;
        }

        if (!SpillBlockFormat.TryVerifyBlock(diskBuffer))
        {
            corrupted = true;
            _ = Interlocked.Increment(ref _CorruptedBlocks);
            return null;
        }

        _AdmitSpilledBlockIfEligible(blockIndex, diskBuffer);
        if (diskBuffer.Length <= _BlockSize)
        {
            SpillThreadMemo.Remember(_OwnerId, blockIndex, diskBuffer);
        }

        return diskBuffer;
    }

    /// <summary>Converts a byte count into positive KiB units (rounding up) for 2Q weighting.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int _WeighBytes(int byteLength) => Math.Max(1, (byteLength + 1023) >> 10);

    #endregion

    #region Disposal and helpers

    /// <summary>Closes spill storage (draining active reads via <see cref="ReaderGate"/>) and clears cached
    /// buffers.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _Disposed, 1) != 0)
        {
            return;
        }

        SpillThreadMemo.ForgetOwner(_OwnerId);
        _Storage.Dispose();
        lock (_CacheLock)
        {
            _BlockCache.Clear();
            Volatile.Write(ref _CachedWeightKiB, 0);
        }
    }

    /// <summary>Computes the default temporary spill directory, scoped per user on Unix so shared <c>/tmp</c> cannot
    /// be pre-created by another local user.</summary>
    private static string _DefaultSpillDirectory()
    {
        if (OperatingSystem.IsWindows())
        {
            return Path.Combine(Path.GetTempPath(), "NetworkInspector.Spill");
        }

        string user = Environment.UserName;
        StringBuilder safe = new(user.Length);
        for (int i = 0; i < user.Length; i++)
        {
            char ch = user[i];
            if (char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-')
            {
                _ = safe.Append(ch);
            }
        }

        string suffix = safe.Length > 0
            ? safe.ToString()
            : Invariant($"pid-{Environment.ProcessId}");
        return Path.Combine(Path.GetTempPath(), Invariant($"NetworkInspector.Spill.{suffix}"));
    }

    /// <summary>Weighs block arrays in rounded-up KiB units so <see cref="TwoQueueCache{TKey, TValue}"/> supports
    /// budgets up to 2,047 GiB.</summary>
    private sealed class SpillBlockKiBWeigher : IWeigher<int, byte[]>
    {
        /// <inheritdoc/>
        public int Weigh(int key, byte[] value) => _WeighBytes(value.Length);
    }

    #endregion
}
