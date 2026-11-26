// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.Core.Fields;

/// <summary>
/// Per-packet slots for deferred containers. Only the parse writer adds slots. Seal publishes the
/// final table, after which only the thread holding a field's materialization claim takes its slot.
/// Reset requires exclusive ownership. Keep this mutable struct embedded in its packet.
/// </summary>
internal struct LazyPopulatorRegistry
{
    private const int _InitialCapacity = 8;
    private const int _SlabCapacity = 512;

    [ThreadStatic]
    private static SlabAllocator<LazyPopulator>? _Slab;

    private LazyPopulator[]? _Table;
    private int _Offset;
    private int _Capacity;
    private int _AllocatedCount;

    internal readonly bool HasTable => _Table is not null;

    /// <summary>Adds one delegate and returns its 1-based index. Bit 15 belongs to the field's claim.</summary>
    internal bool TryAdd(LazyPopulator populator, out ushort lazyIndex)
    {
        if (_AllocatedCount >= FieldBody.LazyIndexMaterializingBit - 1)
        {
            lazyIndex = 0;
            return false;
        }

        if (_AllocatedCount == _Capacity)
        {
            _Grow();
        }
        _Table![_Offset + _AllocatedCount++] = populator;
        lazyIndex = (ushort)_AllocatedCount;
        return true;
    }

    private void _Grow()
    {
        if (_Table is null)
        {
            SlabAllocation.Allocate(ref _Slab, _SlabCapacity, _InitialCapacity, out _Table, out _Offset);
            _Capacity = _InitialCapacity;
            return;
        }

        LazyPopulator[] grown = new LazyPopulator[_Capacity * 2];
        _Table.AsSpan(_Offset, _AllocatedCount).CopyTo(grown);
        // Other packets can keep the slab alive. Release this slice's references after copying.
        Array.Clear(_Table, _Offset, _AllocatedCount);
        _Table = grown;
        _Offset = 0;
        _Capacity = grown.Length;
    }

    /// <summary>The caller holds the field's exclusive claim. Each consumer clears a different slot.</summary>
    internal readonly LazyPopulator Take(ushort lazyIndex)
    {
        ref LazyPopulator slot = ref _Table![_Offset + lazyIndex - 1];
        LazyPopulator populator = slot;
        slot = null!;
        return populator;
    }

    /// <summary>Releases unconsumed delegates and keeps the table for the next parse.</summary>
    internal void Reset()
    {
        if (_AllocatedCount > 0)
        {
            Array.Clear(_Table!, _Offset, _AllocatedCount);
            _AllocatedCount = 0;
        }
    }
}
