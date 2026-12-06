// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Pages;

/// <summary>One row of the Gallery's lists.</summary>
/// <param name="Number">The 1-based row number.</param>
public sealed record GalleryRow(long Number)
{
    /// <summary>The text of the row's second column.</summary>
    public string Text => Invariant($"Item {Number:N0}");
}

/// <summary>The fixed rows of the Gallery's lists: <see cref="RowCount"/> rows, never replaced. Thread-safe: immutable
/// after
/// construction.</summary>
/// <remarks>The base's snapshot source is internal to the base; this is the sample's smallest source over an
/// array.</remarks>
public sealed class GalleryRows : RowSource<GalleryRow>
{
    /// <summary>How many rows the Gallery's lists hold.</summary>
    internal const int RowCount = 100;

    /// <summary>The rows, in order.</summary>
    private readonly GalleryRow[] _Rows;

    /// <summary>Creates the rows 1 to <see cref="RowCount"/>.</summary>
    /// <param name="messages">Where a throwing change handler is reported (the base contract of a row source).</param>
    public GalleryRows(IMessageSink messages)
        : base(messages)
    {
        _Rows = new GalleryRow[RowCount];
        for (int index = 0; index < RowCount; index++)
        {
            _Rows[index] = new GalleryRow(index + 1);
        }
    }

    /// <inheritdoc/>
    public override long Count => RowCount;

    /// <inheritdoc/>
    public override long Generation => 1;

    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(long first, Memory<GalleryRow> buffer, CancellationToken cancellationToken)
    {
        // A read past the end copies nothing; first is in [0, RowCount) for every row the list asks for.
        if (first < 0 || first >= RowCount)
        {
            return ValueTask.FromResult(0);
        }

        int count = (int)Math.Min(buffer.Length, RowCount - first);
        _Rows.AsSpan((int)first, count).CopyTo(buffer.Span);
        return ValueTask.FromResult(count);
    }

    /// <inheritdoc/>
    public override bool TryFind(GalleryRow item, out long row)
    {
        ArgumentNullException.ThrowIfNull(item);
        row = item.Number is >= 1 and <= RowCount
            ? item.Number - 1
            : -1;
        return row >= 0;
    }
}
