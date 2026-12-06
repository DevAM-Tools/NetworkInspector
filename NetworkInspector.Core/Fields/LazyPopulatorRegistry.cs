// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Fields;

#region Detached lazy entry

/// <summary>Explicit callback, input value, and optional shared state detached for one lazy container
/// invocation.</summary>
internal struct LazyEntry
{
    /// <summary>The callback to invoke; <see langword="null"/> when the slot was already consumed.</summary>
    internal LazyPopulator? Populator;

    /// <summary>Input value passed as <see cref="LazyContext.Input"/>.</summary>
    internal FieldValue Input;

    /// <summary>Optional shared immutable or replay-backed state passed as <see cref="LazyContext.Shared"/>.</summary>
    internal object? Shared;
}

#endregion

#region Packet-owned registration tables

/// <summary>
/// Packet-owned lazy registration tables. Short registrations (<c>useContainerValue: true</c>) store only the delegate
/// in
/// <see cref="_Callbacks"/>; explicit-input registrations store <see cref="LazyEntry"/> in <see cref="_Entries"/> and
/// set
/// <see cref="_ExplicitInputBit"/> on the returned 1-based slot handle. Thread safety: mutated only by the current
/// packet writer.
/// </summary>
internal struct LazyPopulatorRegistry
{
    /// <summary>Maximum combined lazy registrations per packet (32,767; bits 0..14 hold the 1-based table
    /// index).</summary>
    internal const int MaxEntries = 0x7FFF;

    /// <summary>Bit 15 flag distinguishing 1-based indices in <see cref="_Entries"/> from
    /// <see cref="_Callbacks"/>.</summary>
    private const int _ExplicitInputBit = 0x8000;

    /// <summary>Initial array length on first lazy registration in either table (TUNE: avoids oversize arrays on small
    /// packets).</summary>
    private const int _InitialCapacity = 4;

    /// <summary>Delegates for containers whose published value doubles as callback input; allocated on first
    /// use.</summary>
    private LazyPopulator?[]? _Callbacks;

    /// <summary>Entries for containers with separate callback input or shared state; allocated on first use.</summary>
    private LazyEntry[]? _Entries;

    /// <summary>Used prefix length in <see cref="_Callbacks"/> for the current parse.</summary>
    private int _CallbackCount;

    /// <summary>Used prefix length in <see cref="_Entries"/> for the current parse.</summary>
    private int _EntryCount;

    /// <summary>Whether either registration array has been allocated on this packet instance.</summary>
    internal readonly bool HasTable => _Callbacks is not null || _Entries is not null;

    /// <summary>Reserves space for one additional registration before any field slot or link becomes visible.</summary>
    /// <param name="useContainerValue">
    /// <see langword="true"/> to reserve in <see cref="_Callbacks"/>; <see langword="false"/> for
    /// <see cref="_Entries"/>.
    /// </param>
    /// <exception cref="Errors.FieldAppendException">The combined registration count already equals
    /// <see cref="MaxEntries"/>.</exception>
    internal void EnsureCapacityForOne(bool useContainerValue)
    {
        if (_CallbackCount + _EntryCount == MaxEntries)
        {
            ThrowHelpers.ThrowFieldAppend(ParseError.Custom("packet", "Lazy populator table exceeded maximum slot count."));
        }
        if (useContainerValue)
        {
            _EnsureSpace(ref _Callbacks, _CallbackCount);
        }
        else
        {
            _EnsureSpace(ref _Entries, _EntryCount);
        }
    }

    /// <summary>Allocates or doubles <paramref name="array"/> when <paramref name="used"/> reaches its
    /// length.</summary>
    /// <typeparam name="T">Element type of the table.</typeparam>
    /// <param name="array">Table backing array to initialize or grow.</param>
    /// <param name="used">Number of slots currently populated.</param>
    private static void _EnsureSpace<T>(ref T[]? array, int used)
    {
        if (array is null)
        {
            array = new T[_InitialCapacity];
        }
        else if (array.Length == used)
        {
            Array.Resize(ref array, Math.Min(used * 2, MaxEntries));
        }
    }

    /// <summary>Stores a lazy registration in the pre-sized table selected by
    /// <paramref name="useContainerValue"/>.</summary>
    /// <param name="callback">Non-null populator delegate.</param>
    /// <param name="input">Callback input stored when <paramref name="useContainerValue"/> is
    /// <see langword="false"/>.</param>
    /// <param name="shared">Optional shared state stored when <paramref name="useContainerValue"/> is
    /// <see langword="false"/>.</param>
    /// <param name="useContainerValue">
    /// <see langword="true"/> to store only <paramref name="callback"/> and read the container value on
    /// <see cref="Take"/>.
    /// </param>
    /// <returns>
    /// Non-zero 16-bit encoded slot handle (<c>1..0x7FFF</c> for <see cref="_Callbacks"/>, <c>0x8001..0xFFFF</c> for
    /// <see cref="_Entries"/>).
    /// </returns>
    internal ushort Add(LazyPopulator callback, in FieldValue input, object? shared, bool useContainerValue)
    {
        if (useContainerValue)
        {
            _Callbacks![_CallbackCount] =
                callback; // Invariant: EnsureCapacityForOne allocated _Callbacks with room for _CallbackCount.
            return (ushort)++_CallbackCount;
        }
        _Entries![_EntryCount] = new LazyEntry { Populator = callback, Input = input, Shared =
            shared }; // Invariant: EnsureCapacityForOne allocated _Entries.
        return (ushort)(_ExplicitInputBit | ++_EntryCount);
    }

    /// <summary>
    /// Detaches and clears the entry for <paramref name="slot"/> before invoking user code so a nested registration
    /// may safely resize either table and a reentrant read cannot execute the callback twice.
    /// </summary>
    /// <param name="slot">Encoded non-zero handle returned by <see cref="Add"/>.</param>
    /// <param name="containerValue">Published container value used as input for short registrations.</param>
    /// <returns>The detached <see cref="LazyEntry"/>; <see cref="LazyEntry.Populator"/> is <see langword="null"/> if
    /// already taken.</returns>
    internal readonly LazyEntry Take(ushort slot, in FieldValue containerValue)
    {
        int index = (slot & MaxEntries) - 1;
        if ((slot & _ExplicitInputBit) != 0)
        {
            LazyEntry entry = _Entries![
                index]; // Invariant: _ExplicitInputBit handles are only issued after _Entries allocation.
            _Entries[index] = default;
            return entry;
        }
        LazyPopulator? callback = _Callbacks![
            index]; // Invariant: short handles are only issued after _Callbacks allocation.
        _Callbacks[index] = null;
        return new LazyEntry { Populator = callback, Input = containerValue };
    }

    /// <summary>Clears all used entries so GC references do not survive across
    /// <see cref="Packet.PrepareForReuse"/>.</summary>
    internal void Reset()
    {
        if (_CallbackCount > 0)
        {
            Array.Clear(_Callbacks!, 0,
                _CallbackCount); // Invariant: _CallbackCount > 0 implies _Callbacks is non-null.
            _CallbackCount = 0;
        }
        if (_EntryCount > 0)
        {
            Array.Clear(_Entries!, 0, _EntryCount); // Invariant: _EntryCount > 0 implies _Entries is non-null.
            _EntryCount = 0;
        }
    }
}

#endregion
