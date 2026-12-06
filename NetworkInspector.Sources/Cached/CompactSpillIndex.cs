// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Cached;

/// <summary>
/// Per-block metadata entry inside <see cref="CompactSpillIndex"/>.
/// </summary>
/// <remarks>
/// <see cref="VirtualStart"/> is immutable once published. On disk spill, the single writer writes
/// <see cref="ByteLength"/> and <see cref="FileOffset"/> with release semantics before clearing
/// <see cref="UnspilledBuffer"/> to <see langword="null"/>, so concurrent readers that observe a <see langword="null"/>
/// buffer always see a published disk offset and length.
/// </remarks>
internal struct SpillBlockMeta
{
    /// <summary>Virtual stream offset corresponding to byte <see cref="SpillBlockFormat.HeaderSize"/> of this
    /// block.</summary>
    internal long VirtualStart;

    /// <summary>Byte offset of the sealed block inside the spill file, or <c>-1</c> while resident only in
    /// RAM.</summary>
    internal long FileOffset;

    /// <summary>Total sealed block byte length (<see cref="SpillBlockFormat.HeaderSize"/> + used record bytes), or
    /// <c>0</c> while active.</summary>
    internal int ByteLength;

    /// <summary>
    /// Resident block buffer while the block is active or unspilled in RAM; cleared to <see langword="null"/> only
    /// after
    /// <see cref="FileOffset"/> and <see cref="ByteLength"/> are published.
    /// </summary>
    internal byte[]? UnspilledBuffer;
}

/// <summary>
/// Lock-free single-writer / multi-reader index mapping dense <see cref="FrameId"/> values to spill block indices and
/// in-block record offsets in under 2 bytes per frame on ordinary captures.
/// </summary>
/// <remarks>
/// <para>
/// Stores monotonically increasing virtual record offsets in <see cref="PackedLongSequence"/> (typically 0.4–1.8 B per
/// frame) and maps virtual offsets back to blocks in O(1) via a region lookup table indexed by
/// <c>virtualOffset &gt;&gt; _RegionShift</c>.
/// </para>
/// <para>
/// <b>Thread-safety:</b> Single writer (<see cref="AddBlock"/>, <see cref="AppendFrame"/>,
/// <see cref="MarkBlockSpilled"/>);
/// any number of concurrent readers (<see cref="TryLocate"/>, <see cref="ReadBlockLocation"/>, <see cref="Count"/>).
/// </para>
/// </remarks>
/// <seealso cref="PackedLongSequence"/>
/// <seealso cref="SpillBlockFormat"/>
internal sealed class CompactSpillIndex
{
    #region Constants and configuration

    /// <summary>Log₂ of <see cref="SpillBlockMeta"/> entries per chunk (4,096 blocks per chunk).</summary>
    private const int _BlockChunkShift = 12;

    /// <summary>Mask of a slot inside a block metadata chunk.</summary>
    private const int _BlockChunkMask = (1 << _BlockChunkShift) - 1;

    /// <summary>Log₂ of region lookup entries per chunk (16,384 regions = 64 KiB per chunk).</summary>
    private const int _RegionChunkShift = 14;

    /// <summary>Mask of a slot inside a region lookup chunk.</summary>
    private const int _RegionChunkMask = (1 << _RegionChunkShift) - 1;

    /// <summary>Cached static factory for block metadata chunks (avoids closure allocations).</summary>
    private static readonly Func<SpillBlockMeta[]> _NewBlockChunk = static () => new SpillBlockMeta[1
        << _BlockChunkShift];

    /// <summary>Cached static factory for region-to-block lookup chunks (avoids closure allocations).</summary>
    private static readonly Func<int[]> _NewRegionChunk = static () => new int[1 << _RegionChunkShift];

    /// <summary>Bit-sliced frame-of-reference sequence holding one virtual offset per published frame id.</summary>
    private readonly PackedLongSequence _VirtualOffsets = new();

    /// <summary>Chunked table of per-block metadata; single writer allocates, readers access up to
    /// <see cref="_BlockCount"/>.</summary>
    private readonly ChunkedOuterArray<SpillBlockMeta[]> _Blocks = new(_BlockChunkShift);

    /// <summary>
    /// Region-to-first-block lookup table. Entry <c>r</c> holds the smallest block index whose frame starts at or
    /// crosses
    /// into region <c>r</c>, keeping block resolution O(1) instead of O(log blocks).
    /// </summary>
    private readonly ChunkedOuterArray<int[]> _RegionFirstBlock = new(_RegionChunkShift);

    /// <summary>Right-shift turning a virtual offset into a region index (<c>Log2(blockSize)</c>, at least
    /// 14).</summary>
    private readonly int _RegionShift;

    /// <summary>Number of published blocks. Release-written after populating <see cref="_Blocks"/>.</summary>
    private volatile int _BlockCount;

    /// <summary>Number of populated region entries in <see cref="_RegionFirstBlock"/>.</summary>
    private volatile int _FilledRegionCount;

    /// <summary>Creates a compact index tuned for blocks of <paramref name="blockSize"/> bytes.</summary>
    /// <param name="blockSize">Configured spill block size in bytes (at least
    /// <see cref="CachedFrameSourceOptions.MinSpillBlockSize"/>).</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="blockSize"/> is less than <see cref="CachedFrameSourceOptions.MinSpillBlockSize"/>.
    /// </exception>
    internal CompactSpillIndex(int blockSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(blockSize, CachedFrameSourceOptions.MinSpillBlockSize);
        _RegionShift = BitOperations.Log2((uint)blockSize);
    }

    #endregion

    #region Properties

    /// <summary>Number of published frames. Safe from any thread.</summary>
    internal int Count => _VirtualOffsets.Count;

    /// <summary>Number of registered blocks. Safe from any thread.</summary>
    internal int BlockCount => _BlockCount;

    /// <summary>
    /// Estimated index memory in bytes (packed frame offsets plus allocated block metadata and region-map entries).
    /// Safe to read from any thread for diagnostics.
    /// </summary>
    internal long EstimatedBytes
    {
        get
        {
            int blocks = _BlockCount;
            int regions = _FilledRegionCount;
            return _VirtualOffsets.UsedBytes
                + ((long)blocks * Unsafe.SizeOf<SpillBlockMeta>())
                + ((long)regions * sizeof(int));
        }
    }

    #endregion

    #region Writer operations

    /// <summary>Registers a new block starting at <paramref name="virtualStart"/> with its initial RAM buffer. Single
    /// writer.</summary>
    /// <param name="virtualStart">Monotonically non-decreasing virtual offset where byte 16 of the block
    /// begins.</param>
    /// <param name="buffer">Backing byte array holding the active/unspilled block.</param>
    /// <returns>The dense zero-based index assigned to the new block.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="buffer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="virtualStart"/> is negative.</exception>
    internal int AddBlock(long virtualStart, byte[] buffer)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(virtualStart);
        ArgumentNullException.ThrowIfNull(buffer);

        int blockIndex = _BlockCount;
        ArrayIndexIdRange.ThrowIfInvalidNextIndex(blockIndex, "spill block");

        SpillBlockMeta[] chunk = _Blocks.GetOrAllocateChunk(blockIndex >> _BlockChunkShift, _NewBlockChunk);
        ref SpillBlockMeta meta = ref chunk[blockIndex & _BlockChunkMask];
        meta.VirtualStart = virtualStart;
        meta.FileOffset = -1;
        meta.ByteLength = 0;
        Volatile.Write(ref meta.UnspilledBuffer, buffer);

        // Publish block metadata before any frame can reference this block index.
        _BlockCount = blockIndex + 1;
        return blockIndex;
    }

    /// <summary>Publishes one frame at <paramref name="virtualOffset"/> inside <paramref name="blockIndex"/>. Single
    /// writer.</summary>
    /// <param name="virtualOffset">Virtual offset of the frame record (must be <c>&gt;= VirtualStart</c> of
    /// <paramref name="blockIndex"/>).</param>
    /// <param name="blockIndex">Index of the block containing this frame.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="virtualOffset"/> is negative or
    /// <paramref name="blockIndex"/> is out of range.</exception>
    internal void AppendFrame(long virtualOffset, int blockIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(virtualOffset);
        if ((uint)blockIndex >= (uint)_BlockCount)
        {
            throw new ArgumentOutOfRangeException(nameof(blockIndex), blockIndex, "Block index is not registered.");
        }

        // Perf: populate region-to-block hints BEFORE publishing the offset in PackedLongSequence so every concurrent
        // reader sees region < _FilledRegionCount and resolves the block in O(1) without binary search.
        long regionLong = virtualOffset >> _RegionShift;
        if (regionLong < ArrayIndexIdRange.MaxValue)
        {
            int targetRegion = (int)regionLong;
            int filled = _FilledRegionCount;
            if (targetRegion >= filled)
            {
                for (int r = filled; r <= targetRegion; r++)
                {
                    int[] regionChunk = _RegionFirstBlock.GetOrAllocateChunk(r >> _RegionChunkShift, _NewRegionChunk);
                    regionChunk[r & _RegionChunkMask] = blockIndex;
                }

                _FilledRegionCount = targetRegion + 1;
            }
        }

        _VirtualOffsets.Append(virtualOffset);
    }

    /// <summary>Records the sealed length of an unspilled block while keeping it in RAM. Single writer.</summary>
    /// <param name="blockIndex">Index of the block being sealed.</param>
    /// <param name="sealedByteLength">Total byte length including the 16-byte block header.</param>
    internal void SealBlockInRam(int blockIndex, int sealedByteLength)
    {
        SpillBlockMeta[] chunk = _Blocks.GetChunk(blockIndex >> _BlockChunkShift)!; // Block was registered by AddBlock.
        Volatile.Write(ref chunk[blockIndex & _BlockChunkMask].ByteLength, sealedByteLength);
    }

    /// <summary>
    /// Publishes the on-disk location of <paramref name="blockIndex"/> and optionally clears its unspilled RAM pointer.
    /// Single writer.
    /// </summary>
    /// <param name="blockIndex">Block that has been written to disk.</param>
    /// <param name="fileOffset">Non-negative file offset of the sealed block.</param>
    /// <param name="sealedByteLength">Total sealed block byte length.</param>
    internal void MarkBlockSpilled(int blockIndex, long fileOffset, int sealedByteLength)
    {
        SpillBlockMeta[] chunk = _Blocks.GetChunk(blockIndex >> _BlockChunkShift)!; // Block was registered by AddBlock.
        ref SpillBlockMeta meta = ref chunk[blockIndex & _BlockChunkMask];

        // Invariant: ByteLength and FileOffset MUST be published before UnspilledBuffer becomes null, so any reader
        // that
        // observes a null UnspilledBuffer is guaranteed to read a valid disk location.
        Volatile.Write(ref meta.ByteLength, sealedByteLength);
        Volatile.Write(ref meta.FileOffset, fileOffset);
        Volatile.Write(ref meta.UnspilledBuffer, null);
    }

    /// <summary>Returns the unspilled RAM buffer of <paramref name="blockIndex"/>, or <see langword="null"/> if
    /// spilled.</summary>
    /// <param name="blockIndex">Registered block index.</param>
    /// <returns>The resident RAM buffer, or <see langword="null"/>.</returns>
    internal byte[]? GetUnspilledBuffer(int blockIndex)
    {
        SpillBlockMeta[] chunk = _Blocks.GetChunk(blockIndex
            >> _BlockChunkShift)!; // Caller passes a registered block index.
        return Volatile.Read(ref chunk[blockIndex & _BlockChunkMask].UnspilledBuffer);
    }

    /// <summary>Returns the sealed byte length of <paramref name="blockIndex"/>.</summary>
    /// <param name="blockIndex">Registered block index.</param>
    /// <returns>The sealed length in bytes.</returns>
    internal int GetSealedByteLength(int blockIndex)
    {
        SpillBlockMeta[] chunk = _Blocks.GetChunk(blockIndex
            >> _BlockChunkShift)!; // Caller passes a registered block index.
        return Volatile.Read(ref chunk[blockIndex & _BlockChunkMask].ByteLength);
    }

    #endregion

    #region Reader lookups

    /// <summary>
    /// Locates the block index and in-block record byte offset for <paramref name="frameId"/>. Lock-free and safe on
    /// any thread.
    /// </summary>
    /// <param name="frameId">Requested frame identifier.</param>
    /// <param name="blockIndex">Resolved zero-based block index when returning <see langword="true"/>.</param>
    /// <param name="recordOffsetInBlock">Byte offset of the 20-byte record header inside the block buffer.</param>
    /// <returns><see langword="true"/> when <paramref name="frameId"/> is indexed; <see langword="false"/>
    /// otherwise.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryLocate(int frameId, out int blockIndex, out int recordOffsetInBlock)
    {
        if (!_VirtualOffsets.TryGetCached(frameId, out long virtualOffset))
        {
            blockIndex = -1;
            recordOffsetInBlock = 0;
            return false;
        }

        int blocks = _BlockCount;
        if (blocks <= 0)
        {
            blockIndex = -1;
            recordOffsetInBlock = 0;
            return false;
        }

        int resolved = _ResolveBlockIndex(virtualOffset, blocks);
        long virtualStart = _GetBlockVirtualStart(resolved);
        long relative = virtualOffset - virtualStart;
        if (relative < 0 || relative > int.MaxValue - SpillBlockFormat.HeaderSize)
        {
            blockIndex = -1;
            recordOffsetInBlock = 0;
            return false;
        }

        blockIndex = resolved;
        recordOffsetInBlock = SpillBlockFormat.HeaderSize + (int)relative;
        return true;
    }

    /// <summary>Reads a consistent snapshot of a block's RAM buffer or disk coordinates. Lock-free and safe on any
    /// thread.</summary>
    /// <param name="blockIndex">Registered block index returned by <see cref="TryLocate"/>.</param>
    /// <param name="ramBuffer">Non-null when the block is still resident in RAM (active or unspilled).</param>
    /// <param name="fileOffset">On-disk byte offset when <paramref name="ramBuffer"/> is
    /// <see langword="null"/>.</param>
    /// <param name="byteLength">Total sealed block byte length when <paramref name="ramBuffer"/> is
    /// <see langword="null"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ReadBlockLocation(int blockIndex, out byte[]? ramBuffer, out long fileOffset, out int byteLength)
    {
        SpillBlockMeta[] chunk = _Blocks.GetChunk(blockIndex
            >> _BlockChunkShift)!; // blockIndex < _BlockCount was verified by caller.
        ref SpillBlockMeta meta = ref chunk[blockIndex & _BlockChunkMask];

        // Acquire-read UnspilledBuffer first: if null, MarkBlockSpilled already released ByteLength and FileOffset.
        ramBuffer = Volatile.Read(ref meta.UnspilledBuffer);
        if (ramBuffer is not null)
        {
            fileOffset = -1;
            byteLength = 0;
            return;
        }

        fileOffset = Volatile.Read(ref meta.FileOffset);
        byteLength = Volatile.Read(ref meta.ByteLength);
    }

    /// <summary>Resolves <paramref name="virtualOffset"/> to its owning block index in O(1) via the region
    /// table.</summary>
    /// <param name="virtualOffset">Monotonic virtual offset of a published frame.</param>
    /// <param name="blockCount">Acquired snapshot of <see cref="_BlockCount"/>.</param>
    /// <returns>The zero-based block index owning <paramref name="virtualOffset"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int _ResolveBlockIndex(long virtualOffset, int blockCount)
    {
        long regionLong = virtualOffset >> _RegionShift;
        int filled = _FilledRegionCount;
        if (regionLong < filled)
        {
            int region = (int)regionLong;
            int[] regionChunk = _RegionFirstBlock.GetChunk(region
                >> _RegionChunkShift)!; // region < _FilledRegionCount guarantees chunk exists.
            int candidate = regionChunk[region & _RegionChunkMask];

            // Advance at most 1-2 blocks when multiple blocks start inside the same region.
            while (candidate + 1 < blockCount && _GetBlockVirtualStart(candidate + 1) <= virtualOffset)
            {
                candidate++;
            }

            return candidate;
        }

        return _BinarySearchBlock(virtualOffset, blockCount);
    }

    /// <summary>Fallback binary search when a capture exceeds 32 TiB of virtual offsets with limits disabled.</summary>
    /// <param name="virtualOffset">Target virtual offset.</param>
    /// <param name="blockCount">Acquired block count.</param>
    /// <returns>The largest block index whose <see cref="SpillBlockMeta.VirtualStart"/> is at most
    /// <paramref name="virtualOffset"/>.</returns>
    private int _BinarySearchBlock(long virtualOffset, int blockCount)
    {
        int low = 0;
        int high = blockCount - 1;
        while (low < high)
        {
            int mid = low + ((high - low + 1) >> 1);
            if (_GetBlockVirtualStart(mid) <= virtualOffset)
            {
                low = mid;
            }
            else
            {
                high = mid - 1;
            }
        }

        return low;
    }

    /// <summary>Reads the immutable <see cref="SpillBlockMeta.VirtualStart"/> of
    /// <paramref name="blockIndex"/>.</summary>
    /// <param name="blockIndex">Block index strictly below the acquired <see cref="_BlockCount"/>.</param>
    /// <returns>The block's starting virtual offset.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private long _GetBlockVirtualStart(int blockIndex)
    {
        SpillBlockMeta[] chunk = _Blocks.GetChunk(blockIndex
            >> _BlockChunkShift)!; // blockIndex < _BlockCount guarantees chunk exists.
        return chunk[blockIndex & _BlockChunkMask].VirtualStart;
    }

    #endregion
}
