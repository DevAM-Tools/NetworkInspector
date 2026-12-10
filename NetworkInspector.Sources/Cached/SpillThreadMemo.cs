// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Cached;

/// <summary>
/// Lock-free per-thread 4-way memo of recently read spilled blocks, keyed by a process-unique owner ID and block index.
/// Eliminates shared-cache lock acquisitions and allocations during sequential
/// <see cref="CachedFrameSource.FrameById"/>
/// walks across frames inside the same 64 KiB block.
/// </summary>
/// <remarks>
/// <para>
/// <b>Leak prevention:</b> Entries store only a numeric <see cref="long"/> owner ID (from <see cref="NewOwner"/>) and
/// the immutable <see cref="byte"/> array of one sealed block, never a reference to <see cref="TieredSpillBackend"/> or
/// <see cref="CachedFrameSource"/>. A disposed source's entries are never matched again and are overwritten
/// round-robin.
/// </para>
/// <para><b>Thread-safety:</b> Each instance belongs exclusively to one thread via
/// <see cref="ThreadStaticAttribute"/>.</para>
/// </remarks>
/// <seealso cref="TieredSpillBackend"/>
internal sealed class SpillThreadMemo
{
    #region Constants and state

    /// <summary>
    /// Number of block slots kept per thread (power of two so victim wrap uses a bitmask). Constant internal tuning
    /// value.
    /// </summary>
    internal const int Ways = 4;

    /// <summary>Thread-local memo instance created lazily on the first block read on a thread.</summary>
    [ThreadStatic]
    private static SpillThreadMemo? _Current;

    /// <summary>Monotonic process-unique owner ID counter (starts at 1 so 0 denotes an empty slot).</summary>
    private static long _LastOwnerId;

    /// <summary>Fixed 4-way slot table scanned linearly on the owning thread.</summary>
    private readonly Entry[] _Entries = new Entry[Ways];

    /// <summary>Index of the most recently hit or populated way so sequential walks hit on the first check.</summary>
    private int _LastWay;

    /// <summary>Round-robin victim pointer used when claiming a slot for a new owner.</summary>
    private int _Victim;

    #endregion

    #region Lookup and update

    /// <summary>Allocates a process-unique non-zero owner identifier for one <see cref="TieredSpillBackend"/>
    /// instance.</summary>
    /// <returns>A strictly positive owner identifier.</returns>
    internal static long NewOwner() => Interlocked.Increment(ref _LastOwnerId);

    /// <summary>Checks whether the calling thread's memo holds <paramref name="blockIndex"/> for
    /// <paramref name="ownerId"/>.</summary>
    /// <param name="ownerId">Owner identifier obtained from <see cref="NewOwner"/>.</param>
    /// <param name="blockIndex">Zero-based spill block index.</param>
    /// <param name="buffer">The cached immutable block buffer on hit; <see langword="null"/> on miss.</param>
    /// <returns><see langword="true"/> on a lock-free memo hit; <see langword="false"/> otherwise.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryGet(long ownerId, int blockIndex, [NotNullWhen(true)] out byte[]? buffer)
    {
        SpillThreadMemo? current = _Current;
        if (current is null)
        {
            buffer = null;
            return false;
        }

        return current._TryGet(ownerId, blockIndex, out buffer);
    }

    /// <summary>Stores <paramref name="buffer"/> for (<paramref name="ownerId"/>, <paramref name="blockIndex"/>) in the
    /// calling thread's memo.</summary>
    /// <param name="ownerId">Owner identifier obtained from <see cref="NewOwner"/>.</param>
    /// <param name="blockIndex">Zero-based spill block index.</param>
    /// <param name="buffer">Immutable verified sealed block buffer.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Remember(long ownerId, int blockIndex, byte[] buffer)
    {
        _Current ??= new();
        _Current._Remember(ownerId, blockIndex, buffer);
    }

    /// <summary>Clears any memo entry owned by <paramref name="ownerId"/> on the calling thread so disposed backends do
    /// not retain block buffers on the disposing thread.</summary>
    /// <param name="ownerId">Owner identifier to evict from the calling thread's memo.</param>
    internal static void ForgetOwner(long ownerId)
    {
        SpillThreadMemo? current = _Current;
        if (current is null)
        {
            return;
        }

        Entry[] entries = current._Entries;
        for (int way = 0; way < entries.Length; way++)
        {
            if (entries[way].OwnerId == ownerId)
            {
                entries[way] = default;
            }
        }
    }

    /// <summary>Instance fast-path lookup checking <see cref="_LastWay"/> before scanning the remaining ways.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool _TryGet(long ownerId, int blockIndex, [NotNullWhen(true)] out byte[]? buffer)
    {
        Entry[] entries = _Entries;
        int last = _LastWay;
        if (entries[last].OwnerId == ownerId && entries[last].BlockIndex == blockIndex)
        {
            buffer = entries[last].Buffer;
            return buffer is not null;
        }

        for (int way = 0; way < entries.Length; way++)
        {
            if (entries[way].OwnerId == ownerId && entries[way].BlockIndex == blockIndex)
            {
                _LastWay = way;
                buffer = entries[way].Buffer;
                return buffer is not null;
            }
        }

        buffer = null;
        return false;
    }

    /// <summary>Reuses this owner's existing way if present, otherwise claims the next round-robin victim
    /// way.</summary>
    private void _Remember(long ownerId, int blockIndex, byte[] buffer)
    {
        Entry[] entries = _Entries;
        int way = -1;
        for (int candidate = 0; candidate < entries.Length; candidate++)
        {
            if (entries[candidate].OwnerId == ownerId)
            {
                way = candidate;
                break;
            }
        }

        if (way < 0)
        {
            way = _Victim;
            _Victim = (way + 1) & (Ways - 1);
        }

        entries[way] = new Entry(ownerId, blockIndex, buffer);
        _LastWay = way;
    }

    #endregion

    #region Nested types

    /// <summary>One thread-local memo slot holding an owner ID, block index, and immutable block buffer.</summary>
    /// <param name="ownerId">Process-unique backend owner identifier (0 when empty).</param>
    /// <param name="blockIndex">Zero-based block index.</param>
    /// <param name="buffer">Immutable sealed block bytes.</param>
    private struct Entry(long ownerId, int blockIndex, byte[]? buffer)
    {
        /// <summary>Process-unique backend owner identifier.</summary>
        public long OwnerId = ownerId;

        /// <summary>Zero-based block index.</summary>
        public int BlockIndex = blockIndex;

        /// <summary>Immutable sealed block buffer.</summary>
        public byte[]? Buffer = buffer;
    }

    #endregion
}
