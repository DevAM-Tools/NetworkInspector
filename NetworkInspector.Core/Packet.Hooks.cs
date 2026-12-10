// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core;

public sealed partial class Packet
{
    #region Observers and value cache hooks

    /// <summary>
    /// The value cache that records the fields of the running parse; <see langword="null"/> when the parse records
    /// nothing.
    /// Attached for the parse and detached when it ends or the cache fails, so it is
    /// <see langword="null"/> after the seal. Cold parse-only state. Parse-thread only.
    /// </summary>
    private ValueCache? _ActiveValueCache;

    /// <summary>
    /// The packet index recording presence for the running first parse; <see langword="null"/> on replays, unindexed
    /// parses, and after the parse ends. Cold parse-only state. Parse-thread only.
    /// </summary>
    private PacketIndex? _ActiveIndex;

    /// <summary>
    /// The observers of the running parse; the memory is the caller's array, the stack's snapshot, or
    /// <see cref="_CombinedObservers"/>. Cleared before <c>TryParse</c> returns, including on failure, and before the
    /// first end call of <see cref="_EndObservers"/>.
    /// </summary>
    private ReadOnlyMemory<ParseObserver> _Observers;

    /// <summary>
    /// Reusable scratch buffer merging per-parse and stack-level observers only when both are non-empty on the same
    /// parse. Elements are cleared on parse exit so recycled packets never pin observer instances. Parse-thread only.
    /// </summary>
    private ParseObserver[]? _CombinedObservers;

    /// <summary>Number of populated slots in <see cref="_CombinedObservers"/> for the active parse.</summary>
    private int _CombinedObserverCount;

    /// <summary>
    /// Set when an observer threw: all further observer calls for this packet are skipped and the packet ends
    /// incomplete.
    /// Parse-thread only; reset per parse.
    /// </summary>
    private bool _ObserverFailed;

    /// <summary>
    /// Number of leading entries of <see cref="_Observers"/> whose <c>BeginPacket</c> was attempted (ran or threw).
    /// <c>EndPacket</c> goes to exactly these (minus the None watches, which never get <c>BeginPacket</c>), so every
    /// begin has
    /// one end. An <see cref="int"/> instead of a per-observer flag array: <c>BeginPacket</c> runs in order and stops
    /// at the
    /// first throw, so a prefix length describes the set without allocating. Parse-thread only, reset per parse.
    /// </summary>
    private int _ObserversBegun;

    /// <summary>
    /// <see langword="true"/> when any observer of this parse has a DisplayText watch. Computed once per parse so
    /// <see cref="WantsCustomText"/> pays one bool test when no observer wants texts (the common case). Parse-thread
    /// only.
    /// </summary>
    private bool _ObserversWantDisplayText;

    /// <summary>
    /// Display texts and representations kept until the parse completes their formatter state. After the first deferred
    /// entry, later selected texts are queued in occurrence order so a first-occurrence column keeps its first value.
    /// The parse thread drains the queue in <see cref="_RecordDeferredCacheTexts"/>.
    /// </summary>
    private List<(FieldId FieldId, LazyString Text, CacheTextKind Kind)>? _DeferredCacheTexts;

    /// <summary>Which cache series a kept deferred text belongs to.</summary>
    private enum CacheTextKind : byte
    {
        /// <summary>The custom display text of the field (<c>ValueCache.RecordCustomText</c>).</summary>
        CustomText,

        /// <summary>The custom representation of the field's value
        /// (<c>ValueCache.RecordCustomRepresentation</c>).</summary>
        CustomRepresentation,
    }

    /// <summary>
    /// <see langword="true"/> while a value cache or an observer may be active for this parse (set and cleared only by
    /// <c>_ParseAndSeal</c>). When false, a committed field needs no consumer notification.
    /// Parse-thread only, like the hooks themselves.
    /// </summary>
    private bool _HasParseHooks;

    /// <summary>Whether an emitted field can have a consumer during this parse. Index and protocol effects are
    /// independent.</summary>
    internal bool HasFieldConsumers => _HasFieldTree || _HasParseHooks;

    /// <summary>Checks exact demand before boxing the deferred packet summary. InfoLazy remains readable
    /// independently.</summary>
    internal bool WantsProducedField(FieldId id)
    {
        if (_HasFieldTree || _ActiveValueCache?.RecordsField(id) == true)
        {
            return true;
        }
        foreach (ref readonly ParseObserver observer in _Observers.Span)
        {
            if (observer.Watch.Accepts(id))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Whether custom display text should be built for <paramref name="fieldId"/>.
    /// True when a field tree will store it, when the attached value cache asks for display text of this field, or when
    /// an
    /// observer's <see cref="ParseObserver.DisplayText"/> watch accepts the field.
    /// Callers use it to skip building text nobody reads (a Skip parse without a display-text cache or observer).
    /// </summary>
    /// <param name="fieldId">The field whose custom text the caller is about to build.</param>
    /// <returns>
    /// <see langword="true"/> when the packet stores the text (a tree packet), the value cache records display text of
    /// the
    /// field, or an observer of the parse asks for display text of the field; <see langword="false"/> when nobody reads
    /// it.
    /// </returns>
    /// <remarks>
    /// The observer test is last and guarded by one bool, so a parse without display-text observers (the common case)
    /// pays
    /// one extra predictable branch. After the parse the observers and the value cache are detached, so a lazy
    /// populator that
    /// runs after the seal gets <see langword="true"/> for a tree packet and <see langword="false"/> for a Skip packet.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool WantsCustomText(FieldId fieldId)
        => _HasFieldTree
            || (_ActiveValueCache?.WantsDisplayText(fieldId) == true)
            || (_ObserversWantDisplayText && _ObserverWantsDisplayText(fieldId));

    /// <summary>Slow part of <see cref="WantsCustomText"/>: scans the observers' DisplayText watches (only when one
    /// exists).</summary>
    /// <param name="fieldId">The field whose custom text is asked for.</param>
    /// <returns><see langword="true"/> when the DisplayText watch of any observer accepts
    /// <paramref name="fieldId"/>.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool _ObserverWantsDisplayText(FieldId fieldId)
    {
        ReadOnlySpan<ParseObserver> observers = _Observers.Span;
        for (int i = 0; i < observers.Length; i++)
        {
            if (observers[i].DisplayText.Accepts(fieldId))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether any observer asks for display text; computed once per parse.</summary>
    /// <param name="observers">The observers of the parse.</param>
    /// <returns><see langword="true"/> when at least one observer has a DisplayText watch other than none.</returns>
    private static bool _AnyDisplayText(ReadOnlySpan<ParseObserver> observers)
    {
        for (int i = 0; i < observers.Length; i++)
        {
            if (!observers[i].DisplayText.IsNone)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Combines per-parse observers (first) and persistent stack-level observers (second) into a packet-owned scratch
    /// buffer reused across recycles. Called only when both sources are non-empty.
    /// </summary>
    /// <param name="perParse">Per-parse observers supplied via <see cref="ParseOptions.Observers"/>.</param>
    /// <param name="stackObservers">Immutable stack-level observers snapshot.</param>
    /// <returns>A view over the merged observers valid until parse cleanup clears the scratch slots.</returns>
    private ReadOnlyMemory<ParseObserver> _CombineObservers(
        ReadOnlySpan<ParseObserver> perParse,
        ParseObserver[] stackObservers)
    {
        int total = checked(perParse.Length + stackObservers.Length);
        ParseObserver[]? buffer = _CombinedObservers;
        if (buffer is null || buffer.Length < total)
        {
            buffer = new ParseObserver[total];
            _CombinedObservers = buffer;
        }

        perParse.CopyTo(buffer);
        stackObservers.AsSpan().CopyTo(buffer.AsSpan(perParse.Length));
        _CombinedObserverCount = total;
        return new ReadOnlyMemory<ParseObserver>(buffer, 0, total);
    }

    /// <summary>Clears merged observer references so a recycled packet never retains transient or removed
    /// observers.</summary>
    private void _ClearCombinedObservers()
    {
        if (_CombinedObserverCount > 0)
        {
            Array.Clear(_CombinedObservers!, 0, _CombinedObserverCount); // Non-null: count > 0 only after buffer write.
            _CombinedObserverCount = 0;
        }
    }

    /// <summary>
    /// A deferred container expands when a watch names it or a field in its index group.
    /// Empty observers and <see cref="FieldWatch.None"/> do not expand.
    /// </summary>
    /// <param name="fieldId">The id of the deferred container.</param>
    /// <returns><see langword="true"/> when an observer's watch needs the children of the container; always false once
    /// muted.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool _WatchExpands(FieldId fieldId)
    {
        ReadOnlySpan<ParseObserver> observers = _Observers.Span;
        int count = observers.Length;
        if (count == 0 || _ObserverFailed)
        {
            return false;
        }

        if (count == 1)
        {
            return observers[0].Watch.Expands(Stack, fieldId);
        }

        for (int i = 0; i < count; i++)
        {
            if (observers[i].Watch.Expands(Stack, fieldId))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Tells each non-none watch that a frame is starting. A throw is stored on the packet and
    /// stops later field reports. The parse itself still returns success.
    /// </summary>
    private void _BeginObservers()
    {
        ReadOnlySpan<ParseObserver> observers = _Observers.Span;
        int count = observers.Length;
        if (count == 0)
        {
            return;
        }

        if (count == 1)
        {
            _ObserversBegun = 1;
            _BeginOne(observers[0]);
            return;
        }

        for (int i = 0; i < count; i++)
        {
            // Counted before the call: an observer whose BeginPacket throws has begun and gets EndPacket(complete:
            // false).
            _ObserversBegun = i + 1;
            _BeginOne(observers[i]);
            if (_ObserverFailed)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Calls <c>EndPacket</c> on every observer whose <c>BeginPacket</c> was attempted, in order, before the packet is
    /// sealed.
    /// <c>complete</c> is false when the observers were muted or an exception escaped the dissector boundaries (it was
    /// caught by
    /// <c>_ParseAndSeal</c>); a contained dissector error leaves it true. A throwing <c>EndPacket</c> is recorded like
    /// any observer failure and does not stop the remaining end calls: every begun observer must be able to close what
    /// it
    /// staged. Observers with a None watch never got <c>BeginPacket</c> and get no end call either. Observers are
    /// detached
    /// before the first end call, so fields an end call expands reach the tree and the cache but no observer.
    /// <para>
    /// <b>Why before the seal:</b> observers may still read the packet (the cursor of a tree parse) and evaluate
    /// deferred
    /// custom texts while the packet is private to the parse thread; after the seal other threads may read it. <b>Why
    /// after
    /// the parse also on failure:</b> a consumer that staged fields needs the end call to discard them; skipping it
    /// would leave
    /// a half-staged packet that the next <c>BeginPacket</c> would have to guess about.
    /// </para>
    /// </summary>
    private void _EndObservers()
    {
        if (_ObserversBegun == 0)
        {
            return;
        }

        // Detach the observers before the first end call. An end call may expand lazy fields (a tree read with
        // materialize: true); those appends must not reach OnField of an observer whose packet ended or is ending. The
        // local span
        // keeps the end calls going; _ParseAndSeal resets the remaining observer fields when the parse is over.
        ReadOnlySpan<ParseObserver> observers = _Observers.Span;
        int begun = _ObserversBegun;
        _Observers = default;
        _ObserversWantDisplayText = false;

        // The flag is read once: a failure inside an end call must not turn the remaining observers' packets
        // "incomplete".
        bool complete = !_ObserverFailed;
        for (int i = 0; i < begun && i < observers.Length; i++)
        {
            ref readonly ParseObserver entry = ref observers[i];
            if (entry.Watch.IsNone)
            {
                continue;
            }

            try
            {
                entry.Observer!.EndPacket(Id,
                    complete); // Invariant: _ThrowIfNullObserver rejected null observers before the parse.
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) // Error policy: see MaterializeLazyField.
            {
                // Mute first: the error field recorded below is a produced field and must not be reported to observers
                // that
                // are about to end their packet.
                _ObserverFailed = true;
                RecordCaughtError(0, BuildCaughtExceptionText(ex, Stack.IncludeExceptionStackTrace));
            }
        }
    }

    /// <summary>
    /// Calls <c>BeginPacket</c> on one observer unless its watch is none. An observer is user code at a trust boundary:
    /// its exception is caught and stored on the packet (the parse must still succeed), and the failed flag mutes all
    /// further observer calls for this packet.
    /// </summary>
    /// <param name="entry">The observer and its watches.</param>
    private void _BeginOne(in ParseObserver entry)
    {
        if (entry.Watch.IsNone || _ObserverFailed)
        {
            return;
        }

        try
        {
            entry.Observer!.BeginPacket(Id,
                Timestamp); // Invariant: _ThrowIfNullObserver rejected null observers before the parse.
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) // Error policy: see MaterializeLazyField.
        {
            _ObserverFailed = true;
            RecordCaughtError(0, BuildCaughtExceptionText(ex, Stack.IncludeExceptionStackTrace));
        }
    }

    /// <summary>
    /// Reports one produced field. The synthetic root is never appended through this path.
    /// A throw is stored on the packet and later fields of this packet are not reported.
    /// </summary>
    /// <param name="fieldId">The id of the produced field.</param>
    /// <param name="value">The value as stored (the slab slot's value in a tree parse).</param>
    /// <param name="customText">The custom text as stored; default when none.</param>
    /// <param name="storageIndex">Storage index of the field; <see cref="FieldBody.SkipStorageIndex"/> when no field is
    /// stored.</param>
    /// <param name="hasField"><see langword="true"/> when a stored field exists for the cursor of the visit.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void _ObserveProducedField(
        FieldId fieldId, in FieldValue value, in LazyString customText, ushort storageIndex, bool hasField)
    {
        ReadOnlySpan<ParseObserver> observers = _Observers.Span;
        int count = observers.Length;
        if (count == 0 || _ObserverFailed)
        {
            return;
        }

        if (count == 1)
        {
            _ObserveOne(observers[0], fieldId, in value, in customText, storageIndex, hasField);
            return;
        }

        for (int i = 0; i < count; i++)
        {
            _ObserveOne(observers[i], fieldId, in value, in customText, storageIndex, hasField);
            if (_ObserverFailed)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Delivers one produced field to one observer when its watch accepts the field id. Same containment as
    /// <see cref="_BeginOne"/>: a throwing observer is recorded once and then muted for this packet. In skip mode there
    /// is
    /// no stored field, so the visit carries the value only (<paramref name="hasField"/> is false).
    /// </summary>
    /// <param name="entry">The observer and its watches.</param>
    /// <param name="fieldId">The id of the produced field.</param>
    /// <param name="value">The value as stored.</param>
    /// <param name="customText">The custom text as stored; default when none.</param>
    /// <param name="storageIndex">Storage index of the field; used for the cursor when <paramref name="hasField"/> is
    /// true.</param>
    /// <param name="hasField"><see langword="true"/> when a stored field exists.</param>
    private void _ObserveOne(
        in ParseObserver entry,
        FieldId fieldId,
        in FieldValue value,
        in LazyString customText,
        ushort storageIndex,
        bool hasField)
    {
        if (_ObserverFailed || !entry.Watch.Accepts(fieldId))
        {
            return;
        }

        Field cursor = hasField
            ? new Field(this, storageIndex, fieldId)
            : default;
        FieldVisit visit = new(Id, fieldId, in value, in customText, cursor, hasField);
        try
        {
            entry.Observer!.OnField(
                in visit); // Invariant: _ThrowIfNullObserver rejected null observers before the parse.
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) // Error policy: see MaterializeLazyField.
        {
            _ObserverFailed = true;
            RecordCaughtError(0, BuildCaughtExceptionText(ex, Stack.IncludeExceptionStackTrace));
        }
    }

    /// <summary>Rejects an ordinary insert before it can modify a slot when the attached cache was evicted.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void _ThrowIfCacheAbandoned(ValueCache? cache, int limit)
    {
        if (limit != _MaxFieldCount && cache is { IsAbandoned: true })
        {
            throw new InvalidOperationException("ValueCache was evicted");
        }
    }

    /// <summary>Keeps tree-free notification out of the common insertion dispatcher, including on Build
    /// parses.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void _EmitWithoutStorage(FieldId fieldId, in FieldValue value, in LazyString customText, int limit)
    {
        _Emit(fieldId, in value, in customText, FieldBody.SkipStorageIndex, limit);
    }

    /// <summary>Notifies the cache, then the observers, after the field and any lazy registration are
    /// visible.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void _Emit(FieldId fieldId, in FieldValue value, in LazyString customText, ushort storageIndex,
        int skipLimit = _MaxFieldCount)
    {
        if (_ActiveValueCache is { } cache)
        {
            // Tree insertions checked the cache before committing. Skip has no slot and checks its cache here.
            _ThrowIfCacheAbandoned(cache, skipLimit);
            _RecordCommittedField(cache, fieldId, in value, in customText);
        }
        _ObserveProducedField(fieldId, in value, in customText, storageIndex, hasField: storageIndex != FieldBody
            .SkipStorageIndex);
    }

    /// <summary>Contains a cache failure after commit. Only the first failure detaches the cache and emits a
    /// diagnostic.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void _RecordCommittedField(ValueCache cache, FieldId fieldId, in FieldValue value, in LazyString customText)
    {
        try
        {
            _RecordValueCache(cache, fieldId, in value, in customText);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A reentrant formatter can detach the cache and report the error before the outer call returns.
            if (_ActiveValueCache is not null)
            {
                _ActiveValueCache = null;
                RecordCaughtError(0, BuildCaughtExceptionText(ex, Stack.IncludeExceptionStackTrace));
            }
        }
    }

    /// <summary>Records the payload now and queues display text that needs the completed parse.</summary>
    private void _RecordValueCache(ValueCache cache, FieldId fieldId, in FieldValue value, in LazyString customText)
    {
        if (!cache.TryGetParseSlot(fieldId, out int slot))
        {
            return;
        }

        // A payload-only consumer never asks for display metadata. Probe once per field even for a mixed selection.
        bool keepText = false;
        bool keepRepresentation = false;
        if (cache.RecordsDisplayText)
        {
            keepText = !customText.IsNull && cache.HasTextColumn(slot, representation: false)
                && _TryKeepCacheText(fieldId, in customText, CacheTextKind.CustomText);
            keepRepresentation = !value.CustomRepresentation.IsNull && cache.HasTextColumn(slot, representation: true)
                && _TryKeepCacheText(fieldId, in value.CustomRepresentation, CacheTextKind.CustomRepresentation);
        }

        if (keepText)
        {
            LazyString absent = default;
            cache.RecordParseSlot(slot, fieldId, Id.Value, Timestamp.AsNanos, in value, in absent, !keepRepresentation);
            return;
        }

        cache.RecordParseSlot(slot, fieldId, Id.Value, Timestamp.AsNanos, in value, in customText, !keepRepresentation);
    }

    /// <summary>
    /// Keeps a copy of <paramref name="customText"/> for <see cref="_RecordDeferredCacheTexts"/> when the cache records
    /// display
    /// text of <paramref name="fieldId"/> and the text is deferred or an earlier text of this parse is kept already.
    /// Parse-thread only.
    /// </summary>
    /// <param name="fieldId">The field the text belongs to.</param>
    /// <param name="customText">The text at append; an absent text is never kept (the cache ignores it).</param>
    /// <param name="kind">Whether <paramref name="customText"/> is the custom text or the custom representation of the
    /// value.</param>
    /// <returns><see langword="true"/> when the text was kept; the caller then must not record it now.</returns>
    /// <remarks>
    /// The caller has already selected this display column. Recycled packets reuse the list.
    /// </remarks>
    private bool _TryKeepCacheText(FieldId fieldId, in LazyString customText, CacheTextKind kind)
    {
        List<(FieldId FieldId, LazyString Text, CacheTextKind Kind)>? kept = _DeferredCacheTexts;
        if (customText.IsNull
            || (customText.RawValue is string && (kept is null || kept.Count == 0)))
        {
            return false;
        }

        if (kept is null)
        {
            kept = new(4);
            _DeferredCacheTexts = kept;
        }

        kept.Add((fieldId, customText, kind));
        return true;
    }

    /// <summary>
    /// Records the texts kept by <see cref="_TryKeepCacheText"/>, in the order they were kept, now that the parse
    /// completed them.
    /// A text whose formatter throws is recorded as <c>packet.error</c> and skipped (not recorded as the marker text of
    /// <see cref="LazyString.FormatFailedText"/>); the other texts, the index entry, and the observers' <c>complete</c>
    /// flag are kept.
    /// </summary>
    /// <param name="cache">The cache of the parse.</param>
    private void _RecordDeferredCacheTexts(ValueCache cache)
    {
        List<(FieldId FieldId, LazyString Text, CacheTextKind Kind)>? kept = _DeferredCacheTexts;
        if (kept is null || kept.Count == 0)
        {
            return;
        }

        // A formatter or an error observer can expand another field and append more texts to this list.
        // Copy the current item before calling user code, and drain any appended items in emission order.
        for (int i = 0; i < kept.Count; i++)
        {
            if (cache.IsAbandoned || _ActiveValueCache is null)
            {
                break;
            }
            (FieldId FieldId, LazyString Text, CacheTextKind Kind) entry = kept[i];

            // The formatter is dissector code. Its throw is contained per text, like a throw at append is contained by
            // the
            // dispatch boundary of PacketProtocol. Rejected: letting it reach _ParseAndSeal's catch, which rolls back
            // the index
            // entry and ends every observer incomplete because of one faulty display text.
            try
            {
                // LazyString.AsString contains a formatter fault as a marker text, which the cache would record as if
                // it were the
                // text. Evaluate with TryGetString first, so a fault is reported as the packet error it is and the text
                // is
                // skipped instead of recorded as the marker. The result is cached in the entry, so the record below
                // reads it.
                if (!entry.Text.TryGetString(out _, out LazyStringError textError))
                {
                    RecordCaughtError(0, Invariant($"A deferred text formatter threw: {textError.Message}"));
                    continue;
                }

                if (_ActiveValueCache is null)
                {
                    break;
                }
                if (entry.Kind == CacheTextKind.CustomText)
                {
                    cache.RecordCustomText(Id.Value, Timestamp.AsNanos, entry.FieldId, in entry.Text);
                }
                else
                {
                    cache.RecordCustomRepresentation(Id.Value, Timestamp.AsNanos, entry.FieldId, in entry.Text);
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                RecordCaughtError(0, BuildCaughtExceptionText(ex, Stack.IncludeExceptionStackTrace));
            }
        }

        kept.Clear();
    }

    #endregion
}
