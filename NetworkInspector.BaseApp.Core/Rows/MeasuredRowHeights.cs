// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Rows;

/// <summary>
/// Rows of different heights: exact below <see cref="ExactThreshold"/> rows (measured heights, unmeasured rows at the
/// running
/// average), row / count above it, where a sum over every row would cost too much and say little.
/// </summary>
/// <remarks>Two Fenwick trees over rows 0 to <see cref="ExactThreshold"/> − 1, allocated at the first report: the sum
/// of measured
/// heights and the count of measured rows. A prefix height of r rows is <c>sum(r) + (r − measured(r)) × average</c>; a
/// fraction maps
/// back by a descent of the trees in O(log n). Rows at or above the threshold keep the heights of the last reported
/// window (up to
/// 4,096 rows) for <see cref="EstimatedHeight"/> near the view.
/// <para>Not thread-safe: one list owns an instance.</para>
/// <para>Decision: docs/decisions/list-row-heights.md.</para></remarks>
public sealed class MeasuredRowHeights : IRowHeights
{
    #region State

    /// <summary>The largest count with exact heights.</summary>
    public const long ExactThreshold = 100_000;

    /// <summary>The rows of the window kept above the threshold.</summary>
    private const int _WindowRows = 4_096;

    /// <summary>The smallest accepted height.</summary>
    private const double _MinHeight = 1;

    /// <summary>The largest accepted height.</summary>
    private const double _MaxHeight = 100_000;

    /// <summary>The size of the trees: the highest power of two not above the threshold, for the descent.</summary>
    private const int _TopStep = 65_536;

    /// <summary>The height before the first report.</summary>
    private readonly double _Estimated;

    /// <summary>Fenwick tree of measured heights (1-based), or null before the first report below the
    /// threshold.</summary>
    private double[]? _Sum;

    /// <summary>Fenwick tree of measured row counts (1-based).</summary>
    private int[]? _Measured;

    /// <summary>The measured height per row below the threshold; 0 = unmeasured.</summary>
    private double[]? _Height;

    /// <summary>The heights of the last reported window above the threshold.</summary>
    private readonly double[] _Window = new double[_WindowRows];

    /// <summary>The first row of the window, or -1.</summary>
    private long _WindowFirst = -1;

    /// <summary>The rows of the window.</summary>
    private int _WindowCount;

    /// <summary>The sum of all accepted reports.</summary>
    private double _ReportedSum;

    /// <summary>The number of accepted reports.</summary>
    private long _Reported;

    /// <summary>Creates the heights.</summary>
    /// <param name="estimatedRowPx">The height before the first report: finite, 1 to 100,000 px.</param>
    /// <exception cref="ArgumentOutOfRangeException">The height is outside its range.</exception>
    public MeasuredRowHeights(double estimatedRowPx)
    {
        if (!double.IsFinite(estimatedRowPx) || estimatedRowPx is < _MinHeight or > _MaxHeight)
        {
            throw new ArgumentOutOfRangeException(nameof(estimatedRowPx), estimatedRowPx, "The estimated row height must be 1 to 100,000 px.");
        }

        _Estimated = estimatedRowPx;
    }

    /// <summary>Measurements that were skipped (not finite or outside 1 to 100,000 px).</summary>
    internal long Skipped { get; private set; }

    /// <summary>The running average of all accepted reports; the estimate before the first.</summary>
    private double _Average => _Reported == 0
        ? _Estimated
        : _ReportedSum / _Reported;

    #endregion

    #region Report

    /// <inheritdoc/>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="firstRow"/> is negative.</exception>
    public void Report(long firstRow, ReadOnlySpan<double> measuredPx)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(firstRow);
        bool windowStarted = false;
        for (int i = 0; i < measuredPx.Length; i++)
        {
            double height = measuredPx[i];
            long row = firstRow + i;

            // A measurement the script could not take is skipped, never folded into the average.
            if (!double.IsFinite(height) || height is < _MinHeight or > _MaxHeight)
            {
                Skipped++;
                continue;
            }

            _ReportedSum += height;
            _Reported++;
            if (row < ExactThreshold)
            {
                _SetExact((int)row, height);
                continue;
            }

            // Above the threshold: the rows of this report replace the window.
            if (!windowStarted)
            {
                windowStarted = true;
                _WindowFirst = row;
                _WindowCount = 0;
            }

            long slot = row - _WindowFirst;
            if (slot < _WindowRows)
            {
                _Window[slot] = height;
                _WindowCount = Math.Max(_WindowCount, (int)slot + 1);
            }
        }
    }

    /// <summary>Stores a measured height below the threshold and updates both trees by the difference.</summary>
    /// <param name="row">The row.</param>
    /// <param name="height">The height.</param>
    private void _SetExact(int row, double height)
    {
        _Height ??= new double[ExactThreshold];
        _Sum ??= new double[ExactThreshold + 1];
        _Measured ??= new int[ExactThreshold + 1];
        double old = _Height[row];
        _Height[row] = height;
        if (old == 0)
        {
            _Add(row, height, 1);
            return;
        }

        _Add(row, height - old, 0);
    }

    /// <summary>Adds to both trees at one row.</summary>
    /// <param name="row">The 0-based row.</param>
    /// <param name="height">The height difference.</param>
    /// <param name="measured">The measured-count difference.</param>
    private void _Add(int row, double height, int measured)
    {
        double[] sum = _Sum!;
        int[] counts = _Measured!;
        for (int node = row + 1; node <= ExactThreshold; node += node & -node)
        {
            sum[node] += height;
            counts[node] += measured;
        }
    }

    #endregion

    #region Map

    /// <inheritdoc/>
    public double EstimatedHeight(long row)
    {
        if (row >= 0 && row < ExactThreshold && _Height is { } heights && heights[row] > 0)
        {
            return heights[row];
        }

        long slot = row - _WindowFirst;
        return _WindowFirst >= 0 && slot >= 0 && slot < _WindowCount && _Window[slot] > 0
            ? _Window[slot]
            : _Average;
    }

    /// <inheritdoc/>
    public double ScrollFraction(ListPosition position, long count, double viewportPx)
    {
        if (count <= 0)
        {
            return 0;
        }

        if (count <= ExactThreshold)
        {
            double scrollable = Math.Max(1, _Prefix(count) - Math.Max(0, viewportPx));
            return Math.Clamp((_Prefix(Math.Clamp(position.Row, 0, count)) + position.Offset) / scrollable, 0, 1);
        }

        return Math.Clamp((position.Row + (position.Offset / EstimatedHeight(position.Row))) / count, 0, 1);
    }

    /// <inheritdoc/>
    public ListPosition FromScrollFraction(double fraction, long count, double viewportPx)
    {
        if (count <= 0)
        {
            return new ListPosition(0, 0);
        }

        double clamped = RowHeightMath.Clamp(fraction);
        if (count > ExactThreshold)
        {
            // Row / count: the thumb maps rows, the list clamps the last page.
            double exact = clamped * count;
            long row = Math.Min((long)Math.Floor(exact), count - 1);
            return new ListPosition(row, (exact - row) * EstimatedHeight(row));
        }

        double y = clamped * Math.Max(0, _Prefix(count) - Math.Max(0, viewportPx));
        double average = _Average;
        if (_Sum is null || _Measured is null)
        {
            long row = Math.Min((long)Math.Floor(y / average), count - 1);
            return new ListPosition(row, y - (row * average));
        }

        // Fenwick descent: the largest prefix of whole rows whose height fits into y.
        long pos = 0;
        for (int step = _TopStep; step >= 1; step >>= 1)
        {
            long next = pos + step;
            if (next > count)
            {
                continue;
            }

            double node = _Sum[next] + ((step - _Measured[next]) * average);
            if (node <= y)
            {
                pos = next;
                y -= node;
            }
        }

        return new ListPosition(Math.Min(pos, count - 1), y);
    }

    /// <summary>The height of the first <paramref name="rows"/> rows (exact mode).</summary>
    /// <param name="rows">The rows, at most the threshold.</param>
    /// <returns>The height.</returns>
    private double _Prefix(long rows)
    {
        if (_Sum is null || _Measured is null)
        {
            return rows * _Average;
        }

        double sum = 0;
        long measured = 0;
        for (long node = rows; node > 0; node -= node & -node)
        {
            sum += _Sum[node];
            measured += _Measured[node];
        }

        return sum + ((rows - measured) * _Average);
    }

    #endregion
}
