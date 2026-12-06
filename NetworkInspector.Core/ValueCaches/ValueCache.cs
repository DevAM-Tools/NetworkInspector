// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.ValueCaches;

/// <summary>
/// Single-writer RAM columnar cache of selected field values.
/// Create with a <see cref="Stack"/> and field/group configs (or <see cref="ValueCacheBuildOptions.RecordAllFields"/>),
/// then fill via <see cref="RecordPacket"/> or parse-time record (<c>Packet.TryParse</c> with a cache).
/// Implements <see cref="IReadOnlyValueCache"/>. Listeners should take
/// <see cref="ReadOnly"/> / <see cref="AsReadOnlyView"/> (keep the compile-time struct)
/// so they cannot call <see cref="RecordPacket"/> or <see cref="Abandon"/>.
/// Poll <see cref="ValueCacheSeries.Count"/> for row growth; Core does not raise a growth event.
/// Under <see cref="RecordAllFields"/>, <see cref="Series"/> itself can also grow: payload columns
/// are created on the first record / <see cref="RecordPacket"/> hit for that field, not for every
/// <see cref="Stack.Fields"/> entry. Re-read <see cref="IReadOnlyCollection{ValueCacheSeries}.Count"/> on the list
/// returned by <see cref="Series"/>; a cached count is not final while the writer is still filling.
/// <para>
/// <b>Thread-safety:</b> Single-writer / multi-reader. One thread calls
/// <see cref="RecordPacket"/> and parse-time <see cref="Record"/>. Concurrent readers may load
/// <see cref="ValueCacheSeries.Count"/> and read rows/chunks for indexes strictly below that count.
/// A reader may observe a row from a packet that has not finished parsing. Readers may also observe
/// new entries appearing in <see cref="Series"/> after a later packet introduces a field id that had
/// not appeared yet. The <see cref="Series"/> list object is stable; its
/// <see cref="IReadOnlyCollection{ValueCacheSeries}.Count"/> is published with a volatile write after each append.
/// After <see cref="Abandon"/>, writes throw <see cref="InvalidOperationException"/>; published reads remain allowed.
/// Concurrent <see cref="ValueCacheSeries{T}.Record"/> on the same series waits on a CAS gate
/// (serialized, no throw) so published <see cref="ValueCacheSeries.Count"/> cannot outrun a value cell.
/// </para>
/// <para>
/// Parse-time record never uses a dictionary. With at most 16 recorded field ids the probe is a compact
/// parallel array and a linear scan. Otherwise the probe is dense in the stack field count and a
/// bitset rejects unrecorded ids before the slot is loaded. <see cref="RecordAllFields"/> always
/// uses the dense probe so a first-seen field can grow a series without a compact rebuild.
/// Explicit configs use the same single traversal of the published fields as record-all. <see cref="RecordAllFields"/>
/// pull fill
/// walks the sealed packet and grows payload series on demand. Custom text and custom
/// representation stay on separate <see cref="ValueCacheSeries{T}"/> string series because one field can record both.
/// </para>
/// </summary>
public sealed class ValueCache : IReadOnlyValueCache
{
    #region Probe slot and live series lists

    /// <summary>
    /// Compact or dense probe slot. Payload type is stored so getters and
    /// <see cref="RecordPacket"/> do not call <see cref="Stack.GetField"/> on the fill path.
    /// <para>
    /// A mutable struct in an array, always reached through <c>ref</c> so the writer updates the array element in
    /// place.
    /// <c>Payload</c> uses the common series base type because the payload series is generic over a type that depends
    /// on the
    /// stack <see cref="FieldType"/>; the slot stores that field type next to it, and the code casts with
    /// <c>Unsafe.As</c> only after the field type has fixed the generic argument (see
    /// <c>_CreatePayloadSeries</c>, <c>_RecordPayload</c>, and <c>_PayloadTypeMatches</c>, which must stay in step).
    /// </para>
    /// </summary>
    private struct ValueCacheProbeSlot
    {
        /// <summary>
        /// The payload series of the field (a <c>ValueCacheSeries&lt;T&gt;</c> whose <c>T</c> is fixed by
        /// <see cref="PayloadType"/>),
        /// or <see langword="null"/> when the field has no payload series (yet). Under <see cref="RecordAllFields"/>
        /// the writer
        /// fills it once with a release write after <see cref="PayloadType"/> is stored; readers load it with acquire
        /// semantics before they copy the slot.
        /// </summary>
        public ValueCacheSeries? Payload;

        /// <summary>
        /// The custom-text series of the field, or <see langword="null"/> when the cache records no custom text for it.
        /// Fixed at construction.
        /// </summary>
        public ValueCacheSeries<string>? CustomText;

        /// <summary>
        /// The custom-representation series of the field, or <see langword="null"/> when the cache records none for it.
        /// Fixed at construction.
        /// </summary>
        public ValueCacheSeries<string>? CustomRepresentation;

        /// <summary>
        /// The stack field type that fixed the generic argument of <see cref="Payload"/>. Meaningful only while
        /// <see cref="Payload"/> is not <see langword="null"/>; stored before the payload is published, so a reader
        /// that sees
        /// a payload also sees its type.
        /// </summary>
        public FieldType PayloadType;

        /// <summary>
        /// Writer-only: payload series was created or declined for this slot.
        /// Stops <see cref="Stack.GetField"/> on later <see cref="RecordAllFields"/> records
        /// for <see cref="FieldType.None"/> containers when presence is not recorded.
        /// </summary>
        public bool PayloadGrowResolved;
    }

    /// <summary>
    /// Live <see cref="ValueCache.Series"/> façade. Count grows under <see cref="ValueCache.RecordAllFields"/>;
    /// the object identity stays stable so listeners can hold the list.
    /// </summary>
    private sealed class GrowingSeriesList : IReadOnlyList<ValueCacheSeries>
    {
        /// <summary>The cache whose published series array and count this list reads.</summary>
        private readonly ValueCache _Cache;

        /// <summary>Aliases the owning cache. Construction only.</summary>
        /// <param name="cache">The cache to read; not null.</param>
        internal GrowingSeriesList(ValueCache cache) => _Cache = cache;

        /// <inheritdoc />
        public int Count => _Cache._AllSeriesCount;

        /// <inheritdoc />
        public ValueCacheSeries this[int index]
        {
            get
            {
                // The index is checked against the published count, not the array length: the array may hold
                // unpublished
                // slots, and count-then-array order guarantees the array is long enough for the count just read.
                int count = _Cache._AllSeriesCount;
                if ((uint)index >= (uint)count)
                {
                    throw new ArgumentOutOfRangeException(nameof(index));
                }

                return _Cache._AllSeries[index];
            }
        }

        /// <inheritdoc />
        public IEnumerator<ValueCacheSeries> GetEnumerator()
        {
            // Count first, array second: the writer swaps in a larger array before it publishes a larger count, so the
            // array read here is at least as long as the count read before it. The clamp below is a defensive guard.
            // Entries added after this snapshot are not visited.
            int count = _Cache._AllSeriesCount;
            ValueCacheSeries[] items = _Cache._AllSeries;
            if (count > items.Length)
            {
                count = items.Length;
            }

            for (int i = 0; i < count; i++)
            {
                yield return items[i];
            }
        }

        /// <inheritdoc />
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>
    /// Live <see cref="IReadOnlyValueCache.AllSeries"/> façade. Count tracks
    /// <see cref="GrowingSeriesList"/>; indexer wraps each entry as
    /// <see cref="ReadOnlyValueCacheSeries"/> without copying column data.
    /// </summary>
    private sealed class GrowingReadOnlySeriesList : IReadOnlyList<ReadOnlyValueCacheSeries>
    {
        /// <summary>The cache whose published series array and count this list reads.</summary>
        private readonly ValueCache _Cache;

        /// <summary>Aliases the owning cache. Construction only.</summary>
        /// <param name="cache">The cache to read; not null.</param>
        internal GrowingReadOnlySeriesList(ValueCache cache) => _Cache = cache;

        /// <inheritdoc />
        public int Count => _Cache._AllSeriesCount;

        /// <inheritdoc />
        public ReadOnlyValueCacheSeries this[int index]
        {
            get
            {
                int count = _Cache._AllSeriesCount;
                if ((uint)index >= (uint)count)
                {
                    throw new ArgumentOutOfRangeException(nameof(index));
                }

                return _Cache._AllSeries[index].AsReadOnlyView();
            }
        }

        /// <inheritdoc />
        public IEnumerator<ReadOnlyValueCacheSeries> GetEnumerator()
        {
            // Same count-then-array order and clamp as GrowingSeriesList.GetEnumerator.
            int count = _Cache._AllSeriesCount;
            ValueCacheSeries[] items = _Cache._AllSeries;
            if (count > items.Length)
            {
                count = items.Length;
            }

            for (int i = 0; i < count; i++)
            {
                yield return items[i].AsReadOnlyView();
            }
        }

        /// <inheritdoc />
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    #endregion

    #region Configuration and state

    /// <summary>
    /// Linear-scan probe when the recorded field-id set is this size or smaller.
    /// Larger sets use a dense probe plus a bitset miss.
    /// Internal tuning constant, not a limit on what can be recorded: a cache with more fields simply uses the dense
    /// probe
    /// (memory proportional to the stack's field count). The compact form keeps the per-field fill path of a cache with
    /// a few
    /// fields on a small array instead of a stack-sized one, and never uses a dictionary on that path.
    /// </summary>
    private const int _CompactRecordLimit = 16;

    // The probe structures below are built once in the constructor and never reassigned (the slots inside are updated
    // in place
    // by the writer under RecordAllFields). Three shapes, chosen in the constructor:
    //  - compact: _CompactFieldIds[i] is the field id of _Probe[i]; found by linear scan. Chosen for few explicit
    //    fields.
    //  - dense + bitset: _Probe is indexed by field id; _RecordedBits has one bit per stack field and rejects fields
    //    that
    //    are not recorded before the (large) slot is touched.
    //  - dense, everything recorded (_AllSlotsRecorded, and always for RecordAllFields): no bit test; a first-seen
    //    field
    //    grows its series in place without rebuilding anything.

    /// <summary>
    /// The probe slots: indexed like <see cref="_CompactFieldIds"/> in the compact shape, by raw field id in the dense
    /// shapes.
    /// The array and its length are fixed; the slot contents change in place under <see cref="RecordAllFields"/>.
    /// </summary>
    private readonly ValueCacheProbeSlot[] _Probe;

    /// <summary>Compact shape only: raw field id of <c>_Probe[i]</c>; empty in the dense shapes.</summary>
    private readonly int[] _CompactFieldIds;

    /// <summary>
    /// Dense shape with a subset recorded: one bit per stack field id, set when the field has at least one series.
    /// Empty when
    /// no bit test is needed (compact shape, <see cref="RecordAllFields"/>, or every field recorded).
    /// </summary>
    private readonly ulong[] _RecordedBits;

    /// <summary>Whether the probe is the compact shape (linear scan over <see cref="_CompactFieldIds"/>).</summary>
    private readonly bool _UseCompactRecord;

    /// <summary>Dense shape only: whether every slot belongs to a recorded field, so the lookup needs neither a bit
    /// test nor a slot check.</summary>
    private readonly bool _AllSlotsRecorded;

    /// <summary>Capture mode for payload series created on first sight under <see cref="RecordAllFields"/>.</summary>
    private readonly ValueCaptureMode _DefaultCaptureMode;

    /// <summary>Whether <see cref="RecordAllFields"/> also creates presence series for <see cref="FieldType.None"/>
    /// containers.</summary>
    private readonly bool _RecordContainerPresence;

    /// <summary>The stable list object returned by <see cref="Series"/>.</summary>
    private readonly GrowingSeriesList _SeriesList;

    /// <summary>The stable list object returned by <see cref="AllSeries"/>.</summary>
    private readonly GrowingReadOnlySeriesList _ReadOnlySeriesList;

    /// <summary>One bit of demand per registered container, computed once from the selected fields and producer
    /// declarations.</summary>
    private readonly bool[] _LazyContainerDemand;

    /// <summary>
    /// Every series (payload, custom text, custom representation) in creation order; the first
    /// <see cref="_AllSeriesCount"/>
    /// entries are valid. Replaced by a larger copy when full, never resized in place, and published before the count
    /// that
    /// needs it.
    /// </summary>
    private volatile ValueCacheSeries[] _AllSeries;

    /// <summary>Number of series readers may see in <see cref="_AllSeries"/>; published with a volatile write after the
    /// entry is stored.</summary>
    private volatile int _AllSeriesCount;

    // Cache-level sticky flags, 1 = still true. Written only by the single writer, read by anyone, hence volatile ints
    // (plain loads and stores are enough: there is no read-modify-write). They only ever go from 1 to 0 (and _Abandoned
    // and _MaterializationIncomplete only from 0 to 1), so a reader that sees the changed value needs no further
    // ordering.

    /// <summary>1 while recorded packet ids have been strictly increasing; see
    /// <see cref="PacketIdsStrictlyIncreasing"/>.</summary>
    private volatile int _PacketIdsStrict = 1;

    /// <summary>1 while recorded timestamps have been strictly increasing; see
    /// <see cref="TimestampsStrictlyIncreasing"/>.</summary>
    private volatile int _TimestampsStrict = 1;

    /// <summary>1 after <see cref="Abandon"/>; every write path checks it.</summary>
    private volatile int _Abandoned;

    /// <summary>1 if a reentrant pull encountered an in-progress container it could not wait for; see
    /// <see cref="IsMaterializationIncomplete"/>.</summary>
    private volatile int _MaterializationIncomplete;

    /// <summary>
    /// The live limit of recorded rows (<see cref="CoreLimits.MaxValueCacheRows"/>, setting <c>valuecache.maxRows</c>)
    /// of this
    /// cache's stack. Read once per appended row (<see cref="Limit.Ceiling"/>: one volatile read).
    /// </summary>
    private readonly Limit _RowLimit;

    /// <summary>
    /// Writer-only: the series rows this cache appended so far, over all its series. The single writer of a cache is
    /// the only
    /// thread that changes it. Readers acquire the immutable first-hit diagnostic.
    /// </summary>
    private long _Rows;

    /// <summary>First row budget refusal, published once by the sole writer.</summary>
    private volatile string? _RecordingLimitMessage;

    /// <summary>Writer-only: whether a first packet was recorded, so <see cref="_LastPacketId"/> and
    /// <see cref="_LastTimestampNanos"/> are valid.</summary>
    private bool _MonotonicInitialized;

    /// <summary>Writer-only: packet id of the previous recorded packet, the reference of the strictly-increasing
    /// packet-id flag.</summary>
    private int _LastPacketId;

    /// <summary>Writer-only: timestamp (nanoseconds) of the previous recorded packet, the reference of the
    /// strictly-increasing timestamp flag.</summary>
    private long _LastTimestampNanos;

    /// <summary>
    /// Creates a RAM value cache for <paramref name="stack"/>. Throws on unknown field or group ids,
    /// empty configuration without <see cref="ValueCacheBuildOptions.RecordAllFields"/>,
    /// duplicate payload series, or a field/group config with all record flags false.
    /// </summary>
    /// <param name="stack">The stack whose fields are recorded; the cache keeps it.</param>
    /// <param name="fields">Explicit per-field configs; a duplicate series for one field is an error. May be
    /// empty.</param>
    /// <param name="groups">Group configs expanded to every member field at construction; an explicit field config
    /// wins. May be empty.</param>
    /// <param name="options">Build options, or <see langword="null"/> for the defaults (not
    /// <c>default(ValueCacheBuildOptions)</c>).</param>
    /// <exception cref="ArgumentNullException"><paramref name="stack"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Configuration is empty, contradictory, or out of range for
    /// <paramref name="stack"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="ValueCacheBuildOptions.ChunkShift"/> or capture mode is
    /// out of range.</exception>
    public ValueCache(
        Stack stack,
        ReadOnlySpan<ValueCacheFieldConfig> fields,
        ReadOnlySpan<ValueCacheGroupConfig> groups = default,
        ValueCacheBuildOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(stack);

        // Options: a null argument means the defaults. A default(ValueCacheBuildOptions) struct bypasses the
        // parameterless
        // constructor and has ChunkShift 0, which the range check below rejects instead of silently building tiny
        // chunks.
        Stack = stack;
        _RowLimit = stack.Limits.MaxValueCacheRows;
        ValueCacheBuildOptions resolved = options ?? new ValueCacheBuildOptions();
        RecordAllFields = resolved.RecordAllFields;
        _DefaultCaptureMode = resolved.DefaultCaptureMode;
        _RecordContainerPresence = resolved.RecordContainerPresence;
        _ValidateCaptureMode(_DefaultCaptureMode);
        ValueCacheBuildOptions.ThrowIfChunkShiftOutOfRange(resolved.ChunkShift, nameof(options));
        ChunkShift = resolved.ChunkShift;

        if (!RecordAllFields && fields.Length == 0 && groups.Length == 0)
        {
            throw new ArgumentException(
                "ValueCache requires at least one field or group, or RecordAllFields.",
                nameof(fields));
        }

        // The construction phases (see #region Construction phases). The series and probe fields are readonly, so each
        // phase
        // returns what it built and this constructor assigns it.
        // Phase 1: what to record, keyed by field id. Phase 2: the probe shape. Phase 3: the configured series,
        // registered in
        // their probe slots.
        SeriesPlan plan = _CollectSeriesPlan(stack, fields, groups);
        RecordsDisplayText = plan.TextCount != 0 || plan.RepresentationCount != 0;
        ProbeShape shape = _ChooseProbeShape(plan, stack);
        _AllSeries = _CreateSeries(plan, shape);
        _AllSeriesCount = _AllSeries.Length;
        _SeriesList = new GrowingSeriesList(this);
        _ReadOnlySeriesList = new GrowingReadOnlySeriesList(this);

        // Phase 5: freeze the probe.
        (_UseCompactRecord, _AllSlotsRecorded, _CompactFieldIds, _Probe, _RecordedBits) = _FreezeProbe(plan, shape);

        // Most writers select payload fields only. Avoid a probe and writer bookkeeping for the synthetic root on those
        // parses.
        RecordsRootPresence = (RecordAllFields && _RecordContainerPresence)
            || (_TryGetRecordedSlot(stack.RootFieldId.Value, out int rootSlot) && _Probe[rootSlot].Payload is not null);

        // Bind selected columns to all potential lazy producers once.
        _LazyContainerDemand = RecordAllFields ? [] : _BuildLazyContainerDemand(stack, _AllSeries);
    }

    #endregion

    #region Cache state

    /// <summary>Stack this cache was built against.</summary>
    public Stack Stack { get; }

    /// <summary>Whether any selected column records display text. Fixed at construction even for record-all
    /// caches.</summary>
    internal bool RecordsDisplayText { get; }

    /// <summary>Whether parse-time recording should emit the synthetic root's presence row.</summary>
    internal bool RecordsRootPresence { get; }

    /// <summary>Whether construction used <see cref="ValueCacheBuildOptions.RecordAllFields"/>.</summary>
    public bool RecordAllFields { get; }

    /// <summary>Log₂ of rows per inner column chunk used by every series of this cache.</summary>
    public int ChunkShift { get; }

    /// <summary>
    /// Sticky flag: recorded packet ids have been strictly increasing so far.
    /// Starts true. The first recorded packet records the baseline. A later packet id less than the
    /// previous recorded id sets this false permanently. Repeated records of the same packet id (one packet usually
    /// records several fields) are one packet and never change the flag, so "less than or equal" between distinct
    /// packets is the same as "less than".
    /// Equal timestamps do not affect this flag. This cache-level flag is stricter and covers all series; the
    /// per-series
    /// <see cref="ValueCacheSeries.PacketIdsMonotonic"/> (non-decreasing, per column) is what binary search uses.
    /// </summary>
    public bool PacketIdsStrictlyIncreasing => _PacketIdsStrict != 0;

    /// <summary>
    /// Sticky flag: recorded timestamps have been strictly increasing so far.
    /// Starts true. When the packet id changes, a timestamp less than or equal to the previous recorded timestamp
    /// (including equal timestamps) sets this false permanently. Records of the same packet id are not compared.
    /// </summary>
    public bool TimestampsStrictlyIncreasing => _TimestampsStrict != 0;

    /// <summary>
    /// Sticky: a pull from inside a populator encountered a required container still in progress. Columns may be
    /// incomplete.
    /// </summary>
    public bool IsMaterializationIncomplete => _MaterializationIncomplete != 0;

    /// <summary>
    /// Sticky: the row limit (<see cref="CoreLimits.MaxValueCacheRows"/>) stopped the recording. The rows recorded
    /// before the stop
    /// stay readable; later occurrences were not recorded, so the columns are incomplete.
    /// <see cref="RecordingLimitMessage"/>
    /// says which limit and how to change it.
    /// </summary>
    public bool IsRecordingIncomplete => _RecordingLimitMessage is not null;

    /// <summary>
    /// The sentence of the row-limit hit with the name of the limit and the way to change it, or <see langword="null"/>
    /// while the
    /// cache has not hit the limit. Thread-safe.
    /// </summary>
    public string? RecordingLimitMessage => _RecordingLimitMessage;

    /// <summary>
    /// All payload and optional custom-text / custom-representation series.
    /// Explicit field/group configs are present after construction. Under
    /// <see cref="RecordAllFields"/>, payload series are created when a field first appears
    /// (parse record or <see cref="RecordPacket"/>), so this list can grow. The list object is stable;
    /// re-read <see cref="IReadOnlyCollection{ValueCacheSeries}.Count"/>. Never-seen field ids have no column.
    /// </summary>
    public IReadOnlyList<ValueCacheSeries> Series => _SeriesList;

    /// <summary>Live read-only series list for <see cref="IReadOnlyValueCache.AllSeries"/> and
    /// <see cref="ReadOnlyValueCache"/>.</summary>
    public IReadOnlyList<ReadOnlyValueCacheSeries> AllSeries => _ReadOnlySeriesList;

    #endregion

    #region Series lookup and read-only view

    /// <summary>
    /// Gets a zero-allocation read-only view of this cache.
    /// Keep the compile-time type as <see cref="ReadOnlyValueCache"/> or pass it to a
    /// generic <c>where TCache : IReadOnlyValueCache</c> parameter. Do not assign the
    /// result to <see cref="IReadOnlyValueCache"/> — that boxes.
    /// </summary>
    public ReadOnlyValueCache ReadOnly => new(this);

    /// <summary>Alias for <see cref="ReadOnly"/>.</summary>
    /// <returns>A view over this cache.</returns>
    public ReadOnlyValueCache AsReadOnlyView() => new(this);

    /// <summary>
    /// Returns the payload series for <paramref name="fieldId"/>.
    /// Custom text and custom representation use the named getters instead of this method.
    /// </summary>
    /// <typeparam name="T">
    /// The CLR type the cache stores for the field's <see cref="FieldType"/> (for example <c>ulong</c> for U64, MAC,
    /// and EUI-64
    /// fields); a different type finds no series.
    /// </typeparam>
    /// <param name="fieldId">The recorded field.</param>
    /// <returns>The live writer series; never <see langword="null"/>.</returns>
    /// <exception cref="ArgumentException">No series, or <typeparamref name="T"/> does not match the stack
    /// <see cref="FieldType"/>.</exception>
    public ValueCacheSeries<T> GetSeries<T>(FieldId fieldId)
    {
        if (!TryGetSeries(fieldId, out ValueCacheSeries<T>? series))
        {
            throw new ArgumentException("No payload series of the requested type for this field.", nameof(fieldId));
        }

        return series;
    }

    /// <summary>Try-get counterpart of <see cref="GetSeries{T}(FieldId)"/>.</summary>
    /// <typeparam name="T">See <see cref="GetSeries{T}(FieldId)"/>.</typeparam>
    /// <param name="fieldId">The recorded field; any value is accepted (an unknown id finds nothing).</param>
    /// <param name="series">The live writer series when found; otherwise <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the payload series exists and <typeparamref name="T"/> matches its type;
    /// <paramref name="series"/> is then not null.
    /// </returns>
    public bool TryGetSeries<T>(FieldId fieldId, [NotNullWhen(true)] out ValueCacheSeries<T>? series)
    {
        series = null;
        if (!_TryGetSlot(fieldId.Value, out ValueCacheProbeSlot slot) || slot.Payload is null)
        {
            return false;
        }

        // The requested T must be exactly the CLR type that _CreatePayloadSeries chose for this field's FieldType. That
        // check
        // is what makes the Unsafe.As below sound: it skips the type check of a normal cast, which would otherwise be
        // paid on
        // every lookup, and the slot's Payload is always a ValueCacheSeries of the matching type.
        if (!_PayloadTypeMatches(slot.PayloadType, typeof(T)))
        {
            return false;
        }

        series = Unsafe.As<ValueCacheSeries<T>>(slot.Payload);
        return series is not null;
    }

    /// <summary>Looks up a field by ordinal name, then
    /// <see cref="TryGetSeries{T}(FieldId, out ValueCacheSeries{T})"/>.</summary>
    /// <typeparam name="T">See <see cref="GetSeries{T}(FieldId)"/>.</typeparam>
    /// <param name="fieldName">The ordinal (case-sensitive) field name; <see langword="null"/> or unknown finds
    /// nothing.</param>
    /// <param name="series">The live writer series when found; otherwise <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the name is known and its payload series exists with a matching
    /// <typeparamref name="T"/>;
    /// <paramref name="series"/> is then not null.
    /// </returns>
    public bool TryGetSeries<T>(string fieldName, [NotNullWhen(true)] out ValueCacheSeries<T>? series)
    {
        series = null;
        if (fieldName is null)
        {
            return false;
        }

        FieldId? id = Stack.GetFieldId(fieldName);
        if (id is null)
        {
            return false;
        }

        return TryGetSeries(id.Value, out series);
    }

    /// <summary>Custom-text series (the display text of each recorded occurrence) for
    /// <paramref name="fieldId"/>.</summary>
    /// <param name="fieldId">The recorded field.</param>
    /// <returns>The live writer series; never <see langword="null"/>.</returns>
    /// <exception cref="ArgumentException">No custom-text series for this field.</exception>
    public ValueCacheSeries<string> GetCustomTextSeries(FieldId fieldId)
    {
        if (!TryGetCustomTextSeries(fieldId, out ValueCacheSeries<string>? series))
        {
            throw new ArgumentException("No custom-text series for this field.", nameof(fieldId));
        }

        return series;
    }

    /// <summary>Try-get counterpart of <see cref="GetCustomTextSeries(FieldId)"/>.</summary>
    /// <param name="fieldId">The recorded field; any value is accepted (an unknown id finds nothing).</param>
    /// <param name="series">The live writer series when found; otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the cache records custom text for the field; <paramref name="series"/> is
    /// then not null.</returns>
    public bool TryGetCustomTextSeries(FieldId fieldId, [NotNullWhen(true)] out ValueCacheSeries<string>? series) =>
        _TryGetStringSeries(fieldId.Value, customText: true, out series);

    /// <summary>Looks up custom-text series by field name.</summary>
    /// <param name="fieldName">The ordinal (case-sensitive) field name; <see langword="null"/> or unknown finds
    /// nothing.</param>
    /// <param name="series">The live writer series when found; otherwise <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the name is known and the cache records custom text for the field;
    /// <paramref name="series"/> is then not null.
    /// </returns>
    public bool TryGetCustomTextSeries(string fieldName, [NotNullWhen(true)] out ValueCacheSeries<string>? series)
    {
        series = null;
        FieldId? id = fieldName is null
            ? null
            : Stack.GetFieldId(fieldName);
        return id is not null && TryGetCustomTextSeries(id.Value, out series);
    }

    /// <summary>Custom-representation series (the alternative text of each recorded value) for
    /// <paramref name="fieldId"/>.</summary>
    /// <param name="fieldId">The recorded field.</param>
    /// <returns>The live writer series; never <see langword="null"/>.</returns>
    /// <exception cref="ArgumentException">No custom-representation series for this field.</exception>
    public ValueCacheSeries<string> GetCustomRepresentationSeries(FieldId fieldId)
    {
        if (!TryGetCustomRepresentationSeries(fieldId, out ValueCacheSeries<string>? series))
        {
            throw new ArgumentException("No custom-representation series for this field.", nameof(fieldId));
        }

        return series;
    }

    /// <summary>Try-get counterpart of <see cref="GetCustomRepresentationSeries(FieldId)"/>.</summary>
    /// <param name="fieldId">The recorded field; any value is accepted (an unknown id finds nothing).</param>
    /// <param name="series">The live writer series when found; otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the cache records a custom representation for the field;
    /// <paramref name="series"/> is then not null.</returns>
    public bool TryGetCustomRepresentationSeries(FieldId fieldId, [NotNullWhen(
        true)] out ValueCacheSeries<string>? series) =>
        _TryGetStringSeries(fieldId.Value, customText: false, out series);

    /// <summary>Looks up custom-representation series by field name.</summary>
    /// <param name="fieldName">The ordinal (case-sensitive) field name; <see langword="null"/> or unknown finds
    /// nothing.</param>
    /// <param name="series">The live writer series when found; otherwise <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the name is known and the cache records a custom representation for the field;
    /// <paramref name="series"/> is then not null.
    /// </returns>
    public bool TryGetCustomRepresentationSeries(string fieldName, [NotNullWhen(
        true)] out ValueCacheSeries<string>? series)
    {
        series = null;
        FieldId? id = fieldName is null
            ? null
            : Stack.GetFieldId(fieldName);
        return id is not null && TryGetCustomRepresentationSeries(id.Value, out series);
    }

    #endregion

    /// <inheritdoc/>
    public bool TryGetBytes(FieldId fieldId, int row, out ReadOnlyMemory<byte> bytes)
    {
        if (TryGetSeries(fieldId, out ValueCacheSeries<byte[]>? series) && (uint)row < (uint)series.Count)
        {
            bytes = series.GetValue(row);
            return true;
        }

        bytes = default;
        return false;
    }

    #region IReadOnlyValueCache

    /// <inheritdoc/>
    ReadOnlyValueCacheSeries<T> IReadOnlyValueCache.GetSeries<T>(FieldId fieldId) =>
        GetSeries<T>(fieldId).AsReadOnlyView();

    /// <inheritdoc/>
    bool IReadOnlyValueCache.TryGetSeries<T>(FieldId fieldId, out ReadOnlyValueCacheSeries<T> series) =>
        _TryAsReadOnly(TryGetSeries(fieldId, out ValueCacheSeries<T>? live), live, out series);

    /// <inheritdoc/>
    bool IReadOnlyValueCache.TryGetSeries<T>(string fieldName, out ReadOnlyValueCacheSeries<T> series) =>
        _TryAsReadOnly(TryGetSeries(fieldName, out ValueCacheSeries<T>? live), live, out series);

    /// <inheritdoc/>
    ReadOnlyValueCacheSeries<string> IReadOnlyValueCache.GetCustomTextSeries(FieldId fieldId) =>
        GetCustomTextSeries(fieldId).AsReadOnlyView();

    /// <inheritdoc/>
    bool IReadOnlyValueCache.TryGetCustomTextSeries(FieldId fieldId, out ReadOnlyValueCacheSeries<string> series) =>
        _TryAsReadOnly(TryGetCustomTextSeries(fieldId, out ValueCacheSeries<string>? live), live, out series);

    /// <inheritdoc/>
    bool IReadOnlyValueCache.TryGetCustomTextSeries(string fieldName, out ReadOnlyValueCacheSeries<string> series) =>
        _TryAsReadOnly(TryGetCustomTextSeries(fieldName, out ValueCacheSeries<string>? live), live, out series);

    /// <inheritdoc/>
    ReadOnlyValueCacheSeries<string> IReadOnlyValueCache.GetCustomRepresentationSeries(FieldId fieldId) =>
        GetCustomRepresentationSeries(fieldId).AsReadOnlyView();

    /// <inheritdoc/>
    bool IReadOnlyValueCache.TryGetCustomRepresentationSeries(FieldId fieldId,
        out ReadOnlyValueCacheSeries<string> series) =>
        _TryAsReadOnly(TryGetCustomRepresentationSeries(fieldId, out ValueCacheSeries<string>? live), live, out series);

    /// <inheritdoc/>
    bool IReadOnlyValueCache.TryGetCustomRepresentationSeries(string fieldName,
        out ReadOnlyValueCacheSeries<string> series) =>
        _TryAsReadOnly(TryGetCustomRepresentationSeries(fieldName, out ValueCacheSeries<string>? live), live,
            out series);

    #endregion

    #region Pull record and eviction

    /// <summary>
    /// Pull ingest for a caller who owns the writer. Walks the sealed packet in storage order
    /// once, looking up each occurrence in the configured probe. RecordAllFields also creates payload series on first
    /// sight.
    /// </summary>
    /// <param name="packet">A finalized packet of this cache's stack, parsed with a field tree; potential producers of
    /// selected columns are expanded.</param>
    /// <exception cref="ArgumentNullException"><paramref name="packet"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// Stack mismatch, the packet is not finalized, or the packet was parsed with <see cref="FieldTreeMode.Skip"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">This cache was evicted.</exception>
    public void RecordPacket(Packet packet)
    {
        // Preconditions are programming errors of the caller (wrong stack, unsealed or tree-less packet), so they
        // throw.
        // A packet of another stack would index the probe with foreign field ids, and a skip packet has no tree to
        // walk.
        ArgumentNullException.ThrowIfNull(packet);
        _ThrowIfAbandoned();
        if (!ReferenceEquals(packet.Stack, Stack))
        {
            throw new ArgumentException("Packet stack does not match this ValueCache.", nameof(packet));
        }

        if (!packet.IsFinalized)
        {
            throw new ArgumentException("RecordPacket requires a finalized packet.", nameof(packet));
        }

        if (!packet.HasFieldTree)
        {
            throw new ArgumentException("RecordPacket requires a packet parsed with FieldTreeMode.Build.", nameof(packet));
        }

        // Expand lazy containers first so the configured fields exist, then update the cache-level flags once for the
        // packet.
        EnsureMaterialized(packet);
        NotePacket(packet.Id.Value, packet.Timestamp.AsNanos);

        // One traversal preserves occurrence order within each column. The probe rejects unselected ids before reading
        // their values or resolving text. The cache-wide timestamp and id were updated once for this packet above.
        foreach (Field field in packet.IterFieldsFlat(materialize: false))
        {
            FieldId id = field.FieldId;
            if (_TryGetRecordedSlot(id.Value, out int slot))
            {
                _RecordHit(id, packet.Id.Value, packet.Timestamp.AsNanos, in field.Value, in field.CustomText,
                    recordRepresentation: true, ref _Probe[slot]);
            }
        }
    }

    /// <summary>
    /// Evicts this writer. Further <see cref="Record"/>, <see cref="RecordCustomText"/>, and
    /// <see cref="RecordPacket"/> throw. Published reads remain allowed.
    /// </summary>
    /// <remarks>
    /// Session calls this on Restart. Listeners receive <see cref="ReadOnlyValueCache"/>,
    /// which cannot invoke this method.
    /// </remarks>
    public void Abandon() => _Abandoned = 1;

    /// <summary>Whether <see cref="Abandon"/> has been called (Restart eviction).</summary>
    public bool IsAbandoned => _Abandoned != 0;

    #endregion

    #region Parse-time record and materialization

    /// <summary>Resolves an emitted field once, before the parser inspects display metadata.
    /// An abandoned writer fails even when the field was not selected.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryGetParseSlot(FieldId fieldId, out int slot)
    {
        _ThrowIfAbandoned();
        return _TryGetRecordedSlot(fieldId.Value, out slot);
    }

    /// <summary>Whether the resolved slot has the specific display column requested.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool HasTextColumn(int slot, bool representation) => representation
        ? _Probe[slot].CustomRepresentation is not null
        : _Probe[slot].CustomText is not null;

    /// <summary>Parse-time writer for an already resolved slot; the packet id and timestamp were registered at parse
    /// start.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal void RecordParseSlot(int slot, FieldId id, int packetId, long timestamp, in FieldValue value,
        in LazyString text, bool representation)
    {
        // A formatter or observer may have recorded another packet reentrantly. Resume the outer packet ordering then.
        if (packetId != _LastPacketId)
        {
            NotePacket(packetId, timestamp);
        }

        _RecordHit(id, packetId, timestamp, in value, in text, representation, ref _Probe[slot]);
    }

    /// <summary>
    /// Parse-time record. Compact linear scan when few fields are recorded; otherwise a bitset miss
    /// before the dense slot is loaded. Predicted not-taken when this field has no series.
    /// Called only from <c>Packet</c>'s NoInlining stub so the probe cannot inflate <c>AppendChild</c>.
    /// </summary>
    /// <param name="packetId">Id of the packet being parsed.</param>
    /// <param name="timestampNanos">Packet timestamp in nanoseconds.</param>
    /// <param name="fieldId">The appended field.</param>
    /// <param name="value">The field value, passed by reference to avoid copying the struct per field.</param>
    /// <param name="customText">The field's custom text; a null text records no custom-text row.</param>
    /// <param name="recordRepresentation">
    /// <see langword="false"/> when the caller keeps the custom representation back and records it after the parse
    /// through
    /// <see cref="RecordCustomRepresentation"/>, because a deferred representation may still be completed.
    /// </param>
    /// <exception cref="InvalidOperationException">This cache was evicted.</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal void Record(
        int packetId,
        long timestampNanos,
        FieldId fieldId,
        in FieldValue value,
        in LazyString customText,
        bool recordRepresentation = true)
    {
        _ThrowIfAbandoned();
        NotePacket(packetId, timestampNanos);
        if (_TryGetRecordedSlot(fieldId.Value, out int slotIndex))
        {
            RecordParseSlot(slotIndex, fieldId, packetId, timestampNanos, in value, in customText,
                recordRepresentation);
        }
    }

    /// <summary>
    /// Custom-representation record of a representation that <see cref="Record"/> was told to leave out
    /// (<c>recordRepresentation: false</c>): the parse ended, so a deferred representation is complete. Null is a
    /// no-op.
    /// </summary>
    /// <param name="packetId">Id of the packet being parsed.</param>
    /// <param name="timestampNanos">Packet timestamp in nanoseconds.</param>
    /// <param name="fieldId">The field whose value carried the representation.</param>
    /// <param name="representation">The representation; a null text records nothing.</param>
    /// <exception cref="InvalidOperationException">This cache was evicted.</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal void RecordCustomRepresentation(int packetId, long timestampNanos, FieldId fieldId,
        in LazyString representation)
    {
        _ThrowIfAbandoned();
        if (representation.IsNull || !_TryGetRecordedSlot(fieldId.Value, out int slotIndex))
        {
            return;
        }

        if (_Probe[slotIndex].CustomRepresentation is { } series && series.AcceptsOccurrence(packetId)
            && _TryReserveRow())
        {
            series.Record(packetId, timestampNanos, representation.AsString);
        }
    }

    /// <summary>
    /// Records the completed text of a field whose display was deferred at append.
    /// Null text is a no-op.
    /// </summary>
    /// <param name="packetId">Id of the packet being parsed.</param>
    /// <param name="timestampNanos">Packet timestamp in nanoseconds.</param>
    /// <param name="fieldId">The field whose display text was deferred.</param>
    /// <param name="customText">The new custom text; a null text records nothing.</param>
    /// <exception cref="InvalidOperationException">This cache was evicted.</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal void RecordCustomText(int packetId, long timestampNanos, FieldId fieldId, in LazyString customText)
    {
        _ThrowIfAbandoned();
        if (customText.IsNull)
        {
            return;
        }

        NotePacket(packetId, timestampNanos);
        if (!_TryGetRecordedSlot(fieldId.Value, out int slotIndex))
        {
            return;
        }

        _RecordTextAt(slotIndex, packetId, timestampNanos, in customText);
    }

    /// <summary>Records a present custom text after selecting its series from the deferred queue.</summary>
    private void _RecordTextAt(int slotIndex, int packetId, long timestampNanos, in LazyString customText)
    {
        if (_Probe[slotIndex].CustomText is { } series && series.AcceptsOccurrence(packetId) && _TryReserveRow())
        {
            series.Record(packetId, timestampNanos, customText.AsString);
        }
    }

    /// <summary>
    /// Materializes all potential producers of the configured fields (or every lazy field when
    /// <see cref="RecordAllFields"/>). Every registered container exists before the seal.
    /// </summary>
    internal void EnsureMaterialized(Packet packet)
    {
        ArgumentNullException.ThrowIfNull(packet);
        _ThrowIfAbandoned();
        if (packet.HasFieldTree && !packet.MaterializeFor(this))
        {
            _MaterializationIncomplete = 1;
        }
    }

    /// <summary>
    /// Whether skip-tree should invoke the lazy populator for this container so configured series can record.
    /// </summary>
    /// <param name="fieldId">The lazy container field.</param>
    /// <returns><see langword="true"/> when the container must be expanded for this cache; see
    /// <c>_ShouldMaterialize</c>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool ShouldMaterialize(FieldId fieldId) => _ShouldMaterialize(fieldId);

    /// <summary>Whether producing this field can supply a retained column, including record-all and presence-only
    /// columns.</summary>
    internal bool RecordsField(FieldId fieldId) => _TryGetRecordedSlot(fieldId.Value, out _);

    /// <summary>
    /// True when this cache records custom text or custom representation for <paramref name="fieldId"/>.
    /// <see cref="RecordAllFields"/> does not force display text for every field.
    /// </summary>
    /// <param name="fieldId">The field to test.</param>
    /// <returns><see langword="true"/> when a custom-text or custom-representation series exists for the
    /// field.</returns>
    internal bool WantsDisplayText(FieldId fieldId)
    {
        if (!RecordsDisplayText || !_TryGetRecordedSlot(fieldId.Value, out int slotIndex))
        {
            return false;
        }

        ref ValueCacheProbeSlot slot = ref _Probe[slotIndex];
        return slot.CustomText is not null || slot.CustomRepresentation is not null;
    }

    #endregion

    #region Read-only wrapping

    /// <summary>Wraps a live series as <see cref="ReadOnlyValueCacheSeries{T}"/> when
    /// <paramref name="found"/>.</summary>
    /// <param name="found">Whether the writer lookup succeeded.</param>
    /// <param name="live">Writer series when <paramref name="found"/>; otherwise ignored.</param>
    /// <param name="series">Read-only view when found; otherwise <c>default</c>.</param>
    private static bool _TryAsReadOnly<T>(
        bool found,
        ValueCacheSeries<T>? live,
        out ReadOnlyValueCacheSeries<T> series)
    {
        if (!found || live is null)
        {
            series = default;
            return false;
        }

        series = live.AsReadOnlyView();
        return true;
    }

    #endregion

    #region Probe construction

    // The _Set*Slot helpers write into whichever probe form is being built: the compact dictionary (a struct value, so
    // it is
    // read, modified, and stored back) or the dense array (updated in place through a ref). A payload slot is marked
    // PayloadGrowResolved because its series exists; a text/representation slot has no growth question.

    /// <summary>Registers the payload series of one field in the probe being built.</summary>
    /// <param name="dense">The dense probe array, or an empty array when the compact shape is built.</param>
    /// <param name="compactSlots">The construction-time map of the compact shape, or <see langword="null"/> for the
    /// dense shapes.</param>
    /// <param name="fieldId">Raw field id; for the dense shape it must be below <c>dense.Length</c>.</param>
    /// <param name="series">The payload series object to store.</param>
    /// <param name="fieldType">The stack field type that fixed the series' generic argument.</param>
    private static void _SetPayloadSlot(
        ValueCacheProbeSlot[] dense,
        Dictionary<int, ValueCacheProbeSlot>? compactSlots,
        int fieldId,
        ValueCacheSeries series,
        FieldType fieldType)
    {
        if (compactSlots is not null)
        {
            _ = compactSlots.TryGetValue(fieldId, out ValueCacheProbeSlot slot);
            slot.Payload = series;
            slot.PayloadType = fieldType;
            slot.PayloadGrowResolved = true;
            compactSlots[fieldId] = slot;
            return;
        }

        ref ValueCacheProbeSlot denseSlot = ref dense[fieldId];
        denseSlot.Payload = series;
        denseSlot.PayloadType = fieldType;
        denseSlot.PayloadGrowResolved = true;
    }

    /// <summary>Registers the custom-text series of one field in the probe being built.</summary>
    /// <param name="dense">The dense probe array, or an empty array when the compact shape is built.</param>
    /// <param name="compactSlots">The construction-time map of the compact shape, or <see langword="null"/> for the
    /// dense shapes.</param>
    /// <param name="fieldId">Raw field id; for the dense shape it must be below <c>dense.Length</c>.</param>
    /// <param name="series">The custom-text series to store.</param>
    private static void _SetCustomTextSlot(
        ValueCacheProbeSlot[] dense,
        Dictionary<int, ValueCacheProbeSlot>? compactSlots,
        int fieldId,
        ValueCacheSeries<string> series)
    {
        if (compactSlots is not null)
        {
            _ = compactSlots.TryGetValue(fieldId, out ValueCacheProbeSlot slot);
            slot.CustomText = series;
            compactSlots[fieldId] = slot;
            return;
        }

        dense[fieldId].CustomText = series;
    }

    /// <summary>Registers the custom-representation series of one field in the probe being built.</summary>
    /// <param name="dense">The dense probe array, or an empty array when the compact shape is built.</param>
    /// <param name="compactSlots">The construction-time map of the compact shape, or <see langword="null"/> for the
    /// dense shapes.</param>
    /// <param name="fieldId">Raw field id; for the dense shape it must be below <c>dense.Length</c>.</param>
    /// <param name="series">The custom-representation series to store.</param>
    private static void _SetCustomRepresentationSlot(
        ValueCacheProbeSlot[] dense,
        Dictionary<int, ValueCacheProbeSlot>? compactSlots,
        int fieldId,
        ValueCacheSeries<string> series)
    {
        if (compactSlots is not null)
        {
            _ = compactSlots.TryGetValue(fieldId, out ValueCacheProbeSlot slot);
            slot.CustomRepresentation = series;
            compactSlots[fieldId] = slot;
            return;
        }

        dense[fieldId].CustomRepresentation = series;
    }

    /// <summary>
    /// Builds the one-bit-per-stack-field set of recorded fields used by the dense probe to reject unrecorded fields
    /// before
    /// the slot (several references plus flags) is loaded. Returns an empty array, and no bit test is needed, in two
    /// cases: nothing is
    /// recorded, or every field is recorded (<paramref name="allRecorded"/>), where the bit test would always pass.
    /// </summary>
    /// <param name="fieldCount">Number of stack fields (size of the dense probe).</param>
    /// <param name="payload">Fields with a payload series.</param>
    /// <param name="customText">Fields with a custom-text series.</param>
    /// <param name="customRep">Fields with a custom-representation series.</param>
    /// <param name="allRecorded">Whether every stack field has at least one series.</param>
    private static ulong[] _BuildRecordedBits(
        int fieldCount,
        Dictionary<int, (FieldInfo Info, ValueCaptureMode Mode)>? payload,
        Dictionary<int, (FieldInfo Info, ValueCaptureMode Mode)>? customText,
        Dictionary<int, (FieldInfo Info, ValueCaptureMode Mode)>? customRep,
        out bool allRecorded)
    {
        allRecorded = false;
        if (fieldCount <= 0)
        {
            return [];
        }

        // One bit per field id, 64 per word (rounded up).
        int bitWords = (fieldCount + 63) >> 6;
        ulong[] bits = new ulong[bitWords];
        int recordedCount = 0;
        if (payload is not null)
        {
            recordedCount = _OrRecordedKeys(bits, payload, recordedCount);
        }

        if (customText is not null)
        {
            recordedCount = _OrRecordedKeys(bits, customText, recordedCount);
        }

        if (customRep is not null)
        {
            recordedCount = _OrRecordedKeys(bits, customRep, recordedCount);
        }

        if (recordedCount == 0)
        {
            return [];
        }

        allRecorded = recordedCount == fieldCount;
        if (allRecorded)
        {
            return [];
        }

        return bits;
    }

    /// <summary>
    /// Sets the bit of every field id in <paramref name="map"/> and returns the running count of distinct set bits (a
    /// field
    /// that appears in several maps is counted once, which is what the all-recorded test compares with the field
    /// count).
    /// </summary>
    /// <param name="bits">The recorded-field bitset to extend; sized for the stack's field count.</param>
    /// <param name="map">The fields of one series kind; every key is a valid field id.</param>
    /// <param name="recordedCount">Number of distinct bits set before this call.</param>
    /// <returns>The number of distinct bits set after this call.</returns>
    private static int _OrRecordedKeys(
        ulong[] bits,
        Dictionary<int, (FieldInfo Info, ValueCaptureMode Mode)> map,
        int recordedCount)
    {
        foreach (int id in map.Keys)
        {
            int word = id >> 6;
            ulong mask = 1UL << (id & 63);
            if ((bits[word] & mask) != 0)
            {
                continue;
            }

            bits[word] |= mask;
            recordedCount++;
        }

        return recordedCount;
    }

    /// <summary>
    /// Creates the payload series for a field. The mapping from <see cref="FieldType"/> to the stored CLR type is part
    /// of the
    /// storage format of the cache and has to agree with <c>_RecordPayload</c> (what is written) and
    /// <c>_PayloadTypeMatches</c> (what a reader may ask for): <c>None</c> and <c>Bool</c> are one byte (0 for
    /// presence,
    /// 0 or 1 for a flag); I64 and Timestamp are <c>long</c> (a timestamp as nanoseconds); U64, MacAddress, and Eui64
    /// are
    /// <c>ulong</c> (addresses as their raw 64-bit value); IPv4 is the raw <c>uint</c>; the remaining types are stored
    /// as
    /// they are. Typed series keep the columns unboxed and contiguous (SoA), which the chunk scans rely on.
    /// <para>
    /// Sync: _RecordPayload, _PayloadTypeMatches (the FieldType → CLR type mapping; a disagreement lets
    /// <c>Unsafe.As</c>
    /// reinterpret a series of another type).
    /// </para>
    /// </summary>
    /// <param name="info">The stack field the series records.</param>
    /// <param name="mode">Capture mode of the series.</param>
    /// <returns>A <see cref="ValueCacheSeries{T}"/> of the CLR type mapped from the field type, as
    /// <see cref="object"/>.</returns>
    /// <exception cref="ArgumentException">The field type has no series representation.</exception>
    private ValueCacheSeries _CreatePayloadSeries(FieldInfo info, ValueCaptureMode mode)
    {
        FieldId id = info.Id;
        int shift = ChunkShift;
        return info.FieldType switch
        {
            FieldType.None => new ValueCacheSeries<byte>(id, FieldType.None, mode, shift),
            FieldType.Bool => new ValueCacheSeries<byte>(id, FieldType.Bool, mode, shift),
            FieldType.I64 => new ValueCacheSeries<long>(id, FieldType.I64, mode, shift),
            FieldType.U64 => new ValueCacheSeries<ulong>(id, FieldType.U64, mode, shift),
            FieldType.F64 => new ValueCacheSeries<double>(id, FieldType.F64, mode, shift),
            FieldType.String => new ValueCacheSeries<string>(id, FieldType.String, mode, shift),
            FieldType.Bytes => new ValueCacheSeries<byte[]>(id, FieldType.Bytes, mode, shift),
            FieldType.MacAddress => new ValueCacheSeries<ulong>(id, FieldType.MacAddress, mode, shift),
            FieldType.IPv4Address => new ValueCacheSeries<uint>(id, FieldType.IPv4Address, mode, shift),
            FieldType.IPv6Address => new ValueCacheSeries<IPv6Address>(id, FieldType.IPv6Address, mode, shift),
            FieldType.Eui64 => new ValueCacheSeries<ulong>(id, FieldType.Eui64, mode, shift),
            FieldType.Uuid => new ValueCacheSeries<Uuid>(id, FieldType.Uuid, mode, shift),
            FieldType.Timestamp => new ValueCacheSeries<long>(id, FieldType.Timestamp, mode, shift),
            _ => throw new ArgumentException(
                string.Format(CultureInfo.InvariantCulture, "Unsupported field type '{0}' for field '{1}'.", info.FieldType, info.Name),
                nameof(info)),
        };
    }

    #endregion

    #region Construction phases

    // The constructor runs these phases in order. Each returns what it built, because the series and probe fields are
    // readonly and
    // only the constructor assigns them. The objects below exist during construction only.

    /// <summary>
    /// The series to create, collected from the field and group configs: one payload, one custom-text, and one
    /// custom-representation series per field at most, keyed by raw field id. A dictionary is <see langword="null"/>
    /// when no
    /// config asked for that kind of series.
    /// </summary>
    /// <param name="payload">Fields with a payload series.</param>
    /// <param name="customText">Fields with a custom-text series.</param>
    /// <param name="customRep">Fields with a custom-representation series.</param>
    private sealed class SeriesPlan(
        Dictionary<int, (FieldInfo Info, ValueCaptureMode Mode)>? payload,
        Dictionary<int, (FieldInfo Info, ValueCaptureMode Mode)>? customText,
        Dictionary<int, (FieldInfo Info, ValueCaptureMode Mode)>? customRep)
    {
        /// <summary>Fields with a payload series.</summary>
        internal Dictionary<int, (FieldInfo Info, ValueCaptureMode Mode)>? Payload { get; } = payload;

        /// <summary>Fields with a custom-text series.</summary>
        internal Dictionary<int, (FieldInfo Info, ValueCaptureMode Mode)>? CustomText { get; } = customText;

        /// <summary>Fields with a custom-representation series.</summary>
        internal Dictionary<int, (FieldInfo Info, ValueCaptureMode Mode)>? CustomRep { get; } = customRep;

        /// <summary>Number of payload series to create.</summary>
        internal int PayloadCount => Payload is null
            ? 0
            : Payload.Count;

        /// <summary>Number of custom-text series to create.</summary>
        internal int TextCount => CustomText is null
            ? 0
            : CustomText.Count;

        /// <summary>Number of custom-representation series to create.</summary>
        internal int RepresentationCount => CustomRep is null
            ? 0
            : CustomRep.Count;
    }

    /// <summary>The probe being built: the compact map or the dense array, filled while the series are
    /// created.</summary>
    /// <param name="useCompact">Whether the compact shape (linear scan over few field ids) is built.</param>
    /// <param name="dense">The dense probe array, or an empty array for the compact shape.</param>
    /// <param name="compactSlots">The construction-time map of the compact shape, or <see langword="null"/> for the
    /// dense shapes.</param>
    private sealed class ProbeShape(bool useCompact, ValueCacheProbeSlot[] dense, Dictionary<int,
        ValueCacheProbeSlot>? compactSlots)
    {
        /// <summary>Whether the compact shape is built.</summary>
        internal bool UseCompact { get; } = useCompact;

        /// <summary>The dense probe array, or an empty array for the compact shape.</summary>
        internal ValueCacheProbeSlot[] Dense { get; } = dense;

        /// <summary>The construction-time map of the compact shape, or <see langword="null"/> for the dense
        /// shapes.</summary>
        internal Dictionary<int, ValueCacheProbeSlot>? CompactSlots { get; } = compactSlots;
    }

    /// <summary>
    /// Phase 1: collects what to record, keyed by field id. Explicit field configs are processed first and a duplicate
    /// is an
    /// error; group expansion uses <c>TryAdd</c>, so an explicit config always wins over a group for the same series.
    /// The
    /// dictionaries are construction-time only; the per-packet path never uses a dictionary.
    /// </summary>
    /// <param name="stack">The stack whose fields and index groups the configs name.</param>
    /// <param name="fields">Explicit per-field configs.</param>
    /// <param name="groups">Group configs, expanded to every stack field of the group.</param>
    /// <returns>The series to create.</returns>
    /// <exception cref="ArgumentException">A config is contradictory, names an unknown field or group, or duplicates a
    /// series.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A capture mode is out of range.</exception>
    private static SeriesPlan _CollectSeriesPlan(
        Stack stack,
        ReadOnlySpan<ValueCacheFieldConfig> fields,
        ReadOnlySpan<ValueCacheGroupConfig> groups)
    {
        Dictionary<int, (FieldInfo Info, ValueCaptureMode Mode)>? payload = null;
        Dictionary<int, (FieldInfo Info, ValueCaptureMode Mode)>? customText = null;
        Dictionary<int, (FieldInfo Info, ValueCaptureMode Mode)>? customRep = null;

        for (int i = 0; i < fields.Length; i++)
        {
            ValueCacheFieldConfig config = fields[i];
            _ValidateRecordFlags(config.RecordValue, config.RecordCustomText, config.RecordCustomRepresentation, nameof(
                fields));
            _ValidateCaptureMode(config.CaptureMode);
            FieldInfo info = _RequireField(stack, config.FieldId, nameof(fields));
            if (config.RecordValue)
            {
                payload ??= [];
                if (!payload.TryAdd(info.Id.Value, (info, config.CaptureMode)))
                {
                    throw new ArgumentException(
                        string.Format(CultureInfo.InvariantCulture, "Duplicate payload series for field '{0}'.", info.Name),
                        nameof(fields));
                }
            }

            if (config.RecordCustomText)
            {
                customText ??= [];
                if (!customText.TryAdd(info.Id.Value, (info, config.CaptureMode)))
                {
                    throw new ArgumentException(
                        string.Format(CultureInfo.InvariantCulture, "Duplicate custom-text series for field '{0}'.", info.Name),
                        nameof(fields));
                }
            }

            if (config.RecordCustomRepresentation)
            {
                customRep ??= [];
                if (!customRep.TryAdd(info.Id.Value, (info, config.CaptureMode)))
                {
                    throw new ArgumentException(
                        string.Format(CultureInfo.InvariantCulture, "Duplicate custom-representation series for field '{0}'.", info.Name),
                        nameof(fields));
                }
            }
        }

        // Group configs expand to every stack field whose index group matches. The stack is final, so the expansion at
        // construction time is complete; a group that matches no field creates no series.
        ReadOnlySpan<FieldInfo> stackFields = stack.Fields.Span;
        for (int g = 0; g < groups.Length; g++)
        {
            ValueCacheGroupConfig config = groups[g];
            _ValidateRecordFlags(config.RecordValue, config.RecordCustomText, config.RecordCustomRepresentation, nameof(
                groups));
            _ValidateCaptureMode(config.CaptureMode);
            _ = _RequireGroup(stack, config.GroupId, nameof(groups));
            for (int f = 0; f < stackFields.Length; f++)
            {
                FieldInfo info = stackFields[f];
                if (info.IndexGroup is not IndexGroupId groupId || groupId != config.GroupId)
                {
                    continue;
                }

                if (config.RecordValue)
                {
                    payload ??= [];
                    _ = payload.TryAdd(info.Id.Value, (info, config.CaptureMode));
                }

                if (config.RecordCustomText)
                {
                    customText ??= [];
                    _ = customText.TryAdd(info.Id.Value, (info, config.CaptureMode));
                }

                if (config.RecordCustomRepresentation)
                {
                    customRep ??= [];
                    _ = customRep.TryAdd(info.Id.Value, (info, config.CaptureMode));
                }
            }
        }

        return new SeriesPlan(payload, customText, customRep);
    }

    /// <summary>
    /// Phase 2: picks the probe shape. The sum of the three series counts is an upper bound of the number of distinct
    /// field ids
    /// (one field can have up to three series), so it is a safe size for the compact test.
    /// <see cref="RecordAllFields"/> never
    /// uses the compact form because its set of fields is not known up front.
    /// </summary>
    /// <param name="plan">The series to create.</param>
    /// <param name="stack">The stack; its field count sizes the dense array.</param>
    /// <returns>The empty probe of the chosen shape.</returns>
    private ProbeShape _ChooseProbeShape(SeriesPlan plan, Stack stack)
    {
        int uniqueUpper = plan.PayloadCount + plan.TextCount + plan.RepresentationCount;
        bool useCompact = !RecordAllFields && uniqueUpper > 0 && uniqueUpper <= _CompactRecordLimit;
        ValueCacheProbeSlot[] dense = useCompact
            ? []
            : new ValueCacheProbeSlot[stack.FieldCount];
        Dictionary<int, ValueCacheProbeSlot>? compactSlots = useCompact
            ? []
            : null;
        return new ProbeShape(useCompact, dense, compactSlots);
    }

    /// <summary>
    /// Creates configured series and registers each in its probe slot.
    /// </summary>
    /// <param name="plan">The series to create.</param>
    /// <param name="shape">The probe being built; its slots are filled in place.</param>
    /// <returns>The series, in creation order: payload, then custom text, then custom representation.</returns>
    private ValueCacheSeries[] _CreateSeries(SeriesPlan plan, ProbeShape shape)
    {
        int payloadCount = plan.PayloadCount;
        int textCount = plan.TextCount;
        int repCount = plan.RepresentationCount;
        ValueCacheSeries[] all = new ValueCacheSeries[payloadCount + textCount + repCount];
        int allIndex = 0;
        ValueCacheProbeSlot[] dense = shape.Dense;
        Dictionary<int, ValueCacheProbeSlot>? compactSlots = shape.CompactSlots;

        if (plan.Payload is not null)
        {
            foreach (KeyValuePair<int, (FieldInfo Info, ValueCaptureMode Mode)> entry in plan.Payload)
            {
                ValueCacheSeries series = _CreatePayloadSeries(entry.Value.Info, entry.Value.Mode);
                all[allIndex++] = series;
                _SetPayloadSlot(dense, compactSlots, entry.Key, series, entry.Value.Info.FieldType);
            }
        }

        if (plan.CustomText is not null)
        {
            foreach (KeyValuePair<int, (FieldInfo Info, ValueCaptureMode Mode)> entry in plan.CustomText)
            {
                ValueCacheSeries<string> series = new(entry.Value.Info.Id, FieldType.String, entry.Value.Mode,
                    ChunkShift);
                all[allIndex++] = series;
                _SetCustomTextSlot(dense, compactSlots, entry.Key, series);
            }
        }

        if (plan.CustomRep is not null)
        {
            foreach (KeyValuePair<int, (FieldInfo Info, ValueCaptureMode Mode)> entry in plan.CustomRep)
            {
                ValueCacheSeries<string> series = new(entry.Value.Info.Id, FieldType.String, entry.Value.Mode,
                    ChunkShift);
                all[allIndex++] = series;
                _SetCustomRepresentationSlot(dense, compactSlots, entry.Key, series);
            }
        }

        return all;
    }

    /// <summary>
    /// Phase 5: freezes the probe. The compact form turns the construction-time dictionary into two parallel arrays
    /// (field ids
    /// and slots) in the same order. The dense form keeps the stack-sized slot array; without
    /// <see cref="RecordAllFields"/> a
    /// bitset marks the recorded fields (it is left empty when every field is recorded, see <c>_BuildRecordedBits</c>).
    /// </summary>
    /// <param name="plan">The series that were created.</param>
    /// <param name="shape">The probe that the series filled.</param>
    /// <returns>The probe fields of the cache: shape flag, "all slots recorded" flag, compact ids, slots, and recorded
    /// bits.</returns>
    private (bool UseCompact, bool AllSlotsRecorded, int[] CompactIds, ValueCacheProbeSlot[] Slots,
        ulong[] RecordedBits) _FreezeProbe(
        SeriesPlan plan,
        ProbeShape shape)
    {
        if (shape.CompactSlots is not null)
        {
            int n = shape.CompactSlots.Count;
            int[] compactIds = new int[n];
            ValueCacheProbeSlot[] compact = new ValueCacheProbeSlot[n];
            int compactIndex = 0;
            foreach (KeyValuePair<int, ValueCacheProbeSlot> pair in shape.CompactSlots)
            {
                compactIds[compactIndex] = pair.Key;
                compact[compactIndex] = pair.Value;
                compactIndex++;
            }

            return (true, false, compactIds, compact, []);
        }

        if (RecordAllFields)
        {
            return (false, shape.Dense.Length > 0, [], shape.Dense, []);
        }

        ulong[] recordedBits = _BuildRecordedBits(shape.Dense.Length, plan.Payload, plan.CustomText, plan.CustomRep,
            out bool allRecorded);
        return (false, allRecorded, [], shape.Dense, recordedBits);
    }

    /// <summary>Precomputes deferred producers for exact columns. Undeclared producers and Core diagnostic requests
    /// require conservative expansion. Registration ownership narrows only containers with an explicit output
    /// declaration.</summary>
    private static bool[] _BuildLazyContainerDemand(Stack stack, ValueCacheSeries[] columns)
    {
        HashSet<ProtocolId> owners = [];
        bool wantsError = false;
        foreach (ValueCacheSeries column in columns)
        {
            FieldInfo info = stack.Fields.Span[column.FieldId.Value];
            owners.Add(info.ProtocolId);
            wantsError |= column.FieldId == stack.PacketErrorFieldId;
        }

        bool[] demand = new bool[stack.FieldCount];
        foreach (FieldInfo container in stack.Fields.Span)
        {
            demand[container.Id.Value] = wantsError || !container.HasProtocolLocalLazyOutput || owners.Contains(
                container.ProtocolId);
        }

        return demand;
    }

    #endregion

    #region Pull fill

    /// <summary>
    /// Appends one value to the payload series <paramref name="boxed"/>, converting it to the series' stored type (see
    /// <c>_CreatePayloadSeries</c> for the mapping). A value that does not hold the expected kind (the field was set to
    /// another type) is skipped, not recorded as a default. The parameter is named "boxed" but is a reference to the
    /// series
    /// object, not a boxed value.
    /// </summary>
    /// <param name="boxed">The series object stored in the probe slot.</param>
    /// <param name="fieldType">The stack field type; it fixes the series' generic argument and so the cast
    /// target.</param>
    /// <param name="packetId">Owning packet id.</param>
    /// <param name="timestampNanos">Packet timestamp in nanoseconds.</param>
    /// <param name="value">The field value to store.</param>
    /// <remarks>
    /// Reserves the row (<see cref="_TryReserveRow"/>) only for a value that is recorded: the conversion comes first,
    /// so a skipped
    /// value does not count toward the row limit and <see cref="RecordingLimitMessage"/> reports the rows the columns
    /// hold.
    /// Sync: _CreatePayloadSeries, _PayloadTypeMatches (the FieldType → CLR type mapping; a case here that disagrees
    /// makes
    /// <c>Unsafe.As</c> reinterpret a series of another type).
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void _RecordPayload(ValueCacheSeries boxed, FieldType fieldType, int packetId, long timestampNanos,
        in FieldValue value)
    {
        // Dispatch on the stored FieldType with one switch instead of a virtual call per type. Each case casts with
        // Unsafe.As, which is sound because the slot's series was created for exactly this FieldType and its generic
        // argument, and skips the type check a normal cast would repeat for every recorded value.
        if (!boxed.AcceptsOccurrence(packetId))
        {
            return;
        }

        switch (fieldType)
        {
            case FieldType.None:
                if (_TryReserveRow())
                {
                    Unsafe.As<ValueCacheSeries<byte>>(boxed).RecordAccepted(packetId, timestampNanos, 0);
                }

                return;
            case FieldType.Bool:
            {
                if (value.Data.TryGetAsBool(out bool flag) && _TryReserveRow())
                {
                    Unsafe.As<ValueCacheSeries<byte>>(boxed).RecordAccepted(packetId, timestampNanos, flag
                        ? (byte)1
                        : (byte)0);
                }

                return;
            }
            case FieldType.I64:
            {
                if (value.Data.TryGetAsI64(out long i64) && _TryReserveRow())
                {
                    Unsafe.As<ValueCacheSeries<long>>(boxed).RecordAccepted(packetId, timestampNanos, i64);
                }

                return;
            }
            case FieldType.U64:
            {
                if (value.Data.TryGetAsU64(out ulong u64) && _TryReserveRow())
                {
                    Unsafe.As<ValueCacheSeries<ulong>>(boxed).RecordAccepted(packetId, timestampNanos, u64);
                }

                return;
            }
            case FieldType.F64:
            {
                if (value.Data.TryGetAsF64(out double f64) && _TryReserveRow())
                {
                    Unsafe.As<ValueCacheSeries<double>>(boxed).RecordAccepted(packetId, timestampNanos, f64);
                }

                return;
            }
            case FieldType.String:
            {
                if (value.Data.TryGetAsString(out string text) && _TryReserveRow())
                {
                    Unsafe.As<ValueCacheSeries<string>>(boxed).Record(packetId, timestampNanos, text);
                }

                return;
            }
            case FieldType.Bytes:
            {
                if (value.Data.TryGetAsBytes(out ReadOnlyMemory<byte> bytes) && _TryReserveRow())
                {
                    // The series keeps the bytes for the lifetime of the cache, so it must own them: the value may
                    // alias the
                    // frame or packet buffer, whose lifetime is not tied to the cache (packets are recycled).
                    byte[] copy = bytes.Length == 0
                        ? []
                        : bytes.ToArray();
                    // A custom MemoryManager can run caller code while copying. Recheck occurrence under the series
                    // gate.
                    Unsafe.As<ValueCacheSeries<byte[]>>(boxed).Record(packetId, timestampNanos, copy);
                }

                return;
            }
            case FieldType.MacAddress:
            {
                if (value.Data.TryGetAsMacAddress(out MacAddress mac) && _TryReserveRow())
                {
                    Unsafe.As<ValueCacheSeries<ulong>>(boxed).RecordAccepted(packetId, timestampNanos, mac.RawValue);
                }

                return;
            }
            case FieldType.IPv4Address:
            {
                if (value.Data.TryGetAsIPv4(out IPv4Address ipv4) && _TryReserveRow())
                {
                    Unsafe.As<ValueCacheSeries<uint>>(boxed).RecordAccepted(packetId, timestampNanos, ipv4.RawValue);
                }

                return;
            }
            case FieldType.IPv6Address:
            {
                if (value.Data.TryGetAsIPv6(out IPv6Address ipv6) && _TryReserveRow())
                {
                    Unsafe.As<ValueCacheSeries<IPv6Address>>(boxed).RecordAccepted(packetId, timestampNanos, ipv6);
                }

                return;
            }
            case FieldType.Eui64:
            {
                if (value.Data.TryGetAsEui64(out Eui64 eui) && _TryReserveRow())
                {
                    Unsafe.As<ValueCacheSeries<ulong>>(boxed).RecordAccepted(packetId, timestampNanos, eui.RawValue);
                }

                return;
            }
            case FieldType.Uuid:
            {
                if (value.Data.TryGetAsUuid(out Uuid uuid) && _TryReserveRow())
                {
                    Unsafe.As<ValueCacheSeries<Uuid>>(boxed).RecordAccepted(packetId, timestampNanos, uuid);
                }

                return;
            }
            case FieldType.Timestamp:
            {
                if (value.Data.TryGetAsTimestamp(out Timestamp timestamp) && _TryReserveRow())
                {
                    Unsafe.As<ValueCacheSeries<long>>(boxed).RecordAccepted(packetId, timestampNanos, timestamp
                        .AsNanos);
                }

                return;
            }
            default:
                return;
        }
    }

    #endregion

    #region Materialization and monotonic flags

    /// <summary>
    /// Whether the lazy container <paramref name="fieldId"/> has to be expanded for this cache: always under
    /// <see cref="RecordAllFields"/>, otherwise according to its producer declaration and the selected columns.
    /// </summary>
    /// <param name="fieldId">The lazy container field.</param>
    /// <returns><see langword="true"/> when the container has to be expanded.</returns>
    private bool _ShouldMaterialize(FieldId fieldId)
    {
        if (RecordAllFields)
        {
            return true;
        }

        return (uint)fieldId.Value < (uint)_LazyContainerDemand.Length && _LazyContainerDemand[fieldId.Value];
    }

    /// <summary>
    /// Maintains the cache-level strictly-increasing flags. Writer thread only (plain state, no synchronization); the
    /// flags
    /// themselves are volatile ints that only ever change from 1 to 0.
    /// </summary>
    /// <param name="packetId">Id of the packet being recorded; repeated calls with the same id (one per field) are one
    /// packet.</param>
    /// <param name="timestampNanos">Packet timestamp in nanoseconds.</param>
    internal void NotePacket(int packetId, long timestampNanos)
    {
        // The first record only sets the baseline.
        if (!_MonotonicInitialized)
        {
            _LastPacketId = packetId;
            _LastTimestampNanos = timestampNanos;
            _MonotonicInitialized = true;
            return;
        }

        // The same packet id again is another field of the packet already seen (Record is called once per field), not a
        // regression, and its timestamp is the same packet's; nothing to compare.
        if (packetId == _LastPacketId)
        {
            return;
        }

        // A different id that is not larger breaks "strictly increasing"; a timestamp that is not larger does too (so
        // equal
        // timestamps of consecutive packets clear the timestamp flag).
        if (packetId <= _LastPacketId)
        {
            _PacketIdsStrict = 0;
        }

        if (timestampNanos <= _LastTimestampNanos)
        {
            _TimestampsStrict = 0;
        }

        _LastPacketId = packetId;
        _LastTimestampNanos = timestampNanos;
    }

    #endregion

    #region Probe hit and series growth

    /// <summary>
    /// Counts one series row against <see cref="CoreLimits.MaxValueCacheRows"/> and says whether it may be appended. At
    /// the limit
    /// rows are refused while the current setting is exhausted, <see cref="IsRecordingIncomplete"/> is set for good,
    /// and nothing is dropped
    /// silently: the flag and <see cref="RecordingLimitMessage"/> report it. Writer thread only.
    /// </summary>
    /// <returns><see langword="true"/> when the row may be appended; <see langword="false"/> once the limit is
    /// reached.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool _TryReserveRow()
    {
        long rows = _Rows; // The writer's own counter: only this thread changes it, so a plain read is current.
        LimitValue effective = _RowLimit.Value;
        if (rows >= effective.Ceiling)
        {
            _ReportRowLimit(rows, effective);
            return false;
        }

        // The parse writer owns this counter. Readers acquire the first immutable diagnostic string.
        _Rows = rows + 1;
        return true;
    }

    /// <summary>Keeps formatting and allocation on the first refused row out of each typed recording hot
    /// path.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void _ReportRowLimit(long rows, LimitValue effective)
    {
        _RecordingLimitMessage ??= CoreLimits.MaxValueCacheRows.HitMessage(
            Invariant($"Value cache stopped recording after {rows} rows"), effective);
    }

    /// <summary>
    /// Records the value, the custom representation, and the custom text of a field that has a probe slot. A first-seen
    /// field under <see cref="RecordAllFields"/> creates its payload series here (once, then the slot is resolved).
    /// Each
    /// part is optional: a slot may hold only a custom-text series, for example. Shared by an already filtered
    /// parse-time slot and the single-pass pull.
    /// </summary>
    /// <param name="fieldId">The appended field.</param>
    /// <param name="packetId">Id of the packet being parsed.</param>
    /// <param name="timestampNanos">Packet timestamp in nanoseconds.</param>
    /// <param name="value">The field value.</param>
    /// <param name="customText">The field's custom text; a null text records no custom-text row.</param>
    /// <param name="recordRepresentation">
    /// <see langword="false"/> when the caller records the custom representation later (see
    /// <see cref="RecordCustomRepresentation"/>).
    /// </param>
    /// <param name="slot">The field's probe slot, updated in place when a payload series is created.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void _RecordHit(
        FieldId fieldId,
        int packetId,
        long timestampNanos,
        in FieldValue value,
        in LazyString customText,
        bool recordRepresentation,
        ref ValueCacheProbeSlot slot)
    {
        if (slot.Payload is null && RecordAllFields && !slot.PayloadGrowResolved)
        {
            _GrowPayloadSeriesOnRecord(fieldId, ref slot);
        }

        if (slot.Payload is not null)
        {
            _RecordPayload(slot.Payload, slot.PayloadType, packetId, timestampNanos, in value);
        }

        if (recordRepresentation
            && slot.CustomRepresentation is { } representation
            && !value.CustomRepresentation.IsNull
            && representation.AcceptsOccurrence(packetId) && _TryReserveRow())
        {
            representation.Record(packetId, timestampNanos, value.CustomRepresentation.AsString);
        }

        if (slot.CustomText is { } text && !customText.IsNull && text.AcceptsOccurrence(packetId) && _TryReserveRow())
        {
            text.Record(packetId, timestampNanos, customText.AsString);
        }
    }

    /// <summary>
    /// First-seen <see cref="RecordAllFields"/> payload. Writer thread only. Declines
    /// <see cref="FieldType.None"/> unless <see cref="ValueCacheBuildOptions.RecordContainerPresence"/>
    /// or an explicit config already filled the slot.
    /// </summary>
    /// <param name="fieldId">The first-seen field.</param>
    /// <param name="slot">The field's probe slot; <c>PayloadType</c> and <c>PayloadGrowResolved</c> are stored, then
    /// <c>Payload</c> is published.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void _GrowPayloadSeriesOnRecord(FieldId fieldId, ref ValueCacheProbeSlot slot)
    {
        FieldInfo? info = Stack.GetField(fieldId);
        if (info is null || (info.FieldType == FieldType.None && !_RecordContainerPresence))
        {
            slot.PayloadGrowResolved = true;
            return;
        }

        // Fill the slot completely, publish the series reference last (release), then add it to the Series list. A
        // reader
        // that finds Payload non-null through a lookup therefore sees an initialized series; the Series list catches up
        // one
        // step later, so a lookup by field id can succeed slightly before the series shows up in the list.
        ValueCacheSeries series = _CreatePayloadSeries(info, _DefaultCaptureMode);
        slot.PayloadType = info.FieldType;
        slot.PayloadGrowResolved = true;
        Volatile.Write(ref slot.Payload, series);
        _AppendSeries(series);
    }

    /// <summary>
    /// Doubles series buffers and publishes the new <see cref="Series"/> count.
    /// Order: grow arrays, store the item, then volatile-write count so readers never
    /// observe a count past a live slot.
    /// </summary>
    /// <param name="series">The new payload series; added to the reader-visible list.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void _AppendSeries(ValueCacheSeries series)
    {
        // Reader-visible list: when full, copy into a larger array and swap the volatile reference; a reader that still
        // holds the old array keeps a valid (shorter) snapshot, which is why the array is replaced and never resized in
        // place. The item is stored before the count is published (release), so a reader never sees a count past a
        // filled slot.
        int count = _AllSeriesCount;
        ValueCacheSeries[] all = _AllSeries;
        if (count == all.Length)
        {
            all = _GrowSeriesBuffer(all);
            _AllSeries = all;
        }

        all[count] = series;
        _AllSeriesCount = count + 1;


    }

    /// <summary>Returns a copy of <paramref name="current"/> in an array of twice the length (4 when empty): amortized
    /// O(1) per append.</summary>
    /// <param name="current">The full buffer to grow; left unchanged so readers that hold it keep a valid
    /// snapshot.</param>
    /// <returns>The larger array holding the same entries.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ValueCacheSeries[] _GrowSeriesBuffer(ValueCacheSeries[] current)
    {
        int length = current.Length;
        // Series count stays ≤ stack field count plus explicit text/rep; doubling cannot overflow int.
        int cap = length == 0
            ? 4
            : length * 2;
        ValueCacheSeries[] next = new ValueCacheSeries[cap];
        if (length != 0)
        {
            Array.Copy(current, next, length);
        }

        return next;
    }

    #endregion

    #region Probe lookup

    /// <summary>
    /// Finds the probe slot of a field id, or reports that the field is not recorded. This is the per-field gate of the
    /// fill
    /// path, so it allocates nothing and uses no dictionary. Safe for any thread: it only reads data that is fixed
    /// after
    /// construction (the slot contents may still change under RecordAllFields).
    /// </summary>
    /// <param name="fieldId">Raw field id; any value is accepted (out-of-range ids are simply not recorded).</param>
    /// <param name="slotIndex">Index into the probe array when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the field has a slot.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool _TryGetRecordedSlot(int fieldId, out int slotIndex)
    {
        // Compact probe: a linear scan over a few ids. One and two ids (the usual case) are unrolled, which avoids the
        // loop
        // setup for them.
        if (_UseCompactRecord)
        {
            int[] ids = _CompactFieldIds;
            int count = ids.Length;
            if (count == 1)
            {
                slotIndex = 0;
                return ids[0] == fieldId;
            }

            if (count == 2)
            {
                if (ids[0] == fieldId)
                {
                    slotIndex = 0;
                    return true;
                }

                if (ids[1] == fieldId)
                {
                    slotIndex = 1;
                    return true;
                }

                slotIndex = 0;
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                if (ids[i] != fieldId)
                {
                    continue;
                }

                slotIndex = i;
                return true;
            }

            slotIndex = 0;
            return false;
        }

        // Dense probe. The unsigned compare rejects negative and too-large ids in one branch. Then, cheapest test
        // first:
        // the bitset (one bit per field, a far smaller memory footprint than the slot array) rejects unrecorded fields
        // without loading the slot; when every field is recorded no test is needed; the slot check below is the
        // fallback.
        if ((uint)fieldId >= (uint)_Probe.Length)
        {
            slotIndex = 0;
            return false;
        }

        ulong[] bits = _RecordedBits;
        if (bits.Length != 0)
        {
            if ((bits[(uint)fieldId >> 6] & (1UL << (fieldId & 63))) == 0)
            {
                slotIndex = 0;
                return false;
            }

            slotIndex = fieldId;
            return true;
        }

        if (_AllSlotsRecorded)
        {
            slotIndex = fieldId;
            return true;
        }

        ref ValueCacheProbeSlot slot = ref _Probe[fieldId];
        if (slot.Payload is null && slot.CustomText is null && slot.CustomRepresentation is null)
        {
            slotIndex = 0;
            return false;
        }

        slotIndex = fieldId;
        return true;
    }

    /// <summary>
    /// Reader-side lookup of a slot copy. Under RecordAllFields the writer may create the payload series concurrently:
    /// it
    /// stores <c>PayloadType</c> first and then publishes <c>Payload</c> with release semantics. The reader therefore
    /// reads
    /// <c>Payload</c> first, with acquire semantics, and copies the rest of the slot afterwards, so a non-null payload
    /// is
    /// always paired with the <c>PayloadType</c> that was stored for it. The other series references are fixed at
    /// construction.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool _TryGetSlot(int fieldId, out ValueCacheProbeSlot slot)
    {
        if (!_TryGetRecordedSlot(fieldId, out int slotIndex))
        {
            slot = default;
            return false;
        }

        // The acquire read must come before the struct copy. Copying first could capture a stale PayloadType (still the
        // default) and then pair it with the series the writer published in between; a reader asking for the wrong
        // element
        // type would pass the type check and Unsafe.As would reinterpret a series of another type (memory unsafe).
        ref ValueCacheProbeSlot live = ref _Probe[slotIndex];
        ValueCacheSeries? payload = Volatile.Read(ref live.Payload);
        slot = live;
        slot.Payload = payload;
        return true;
    }

    /// <summary>
    /// Finds the custom-text or custom-representation series of a field through the reader-side slot lookup. Needs
    /// nothing
    /// but a field id; changes nothing. Safe for any thread: both string series are fixed at construction, so the slot
    /// copy
    /// of <see cref="_TryGetSlot"/> always carries the final references.
    /// </summary>
    /// <param name="fieldId">Raw field id; any value is accepted (an unrecorded or out-of-range id finds
    /// nothing).</param>
    /// <param name="customText"><see langword="true"/> to look up the custom-text series; <see langword="false"/> for
    /// the custom-representation series.</param>
    /// <param name="series">The series when found; otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the field has the requested series; <paramref name="series"/> is then not
    /// null.</returns>
    private bool _TryGetStringSeries(int fieldId, bool customText, [NotNullWhen(
        true)] out ValueCacheSeries<string>? series)
    {
        series = null;
        if (!_TryGetSlot(fieldId, out ValueCacheProbeSlot slot))
        {
            return false;
        }

        series = customText
            ? slot.CustomText
            : slot.CustomRepresentation;
        return series is not null;
    }

    /// <summary>
    /// Whether <paramref name="type"/> is the CLR type that <c>_CreatePayloadSeries</c> stores for
    /// <paramref name="fieldType"/>. This is the gate in front of <c>Unsafe.As</c> in
    /// <see cref="TryGetSeries{T}(FieldId, out ValueCacheSeries{T})"/>: it
    /// must list exactly the mapping of <c>_CreatePayloadSeries</c>, and any field type that is missing here (the
    /// default
    /// arm) can never be looked up.
    /// <para>
    /// Sync: _CreatePayloadSeries, _RecordPayload (the FieldType → CLR type mapping; a disagreement lets
    /// <c>Unsafe.As</c>
    /// reinterpret a series of another type).
    /// </para>
    /// </summary>
    /// <param name="fieldType">The stack field type recorded in the probe slot.</param>
    /// <param name="type">The CLR type the caller asks for.</param>
    /// <returns><see langword="true"/> when the series stored for <paramref name="fieldType"/> has the payload type
    /// <paramref name="type"/>.</returns>
    private static bool _PayloadTypeMatches(FieldType fieldType, Type type) =>
        fieldType switch
        {
            FieldType.None or FieldType.Bool => type == typeof(byte),
            FieldType.I64 or FieldType.Timestamp => type == typeof(long),
            FieldType.U64 or FieldType.MacAddress or FieldType.Eui64 => type == typeof(ulong),
            FieldType.F64 => type == typeof(double),
            FieldType.IPv4Address => type == typeof(uint),
            FieldType.String => type == typeof(string),
            FieldType.Bytes => type == typeof(byte[]),
            FieldType.IPv6Address => type == typeof(IPv6Address),
            FieldType.Uuid => type == typeof(Uuid),
            _ => false,
        };

    #endregion

    #region Guards and construction checks

    /// <summary>
    /// Guards every write path: after <see cref="Abandon"/> (Session restart) a stale writer must not keep appending to
    /// a
    /// cache that readers were told is evicted. Reads stay allowed.
    /// </summary>
    /// <exception cref="InvalidOperationException">The cache was abandoned.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void _ThrowIfAbandoned()
    {
        if (_Abandoned != 0)
        {
            throw new InvalidOperationException("ValueCache was evicted");
        }
    }

    /// <summary>
    /// Rejects a capture mode that is not a defined <see cref="ValueCaptureMode"/> member, so a cast from an arbitrary
    /// byte
    /// cannot create a series with an undefined recording rule. Needs only the value; changes nothing.
    /// </summary>
    /// <param name="mode">The capture mode of a field config, a group config, or the build options.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="mode"/> is not <see cref="ValueCaptureMode.FirstOccurrence"/> or
    /// <see cref="ValueCaptureMode.AllOccurrences"/>.
    /// </exception>
    private static void _ValidateCaptureMode(ValueCaptureMode mode)
    {
        if ((uint)mode > (uint)ValueCaptureMode.AllOccurrences)
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "CaptureMode must be FirstOccurrence or AllOccurrences.");
        }
    }

    /// <summary>
    /// Rejects a field or group config that records nothing: such a config would create no series and almost certainly
    /// signals a caller mistake. Needs only the three flags; changes nothing.
    /// </summary>
    /// <param name="recordValue">Whether the config records the payload.</param>
    /// <param name="recordText">Whether the config records the custom text.</param>
    /// <param name="recordRep">Whether the config records the custom representation.</param>
    /// <param name="paramName">Name of the constructor argument that held the config, reported in the
    /// exception.</param>
    /// <exception cref="ArgumentException">All three flags are false.</exception>
    private static void _ValidateRecordFlags(bool recordValue, bool recordText, bool recordRep, string paramName)
    {
        if (!recordValue && !recordText && !recordRep)
        {
            throw new ArgumentException(
                "A field or group config must set RecordValue, RecordCustomText, or RecordCustomRepresentation.",
                paramName);
        }
    }

    /// <summary>
    /// Resolves a field id of a config to its stack field, so an id that the stack does not know fails at construction
    /// instead of silently recording nothing. Changes nothing.
    /// </summary>
    /// <param name="stack">The stack the cache is built for.</param>
    /// <param name="fieldId">The field id from a field config.</param>
    /// <param name="paramName">Name of the constructor argument that held the config, reported in the
    /// exception.</param>
    /// <returns>The stack's descriptor of the field; never null.</returns>
    /// <exception cref="ArgumentException">The stack has no field with this id.</exception>
    private static FieldInfo _RequireField(Stack stack, FieldId fieldId, string paramName)
    {
        FieldInfo? info = stack.GetField(fieldId);
        if (info is null)
        {
            throw new ArgumentException(
                string.Format(CultureInfo.InvariantCulture, "Unknown field id {0}.", fieldId.Value),
                paramName);
        }

        return info;
    }

    /// <summary>
    /// Resolves an index group id of a group config to its stack group, so an id that the stack does not know fails at
    /// construction instead of expanding to nothing. Changes nothing.
    /// </summary>
    /// <param name="stack">The stack the cache is built for.</param>
    /// <param name="groupId">The group id from a group config.</param>
    /// <param name="paramName">Name of the constructor argument that held the config, reported in the
    /// exception.</param>
    /// <returns>The stack's descriptor of the group; never null.</returns>
    /// <exception cref="ArgumentException">The stack has no index group with this id.</exception>
    private static IndexGroupInfo _RequireGroup(Stack stack, IndexGroupId groupId, string paramName)
    {
        IndexGroupInfo? info = stack.GetIndexGroup(groupId);
        if (info is null)
        {
            throw new ArgumentException(
                string.Format(CultureInfo.InvariantCulture, "Unknown index group id {0}.", groupId.Value),
                paramName);
        }

        return info;
    }

    #endregion
}
