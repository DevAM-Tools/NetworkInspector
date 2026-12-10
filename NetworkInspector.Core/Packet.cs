// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core;

/// <summary>
/// Represents a parsed packet with a flat field tree.
/// Fields are stored in an embedded <see cref="FieldStorage"/> with <see cref="ushort"/> linked-list indices:
/// a first chunk of <see cref="FieldStorage.FirstChunkSize"/> <see cref="FieldBody"/> slots owned by the packet, then
/// follow-up chunks of <see cref="FieldStorage.ChunkSize"/> slots for larger trees. A recycle keeps the chunks within
/// the retention policy of <see cref="FieldStorage.ResetForReuse"/>, so recycled packets stop allocating field storage.
/// <para>
/// FieldBody chunks are allocated from thread-local <see cref="SlabAllocator{T}"/> instances — a generic slab
/// allocator. Multiple packets share the same backing array; when a slab is full, a new
/// one is created and the old slab stays alive as long as any packet references its buffer.
/// Sharing one array across many packets replaces one small heap array per packet and per chunk, which keeps the number
/// of
/// objects the GC must trace and reclaim low when a trace holds millions of packets. Lazy callback tables are owned
/// directly
/// by each packet (<see cref="LazyPopulatorRegistry"/>) and allocated on first lazy registration.
/// </para>
/// <para>
/// <b>Recycling:</b> For high-throughput loops over packets owned by one thread (initial trace
/// scans, profiling, per-listener re-parsing), use the <c>TryParse(Packet recycle, …)</c>
/// overloads to reuse an existing, sealed Packet object instead of allocating a new one. The
/// internal slab storage is cleared and reused in place, eliminating the heap allocation and its
/// associated GC pressure entirely. The <see cref="PrepareForReuse"/> method performs this reset. The recycle packet
/// may
/// belong to another stack of the same <see cref="FrameInterfaceRegistry"/> (a restart replaces the stack but keeps the
/// registry): it is rebound to the stack of the new parse, which saves one allocation per buffer slot per restart.
/// A recycle target belongs exclusively to the thread that passes it in — never recycle a packet
/// another thread might still be reading. Holding a <see cref="Field"/> across
/// <c>TryParse(recycle)</c> is unsupported; <see cref="Field"/> storage indexes refer to
/// the new parse after a successful recycle.
/// </para>
/// <para>
/// <b>Skip-field-tree:</b> Pass <see cref="FieldTreeMode.Skip"/> as the last argument of a parse
/// factory to omit FieldBody slab writes. The sealed packet is throwaway: do not publish, filter,
/// or pass it to <see cref="ValueCache.RecordPacket"/>. Packet index and ValueCache record still run.
/// Default parse behavior is <see cref="FieldTreeMode.Build"/>.
/// </para>
/// <para>
/// <b>Thread-safety contract:</b> After <see cref="Seal"/> completes, a finalized packet is safe
/// for concurrent reads from multiple threads. One writer at a time expands lazy fields within each packet.
/// All cross-thread visibility is ensured via <see cref="Volatile"/> reads/writes — no locks.
/// <see cref="FieldBody"/> tree links are published with <see cref="Volatile"/> load/store.
/// Additional buffers freeze at <see cref="Seal"/>. Recycle is exclusive. The rules of the field tree (who writes which
/// word
/// before and after the seal, deferred texts) are in <c>docs/concepts.md</c> § Packet field model
/// (<c>docs/architecture.md</c> § Core).
/// </para>
/// <para>
/// <b>Handles across a recycle:</b> a <see cref="Field"/> belongs to one parse. After <c>TryParse(recycle, …)</c> every
/// <see cref="Field"/> of the earlier parse is stale and refused (see <see cref="Field"/>); do not keep fields across a
/// recycle.
/// </para>
/// <para>
/// <b>Parse concurrency:</b> The single-threaded statements throughout this type are per packet
/// <i>instance</i>: one packet is parsed by exactly one thread up to its <see cref="Seal"/>.
/// Different packets may be parsed on different threads at the same time. Whether that is safe is
/// decided by the protocols on the stack, not here: a protocol that carries state across packets
/// requires the <i>first</i> parse of each packet id to be ordered, single-threaded, and to use
/// dense ids <c>0, 1, 2, …</c> (a jump returns <see cref="ParseFailure.ParseIdGap"/>). It then
/// detects and replays any later parse of an already-parsed id lock-free (see
/// <c>PROTOCOL_GUIDE.md</c>, "First parse vs. re-parse"). Consequently
/// <see cref="TryParse(PacketId, Stack, Frame, in ParseOptions, out Packet?, out ParseFailure)"/> called with an id
/// that this stack has already
/// first-parsed is a re-parse and is safe from any thread, while calling it with a fresh id from an
/// arbitrary thread is not.
/// </para>
/// </summary>
public sealed partial class Packet
{
    #region Shared state and construction

    /// <summary>
    /// Limit of fields per packet. Format fact, so a constant and not a setting: field links are <see cref="ushort"/>
    /// storage
    /// indices and 0xFFFF (<c>NullIndex</c>) and 0xFFFE (<c>SkipStorageIndex</c>) are reserved sentinels, so the count
    /// stops at
    /// the first reserved value and the highest slot index is 0xFFFD. Exceeding it is an expected failure that is
    /// reported as a
    /// <c>packet.error</c> field, never silently dropped.
    /// </summary>
    /// <remarks>Derived from <see cref="FieldBody.SkipStorageIndex"/> so the two cannot drift apart.</remarks>
    private const int _MaxFieldCount = FieldBody.SkipStorageIndex;

    /// <summary>
    /// Field limit for every append except a recorded caught exception. The last slot below
    /// <see cref="_MaxFieldCount"/> stays free for <see cref="RecordCaughtError"/>, so a parse that fills the
    /// tree still records the resulting <c>FieldAppendException</c> instead of throwing out of <c>TryParse</c>.
    /// </summary>
    private const int _RegularFieldLimit = _MaxFieldCount - 1;

    /// <summary>
    /// Field slots: an embedded struct, so a field access needs no extra object hop. Build mode only; a Skip-only
    /// packet
    /// never initializes it.
    /// </summary>
    private FieldStorage _Fields;

    /// <summary>
    /// <see langword="true"/> when the parse builds a field tree (<see cref="FieldTreeMode.Build"/>);
    /// <see langword="false"/>
    /// in Skip mode, which omits the field slab. Not volatile: one thread parses a given instance, and a recycle needs
    /// exclusive access.
    /// </summary>
    private bool _HasFieldTree = true;

    /// <summary>
    /// Number of published slots, bounded by <see cref="_MaxFieldCount"/>. The writer initializes the slot before
    /// publishing its count, then publishes the link through which another reader can reach it.
    /// </summary>
    private volatile int _FieldCount;

    /// <summary>
    /// How many lazy populators have been published and not yet invoked (<see cref="int"/> for <see cref="Volatile"/>
    /// compatibility). Raised by <see cref="InsertLazy"/>, lowered by <see cref="MaterializeLazyField"/>. Enables O(1)
    /// <see cref="HasUnpopulatedLazyFields"/> and the fast exit of every materialization path. The sole writer updates
    /// the count.
    /// Readers use acquire loads for fast-path checks.
    /// </summary>
    /// <remarks>
    /// Perf: declared next to <see cref="_FieldCount"/> on purpose. Every iterator step reads both, and the runtime
    /// lays the fields
    /// of a class out in declaration order within a size group, so the two stay in the same cache line. Moving this
    /// counter into
    /// the registry struct, or into another partial file, separates them and measurably slows the tree-walking
    /// exporters (3 to 4 %
    /// of the JSON tree export). Sync: <see cref="LazyPopulatorRegistry"/> (it owns the table, not this counter).
    /// </remarks>
    private int _PendingLazyCount;

    /// <summary>
    /// Thread id of the parse writer, recycler or reader expanding lazy fields. Released when parsing or expansion
    /// ends.
    /// Materializing reads join the writer. Read-only navigation follows published links directly.
    /// </summary>
    private int _Writer;

    /// <summary>The writer's current lazy container, or the null index outside a populator.</summary>
    private ushort _ClaimContainer = FieldBody.NullIndex;

    /// <summary>First slot of this claim, complemented after nested expansion can interleave another subtree's
    /// slots.</summary>
    private int _ClaimStart;

    /// <summary>
    /// The published field count at <see cref="Seal"/>: slots below it are the sealed tree. After Seal an append is
    /// allowed
    /// under such a parent only for the thread that claimed it (see <c>_InsertField</c>). Written by <see cref="Seal"/>
    /// before
    /// the release store of the seal flag, so every reader that observes <c>_Finalized != 0</c> sees the current
    /// parse's count.
    /// Kept non-zero across <see cref="PrepareForReuse"/> so a concurrent second recycler is distinguishable from a
    /// never-sealed packet.
    /// </summary>
    private int _SealedFieldCount;

    /// <summary>
    /// 0 = not sealed, 1 = sealed. Written with a release store by <see cref="Seal"/>; <see cref="PrepareForReuse"/>
    /// stores 0
    /// after it holds <see cref="_Writer"/>.
    /// </summary>
    private volatile int _Finalized;

    /// <summary>
    /// Number of packet-level errors of this packet: dissector errors, exceptions caught at a parse, dispatch,
    /// observer, or
    /// materialization boundary. Saturates at <see cref="int.MaxValue"/>. Raised with an interlocked increment because
    /// a lazy
    /// field that materializes after Seal records its error from a reader thread; reset only by an exclusive recycle.
    /// </summary>
    private int _ErrorCount;

    /// <summary>
    /// Creates a packet from a captured frame.
    /// <see cref="FrameSourceId"/> is derived from the frame's <see cref="FrameInterfaceId"/>
    /// via the stack's <see cref="FrameInterfaceRegistry"/>.
    /// The frame's registry must match the stack's registry
    /// (validated via reference equality for maximum efficiency on the hot path).
    /// </summary>
    /// <param name="id">The id under which the stack counts this parse (see <see cref="Id"/>).</param>
    /// <param name="stack">The protocol stack that owns the packet; its frame-interface registry must be the frame's
    /// registry.</param>
    /// <param name="frame">The captured frame to parse.</param>
    /// <param name="fieldTree">Whether the parse builds a field tree; any other value than the two defined modes
    /// throws.</param>
    /// <exception cref="ArgumentException">The frame's registry is not the stack's registry.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fieldTree"/> is not a defined
    /// <see cref="FieldTreeMode"/>.</exception>
    internal Packet(PacketId id, Stack stack, Frame frame, FieldTreeMode fieldTree = FieldTreeMode.Build)
    {
        // Validate registry consistency: reference equality — single pointer comparison
        if (!ReferenceEquals(frame.Registry, stack.FrameInterfaceRegistry))
        {
            _ThrowRegistryMismatch();
        }

        _ThrowIfInvalidFieldTree(fieldTree);
        Id = id;
        Timestamp = frame.Timestamp;
        Stack = stack;
        Frame = frame;
        FrameSourceId = _DeriveFrameSourceId(frame.InterfaceId, stack.FrameInterfaceRegistry);
        _HasFieldTree = fieldTree == FieldTreeMode.Build;
        _UpdateParseStamp();
        if (_HasFieldTree)
        {
            _Fields.Initialize();
            _Fields.Slot(0) = new FieldBody(stack.RootFieldId);
        }
        else
        {
            // _Fields stays uninitialized: Skip GetFieldRef / skip append must not read it.
            _SkipRootBody = new FieldBody(stack.RootFieldId);
        }

        _Writer = Environment.CurrentManagedThreadId;
        _FieldCount = 1;
        InfoLazy = LazyString.Empty;
        _InfoFieldIndex = FieldBody.NullIndex;
    }

    /// <summary>
    /// Constructor guard for an undefined <see cref="FieldTreeMode"/> value. <c>TryParse</c> reports the same condition
    /// as <see cref="ParseFailure.InvalidFieldTree"/> before it ever reaches the constructor, so this throw only fires
    /// for an internal caller that bypassed it.
    /// </summary>
    /// <param name="fieldTree">The mode the caller passed.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fieldTree"/> is neither Build nor
    /// Skip.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void _ThrowIfInvalidFieldTree(FieldTreeMode fieldTree)
    {
        if (fieldTree is not FieldTreeMode.Build and not FieldTreeMode.Skip)
        {
            ThrowHelpers.ThrowInvalidFieldTreeMode(fieldTree);
        }
    }

    /// <summary>
    /// Derives the <see cref="FrameSourceId"/> from a frame's interface ID via the registry.
    /// O(1) array lookup — called once per packet in the constructor and once per recycle.
    /// </summary>
    /// <param name="interfaceId">The interface id of the frame; may be invalid.</param>
    /// <param name="registry">The registry that owns the interface ids of the frame.</param>
    /// <returns>The source id of the interface; <see cref="FrameSourceId.Invalid"/> when the id is invalid or
    /// unregistered.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static FrameSourceId _DeriveFrameSourceId(
        FrameInterfaceId interfaceId, FrameInterfaceRegistry registry)
    {
        if (!interfaceId.IsValid)
        {
            return FrameSourceId.Invalid;
        }

        FrameInterfaceInfo? info = registry.Get(interfaceId);
        if (info is not null)
        {
            return info.SourceId;
        }
        return FrameSourceId.Invalid;
    }

    /// <summary>Throws when a frame's registry does not match the stack's registry.</summary>
    /// <exception cref="ArgumentException">Always thrown.</exception>
    [DoesNotReturn]
    private static void _ThrowRegistryMismatch()
    {
        throw new ArgumentException(
            "The frame's FrameInterfaceRegistry does not match the stack's registry. " +
            "Frame and stack must share the same FrameInterfaceRegistry instance.");
    }

    #endregion

    #region Recycle

    /// <summary>
    /// Validates preconditions and resets this packet for reuse with a new frame,
    /// eliminating the heap allocation of <c>new Packet(...)</c> on the hot path.
    /// Existing slab-backed FieldBody chunks and packet-owned lazy registration arrays are cleared and reused in
    /// place within the retention policy of <see cref="FieldStorage.ResetForReuse"/>, so a recycled packet
    /// that keeps parsing similar frames stops allocating field storage.
    /// <para>
    /// Returns a <see cref="RecycleError"/> code instead of throwing so that the internal
    /// path stays free of exception construction overhead. Callers are responsible for
    /// translating a non-<see langword="null"/> result into an appropriate exception.
    /// </para>
    /// <para>
    /// <b>Thread-safety contract:</b> The caller must ensure exclusive access — no concurrent
    /// readers may hold <see cref="Field"/> or <see cref="MutField"/> references into this
    /// packet while <see cref="PrepareForReuse"/> is executing. The packet must be finalized
    /// (<see cref="IsFinalized"/> == <see langword="true"/>) and no concurrent materialization
    /// must be in progress. Call from a single thread only.
    /// </para>
    /// <para>
    /// <b>Rebinding to another stack:</b> the packet is bound to <paramref name="stack"/>, which may differ from its
    /// current
    /// <see cref="Stack"/> when both share the same <see cref="FrameInterfaceRegistry"/>. A session restart replaces
    /// the stack
    /// but keeps the registry, and a buffer of recycled packets would otherwise cost one allocation per slot per
    /// restart. This
    /// is safe because everything in a packet that is specific to a stack is reset here anyway: the field slots (their
    /// <see cref="FieldId"/>s name fields of the old stack), the root slot (re-seeded with the new stack's root id),
    /// the lazy
    /// populator delegates and their explicit inputs, the additional buffers, the first-protocol override and the
    /// active value cache. What stays is the field storage layout (chunks of <c>FieldBody</c>), which is
    /// stack-independent.
    /// A stack of another registry is refused (<see cref="RecycleError.StackMismatch"/>): its interface and source ids
    /// would
    /// not match the frame. A refused call leaves the packet exactly as it was.
    /// </para>
    /// </summary>
    /// <param name="id">New packet identifier.</param>
    /// <param name="stack">
    /// The stack of the next parse; must use the same <see cref="FrameInterfaceRegistry"/> as the packet's current
    /// stack.
    /// </param>
    /// <param name="frame">New frame to parse. Must share the <see cref="FrameInterfaceRegistry"/> of
    /// <paramref name="stack"/>.</param>
    /// <param name="fieldTree">Whether the next parse writes FieldBodies. Skip leaves the slab unused.</param>
    /// <returns>
    /// <see langword="null"/> on success; a <see cref="RecycleError"/> value when a
    /// precondition is violated (not finalized, materializer active, registry mismatch, or a stack of another
    /// registry).
    /// </returns>
    internal RecycleError? PrepareForReuse(PacketId id, Stack stack, Frame frame, FieldTreeMode fieldTree)
    {
        int currentThread = Environment.CurrentManagedThreadId;
        int owner = Interlocked.CompareExchange(ref _Writer, currentThread, 0);
        if (owner != 0)
        {
            // Same-thread reentry during an unsealed parse (including a recycled parse) or a never-sealed packet is
            // NotFinalized;
            // another thread holding _Writer (a post-seal materializer or a racing recycler) is MaterializerActive.
            return _Finalized == 0 && (owner == currentThread || _SealedFieldCount == 0)
                ? RecycleError.NotFinalized
                : RecycleError.MaterializerActive;
        }
        if (_Finalized == 0)
        {
            Volatile.Write(ref _Writer, 0);
            return RecycleError.NotFinalized;
        }

        // Registry checks against the NEW stack, before anything is reset: a refused rebind leaves the packet exactly
        // as it
        // was (same id, same stack, same fields). The common case, the packet's own stack (every ingest and read loop
        // of a
        // session between two restarts), costs one reference compare and writes nothing: the registry comparison and
        // the
        // rebind below are only reached when the stack really changed.
        bool rebind = !ReferenceEquals(stack, Stack);
        if (rebind && !ReferenceEquals(stack.FrameInterfaceRegistry, Stack.FrameInterfaceRegistry))
        {
            // A stack of another registry cannot be adopted: its interface and source ids would not match the frame.
            Volatile.Write(ref _Writer, 0);
            return RecycleError.StackMismatch;
        }

        // Then the frame against that stack (same check as the constructor).
        if (!ReferenceEquals(frame.Registry, stack.FrameInterfaceRegistry))
        {
            Volatile.Write(ref _Writer, 0);
            return RecycleError.RegistryMismatch;
        }

        // Rebind BEFORE the first use of Stack below (RootFieldId for slot 0, FrameInterfaceRegistry for the source
        // id): slot 0
        // must carry the new stack's root id, and every Stack read from here on is by inspection the new stack. An old
        // stack
        // read after this line would put the old root field id into slot 0 and show the old field names in the tree.
        // Rejected: leaving Stack alone and allocating a fresh packet in the session (one allocation per slot per
        // restart), and
        // storing the stack unconditionally (a reference store costs a GC write barrier on every recycled parse for no
        // change).
        // Residual risk: a stack-specific cache added to Packet later must be reset above, or a rebound packet would
        // carry the
        // old stack's state; the field layout (chunks of FieldBody) is the only thing deliberately kept.
        if (rebind)
        {
            Stack = stack;
        }

        // FieldTreeMode is validated by TryParse before this method; constructor still throws.

        // Step 1, clear used slots; FieldStorage keeps chunks within its retention policy.
        // Array.Clear zeroes entire FieldBody structs (FieldValue and LazyString references included) so the GC does
        // not retain stale references, and only the used slots are touched. Skip packets that never built a tree have
        // no storage. After a Skip parse _FieldCount is 1: the Build slots were cleared by the recycle that
        // switched to Skip.
        if (_Fields.IsInitialized)
        {
            _Fields.ResetForReuse(_FieldCount);
        }

        // Step 2, clear lazy populator references.
        // Release pending callbacks, inputs and shared state. Reuse the registry arrays on the next parse.
        _Lazy.Reset();
        _PendingLazyCount = 0;

        // Step 3, drop additional buffers and reset the field tree root.
        // Additional buffers hold reassembled bytes of the previous parse. A reparse of the same packet binds them
        // again.
        if (_AdditionalBufferCount > 0 && _AdditionalBuffers is not null)
        {
            Array.Clear(_AdditionalBuffers, 0, _AdditionalBufferCount);
            _AdditionalBufferCount = 0;
        }

        // The byte counter describes the buffers just dropped, so a reparse of the same packet starts at 0 and a
        // protocol that
        // applies its own total reaches the same decisions as the first parse (they depend only on the bound bytes and
        // their order).
        _AdditionalBufferBytes = 0;

        _HasFieldTree = fieldTree == FieldTreeMode.Build;

        _SkipRootBody = default;
        if (_HasFieldTree)
        {
            if (!_Fields.IsInitialized)
            {
                _Fields.Initialize();
            }

            _Fields.Slot(0) = new FieldBody(Stack.RootFieldId);
        }
        else
        {
            // Leave _Fields as it is (uninitialized on never-Build; allocated-but-unused on Build→Skip).
            _SkipRootBody = new FieldBody(Stack.RootFieldId);
        }

        _FieldCount = 1;
        _Finalized = 0;
        _ErrorCount = 0;
        InfoLazy = LazyString.Empty;
        _InfoFieldIndex = FieldBody.NullIndex;
        _ActiveValueCache = null;
        FirstProtocolOverride = ProtocolId.Invalid;
        Id = id;

        // A new parse starts: every Field handle of the earlier parse stops matching (see ParseStamp). The tree mode is
        // already
        // set above, so the stamp carries the mode of the new parse.
        _ParseCount = unchecked((ushort)((_ParseCount + 1) & 0x7FFF));
        _UpdateParseStamp();
        Timestamp = frame.Timestamp;
        Frame = frame;
        FrameSourceId = _DeriveFrameSourceId(frame.InterfaceId, Stack.FrameInterfaceRegistry);
        return null;
    }

    #endregion

    #region Identity and status

    // Id, Timestamp, Frame and FrameSourceId have a private setter because PrepareForReuse replaces them.
    // Stack is rebound only by PrepareForReuse, and only onto a stack of the same frame registry (see there).

    /// <summary>Bit 0 of <see cref="ParseStamp"/>: the parse builds a field tree
    /// (<see cref="FieldTreeMode.Build"/>).</summary>
    internal const ushort StampTreeBit = 1;

    /// <summary>
    /// The stamp of the parse of this packet instance that is current: bit 0 is <see cref="StampTreeBit"/>, bits 1 to
    /// 15 count the
    /// parses (starting at 0, incremented, wrapping, by every successful recycle). A <see cref="Field"/> handle copies
    /// the stamp at
    /// its creation, so a handle kept across a recycle no longer matches and is refused instead of reading the slot of
    /// the new
    /// parse.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why the tree bit is in it:</b> the hot read of a handle must know two things, "the handle is of this parse"
    /// and "this
    /// packet has a field tree". One stamp answers both with one load and one compare: a handle whose copy equals the
    /// packet's stamp
    /// and has the tree bit set needs no further check. Rejected: two separate checks per access (a measured cost of 1
    /// to 3 % on
    /// the tree-walking exporters).
    /// </para>
    /// <para>
    /// Written only by the constructor and by <see cref="PrepareForReuse"/> on the thread that recycles (the packet
    /// writer excludes
    /// every reader that could still use an old handle); read by every <see cref="Field"/> member. A plain field is
    /// enough: a
    /// handle that races with a recycle is a misuse of the recycle contract that no ordering can make safe. Residual
    /// risk: a handle
    /// kept across exactly a multiple of 32 768 recycles matches again.
    /// </para>
    /// </remarks>
    internal ushort ParseStamp { get; private set; }

    /// <summary>The number of recycles so far, modulo 32 768 (the part of <see cref="ParseStamp"/> above the tree
    /// bit).</summary>
    private ushort _ParseCount;

    /// <summary>Recomputes <see cref="ParseStamp"/> from <see cref="_ParseCount"/> and the tree mode; call after either
    /// changed.</summary>
    private void _UpdateParseStamp()
        => ParseStamp = unchecked((ushort)((_ParseCount << 1) | (_HasFieldTree ? StampTreeBit : 0)));

    /// <summary>
    /// The id under which the stack counted this parse; dense per stack, starting at 0, reused by a recycle.
    /// </summary>
    public PacketId Id { get; private set; }

    /// <summary>
    /// The capture time of the frame, copied from <see cref="Frame"/> when the packet was parsed or recycled, so a
    /// reader
    /// does not need to touch the frame.
    /// </summary>
    public Timestamp Timestamp { get; private set; }

    /// <summary>
    /// The protocol stack that owns this packet. Rebound by a recycling parse onto a stack of the same frame registry
    /// (a
    /// restart of a session replaces the stack); never changes while the packet is read, because a recycle needs
    /// exclusive
    /// access to the packet.
    /// </summary>
    public Stack Stack { get; private set; }

    /// <summary>
    /// The captured frame this packet was parsed from. Its bytes are buffer 0 of the packet (see
    /// <see cref="Buffer(int)"/>).
    /// Replaced by a recycle.
    /// </summary>
    public Frame Frame { get; private set; }

    /// <summary>
    /// The source of the frame's capture interface, derived through the stack's <see cref="FrameInterfaceRegistry"/>
    /// when
    /// the packet was parsed or recycled. <see cref="FrameSourceId.Invalid"/> when the frame has no valid interface id
    /// or the
    /// registry does not know it.
    /// </summary>
    public FrameSourceId FrameSourceId { get; private set; }

    /// <summary>
    /// Whether the parse of this packet is finished and sealed. A sealed packet is safe for concurrent reads; a recycle
    /// resets it to <see langword="false"/> until the next parse seals it.
    /// </summary>
    public bool IsFinalized
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _Finalized != 0;
    }

    /// <summary>False when this packet was parsed with <see cref="FieldTreeMode.Skip"/>.</summary>
    public bool HasFieldTree => _HasFieldTree;

    /// <summary>
    /// How many packet-level errors the parse (and any later lazy materialization) of this packet recorded. Counts also
    /// when
    /// the parse kept no field tree (<see cref="FieldTreeMode.Skip"/>) or the stack has no <c>packet.error</c> field,
    /// where the
    /// error text itself is not stored. Zero means no dissector, observer, or populator failed. Thread-safe (one
    /// volatile read).
    /// </summary>
    public int ErrorCount => Volatile.Read(ref _ErrorCount);

    /// <summary>
    /// Protocol override for dispatch. When valid, PacketProtocol dispatches here
    /// instead of to <see cref="Stack.FrameProtocolId"/>.
    /// </summary>
    internal ProtocolId FirstProtocolOverride { get; set; } = ProtocolId.Invalid;

    #endregion

    #region Packet info text

    /// <summary>
    /// Storage index of the <c>packet.info</c> field once <see cref="Protocols.PacketProtocol"/> appended it;
    /// <see cref="FieldBody.NullIndex"/> before that and in Skip mode. Cold parse-only state.
    /// </summary>
    private ushort _InfoFieldIndex = FieldBody.NullIndex;

    /// <summary>
    /// The packet info/summary string.
    /// <para>
    /// When <see cref="Protocols.PacketProtocol"/> has finished parsing, reads from the
    /// <c>packet.info</c> field whose value is a boxed <see cref="LazyString"/> —
    /// the summary string is evaluated and cached in-heap on first access.
    /// Before the field exists (during Parse) falls back to the side-channel
    /// <see cref="InfoLazy"/> LazyString directly.
    /// </para>
    /// <para>
    /// Does not throw for a faulty formatter: a summary whose formatter threw reads as
    /// <see cref="LazyString.FormatFailedText"/>.
    /// </para>
    /// </summary>
    public string Info
    {
        get
        {
            if (_InfoFieldIndex != FieldBody.NullIndex)
            {
                // Read from the packet.info field. The boxed LazyString stored in
                // FieldValueData is accessed via Unsafe.Unbox so the CAS-based caching
                // persists to the heap-resident struct on first call.
                FieldValueData data = GetFieldRef(_InfoFieldIndex).Value.Data;
                if (data.TryGetAsString(out string infoStr))
                {
                    return infoStr;
                }
            }
            return InfoLazy.AsString;
        }
    }

    /// <summary>
    /// Reads the packet info/summary like <see cref="Info"/>, and reports a fault of its formatter instead of hiding it
    /// behind
    /// <see cref="LazyString.FormatFailedText"/>: the form for a reader (an exporter) that skips or refuses a packet
    /// whose text
    /// failed.
    /// </summary>
    /// <param name="info">
    /// The summary; <see cref="LazyString.FormatFailedText"/> when the formatter threw; the empty string when the
    /// packet has none.
    /// </param>
    /// <param name="error">The fault when the formatter threw, now or in an earlier read; default otherwise.</param>
    /// <returns><see langword="true"/> when the summary was obtained; <see langword="false"/> when its formatter
    /// threw.</returns>
    /// <remarks>Thread safety and cost as <see cref="Info"/>.</remarks>
    public bool TryGetInfo(out string info, out LazyStringError error)
    {
        if (_InfoFieldIndex != FieldBody.NullIndex)
        {
            FieldValueData data = GetFieldRef(_InfoFieldIndex).Value.Data;
            if (data.TryGetAsString(out info, out error))
            {
                return true;
            }

            // The field holds a deferred string that failed: report it. A field of another type is not the summary;
            // fall back.
            if (error.Code != LazyStringErrorCode.None)
            {
                return false;
            }
        }

        return InfoLazy.TryGetString(out info, out error);
    }

    /// <summary>
    /// The raw <see cref="LazyString"/> set by sub-protocols during parsing.
    /// Read by <see cref="Protocols.PacketProtocol"/> to create the <c>packet.info</c> field
    /// value (boxed <see cref="LazyString"/>) without evaluating the factory.
    /// </summary>
    internal LazyString InfoLazy { get; set; }

    /// <summary>
    /// Records the storage index of the <c>packet.info</c> FieldBody.
    /// Called by <see cref="Protocols.PacketProtocol"/> after the field is appended so that
    /// subsequent reads of <see cref="Info"/> go through the field's
    /// <see cref="LazyString"/> for in-heap cached lazy evaluation. Ignored in Skip mode, where no field is stored.
    /// </summary>
    /// <param name="index">Storage index of the appended <c>packet.info</c> field.</param>
    internal void SetInfoFieldIndex(ushort index)
    {
        if (!_HasFieldTree)
        {
            return;
        }

        _InfoFieldIndex = index;
    }

    /// <summary>
    /// Sets the packet info/summary string. Once <c>packet.info</c> was appended, <see cref="Info"/> reads that field
    /// and
    /// a later change of this string is not seen.
    /// </summary>
    /// <param name="info">The deferred summary text; evaluated on first read of <see cref="Info"/>.</param>
    internal void SetInfo(LazyString info)
    {
        _RequireMutableInfo();
        InfoLazy = info;
    }

    /// <summary>Appends to the packet info/summary string. Same timing as <see cref="SetInfo"/>.</summary>
    /// <param name="suffix">The deferred text to add after the current summary.</param>
    internal void AppendToInfo(LazyString suffix)
    {
        _RequireMutableInfo();
        InfoLazy = InfoLazy.Append(suffix);
    }

    /// <summary>Prepends to the packet info/summary string. Same timing as <see cref="SetInfo"/>.</summary>
    /// <param name="prefix">The deferred text to add before the current summary.</param>
    internal void PrependToInfo(LazyString prefix)
    {
        _RequireMutableInfo();
        InfoLazy = prefix.Append(InfoLazy);
    }

    private void _RequireMutableInfo()
    {
        if (_Finalized != 0)
        {
            throw new InvalidOperationException("Packet info can only be changed during the parse.");
        }
    }

    #endregion

    #region Seal

    /// <summary>
    /// Seals the packet, publishing all parsing results for concurrent readers.
    /// After this call, the packet is safe for concurrent reads from multiple threads.
    /// <para>
    /// There is no unused capacity to trim: the chunks are slab slices that a recycle reuses
    /// (<see cref="FieldStorage.ResetForReuse"/>).
    /// </para>
    /// </summary>
    /// <remarks>Idempotent: a sealed packet is left as it is. Parse-thread only; the seal is the publication point for
    /// readers.</remarks>
    internal void Seal()
    {
        if (_Finalized != 0)
        {
            return;
        }

        // The tree as sealed: after Seal, an append under one of these parents is allowed only for the thread that
        // claimed it
        // (see _InsertField). Written before the release store below, so every thread that sees the seal sees this
        // count.
        _SealedFieldCount = _FieldCount;

        // Release fence via Volatile.Write: ensures all stores from parsing are
        // globally visible before any reader observes _Finalized == 1.
        // On x86-64 this is a plain store (TSO provides release ordering natively).
        // On ARM64 this emits STLR (store-release) — no expensive DSB/DMB barrier.
        _Finalized = 1;

        // A reader or recycler can acquire the writer only after it can see the sealed parse.
        Volatile.Write(ref _Writer, 0);
    }

    #endregion

    #region Parse entry points

    // Internal parse pipeline

    /// <summary>
    /// Dispatches to the stack's packet protocol and writes all parsed fields into
    /// <paramref name="packet"/>. An optional <paramref name="context"/> activates
    /// index recording for indexed parses.
    /// </summary>
    /// <param name="packet">The packet that receives the fields; not sealed yet.</param>
    /// <param name="frame">The frame whose bytes are parsed.</param>
    /// <param name="context">The context prepared for this packet, including its stack, replay status and optional
    /// index.</param>
    private static void _ParseFrameInternal(Packet packet, in Frame frame, in ParseContext context)
    {
        ProtocolId packetProtocolId = packet.Stack.PacketProtocolId;
        if (!packetProtocolId.IsValid)
        {
            return;
        }

        MutField rootField = packet.RootFieldMut();
        ParseResult result = packet.Stack.CallProtocol(packetProtocolId, in rootField, frame.Data, in context);
        if (result.TryGetError(out ParseError error))
        {
            packet.SetError(error.ToString());
        }
    }

    /// <summary>
    /// Text recorded in <c>packet.error</c> for a caught exception: the message, or the message, a newline, and the
    /// stack trace when <paramref name="includeStackTrace"/> is set and the runtime provides one. One policy for every
    /// catch boundary (parse, main dispatch in <see cref="Protocols.PacketProtocol"/>, post-parser, observer, lazy
    /// populator), so the same exception yields the same text wherever it is caught.
    /// </summary>
    /// <param name="ex">The caught exception.</param>
    /// <param name="includeStackTrace">Whether to append the stack trace (a stack setting, see
    /// <c>Stack.IncludeExceptionStackTrace</c>).</param>
    /// <returns>The text for the <c>packet.error</c> field.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static string BuildCaughtExceptionText(Exception ex, bool includeStackTrace)
    {
        if (!includeStackTrace || ex.StackTrace is null)
        {
            return ex.Message;
        }

        // One concatenation, one result string. This is an error path (a protocol threw), not a hot path, so the plain
        // string.Concat is the right trade-off: one allocation of exactly the result size. Rejected: formatting through
        // a
        // scratch buffer, which needs a multi-megabyte array for the largest value.
        return string.Concat(ex.Message, "\n", ex.StackTrace);
    }

    // Shared lifecycle helpers

    /// <summary>
    /// Runs parse inside a protocol-exception guard, optionally writes <paramref name="index"/>
    /// and records into <paramref name="cache"/>, then seals the packet. Any protocol exception
    /// is recorded as a field-level error rather than propagating to the caller.
    /// Replays do not write the cache unless <paramref name="recordOnReplay"/> is true (Session PullFill).
    /// </summary>
    /// <param name="packet">The packet to parse into; a fresh or recycled one, not sealed yet.</param>
    /// <param name="frame">The frame to parse.</param>
    /// <param name="index">The packet index to write; <see langword="null"/> for no indexing. Never written by a
    /// replay.</param>
    /// <param name="cache">The value cache to record into; <see langword="null"/> for no recording. Must belong to the
    /// packet's stack.</param>
    /// <param name="recordOnReplay">Whether a replay (a later parse of an already parsed id) records into
    /// <paramref name="cache"/>.</param>
    /// <param name="observers">The observers of this parse; cleared from the packet before the packet is
    /// sealed.</param>
    /// <exception cref="ArgumentException"><paramref name="cache"/> belongs to another stack than the
    /// packet.</exception>
    /// <exception cref="InvalidOperationException">The packet's stack refused the id (an id jump); the packet is sealed
    /// first.</exception>
    private static void _ParseAndSeal(
        Packet packet,
        in Frame frame,
        PacketIndex? index,
        ValueCache? cache,
        bool recordOnReplay,
        ReadOnlyMemory<ParseObserver> observers)
    {
        // TryParse already rejected a cache whose stack differs. This throw remains for an
        // internal caller that bypassed TryParse. It is a broken invariant, not a per-frame miss.
        if (cache is not null && !ReferenceEquals(cache.Stack, packet.Stack))
        {
            throw new ArgumentException("ValueCache stack does not match packet stack.", nameof(cache));
        }

        ParseObserver[] stackObservers = packet.Stack.GetFieldObserversSnapshot();
        ReadOnlyMemory<ParseObserver> effectiveObservers = stackObservers.Length == 0
            ? observers
            : observers.IsEmpty
                ? stackObservers
                : packet._CombineObservers(observers.Span, stackObservers);

        packet._Observers = effectiveObservers;
        packet._ObserverFailed = false;
        packet._ObserversBegun = 0;
        packet._ObserversWantDisplayText = _AnyDisplayText(effectiveObservers.Span);
        bool replay = false;
        bool indexing = false;
        try
        {
            // Jump is a caller contract violation, not a parser bug, and must reach the caller.
            // Stay inside the Seal finally so a throw after PrepareForReuse cannot stick
            // the writer claimed with _Finalized still 0.
            replay = packet.Stack.ObserveParse(packet.Id);

            // Replays never write the index, including when the first parse did not use one.
            indexing = !replay && index is not null && index.TryBeginPacket(packet.Id.Value);
            if (indexing)
            {
                packet._ActiveIndex = index;
                // The synthetic root has no append call; record its index group eagerly so root queries never miss.
                IndexGroupId rootGroup = packet.Stack.GetFieldIndexGroup(packet.Stack.RootFieldId);
                if (rootGroup.IsValid)
                {
                    index!.RecordGroupPresence(rootGroup);
                }
            }
            bool recording = cache is not null && (!replay || recordOnReplay);
            if (recording)
            {
                packet._ActiveValueCache = cache;
            }

            // Most parses have no consumers. A single flag skips notification after committing each field.
            packet._HasParseHooks = recording || !effectiveObservers.IsEmpty;

            // indexing implies a non-null index; the null test lets the compiler see it.
            ParseContext context = indexing && index is not null
                ? new ParseContext(index, packet.Stack, skipFieldTree: !packet.HasFieldTree, isReplay: replay)
                : new ParseContext(packet.Stack, skipFieldTree: !packet.HasFieldTree, isReplay: replay);

            // True once the completed parse recorded its deferred texts; the end calls may keep more (see the finally).
            bool recordedTexts = false;
            try
            {
                if (recording)
                {
                    cache!.NotePacket(packet.Id.Value, packet.Timestamp
                        .AsNanos); // Invariant: recording is true only when cache is non-null.
                    if (cache.RecordsRootPresence)
                    {
                        // The synthetic root has no append hook. Record its presence before any children, in Build and
                        // Skip.
                        FieldValue rootValue = default;
                        LazyString rootText = default;
                        cache.Record(packet.Id.Value, packet.Timestamp.AsNanos, packet.Stack.RootFieldId, in rootValue,
                            in rootText);
                    }
                }

                packet._BeginObservers();
                if (!packet._ObserverFailed)
                {
                    _ParseFrameInternal(packet, in frame, in context);
                }

                if (packet._ActiveValueCache is { } activeCache)
                {
                    activeCache.EnsureMaterialized(packet);
                    packet._RecordDeferredCacheTexts(activeCache);
                    recordedTexts = true;
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) // Error policy: see MaterializeLazyField.
            {
                packet._ObserverFailed = true;
                packet.RecordCaughtError(0, BuildCaughtExceptionText(ex, packet.Stack.IncludeExceptionStackTrace));
                if (indexing)
                {
                    index!.RollbackCurrentPacket(); // Invariant: indexing is true only when index is not null.
                }
            }
            finally
            {
                try
                {
                    // End calls first: the cache is still attached, so a failing end call is recorded where an OnField
                    // failure
                    // would be. _BeginObservers runs inside this try, so every begun observer passes through here;
                    // observers may
                    // still read the packet (cursor) and evaluate deferred texts while it is private to the parse
                    // thread.
                    packet._EndObservers();

                    // An end call that expanded lazy fields may have kept new texts for the cache; record them like the
                    // others.
                    // Only after a completed parse: a failed parse records no deferred texts (see the outer finally).
                    if (recordedTexts && packet._ActiveValueCache is { } remainingCache)
                    {
                        packet._RecordDeferredCacheTexts(remainingCache);
                    }
                }
                finally
                {
                    // Invariant: the cache is detached, the index packet is ended, and the first parse is completed on
                    // every
                    // path, also if an end call let an unexpected exception through; the next parse of the stack relies
                    // on it.
                    packet._ActiveValueCache = null;
                    packet._ActiveIndex = null;
                    if (indexing)
                    {
                        index!.EndPacket(); // Invariant: indexing is true only when index is not null.
                    }

                    if (!replay)
                    {
                        packet.Stack.CompleteFirstParse(packet.Id);
                    }
                }
            }
        }
        finally
        {
            packet._Observers = default;
            packet._ClearCombinedObservers();
            packet._ObserverFailed = false;
            packet._ObserversBegun = 0;
            packet._ObserversWantDisplayText = false;
            // A parse that failed (its catch above ran) records none of the texts it kept for the cache: its packet is
            // an error
            // packet and the texts may be incomplete. Its values were recorded at append. Clearing also drops the kept
            // copies, so
            // a recycled packet does not retain their deferred objects.
            packet._DeferredCacheTexts?.Clear();
            packet._HasParseHooks = false;
            packet.Seal();
        }
    }

    /// <summary>
    /// Rejects a null observer before the packet is constructed or recycled.
    /// <see cref="FieldWatch.None"/> is a legal watch and is not this check.
    /// </summary>
    /// <param name="options">The parse options whose observer entries are checked.</param>
    /// <exception cref="ArgumentException">An entry of <see cref="ParseOptions.Observers"/> has a null
    /// observer.</exception>
    private static void _ThrowIfNullObserver(in ParseOptions options)
    {
        ReadOnlySpan<ParseObserver> observers = options.Observers.Span;
        for (int i = 0; i < observers.Length; i++)
        {
            if (observers[i].Observer is null)
            {
                throw new ArgumentException("A parse observer entry must have an observer.", nameof(options));
            }
        }
    }

    /// <summary>
    /// Checks the preconditions shared by both <c>TryParse</c> overloads and reports the first violation as a
    /// <see cref="ParseFailure"/> code. Expected failures are codes, not exceptions, so a recycle loop over bad input
    /// pays no exception cost. Every check runs before any packet is created or mutated.
    /// </summary>
    /// <param name="stack">The stack of the parse.</param>
    /// <param name="frame">The frame to parse.</param>
    /// <param name="options">The parse options; the field tree mode, cache, and index are checked.</param>
    /// <param name="failure">The first violation; <see cref="ParseFailure.None"/> when the method returns
    /// <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when no precondition is violated.</returns>
    private static bool _TryValidateCommon(
        Stack stack,
        Frame frame,
        in ParseOptions options,
        out ParseFailure failure)
    {
        if (!frame.IsValid)
        {
            failure = ParseFailure.InvalidFrame;
            return false;
        }

        if (!ReferenceEquals(frame.Registry, stack.FrameInterfaceRegistry))
        {
            failure = ParseFailure.RegistryMismatch;
            return false;
        }

        if (options.FieldTree is not FieldTreeMode.Build and not FieldTreeMode.Skip)
        {
            failure = ParseFailure.InvalidFieldTree;
            return false;
        }

        if (options.Cache is not null && !ReferenceEquals(options.Cache.Stack, stack))
        {
            failure = ParseFailure.CacheStackMismatch;
            return false;
        }

        if (options.Index is not null && !ReferenceEquals(options.Index.Stack, stack))
        {
            failure = ParseFailure.IndexStackMismatch;
            return false;
        }

        failure = ParseFailure.None;
        return true;
    }

    /// <summary>
    /// Copies the optional first-protocol choice onto the packet. A recycle already reset the override, so a missing
    /// option leaves the stack default in place.
    /// </summary>
    /// <param name="packet">The packet to configure; fresh or recycled (its override is reset already).</param>
    /// <param name="options">The parse options; <see cref="ParseOptions.FirstProtocol"/> is copied when set.</param>
    private static void _ApplyFirstProtocol(Packet packet, in ParseOptions options)
    {
        if (options.FirstProtocol is ProtocolId protocol)
        {
            packet.FirstProtocolOverride = protocol;
        }
    }

    /// <summary>
    /// Parses <paramref name="frame"/> into a new packet.
    /// A null <paramref name="stack"/> throws <see cref="ArgumentNullException"/> because the stack
    /// is a missing dependency, not a per-frame failure. The caller guarantees a stack instance.
    /// An invalid frame, an invalid packet id, a registry mismatch, a bad cache or index, and an
    /// id jump return false and do not throw. A dissector error or an observer exception is counted in
    /// <see cref="ErrorCount"/> and, when the parse keeps a tree, stored as a <c>packet.error</c> field; this method
    /// still
    /// returns true, because the parse ran. <see cref="OutOfMemoryException"/> is never contained; it propagates to the
    /// caller after the packet was sealed.
    /// Thread-safety: see the parse concurrency remarks on <see cref="Packet"/>; a fresh id must be parsed in order.
    /// </summary>
    /// <param name="id">Packet id. Must be valid and not jump past the stack's next first-parse id.</param>
    /// <param name="stack">The protocol stack that owns the packet.</param>
    /// <param name="frame">The captured frame. Its registry must be the stack's frame-interface registry.</param>
    /// <param name="options">Field tree mode, cache, index, first protocol, and observers for this parse.</param>
    /// <param name="packet">The sealed packet on success; null when the method returns false.</param>
    /// <param name="failure">Why nothing was parsed; <see cref="ParseFailure.None"/> on success.</param>
    /// <returns><see langword="true"/> when the frame was parsed; <see langword="false"/> with
    /// <paramref name="failure"/> set otherwise.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stack"/> is null.</exception>
    /// <exception cref="ArgumentException">An entry of <see cref="ParseOptions.Observers"/> has a null
    /// observer.</exception>
    public static bool TryParse(
        PacketId id,
        Stack stack,
        Frame frame,
        in ParseOptions options,
        [NotNullWhen(true)] out Packet? packet,
        out ParseFailure failure)
    {
        ArgumentNullException.ThrowIfNull(stack);
        _ThrowIfNullObserver(in options);
        packet = null;
        if (!id.IsValid)
        {
            failure = ParseFailure.InvalidPacketId;
            return false;
        }

        if (!_TryValidateCommon(stack, frame, in options, out failure))
        {
            return false;
        }

        if (stack.WouldJump(id))
        {
            failure = ParseFailure.ParseIdGap;
            return false;
        }

        Packet created = new(id, stack, frame, options.FieldTree);
        _ApplyFirstProtocol(created, in options);
        _ParseAndSeal(created, in frame, options.Index, options.Cache, options.RecordOnReplay, options.Observers);
        packet = created;
        failure = ParseFailure.None;
        return true;
    }

    /// <summary>
    /// Parses <paramref name="frame"/> into <paramref name="recycle"/>.
    /// On false, <paramref name="recycle"/> is unchanged when it was non-null.
    /// A null recycle returns <see cref="ParseFailure.NullRecycle"/> and does not throw.
    /// See <see cref="TryParse(PacketId, Stack, Frame, in ParseOptions, out Packet?, out ParseFailure)"/>
    /// for the null-stack rule.
    /// The recycle packet must be sealed and exclusively owned by the calling thread; see the recycling remarks on
    /// <see cref="Packet"/>. A failed recycle (for example a gate held by a materializer) leaves the packet untouched.
    /// Error reporting follows the first overload: <see cref="ErrorCount"/> restarts at zero for this parse, and
    /// <see cref="OutOfMemoryException"/> is never contained.
    /// </summary>
    /// <param name="recycle">
    /// A sealed packet whose storage is reused for this parse. It may belong to another stack as long as that stack
    /// uses the
    /// same <see cref="FrameInterfaceRegistry"/> as <paramref name="stack"/>; it is then rebound to
    /// <paramref name="stack"/>
    /// (see <see cref="Stack"/>). A packet of a stack with another registry is refused with
    /// <see cref="ParseFailure.StackMismatch"/>.
    /// </param>
    /// <param name="id">Packet id. Must be valid and not jump past the stack's next first-parse id.</param>
    /// <param name="stack">The protocol stack of this parse; the packet belongs to it afterwards.</param>
    /// <param name="frame">The captured frame. Its registry must be the stack's frame-interface registry.</param>
    /// <param name="options">Field tree mode, cache, index, first protocol, and observers for this parse.</param>
    /// <param name="failure">Why nothing was parsed; <see cref="ParseFailure.None"/> on success.</param>
    /// <returns><see langword="true"/> when the frame was parsed into <paramref name="recycle"/>; otherwise
    /// <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stack"/> is null.</exception>
    /// <exception cref="ArgumentException">An entry of <see cref="ParseOptions.Observers"/> has a null
    /// observer.</exception>
    public static bool TryParse(
        Packet recycle,
        PacketId id,
        Stack stack,
        Frame frame,
        in ParseOptions options,
        out ParseFailure failure)
    {
        ArgumentNullException.ThrowIfNull(stack);
        _ThrowIfNullObserver(in options);
        if (recycle is null)
        {
            failure = ParseFailure.NullRecycle;
            return false;
        }

        // The recycle packet may belong to another stack as long as that stack uses the same frame registry (a session
        // restart
        // replaces the stack and keeps the registry): PrepareForReuse rebinds the packet then. A stack of another
        // registry is
        // refused here, first and cheaply, so the answer for a packet of a
        // foreign registry does not depend on the id or the frame. Why by registry and not by instance: ids and the
        // interface
        // ids inside a frame are registry-relative, so the registry is the real compatibility boundary.
        if (!ReferenceEquals(recycle.Stack, stack)
            && !ReferenceEquals(recycle.Stack.FrameInterfaceRegistry, stack.FrameInterfaceRegistry))
        {
            failure = ParseFailure.StackMismatch;
            return false;
        }

        if (!id.IsValid)
        {
            failure = ParseFailure.InvalidPacketId;
            return false;
        }

        if (!_TryValidateCommon(stack, frame, in options, out failure))
        {
            return false;
        }

        if (stack.WouldJump(id))
        {
            failure = ParseFailure.ParseIdGap;
            return false;
        }

        RecycleError? prepared = recycle.PrepareForReuse(id, stack, frame, options.FieldTree);
        if (prepared is RecycleError recycleError)
        {
            failure = recycleError switch
            {
                RecycleError.NotFinalized => ParseFailure.NotFinalized,
                RecycleError.MaterializerActive => ParseFailure.MaterializerActive,
                RecycleError.RegistryMismatch => ParseFailure.RegistryMismatch,
                RecycleError.StackMismatch => ParseFailure.StackMismatch,

                // Invariant: PrepareForReuse returns only the four values above; a new value needs its own
                // ParseFailure.
                _ => throw new UnreachableException(Invariant($"Unmapped recycle error {recycleError}.")),
            };
            return false;
        }

        _ApplyFirstProtocol(recycle, in options);
        _ParseAndSeal(recycle, in frame, options.Index, options.Cache, options.RecordOnReplay, options.Observers);
        failure = ParseFailure.None;
        return true;
    }

    #endregion
}
