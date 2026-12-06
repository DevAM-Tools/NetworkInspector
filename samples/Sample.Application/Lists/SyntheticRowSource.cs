// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Lists;

/// <summary>The sort orders of the synthetic list (the sort request of Step 24 picks one).</summary>
public enum SyntheticSort : byte
{
    /// <summary>By number.</summary>
    None,

    /// <summary>By size, then by number.</summary>
    SizeAscending,

    /// <summary>By size descending, then by number descending.</summary>
    SizeDescending,
}

/// <summary>
/// A computed row source of up to 10^10 rows: a settable count, a sort by size computed arithmetically, and a fault
/// switch that
/// fails every read meeting rows 100 to 109 with <c>disk gone</c>.
/// </summary>
/// <remarks>Thread safety: thread-safe; the state is one immutable snapshot swapped with <see cref="Volatile"/>, and
/// reads compute
/// rows from it and complete synchronously. Sorted mapping: sizes repeat every 1,460 numbers, so for a count C with
/// q = C / 1,460 and r = C % 1,460 the first r sizes have q + 1 rows and the others q; a sorted position maps to (size
/// class,
/// index in class) and back without any table.</remarks>
public sealed class SyntheticRowSource : RowSource<SampleRow>
{
    /// <summary>The sizes in one cycle.</summary>
    private const long _Cycle = 1460;

    /// <summary>The first failing row of the fault switch.</summary>
    private const long _FaultFirst = 100;

    /// <summary>The last failing row of the fault switch.</summary>
    private const long _FaultLast = 109;

    /// <summary>The state now.</summary>
    private _State _Now = new(1_000, 0, SyntheticSort.None, false);

    /// <summary>Creates the source with 1,000 rows.</summary>
    /// <param name="messages">Where a failing notice handler is reported.</param>
    public SyntheticRowSource(IMessageSink messages)
        : base(messages)
    {
    }

    /// <inheritdoc/>
    public override long Count => Volatile.Read(ref _Now).Count;

    /// <inheritdoc/>
    public override long Generation => Volatile.Read(ref _Now).Generation;

    /// <summary>The sort now.</summary>
    public SyntheticSort Sort => Volatile.Read(ref _Now).Sort;

    /// <summary>Whether reads meeting rows 100 to 109 fail.</summary>
    public bool Faulty => Volatile.Read(ref _Now).Faulty;

    /// <summary>Sets the count; the rows are replaced (generation + 1).</summary>
    /// <param name="count">0 to <see cref="long.MaxValue"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">A negative count.</exception>
    public void SetCount(long count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        _Publish(static (state, value) => state with { Count = value }, count);
    }

    /// <summary>Sets the sort; the rows are replaced (generation + 1).</summary>
    /// <param name="sort">The sort.</param>
    public void SetSort(SyntheticSort sort) => _Publish(static (state, value) => state with { Sort =
        (SyntheticSort)value }, (long)sort);

    /// <summary>Turns the fault switch on or off; the rows stay (a Retry reads them again).</summary>
    /// <param name="faulty">Whether reads meeting rows 100 to 109 fail.</param>
    public void SetFaulty(bool faulty)
    {
        _State state = Volatile.Read(ref _Now);
        Volatile.Write(ref _Now, state with { Faulty = faulty });
    }

    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(long first, Memory<SampleRow> buffer, CancellationToken cancellationToken)
    {
        _State state = Volatile.Read(ref _Now);
        if (first < 0 || first >= state.Count)
        {
            return ValueTask.FromResult(0);
        }

        int rows = (int)Math.Min(buffer.Length, state.Count - first);
        if (state.Faulty && first <= _FaultLast && first + rows > _FaultFirst)
        {
            return ValueTask.FromException<int>(new IOException("disk gone"));
        }

        Span<SampleRow> target = buffer.Span;
        for (int i = 0; i < rows; i++)
        {
            target[i] = new SampleRow(NumberAt(first + i, state.Count, state.Sort));
        }

        return ValueTask.FromResult(rows);
    }

    /// <inheritdoc/>
    public override bool TryFind(SampleRow item, out long row)
    {
        _State state = Volatile.Read(ref _Now);
        row = item.Number >= 0 && item.Number < state.Count
            ? RowOf(item.Number, state.Count, state.Sort)
            : -1;
        return row >= 0;
    }

    /// <summary>The number shown at a row for a count and sort.</summary>
    /// <param name="row">The row, below <paramref name="count"/>.</param>
    /// <param name="count">The count.</param>
    /// <param name="sort">The sort.</param>
    /// <returns>The number.</returns>
    internal static long NumberAt(long row, long count, SyntheticSort sort)
    {
        if (sort == SyntheticSort.None)
        {
            return row;
        }

        // Descending is ascending read from the end.
        long ascending = sort == SyntheticSort.SizeAscending
            ? row
            : count - 1 - row;
        long q = count / _Cycle;
        long r = count % _Cycle;
        long large = r * (q + 1);
        (long size, long index) = ascending < large
            ? (ascending / (q + 1), ascending % (q + 1))
            : (r + ((ascending - large) / q), (ascending - large) % q);
        return size + (index * _Cycle);
    }

    /// <summary>The row of a number for a count and sort: the inverse of <see cref="NumberAt"/>.</summary>
    /// <param name="number">The number, below <paramref name="count"/>.</param>
    /// <param name="count">The count.</param>
    /// <param name="sort">The sort.</param>
    /// <returns>The row.</returns>
    internal static long RowOf(long number, long count, SyntheticSort sort)
    {
        if (sort == SyntheticSort.None)
        {
            return number;
        }

        long q = count / _Cycle;
        long r = count % _Cycle;
        long size = number % _Cycle;
        long index = number / _Cycle;
        long ascending = size < r
            ? (size * (q + 1)) + index
            : (r * (q + 1)) + ((size - r) * q) + index;
        return sort == SyntheticSort.SizeAscending
            ? ascending
            : count - 1 - ascending;
    }

    /// <summary>Publishes a changed state with the next generation and raises the replace notice.</summary>
    /// <param name="change">Builds the new state.</param>
    /// <param name="value">The value of the change.</param>
    private void _Publish(Func<_State, long, _State> change, long value)
    {
        _State state = Volatile.Read(ref _Now);
        _State next = change(state, value) with { Generation = state.Generation + 1 };
        Volatile.Write(ref _Now, next);
        RaiseChanged(new RowSourceChange(next.Count, next.Generation, true));
    }

    /// <summary>One immutable state.</summary>
    /// <param name="Count">The count.</param>
    /// <param name="Generation">The generation.</param>
    /// <param name="Sort">The sort.</param>
    /// <param name="Faulty">The fault switch.</param>
    private sealed record _State(long Count, long Generation, SyntheticSort Sort, bool Faulty);
}
