// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Pages.Lists;

/// <summary>A row source over an immutable snapshot list that a page replaces when its data changes: optionally kept in
/// the page's
/// order, and optionally narrowed to the items a match function keeps (the shown rows), with the count of the items it
/// hides.</summary>
/// <typeparam name="T">The row type.</typeparam>
/// <remarks>
/// <para>Thread safety: <see cref="Count"/>, <see cref="Generation"/>, <see cref="Total"/>, <see cref="Hidden"/>,
/// <see cref="IsNarrowed"/>, <see cref="All"/>, the reads, and the find read one immutable state published with
/// <see cref="Volatile.Write{T}(ref T, T)"/> (the generation advances with
/// <see cref="Interlocked.Increment(ref long)"/>), so any
/// thread reads them consistently, without a lock. <see cref="Replace"/> and <see cref="Narrow"/> keep the match
/// function between
/// calls, so they belong to one caller at a time: the page's circuit (its dispatcher), which runs them one after the
/// other
/// (rejected: a lock around the two, which no page needs, since each page replaces and narrows on its circuit
/// only).</para>
/// <para>Perf: one array per replace for the rows in order, and while narrowed one more for the shown rows, each of
/// exactly its
/// length (at most ten replaces per second per page); a narrowing walks the snapshot once per replace or change of the
/// match, O(n)
/// for n items. No allocation per read. <see cref="TryFind"/> maps an item to its shown row by the id the page passes,
/// so the
/// selection and the reading place survive a replace; an item the narrowing hides has no row.</para>
/// </remarks>
internal sealed class SnapshotRowSource<T> : RowSource<T>
{
    #region Configuration and state

    /// <summary>The rows the list reads now and what they came from.</summary>
    /// <param name="All">Every item of the last replace, in the source's order.</param>
    /// <param name="Shown">The items the list shows: <paramref name="All"/> itself without a narrowing, else the items
    /// the match kept,
    /// in the same order.</param>
    /// <param name="Narrowed">Whether a match function narrows <paramref name="All"/>.</param>
    private sealed record Rows(T[] All, T[] Shown, bool Narrowed);

    /// <summary>The id of an item.</summary>
    private readonly Func<T, long> _Id;

    /// <summary>The order of the rows, or null to keep the order of each replace.</summary>
    private readonly Comparison<T>? _Order;

    /// <summary>The rows now (published as one reference).</summary>
    private Rows _Now = new([], [], false);

    /// <summary>The match of the narrowing, or null without one; the owner's circuit sets and reads it.</summary>
    private Func<T, bool>? _Match;

    /// <summary>The generation now.</summary>
    private long _Generation;

    /// <summary>Creates the source, empty and without a narrowing.</summary>
    /// <param name="id">The id of an item (unique within one snapshot).</param>
    /// <param name="messages">Where a failing notice handler is reported.</param>
    /// <param name="order">The order of the rows, or null to keep each replace's order. It must be a total order (ties
    /// broken by the
    /// owner, for example by the id), because the sort is not stable: two items that compare equal could swap places
    /// between two
    /// replaces and make the rows jump.</param>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> or <paramref name="messages"/> is
    /// null.</exception>
    internal SnapshotRowSource(Func<T, long> id, IMessageSink messages, Comparison<T>? order = null)
        : base(messages)
    {
        ArgumentNullException.ThrowIfNull(id);
        _Id = id;
        _Order = order;
    }

    /// <inheritdoc/>
    /// <remarks>The shown rows: under a narrowing only the items it keeps.</remarks>
    public override long Count => Volatile.Read(ref _Now).Shown.Length;

    /// <inheritdoc/>
    public override long Generation => Interlocked.Read(ref _Generation);

    /// <summary>The items before the narrowing: every item of the last replace.</summary>
    internal long Total => Volatile.Read(ref _Now).All.Length;

    /// <summary>How many items the narrowing hides; 0 without a narrowing.</summary>
    internal long Hidden
    {
        get
        {
            Rows now = Volatile.Read(ref _Now);
            return now.All.Length - now.Shown.Length;
        }
    }

    /// <summary>Whether a match function narrows the rows (also when it keeps every item).</summary>
    internal bool IsNarrowed => Volatile.Read(ref _Now).Narrowed;

    /// <summary>Every item of the last replace in the source's order, before the narrowing (the page counts its chips
    /// from it).</summary>
    /// <remarks>The array of the published state, read-only to the caller: a replace publishes a new array and never
    /// changes this
    /// one.</remarks>
    internal IReadOnlyList<T> All => Volatile.Read(ref _Now).All;

    #endregion

    #region Replace and narrowing

    /// <summary>Publishes <paramref name="items"/> as the new rows, in the source's order and narrowed by the current
    /// match, and raises
    /// <c>Changed</c> with <c>Replaced = true</c>.</summary>
    /// <param name="items">The rows.</param>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
    /// <remarks>Runs on the owner's circuit (see the type's remarks). Cost: one copy, a sort in O(n log n) with an
    /// order, and one
    /// narrowing pass while narrowed.</remarks>
    internal void Replace(IReadOnlyList<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        T[] all = [.. items];
        if (_Order is { } order)
        {
            Array.Sort(all, order);
        }

        _Publish(all);
    }

    /// <summary>Sets the narrowing and publishes the last replace's items again under it, raising <c>Changed</c> with
    /// <c>Replaced = true</c>.</summary>
    /// <param name="match">Whether an item is shown, or null to show every item. Called once per item and replace or
    /// narrowing on the
    /// owner's circuit; it must not throw (a throw leaves the previous rows and goes to the caller).</param>
    /// <remarks>Runs on the owner's circuit (see the type's remarks).</remarks>
    internal void Narrow(Func<T, bool>? match)
    {
        _Match = match;
        _Publish(Volatile.Read(ref _Now).All);
    }

    /// <summary>Narrows <paramref name="all"/> by the current match and publishes the result as the rows of a new
    /// generation.</summary>
    /// <param name="all">Every item in the source's order; owned by the source from here on (never changed
    /// again).</param>
    /// <remarks>Invariant: the state is built completely before it is published, so a reader on another thread sees the
    /// old rows or
    /// the new ones, never a mix; a throwing match leaves the old rows.</remarks>
    private void _Publish(T[] all)
    {
        Func<T, bool>? match = _Match;
        T[] shown = match is null
            ? all
            : _Kept(all, match);
        Volatile.Write(ref _Now, new Rows(all, shown, match is not null));
        long generation = Interlocked.Increment(ref _Generation);
        RaiseChanged(new RowSourceChange(shown.Length, generation, true));
    }

    /// <summary>The items of <paramref name="all"/> that <paramref name="match"/> keeps, in their order.</summary>
    /// <param name="all">The items.</param>
    /// <param name="match">The narrowing's match.</param>
    /// <returns>A new array of exactly the kept items; empty when none passes.</returns>
    /// <remarks>Perf: the kept items go into a rented buffer first, so the match runs once per item and the result is
    /// one array of
    /// its exact length (rejected: a count pass and a fill pass, which run the match twice; a list, which grows and
    /// copies again). The
    /// buffer is cleared on return when <typeparamref name="T"/> holds references, so the pool keeps no item
    /// alive.</remarks>
    private static T[] _Kept(T[] all, Func<T, bool> match)
    {
        if (all.Length == 0)
        {
            return all;
        }

        T[] buffer = ArrayPool<T>.Shared.Rent(all.Length);
        try
        {
            int kept = 0;
            foreach (T item in all)
            {
                if (match(item))
                {
                    buffer[kept++] = item;
                }
            }

            return buffer.AsSpan(0, kept).ToArray();
        }
        finally
        {
            ArrayPool<T>.Shared.Return(buffer, RuntimeHelpers.IsReferenceOrContainsReferences<T>());
        }
    }

    #endregion

    #region Reads

    /// <inheritdoc/>
    /// <remarks>Reads the shown rows.</remarks>
    public override ValueTask<int> ReadAsync(long first, Memory<T> buffer, CancellationToken cancellationToken)
    {
        // Read the array once: a concurrent Replace publishes a new array and never changes this one.
        // first < Length <= int.MaxValue
        // (an array), so the cast is safe.
        T[] items = Volatile.Read(ref _Now).Shown;
        if (first < 0 || first >= items.Length)
        {
            return ValueTask.FromResult(0);
        }

        int count = (int)Math.Min(buffer.Length, items.Length - first);
        items.AsSpan((int)first, count).CopyTo(buffer.Span);
        return ValueTask.FromResult(count);
    }

    /// <inheritdoc/>
    /// <remarks>Finds the item among the shown rows: an item the narrowing hides has no row.</remarks>
    public override bool TryFind(T item, out long row)
    {
        T[] items = Volatile.Read(ref _Now).Shown;
        long id = _Id(item);
        for (int i = 0; i < items.Length; i++)
        {
            if (_Id(items[i]) == id)
            {
                row = i;
                return true;
            }
        }

        row = -1;
        return false;
    }

    #endregion
}
