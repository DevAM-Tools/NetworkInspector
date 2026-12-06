// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Rows;

/// <summary>
/// An append-only list of up to 2^48 values: one writer appends, any number of readers read below <see cref="Count"/>.
/// Values never
/// move once written. Thread-safe for one writer and many readers without any lock.
/// </summary>
/// <typeparam name="T">The value type.</typeparam>
/// <remarks>Layout: chunks of 65,536 values; a directory block holds 65,536 chunk references; the top array holds
/// 65,536 directory
/// blocks. Every array is allocated on demand by the writer (an empty store holds no array).
/// <para>Invariant: the writer stores the value (and any new block or chunk reference) first, then publishes the count
/// with
/// <c>Volatile.Write</c>; a reader loads the count with <c>Volatile.Read</c> and reads only
/// below it, so it never sees an unwritten or torn value, also for structs larger than a word.</para>
/// <para>Perf: an append is one array store and one volatile store; a read copies whole chunk spans. The count lives on
/// its own
/// cache line (a 128-byte padded struct), so readers that poll it do not slow the writer's other fields.</para>
/// <para>Omitted validation: a second concurrent writer is not detected (an interlocked check per append would cost
/// every append);
/// the caller guarantees one writer.</para>
/// <para>Architecture: docs/architecture.md § BaseApp.Core (rows).</para></remarks>
/// <seealso cref="GrowingStoreRowSource{T}"/>
public sealed class GrowingStore<T>
{
    #region State

    /// <summary>The bits of an offset inside a chunk, of a slot inside a block, and of a block in the top
    /// array.</summary>
    private const int _Bits = 16;

    /// <summary>Values per chunk, chunks per block, blocks in the top array.</summary>
    private const int _Fanout = 1 << _Bits;

    /// <summary>The mask of an offset or a slot.</summary>
    private const long _Mask = _Fanout - 1;

    /// <summary>The most values: 2^48.</summary>
    internal const long Capacity = 1L << (3 * _Bits);

    /// <summary>The published count, alone on its cache line.</summary>
    private PaddedCount _Count;

    /// <summary>The top array of directory blocks, or null while empty. Written by the writer before the count that
    /// needs it.</summary>
    private T[][]?[]? _Top;

    /// <summary>The writer's current chunk (where the next value goes), so an append does not walk the
    /// directory.</summary>
    private T[]? _Current;

    /// <summary>The writer's own count (the next index); published to readers through <see cref="_Count"/>.</summary>
    private long _Next;

    /// <summary>The number of values readers may read.</summary>
    public long Count => Volatile.Read(ref _Count.Value);

    #endregion

    #region Write

    /// <summary>Appends one value (writer only).</summary>
    /// <param name="item">The value.</param>
    /// <exception cref="InvalidOperationException">The store holds 2^48 values.</exception>
    public void Append(T item)
    {
        long index = _Next;
        int offset = (int)(index & _Mask);
        T[]? chunk = _Current;
        if (offset == 0 || chunk is null)
        {
            chunk = _NewChunk(index);
        }

        chunk[offset] = item;
        _Next = index + 1;

        // Value first, then the count: a reader that sees the count sees the value.
        Volatile.Write(ref _Count.Value, index + 1);
    }

    /// <summary>Appends values (writer only); copies chunk by chunk and publishes the count once at the end.</summary>
    /// <param name="items">The values.</param>
    /// <exception cref="InvalidOperationException">The values would pass 2^48.</exception>
    public void AppendRange(ReadOnlySpan<T> items)
    {
        if (items.IsEmpty)
        {
            return;
        }

        long index = _Next;
        if (Capacity - index < items.Length)
        {
            throw new InvalidOperationException(Invariant($"The store holds {index} values; {items.Length} more would pass its capacity of 2^48."));
        }

        while (!items.IsEmpty)
        {
            int offset = (int)(index & _Mask);
            T[]? chunk = _Current;
            if (offset == 0 || chunk is null)
            {
                chunk = _NewChunk(index);
            }

            int n = Math.Min(items.Length, _Fanout - offset);
            items[..n].CopyTo(chunk.AsSpan(offset, n));
            items = items[n..];
            index += n;
        }

        _Next = index;
        Volatile.Write(ref _Count.Value, index);
    }

    /// <summary>Allocates the chunk of <paramref name="index"/> (and its block and the top array when missing) and
    /// makes it current.</summary>
    /// <param name="index">The first index of the chunk.</param>
    /// <returns>The chunk.</returns>
    /// <exception cref="InvalidOperationException">The index is at the capacity.</exception>
    private T[] _NewChunk(long index)
    {
        if (index >= Capacity)
        {
            throw new InvalidOperationException("The store holds 2^48 values, its capacity.");
        }

        (int block, int slot, _) = Split(index);
        T[][]?[] top = _Top ??= new T[][]?[_Fanout];
        T[][] directory = top[block] ??= new T[_Fanout][];
        T[] chunk = directory[slot] ??= new T[_Fanout];
        _Current = chunk;
        return chunk;
    }

    #endregion

    #region Read

    /// <summary>Copies values from <paramref name="first"/> on (readers).</summary>
    /// <param name="first">The first index.</param>
    /// <param name="destination">Where the values go.</param>
    /// <returns>min(destination length, Count − first); 0 when <paramref name="first"/> is at or above the
    /// count.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="first"/> is negative.</exception>
    public int Read(long first, Span<T> destination)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(first);
        long count = Volatile.Read(ref _Count.Value);
        if (first >= count || destination.IsEmpty)
        {
            return 0;
        }

        int total = (int)Math.Min(destination.Length, count - first);
        T[][]?[] top = _Top!; // Non-null: a count above 0 was published after the top array existed.
        int done = 0;
        while (done < total)
        {
            (int block, int slot, int offset) = Split(first + done);
            T[] chunk = top[block]![slot]; // Non-null: below the published count.
            int n = Math.Min(total - done, _Fanout - offset);
            chunk.AsSpan(offset, n).CopyTo(destination.Slice(done, n));
            done += n;
        }

        return total;
    }

    /// <summary>One value (readers).</summary>
    /// <param name="index">The index, below <see cref="Count"/>.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is negative or at or above the count.</exception>
    public T this[long index]
    {
        get
        {
            long count = Volatile.Read(ref _Count.Value);
            if ((ulong)index >= (ulong)count)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, Invariant($"The store holds {count} values."));
            }

            (int block, int slot, int offset) = Split(index);
            return _Top![block]![slot][offset]; // Non-null: below the published count.
        }
    }

    /// <summary>Splits an index into block, slot, and offset.</summary>
    /// <param name="index">The index, below 2^48.</param>
    /// <returns>The parts.</returns>
    internal static (int Block, int Slot, int Offset) Split(long index)
    {
        long chunk = index >> _Bits;
        return ((int)(chunk >> _Bits), (int)(chunk & _Mask), (int)(index & _Mask));
    }

    #endregion
}

/// <summary>A count alone on its cache line (outside the generic store: a generic type cannot have an explicit
/// layout).</summary>
[StructLayout(LayoutKind.Explicit, Size = 128)]
internal struct PaddedCount
{
    /// <summary>The value, in the middle of the 128 bytes.</summary>
    [FieldOffset(64)]
    internal long Value;
}
