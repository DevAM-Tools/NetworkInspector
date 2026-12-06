// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Lists;

/// <summary>
/// The pure geometry of one list size: clamps positions, moves by pixels, computes the rendered window, maps the scroll
/// bar, and
/// moves the keyboard row. Allocation-free; no state beyond its constructor arguments.
/// </summary>
/// <remarks>
/// Invariant: every double that becomes a row is compared with the rows left before the cast; additions near
/// <see cref="long.MaxValue"/> saturate. Perf: walks at most <see cref="MaxWalkRows"/> rows per call; a longer move
/// jumps by the
/// estimated height of the row it reached (exact for fixed heights, the average for measured heights above the
/// threshold of
/// <see cref="MeasuredRowHeights"/>). No pixel position of the whole list exists, so no sum over all rows is ever
/// needed and no
/// element height depends on the count (decision docs/decisions/list-row-heights.md).
/// Thread safety: immutable; the height model it reads is the owner's and not thread-safe, so use it on one context.
/// </remarks>
/// <seealso cref="IRowHeights"/>
/// <seealso cref="ListInput"/>
internal readonly struct ListLayout
{
    /// <summary>Rows rendered ahead of the move direction.</summary>
    internal const int Lead = 6;

    /// <summary>Rows rendered behind the move direction.</summary>
    internal const int Trail = 2;

    /// <summary>Rows rendered on each side before the first move.</summary>
    internal const int Rest = 4;

    /// <summary>Display rule: a window never renders more rows than this, whatever the browser reports.</summary>
    internal const int MaxWindowRows = 1_000;

    /// <summary>Internal tuning: rows walked one by one before a move jumps by the estimate.</summary>
    internal const int MaxWalkRows = 4_096;

    /// <summary>The height model.</summary>
    private readonly IRowHeights _Heights;

    /// <summary>Creates the geometry.</summary>
    /// <param name="count">Rows in the list, 0 or more.</param>
    /// <param name="viewport">Visible height in px, already checked by <see cref="ListInput"/>; 0 before the first
    /// report.</param>
    /// <param name="heights">The height model; the layout clamps what it returns to 1 to
    /// <see cref="ListInput.MaxRowHeight"/> px.</param>
    /// <exception cref="ArgumentOutOfRangeException">A negative count or viewport (a caller bug).</exception>
    /// <exception cref="ArgumentNullException"><paramref name="heights"/> is null.</exception>
    internal ListLayout(long count, double viewport, IRowHeights heights)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfNegative(viewport);
        ArgumentNullException.ThrowIfNull(heights);
        Count = count;
        Viewport = viewport;
        _Heights = heights;
        Max = _ComputeMax();
    }

    /// <summary>The rows of the list.</summary>
    internal long Count { get; }

    /// <summary>The visible height in px.</summary>
    internal double Viewport { get; }

    /// <summary>The first position: row 0 at the view top.</summary>
    internal static ListPosition Start => new(0, 0);

    /// <summary>The last position: the last row's bottom on the view's bottom; <see cref="Start"/> when all rows
    /// fit.</summary>
    internal ListPosition Max { get; }

    /// <summary>The height of a row from the model, clamped to 1 to 10,000 px (a model that answers NaN gets 1
    /// px).</summary>
    /// <param name="row">The row.</param>
    /// <returns>The height in px.</returns>
    internal double Height(long row)
    {
        double height = _Heights.EstimatedHeight(row);
        return double.IsFinite(height)
            ? Math.Clamp(height, ListInput.MinRowHeight, ListInput.MaxRowHeight)
            : ListInput.MinRowHeight;
    }

    /// <summary>Clamps a position into <see cref="Start"/> to <see cref="Max"/> with an offset inside its
    /// row.</summary>
    /// <param name="position">The position.</param>
    /// <returns>The clamped position.</returns>
    internal ListPosition Clamp(ListPosition position)
    {
        ListPosition clamped = _ClampRow(position);
        return Compare(clamped, Max) > 0
            ? Max
            : clamped;
    }

    /// <summary>Moves by <paramref name="pixels"/> (positive = toward the end) and clamps.</summary>
    /// <param name="position">The start position.</param>
    /// <param name="pixels">The distance; a value that is not finite does not move.</param>
    /// <returns>The new position.</returns>
    internal ListPosition Move(ListPosition position, double pixels)
    {
        // The start may lie beyond Max (a row put at the top to move from, as Reveal and a replace do): only its row
        // and offset
        // are made valid before the move; the result is clamped to Max.
        ListPosition from = _ClampRow(position);
        if (pixels == 0 || !double.IsFinite(pixels))
        {
            return Clamp(from);
        }

        return Clamp(pixels > 0
            ? _MoveDown(from, pixels)
            : _MoveUp(from, -pixels));
    }

    /// <summary>The rows to render for a position: visible rows plus Lead/Trail (or Rest when
    /// <paramref name="direction"/> is 0).</summary>
    /// <param name="position">The position (clamped first).</param>
    /// <param name="direction">-1 moving toward the start, +1 toward the end, 0 before the first move.</param>
    /// <returns>The window.</returns>
    internal ListWindow Window(ListPosition position, int direction)
    {
        if (Count == 0)
        {
            return new ListWindow(0, 0, 0, 0, 0);
        }

        ListPosition at = Clamp(position);
        (int before, int after) = direction switch
        {
            < 0 => (Lead, Trail),
            > 0 => (Trail, Lead),
            _ => (Rest, Rest),
        };

        // Walk the rows that cover the view; a view not measured yet (0 px) covers one pixel, so the top row renders.
        double cover = at.Offset + Math.Max(Viewport, 1);
        double sum = 0;
        int visible = 0;
        long row = at.Row;
        while (row < Count && visible < MaxWindowRows && sum < cover)
        {
            sum += Height(row);
            row++;
            visible++;
        }

        long first = Math.Max(0, at.Row - before);
        long end = Count - row > after
            ? row + after
            : Count;
        int rows = (int)Math.Min(end - first, MaxWindowRows);
        return new ListWindow(first, rows, at.Row, at.Offset, visible);
    }

    /// <summary>The thumb position 0 to 1; 0 for an empty list or when all rows fit.</summary>
    /// <param name="position">The position.</param>
    /// <returns>The share.</returns>
    internal double ShareOf(ListPosition position)
    {
        if (Count == 0 || Max == Start)
        {
            return 0;
        }

        ListPosition at = Clamp(position);
        if (at == Max)
        {
            return 1;
        }

        double share = _Heights.ScrollFraction(at, Count, Viewport);
        return double.IsFinite(share)
            ? Math.Clamp(share, 0, 1)
            : 0;
    }

    /// <summary>The position for a thumb share; share 1 returns <see cref="Max"/>.</summary>
    /// <param name="share">The share, 0 to 1.</param>
    /// <returns>The position.</returns>
    internal ListPosition AtShare(double share)
    {
        if (Count == 0)
        {
            return Start;
        }

        return share >= 1
            ? Max
            : Clamp(_Heights.FromScrollFraction(double.IsFinite(share) ? Math.Max(share, 0) : 0, Count, Viewport));
    }

    /// <summary>The thumb length as a share of the track: viewport / (Count × estimated height of the last row), at
    /// most 1.</summary>
    /// <returns>The share; 0 for an empty list.</returns>
    internal double ThumbShare()
    {
        if (Count == 0)
        {
            return 0;
        }

        // A double product: 2^63 rows × 10,000 px stays far below double.MaxValue.
        double total = Count * Height(Count - 1);
        return Math.Min(1, Viewport / total);
    }

    /// <summary>The position that shows <paramref name="row"/> at the top edge, clamped to <see cref="Max"/>.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The position.</returns>
    internal ListPosition At(long row) => Clamp(new ListPosition(row, 0));

    /// <summary>The pixels from the view top to the top of <paramref name="row"/>: negative above the view; infinite
    /// when the row
    /// is more than <see cref="MaxWindowRows"/> rows away (it is out of view either way).</summary>
    /// <param name="position">The position.</param>
    /// <param name="row">The row.</param>
    /// <returns>The distance in px.</returns>
    internal double DistanceOf(ListPosition position, long row)
    {
        ListPosition at = Clamp(position);
        if (row >= at.Row)
        {
            if (row - at.Row > MaxWindowRows)
            {
                return double.PositiveInfinity;
            }

            double below = -at.Offset;
            for (long r = at.Row; r < row; r++)
            {
                below += Height(r);
            }

            return below;
        }

        if (at.Row - row > MaxWindowRows)
        {
            return double.NegativeInfinity;
        }

        double above = at.Offset;
        for (long r = row; r < at.Row; r++)
        {
            above += Height(r);
        }

        return -above;
    }

    /// <summary>The position closest to <paramref name="position"/> that shows <paramref name="row"/> whole (least
    /// movement).</summary>
    /// <param name="position">The current position.</param>
    /// <param name="row">The row to show.</param>
    /// <returns>The position.</returns>
    internal ListPosition Reveal(ListPosition position, long row)
    {
        if (Count == 0)
        {
            return Start;
        }

        long target = Math.Clamp(row, 0, Count - 1);
        ListPosition at = Clamp(position);
        double top = DistanceOf(at, target);
        if (top < 0 || Viewport <= 0)
        {
            return At(target);
        }

        // Below the view bottom: put the row's bottom on the view's bottom.
        double height = Height(target);
        return top + height <= Viewport
            ? at
            : Move(new ListPosition(target, 0), height - Viewport);
    }

    /// <summary>The keyboard row after <paramref name="times"/> presses of <paramref name="key"/>.</summary>
    /// <param name="active">The current keyboard row; null selects the top row of <paramref name="position"/> on the
    /// first press
    /// of a move key (Home and End still go to their end).</param>
    /// <param name="position">The position.</param>
    /// <param name="key">The key.</param>
    /// <param name="times">The presses, 1 to <see cref="ListInput.MaxRepeat"/>.</param>
    /// <returns>The new row; null for an empty list.</returns>
    internal long? Step(long? active, ListPosition position, ListKey key, int times)
    {
        if (Count == 0)
        {
            return null;
        }

        long last = Count - 1;
        long top = Clamp(position).Row;
        if (key == ListKey.Home)
        {
            return 0;
        }

        if (key == ListKey.End)
        {
            return last;
        }

        if (active is not long current || current < 0 || current > last)
        {
            return top;
        }

        // times ≤ 1,000 and page ≤ 1,000: the product fits; the additions saturate at both ends.
        long step = key switch
        {
            ListKey.Up or ListKey.Down => times,
            ListKey.PageUp or ListKey.PageDown => (long)times * _PageRows(position),
            _ => 0,
        };
        return key is ListKey.Up or ListKey.PageUp
            ? (current > step ? current - step : 0)
            : (last - current > step ? current + step : last);
    }

    /// <summary>Orders two positions: by row, then by offset.</summary>
    /// <param name="left">The first.</param>
    /// <param name="right">The second.</param>
    /// <returns>Negative, zero, or positive.</returns>
    internal static int Compare(ListPosition left, ListPosition right) => left.Row != right.Row
        ? left.Row.CompareTo(right.Row)
        : left.Offset.CompareTo(right.Offset);

    /// <summary>A position with its row inside 0 to Count − 1 and its offset inside that row (finite, 0 or more, below
    /// its height);
    /// not clamped to <see cref="Max"/>.</summary>
    /// <param name="position">The position.</param>
    /// <returns>The valid position; <see cref="Start"/> for an empty list.</returns>
    private ListPosition _ClampRow(ListPosition position)
    {
        if (Count == 0)
        {
            return Start;
        }

        long row = Math.Clamp(position.Row, 0, Count - 1);
        double offset = double.IsFinite(position.Offset) && position.Offset > 0
            ? position.Offset
            : 0;
        double height = Height(row);
        return new ListPosition(row, offset >= height ? Math.BitDecrement(height) : offset);
    }

    /// <summary>The rows fully inside the view from <paramref name="position"/>, at least 1.</summary>
    /// <param name="position">The position.</param>
    /// <returns>The page length in rows.</returns>
    private int _PageRows(ListPosition position)
    {
        ListPosition at = Clamp(position);
        double y = -at.Offset;
        int rows = 0;
        for (long row = at.Row; row < Count && rows < MaxWindowRows; row++)
        {
            double height = Height(row);
            if (y + height > Viewport)
            {
                break;
            }

            if (y >= 0)
            {
                rows++;
            }

            y += height;
        }

        return Math.Max(1, rows);
    }

    /// <summary>The last position (see <see cref="Max"/>).</summary>
    /// <returns>The position.</returns>
    private ListPosition _ComputeMax()
    {
        if (Count == 0)
        {
            return Start;
        }

        // Not measured yet: the last position touches the last row (never one past it).
        if (Viewport <= 0)
        {
            return new ListPosition(Count - 1, 0);
        }

        // Walk back from the last row until the rows fill the view; after MaxWalkRows rows jump by the estimate.
        double sum = 0;
        long row = Count;
        int walked = 0;
        while (row > 0)
        {
            if (walked >= MaxWalkRows)
            {
                double height = Height(row - 1);
                double rows = Math.Ceiling((Viewport - sum) / height);
                if (rows >= row)
                {
                    return Start;
                }

                long jump = (long)rows;
                row -= jump;
                sum += jump * height;
                return new ListPosition(row, Math.Min(sum - Viewport, Math.BitDecrement(Height(row))));
            }

            row--;
            sum += Height(row);
            walked++;
            if (sum >= Viewport)
            {
                return new ListPosition(row, sum - Viewport);
            }
        }

        return Start;
    }

    /// <summary>Moves toward the end.</summary>
    /// <param name="from">The clamped start.</param>
    /// <param name="pixels">The positive distance.</param>
    /// <returns>The new position, at most <see cref="Max"/>.</returns>
    private ListPosition _MoveDown(ListPosition from, double pixels)
    {
        double remaining = from.Offset + pixels;
        long row = from.Row;
        int walked = 0;
        while (true)
        {
            if (row > Max.Row)
            {
                return Max;
            }

            double height = Height(row);
            if (remaining < height)
            {
                return Clamp(new ListPosition(row, remaining));
            }

            if (walked >= MaxWalkRows)
            {
                // Jump by the estimate; compare with the rows left before the cast (the invariant above).
                double rows = Math.Floor(remaining / height);
                long left = Count - 1 - row;
                if (rows >= left)
                {
                    return Max;
                }

                long jump = (long)rows;
                row += jump;
                remaining -= jump * height;
                return Clamp(new ListPosition(row, Math.Min(Math.Max(remaining, 0), Math.BitDecrement(Height(row)))));
            }

            remaining -= height;
            row++;
            walked++;
            if (row >= Count)
            {
                return Max;
            }
        }
    }

    /// <summary>Moves toward the start.</summary>
    /// <param name="from">The clamped start.</param>
    /// <param name="pixels">The positive distance.</param>
    /// <returns>The new position, at least <see cref="Start"/>.</returns>
    private ListPosition _MoveUp(ListPosition from, double pixels)
    {
        // The pixels still needed above the top of the current row.
        double remaining = pixels - from.Offset;
        if (remaining <= 0)
        {
            return new ListPosition(from.Row, -remaining);
        }

        long row = from.Row;
        int walked = 0;
        while (row > 0)
        {
            if (walked >= MaxWalkRows)
            {
                double estimate = Height(row - 1);
                double rows = Math.Floor(remaining / estimate);
                if (rows >= row)
                {
                    return Start;
                }

                long jump = (long)rows;
                row -= jump;
                remaining -= jump * estimate;
                if (remaining <= 0)
                {
                    return new ListPosition(row, 0);
                }

                walked = int.MinValue;
            }

            row--;
            double height = Height(row);
            if (remaining <= height)
            {
                return Clamp(new ListPosition(row, height - remaining));
            }

            remaining -= height;
            walked++;
        }

        return Start;
    }
}
