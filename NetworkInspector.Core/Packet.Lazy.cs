// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.Core;

public sealed partial class Packet
{
    #region Lazy fields

    /// <summary>Number of spin iterations before a waiting materializing reader may sleep.</summary>
    private const int _WriterSleepThreshold = 256;

    /// <summary>
    /// Depth of callbacks on the current thread, including callbacks on other packets. Enforces the nesting limit and
    /// avoids a wait cycle when two callbacks read each other's packets. A same-thread read of its own callback
    /// sees the children published so far.
    /// </summary>
    [ThreadStatic]
    private static int _PopulatorDepth;

    /// <summary>
    /// The packet writer stores pending callbacks here. Its materialization claim gives it exclusive
    /// access to its delegate slot. The pending count lives on the packet for cheap reader fast paths.
    /// </summary>
    private LazyPopulatorRegistry _Lazy;

    /// <summary>
    /// Whether any lazy fields exist that have not been populated yet.
    /// O(1) volatile load of the pending-populator count for cross-thread visibility.
    /// </summary>
    public bool HasUnpopulatedLazyFields
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Volatile.Read(ref _PendingLazyCount) > 0;
    }

    internal bool WantsSkipContents(FieldId id) => _HasParseHooks &&
        (_ActiveValueCache?.ShouldMaterialize(id) == true || (!_Observers.IsEmpty && _WatchExpands(id)));

    // Only the packet writer reads and saves this scope. A request for a whole subtree also covers lazy children
    // created by its callback, even if an intermediate container is absent from the selected columns.
    private bool _ExpandNested;

    /// <summary>
    /// Joins an expansion when a materializing reader reached a child while its writer was still appending siblings.
    /// A lookup on an eager field published after seal may reach the unfinished subtree through storage order.
    /// </summary>
    internal void PrepareChildRead(ushort index)
    {
        if (!HasUnpopulatedLazyFields || index == FieldBody.NullIndex)
        {
            return;
        }

        if (GetFieldRef(index).IsLazyPending)
        {
            MaterializeLazyField(index);
        }
        else if (_Finalized != 0 && index >= _SealedFieldCount && Volatile.Read(ref _Writer) != 0)
        {
            MaterializeLazyField(index);
        }
    }

    private bool _RunPopulator(in MutField container, in FieldValue input, object? shared, LazyPopulator populator)
    {
        if (_PopulatorDepth != 0)
        {
            LimitValue limit = Stack.Limits.MaxLazyDepth.Value;
            if (_PopulatorDepth >= limit.Ceiling)
            {
                SetFieldError(container.StorageIndex, CoreLimits.MaxLazyDepth.HitMessage(
                    Invariant($"Lazy populator nesting reached {_PopulatorDepth} levels"), limit));
                return false;
            }
        }

        _PopulatorDepth++;
        try
        {
            LazyContext context = new(in container, in input, shared);
            ParseResult result = populator(in context);
            if (result.TryGetError(out ParseError error))
            {
                SetFieldError(container.StorageIndex, Invariant($"Lazy field population failed: {error}"));
                return false;
            }
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            RecordCaughtError(container.StorageIndex, BuildCaughtExceptionText(ex, includeStackTrace: false));
            return false;
        }
        finally
        {
            _PopulatorDepth--;
        }
    }

    /// <summary>
    /// Materializes a pending container with the packet's single writer. The registry slot is consumed before invoking
    /// the callback, so a reentrant read stays within the existing claim. Other threads see pending until it finishes.
    /// </summary>
    internal bool MaterializeLazyField(ushort fieldIndex, bool descendants = false)
    {
        if (!HasUnpopulatedLazyFields || !_TryEnterWriter(out bool release))
        {
            return false;
        }

        try
        {
            return fieldIndex < _FieldCount && _RunPending(fieldIndex, descendants);
        }
        finally
        {
            if (release)
            {
                Volatile.Write(ref _Writer, 0);
            }
        }
    }

    /// <summary>Takes the writer or reenters a claim already held by this thread. A recycle invalidates a waiting reader.</summary>
    private bool _TryEnterWriter(out bool release)
    {
        release = false;
        int thread = Environment.CurrentManagedThreadId;
        if (Volatile.Read(ref _Writer) == thread)
        {
            return true;
        }

        ushort stamp = ParseStamp;
        SpinWait wait = default;
        while (_Finalized != 0 && stamp == ParseStamp)
        {
            if (Interlocked.CompareExchange(ref _Writer, thread, 0) == 0)
            {
                if (stamp == ParseStamp && _Finalized != 0)
                {
                    release = true;
                    return true;
                }
                Volatile.Write(ref _Writer, 0);
                return false;
            }
            if (_PopulatorDepth != 0)
            {
                // This thread already writes another packet. Joining its peer could form an inter-packet cycle.
                return false;
            }
            wait.SpinOnce(_WriterSleepThreshold);
        }
        return false;
    }

    /// <summary>Runs one registry entry once and restores the writer's outer scope before releasing the pending count.</summary>
    private bool _RunPending(ushort container, bool descendants)
    {
        ref FieldBody body = ref GetFieldRef(container);
        ushort slot = body.LazyIndex;
        if (slot == 0)
        {
            return false;
        }
        LazyEntry entry = _Lazy.Take(slot, in body.Value);
        if (entry.Populator is not { } populator)
        {
            return false;
        }

        bool previousDemand = _ExpandNested;
        _ExpandNested = descendants || _ActiveValueCache?.ShouldMaterialize(body.FieldId) == true;
        (ushort outer, int start) = (_ClaimContainer, _ClaimStart);
        (_ClaimContainer, _ClaimStart) = (container, _FieldCount);
        try
        {
            MutField cursor = new(this, container, body.FieldId);
            return _RunPopulator(in cursor, in entry.Input, entry.Shared, populator);
        }
        finally
        {
            _ExpandNested = previousDemand;
            bool nestedWrites = outer != FieldBody.NullIndex && start >= 0 && _FieldCount > (_ClaimStart >= 0 ? _ClaimStart : ~_ClaimStart);
            (_ClaimContainer, _ClaimStart) = (outer, nestedWrites ? ~start : start);
            body.FinishLazyMaterialization();
            Volatile.Write(ref _PendingLazyCount, _PendingLazyCount - 1);
        }
    }

    /// <summary>Completes all outstanding containers, taking the writer once for the traversal.</summary>
    public void MaterializeAll() => _MaterializeSelected(null);

    /// <summary>Completes potential producers of a cache column. A reentrant pull can encounter its own unfinished callback.</summary>
    internal bool MaterializeFor(ValueCache cache) => _MaterializeSelected(cache);

    private bool _MaterializeSelected(ValueCache? cache)
    {
        if (!HasUnpopulatedLazyFields)
        {
            return true;
        }
        if (!_TryEnterWriter(out bool release))
        {
            return false;
        }

        try
        {
            bool complete = true;
            int end = _FieldCount;
            for (int i = 0; i < end && HasUnpopulatedLazyFields; i++)
            {
                ref FieldBody body = ref GetFieldRef(i);
                if (body.IsLazyPending && (cache is null || cache.ShouldMaterialize(body.FieldId)))
                {
                    _RunPending((ushort)i, descendants: true);
                    complete &= !body.IsLazyPending;
                    end = _FieldCount;
                }
            }
            return complete;
        }
        finally
        {
            if (release)
            {
                Volatile.Write(ref _Writer, 0);
            }
        }
    }

    #endregion
}
