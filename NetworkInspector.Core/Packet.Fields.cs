// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.Core;

public sealed partial class Packet
{
    #region Field slot access and skip storage

    /// <summary>Synthetic root slot of a Skip parse, which omits the field storage. Unused on Build.</summary>
    private FieldBody _SkipRootBody;

    /// <summary>
    /// Scratch stack of throwaway container bodies for skip-tree lazy populators that must read <c>container.Value</c>.
    /// Allocated on first use and recycled in place.
    /// </summary>
    private FieldBody[]? _SkipScratchStack;

    /// <summary>Number of live entries of <see cref="_SkipScratchStack"/>; 0 outside a skip-mode populator.</summary>
    private int _SkipScratchDepth;

    internal bool IsActiveSkipScratch(int depth) => depth == _SkipScratchDepth;

    // A stack-only callback cursor cannot escape its own invocation; unlike the current scratch top,
    // its frame identity remains stable while a nested inline callback runs.
    internal FieldId GetSkipScratchFieldId(int depth) => _SkipScratchStack![depth - 1].FieldId;

    /// <summary>
    /// Returns the number of fields currently materialized in the tree.
    /// When <paramref name="materialize"/> is <see langword="true"/>, all pending lazy fields
    /// are materialized first so the returned value reflects the complete field count.
    /// </summary>
    /// <param name="materialize">
    /// <see langword="true"/> to populate all pending lazy fields first (waits for populators running on other threads after
    /// the seal); <see langword="false"/> to count only the fields linked so far.
    /// </param>
    /// <returns>
    /// The reader-visible storage count, including the root; at least 1. It also counts a slot that a failed insert left
    /// behind as a tombstone: flat iteration and lookups skip such a slot, so the count can exceed the number of fields.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int FieldCount(bool materialize)
    {
        if (materialize)
        {
            MaterializeAll();
        }
        // `_FieldCount` is volatile, so every read is already a volatile read.
        // Seal publishes the pre-Seal bulk parse; post-Seal appends publish via `_PublishFieldCount`.
        return _FieldCount;
    }

    /// <summary>
    /// Returns a mutable reference to the field body at the given storage index. Build mode reads
    /// <see cref="FieldStorage.Slot"/> (first or follow-up chunk); Skip mode routes the root and the
    /// skip index to <see cref="_GetSkipBody"/>. All stored <see cref="ushort"/> indices in <see cref="FieldBody"/>
    /// are storage indices.
    /// </summary>
    /// <param name="index">Storage index of the slot; must be below the allocated count (not checked in Build mode).</param>
    /// <returns>A reference to the slot; stays valid because chunks never move.</returns>
    /// <exception cref="InvalidOperationException">Skip mode and <paramref name="index"/> is neither the root nor the skip index.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ref FieldBody GetFieldRef(int index)
    {
        if (!_HasFieldTree)
        {
            return ref _GetSkipBody(index);
        }

        return ref _Fields.Slot(index);
    }

    /// <summary>
    /// Skip-mode slot: index 0 is the synthetic root, <see cref="FieldBody.SkipStorageIndex"/> the top of the lazy
    /// scratch stack; any other index (or the skip index without scratch) throws. Kept out of line so the Build path
    /// of <see cref="GetFieldRef"/> stays small.
    /// </summary>
    /// <param name="index">0 for the synthetic root, or <see cref="FieldBody.SkipStorageIndex"/> for the scratch top.</param>
    /// <returns>A reference to the root body or to the top scratch body.</returns>
    /// <exception cref="InvalidOperationException">Any other index, or the skip index while no scratch body is pushed.</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private ref FieldBody _GetSkipBody(int index)
    {
        if (index == FieldBody.SkipStorageIndex && _SkipScratchDepth > 0)
        {
            FieldBody[] scratch = _SkipScratchStack!; // Invariant: _SkipScratchDepth > 0 only after _PushSkipScratch allocated the stack.
            return ref scratch[_SkipScratchDepth - 1];
        }

        if (index != 0)
        {
            ThrowHelpers.ThrowSkipFieldTreeValue();
        }

        return ref _SkipRootBody;
    }

    /// <summary>
    /// Pushes a throwaway container body for a skip-mode lazy populator (see <see cref="RegisterLazyPopulator"/>). The
    /// stack array is allocated on first use and then recycled in place, so a skip parse allocates only for nesting
    /// deeper than before. Parse-thread only.
    /// </summary>
    /// <param name="fieldId">The temporary container's registered id.</param>
    /// <param name="value">Its value for this callback.</param>
    /// <param name="text">Its custom display text.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void _PushSkipScratch(FieldId fieldId, in FieldValue value, LazyString text)
    {
        if (_SkipScratchStack is null)
        {
            _SkipScratchStack = new FieldBody[4];
        }
        else if (_SkipScratchDepth >= _SkipScratchStack.Length)
        {
            Array.Resize(ref _SkipScratchStack, _SkipScratchStack.Length * 2);
        }

        _SkipScratchStack[_SkipScratchDepth].InitializeChild(fieldId, in value, text, FieldBody.NullIndex);
        _SkipScratchDepth++;
    }

    /// <summary>
    /// Pops the top skip scratch body and clears its slot so the value and text references are not retained.
    /// Parse-thread only; each call pairs with one <see cref="_PushSkipScratch"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void _PopSkipScratch()
    {
        _SkipScratchDepth--;
        // One writer owns this slot. Clear its references in place before a later projection reuses it.
        _SkipScratchStack![_SkipScratchDepth] = default;
    }

    /// <summary>
    /// Spins until <paramref name="index"/> is covered by the reader-visible <see cref="_FieldCount"/>
    /// so a tree walker that observed a volatile child/sibling pointer cannot read a default
    /// <see cref="FieldBody"/> before the matching <see cref="_PublishFieldCount"/>.
    /// </summary>
    /// <param name="index">A storage index read from a link of another field, or <see cref="FieldBody.NullIndex"/> for none.</param>
    /// <returns><paramref name="index"/>, once it is published (immediately for the null index).</returns>
    /// <remarks>
    /// Cost: one comparison when the index is published already. The wait is bounded by the writer between its link stores and
    /// its publish (a few stores), so the spin is short; an insert that throws in between publishes a tombstone, so it ends.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal ushort WaitUntilFieldPublished(ushort index)
    {
        if (index == FieldBody.NullIndex || index < _FieldCount)
        {
            return index;
        }

        return _WaitUntilFieldPublishedSlow(index);
    }

    /// <summary>
    /// Spins until <paramref name="index"/> is covered by <see cref="_FieldCount"/>.
    /// Slow path of <see cref="WaitUntilFieldPublished"/>; not inlined so coverage and the
    /// wait stay on this method.
    /// </summary>
    /// <param name="index">A storage index that is not yet below <see cref="_FieldCount"/>.</param>
    /// <returns><paramref name="index"/>, after it became published.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private ushort _WaitUntilFieldPublishedSlow(ushort index)
    {
        SpinWait spin = default;
        while (index >= _FieldCount)
        {
            spin.SpinOnce(FieldStorage.PublicationSleepThreshold);
        }

        return index;
    }

    #endregion

    #region Field cursors

    /// <summary>Gets the root of the field tree. Navigate from here with Field parent/child/sibling APIs or iterators.</summary>
    /// <returns>A read cursor on the root field (storage index 0); also valid on a Skip parse, where only the root exists.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Field RootField() => new(this, 0, Stack.RootFieldId);

    /// <summary>
    /// Tries to wrap the field body at a storage index. Returns false if out of range.
    /// Storage indexes are packet-owned; this is not a public navigation API.
    /// External callers use <see cref="RootField"/>, Field tree navigation, or
    /// <see cref="IterFieldsDfs"/> / <see cref="IterFieldsFlat"/>.
    /// </summary>
    /// <param name="index">Storage index of the field.</param>
    /// <param name="field">The read cursor on success; <see langword="default"/> when the index is not published.</param>
    /// <returns><see langword="true"/> when <paramref name="index"/> is below the reader-visible field count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryGetFieldAt(ushort index, out Field field)
    {
        if (index >= _FieldCount || (_HasFieldTree && IsTombstone(index)))
        {
            field = default;
            return false;
        }
        field = new Field(this, index);
        return true;
    }

    // Raw iterator constructors are public. Validate the caller's index before any slot access.
    internal bool IsPublishedTreeSlot(ushort index) => _HasFieldTree && index < _FieldCount && !IsTombstone(index);

    /// <summary>Gets a mutable field reference to the root field for protocol parsing.</summary>
    /// <returns>A write cursor on the root field (storage index 0).</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal MutField RootFieldMut() => new(this, 0, Stack.RootFieldId, MutField.Ancestry.Ordinary, MutField.Ancestry.Ordinary);

    /// <summary>Tries to get a mutable field reference by index. Returns false if out of range.</summary>
    /// <param name="index">Storage index of the field.</param>
    /// <param name="field">The write cursor on success; <see langword="default"/> when the index is not published.</param>
    /// <returns><see langword="true"/> when <paramref name="index"/> is below the reader-visible field count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryGetFieldMutAt(ushort index, out MutField field)
    {
        if (index >= _FieldCount || (_HasFieldTree && IsTombstone(index)))
        {
            field = default;
            return false;
        }
        field = new MutField(this, index, GetFieldRef(index).FieldId);
        return true;
    }

    #endregion

    #region Field lookup and iteration

    /// <summary>
    /// Searches the flat field array for a field with the given ID and returns its value.
    /// Convenience wrapper over <see cref="TryGetNextField"/> that always starts
    /// from the beginning of the field array (first occurrence wins). Copies the value (32 bytes); to read a value
    /// repeatedly or to see custom text, use <see cref="TryGetNextField"/> and read <c>field.Value</c> by reference.
    /// </summary>
    /// <param name="fieldId">The field ID to search for.</param>
    /// <param name="value">Receives the field value if found.</param>
    /// <param name="materialize">
    /// When <see langword="true"/>, triggers targeted lazy materialization if the
    /// field is not found in eagerly-populated fields.
    /// When <see langword="false"/>, only searches already-materialized fields.
    /// </param>
    /// <returns><see langword="true"/> if the field was found; otherwise <see langword="false"/>.</returns>
    public bool TryGetFieldValue(FieldId fieldId, out FieldValue value, bool materialize)
    {
        FieldLookupCookie cookie = FieldLookupCookie.Start;
        if (!TryGetNextField(fieldId, ref cookie, out Field field, materialize))
        {
            value = FieldValue.None;
            return false;
        }

        value = field.Value;
        return true;
    }

    /// <summary>
    /// Searches the flat field array for the next occurrence of a field with the given ID, starting from the position encoded in
    /// <paramref name="cookie"/>, and returns it as a <see cref="Field"/>: its value (<c>field.Value</c>, a reference to the
    /// field's own storage) and its custom text are readable. Returns each occurrence on successive calls, enabling iteration over
    /// multi-occurrence fields (e.g., tunneled packets with inner and outer IP headers, repeated options).
    /// </summary>
    /// <remarks>
    /// <para><b>Cookie semantics:</b> The cookie is an opaque continuation token. Use <see cref="FieldLookupCookie.Start"/> for the
    /// first call. After each successful call it is updated so that the next call continues after the found field; after an
    /// unsuccessful call it is parked at the end of the searched range.</para>
    /// <para><b>Usage pattern:</b></para>
    /// <code>
    /// FieldLookupCookie cookie = FieldLookupCookie.Start;
    /// while (packet.TryGetNextField(ipSrcFieldId, ref cookie, out Field field, materialize: false))
    /// {
    ///     ref readonly FieldValue value = ref field.Value; // no 32-byte copy; process each occurrence of ip.src
    /// }
    /// // Pass materialize: true when the lookup must wait for lazy containers.
    /// </code>
    /// <para><b>Lazy materialization (when <c>materialize</c> is true):</b> If the field is not found among eagerly-populated
    /// fields, search every pending container that can produce the requested id, including extension containers with unknown output,
    /// so the common case (found eagerly) costs nothing extra. Materialization appends new fields at the end of the flat array, so
    /// after the first scan only the newly appended fields are scanned after each step.
    /// One pass covers the registered containers because each builds its entire subtree inline.</para>
    /// </remarks>
    /// <seealso cref="TryGetFieldValue"/>
    /// <seealso cref="FieldLookupCookie"/>
    /// <param name="fieldId">The field ID to search for.</param>
    /// <param name="cookie">
    /// Opaque continuation token. Use <see cref="FieldLookupCookie.Start"/> for the first call; do not modify it between calls.
    /// </param>
    /// <param name="field">Receives the field wrapper if found.</param>
    /// <param name="materialize">
    /// When <see langword="true"/>, triggers targeted lazy materialization if the
    /// field is not found in eagerly-populated fields.
    /// </param>
    /// <returns><see langword="true"/> if a (next) occurrence was found; otherwise <see langword="false"/>.</returns>
    public bool TryGetNextField(FieldId fieldId, ref FieldLookupCookie cookie, out Field field, bool materialize)
    {
        int count = _FieldCount;

        if (_TryFindField(fieldId, ref cookie, count, out field))
        {
            return true;
        }

        if (materialize)
        {
            if (HasUnpopulatedLazyFields && Stack.GetField(fieldId) is not null)
            {
                // After sealing, only the original prefix can hold deferred containers.
                if (_Finalized != 0)
                {
                    count = _SealedFieldCount;
                }
                for (int i = 0; i < count && HasUnpopulatedLazyFields; i++)
                {
                    if (_Fields.HasChunkFailure && !_Fields.IsAddressable(i))
                    {
                        continue;
                    }
                    ref FieldBody body = ref GetFieldRef(i);
                    if (body.IsLazyPending && FieldWatch.CanLazyProduce(Stack, body.FieldId, fieldId))
                    {
                        MaterializeLazyField((ushort)i);
                        if (_Finalized == 0)
                        {
                            count = _FieldCount;
                        }
                        if (_TryFindField(fieldId, ref cookie, _FieldCount, out field))
                        {
                            return true;
                        }
                    }
                }
            }

            // A reader may have completed the last container between our initial count and pending check.
            return _TryFindField(fieldId, ref cookie, _FieldCount, out field);
        }
        return false;
    }

    private bool _TryFindField(FieldId fieldId, ref FieldLookupCookie cookie, int end, out Field field)
    {
        // The caller acquired the published end before this flag: every failure in that fixed prefix is already visible.
        bool chunkFailed = _Fields.HasChunkFailure;
        for (int i = cookie.Position; i < end; i++)
        {
            if ((!chunkFailed || _Fields.IsAddressable(i)) && GetFieldRef(i).FieldId == fieldId && !IsTombstone(i))
            {
                field = new Field(this, (ushort)i, fieldId);
                cookie.Position = i + 1;
                return true;
            }
        }
        cookie.Position = end;
        field = default;
        return false;
    }

    /// <summary>
    /// Iterates all fields in depth-first pre-order (including root).
    /// When <paramref name="materialize"/> is true, lazy fields are materialized during traversal.
    /// </summary>
    /// <param name="materialize">
    /// <see langword="true"/> to populate pending lazy fields as the walk reaches them; <see langword="false"/> to walk only
    /// the fields linked so far.
    /// </param>
    /// <returns>An enumerable over the packet's fields as read cursors; allocation-free.</returns>
    public FieldDfsEnumerable IterFieldsDfs(bool materialize) => new(this, materialize);

    /// <summary>
    /// Iterates all fields in storage order (linear walk over the internal array).
    /// When <paramref name="materialize"/> is true, lazy fields are materialized as encountered.
    /// </summary>
    /// <param name="materialize">
    /// <see langword="true"/> to populate pending lazy fields as the walk reaches them; <see langword="false"/> to walk only
    /// the fields linked so far.
    /// </param>
    /// <returns>An enumerable over the packet's fields as read cursors; allocation-free.</returns>
    public FieldFlatEnumerable IterFieldsFlat(bool materialize) => new(this, materialize);

    #endregion

    #region Field insert and publish

    /// <summary>
    /// Reserves capacity without publishing a field. Pre-Seal uses a plain increment of <see cref="_AllocatedFieldCount"/>.
    /// A reentrant cache callback can complete another field first, so the parse writer chooses the actual slot on return.
    /// Post-Seal uses <see cref="Interlocked.CompareExchange(ref int, int, int)"/> so concurrent
    /// lazy materializers cannot share a slot. Callers write the <see cref="FieldBody"/>, fix
    /// parent/sibling pointers, then publish via <see cref="_PublishFieldCount"/>. Throws
    /// <c>FieldAppendException</c> once <paramref name="limit"/> slots are allocated.
    /// </summary>
    /// <returns>The reserved capacity index. Each reservation must yield one published field or tombstone.
    /// After seal this index is also the field's final slot.</returns>
    /// <exception cref="FieldAppendException">The limit is reached.</exception>
    /// <param name="limit">Slot limit of this append.</param>
    /// <param name="postSeal">The caller's single read of <see cref="_Finalized"/> for this insert.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int _ReserveFieldSlot(int limit, bool postSeal)
    {
        if (postSeal)
        {
            int current = _AllocatedFieldCount;
            while (true)
            {
                if (current >= limit)
                {
                    ThrowHelpers.ThrowFieldAppend(ParseError.Custom("packet", "Maximum field count exceeded"));
                }

                int updated = Interlocked.CompareExchange(ref _AllocatedFieldCount, current + 1, current);
                if (updated == current)
                {
                    return current;
                }
                current = updated;
            }
        }

        int count = _AllocatedFieldCount;
        if (count >= limit)
        {
            ThrowHelpers.ThrowFieldAppend(ParseError.Custom("packet", "Maximum field count exceeded"));
        }
        _AllocatedFieldCount = count + 1;
        return count;
    }

    /// <summary>
    /// Publishes <paramref name="newCount"/> as the reader-visible <see cref="_FieldCount"/>
    /// after the field body and all parent / sibling linked-list stores. Post-Seal publication
    /// is in-order: this thread waits until the previous reserved index has been published so
    /// readers never observe a hole. Pre-Seal stores directly; <see cref="Seal"/> is the
    /// bulk publication fence for the parse.
    /// </summary>
    /// <param name="newCount">Reserved index + 1.</param>
    /// <param name="postSeal">The caller's single read of <see cref="_Finalized"/> for this insert.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void _PublishFieldCount(int newCount, bool postSeal)
    {
        if (!postSeal)
        {
            _FieldCount = newCount;
            return;
        }

        SpinWait spin = default;
        while (_FieldCount != newCount - 1)
        {
            // Other outer callbacks publish adjacent reservations. Yield early, but allow enough short turns
            // for the preceding writer to finish before sleeping a whole timer tick for a single field.
            spin.SpinOnce(FieldStorage.PublicationSleepThreshold);
        }
        // Volatile field write is a release store: linked-list stores happen-before this publish.
        _FieldCount = newCount;
    }

    /// <summary>
    /// Publishes a reserved slot as an unlinked tombstone so <see cref="_PublishFieldCount"/>
    /// cannot hang after a throw between reserve and the happy-path publish.
    /// Parent/sibling links are not written: tree walkers skip the hole; flat readers see a dead slot.
    /// Cold path: reads <see cref="_Finalized"/> itself (Seal cannot change while the insert that failed runs).
    /// </summary>
    /// <param name="reservedIndex">The next committed slot before seal, or this writer's reserved index after seal.</param>
    /// <param name="fieldId">The id of the field that failed to insert; used for the dead slot when the stack has no error field.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void _PublishReservedOrTombstone(int reservedIndex, FieldId fieldId)
    {
        bool postSeal = _Finalized != 0;
        FieldId tombstoneId = Stack.PacketErrorFieldId.IsValid
            ? Stack.PacketErrorFieldId
            : fieldId;
        try
        {
            _Fields.EnsureSlot(reservedIndex, postSeal) = new FieldBody(tombstoneId, FieldValue.None);
        }
        catch (FieldAppendException) when (_Fields.HasChunkFailure)
        {
            // The chunk of this slot could not be added (out of memory in its owner), so the slot has no storage and nothing can
            // be written. The insert that failed is already propagating its own exception; a second one would replace it.
            // IsTombstone treats an unaddressable slot as dead, so readers skip it.
        }
        finally
        {
            // Invariant: the count always moves past a reservation, also when the tombstone could not be written. After Seal,
            // later inserters and link readers wait for this publish in order (_PublishFieldCount, WaitUntilFieldPublished), so
            // a missing publish would freeze every one of them. An unwritten slot is never linked.
            _PublishFieldCount(reservedIndex + 1, postSeal);
        }
    }

    /// <summary>
    /// Whether the slot at <paramref name="index"/> is a tombstone: a reserved slot whose insert failed and that was published
    /// unlinked so in-order publication can continue (see <see cref="_PublishReservedOrTombstone"/>).
    /// </summary>
    /// <param name="index">A storage index below the published field count.</param>
    /// <returns><see langword="true"/> when the slot is dead storage and no field.</returns>
    /// <remarks>
    /// Every other non-root slot has a parent, because an insert sets the parent link before it publishes the slot. Cost: one
    /// volatile read of the slot. The root (index 0) never has a parent and is never a tombstone.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool IsTombstone(int index)
    {
        if (index == 0)
        {
            return false;
        }

        // Rare: after a chunk failure a published slot can have no storage at all (see _PublishReservedOrTombstone). One
        // volatile read keeps the common case cheap.
        if (_Fields.HasChunkFailure && !_Fields.IsAddressable(index))
        {
            return true;
        }

        return GetFieldRef(index).ParentIndex == FieldBody.NullIndex;
    }

    /// <summary>Where <see cref="_InsertField"/> links the new field relative to its anchor.</summary>
    internal enum InsertKind : byte
    {
        Append, AppendLazy,
        Prepend, PrependLazy,
        After, AfterLazy
    }

    // Lazy inserts publish their registry state before a Build observer receives the new cursor.
    // The paired enum values keep the insertion position and the notification timing in one argument.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal MutField InsertLazy(InsertKind kind, ushort anchor, FieldId id, scoped in FieldValue value, LazyString text,
        LazyPopulator callback, MutField.Ancestry parentPath)
    {
        if (kind == InsertKind.AfterLazy)
        {
            _ThrowIfInsertAfterRoot(anchor);
        }
        ushort index = _InsertField(kind, anchor, id, in value, text, _RegularFieldLimit);
        RegisterLazyPopulator(id, index, in value, text, callback, parentPath, notifyInsert: true);
        return new MutField(this, index, id, MutField.Ancestry.InsideLazy, parentPath);
    }

    /// <summary>
    /// Appends a child field to the given parent. <paramref name="limit"/> is the field limit for this append; only
    /// <see cref="RecordCaughtError"/> passes <see cref="_MaxFieldCount"/>.
    /// </summary>
    /// <param name="parentIndex">Storage index of the parent; the new field becomes its last child.</param>
    /// <param name="fieldId">The registered field to store.</param>
    /// <param name="value">The value to store; copied into the packet.</param>
    /// <param name="limit">Slot limit of this append: <c>_RegularFieldLimit</c> by default, <c>_MaxFieldCount</c> for an error record.</param>
    /// <returns>Storage index of the new field; <see cref="FieldBody.SkipStorageIndex"/> in Skip mode, where nothing is stored.</returns>
    /// <exception cref="FieldAppendException">The packet holds <paramref name="limit"/> fields.</exception>
    internal ushort AppendChild(ushort parentIndex, FieldId fieldId, in FieldValue value, int limit = _RegularFieldLimit)
        => _InsertField(InsertKind.Append, parentIndex, fieldId, in value, default, limit);

    /// <summary>Appends a child field with custom display text (attached before the field is published).</summary>
    /// <param name="parentIndex">Storage index of the parent; the new field becomes its last child.</param>
    /// <param name="fieldId">The registered field to store.</param>
    /// <param name="value">The value to store; copied into the packet.</param>
    /// <param name="customText">The display text; a default text means "no custom text".</param>
    /// <returns>Storage index of the new field; <see cref="FieldBody.SkipStorageIndex"/> in Skip mode, where nothing is stored.</returns>
    /// <exception cref="FieldAppendException">The packet holds the regular maximum of fields.</exception>
    internal ushort AppendChildWithCustomText(ushort parentIndex, FieldId fieldId, in FieldValue value, LazyString customText)
        => _InsertField(InsertKind.Append, parentIndex, fieldId, in value, customText, _RegularFieldLimit);

    /// <summary>Prepends a child field with custom display text (attached before the field is published).</summary>
    /// <param name="parentIndex">Storage index of the parent; the new field becomes its first child.</param>
    /// <param name="fieldId">The registered field to store.</param>
    /// <param name="value">The value to store; copied into the packet.</param>
    /// <param name="customText">The display text; a default text means "no custom text".</param>
    /// <returns>Storage index of the new field; <see cref="FieldBody.SkipStorageIndex"/> in Skip mode, where nothing is stored.</returns>
    /// <exception cref="FieldAppendException">The packet holds the regular maximum of fields.</exception>
    internal ushort PrependChildWithCustomText(ushort parentIndex, FieldId fieldId, in FieldValue value, LazyString customText)
        => _InsertField(InsertKind.Prepend, parentIndex, fieldId, in value, customText, _RegularFieldLimit);

    /// <summary>Prepends a child field (inserts before all existing children).</summary>
    /// <param name="parentIndex">Storage index of the parent; the new field becomes its first child.</param>
    /// <param name="fieldId">The registered field to store.</param>
    /// <param name="value">The value to store; copied into the packet.</param>
    /// <returns>Storage index of the new field; <see cref="FieldBody.SkipStorageIndex"/> in Skip mode, where nothing is stored.</returns>
    /// <exception cref="FieldAppendException">The packet holds the regular maximum of fields.</exception>
    internal ushort PrependChild(ushort parentIndex, FieldId fieldId, in FieldValue value)
        => _InsertField(InsertKind.Prepend, parentIndex, fieldId, in value, default, _RegularFieldLimit);

    /// <summary>
    /// Inserts a field after the given sibling with custom display text. The root has no siblings: inserting after
    /// it throws in Build and in Skip mode.
    /// </summary>
    /// <param name="siblingIndex">Storage index of the anchor; the new field becomes its next sibling.</param>
    /// <param name="fieldId">The registered field to store.</param>
    /// <param name="value">The value to store; copied into the packet.</param>
    /// <param name="customText">The display text; a default text means "no custom text".</param>
    /// <returns>Storage index of the new field; <see cref="FieldBody.SkipStorageIndex"/> in Skip mode, where nothing is stored.</returns>
    /// <exception cref="FieldAppendException">The anchor is the root, or the packet holds the regular maximum of fields.</exception>
    internal ushort InsertAfterWithCustomText(ushort siblingIndex, FieldId fieldId, in FieldValue value, LazyString customText)
    {
        _ThrowIfInsertAfterRoot(siblingIndex);
        return _InsertField(InsertKind.After, siblingIndex, fieldId, in value, customText, _RegularFieldLimit);
    }

    /// <summary>
    /// Inserts a field after the given sibling. The root has no siblings: inserting after it throws in Build and in
    /// Skip mode.
    /// </summary>
    /// <param name="siblingIndex">Storage index of the anchor; the new field becomes its next sibling.</param>
    /// <param name="fieldId">The registered field to store.</param>
    /// <param name="value">The value to store; copied into the packet.</param>
    /// <returns>Storage index of the new field; <see cref="FieldBody.SkipStorageIndex"/> in Skip mode, where nothing is stored.</returns>
    /// <exception cref="FieldAppendException">The anchor is the root, or the packet holds the regular maximum of fields.</exception>
    internal ushort InsertAfter(ushort siblingIndex, FieldId fieldId, in FieldValue value)
    {
        _ThrowIfInsertAfterRoot(siblingIndex);
        return _InsertField(InsertKind.After, siblingIndex, fieldId, in value, default, _RegularFieldLimit);
    }

    /// <summary>
    /// Shared insert of every append, prepend, and insert-after variant. A default <paramref name="customText"/>
    /// means "no custom text": the slot starts with default text and the value cache ignores a null text. All parent /
    /// sibling linked-list stores happen <b>before</b> the field count is published, so a concurrent reader after Seal
    /// never sees the new count with stale links. A throw between reserve and publish publishes a tombstone instead.
    /// The cache record runs before the links are written, so the tombstone is never linked.
    /// </summary>
    /// <param name="kind">Where the field is linked relative to <paramref name="anchorIndex"/>.</param>
    /// <param name="anchorIndex">The parent for append and prepend, the sibling for insert-after.</param>
    /// <param name="fieldId">The registered field to store.</param>
    /// <param name="value">The value to store; copied into the slot.</param>
    /// <param name="customText">The display text; default means none.</param>
    /// <param name="limit">Slot limit of this insert.</param>
    /// <returns>Storage index of the new field; <see cref="FieldBody.SkipStorageIndex"/> in Skip mode.</returns>
    /// <exception cref="FieldAppendException">The limit is reached, or an insert-after anchor has no parent.</exception>
    /// <remarks>
    /// Before seal the parse thread publishes nested inserts in completion order. After seal independent lazy materializers
    /// publish in reservation order. A cache failure before linking consumes a tombstone. Observers receive the linked
    /// field after publication, so an observer failure leaves that field available to readers.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ushort _InsertField(InsertKind kind, ushort anchorIndex, FieldId fieldId, in FieldValue value, LazyString customText, int limit)
    {
        if (_HasFieldTree)
        {
            if ((kind is InsertKind.Append or InsertKind.AppendLazy) && _Finalized == 0)
            {
                return _AppendParsedField(anchorIndex, fieldId, in value, customText, limit, notifyObserver: kind == InsertKind.Append);
            }
            return _InsertTreeField(kind, anchorIndex, fieldId, in value, customText, limit);
        }
        if (_HasParseHooks)
        {
            _RecordSkipField(fieldId, in value, in customText);
        }
        return FieldBody.SkipStorageIndex;
    }

    // Keep the no-consumer Skip path small enough to inline at all three insertion positions.
    private void _RecordSkipField(FieldId fieldId, in FieldValue value, in LazyString customText)
    {
        _RecordValueCache(fieldId, in value, in customText);
        _ObserveProducedField(fieldId, in value, in customText, FieldBody.SkipStorageIndex, hasField: false);
    }

    // Appending to an unsealed packet is the ordinary dissection path, including watch-driven expansion.
    // Only this thread owns the tree; reservation and publication have no CAS or dependency on another writer.
    private ushort _AppendParsedField(ushort parentIndex, FieldId fieldId, in FieldValue value, LazyString customText, int limit, bool notifyObserver)
    {
        int reserved = _ReserveFieldSlot(limit, postSeal: false);
        ushort index;
        try
        {
            ref FieldBody created = ref _PrepareFieldSlot(ref reserved, postSeal: false, fieldId, in value, in customText);
            index = (ushort)reserved;
            created.InitializeChild(fieldId, in value, customText, parentIndex);
            ref FieldBody parent = ref _Fields.Slot(parentIndex);
            _LinkLastChild(ref parent, ref created, index);
            parent.IncrementChildCount();
        }
        catch
        {
            _PublishReservedOrTombstone(_FieldCount, fieldId);
            throw;
        }

        // Cache errors above leave an unlinked slot. Observer failures happen after successful publication.
        _FieldCount = reserved + 1;
        if (notifyObserver && !_Observers.IsEmpty)
        {
            ref FieldBody observed = ref _Fields.Slot(index);
            _ObserveProducedField(fieldId, in observed.Value, in observed.CustomText, index, hasField: true);
        }
        return index;
    }

    // Reserve capacity before user code so the field limit includes all outstanding inserts. Recording packet.info
    // can invoke a parser's formatter. Its nested inserts must become visible to that formatter immediately,
    // without exposing an unfinished field or moving a reader's cookie past a hole.
    // The parse writer therefore fills the next published slot in completion order. After seal the cache is detached
    // and simultaneous writers retain their individual reservations. Observers always receive the final slab slot.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ref FieldBody _PrepareFieldSlot(scoped ref int index, bool postSeal, FieldId fieldId, scoped in FieldValue value, scoped in LazyString text)
    {
        ref FieldBody reserved = ref _Fields.EnsureSlot(index, postSeal);
        if (_HasParseHooks)
        {
            _RecordValueCache(fieldId, in value, in text);
            int next = _FieldCount;
            if (next != index)
            {
                index = next;
                return ref _Fields.EnsureSlot(next, postSeal: false);
            }
        }
        return ref reserved;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void _LinkLastChild(ref FieldBody parent, ref FieldBody created, ushort index)
    {
        ushort last = parent.LastChildIndex;
        if (last == FieldBody.NullIndex)
        {
            parent.FirstChildIndex = index;
        }
        else
        {
            _Fields.Slot(last).NextIndex = index;
            created.PrevIndex = last;
        }
        parent.LastChildIndex = index;
    }

    private ushort _InsertTreeField(InsertKind kind, ushort anchorIndex, FieldId fieldId, in FieldValue value, LazyString customText, int limit)
    {
        // Parent: the anchor itself, or the sibling's parent for insert-after (validated before any reservation).
        ushort parentIndex = kind is InsertKind.After or InsertKind.AfterLazy
            ? _ParentForInsertAfter(anchorIndex)
            : anchorIndex;

        // Seal cannot change during this call: pre-Seal only the parse thread inserts and seals afterwards;
        // post-Seal stays post-Seal until an exclusive recycle. So one read serves reserve, ensure, and publish.
        bool postSeal = _Finalized != 0;

        // The parse writer never touches thread-local ownership. After seal, read the claim once,
        // check it before reserving, and pass it into the new descendant before publishing its links.
        ushort writerContainer = 0;
        if (postSeal)
        {
            writerContainer = _WritingContainer;
            if (!_OwnsWriteParent(parentIndex, writerContainer))
            {
                ThrowHelpers.ThrowFieldAppend(ParseError.Custom("packet", "After Seal a populator appends only under its own container."));
            }
        }

        int reservedIndex = _ReserveFieldSlot(limit, postSeal);
        bool published = false;
        try
        {
            ref FieldBody created = ref _PrepareFieldSlot(ref reservedIndex, postSeal, fieldId, in value, in customText);
            ushort newIndex = (ushort)reservedIndex;
            created.InitializeChild(fieldId, in value, customText, parentIndex, writerContainer);

            // From here to the publish nothing throws: slot accesses of validated indexes, one counter, the publish itself.
            ref FieldBody parent = ref _Fields.Slot(parentIndex);
            switch (kind)
            {
                case InsertKind.Append:
                case InsertKind.AppendLazy:
                {
                    _LinkLastChild(ref parent, ref created, newIndex);
                    break;
                }
                case InsertKind.Prepend:
                case InsertKind.PrependLazy:
                {
                    // New first child: mirror image of Append. An empty parent gets both ends, so FirstChildIndex and
                    // LastChildIndex are never out of step with ChildCount.
                    ushort first = parent.FirstChildIndex;
                    if (first == FieldBody.NullIndex)
                    {
                        parent.LastChildIndex = newIndex;
                    }
                    else
                    {
                        _Fields.Slot(first).PrevIndex = newIndex;
                        created.NextIndex = first;
                    }

                    parent.FirstChildIndex = newIndex;
                    break;
                }
                default:
                {
                    // Insert after a sibling: splice between it and its old next sibling; the new field becomes the
                    // parent's last child when the sibling was the last one.
                    ref FieldBody sibling = ref _Fields.Slot(anchorIndex);
                    ushort next = sibling.NextIndex;
                    sibling.NextIndex = newIndex;
                    created.PrevIndex = anchorIndex;
                    created.NextIndex = next;
                    if (next != FieldBody.NullIndex)
                    {
                        _Fields.Slot(next).PrevIndex = newIndex;
                    }
                    else
                    {
                        parent.LastChildIndex = newIndex;
                    }

                    break;
                }
            }

            parent.IncrementChildCount();

            _PublishFieldCount(reservedIndex + 1, postSeal);
            published = true;

            // Observers run after the publish (they may read the published field). They get the slab slot of the value and the
            // text, not the argument copies: a deferred representation or text that an observer evaluates through them caches
            // its string where the tree, the exporters, and every later reader look. A text the cache keeps for the end of the
            // parse is a copy of the slot's text (see _TryKeepCacheText).
            if (!_Observers.IsEmpty && kind is InsertKind.Append or InsertKind.Prepend or InsertKind.After)
            {
                _ObserveProducedField(fieldId, in created.Value, in created.CustomText, newIndex, hasField: true);
            }

            return newIndex;
        }
        finally
        {
            if (!published)
            {
                int tombstone = postSeal
                    ? reservedIndex
                    : _FieldCount;
                _PublishReservedOrTombstone(tombstone, fieldId);
            }
        }
    }

    // Every new post-seal node records its writer's outer container before publication. This keeps the
    // ownership check constant-time even when a callback appends an entire deep subtree.
    private bool _OwnsWriteParent(ushort parentIndex, ushort owner) => ReferenceEquals(_WritingPacket, this) &&
        (parentIndex == owner || (parentIndex >= _SealedFieldCount && _Fields.Slot(parentIndex).WriterContainer == owner));

    /// <summary>The root has no siblings; checked before the skip-mode branch, so Build and Skip mode fail alike.</summary>
    /// <param name="siblingIndex">The anchor of an insert-after.</param>
    /// <exception cref="FieldAppendException"><paramref name="siblingIndex"/> is the root (index 0).</exception>
    private static void _ThrowIfInsertAfterRoot(ushort siblingIndex)
    {
        if (siblingIndex == 0)
        {
            ThrowHelpers.ThrowFieldAppend(ParseError.Custom("packet", "Cannot insert after root"));
        }
    }

    /// <summary>Parent of <paramref name="siblingIndex"/>; a field without a parent cannot get a sibling.</summary>
    /// <param name="siblingIndex">The anchor of an insert-after.</param>
    /// <returns>Storage index of the parent of the anchor.</returns>
    /// <exception cref="FieldAppendException">The anchor has no parent.</exception>
    private ushort _ParentForInsertAfter(ushort siblingIndex)
    {
        ushort parentIndex = _Fields.Slot(siblingIndex).ParentIndex;
        if (parentIndex == FieldBody.NullIndex)
        {
            ThrowHelpers.ThrowFieldAppend(ParseError.Custom("packet", "Cannot insert after root"));
        }

        return parentIndex;
    }

    #endregion

    #region Field changes before Seal

    /// <summary>Replaces the stored value of a field. Refused after seal (see the comment of this region).</summary>
    /// <param name="index">Storage index of the field.</param>
    /// <param name="fieldId">The id of the field at <paramref name="index"/>; names the field in the error.</param>
    /// <param name="value">The new value; replaces the current one, the custom text stays.</param>
    /// <exception cref="InvalidOperationException">The packet is sealed.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SetFieldValue(ushort index, FieldId fieldId, FieldValue value)
    {
        // A FieldValue is several words; after seal other threads read the slot, and a plain store would let them combine words
        // of the old and the new value (for a Bytes value the offset word and the array reference could mismatch, and a plain
        // value read would then throw). Same rule and same rejected alternative as the custom text below.
        if (_Finalized != 0)
        {
            ThrowHelpers.ThrowValueAfterSeal(fieldId);
        }

        GetFieldRef(index).SetValue(value);
    }

    // Custom text is final at append (rule for the three text methods below). Field observers and value caches receive a field when
    // it is appended and are not told about a later text change, so a tree-free export would show the text of the append while the
    // field tree shows the changed one. After seal the rule is enforced: a sealed packet is read by other threads, and the text
    // store is a plain, unsynchronized write into the field slab, so a change would race with those readers. Rejected alternative:
    // an interlocked store, which would make every text read pay for a rare, discouraged write. A change BEFORE seal stays
    // possible (a value cache records it), because refusing it would break dissectors that set a text after the append; it
    // is only discouraged.

    /// <summary>
    /// Sets custom display text and records it when a value cache is attached. Discouraged: text should be final at append.
    /// Refused after seal.
    /// </summary>
    /// <param name="index">Storage index of the field.</param>
    /// <param name="fieldId">The id of the field at <paramref name="index"/>; names the field in the error and in the cache record.</param>
    /// <param name="text">The new display text; replaces the current one.</param>
    /// <exception cref="InvalidOperationException">The packet is sealed.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SetFieldCustomText(ushort index, FieldId fieldId, LazyString text)
    {
        // One volatile read; the throw helper keeps the cold path out of this inlined method.
        if (_Finalized != 0)
        {
            ThrowHelpers.ThrowCustomTextAfterSeal(fieldId);
        }

        GetFieldRef(index).SetCustomText(text);
        _RecordValueCacheCustomText(fieldId, in GetFieldRef(index).CustomText);
    }

    /// <summary>
    /// Clears custom display text and records the null text when a value cache is attached. Discouraged: text should be final
    /// at append. Refused after seal.
    /// </summary>
    /// <param name="index">Storage index of the field.</param>
    /// <param name="fieldId">The id of the field at <paramref name="index"/>; names the field in the error and in the cache record.</param>
    /// <exception cref="InvalidOperationException">The packet is sealed.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ClearFieldCustomText(ushort index, FieldId fieldId)
    {
        if (_Finalized != 0)
        {
            ThrowHelpers.ThrowCustomTextAfterSeal(fieldId);
        }

        GetFieldRef(index).ClearCustomText();
        _RecordValueCacheCustomText(fieldId, in GetFieldRef(index).CustomText);
    }

    /// <summary>
    /// Appends to custom display text and records the combined text when a value cache is attached. Discouraged: text should be
    /// final at append. Refused after seal.
    /// </summary>
    /// <param name="index">Storage index of the field.</param>
    /// <param name="fieldId">The id of the field at <paramref name="index"/>; names the field in the error and in the cache record.</param>
    /// <param name="suffix">The deferred text appended to the current display text.</param>
    /// <exception cref="InvalidOperationException">The packet is sealed.</exception>
    internal void AppendFieldCustomText(ushort index, FieldId fieldId, LazyString suffix)
    {
        if (_Finalized != 0)
        {
            ThrowHelpers.ThrowCustomTextAfterSeal(fieldId);
        }

        ref FieldBody body = ref GetFieldRef(index);
        body.AppendCustomText(suffix);
        _RecordValueCacheCustomText(fieldId, in body.CustomText);
    }

    #endregion

    #region Error recording

    /// <summary>Counts a parser error once and records its original message under the root while a diagnostic slot is available.</summary>
    internal void SetError(string message) => RecordCaughtError(0, message);

    /// <summary>
    /// Records an exception caught at a parse, observer, dispatch, or materialization boundary as a
    /// <c>packet.error</c> child of <paramref name="parentFieldIndex"/>. The append may use
    /// the slot that <see cref="_RegularFieldLimit"/> keeps free, and when the
    /// active value cache fails again (for example because it was abandoned), the error is appended once
    /// more without the cache. A failed attempt leaves an unlinked tombstone, so the tree stays consistent.
    /// When even the reserved slot is used up, the earlier recorded error stands and this one is dropped.
    /// </summary>
    /// <param name="parentFieldIndex">Storage index of the field that receives the error as a child (0 for the root).</param>
    /// <param name="message">The error text stored in the field.</param>
    /// <remarks>Counted once in <see cref="ErrorCount"/>, whichever attempt stores it and even when nothing can be stored.</remarks>
    internal void RecordCaughtError(ushort parentFieldIndex, string message)
    {
        // Counted once at entry, not per attempt: the retry below stores the same error again, it is not a second error.
        _ = Concurrency.SaturatingInterlocked.Increment(ref _ErrorCount);
        FieldId errorFieldId = Stack.PacketErrorFieldId;
        if (!errorFieldId.IsValid)
        {
            return;
        }

        // First attempt: the normal append, including the value cache.
        try
        {
            AppendChild(parentFieldIndex, errorFieldId, FieldValue.NewString(message), _MaxFieldCount);
            return;
        }
        catch (FieldAppendException)
        {
            // The reserved slot is used up; nothing more can be stored.
            return;
        }
        catch (Exception) when (_Finalized == 0 && _ActiveValueCache is not null)
        {
            // The cache failed while recording the error; retry without it below.
        }

        // Second attempt without the cache. Before Seal the parse thread is the only writer of the
        // cache reference, so clearing it for one append is safe.
        ValueCache? cache = _ActiveValueCache;
        _ActiveValueCache = null;
        try
        {
            AppendChild(parentFieldIndex, errorFieldId, FieldValue.NewString(message), _MaxFieldCount);
        }
        catch (FieldAppendException)
        {
            // The first attempt's tombstone took the reserved slot; nothing more can be stored.
        }
        finally
        {
            _ActiveValueCache = cache;
        }
    }

    /// <summary>
    /// Records a parse error as a child field under the specified parent field.
    /// Used by lazy materialization to attach errors directly under the lazy container
    /// rather than at the root packet level.
    /// </summary>
    /// <param name="parentFieldIndex">Storage index of the container that receives the error as a child.</param>
    /// <param name="message">The error text stored in the field.</param>
    /// <remarks>Counted exactly once even when all diagnostic storage is exhausted.</remarks>
    internal void SetFieldError(ushort parentFieldIndex, string message) => RecordCaughtError(parentFieldIndex, message);

    #endregion
}
