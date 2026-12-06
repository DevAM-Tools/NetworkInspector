// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Fields;

#region Children Iteration

/// <summary>
/// Iterates direct children of a field.
/// When <c>materialize</c> is <see langword="true"/>, lazy parents are materialized before iteration.
/// <para>
/// <b>Design (applies to all enumerables in this file):</b> each enumerable is a small struct with two enumerators. The
/// public <c>GetEnumerator()</c> returns a <see langword="ref struct"/> enumerator, which <see langword="foreach"/>
/// binds
/// to, so a normal loop allocates nothing and needs no interface call. The explicit
/// <see cref="IEnumerable{T}"/> implementation returns a class-based enumerator (one allocation) so LINQ and other
/// interface consumers still work. Read-only walks follow volatile child and sibling links. The writer initializes and
/// publishes each slot before linking it, so a reader that sees the link can read the destination immediately.
/// </para>
/// <para><b>Thread-safety:</b> the enumerable is an immutable value; an enumerator belongs to one thread. Child and
/// descendant views
/// belong to the parse that created them. After exclusive recycle, their enumerators stay empty, including after
/// Reset.</para>
/// </summary>
/// <param name="packet">The packet that owns the fields.</param>
/// <param name="parentIndex">Storage index of the parent whose children are enumerated.</param>
/// <param name="materialize">Whether to populate lazy children before iterating.</param>
public readonly struct FieldChildEnumerable(Packet packet, ushort parentIndex, bool materialize)
    : IEnumerable<Field>
{
    // Capture the parse at view creation, including when the first GetEnumerator is delayed.
    private readonly ushort _Stamp = packet?.ParseStamp ?? 0;

    /// <summary>
    /// Returns the zero-alloc struct-based enumerator for <see langword="foreach"/> loops.
    /// </summary>
    /// <returns>An enumerator over the direct children, first to last; it materializes the parent's lazy children first
    /// when requested.</returns>
    public FieldChildEnumerator GetEnumerator() => new(packet, parentIndex, materialize, _Stamp);

    /// <summary>
    /// Returns an allocating class-based enumerator for LINQ and <see cref="IEnumerable{T}"/> compatibility.
    /// </summary>
    /// <returns>An enumerator over the direct children; one allocation, and it materializes lazily on the first
    /// <c>MoveNext</c>.</returns>
    IEnumerator<Field> IEnumerable<Field>.GetEnumerator() => new BoxedEnumerator(packet, parentIndex, materialize,
        _Stamp);

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<Field>)this).GetEnumerator();

    /// <summary>
    /// Allocating class-based enumerator used for <see cref="IEnumerable{T}"/> and LINQ scenarios. The zero-allocation
    /// <see langword="foreach"/> path uses <see cref="FieldChildEnumerable.GetEnumerator()"/> (a
    /// <see langword="ref struct"/>).
    /// </summary>
    /// <param name="p">The packet that owns the fields.</param>
    /// <param name="parentIdx">Storage index of the parent whose children are enumerated.</param>
    /// <param name="stamp">The packet generation that owns the view.</param>
    /// <param name="mat">Whether to populate the parent's lazy children on the first <c>MoveNext</c>.</param>
    private sealed class BoxedEnumerator(Packet p, ushort parentIdx, bool mat, ushort stamp) : IEnumerator<Field>
    {
        /// <summary>Shared sibling cursor initialized on first <see cref="MoveNext"/>.</summary>
        private FieldChildCursor _State;

        /// <summary>Whether <see cref="_State"/> has been constructed (defers materialization until first
        /// step).</summary>
        private bool _Initialized;

        /// <inheritdoc/>
        public Field Current => _State.Current;

        /// <inheritdoc/>
        object IEnumerator.Current => Current;

        /// <inheritdoc/>
        public bool MoveNext()
        {
            if (!_Initialized)
            {
                _State = new FieldChildCursor(p, parentIdx, mat, stamp);
                _Initialized = true;
            }
            return _State.MoveNext();
        }

        /// <inheritdoc/>
        public void Reset()
        {
            _State = default;
            _Initialized = false;
        }

        /// <inheritdoc/>
        public void Dispose() { }
    }
}

/// <summary>
/// Struct-based enumerator for direct children of a field.
/// Walks the sibling linked list — zero allocation, O(1) per step.
/// A <see langword="ref struct"/>, so it cannot be stored on the heap or used across <c>await</c>; it is meant for a
/// <see langword="foreach"/> loop. Not thread-safe (one enumerator per thread).
/// </summary>
public ref struct FieldChildEnumerator
{
    /// <summary>Shared sibling cursor state.</summary>
    private FieldChildCursor _State;

    /// <summary>Creates a direct-child enumerator positioned before the first child.</summary>
    /// <param name="packet">The owning packet.</param>
    /// <param name="parentIndex">Storage index of the parent field.</param>
    /// <param name="materialize">Whether to materialize the parent before reading children.</param>
    /// <param name="stamp">The parse generation captured by the view.</param>
    internal FieldChildEnumerator(Packet packet, ushort parentIndex, bool materialize, ushort stamp) =>
        _State = new FieldChildCursor(packet, parentIndex, materialize, stamp);

    /// <summary>The current direct child.</summary>
    public readonly Field Current => _State.Current;

    /// <summary>Advances to the next direct child.</summary>
    /// <returns><see langword="true"/> when positioned on a child; <see langword="false"/> when exhausted.</returns>
    public bool MoveNext() => _State.MoveNext();
}

/// <summary>Shared state for walks over immediate siblings.</summary>
internal struct FieldChildCursor
{
    /// <summary>The packet that owns the fields.</summary>
    private readonly Packet _Packet;

    /// <summary>Parse generation captured when the view was created.</summary>
    private readonly ushort _Stamp;

    /// <summary>Storage index of the current child; before the first <c>MoveNext</c> it holds the first child (or the
    /// null index).</summary>
    private ushort _CurrentIndex;

    /// <summary>False until the first <c>MoveNext</c>, which returns the pre-loaded first child instead of
    /// advancing.</summary>
    private bool _Started;

    /// <summary>Creates a child enumerator.</summary>
    /// <param name="packet">The owning packet.</param>
    /// <param name="parentIndex">Storage index of the parent field.</param>
    /// <param name="materialize">Whether to materialize the parent's lazy children before iterating.</param>
    /// <param name="stamp">The generation captured by the view.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal FieldChildCursor(Packet packet, ushort parentIndex, bool materialize, ushort stamp)
    {
        _Packet = packet;
        _Stamp = stamp;

        // The null index is the parent of a stale handle (see Field.Children): no children, like a packet without a
        // tree.
        if (packet is null || packet.ParseStamp != stamp || !packet.IsPublishedTreeSlot(parentIndex))
        {
            _CurrentIndex = FieldBody.NullIndex;
            _Started = false;
            return;
        }

        // Optionally materialize lazy parent before reading its child list.
        // Fast outer guard: if no lazy fields are pending at all, skip the per-field check.
        if (materialize)
        {
            packet.PrepareChildRead(parentIndex);
        }

        _CurrentIndex = packet.GetFieldRef(parentIndex).FirstChildIndex;
        _Started = false;
    }

    /// <summary>The current child field. Valid only after <see cref="MoveNext"/> returned
    /// <see langword="true"/>.</summary>
    public readonly Field Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _Packet is not null && _Packet.ParseStamp == _Stamp && _CurrentIndex != FieldBody.NullIndex
            ? new(_Packet, _CurrentIndex)
            : default;
    }

    /// <summary>Advances to the next child.</summary>
    /// <returns><see langword="false"/> when there is no further child.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool MoveNext()
    {
        if (_Packet is null || _Packet.ParseStamp != _Stamp)
        {
            return false;
        }

        // First call: the constructor already resolved the first child, so return it without advancing.
        if (!_Started)
        {
            _Started = true;
            return _CurrentIndex != FieldBody.NullIndex;
        }
        // Exhausted already (or empty): stay exhausted.
        if (_CurrentIndex == FieldBody.NullIndex)
        {
            return false;
        }

        _CurrentIndex = _Packet.GetFieldRef(_CurrentIndex).NextIndex;
        return _CurrentIndex != FieldBody.NullIndex;
    }
}

#endregion

#region Descendant Iteration

/// <summary>
/// Iterates all descendants of a field in depth-first pre-order (excludes the root itself).
/// When <c>materialize</c> is <see langword="true"/>, lazy fields are materialized during traversal.
/// See <see cref="FieldChildEnumerable"/> for the shared enumerator design.
/// </summary>
/// <param name="packet">The packet that owns the fields.</param>
/// <param name="rootIndex">Storage index of the field whose descendants are enumerated.</param>
/// <param name="materialize">Whether to populate lazy fields while traversing.</param>
public readonly struct FieldDescendantEnumerable(Packet packet, ushort rootIndex, bool materialize)
    : IEnumerable<Field>
{
    // Capture the parse at view creation, including when the first GetEnumerator is delayed.
    private readonly ushort _Stamp = packet?.ParseStamp ?? 0;

    /// <summary>
    /// Returns the zero-alloc struct-based enumerator for <see langword="foreach"/> loops.
    /// </summary>
    /// <returns>An enumerator over every descendant in depth-first pre-order, the root excluded.</returns>
    public FieldDescendantEnumerator GetEnumerator() => new(packet, rootIndex, materialize, _Stamp);

    /// <summary>
    /// Returns an allocating class-based enumerator for LINQ and <see cref="IEnumerable{T}"/> compatibility.
    /// </summary>
    /// <returns>An enumerator over every descendant in depth-first pre-order, the root excluded; one
    /// allocation.</returns>
    IEnumerator<Field> IEnumerable<Field>.GetEnumerator() => new BoxedEnumerator(packet, rootIndex, materialize,
        _Stamp);

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<Field>)this).GetEnumerator();

    /// <summary>Allocating class-based enumerator used for <see cref="IEnumerable{T}"/> and LINQ scenarios.</summary>
    /// <param name="packet">The packet that owns the fields.</param>
    /// <param name="rootIndex">Storage index of the subtree root.</param>
    /// <param name="materialize">Whether to populate lazy containers while traversing.</param>
    /// <param name="stamp">Parse generation captured by the view.</param>
    private sealed class BoxedEnumerator(Packet packet, ushort rootIndex, bool materialize, ushort stamp)
        : IEnumerator<Field>
    {
        /// <summary>Shared stackless pre-order traversal cursor.</summary>
        private FieldTreeCursor _State = FieldTreeCursor.Descendants(packet, rootIndex, materialize, stamp);

        /// <inheritdoc/>
        public Field Current => _State.Current;

        /// <inheritdoc/>
        object IEnumerator.Current => Current;

        /// <inheritdoc/>
        public bool MoveNext() => _State.MoveNext();

        /// <inheritdoc/>
        public void Reset() => _State = FieldTreeCursor.Descendants(packet, rootIndex, materialize, stamp);

        /// <inheritdoc/>
        public void Dispose() { }
    }
}

/// <summary>
/// Stackless DFS pre-order enumerator over descendants of a field. Climbs parent and next-sibling links via
/// <see cref="FieldTreeCursor"/> with zero heap allocation at any tree depth. Not thread-safe (one enumerator per
/// thread).
/// </summary>
public ref struct FieldDescendantEnumerator
{
    /// <summary>Shared stackless pre-order traversal cursor.</summary>
    private FieldTreeCursor _State;

    /// <summary>Creates a descendant enumerator rooted at <paramref name="rootIndex"/>.</summary>
    /// <param name="packet">The packet that owns the fields.</param>
    /// <param name="rootIndex">Storage index of the root field (excluded from output).</param>
    /// <param name="materialize">Whether to populate lazy containers while traversing.</param>
    /// <param name="stamp">Parse generation captured by the view.</param>
    internal FieldDescendantEnumerator(Packet packet, ushort rootIndex, bool materialize, ushort stamp) =>
        _State = FieldTreeCursor.Descendants(packet, rootIndex, materialize, stamp);

    /// <summary>The current descendant.</summary>
    public readonly Field Current => _State.Current;

    /// <summary>Advances within the subtree rooted at the original field.</summary>
    /// <returns><see langword="true"/> when positioned on a descendant; <see langword="false"/> when
    /// exhausted.</returns>
    public bool MoveNext() => _State.MoveNext();
}

#endregion

#region DFS Iteration

/// <summary>
/// Depth-first pre-order enumerable over all fields in a packet (including root).
/// When <c>materialize</c> is <see langword="true"/>, lazy fields are materialized during traversal.
/// See <see cref="FieldChildEnumerable"/> for the shared enumerator design.
/// </summary>
/// <param name="packet">The packet to traverse.</param>
/// <param name="materialize">Whether to populate lazy fields while traversing.</param>
public readonly struct FieldDfsEnumerable(Packet packet, bool materialize)
    : IEnumerable<Field>
{
    /// <summary>
    /// Returns the zero-alloc struct-based enumerator for <see langword="foreach"/> loops.
    /// </summary>
    /// <returns>An enumerator over every field in depth-first pre-order, the root included.</returns>
    public FieldDfsEnumerator GetEnumerator() => new(packet, materialize);

    /// <summary>
    /// Returns an allocating class-based enumerator for LINQ and <see cref="IEnumerable{T}"/> compatibility.
    /// </summary>
    /// <returns>An enumerator over every field in depth-first pre-order, the root included; one allocation.</returns>
    IEnumerator<Field> IEnumerable<Field>.GetEnumerator() => new BoxedEnumerator(packet, materialize);

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<Field>)this).GetEnumerator();

    /// <summary>Allocating class-based enumerator used for <see cref="IEnumerable{T}"/> and LINQ scenarios.</summary>
    /// <param name="packet">The packet to traverse.</param>
    /// <param name="materialize">Whether to populate lazy containers while traversing.</param>
    private sealed class BoxedEnumerator(Packet packet, bool materialize) : IEnumerator<Field>
    {
        /// <summary>Shared stackless pre-order traversal cursor.</summary>
        private FieldTreeCursor _State = FieldTreeCursor.Whole(packet, materialize);

        /// <inheritdoc/>
        public Field Current => _State.Current;

        /// <inheritdoc/>
        object IEnumerator.Current => Current;

        /// <inheritdoc/>
        public bool MoveNext() => _State.MoveNext();

        /// <inheritdoc/>
        public void Reset() => _State = FieldTreeCursor.Whole(packet, materialize);

        /// <inheritdoc/>
        public void Dispose() { }
    }
}

/// <summary>
/// Stackless DFS pre-order enumerator over all fields in a packet. Climbs parent and next-sibling links via
/// <see cref="FieldTreeCursor"/> with zero heap allocation at any tree depth. Not thread-safe (one enumerator per
/// thread).
/// </summary>
public ref struct FieldDfsEnumerator
{
    /// <summary>Shared stackless pre-order traversal cursor.</summary>
    private FieldTreeCursor _State;

    /// <summary>Creates a whole-packet DFS enumerator starting at the root.</summary>
    /// <param name="packet">The packet to traverse.</param>
    /// <param name="materialize">Whether to populate lazy containers while traversing.</param>
    internal FieldDfsEnumerator(Packet packet, bool materialize) => _State = FieldTreeCursor.Whole(packet, materialize);

    /// <summary>The current field in pre-order.</summary>
    public readonly Field Current => _State.Current;

    /// <summary>Advances to the next field.</summary>
    /// <returns><see langword="true"/> when positioned on a field; <see langword="false"/> when exhausted.</returns>
    public bool MoveNext() => _State.MoveNext();
}

/// <summary>
/// Stackless pre-order traversal cursor over a whole packet or a rooted subtree. Shared by both struct and boxed
/// depth-first enumerators. Not thread-safe (one cursor per thread).
/// </summary>
internal struct FieldTreeCursor
{
    /// <summary>The owning packet, or <see langword="null"/> for an empty or default cursor.</summary>
    private readonly Packet? _Packet;

    /// <summary>Subtree root index at which parent climbing stops.</summary>
    private readonly ushort _Root;

    /// <summary>Parse generation captured for scoped descendant views.</summary>
    private readonly ushort _Stamp;

    /// <summary>Whether <see cref="_Stamp"/> guards against packet recycling.</summary>
    private readonly bool _Scoped;

    /// <summary>Whether pending lazy containers are materialized when reached.</summary>
    private readonly bool _Materialize;

    /// <summary>Next storage index to yield, or <see cref="FieldBody.NullIndex"/> when exhausted.</summary>
    private ushort _Next;

    /// <summary>Most recently yielded storage index, or <see cref="FieldBody.NullIndex"/> before the first
    /// step.</summary>
    private ushort _Current;

    /// <summary>Initializes the traversal cursor with its first target slot.</summary>
    /// <param name="packet">The owning packet.</param>
    /// <param name="root">Subtree root index where parent climbing terminates.</param>
    /// <param name="first">First storage index to yield, or <see cref="FieldBody.NullIndex"/> when empty.</param>
    /// <param name="materialize">Whether to populate pending lazy containers.</param>
    /// <param name="stamp">Parse generation for scoped views.</param>
    /// <param name="scopedView"><see langword="true"/> to enforce <paramref name="stamp"/> checks.</param>
    private FieldTreeCursor(Packet packet, ushort root, ushort first, bool materialize, ushort stamp, bool scopedView)
    {
        _Packet = packet;
        _Root = root;
        _Stamp = stamp;
        _Scoped = scopedView;
        _Materialize = materialize;
        _Current = FieldBody.NullIndex;
        _Next = first;
    }

    /// <summary>Creates a cursor over the whole packet starting at root slot 0, or an empty cursor for null/Skip
    /// packets.</summary>
    /// <param name="packet">The packet to traverse, or <see langword="null"/> for a default enumerable.</param>
    /// <param name="materialize">Whether to populate lazy containers while traversing.</param>
    /// <returns>A cursor positioned before the root, or <see langword="default"/> when the packet has no
    /// tree.</returns>
    internal static FieldTreeCursor Whole(Packet? packet, bool materialize) =>
        packet is not null && packet.HasFieldTree
            ? new(packet, 0, 0, materialize, 0, false)
            : default;

    /// <summary>Creates a generation-scoped cursor over descendants below <paramref name="root"/>.</summary>
    /// <param name="packet">The owning packet.</param>
    /// <param name="root">Storage index of the subtree root (not yielded).</param>
    /// <param name="materialize">Whether to populate lazy containers while traversing.</param>
    /// <param name="stamp">Parse generation captured when the view was created.</param>
    /// <returns>A cursor positioned before the first child, or <see langword="default"/> when stale or empty.</returns>
    internal static FieldTreeCursor Descendants(Packet packet, ushort root, bool materialize, ushort stamp)
    {
        if (packet is null || packet.ParseStamp != stamp || !packet.IsPublishedTreeSlot(root))
        {
            return default;
        }
        if (materialize)
        {
            packet.PrepareChildRead(root);
        }
        return new(packet, root, packet.GetFieldRef(root).FirstChildIndex, materialize, stamp, true);
    }

    /// <summary>The current field, or <see langword="default"/> before the first step, after exhaustion, or after
    /// recycle.</summary>
    internal readonly Field Current =>
        _Packet is not null && (!_Scoped || _Packet.ParseStamp == _Stamp) && _Current != FieldBody.NullIndex
            ? new Field(_Packet, _Current)
            : default;

    /// <summary>Advances to the next pre-order slot.</summary>
    /// <returns><see langword="true"/> when positioned on a field; <see langword="false"/> when exhausted or
    /// stale.</returns>
    internal bool MoveNext()
    {
        if (_Packet is null || _Next == FieldBody.NullIndex || (_Scoped && _Packet.ParseStamp != _Stamp))
        {
            _Current = FieldBody.NullIndex;
            return false;
        }
        _Current = _Next;
        _Next = NextPreOrder(_Packet, _Current, _Root, _Materialize);
        return true;
    }

    /// <summary>
    /// Computes the next storage index in depth-first pre-order after <paramref name="current"/> without a stack:
    /// descends into the first child (materializing when requested), else climbs ancestors up to
    /// <paramref name="root"/>
    /// until a next sibling is found.
    /// </summary>
    /// <param name="packet">The owning packet.</param>
    /// <param name="current">Storage index of the current node.</param>
    /// <param name="root">Subtree root index that bounds upward parent climbing.</param>
    /// <param name="materialize">Whether to materialize <paramref name="current"/> before reading its first
    /// child.</param>
    /// <returns>The next storage index in pre-order, or <see cref="FieldBody.NullIndex"/> at the end of the
    /// subtree.</returns>
    internal static ushort NextPreOrder(Packet packet, ushort current, ushort root, bool materialize)
    {
        if (materialize && packet.HasUnpopulatedLazyFields && packet.GetFieldRef(current).IsLazyPending)
        {
            packet.MaterializeLazyField(current);
        }
        ushort child = packet.GetFieldRef(current).FirstChildIndex;
        if (child != FieldBody.NullIndex)
        {
            return child;
        }
        for (ushort node = current; node != root; node = packet.GetFieldRef(node).ParentIndex)
        {
            ushort sibling = packet.GetFieldRef(node).NextIndex;
            if (sibling != FieldBody.NullIndex)
            {
                return sibling;
            }
        }
        return FieldBody.NullIndex;
    }
}

#endregion

#region Flat Iteration

/// <summary>
/// Iterates all fields in the packet's internal array linearly (storage order, not tree order).
/// When <c>materialize</c> is <see langword="true"/>, lazy fields are materialized as encountered
/// and their newly added children are visited when the index reaches them.
/// See <see cref="FieldChildEnumerable"/> for the shared enumerator design.
/// </summary>
/// <param name="packet">The packet to iterate.</param>
/// <param name="materialize">Whether to populate lazy fields while iterating.</param>
public readonly struct FieldFlatEnumerable(Packet packet, bool materialize)
    : IEnumerable<Field>
{
    /// <summary>
    /// Returns the zero-alloc struct-based enumerator for <see langword="foreach"/> loops.
    /// </summary>
    /// <returns>An enumerator over every field in storage order, the root included.</returns>
    public FieldFlatEnumerator GetEnumerator() => new(packet, materialize);

    /// <summary>
    /// Returns an allocating class-based enumerator for LINQ and <see cref="IEnumerable{T}"/> compatibility.
    /// </summary>
    /// <returns>An enumerator over every field in storage order, the root included; one allocation.</returns>
    IEnumerator<Field> IEnumerable<Field>.GetEnumerator() => new BoxedEnumerator(packet, materialize);

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<Field>)this).GetEnumerator();

    /// <summary>Allocating class-based enumerator used for <see cref="IEnumerable{T}"/> and LINQ scenarios.</summary>
    /// <param name="packet">The packet to iterate.</param>
    /// <param name="materialize">Whether to populate lazy fields while iterating.</param>
    private sealed class BoxedEnumerator(Packet packet, bool materialize) : IEnumerator<Field>
    {
        /// <summary>Shared linear storage-order cursor.</summary>
        private FieldFlatCursor _State = new(packet, materialize);

        /// <inheritdoc/>
        public Field Current => _State.Current;

        /// <inheritdoc/>
        object IEnumerator.Current => Current;

        /// <inheritdoc/>
        public bool MoveNext() => _State.MoveNext();

        /// <inheritdoc/>
        public void Reset() => _State = new(packet, materialize);

        /// <inheritdoc/>
        public void Dispose() { }
    }
}

/// <summary>
/// Struct-based linear enumerator over the packet's internal field array.
/// Zero allocation. Iterates fields regardless of tree structure.
/// When <c>materialize</c> is true, materialized children appear at the end of the array
/// and are visited when the index reaches them (dynamic <see cref="Packet.FieldCount"/> check).
/// Not thread-safe (one enumerator per thread).
/// </summary>
public ref struct FieldFlatEnumerator
{
    /// <summary>Shared linear storage-order cursor.</summary>
    private FieldFlatCursor _State;

    /// <summary>Creates a flat enumerator over all fields in the packet.</summary>
    /// <param name="packet">The packet to iterate.</param>
    /// <param name="materialize">Whether to materialize lazy fields during iteration.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal FieldFlatEnumerator(Packet packet, bool materialize) => _State = new(packet, materialize);

    /// <summary>The current field, or <see langword="default"/> before the first step or after exhaustion.</summary>
    public readonly Field Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _State.Current;
    }

    /// <summary>Advances to the next field in storage order.</summary>
    /// <returns><see langword="false"/> when there is no further field.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool MoveNext() => _State.MoveNext();
}

/// <summary>
/// Shared linear storage-order cursor used by both <see cref="FieldFlatEnumerator"/> and boxed
/// <see cref="FieldFlatEnumerable"/>. Guards against default instances and unpositioned <see cref="Current"/> reads.
/// Not thread-safe (one cursor per thread).
/// </summary>
internal struct FieldFlatCursor
{
    /// <summary>The owning packet, or <see langword="null"/> for a default cursor.</summary>
    private readonly Packet? _Packet;

    /// <summary>Whether lazy containers are populated when reached.</summary>
    private readonly bool _Materialize;

    /// <summary>Current storage index; -1 before the first step.</summary>
    private int _CurrentIndex;

    /// <summary>Creates a linear cursor positioned before slot 0.</summary>
    /// <param name="packet">The packet to iterate, or <see langword="null"/> for an empty cursor.</param>
    /// <param name="materialize">Whether to materialize lazy fields during iteration.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal FieldFlatCursor(Packet? packet, bool materialize)
    {
        _Packet = packet;
        _Materialize = materialize;
        _CurrentIndex = -1;
    }

    /// <summary>The current field, or <see langword="default"/> when unpositioned, exhausted, or null.</summary>
    internal readonly Field Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _Packet is not null && _Packet.HasFieldTree && (uint)_CurrentIndex < (uint)_Packet.FieldCount(
            materialize: false)
            ? new(_Packet, (ushort)_CurrentIndex)
            : default;
    }

    /// <summary>Advances to the next published slot in storage order.</summary>
    /// <returns><see langword="true"/> when positioned on a slot; <see langword="false"/> when exhausted or
    /// empty.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool MoveNext()
    {
        if (_Packet is null || !_Packet.HasFieldTree)
        {
            return false;
        }

        // Dynamic check: FieldCount may grow during materialization.
        // materialize: false — this cursor owns materialization via _Materialize.
        int count = _Packet.FieldCount(materialize: false);
        if (_CurrentIndex >= count)
        {
            return false;
        }

        _CurrentIndex++;
        if (_CurrentIndex >= count)
        {
            return false;
        }

        // Optionally materialize — newly added children will be appended
        // to the array and visited when _CurrentIndex reaches them.
        if (_Materialize && _Packet.HasUnpopulatedLazyFields && _Packet.GetFieldRef(_CurrentIndex).IsLazyPending)
        {
            _Packet.MaterializeLazyField((ushort)_CurrentIndex);
        }

        return true;
    }
}

#endregion
