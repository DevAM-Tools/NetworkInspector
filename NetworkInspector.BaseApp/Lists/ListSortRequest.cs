// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Lists;

/// <summary>Sort direction the owner applies after a header click.</summary>
public enum ListSortDirection : byte
{
    /// <summary>Smallest first.</summary>
    Ascending,

    /// <summary>Largest first.</summary>
    Descending,
}

/// <summary>Horizontal alignment of a column's cells; numbers align at the end.</summary>
public enum ListAlign : byte
{
    /// <summary>At the start of the cell.</summary>
    Start,

    /// <summary>At the end of the cell (numbers).</summary>
    End,
}

/// <summary>A person asked to sort by a column; the owner sorts its source (the list never sorts).</summary>
/// <param name="ColumnId">The <see cref="ListColumn{TItem}.Id"/> of the clicked header.</param>
/// <param name="Direction">Ascending on the first click of a column, then alternating.</param>
/// <seealso cref="VirtualList{TItem}"/>
public sealed record ListSortRequest(string ColumnId, ListSortDirection Direction)
{
    /// <summary>The request a click on column <paramref name="id"/> makes: ascending unless it is sorted ascending
    /// now.</summary>
    /// <param name="id">The column id.</param>
    /// <param name="current">The column's sort now, or null.</param>
    /// <returns>The request.</returns>
    internal static ListSortRequest Next(string id, ListSortDirection? current) => new(id, current == ListSortDirection
        .Ascending
        ? ListSortDirection.Descending
        : ListSortDirection.Ascending);
}
