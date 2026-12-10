// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core;

public sealed partial class Packet
{
    #region Field slot access and skip storage

    /// <summary>Synthetic root slot of a Skip parse, which omits the field storage. Unused on Build.</summary>
    private FieldBody _SkipRootBody;

    /// <summary>
    /// Returns the number of fields currently materialized in the tree.
    /// When <paramref name="materialize"/> is <see langword="true"/>, all pending lazy fields
    /// are materialized first so the returned value reflects the complete field count.
    /// </summary>
    /// <param name="materialize">
    /// <see langword="true"/> to populate all pending lazy fields first (waits for populators running on other threads
    /// after
    /// the seal); <see langword="false"/> to count only the fields linked so far.
    /// </param>
    /// <returns>
    /// The number of published fields, including the root.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int FieldCount(bool materialize)
    {
        if (materialize)
        {
            MaterializeAll();
        }
        // `_FieldCount` is volatile, so every read is already a volatile read.
        return _FieldCount;
    }

    /// <summary>
    /// Returns a mutable reference to the field body at the given storage index. Build mode reads
    /// <see cref="FieldStorage.Slot"/>. Skip mode routes the synthetic root to <see cref="_GetSkipBody"/>.
    /// All stored <see cref="ushort"/> indices in <see cref="FieldBody"/>
    /// are storage indices.
    /// </summary>
    /// <param name="index">Storage index of the slot; must be below the allocated count (not checked in Build
    /// mode).</param>
    /// <returns>A reference to the slot; stays valid because pages never move.</returns>
    /// <exception cref="InvalidOperationException">Skip mode and <paramref name="index"/> is not the root.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ref FieldBody GetFieldRef(int index)
    {
        if (!_HasFieldTree)
        {
            return ref _GetSkipBody(index);
        }

        return ref _Fields.Slot(index);
    }

    /// <summary>Skip retains the synthetic root. Callback input is passed separately.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private ref FieldBody _GetSkipBody(int index)
    {
        if (index != 0)
        {
            ThrowHelpers.ThrowSkipFieldTreeValue();
        }
        return ref _SkipRootBody;
    }

    #endregion

    #region Field cursors

    /// <summary>Gets the root of the field tree. Navigate from here with Field parent/child/sibling APIs or
    /// iterators.</summary>
    /// <returns>A read cursor on the root field (storage index 0); also valid on a Skip parse, where only the root
    /// exists.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Field RootField() => new(this, 0, Stack.RootFieldId);

    /// <summary>
    /// Tries to wrap the field body at a storage index. Returns false if out of range.
    /// Storage indexes are packet-owned; this is not a public navigation API.
    /// External callers use <see cref="RootField"/>, Field tree navigation, or
    /// <see cref="IterFieldsDfs"/> / <see cref="IterFieldsFlat"/>.
    /// </summary>
    /// <param name="index">Storage index of the field.</param>
    /// <param name="field">The read cursor on success; <see langword="default"/> when the index is not
    /// published.</param>
    /// <returns><see langword="true"/> when <paramref name="index"/> is below the reader-visible field count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryGetFieldAt(ushort index, out Field field)
    {
        if (index >= _FieldCount)
        {
            field = default;
            return false;
        }
        field = new Field(this, index);
        return true;
    }

    /// <summary>
    /// Returns whether <paramref name="index"/> addresses a published slot in a <see cref="FieldTreeMode.Build"/> tree.
    /// Raw iterator constructors are public, so they validate caller-supplied indices before any slot access.
    /// </summary>
    /// <param name="index">Candidate storage index.</param>
    /// <returns><see langword="true"/> when the packet has a field tree and <paramref name="index"/> is
    /// published.</returns>
    internal bool IsPublishedTreeSlot(ushort index) => _HasFieldTree && index < _FieldCount;

    /// <summary>Gets a mutable field reference to the root field for protocol parsing.</summary>
    /// <returns>A write cursor on the root field (storage index 0).</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal MutField RootFieldMut() => new(this, 0, Stack.RootFieldId);

    /// <summary>Tries to get a mutable field reference by index. Returns false if out of range.</summary>
    /// <param name="index">Storage index of the field.</param>
    /// <param name="field">The write cursor on success; <see langword="default"/> when the index is not
    /// published.</param>
    /// <returns><see langword="true"/> when <paramref name="index"/> is below the reader-visible field count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryGetFieldMutAt(ushort index, out MutField field)
    {
        if (index >= _FieldCount)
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
    /// Searches the flat field array for the next occurrence of a field with the given ID, starting from the position
    /// encoded in
    /// <paramref name="cookie"/>, and returns it as a <see cref="Field"/>: its value (<c>field.Value</c>, a reference
    /// to the
    /// field's own storage) and its custom text are readable. Returns each occurrence on successive calls, enabling
    /// iteration over
    /// multi-occurrence fields (e.g., tunneled packets with inner and outer IP headers, repeated options).
    /// </summary>
    /// <remarks>
    /// <para><b>Cookie semantics:</b> The cookie is an opaque continuation token. Use
    /// <see cref="FieldLookupCookie.Start"/> for the
    /// first call. After each successful call it is updated so that the next call continues after the found field;
    /// after an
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
    /// <para><b>Lazy materialization (when <c>materialize</c> is true):</b> If the field is not found among
    /// eagerly-populated
    /// fields, search every pending container that can produce the requested id, including extension containers with
    /// unknown output,
    /// so the common case (found eagerly) costs nothing extra. Materialization appends new fields at the end of the
    /// flat array, so
    /// after the first scan only the newly appended fields are scanned after each step. Reading
    /// <see cref="_FieldCount"/>
    /// in the loop bound also visits nested lazy containers appended by a concurrent non-descendant expansion.</para>
    /// </remarks>
    /// <seealso cref="TryGetFieldValue"/>
    /// <seealso cref="FieldLookupCookie"/>
    /// <param name="fieldId">The field ID to search for.</param>
    /// <param name="cookie">
    /// Opaque continuation token. Use <see cref="FieldLookupCookie.Start"/> for the first call; do not modify it
    /// between calls.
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
                // Re-read _FieldCount on every iteration: another thread expanding an outer container with descendants:
                // false
                // may append a nested lazy container at index >= count and finish the outer container before we reach
                // it.
                for (int i = 0; i < _FieldCount && HasUnpopulatedLazyFields; i++)
                {
                    ref FieldBody body = ref GetFieldRef(i);
                    if (body.IsLazyPending && FieldWatch.CanLazyProduce(Stack, body.FieldId, fieldId))
                    {
                        MaterializeLazyField((ushort)i);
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

    /// <summary>
    /// Scans slots from <paramref name="cookie"/> up to <paramref name="end"/> for the next field matching
    /// <paramref name="fieldId"/>.
    /// </summary>
    /// <param name="fieldId">The field identifier to match.</param>
    /// <param name="cookie">Continuation position, advanced past the match or parked at <paramref name="end"/> on
    /// miss.</param>
    /// <param name="end">Exclusive upper storage index bound for this scan.</param>
    /// <param name="field">Receives the matching field cursor on success; <see langword="default"/> on miss.</param>
    /// <returns><see langword="true"/> when a matching field was found before <paramref name="end"/>.</returns>
    private bool _TryFindField(FieldId fieldId, ref FieldLookupCookie cookie, int end, out Field field)
    {
        for (int i = cookie.Position; i < end; i++)
        {
            if (GetFieldRef(i).FieldId == fieldId)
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
    /// <see langword="true"/> to populate pending lazy fields as the walk reaches them; <see langword="false"/> to walk
    /// only
    /// the fields linked so far.
    /// </param>
    /// <returns>An enumerable over the packet's fields as read cursors; allocation-free.</returns>
    public FieldDfsEnumerable IterFieldsDfs(bool materialize) => new(this, materialize);

    /// <summary>
    /// Iterates all fields in storage order (linear walk over the internal array).
    /// When <paramref name="materialize"/> is true, lazy fields are materialized as encountered.
    /// </summary>
    /// <param name="materialize">
    /// <see langword="true"/> to populate pending lazy fields as the walk reaches them; <see langword="false"/> to walk
    /// only
    /// the fields linked so far.
    /// </param>
    /// <returns>An enumerable over the packet's fields as read cursors; allocation-free.</returns>
    public FieldFlatEnumerable IterFieldsFlat(bool materialize) => new(this, materialize);

    #endregion

    #region Field insert and publish

    /// <summary>Where <see cref="_InsertField"/> links the new field relative to its anchor.</summary>
    internal enum InsertKind : byte
    {
        /// <summary>Appends an eager field as the last child of the anchor parent.</summary>
        Append,

        /// <summary>Appends a lazy container as the last child of the anchor parent.</summary>
        AppendLazy,

        /// <summary>Prepends an eager field as the first child of the anchor parent.</summary>
        Prepend,

        /// <summary>Prepends a lazy container as the first child of the anchor parent.</summary>
        PrependLazy,

        /// <summary>Inserts an eager field immediately after the anchor sibling.</summary>
        After,

        /// <summary>Inserts a lazy container immediately after the anchor sibling.</summary>
        AfterLazy,
    }

    /// <summary>
    /// Inserts a lazy container relative to <paramref name="anchor"/>, registering its callback and pending count
    /// before
    /// publishing the slot or tree links so concurrent readers never observe a linked lazy container with a zero lazy
    /// index.
    /// In <see cref="FieldTreeMode.Skip"/>, invokes <paramref name="callback"/> inline only when an observer, cache, or
    /// enclosing
    /// expansion requests this container's contents.
    /// </summary>
    /// <param name="kind">Lazy insertion placement relative to <paramref name="anchor"/>.</param>
    /// <param name="anchor">Parent index for append/prepend or sibling index for insert-after.</param>
    /// <param name="id">Field identifier of the container.</param>
    /// <param name="value">Published value of the container.</param>
    /// <param name="text">Optional custom display text.</param>
    /// <param name="callback">Populator delegate invoked when the container is materialized.</param>
    /// <param name="input">Input value supplied via <see cref="LazyContext.Input"/>.</param>
    /// <param name="shared">Optional shared state supplied via <see cref="LazyContext.Shared"/>.</param>
    /// <param name="useContainerValue"><see langword="true"/> to reuse the published container value as callback
    /// input.</param>
    /// <returns>Mutable cursor on the newly inserted lazy container.</returns>
    /// <exception cref="FieldAppendException">
    /// <paramref name="callback"/> is null, the anchor is invalid for insert-after, field or lazy capacity is
    /// exhausted,
    /// the active cache is abandoned, or a post-seal insert falls outside the writer's claim.
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal MutField InsertLazy(
        InsertKind kind,
        ushort anchor,
        FieldId id,
        scoped in FieldValue value,
        LazyString text,
        LazyPopulator callback,
        scoped in FieldValue input,
        object? shared,
        bool useContainerValue = false)
    {
        if (callback is null)
        {
            ThrowHelpers.ThrowFieldAppend(ParseError.Custom("packet", "Lazy populator must not be null."));
        }
        if (_PopulatorDepth > 0)
        {
            ThrowHelpers.ThrowFieldAppend(
                ParseError.Custom("packet", "Nested lazy containers are not allowed inside a lazy populator."));
        }
        if (kind == InsertKind.AfterLazy)
        {
            _ThrowIfInsertAfterRoot(anchor);
        }

        if (!_HasFieldTree)
        {
            if (_ActiveIndex is not null && _PopulatorDepth == 0)
            {
                _RecordActiveIndexGroup(id);
            }
            if (_HasParseHooks)
            {
                _EmitWithoutStorage(id, in value, in text, _RegularFieldLimit);
            }
            MutField skipContainer = new(this, FieldBody.SkipStorageIndex, id);
            if (WantsSkipContents(id))
            {
                _RunPopulator(in skipContainer, in input, shared, callback);
            }
            return skipContainer;
        }

        if (_Finalized != 0)
        {
            _CheckClaimedAppend(kind, anchor);
        }

        ushort parentForAfter = kind == InsertKind.AfterLazy
            ? _ParentForInsertAfter(anchor)
            : anchor;
        int slotIndex = _CheckSlot(_RegularFieldLimit);
        _Lazy.EnsureCapacityForOne(useContainerValue);
        ushort lazySlot = _Lazy.Add(callback, in input, shared, useContainerValue);
        // Publish pending count and slot LazyIndex before _FieldCount or tree links expose the container to concurrent
        // readers.
        Volatile.Write(ref _PendingLazyCount, _PendingLazyCount + 1);
        ushort index = kind == InsertKind.AppendLazy
            ? _PublishAppendedSlot(slotIndex, anchor, id, in value, text, lazySlot)
            : _PublishInsertedTreeSlot(kind, slotIndex, anchor, parentForAfter, id, in value, text, lazySlot,
                notify: false);
        MutField container = new(this, index, id);
        if (_HasParseHooks)
        {
            ref FieldBody body = ref _Fields.Slot(index);
            _Emit(id, in body.Value, in body.CustomText, index);
        }
        if (_HasParseHooks && _WatchExpands(id))
        {
            MaterializeLazyField(index);
        }
        return container;
    }

    /// <summary>
    /// Appends a child field to the given parent. <paramref name="limit"/> is the field limit for this append; only
    /// <see cref="RecordCaughtError"/> passes <see cref="_MaxFieldCount"/>.
    /// </summary>
    /// <param name="parentIndex">Storage index of the parent; the new field becomes its last child.</param>
    /// <param name="fieldId">The registered field to store.</param>
    /// <param name="value">The value to store; copied into the packet.</param>
    /// <param name="limit">Slot limit of this append: <c>_RegularFieldLimit</c> by default, <c>_MaxFieldCount</c> for
    /// an error record.</param>
    /// <returns>Storage index of the new field; <see cref="FieldBody.SkipStorageIndex"/> in Skip mode, where nothing is
    /// stored.</returns>
    /// <exception cref="FieldAppendException">The packet holds <paramref name="limit"/> fields.</exception>
    internal ushort AppendChild(ushort parentIndex, FieldId fieldId, in FieldValue value, int limit =
        _RegularFieldLimit)
        => _InsertField(InsertKind.Append, parentIndex, fieldId, in value, default, limit);

    /// <summary>Appends a child field with custom display text (attached before the field is published).</summary>
    /// <param name="parentIndex">Storage index of the parent; the new field becomes its last child.</param>
    /// <param name="fieldId">The registered field to store.</param>
    /// <param name="value">The value to store; copied into the packet.</param>
    /// <param name="customText">The display text; a default text means "no custom text".</param>
    /// <returns>Storage index of the new field; <see cref="FieldBody.SkipStorageIndex"/> in Skip mode, where nothing is
    /// stored.</returns>
    /// <exception cref="FieldAppendException">The packet holds the regular maximum of fields.</exception>
    internal ushort AppendChildWithCustomText(ushort parentIndex, FieldId fieldId, in FieldValue value,
        LazyString customText)
        => _InsertField(InsertKind.Append, parentIndex, fieldId, in value, customText, _RegularFieldLimit);

    /// <summary>Prepends a child field with custom display text (attached before the field is published).</summary>
    /// <param name="parentIndex">Storage index of the parent; the new field becomes its first child.</param>
    /// <param name="fieldId">The registered field to store.</param>
    /// <param name="value">The value to store; copied into the packet.</param>
    /// <param name="customText">The display text; a default text means "no custom text".</param>
    /// <returns>Storage index of the new field; <see cref="FieldBody.SkipStorageIndex"/> in Skip mode, where nothing is
    /// stored.</returns>
    /// <exception cref="FieldAppendException">The packet holds the regular maximum of fields.</exception>
    internal ushort PrependChildWithCustomText(ushort parentIndex, FieldId fieldId, in FieldValue value,
        LazyString customText)
        => _InsertField(InsertKind.Prepend, parentIndex, fieldId, in value, customText, _RegularFieldLimit);

    /// <summary>Prepends a child field (inserts before all existing children).</summary>
    /// <param name="parentIndex">Storage index of the parent; the new field becomes its first child.</param>
    /// <param name="fieldId">The registered field to store.</param>
    /// <param name="value">The value to store; copied into the packet.</param>
    /// <returns>Storage index of the new field; <see cref="FieldBody.SkipStorageIndex"/> in Skip mode, where nothing is
    /// stored.</returns>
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
    /// <returns>Storage index of the new field; <see cref="FieldBody.SkipStorageIndex"/> in Skip mode, where nothing is
    /// stored.</returns>
    /// <exception cref="FieldAppendException">The anchor is the root, or the packet holds the regular maximum of
    /// fields.</exception>
    internal ushort InsertAfterWithCustomText(ushort siblingIndex, FieldId fieldId, in FieldValue value,
        LazyString customText)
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
    /// <returns>Storage index of the new field; <see cref="FieldBody.SkipStorageIndex"/> in Skip mode, where nothing is
    /// stored.</returns>
    /// <exception cref="FieldAppendException">The anchor is the root, or the packet holds the regular maximum of
    /// fields.</exception>
    internal ushort InsertAfter(ushort siblingIndex, FieldId fieldId, in FieldValue value)
    {
        _ThrowIfInsertAfterRoot(siblingIndex);
        return _InsertField(InsertKind.After, siblingIndex, fieldId, in value, default, _RegularFieldLimit);
    }

    /// <summary>
    /// Shared insert of every append, prepend, and insert-after variant. A default <paramref name="customText"/>
    /// means the field has no custom display text. Before seal, a field is linked before either consumer is notified.
    /// </summary>
    /// <param name="kind">Where the field is linked relative to <paramref name="anchorIndex"/>.</param>
    /// <param name="anchorIndex">The parent for append and prepend, the sibling for insert-after.</param>
    /// <param name="fieldId">The registered field to store.</param>
    /// <param name="value">The value to store; copied into the slot.</param>
    /// <param name="customText">The display text; default means none.</param>
    /// <param name="limit">Slot limit of this insert.</param>
    /// <returns>Storage index of the new field; <see cref="FieldBody.SkipStorageIndex"/> in Skip mode.</returns>
    /// <exception cref="FieldAppendException">The limit is reached, or an insert-after anchor has no
    /// parent.</exception>
    /// <remarks>
    /// After seal the expanding thread appends within its claimed subtree.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ushort _InsertField(InsertKind kind, ushort anchorIndex, FieldId fieldId, in FieldValue value,
        LazyString customText, int limit)
    {
        if (_HasFieldTree)
        {
            if (_Finalized != 0)
            {
                _CheckClaimedAppend(kind, anchorIndex);
            }
            if (kind is InsertKind.Append or InsertKind.AppendLazy)
            {
                return _AppendField(anchorIndex, fieldId, in value, customText, limit, notify: kind == InsertKind
                    .Append);
            }
            return _InsertTreeField(kind, anchorIndex, fieldId, in value, customText, limit);
        }
        if (_ActiveIndex is not null && _PopulatorDepth == 0)
        {
            _RecordActiveIndexGroup(fieldId);
        }
        if (_HasParseHooks)
        {
            _EmitWithoutStorage(fieldId, in value, in customText, limit);
        }
        return FieldBody.SkipStorageIndex;
    }

    /// <summary>Checks the parse thread's field limit and attached cache before touching a slot or link.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int _CheckSlot(int limit)
    {
        int index = _FieldCount;
        if (index >= limit)
        {
            ThrowHelpers.ThrowFieldAppend(ParseError.Custom("packet", "Maximum field count exceeded"));
        }
        _ThrowIfCacheAbandoned(_ActiveValueCache, limit);

        return index;
    }

    /// <summary>Appends a child on the active writer. Consumers can reenter only after the child is complete and
    /// linked.</summary>
    /// <param name="parentIndex">Storage index of the parent.</param>
    /// <param name="fieldId">Field identifier to store.</param>
    /// <param name="value">Field value to store.</param>
    /// <param name="customText">Optional custom display text.</param>
    /// <param name="limit">Slot limit enforced before mutation.</param>
    /// <param name="notify"><see langword="true"/> to emit parse hooks after publishing the slot.</param>
    /// <returns>Storage index of the newly published child.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private ushort _AppendField(
        ushort parentIndex,
        FieldId fieldId,
        in FieldValue value,
        LazyString customText,
        int limit,
        bool notify)
    {
        int index = _CheckSlot(limit);
        return _PublishAppendedSlotCore(index, parentIndex, fieldId, in value, customText, lazyIndex: 0, notify);
    }

    /// <summary>
    /// Publishes an already-validated lazy container append at <paramref name="index"/> with
    /// <paramref name="lazyIndex"/>
    /// already written before <see cref="_FieldCount"/> or tree links expose the slot.
    /// </summary>
    /// <param name="index">Validated target slot index.</param>
    /// <param name="parentIndex">Storage index of the parent.</param>
    /// <param name="fieldId">Field identifier to store.</param>
    /// <param name="value">Field value to store.</param>
    /// <param name="customText">Optional custom display text.</param>
    /// <param name="lazyIndex">Encoded non-zero lazy registry handle.</param>
    /// <returns>Storage index of the published lazy container.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private ushort _PublishAppendedSlot(
        int index,
        ushort parentIndex,
        FieldId fieldId,
        in FieldValue value,
        LazyString customText,
        ushort lazyIndex)
        => _PublishAppendedSlotCore(index, parentIndex, fieldId, in value, customText, lazyIndex, notify: false);

    /// <summary>
    /// Initializes and links an appended slot. Uses plain link writes before <see cref="Seal"/> (where
    /// <see cref="Seal"/>
    /// supplies the release barrier) and <see cref="Volatile"/> link writes after <see cref="Seal"/> for concurrent
    /// readers.
    /// </summary>
    /// <param name="index">Validated target slot index.</param>
    /// <param name="parentIndex">Storage index of the parent.</param>
    /// <param name="fieldId">Field identifier to store.</param>
    /// <param name="value">Field value to store.</param>
    /// <param name="customText">Optional custom display text.</param>
    /// <param name="lazyIndex">Encoded lazy registry handle, or <c>0</c> for eager fields.</param>
    /// <param name="notify"><see langword="true"/> to emit parse hooks after publishing the slot.</param>
    /// <returns>Storage index of the published slot.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ushort _PublishAppendedSlotCore(
        int index,
        ushort parentIndex,
        FieldId fieldId,
        in FieldValue value,
        LazyString customText,
        ushort lazyIndex,
        bool notify)
    {
        ref FieldBody created = ref _Fields.EnsureSlot(index);
        created.InitializeChild(fieldId, in value, customText, parentIndex, lazyIndex);
        ref FieldBody parent = ref _Fields.Slot(parentIndex);
        if (_Finalized == 0)
        {
            // Perf: before Seal, only the parse thread accesses this Packet; Seal's release fence publishes all slots
            // at once.
            ushort last = parent.LastChildUnordered();
            created.SetPrevUnordered(last);
            _FieldCount = index + 1;
            if (last != FieldBody.NullIndex)
            {
                _Fields.Slot(last).SetNextUnordered((ushort)index);
            }

            parent.LinkAppendedChildUnordered((ushort)index, isFirst: last == FieldBody.NullIndex);
        }
        else
        {
            ushort last = parent.LastChildIndex;
            created.PrevIndex = last;
            _FieldCount = index + 1;
            if (last == FieldBody.NullIndex)
            {
                parent.FirstChildIndex = (ushort)index;
            }
            else
            {
                _Fields.Slot(last).NextIndex = (ushort)index;
            }

            parent.LastChildIndex = (ushort)index;
            parent.IncrementChildCount();
        }

        if (_ActiveIndex is not null && _PopulatorDepth == 0)
        {
            _RecordActiveIndexGroup(fieldId);
        }

        if (notify && _HasParseHooks)
        {
            _Emit(fieldId, in created.Value, in created.CustomText, (ushort)index);
        }

        return (ushort)index;
    }

    /// <summary>Records <paramref name="fieldId"/>'s index group on the active first-parse index.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void _RecordActiveIndexGroup(FieldId fieldId)
    {
        IndexGroupId groupId = Stack.GetFieldIndexGroup(fieldId);
        if (groupId.IsValid)
        {
            _ActiveIndex!.RecordGroupPresence(groupId);
        }
    }

    /// <summary>After sealing only the claim holder may append to its container or the descendants it just
    /// created.</summary>
    private void _CheckClaimedAppend(InsertKind kind, ushort parent)
    {
        if (kind != InsertKind.Append)
        {
            ThrowHelpers.ThrowFieldAppend(ParseError.Custom("packet", "After Seal only Append is allowed, inside a populator."));
        }
        if (Volatile.Read(ref _Writer) != Environment.CurrentManagedThreadId || _ClaimContainer == FieldBody.NullIndex
            || (parent != _ClaimContainer && !_IsClaimedDescendant(parent)))
        {
            ThrowHelpers.ThrowFieldAppend(ParseError.Custom("packet", "After Seal a populator appends only under its own container."));
        }
    }

    /// <summary>
    /// Returns whether <paramref name="parent"/> was created during the active post-seal writer claim.
    /// Uses an O(1) index comparison when no nested expansion interleaved slots, falling back to a parent walk
    /// otherwise.
    /// </summary>
    /// <param name="parent">Candidate parent storage index.</param>
    /// <returns><see langword="true"/> when <paramref name="parent"/> belongs to the active claimed subtree.</returns>
    private bool _IsClaimedDescendant(ushort parent)
    {
        int start = _ClaimStart;
        if (start >= 0)
        {
            return parent >= start;
        }

        // A reentrant expansion can publish children on another branch. Its indices share the outer claim's range.
        while (parent >= ~start && parent != FieldBody.NullIndex)
        {
            parent = _Fields.Slot(parent).ParentIndex;
        }
        return parent == _ClaimContainer;
    }

    /// <summary>Validates and inserts an eager pre-seal prepend or insert-after field.</summary>
    /// <param name="kind">Prepend or insert-after placement.</param>
    /// <param name="anchorIndex">Parent for prepend or sibling for insert-after.</param>
    /// <param name="fieldId">Field identifier to store.</param>
    /// <param name="value">Field value to store.</param>
    /// <param name="customText">Optional custom display text.</param>
    /// <param name="limit">Slot limit enforced before mutation.</param>
    /// <returns>Storage index of the inserted field.</returns>
    private ushort _InsertTreeField(
        InsertKind kind,
        ushort anchorIndex,
        FieldId fieldId,
        in FieldValue value,
        LazyString customText,
        int limit)
    {
        ushort parentIndex = kind is InsertKind.After or InsertKind.AfterLazy
            ? _ParentForInsertAfter(anchorIndex)
            : anchorIndex;
        int index = _CheckSlot(limit);
        return _PublishInsertedTreeSlot(
            kind,
            index,
            anchorIndex,
            parentIndex,
            fieldId,
            in value,
            customText,
            lazyIndex: 0,
            notify: kind is InsertKind.Prepend or InsertKind.After);
    }

    /// <summary>
    /// Publishes an already-validated prepend or insert-after field at <paramref name="index"/> with optional
    /// <paramref name="lazyIndex"/> initialized before <see cref="_FieldCount"/> or tree links expose the slot.
    /// </summary>
    /// <param name="kind">Prepend or insert-after placement.</param>
    /// <param name="index">Validated target slot index.</param>
    /// <param name="anchorIndex">Parent for prepend or sibling for insert-after.</param>
    /// <param name="parentIndex">Resolved parent storage index.</param>
    /// <param name="fieldId">Field identifier to store.</param>
    /// <param name="value">Field value to store.</param>
    /// <param name="customText">Optional custom display text.</param>
    /// <param name="lazyIndex">Encoded lazy registry handle, or <c>0</c> for eager fields.</param>
    /// <param name="notify"><see langword="true"/> to emit parse hooks after publishing the slot.</param>
    /// <returns>Storage index of the inserted field.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private ushort _PublishInsertedTreeSlot(
        InsertKind kind,
        int index,
        ushort anchorIndex,
        ushort parentIndex,
        FieldId fieldId,
        in FieldValue value,
        LazyString customText,
        ushort lazyIndex,
        bool notify)
    {
        bool after = kind is InsertKind.After or InsertKind.AfterLazy;
        ref FieldBody created = ref _Fields.EnsureSlot(index);
        ref FieldBody parent = ref _Fields.Slot(parentIndex);
        ushort next = after
            ? _Fields.Slot(anchorIndex).NextIndex
            : parent.FirstChildIndex;

        created.InitializeChild(fieldId, in value, customText, parentIndex, lazyIndex);
        created.NextIndex = next;
        created.PrevIndex = after
            ? anchorIndex
            : FieldBody.NullIndex;
        _FieldCount = index + 1;
        if (after)
        {
            _Fields.Slot(anchorIndex).NextIndex = (ushort)index;
        }
        else
        {
            parent.FirstChildIndex = (ushort)index;
        }
        if (next == FieldBody.NullIndex)
        {
            parent.LastChildIndex = (ushort)index;
        }
        else
        {
            _Fields.Slot(next).PrevIndex = (ushort)index;
        }
        parent.IncrementChildCount();
        if (_ActiveIndex is not null && _PopulatorDepth == 0)
        {
            _RecordActiveIndexGroup(fieldId);
        }
        if (notify && _HasParseHooks)
        {
            _Emit(fieldId, in created.Value, in created.CustomText, (ushort)index);
        }
        return (ushort)index;
    }

    /// <summary>The root has no siblings; checked before the skip-mode branch, so Build and Skip mode fail
    /// alike.</summary>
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

    #region Error recording

    /// <summary>Counts a parser error once and records its original message under the root while a diagnostic slot is
    /// available.</summary>
    internal void SetError(string message) => RecordCaughtError(0, message);

    /// <summary>
    /// Records an exception caught at a parse, observer, dispatch, or materialization boundary as a
    /// <c>packet.error</c> child of <paramref name="parentFieldIndex"/>. The append may use
    /// the slot that <see cref="_RegularFieldLimit"/> keeps free. An abandoned cache is detached before recording the
    /// error.
    /// </summary>
    /// <param name="parentFieldIndex">Storage index of the field that receives the error as a child (0 for the
    /// root).</param>
    /// <param name="message">The error text stored in the field.</param>
    /// <remarks>Counted once in <see cref="ErrorCount"/>, even when no diagnostic slot remains.</remarks>
    internal void RecordCaughtError(ushort parentFieldIndex, string message)
    {
        _ = Concurrency.SaturatingInterlocked.Increment(ref _ErrorCount);
        FieldId errorFieldId = Stack.PacketErrorFieldId;
        if (!errorFieldId.IsValid)
        {
            return;
        }

        if (_ActiveIndex is { } activeIndex)
        {
            IndexGroupId errorGroup = Stack.GetFieldIndexGroup(errorFieldId);
            if (errorGroup.IsValid)
            {
                activeIndex.RecordGroupPresence(errorGroup);
            }
        }

        if (_ActiveValueCache is { IsAbandoned: true })
        {
            _ActiveValueCache = null;
        }
        try
        {
            AppendChild(parentFieldIndex, errorFieldId, FieldValue.NewString(message), _MaxFieldCount);
        }
        catch (FieldAppendException)
        {
            // The diagnostic slot has already been consumed.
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
    internal void SetFieldError(ushort parentFieldIndex, string message) => RecordCaughtError(parentFieldIndex,
        message);

    #endregion
}
