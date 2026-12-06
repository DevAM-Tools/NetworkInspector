// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Messages;

/// <summary>The message list as it was at one moment: rows newest first (arrival order), read on demand.</summary>
/// <remarks>Cost: O(1) to take, O(rows) to read, O(log n) to find an id; it never copies the list, so a list page costs
/// the
/// rows it shows, not the entries kept. Thread safety: immutable; reads the ring array the hub published at that moment
/// with
/// Volatile reads. The hub writes a published array again only to overwrite its oldest position when the ring is full;
/// such a
/// slot carries an id newer than <see cref="Newest"/>, so a read stops there and returns fewer rows (the oldest rows of
/// a view
/// are the first to go). Invariant: ids strictly decrease from row 0. Values of a row (count, last time) are read
/// live.</remarks>
/// <seealso cref="MessageHub.View"/>
public readonly struct MessageView
{
    #region State

    /// <summary>The ring array of the moment; <see langword="null"/> for the empty view.</summary>
    private readonly MessageSlot?[]? _Ring;

    /// <summary>Index of row 0 in <see cref="_Ring"/>.</summary>
    private readonly int _NewestIndex;

    /// <summary>Creates a view of <paramref name="count"/> rows whose row 0 sits at
    /// <paramref name="newestIndex"/>.</summary>
    /// <param name="ring">The ring array the hub published.</param>
    /// <param name="newestIndex">Index of the newest entry.</param>
    /// <param name="count">Entries in the ring.</param>
    /// <param name="newest">Id of the newest entry.</param>
    internal MessageView(MessageSlot?[] ring, int newestIndex, long count, MessageId newest)
    {
        _Ring = ring;
        _NewestIndex = newestIndex;
        Count = count;
        Newest = newest;
    }

    /// <summary>Rows when the view was taken.</summary>
    public long Count { get; }

    /// <summary>Id of row 0; <c>default</c> when the view is empty.</summary>
    public MessageId Newest { get; }

    #endregion

    #region Reads

    /// <summary>Copies rows <paramref name="first"/>, <paramref name="first"/> + 1, … into
    /// <paramref name="destination"/>.</summary>
    /// <param name="first">The first row to read, from 0.</param>
    /// <param name="destination">Receives one entry per row read.</param>
    /// <returns>The rows written; fewer than asked at the end of the view or at the first row the ring overwrote
    /// since.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="first"/> is negative.</exception>
    public int Read(long first, Span<MessageEntry> destination)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(first);
        int written = 0;
        while (written < destination.Length && first + written < Count)
        {
            MessageSlot? slot = _SlotOf(first + written);
            if (slot is null)
            {
                break;
            }

            destination[written] = slot.ToEntry();
            written++;
        }

        return written;
    }

    /// <summary>Reads the fields of one row without building its entry, so a narrowed list allocates nothing per
    /// row.</summary>
    /// <param name="row">The row, from 0; a negative row is past the view like a row at or after
    /// <see cref="Count"/>.</param>
    /// <param name="fields">The row's fields when the method returns <see langword="true"/>; <c>default</c> otherwise
    /// (its
    /// strings are then null).</param>
    /// <returns><see langword="false"/> past the end or at a row the ring overwrote since (as <see cref="Read"/> stops
    /// there).</returns>
    /// <remarks>Perf: one Volatile read of the slot and no allocation: the struct holds references to the strings the
    /// hub already
    /// keeps, and the live values of the row (count, times) are not read. Thread safety: as the view (immutable; any
    /// thread).
    /// </remarks>
    /// <seealso cref="MessageRowFields"/>
    public bool TryReadFields(long row, out MessageRowFields fields)
    {
        MessageSlot? slot = row >= 0 && row < Count
            ? _SlotOf(row)
            : null;
        if (slot is null)
        {
            fields = default;
            return false;
        }

        fields = new MessageRowFields(new MessageId(slot.Id), slot.Type, slot.Source, slot.Text, slot.Instance, slot
            .ExceptionText);
        return true;
    }

    /// <summary>Reads the filter fields of one row without building its entry: the part of <see cref="TryReadFields"/>
    /// the agent
    /// read checks before it reads a row whole.</summary>
    /// <param name="row">The row, from 0.</param>
    /// <param name="type">The row's type when the method returns <see langword="true"/>.</param>
    /// <param name="source">The row's source when the method returns <see langword="true"/>.</param>
    /// <param name="instance">The row's instance, or <see langword="null"/> for none or past the end.</param>
    /// <returns><see langword="false"/> past the end of the view or at a row the ring overwrote since (as
    /// <see cref="Read"/>
    /// stops there).</returns>
    internal bool TryPeek(long row, out MessageType type, [NotNullWhen(true)] out string? source, out string? instance)
    {
        // One implementation of the row read: a false read leaves the default fields, so the outs are default and null.
        bool found = TryReadFields(row, out MessageRowFields fields);
        type = fields.Type;
        source = fields.Source;
        instance = fields.Instance;
        return found;
    }

    /// <summary>Finds the row of <paramref name="id"/> by binary search over the ids.</summary>
    /// <param name="id">The entry id.</param>
    /// <param name="row">The row when found; -1 otherwise.</param>
    /// <returns><see langword="false"/> when the view does not hold the id or the ring overwrote it since.</returns>
    public bool TryFindRow(MessageId id, out long row)
    {
        // An id above the newest is not in the view; the check also keeps id + 1 below the overflow.
        long candidate = id.Value > Newest.Value
            ? Count
            : FirstRowOlderThan(new MessageId(id.Value + 1));
        if (candidate < Count && _IdOf(candidate) == id.Value)
        {
            row = candidate;
            return true;
        }

        row = -1;
        return false;
    }

    /// <summary>The first row whose id is below <paramref name="id"/> (binary search); <see cref="Count"/> when none
    /// is.</summary>
    /// <param name="id">The id to compare with.</param>
    /// <returns>The row.</returns>
    /// <remarks>Where a paged read continues: rows that arrived after the previous page sit before this row and are not
    /// repeated; rows the ring removed since are simply absent.</remarks>
    public long FirstRowOlderThan(MessageId id)
    {
        // Ids strictly decrease by row, and an overwritten row counts as older than every id, so "id below" is
        // monotonic.
        long low = 0;
        long high = Count;
        while (low < high)
        {
            long middle = low + ((high - low) / 2);
            if (_IdOf(middle) < id.Value)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        return low;
    }

    /// <summary>The slot of <paramref name="row"/>, or <see langword="null"/> when it is empty or was overwritten
    /// since.</summary>
    /// <param name="row">The row, inside [0, <see cref="Count"/>).</param>
    /// <returns>The slot or <see langword="null"/>.</returns>
    private MessageSlot? _SlotOf(long row)
    {
        MessageSlot?[] ring = _Ring!; // Non-null: Count > 0 only for a view built with a ring.
        long length = ring.Length;
        long index = ((_NewestIndex - row) % length + length) % length;
        MessageSlot? slot = Volatile.Read(ref ring[index]);
        return slot is null || slot.Id > Newest.Value
            ? null
            : slot;
    }

    /// <summary>The id of <paramref name="row"/>; <see cref="long.MinValue"/> for an empty or overwritten
    /// row.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The id.</returns>
    private long _IdOf(long row)
    {
        MessageSlot? slot = _SlotOf(row);
        return slot is null
            ? long.MinValue
            : slot.Id;
    }

    #endregion
}

/// <summary>The fields of one message row a filter reads, without its entry: references to the strings the hub already
/// holds.</summary>
/// <param name="Id">The entry id.</param>
/// <param name="Type">The message type.</param>
/// <param name="Source">Who reported it.</param>
/// <param name="Text">The shown text, as <see cref="MessageEntry.Text"/> (shortened at <c>messages.textSize</c> with
/// its mark).</param>
/// <param name="Instance">The instance <c>kind:instance</c>, or <see langword="null"/> for none.</param>
/// <param name="ExceptionText">The exception chain as <see cref="MessageEntry.ExceptionText"/>, or
/// <see langword="null"/>.</param>
/// <remarks>The live values of a row (count, first and latest arrival) are not part of it: a filter does not read them,
/// and
/// <see cref="MessageView.Read"/> reads them with the whole entry.</remarks>
/// <seealso cref="MessageView.TryReadFields"/>
public readonly record struct MessageRowFields(MessageId Id, MessageType Type, string Source, string Text,
    string? Instance,
    string? ExceptionText);
