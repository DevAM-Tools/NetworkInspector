// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Rows;

/// <summary>A scroll position anchored at a row: the row at the top and how far it is scrolled out of view.</summary>
/// <param name="Row">The top row.</param>
/// <param name="Offset">The pixels of that row above the view.</param>
public readonly record struct ListPosition(long Row, double Offset);

/// <summary>
/// The heights of a list's rows for the scroll bar: a position becomes a fraction of the whole list and back. Positions
/// are
/// anchored at a row, so no total of all heights is needed (decision docs/decisions/list-row-heights.md).
/// </summary>
/// <remarks>Not thread-safe: one list owns an instance.</remarks>
public interface IRowHeights
{
    /// <summary>The height a row is expected to have.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The height in pixels.</returns>
    double EstimatedHeight(long row);

    /// <summary>The scroll bar fraction of a position, 0 to 1.</summary>
    /// <param name="position">The position.</param>
    /// <param name="count">The rows of the list.</param>
    /// <param name="viewportPx">The height of the view.</param>
    /// <returns>The fraction.</returns>
    double ScrollFraction(ListPosition position, long count, double viewportPx);

    /// <summary>The position of a scroll bar fraction.</summary>
    /// <param name="fraction">The fraction; clamped to 0 to 1, NaN counts as 0.</param>
    /// <param name="count">The rows of the list.</param>
    /// <param name="viewportPx">The height of the view.</param>
    /// <returns>The position; (0, 0) for an empty list.</returns>
    ListPosition FromScrollFraction(double fraction, long count, double viewportPx);

    /// <summary>Takes the measured heights of rendered rows.</summary>
    /// <param name="firstRow">The first measured row.</param>
    /// <param name="measuredPx">The heights in pixels.</param>
    void Report(long firstRow, ReadOnlySpan<double> measuredPx);
}

/// <summary>Rows of one height. Immutable; thread-safe.</summary>
/// <remarks>The total is count × height in a double: exact for totals below 2^53 px (Sync: the precision note of
/// docs/decisions/list-row-heights.md).</remarks>
public sealed class FixedRowHeights : IRowHeights
{
    /// <summary>The height of every row.</summary>
    private readonly double _RowPx;

    /// <summary>Creates the heights.</summary>
    /// <param name="rowPx">The height of every row: finite, 1 to 10,000 px.</param>
    /// <exception cref="ArgumentOutOfRangeException">The height is outside its range.</exception>
    public FixedRowHeights(double rowPx)
    {
        if (!double.IsFinite(rowPx) || rowPx is < 1 or > 10_000)
        {
            throw new ArgumentOutOfRangeException(nameof(rowPx), rowPx, "The row height must be 1 to 10,000 px.");
        }

        _RowPx = rowPx;
    }

    /// <inheritdoc/>
    public double EstimatedHeight(long row) => _RowPx;

    /// <inheritdoc/>
    public double ScrollFraction(ListPosition position, long count, double viewportPx)
    {
        double scrollable = Math.Max(1, (count * _RowPx) - Math.Max(0, viewportPx));
        return Math.Clamp(((position.Row * _RowPx) + position.Offset) / scrollable, 0, 1);
    }

    /// <inheritdoc/>
    public ListPosition FromScrollFraction(double fraction, long count, double viewportPx)
    {
        if (count <= 0)
        {
            return new ListPosition(0, 0);
        }

        double y = RowHeightMath.Clamp(fraction) * Math.Max(0, (count * _RowPx) - Math.Max(0, viewportPx));
        long row = Math.Min((long)Math.Floor(y / _RowPx), count - 1);
        return new ListPosition(row, y - (row * _RowPx));
    }

    /// <inheritdoc/>
    public void Report(long firstRow, ReadOnlySpan<double> measuredPx)
    {
        // Fixed heights learn nothing from measurements.
    }
}

/// <summary>Shared arithmetic of the row heights. Stateless; thread-safe.</summary>
internal static class RowHeightMath
{
    /// <summary>A fraction clamped to 0 to 1; NaN counts as 0.</summary>
    /// <param name="fraction">The fraction.</param>
    /// <returns>The clamped fraction.</returns>
    internal static double Clamp(double fraction) => double.IsNaN(fraction)
        ? 0
        : Math.Clamp(fraction, 0, 1);
}
