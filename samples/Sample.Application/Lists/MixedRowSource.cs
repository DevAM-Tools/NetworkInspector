// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Lists;

/// <summary>A computed source of rows that show one, two, or three text lines (<c>1 + row % 3</c>): the mixed-height
/// list.</summary>
/// <remarks>Thread safety: immutable after construction; reads compute rows and complete synchronously.</remarks>
public sealed class MixedRowSource : RowSource<long>
{
    /// <summary>Creates the source.</summary>
    /// <param name="count">The rows (the page offers 1,000 and 1,000,000,000).</param>
    /// <param name="messages">Where a failing notice handler is reported.</param>
    /// <exception cref="ArgumentOutOfRangeException">A negative count.</exception>
    public MixedRowSource(long count, IMessageSink messages)
        : base(messages)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        Count = count;
    }

    /// <inheritdoc/>
    public override long Count { get; }

    /// <inheritdoc/>
    public override long Generation => 0;

    /// <summary>The text lines of a row.</summary>
    /// <param name="row">The row.</param>
    /// <returns>1 to 3.</returns>
    public static int LinesOf(long row) => 1 + (int)(row % 3);

    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(long first, Memory<long> buffer, CancellationToken cancellationToken)
    {
        if (first < 0 || first >= Count)
        {
            return ValueTask.FromResult(0);
        }

        int rows = (int)Math.Min(buffer.Length, Count - first);
        Span<long> target = buffer.Span;
        for (int i = 0; i < rows; i++)
        {
            target[i] = first + i;
        }

        return ValueTask.FromResult(rows);
    }

    /// <inheritdoc/>
    public override bool TryFind(long item, out long row)
    {
        bool found = item >= 0 && item < Count;
        row = found
            ? item
            : -1;
        return found;
    }
}
