// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Lists;

/// <summary>Rows <see cref="First"/> to <see cref="Last"/> inclusive, 0-based.</summary>
/// <param name="First">The first row.</param>
/// <param name="Last">The last row, at least <paramref name="First"/>.</param>
/// <seealso cref="ListSelection"/>
public readonly record struct ListRowRange(long First, long Last)
{
    /// <summary>Rows in the range; <c>Last − First + 1</c>, which cannot overflow because both are below the
    /// count.</summary>
    public long Count => Last - First + 1;
}

/// <summary>
/// An immutable selection of a list as sorted, disjoint, non-adjacent inclusive row ranges (0-based), plus the keyboard
/// row and
/// the range anchor. Selecting all of 10^10 rows is one range, not 10^10 entries.
/// </summary>
/// <remarks>Thread safety: immutable. Cost: <see cref="Contains"/> is a binary search; <see cref="Toggle"/> copies the
/// ranges
/// once.</remarks>
/// <seealso cref="VirtualList{TItem}"/>
public sealed class ListSelection
{
    /// <summary>The ranges in ascending order.</summary>
    private readonly ListRowRange[] _Ranges;

    /// <summary>Creates a selection; the ranges are sorted, disjoint, and non-adjacent.</summary>
    /// <param name="ranges">The ranges (owned from now on).</param>
    /// <param name="active">The keyboard row.</param>
    /// <param name="anchor">The range anchor.</param>
    private ListSelection(ListRowRange[] ranges, long? active, long? anchor)
    {
        _Ranges = ranges;
        Active = active;
        Anchor = anchor;
        long count = 0;
        foreach (ListRowRange range in ranges)
        {
            count += range.Count;
        }

        Count = count;
    }

    /// <summary>No row selected.</summary>
    public static ListSelection None { get; } = new([], null, null);

    /// <summary>The ranges in ascending order.</summary>
    public IReadOnlyList<ListRowRange> Ranges => _Ranges;

    /// <summary>Selected rows; the sum of the range lengths (disjoint ranges below the count, so it cannot
    /// overflow).</summary>
    public long Count { get; }

    /// <summary>The keyboard row (0-based); null before the first selection.</summary>
    public long? Active { get; }

    /// <summary>The row a Shift range starts from; null before the first selection.</summary>
    public long? Anchor { get; }

    /// <summary>Whether <paramref name="row"/> is selected; binary search, O(log ranges).</summary>
    /// <param name="row">The row.</param>
    /// <returns><see langword="true"/> when selected.</returns>
    public bool Contains(long row) => _IndexOf(row) >= 0;

    /// <summary>Only <paramref name="row"/>, which is also the keyboard row and the anchor.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The selection.</returns>
    internal static ListSelection Only(long row) => new([new ListRowRange(row, row)], row, row);

    /// <summary>The rows from <paramref name="anchor"/> to <paramref name="row"/> in either order; the anchor stays,
    /// the keyboard
    /// row is <paramref name="row"/>.</summary>
    /// <param name="anchor">The anchor.</param>
    /// <param name="row">The row.</param>
    /// <returns>The selection.</returns>
    internal static ListSelection Span(long anchor, long row) =>
        new([new ListRowRange(Math.Min(anchor, row), Math.Max(anchor, row))], row, anchor);

    /// <summary>Every row of a list; <see cref="None"/> for an empty list.</summary>
    /// <param name="count">The rows.</param>
    /// <param name="active">The keyboard row to keep; a row outside the list becomes row 0.</param>
    /// <returns>The selection.</returns>
    internal static ListSelection All(long count, long? active)
    {
        if (count <= 0)
        {
            return None;
        }

        long keep = active is long row && row >= 0 && row < count
            ? row
            : 0;
        return new ListSelection([new ListRowRange(0, count - 1)], keep, keep);
    }

    /// <summary>The selection of single rows in any order, for example the new rows of the selected items after a
    /// replace: neighbors
    /// merge into one range and a row given twice counts once.</summary>
    /// <param name="rows">The rows, each 0-based and below the list's count; sorted in place, so the caller's order is
    /// lost. The
    /// caller may reuse the list afterwards: the selection keeps no reference to it.</param>
    /// <param name="active">The keyboard row, which is also the anchor; null for none.</param>
    /// <returns><see cref="None"/> for no rows and no keyboard row, else the selection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rows"/> is null.</exception>
    /// <remarks>Omitted validation: the rows are not checked against a count; the caller passes only rows its source
    /// found below
    /// the count. Cost: one sort, O(n log n), and two arrays of at most n ranges.</remarks>
    internal static ListSelection OfRows(List<long> rows, long? active)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0 && active is null)
        {
            return None;
        }

        // Sorted single-row ranges without repeats are what _Merge expects (sorted and disjoint); it then joins the
        // neighbors.
        rows.Sort();
        List<ListRowRange> single = new(rows.Count);
        foreach (long row in rows)
        {
            if (single.Count == 0 || single[^1].First != row)
            {
                single.Add(new ListRowRange(row, row));
            }
        }

        return new ListSelection(_Merge(single), active, active);
    }

    /// <summary>Selects or deselects one row: a selected row splits its range, an unselected row joins its
    /// neighbors.</summary>
    /// <param name="row">The row; it becomes the keyboard row and the anchor.</param>
    /// <returns>The new selection.</returns>
    internal ListSelection Toggle(long row)
    {
        int index = _IndexOf(row);
        List<ListRowRange> ranges = new(_Ranges.Length + 1);
        if (index >= 0)
        {
            // Split the containing range around the row.
            for (int i = 0; i < _Ranges.Length; i++)
            {
                ListRowRange range = _Ranges[i];
                if (i != index)
                {
                    ranges.Add(range);
                    continue;
                }

                if (range.First < row)
                {
                    ranges.Add(new ListRowRange(range.First, row - 1));
                }

                if (row < range.Last)
                {
                    ranges.Add(new ListRowRange(row + 1, range.Last));
                }
            }

            return new ListSelection([.. ranges], row, row);
        }

        // Insert in order and merge with an adjacent range on either side.
        int insert = ~index;
        ListRowRange added = new(row, row);
        for (int i = 0; i < _Ranges.Length; i++)
        {
            if (i == insert)
            {
                ranges.Add(added);
            }

            ranges.Add(_Ranges[i]);
        }

        if (insert == _Ranges.Length)
        {
            ranges.Add(added);
        }

        return new ListSelection(_Merge(ranges), row, row);
    }

    /// <summary>Adds the rows from <paramref name="anchor"/> to <paramref name="row"/> in either order to the selected
    /// rows (Ctrl+Shift):
    /// the union, with overlapping and neighboring ranges merged; the anchor stays, the keyboard row is
    /// <paramref name="row"/>.</summary>
    /// <param name="anchor">The anchor.</param>
    /// <param name="row">The row.</param>
    /// <returns>The new selection.</returns>
    /// <remarks>Cost: one copy of the ranges. Omitted validation: both rows lie below the list's count (the caller read
    /// them so).</remarks>
    internal ListSelection WithSpan(long anchor, long row)
    {
        // Insert the span in the order of the first rows; _Merge then joins every range it overlaps or touches.
        ListRowRange span = new(Math.Min(anchor, row), Math.Max(anchor, row));
        List<ListRowRange> ranges = new(_Ranges.Length + 1);
        bool inserted = false;
        foreach (ListRowRange range in _Ranges)
        {
            if (!inserted && span.First <= range.First)
            {
                ranges.Add(span);
                inserted = true;
            }

            ranges.Add(range);
        }

        if (!inserted)
        {
            ranges.Add(span);
        }

        return new ListSelection(_Merge(ranges), row, anchor);
    }

    /// <summary>The same rows with another keyboard row and anchor.</summary>
    /// <param name="row">The keyboard row.</param>
    /// <returns>The selection.</returns>
    internal ListSelection WithActive(long row) => new(_Ranges, row, row);

    /// <summary>Cuts the ranges at <paramref name="count"/>; a keyboard row or anchor at or above it is
    /// dropped.</summary>
    /// <param name="count">The rows of the list now.</param>
    /// <returns>This selection when nothing changes, else the cut selection.</returns>
    internal ListSelection Within(long count)
    {
        bool inside = (_Ranges.Length == 0 || _Ranges[^1].Last < count) && !(Active >= count) && !(Anchor >= count);
        if (inside)
        {
            return this;
        }

        List<ListRowRange> ranges = new(_Ranges.Length);
        foreach (ListRowRange range in _Ranges)
        {
            if (range.First < count)
            {
                ranges.Add(new ListRowRange(range.First, Math.Min(range.Last, count - 1)));
            }
        }

        long? active = Active < count ? Active : null;
        long? anchor = Anchor < count ? Anchor : null;
        return ranges.Count == 0 && active is null
            ? None
            : new ListSelection([.. ranges], active, anchor);
    }

    /// <summary>Merges overlapping and adjacent ranges of a list sorted by first row.</summary>
    /// <param name="ranges">The ranges.</param>
    /// <returns>The merged array.</returns>
    private static ListRowRange[] _Merge(List<ListRowRange> ranges)
    {
        List<ListRowRange> merged = new(ranges.Count);
        foreach (ListRowRange range in ranges)
        {
            // Adjacent: the previous range ends one row before this one starts
            // (Last + 1 cannot overflow: Last < count).
            if (merged.Count > 0 && merged[^1].Last + 1 >= range.First)
            {
                merged[^1] = new ListRowRange(merged[^1].First, Math.Max(merged[^1].Last, range.Last));
            }
            else
            {
                merged.Add(range);
            }
        }

        return [.. merged];
    }

    /// <summary>The index of the range that contains <paramref name="row"/>, or the bitwise complement of the insert
    /// index.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The index.</returns>
    private int _IndexOf(long row)
    {
        int low = 0;
        int high = _Ranges.Length - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) >> 1);
            ListRowRange range = _Ranges[middle];
            if (row < range.First)
            {
                high = middle - 1;
            }
            else if (row > range.Last)
            {
                low = middle + 1;
            }
            else
            {
                return middle;
            }
        }

        return ~low;
    }
}
