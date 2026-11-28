// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.Core.Fields;

/// <summary>Data supplied to one callback.</summary>
internal struct LazyEntry
{
    internal LazyPopulator? Populator;
    internal FieldValue Input;
    internal object? Shared;
}

/// <summary>The short overload stores only a callback. Explicit inputs have their own packet-owned table.</summary>
internal struct LazyPopulatorRegistry
{
    internal const int MaxEntries = 0x7FFF;
    private const int _ExplicitInputBit = 0x8000;
    private const int _InitialCapacity = 4;
    private LazyPopulator?[]? _Callbacks;
    private LazyEntry[]? _Entries;
    private int _CallbackCount;
    private int _EntryCount;

    internal readonly bool HasTable => _Callbacks is not null || _Entries is not null;

    /// <summary>Reserves the appropriate slot before any field or link becomes visible.</summary>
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

    internal ushort Add(LazyPopulator callback, in FieldValue input, object? shared, bool useContainerValue)
    {
        if (useContainerValue)
        {
            _Callbacks![_CallbackCount] = callback;
            return (ushort)++_CallbackCount;
        }
        _Entries![_EntryCount] = new LazyEntry { Populator = callback, Input = input, Shared = shared };
        return (ushort)(_ExplicitInputBit | ++_EntryCount);
    }

    /// <summary>Detaches the entry before invoking user code. A nested registration may resize either table.</summary>
    internal readonly LazyEntry Take(ushort slot, in FieldValue containerValue)
    {
        int index = (slot & MaxEntries) - 1;
        if ((slot & _ExplicitInputBit) != 0)
        {
            LazyEntry entry = _Entries![index];
            _Entries[index] = default;
            return entry;
        }
        LazyPopulator? callback = _Callbacks![index];
        _Callbacks[index] = null;
        return new LazyEntry { Populator = callback, Input = containerValue };
    }

    internal void Reset()
    {
        if (_CallbackCount > 0)
        {
            Array.Clear(_Callbacks!, 0, _CallbackCount);
            _CallbackCount = 0;
        }
        if (_EntryCount > 0)
        {
            Array.Clear(_Entries!, 0, _EntryCount);
            _EntryCount = 0;
        }
    }
}
