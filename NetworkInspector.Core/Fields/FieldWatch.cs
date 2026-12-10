// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Fields;

/// <summary>
/// Which produced fields an observer receives.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="None"/> is the default. It accepts nothing and does not expand a deferred group.
/// <see cref="All"/> is explicit and expands every deferred group.
/// Build a watch once and reuse it. <see cref="Only(IStack, FieldId)"/> does not run per frame.
/// </para>
/// <para>
/// <see cref="SpanLimit"/> is 16. It is a constant on this type, not a setting. A source change
/// is what moves it. One id is one integer. Two through 16 ids are copied once and scanned.
/// More than 16 ids build a bitset whose word count is <c>(stack.FieldCount + 63) / 64</c>, so
/// the allocation is bounded by the stack the caller already built, not by a raw field id.
/// </para>
/// <para>
/// <b>Why three shapes:</b> <see cref="Accepts"/> runs on the parse path for every produced field, so the common cases
/// avoid any
/// lookup structure. One id is a single integer compare. A handful of ids is a linear scan over a small contiguous
/// array (no hashing,
/// no extra indirection). Only a large set pays for a bitset, which makes the test one shift and one mask. The value
/// cache
/// uses the same "scan up to 16, otherwise bitset" cut-off for its recorded field ids. Watches are built once and
/// reused
/// because the factories allocate (the id copy and the bitset); testing a field against a watch allocates nothing.
/// </para>
/// <para>
/// <b>Deferred groups:</b> a watch also decides whether a deferred (lazily populated) container is expanded during the
/// parse
/// (internal <c>Expands</c>). Expanding costs parse time, so only a watch that can actually receive a child of the
/// container
/// triggers it; <see cref="None"/> never does and <see cref="All"/> always does.
/// </para>
/// <para>
/// <b>Trust boundary:</b> field ids are validated against the issuing stack when the watch is built (callers pass ids
/// from
/// their own code or from user input such as a filter expression). <see cref="Accepts"/> still bounds-checks the bitset
/// word,
/// because a watch tested with an id from a stack with more fields must answer "no" instead of reading out of range. A
/// watch
/// is only meaningful for the stack it was built from; the same ids on another stack name other fields.
/// </para>
/// <para><b>Thread-safety:</b> immutable after construction. Safe to share across threads.</para>
/// </remarks>
public readonly struct FieldWatch : IEquatable<FieldWatch>
{
    #region Configuration and state

    /// <summary>
    /// Ids at or below this count are scanned as a span. Above it, membership is a bitset.
    /// Constant, not a setting.
    /// </summary>
    public const int SpanLimit = 16;

    /// <summary>Representation of a watch. Chosen once by the factory so <see cref="Accepts"/> only switches on
    /// it.</summary>
    private enum WatchKind : byte
    {
        /// <summary>Accepts nothing; the default struct.</summary>
        None = 0,

        /// <summary>Accepts every field.</summary>
        All = 1,

        /// <summary>Accepts one id, kept in <c>_One</c>.</summary>
        One = 2,

        /// <summary>Accepts the ids of <c>_Ids</c> (at most <see cref="SpanLimit"/>), found by a linear scan.</summary>
        Span = 3,

        /// <summary>Accepts the ids of <c>_Ids</c> (more than <see cref="SpanLimit"/>), found by a bit test in
        /// <c>_Bits</c>.</summary>
        Bitset = 4,
    }

    /// <summary>
    /// The representation of this watch. Only the members that belong to it are populated; the default struct is the
    /// None watch
    /// (kind 0, all null). The arrays are never mutated after construction, which is what makes sharing a watch across
    /// threads safe.
    /// </summary>
    private readonly WatchKind _Kind;

    /// <summary>The id of a One watch.</summary>
    private readonly int _One;

    /// <summary>The id copy for Span and Bitset (Bitset keeps it for <see cref="Equals(FieldWatch)"/> and
    /// <c>Expands</c>).</summary>
    private readonly FieldId[]? _Ids;

    /// <summary>The membership bitset of a Bitset watch, one bit per field id.</summary>
    private readonly ulong[]? _Bits;

    /// <summary>
    /// Precomputed O(1) lazy-container expansion bitset (one bit per stack field id). Null for <see cref="None"/> and
    /// <see cref="All"/>; never mutated after construction so sharing a watch across threads stays safe.
    /// </summary>
    private readonly ulong[]? _ExpandBits;

    /// <summary>Whether this watch was created by <see cref="ForExtraction"/> rather than
    /// <see cref="Only(IStack, FieldId)"/>.</summary>
    private readonly bool _IsExtraction;

    /// <summary>Whether extraction requested Core's callback-failure field, which any producer may emit.</summary>
    private readonly bool _WantsError;

    /// <summary>Creates a watch of one representation; only the arguments that belong to <paramref name="kind"/> are
    /// non-null.</summary>
    /// <param name="kind">The representation.</param>
    /// <param name="one">The id of a One watch; 0 for the other kinds.</param>
    /// <param name="ids">The id copy for Span and Bitset; null for the other kinds.</param>
    /// <param name="bits">The membership bitset of a Bitset watch; null for the other kinds.</param>
    /// <param name="expandBits">Precomputed lazy-container expansion bitset; null for None and All.</param>
    /// <param name="isExtraction">Whether the watch was created by <see cref="ForExtraction"/>.</param>
    /// <param name="wantsError">Whether callback failure diagnostics are requested.</param>
    private FieldWatch(WatchKind kind, int one, FieldId[]? ids, ulong[]? bits, ulong[]? expandBits = null,
        bool isExtraction = false, bool wantsError = false)
    {
        _Kind = kind;
        _One = one;
        _Ids = ids;
        _Bits = bits;
        _ExpandBits = expandBits;
        _IsExtraction = isExtraction;
        _WantsError = wantsError;
    }

    #endregion

    #region Creating a watch

    /// <summary>Accepts nothing. Does not expand a deferred group. This is <c>default(FieldWatch)</c>.</summary>
    public static FieldWatch None => default;

    /// <summary>Accepts every produced field and expands every deferred group. Expanding every group is the expensive
    /// choice.</summary>
    public static FieldWatch All { get; } = new(WatchKind.All, 0, null, null);

    /// <summary>Accepts one field the stack assigned.</summary>
    /// <param name="stack">Stack that assigned <paramref name="fieldId"/>. Null is rejected.</param>
    /// <param name="fieldId">A field id in <c>0 .. stack.FieldCount - 1</c>.</param>
    /// <returns>A watch of the one-id shape with a precomputed lazy-container expansion bitset.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stack"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="fieldId"/> is invalid or was not assigned by
    /// <paramref name="stack"/>.</exception>
    public static FieldWatch Only(IStack stack, FieldId fieldId)
    {
        ArgumentNullException.ThrowIfNull(stack);
        _Reject(stack, fieldId);
        ReadOnlySpan<FieldId> single = [fieldId];
        ulong[] expandBits = _BuildOnlyExpandBits(stack, single);
        return new FieldWatch(WatchKind.One, fieldId.Value, null, null, expandBits);
    }

    /// <summary>Accepts each listed field. An empty list is rejected.</summary>
    /// <param name="stack">Stack that assigned every id. Null is rejected.</param>
    /// <param name="fieldIds">One or more field ids. Copied once.</param>
    /// <returns>A watch of the one-id shape for one id, the scan shape for up to <see cref="SpanLimit"/> ids, otherwise
    /// the bitset shape.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stack"/> is null.</exception>
    /// <exception cref="ArgumentException">The list is empty, or any id is invalid or was not assigned by
    /// <paramref name="stack"/>.</exception>
    public static FieldWatch Only(IStack stack, params ReadOnlySpan<FieldId> fieldIds)
    {
        ArgumentNullException.ThrowIfNull(stack);

        // An empty list is rejected rather than treated as None: an empty watch would silently deliver nothing, which
        // hides a caller bug. Callers who want "nothing" use FieldWatch.None.
        if (fieldIds.Length == 0)
        {
            throw new ArgumentException("A field watch needs at least one field id.", nameof(fieldIds));
        }

        // One id takes the One shape.
        if (fieldIds.Length == 1)
        {
            return Only(stack, fieldIds[0]);
        }

        // Validate every id against the stack while copying. The input is a span the caller may reuse or mutate after
        // this call, so the watch keeps its own copy; the watch must never alias caller memory.
        FieldId[] copy = new FieldId[fieldIds.Length];
        for (int i = 0; i < fieldIds.Length; i++)
        {
            _Reject(stack, fieldIds[i]);
            copy[i] = fieldIds[i];
        }

        ulong[] expandBits = _BuildOnlyExpandBits(stack, copy);

        // Small set: scan the copy. Duplicate ids are harmless (they only repeat a comparison).
        if (fieldIds.Length <= SpanLimit)
        {
            return new FieldWatch(WatchKind.Span, 0, copy, null, expandBits);
        }

        // Large set: one bit per field id of the stack, rounded up to whole 64-bit words. The size depends on
        // stack.FieldCount (a trusted, already-built stack), never on the largest requested id, so a hostile id cannot
        // force a huge allocation: ids at or above FieldCount were rejected above.
        int words = (stack.FieldCount + 63) / 64;
        ulong[] bits = new ulong[words];
        for (int i = 0; i < copy.Length; i++)
        {
            int value = copy[i].Value;
            bits[value >> 6] |= 1UL << (value & 63);
        }

        return new FieldWatch(WatchKind.Bitset, 0, copy, bits, expandBits);
    }

    /// <summary>
    /// Accepts strictly the listed fields while expanding every deferred container that may produce a listed field in a
    /// parse without field tree (never delivering unrelated sibling fields of the same protocol).
    /// <para>
    /// Precomputes an O(1) lazy-container expansion bitset covering watched containers, shared-group containers,
    /// declared-group containers whose produced groups intersect a requested field's index group, protocol-local
    /// containers of owning protocols, open/undeclared extension containers, and all containers when
    /// <c>packet.error</c> is requested, while leaving disjoint declared-group containers—even within the same
    /// protocol—and disjoint protocol-local containers closed.
    /// </para>
    /// <para>Built once: allocates the id copy (for more than one id) and expansion bitset.</para>
    /// </summary>
    /// <param name="stack">Stack that assigned every id.</param>
    /// <param name="fieldIds">One or more field ids of <paramref name="stack"/>.</param>
    /// <returns>A watch that accepts strictly <paramref name="fieldIds"/> and precomputes extraction-safe lazy
    /// expansion.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stack"/> is null.</exception>
    /// <exception cref="ArgumentException">The list is empty, or an id was not assigned by
    /// <paramref name="stack"/>.</exception>
    public static FieldWatch ForExtraction(IStack stack, params ReadOnlySpan<FieldId> fieldIds)
    {
        ArgumentNullException.ThrowIfNull(stack);
        if (fieldIds.Length == 0)
        {
            throw new ArgumentException("A field watch needs at least one field id.", nameof(fieldIds));
        }

        FieldId? errorId = stack.GetFieldId("packet.error");
        bool wantsError = false;
        for (int i = 0; i < fieldIds.Length; i++)
        {
            _Reject(stack, fieldIds[i]);
            if (errorId is { } err && fieldIds[i] == err)
            {
                wantsError = true;
            }
        }

        ulong[] expandBits = _BuildExtractionExpandBits(stack, fieldIds, wantsError);

        if (fieldIds.Length == 1)
        {
            return new FieldWatch(WatchKind.One, fieldIds[0].Value, null, null, expandBits,
                isExtraction: true, wantsError: wantsError);
        }

        FieldId[] copy = new FieldId[fieldIds.Length];
        fieldIds.CopyTo(copy);

        if (copy.Length <= SpanLimit)
        {
            return new FieldWatch(WatchKind.Span, 0, copy, null, expandBits,
                isExtraction: true, wantsError: wantsError);
        }

        int words = (stack.FieldCount + 63) / 64;
        ulong[] bits = new ulong[words];
        for (int i = 0; i < copy.Length; i++)
        {
            int value = copy[i].Value;
            bits[value >> 6] |= 1UL << (value & 63);
        }

        return new FieldWatch(WatchKind.Bitset, 0, copy, bits, expandBits,
            isExtraction: true, wantsError: wantsError);
    }

    #endregion

    #region Shape queries

    /// <summary>Whether this watch accepts nothing.</summary>
    public bool IsNone => _Kind == WatchKind.None;

    /// <summary>Whether this watch accepts every produced field.</summary>
    public bool IsAll => _Kind == WatchKind.All;

    /// <summary>
    /// Adds the ids the caller asked for to <paramref name="into"/>, so a parse plan can count distinct fields over
    /// several watches ("2 fields"); it does not change what the watch accepts. Adds nothing for <see cref="None"/>
    /// and <see cref="All"/>; <c>ParsePlan.TryCreate</c> checks <see cref="IsAll"/> first.
    /// </summary>
    /// <param name="into">The set that collects the distinct field ids of a parse plan.</param>
    internal void CollectRequested(HashSet<int> into)
    {
        switch (_Kind)
        {
            case WatchKind.One:
                _ = into.Add(_One);
                break;
            case WatchKind.Span:
            case WatchKind.Bitset:
                foreach (FieldId id in _Ids!) // Invariant: Span and Bitset keep their id copy.
                {
                    _ = into.Add(id.Value);
                }

                break;
            default:
                break;
        }
    }

    #endregion

    #region Matching and equality

    /// <summary>
    /// Whether a produced field with <paramref name="fieldId"/> is delivered. Never throws and never allocates; an id
    /// outside
    /// the watched set (including an invalid id) simply answers <see langword="false"/>.
    /// </summary>
    /// <param name="fieldId">The id of the produced field; any value, including <c>FieldId.Invalid</c>.</param>
    /// <returns><see langword="true"/> when the watch accepts <paramref name="fieldId"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Accepts(FieldId fieldId)
    {
        // Parse-path check, called once per produced field per observer: inlined, switch on the pre-chosen shape,
        // no virtual call, no delegate, no allocation.
        int value = fieldId.Value;
        switch (_Kind)
        {
            case WatchKind.All:
                return true;
            case WatchKind.One:
                return value == _One;
            case WatchKind.Span:
                FieldId[] ids = _Ids!; // Invariant: the factory sets _Ids for kind Span (at most SpanLimit entries).
                for (int i = 0; i < ids.Length; i++)
                {
                    if (ids[i].Value == value)
                    {
                        return true;
                    }
                }

                return false;
            case WatchKind.Bitset:
                ulong[] bits = _Bits!; // Invariant: the factory sets _Bits for kind Bitset.
                int word = value >> 6;

                // Single unsigned compare rejects both a negative word (FieldId.Invalid is -1, and -1 >> 6 stays
                // negative)
                // and an id beyond the stack's field count at the time of building (more words than were allocated).
                if ((uint)word >= (uint)bits.Length)
                {
                    return false;
                }

                // Bit position within the word is the low six bits of the id (64 bits per word).
                return (bits[word] & (1UL << (value & 63))) != 0;
            default:
                return false;
        }
    }

    /// <summary>Whether a deferred container can produce the requested field, including Core's callback-failure
    /// diagnostic.</summary>
    internal static bool CanLazyProduce(Stack stack, FieldId containerId, FieldId targetId)
    {
        FieldInfo? target = stack.GetField(targetId);
        if (target is null)
        {
            return false;
        }

        if (targetId == stack.PacketErrorFieldId || containerId == targetId)
        {
            return true;
        }

        FieldInfo? container = stack.GetField(containerId);
        if (container is null)
        {
            return true;
        }

        ReadOnlySpan<IndexGroupId> declared = container.LazyProducedGroups.Span;
        if (!declared.IsEmpty)
        {
            if (target.IndexGroup is not { } targetGroup)
            {
                return false;
            }

            for (int i = 0; i < declared.Length; i++)
            {
                if (declared[i] == targetGroup)
                {
                    return true;
                }
            }

            return false;
        }

        return !container.HasProtocolLocalLazyOutput || container.ProtocolId == target.ProtocolId;
    }

    /// <summary>
    /// Two watches are equal when they have the same shape, extraction flags, and the same ids in the same order. A
    /// watch built from the ids (a, b) therefore differs from one built from (b, a) although they accept the same
    /// fields. The bitsets are derived from the ids and are not compared.
    /// </summary>
    /// <param name="other">The watch to compare with.</param>
    /// <returns><see langword="true"/> when both watches have the same shape, flags, and ordered ids.</returns>
    public bool Equals(FieldWatch other)
    {
        if (_Kind != other._Kind || _One != other._One || _IsExtraction != other._IsExtraction
            || _WantsError != other._WantsError)
        {
            return false;
        }

        FieldId[]? ids = _Ids;
        FieldId[]? otherIds = other._Ids;
        if (ids is null || otherIds is null)
        {
            return ids is null && otherIds is null;
        }

        if (ids.Length != otherIds.Length)
        {
            return false;
        }

        for (int i = 0; i < ids.Length; i++)
        {
            if (ids[i].Value != otherIds[i].Value)
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is FieldWatch other && Equals(other);

    /// <summary>Hash code consistent with <see cref="Equals(FieldWatch)"/>: shape, single id, extraction flags, and
    /// the ordered id list.</summary>
    /// <returns>The hash code; process-specific, not to be persisted.</returns>
    public override int GetHashCode()
    {
        HashCode hash = new();
        hash.Add((int)_Kind);
        hash.Add(_One);
        hash.Add(_IsExtraction);
        hash.Add(_WantsError);
        FieldId[]? ids = _Ids;
        if (ids is not null)
        {
            for (int i = 0; i < ids.Length; i++)
            {
                hash.Add(ids[i].Value);
            }
        }

        return hash.ToHashCode();
    }

    /// <summary>Whether two watches are equal (see <see cref="Equals(FieldWatch)"/>).</summary>
    /// <param name="left">The first watch.</param>
    /// <param name="right">The second watch.</param>
    /// <returns><see langword="true"/> when both watches have the same shape and the same ordered ids.</returns>
    public static bool operator ==(FieldWatch left, FieldWatch right) => left.Equals(right);

    /// <summary>Whether two watches differ (see <see cref="Equals(FieldWatch)"/>).</summary>
    /// <param name="left">The first watch.</param>
    /// <param name="right">The second watch.</param>
    /// <returns><see langword="true"/> when the watches differ in shape or ids.</returns>
    public static bool operator !=(FieldWatch left, FieldWatch right) => !left.Equals(right);

    #endregion

    #region Deferred group expansion and validation

    /// <summary>
    /// Whether this deferred container should expand for the watch or exact extraction request.
    /// O(1) bitset test with zero stack lookups and zero allocations during parsing.
    /// </summary>
    /// <param name="stack">The stack that owns the field ids.</param>
    /// <param name="containerFieldId">Field id of the deferred container being registered.</param>
    /// <returns><see langword="true"/> when the container's populator should run during this parse.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool Expands(Stack stack, FieldId containerFieldId)
    {
        _ = stack;
        if (_Kind == WatchKind.All)
        {
            return true;
        }

        if (_Kind == WatchKind.None)
        {
            return false;
        }

        ulong[]? bits = _ExpandBits;
        if (bits is null)
        {
            return false;
        }

        int value = containerFieldId.Value;
        int word = value >> 6;
        return (uint)word < (uint)bits.Length && (bits[word] & (1UL << (value & 63))) != 0;
    }

    /// <summary>Precomputes the lazy-container expansion bitset for <see cref="Only(IStack, FieldId)"/>
    /// watches.</summary>
    private static ulong[] _BuildOnlyExpandBits(IStack stack, ReadOnlySpan<FieldId> watchedIds)
    {
        int fieldCount = stack.FieldCount;
        ulong[] bits = new ulong[(fieldCount + 63) / 64];
        HashSet<IndexGroupId> watchedGroups = [];

        for (int i = 0; i < watchedIds.Length; i++)
        {
            int raw = watchedIds[i].Value;
            bits[raw >> 6] |= 1UL << (raw & 63);
            IndexGroupId group = stack.GetFieldIndexGroup(watchedIds[i]);
            if (group.IsValid)
            {
                _ = watchedGroups.Add(group);
            }
        }

        ReadOnlySpan<FieldInfo> fields = stack.Fields.Span;
        for (int i = 0; i < fields.Length; i++)
        {
            FieldInfo container = fields[i];
            bool expand = (container.IndexGroup is { } cg && watchedGroups.Contains(cg))
                || _AnyGroupMatches(container.LazyProducedGroups.Span, watchedGroups);
            if (expand)
            {
                int raw = container.Id.Value;
                bits[raw >> 6] |= 1UL << (raw & 63);
            }
        }

        return bits;
    }

    /// <summary>Precomputes the lazy-container expansion bitset for <see cref="ForExtraction"/> watches.</summary>
    private static ulong[] _BuildExtractionExpandBits(IStack stack, ReadOnlySpan<FieldId> requestedIds, bool wantsError)
    {
        int fieldCount = stack.FieldCount;
        ulong[] bits = new ulong[(fieldCount + 63) / 64];
        ReadOnlySpan<FieldInfo> fields = stack.Fields.Span;

        if (wantsError)
        {
            for (int i = 0; i < fields.Length; i++)
            {
                int raw = fields[i].Id.Value;
                bits[raw >> 6] |= 1UL << (raw & 63);
            }

            return bits;
        }

        HashSet<IndexGroupId> requestedGroups = [];
        HashSet<ProtocolId> requestedOwners = [];
        for (int i = 0; i < requestedIds.Length; i++)
        {
            int raw = requestedIds[i].Value;
            bits[raw >> 6] |= 1UL << (raw & 63);
            FieldInfo requestedField = fields[raw];
            _ = requestedOwners.Add(requestedField.ProtocolId);
            if (requestedField.IndexGroup is { } rg)
            {
                _ = requestedGroups.Add(rg);
            }
        }

        for (int i = 0; i < fields.Length; i++)
        {
            FieldInfo container = fields[i];
            ReadOnlySpan<IndexGroupId> declared = container.LazyProducedGroups.Span;
            bool expand;
            if (container.IndexGroup is { } cg && requestedGroups.Contains(cg))
            {
                expand = true;
            }
            else if (!declared.IsEmpty)
            {
                expand = _AnyGroupMatches(declared, requestedGroups);
            }
            else if (container.HasProtocolLocalLazyOutput)
            {
                expand = requestedOwners.Contains(container.ProtocolId);
            }
            else
            {
                expand = true;
            }

            if (expand)
            {
                int raw = container.Id.Value;
                bits[raw >> 6] |= 1UL << (raw & 63);
            }
        }

        return bits;
    }

    /// <summary>Returns <see langword="true"/> when any declared group is present in
    /// <paramref name="targetGroups"/>.</summary>
    private static bool _AnyGroupMatches(ReadOnlySpan<IndexGroupId> declared, HashSet<IndexGroupId> targetGroups)
    {
        for (int i = 0; i < declared.Length; i++)
        {
            if (targetGroups.Contains(declared[i]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Throws <see cref="ArgumentException"/> unless <paramref name="fieldId"/> is a valid id that
    /// <paramref name="stack"/> assigned.</summary>
    /// <param name="stack">The stack that must have assigned the id.</param>
    /// <param name="fieldId">The id to check.</param>
    /// <exception cref="ArgumentException">The id is the invalid sentinel or is not below
    /// <c>stack.FieldCount</c>.</exception>
    private static void _Reject(IStack stack, FieldId fieldId)
    {
        // Ids are issued densely from 0, so "assigned by this stack" is exactly "valid and below FieldCount". This also
        // guarantees the bitset index computed later stays inside the stack-sized allocation.
        if (!fieldId.IsValid || fieldId.Value >= stack.FieldCount)
        {
            throw new ArgumentException(
                "Field id is not assigned by this stack.",
                nameof(fieldId));
        }
    }

    #endregion
}
