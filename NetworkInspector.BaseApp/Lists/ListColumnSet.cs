// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Lists;

/// <summary>The scalar facts of one column; the delegates are read from the component when the list renders.</summary>
/// <param name="Id">The id.</param>
/// <param name="Title">The title.</param>
/// <param name="WidthRem">The starting width.</param>
/// <param name="MinWidthRem">The minimum width.</param>
/// <param name="Align">The alignment.</param>
/// <param name="Sortable">Whether the header asks for a sort.</param>
/// <param name="Sort">The owner's sort of this column.</param>
internal readonly record struct ListColumnFacts(string Id, string Title, double WidthRem, double MinWidthRem,
    ListAlign Align, bool Sortable,
    ListSortDirection? Sort);

/// <summary>The columns one list collected from its <c>Columns</c> fragment, in declaration order.</summary>
/// <typeparam name="TItem">The row type.</typeparam>
/// <remarks>Used on the circuit's dispatcher only (render and dispose); not thread-safe by design. Idempotent: the list
/// re-renders
/// its <c>Columns</c> fragment on every render (up to 60 per second while scrolling), so every column component calls
/// <see cref="Set"/> again with new delegates; that neither throws nor re-renders the list in a loop:
/// <see cref="Changed"/> is
/// raised only when a scalar of a column changed or a column came or went.</remarks>
/// <seealso cref="ListColumn{TItem}"/>
internal sealed class ListColumnSet<TItem>
{
    /// <summary>The columns and their stored facts, in declaration order.</summary>
    private readonly List<(ListColumn<TItem> Owner, ListColumnFacts Facts)> _Columns = [];

    /// <summary>Raised after a column came, went, or changed a scalar.</summary>
    internal event Action? Changed;

    /// <summary>The columns.</summary>
    internal int Count => _Columns.Count;

    /// <summary>The sum of the column minimums in rem: the width from which the table form fits.</summary>
    internal double MinimumRem
    {
        get
        {
            double sum = 0;
            foreach ((ListColumn<TItem> _, ListColumnFacts facts) in _Columns)
            {
                sum += facts.MinWidthRem;
            }

            return sum;
        }
    }

    /// <summary>The column at <paramref name="index"/>.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The column component.</returns>
    internal ListColumn<TItem> this[int index] => _Columns[index].Owner;

    /// <summary>The stored facts of the column at <paramref name="index"/>.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The facts.</returns>
    internal ListColumnFacts FactsAt(int index) => _Columns[index].Facts;

    /// <summary>Adds the column or updates it: the entry is keyed by the component instance, which owns its
    /// id.</summary>
    /// <param name="owner">The column component.</param>
    /// <param name="facts">Its scalars now.</param>
    /// <exception cref="InvalidOperationException">Another instance already uses the id.</exception>
    internal void Set(ListColumn<TItem> owner, ListColumnFacts facts)
    {
        ArgumentNullException.ThrowIfNull(owner);
        int index = -1;
        for (int i = 0; i < _Columns.Count; i++)
        {
            if (ReferenceEquals(_Columns[i].Owner, owner))
            {
                index = i;
            }
            else if (string.Equals(_Columns[i].Facts.Id, facts.Id, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(Invariant($"Two columns of one list use the id {facts.Id}."));
            }
        }

        if (index < 0)
        {
            _Columns.Add((owner, facts));
            Changed?.Invoke();
            return;
        }

        if (_Columns[index].Facts == facts)
        {
            return;
        }

        _Columns[index] = (owner, facts);
        Changed?.Invoke();
    }

    /// <summary>Removes the entry of <paramref name="owner"/> and raises <see cref="Changed"/> when one was
    /// removed.</summary>
    /// <param name="owner">The column component.</param>
    internal void Remove(ListColumn<TItem> owner)
    {
        int index = _Columns.FindIndex(entry => ReferenceEquals(entry.Owner, owner));
        if (index < 0)
        {
            return;
        }

        _Columns.RemoveAt(index);
        Changed?.Invoke();
    }
}
