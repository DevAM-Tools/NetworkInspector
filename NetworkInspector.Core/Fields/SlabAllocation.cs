// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.Core.Fields;

/// <summary>
/// Slab allocation helper of the packet field storage and the lazy-populator table: takes a slice from the caller's
/// thread-static <see cref="SlabAllocator{T}"/> and replaces the slab when it cannot serve the request.
/// </summary>
/// <remarks>
/// Lives beside <see cref="SlabAllocator{T}"/> and not on it because <c>SlabAllocator.cs</c> is link-compiled into
/// <c>NetworkInspector.Sources</c>, which does not need this helper. Thread safety: the caller passes its own thread-static slab by
/// reference, so no synchronization is needed. The JIT specializes the method per slot type, so there is no boxing or virtual
/// dispatch.
/// </remarks>
internal static class SlabAllocation
{
    /// <summary>
    /// Allocates <paramref name="count"/> consecutive slots from <paramref name="slab"/>; when the slab is missing or full, a new
    /// slab of at least <paramref name="count"/> slots replaces it first.
    /// </summary>
    /// <typeparam name="T">The slot type of the slab.</typeparam>
    /// <param name="slab">The caller's thread-static slab; replaced by a new slab when the current one cannot serve the request.</param>
    /// <param name="slabCapacity">Slot capacity of a new slab; raised to <paramref name="count"/> when smaller.</param>
    /// <param name="count">Number of consecutive slots to allocate; greater than zero.</param>
    /// <param name="buffer">The backing array that holds the slots.</param>
    /// <param name="offset">Index of the first allocated slot in <paramref name="buffer"/>.</param>
    /// <exception cref="UnreachableException">A fresh slab of sufficient capacity refused the allocation (a broken invariant).</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Allocate<T>(ref SlabAllocator<T>? slab, int slabCapacity, int count, out T[] buffer, out int offset)
    {
        if (slab is not null && slab.TryAllocate(count, out buffer, out offset))
        {
            return;
        }

        // The current slab is full or does not exist. A new slab of at least count slots always has room: TryAllocate fails only
        // when count exceeds the free space. The old slab's backing array stays alive through the references of its consumers.
        slab = new SlabAllocator<T>(Math.Max(slabCapacity, count));
        if (!slab.TryAllocate(count, out buffer, out offset))
        {
            throw new UnreachableException("A fresh slab of sufficient capacity refused an allocation.");
        }
    }
}
