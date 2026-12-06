// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Protocols;

/// <summary>
/// Carries the dispatch table, key, and caller identity that caused the current protocol to be invoked.
/// The callee's stack-only <see cref="ParseContext"/> refers to this call's table match.
/// <para>
/// <b>Write protection:</b> The <c>internal static</c> factory methods
/// (<see cref="ForU64"/>, <see cref="ForString"/>, <see cref="ForBytes"/>,
/// <see cref="ForBool"/>, <see cref="ForAny"/>) are accessible only within
/// <c>NetworkInspector.Core</c>. Protocol implementations in other assemblies can only
/// read the context via the public properties and <c>TryGet*</c> methods.
/// </para>
/// <para>
/// Layout: ~32 bytes. Borrowed by <see cref="ParseContext"/> (a
/// <see langword="readonly ref struct"/>), so no heap allocation occurs. Bytes keys store
/// their backing <see cref="byte"/> array in <c>_RefKey</c> (already a heap object — no boxing).
/// The <c>default</c> instance has <see cref="Kind"/> = <see cref="DispatchKeyKind.None"/>
/// and <see cref="HasDispatch"/> = <see langword="false"/>.
/// </para>
/// <para>
/// <b>Thread safety:</b> Immutable value type; all fields are set exactly once
/// at construction and never modified.
/// </para>
/// </summary>
public readonly struct DispatchContext
{
    #region Configuration and state

    // Layout chosen to minimise padding on a 64-bit runtime:
    //   offset 0  : object? _RefKey       (8 bytes — string, or BytesKey's byte[])
    //   offset 8  : ulong _NumericKey     (8 bytes)
    //   offset 16 : ProtocolTableId _TableId (int, 4 bytes)
    //   offset 20 : ProtocolId _CallerProtocolId (int, 4 bytes)
    //   offset 24 : DispatchKeyKind _Kind (byte, 1 byte)
    //   offset 25 : 7 bytes padding → total 32 bytes
    // The runtime may reorder fields (LayoutKind.Auto for managed structs), but the
    // total size remains 32 bytes regardless of ordering.

    /// <summary>The reference-typed key: the <see cref="string"/> of a string dispatch, the backing array of a bytes
    /// dispatch, otherwise null.</summary>
    private readonly object? _RefKey;

    /// <summary>The numeric key: the value of a <see cref="ulong"/> dispatch, 0 or 1 for a bool dispatch, otherwise
    /// 0.</summary>
    private readonly ulong _NumericKey;

    /// <summary>
    /// Full private constructor. All factory methods funnel through here so that
    /// the invariant <c>Kind != None ⇔ TableId.IsValid</c> is enforced in one place.
    /// </summary>
    /// <param name="kind">The key type of the dispatch; <see cref="DispatchKeyKind.None"/> for no dispatch.</param>
    /// <param name="tableId">The dispatch table; invalid exactly when <paramref name="kind"/> is
    /// <see cref="DispatchKeyKind.None"/>.</param>
    /// <param name="numericKey">The numeric key, or 0 when the key is not numeric.</param>
    /// <param name="refKey">The reference-typed key, or null when the key is not a string or byte sequence.</param>
    /// <param name="callerProtocolId">The protocol that triggered the dispatch, or
    /// <see cref="ProtocolId.Invalid"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="kind"/> is <see cref="DispatchKeyKind.None"/> but the table
    /// id is valid.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not <see cref="DispatchKeyKind.None"/>
    /// but the table id is invalid.</exception>
    private DispatchContext(DispatchKeyKind kind, ProtocolTableId tableId, ulong numericKey, object? refKey,
        ProtocolId callerProtocolId)
    {
        if (kind == DispatchKeyKind.None)
        {
            if (tableId.IsValid)
            {
                throw new ArgumentException("None dispatch must use an invalid table id.", nameof(tableId));
            }
        }
        else if (!tableId.IsValid)
        {
            throw new ArgumentOutOfRangeException(nameof(tableId), "Non-None dispatch requires a valid table id.");
        }

        Kind = kind;
        _TableId = tableId;
        _NumericKey = numericKey;
        _RefKey = refKey;
        _CallerProtocolId = callerProtocolId;
    }

    #endregion

    #region Creation (internal, so only Core can write a dispatch)

    /// <summary>
    /// Creates a dispatch context for a <see cref="ulong"/> key dispatch
    /// (e.g., CAN ID, FlexRay frame ID + channel, LIN frame ID).
    /// </summary>
    /// <param name="tableId">The dispatch table used for this lookup.</param>
    /// <param name="key">The numeric key used for this lookup.</param>
    /// <param name="callerProtocolId">The <see cref="ProtocolId"/> of the protocol that triggered the dispatch.</param>
    /// <returns>The context that describes this dispatch.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static DispatchContext ForU64(ProtocolTableId tableId, ulong key, ProtocolId callerProtocolId)
        => new(DispatchKeyKind.U64, tableId, key, null, callerProtocolId);

    /// <summary>Creates a dispatch context for a <see cref="string"/> key dispatch.</summary>
    /// <param name="tableId">The dispatch table used for this lookup.</param>
    /// <param name="key">The string key used for this lookup.</param>
    /// <param name="callerProtocolId">The <see cref="ProtocolId"/> of the protocol that triggered the dispatch.</param>
    /// <returns>The context that describes this dispatch.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static DispatchContext ForString(ProtocolTableId tableId, string key, ProtocolId callerProtocolId)
        => new(DispatchKeyKind.String, tableId, 0, key, callerProtocolId);

    /// <summary>Creates a dispatch context for a byte-sequence key dispatch.</summary>
    /// <param name="tableId">The dispatch table used for this lookup.</param>
    /// <param name="key">The byte-sequence key used for this lookup.</param>
    /// <param name="callerProtocolId">The <see cref="ProtocolId"/> of the protocol that triggered the dispatch.</param>
    /// <returns>The context that describes this dispatch.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static DispatchContext ForBytes(ProtocolTableId tableId, BytesKey key, ProtocolId callerProtocolId)
        => new(DispatchKeyKind.Bytes, tableId, 0, key.Data, callerProtocolId);

    /// <summary>Creates a dispatch context for a <see cref="bool"/> key dispatch.</summary>
    /// <param name="tableId">The dispatch table used for this lookup.</param>
    /// <param name="key">The bool key used for this lookup.</param>
    /// <param name="callerProtocolId">The <see cref="ProtocolId"/> of the protocol that triggered the dispatch.</param>
    /// <returns>The context that describes this dispatch.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static DispatchContext ForBool(ProtocolTableId tableId, bool key, ProtocolId callerProtocolId)
        => new(
            DispatchKeyKind.Bool,
            tableId,
            key
                ? 1UL
                : 0UL,
            null,
            callerProtocolId);

    /// <summary>Creates a dispatch context for a wildcard (any-key) dispatch.</summary>
    /// <param name="tableId">The dispatch table used for this lookup.</param>
    /// <param name="callerProtocolId">The <see cref="ProtocolId"/> of the protocol that triggered the dispatch.</param>
    /// <returns>The context that describes this dispatch.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static DispatchContext ForAny(ProtocolTableId tableId, ProtocolId callerProtocolId)
        => new(DispatchKeyKind.Any, tableId, 0, null, callerProtocolId);

    #endregion

    #region Dispatch identity (public, read-only for protocol implementations)

    /// <summary>
    /// Whether a dispatch context is present.
    /// <see langword="false"/> for <see langword="default"/>(<see cref="DispatchContext"/>) and
    /// when the protocol was invoked directly rather than via a dispatch table.
    /// </summary>
    public bool HasDispatch
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Kind != DispatchKeyKind.None;
    }

    /// <summary>The key type used for the dispatch that invoked this protocol.</summary>
    public DispatchKeyKind Kind { get; }

    /// <summary>
    /// The dispatch table that invoked this protocol.
    /// Only meaningful when <see cref="HasDispatch"/> is <see langword="true"/>.
    /// </summary>
    public ProtocolTableId TableId => HasDispatch
        ? _TableId
        : ProtocolTableId.Invalid;

    /// <summary>The id of the active table dispatch; ignored in an empty context.</summary>
    private readonly ProtocolTableId _TableId;

    /// <summary>
    /// The protocol that triggered this dispatch (i.e., the parent protocol that called
    /// <c>TryCallNextProtocol*</c>). Equals <see cref="ProtocolId.Invalid"/> when the dispatch
    /// context is absent (<see cref="HasDispatch"/> = <see langword="false"/>), or when the
    /// parent call was a direct <c>CallProtocol</c> or heuristic match rather than a table lookup.
    /// <para>
    /// This allows child protocols to distinguish which parent dispatched them even when
    /// multiple parent protocols share the same dispatch table (e.g., IPv4 and IPv6 both
    /// register on <c>ip.proto</c>).
    /// </para>
    /// </summary>
    public ProtocolId CallerProtocolId => HasDispatch
        ? _CallerProtocolId
        : ProtocolId.Invalid;

    /// <summary>The id of the active table dispatch; ignored in an empty context.</summary>
    private readonly ProtocolId _CallerProtocolId;

    #endregion

    #region Typed key access

    /// <summary>
    /// Retrieves the dispatch key as a <see cref="ulong"/>.
    /// </summary>
    /// <param name="key">The numeric key; 0 when <see cref="Kind"/> is not <see cref="DispatchKeyKind.U64"/>.</param>
    /// <returns><see langword="true"/> when <see cref="Kind"/> is <see cref="DispatchKeyKind.U64"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetU64(out ulong key)
    {
        key = _NumericKey;
        return Kind == DispatchKeyKind.U64;
    }

    /// <summary>
    /// Retrieves the dispatch key as a <see cref="string"/>.
    /// </summary>
    /// <param name="key">The string key; null when <see cref="Kind"/> is not
    /// <see cref="DispatchKeyKind.String"/>.</param>
    /// <returns><see langword="true"/> when <see cref="Kind"/> is <see cref="DispatchKeyKind.String"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetString([NotNullWhen(true)] out string? key)
    {
        key = _RefKey as string;
        return Kind == DispatchKeyKind.String;
    }

    /// <summary>
    /// Retrieves the dispatch key as a <see cref="BytesKey"/>.
    /// </summary>
    /// <param name="key">
    /// The byte-sequence key (wraps the stored array, no copy); the empty key when <see cref="Kind"/> is not
    /// <see cref="DispatchKeyKind.Bytes"/>.
    /// </param>
    /// <returns><see langword="true"/> when <see cref="Kind"/> is <see cref="DispatchKeyKind.Bytes"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetBytes(out BytesKey key)
    {
        if (Kind != DispatchKeyKind.Bytes)
        {
            key = default;
            return false;
        }

        // _RefKey is the BytesKey backing array (or null for empty). Reconstruct without copy or box.
        key = new BytesKey((byte[]?)_RefKey);
        return true;
    }

    /// <summary>
    /// Retrieves the dispatch key as a <see cref="bool"/>.
    /// </summary>
    /// <param name="key">The bool key; <see langword="false"/> when <see cref="Kind"/> is not
    /// <see cref="DispatchKeyKind.Bool"/>.</param>
    /// <returns><see langword="true"/> when <see cref="Kind"/> is <see cref="DispatchKeyKind.Bool"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetBool(out bool key)
    {
        key = _NumericKey != 0;
        return Kind == DispatchKeyKind.Bool;
    }

    #endregion
}
