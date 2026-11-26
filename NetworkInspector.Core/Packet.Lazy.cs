// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.Core;

public sealed partial class Packet
{
    #region Lazy fields

    /// <summary>
    /// How many lazy populators the current thread is executing right now (nesting counts). A thread inside a populator never
    /// waits for another lazy field that is being populated: the field in progress may be the one it is populating itself
    /// (post-Seal a populator that reads its own container would spin for ever), and two populators waiting for each other's
    /// field would deadlock. Such a read sees the children linked so far, without waiting. Thread-static
    /// because the limit and reentrant wait decision concern the calling thread. Updated once
    /// per populator call. Rejected: a thread id in the field body (a layout change on the hottest struct for a rare case) and
    /// a try/finally-free counter (an exception in a populator would leave the thread "inside" for good).
    /// </summary>
    [ThreadStatic]
    private static int _PopulatorDepth;

    // A post-seal writer can only modify links in its claimed subtree. Nested materialization on this
    // thread temporarily replaces the claim and restores it before returning to its calling populator.
    [ThreadStatic]
    private static Packet? _WritingPacket;
    [ThreadStatic]
    private static ushort _WritingContainer;

    /// <summary>
    /// The parse writer stores outer callbacks here. Each field's claim gives one reader exclusive
    /// access to its delegate slot. The pending count lives on the packet for cheap reader fast paths.
    /// </summary>
    private LazyPopulatorRegistry _Lazy;

    /// <summary>
    /// Number of lazy materializations in flight after the seal (<see cref="Interlocked"/>). A recycle refuses to run while it
    /// is not 0, so no populator reads storage that is cleared.
    /// </summary>
    private volatile int _ActiveLazyMaterializations;

    /// <summary>Number of active materializing calls. A joined reader participates in the same recycle exclusion as its writer.</summary>
    internal int ActiveLazyMaterializations => _ActiveLazyMaterializations;

    /// <summary>
    /// Whether any lazy fields exist that have not been populated yet.
    /// O(1) volatile load of the pending-populator count for cross-thread visibility.
    /// </summary>
    public bool HasUnpopulatedLazyFields
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Volatile.Read(ref _PendingLazyCount) > 0;
    }

    /// <summary>
    /// Completes a lazy insertion. Only the parse writer can register deferred work. A descendant of a lazy
    /// container is filled inline, including descendants added through a cursor obtained by navigation.
    /// </summary>
    internal void RegisterLazyPopulator(
        FieldId fieldId, ushort fieldIndex, scoped in FieldValue value, LazyString customText, LazyPopulator populator,
        MutField.Ancestry parentPath = MutField.Ancestry.Unknown, bool notifyInsert = false)
    {
        if (!_HasFieldTree)
        {
            _RegisterSkipPopulator(fieldId, in value, customText, populator, parentPath);
            return;
        }

        ref FieldBody body = ref _Fields.Slot(fieldIndex);
        bool inline = false;
        string? error = null;
        if (populator is null)
        {
            error = "Lazy populator must not be null.";
        }
        else if (!notifyInsert && body.IsLazyMaterializationInProgress())
        {
            error = "Lazy populator must not re-register the container being materialized.";
        }
        else
        {
            inline = parentPath == MutField.Ancestry.InsideLazy || _Finalized != 0 ||
                (parentPath == MutField.Ancestry.Unknown && _HasLazyAncestor(body.ParentIndex));
            if (!inline)
            {
                if (_Lazy.TryAdd(populator, out ushort lazyIndex))
                {
                    body.LazyIndex = lazyIndex;
                    // Only the parse writer may register; no concurrent decrement exists before seal.
                    _PendingLazyCount++;
                }
                else
                {
                    error = "Lazy populator table exceeded maximum slot count.";
                }
            }
        }

        // Publish the outer container's pending state before notifying user code. A reentrant observer may materialize
        // this container, or another populator may navigate here and append a logical descendant during OnField.
        // Parent notification still precedes child notification when the watch requests immediate expansion.
        bool observed = !_Observers.IsEmpty;
        if (notifyInsert && observed)
        {
            _ObserveProducedField(fieldId, in body.Value, in body.CustomText, fieldIndex, hasField: true);
        }
        if (error is not null)
        {
            SetFieldError(fieldIndex, error);
        }
        else if (inline)
        {
            MutField container = new(this, fieldIndex, fieldId, MutField.Ancestry.InsideLazy, MutField.Ancestry.InsideLazy);
            _RunPopulator(in container, populator!); // A null populator set error above.
        }
        else if (observed && _WatchExpands(fieldId))
        {
            MaterializeLazyField(fieldIndex);
        }
    }

    private void _RegisterSkipPopulator(FieldId fieldId, in FieldValue value, LazyString customText, LazyPopulator populator,
        MutField.Ancestry parentPath)
    {
        if (populator is null)
        {
            SetFieldError(FieldBody.SkipStorageIndex, "Lazy populator must not be null.");
        }
        else if (parentPath == MutField.Ancestry.InsideLazy || WantsSkipContents(fieldId))
        {
            _PushSkipScratch(fieldId, in value, customText);
            try
            {
                MutField scratch = new(this, _SkipScratchDepth, parentPath);
                _RunPopulator(in scratch, populator);
            }
            finally
            {
                _PopSkipScratch();
            }
        }
    }

    internal bool WantsSkipContents(FieldId id) => _HasParseHooks &&
        (_ActiveValueCache?.ShouldMaterialize(id) == true || (!_Observers.IsEmpty && _WatchExpands(id)));

    private bool _HasLazyAncestor(ushort parent)
    {
        while (parent != 0 && parent != FieldBody.NullIndex)
        {
            ref FieldBody ancestor = ref GetFieldRef(parent);
            if (ancestor.IsLazyContainer)
            {
                return true;
            }
            parent = ancestor.ParentIndex;
        }
        return false;
    }

    /// <summary>
    /// Completes the writer of a child list before a materializing read starts at an arbitrary field.
    /// A flat lookup can reach an eager descendant while its outer callback is still adding children.
    /// Post-seal descendants carry their outer slot, so joining it takes one lookup at any tree depth.
    /// </summary>
    internal void PrepareChildRead(ushort index)
    {
        if (!HasUnpopulatedLazyFields)
        {
            return;
        }

        int sealedCount = _SealedFieldCount;
        if (sealedCount > 0 && index >= sealedCount)
        {
            index = GetFieldRef(index).WriterContainer;
        }
        if (index != FieldBody.NullIndex && GetFieldRef(index).IsLazyPending)
        {
            MaterializeLazyField(index);
        }
    }

    private bool _RunPopulator(in MutField container, LazyPopulator populator)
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
            ParseResult result = populator(in container);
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
    /// Materializes a lazy field's children if not already populated.
    /// <para>
    /// <b>Pre-Seal (single-threaded):</b> Marks the field in progress before calling parser code, so a nested claim
    /// sees the marker. Only the parse thread can access the packet here. It neither counts the
    /// materializer in <c>_ActiveLazyMaterializations</c> nor consults the recycle gate nor spins, because no other thread
    /// reads or recycles the packet before <see cref="Seal"/>.
    /// </para>
    /// <para>
    /// <b>Post-Seal (concurrent):</b> Counts the materializer in
    /// <c>_ActiveLazyMaterializations</c> before re-reading the recycle gate, then per-field CAS
    /// so exactly one thread executes each populator; other threads spin until the field's lazy
    /// index clears, so every caller returns with a finished child list. Callers must therefore enter this method while the
    /// field is merely <i>in progress</i> as well (<see cref="FieldBody.IsLazyPending"/>, not
    /// <see cref="FieldBody.NeedsMaterialization"/>). A thread that is itself inside a populator does not wait (it could be
    /// waiting for its own field).
    /// </para>
    /// </summary>
    /// <param name="fieldIndex">Storage index of the container field.</param>
    /// <returns>
    /// <see langword="true"/> when this call ran the populator to its end; <see langword="false"/> when there was nothing to do,
    /// another thread populated the field (this call then waited for it), or the populator reported or threw an error (the
    /// error is recorded under the container and counted in <see cref="ErrorCount"/>).
    /// </returns>
    internal bool MaterializeLazyField(ushort fieldIndex)
    {
        if (!HasUnpopulatedLazyFields)
        {
            return false;
        }
        if (_Finalized == 0)
        {
            return _MaterializeDuringParse(fieldIndex);
        }

        // Publish Active before re-reading the gate so PrepareForReuse cannot sample zero
        // under a live materializer and Array.Clear cannot run under GetFieldRef.
        Interlocked.Increment(ref _ActiveLazyMaterializations);
        try
        {
            if (!_Lazy.HasTable || !HasUnpopulatedLazyFields || _RecycleGate != 0)
            {
                return false;
            }

            ref FieldBody body = ref GetFieldRef(fieldIndex);

            // Per-field pre-check before claiming (cheap filter)
            if (!body.NeedsMaterialization)
            {
                if (body.ReadLazyIndexVolatile() == 0)
                {
                    return false;
                }

                // Another thread is materializing this field — spin until complete, so the caller reads a finished child
                // list. Not from inside a populator (see _PopulatorDepth): there the field in progress may be our own.
                if (_PopulatorDepth == 0 && body.IsLazyMaterializationInProgress())
                {
                    SpinWait spin = default;
                    while (body.IsLazyMaterializationInProgress())
                    {
                        spin.SpinOnce();
                    }
                }
                return false;
            }

            SpinWait waiter = default;
            ushort lazyPopulatorIndex;
            while (!body.TryClaimLazyMaterialization(out lazyPopulatorIndex))
            {
                if (body.ReadLazyIndexVolatile() == 0 || _PopulatorDepth != 0)
                {
                    return false;
                }
                waiter.SpinOnce();
            }

            Packet? previousPacket = _WritingPacket;
            ushort previousContainer = _WritingContainer;
            _WritingPacket = this;
            _WritingContainer = fieldIndex;
            try
            {
                return _RunStoredPopulator(fieldIndex, body.FieldId, lazyPopulatorIndex);
            }
            finally
            {
                _WritingPacket = previousPacket;
                _WritingContainer = previousContainer;
                body.FinishLazyMaterialization();
                Interlocked.Decrement(ref _PendingLazyCount);
            }
        }
        finally
        {
            Interlocked.Decrement(ref _ActiveLazyMaterializations);
        }
    }

    // The parse thread is the sole reader and writer. There is no callback between reading the pending slot and
    // setting the marker. A reentrant call from the populator sees the marker and returns immediately.
    private bool _MaterializeDuringParse(ushort fieldIndex)
    {
        ref FieldBody body = ref GetFieldRef(fieldIndex);
        ushort slot = body.LazyIndex;
        if (slot == 0 || slot >= FieldBody.LazyIndexMaterializingBit)
        {
            return false;
        }
        body.LazyIndex = (ushort)(slot | FieldBody.LazyIndexMaterializingBit);
        try
        {
            return _RunStoredPopulator(fieldIndex, body.FieldId, slot);
        }
        finally
        {
            body.FinishLazyMaterialization();
            _PendingLazyCount--;
        }
    }

    private bool _RunStoredPopulator(ushort fieldIndex, FieldId fieldId, ushort slot)
    {
        MutField container = new(this, fieldIndex, fieldId, MutField.Ancestry.InsideLazy, MutField.Ancestry.Ordinary);
        return _RunPopulator(in container, _Lazy.Take(slot));
    }

    /// <summary>
    /// Materializes all lazy fields that have not been populated yet.
    /// <para>
    /// <b>Pre-Seal:</b> Called single-threaded during parse. Takes no recycle-gate or active-materializer accounting
    /// and does not spin; <see cref="MaterializeLazyField"/> makes a single claim attempt per field.
    /// </para>
    /// <para>
    /// <b>Post-Seal:</b> Thread-safe. Multiple threads may call concurrently; each waits
    /// until all lazy fields are fully populated before returning. A thread that is itself inside a populator does not
    /// wait for the fields that are still in progress (one of them may be its own container).
    /// </para>
    /// </summary>
    public void MaterializeAll()
    {
        if (!HasUnpopulatedLazyFields)
        {
            return;
        }

        // Only the parse writer can append further independent deferred containers. Sealed readers
        // can restrict the scan to the original prefix and join the claim for each container.
        if (_Finalized == 0)
        {
            _MaterializeRegistered(_FieldCount, parsing: true);
        }
        else
        {
            // Count the whole scan so PrepareForReuse cannot Array.Clear between fields
            // while GetFieldRef runs with _ActiveLazyMaterializations at 0.
            Interlocked.Increment(ref _ActiveLazyMaterializations);
            try
            {
                if (_RecycleGate == 0)
                {
                    _MaterializeRegistered(_SealedFieldCount, parsing: false);
                }
            }
            finally
            {
                Interlocked.Decrement(ref _ActiveLazyMaterializations);
            }
        }
    }

    // A sealed packet has a fixed set of deferred containers. Acquire or wait for each pending
    // container in that prefix, including work already claimed by a different reader.
    private void _MaterializeRegistered(int count, bool parsing)
    {
        for (int i = 0; i < count && HasUnpopulatedLazyFields; i++)
        {
            if ((!_Fields.HasChunkFailure || _Fields.IsAddressable(i)) && GetFieldRef(i).IsLazyPending)
            {
                MaterializeLazyField((ushort)i);
                if (parsing)
                {
                    // A parse-time callback can also insert an independent sibling outside its own subtree.
                    count = _FieldCount;
                }
            }
        }
    }

    #endregion
}
