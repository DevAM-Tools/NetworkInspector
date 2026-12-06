// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Protocols;

/// <summary>
/// Carries the active <see cref="PacketIndex"/>, the <see cref="DispatchContext"/>,
/// the owning <see cref="Stack"/>, and the identity of the
/// currently-executing protocol (<see cref="SelfProtocolId"/>) through the protocol parse chain.
/// <para>
/// Declared as a <see langword="readonly ref struct"/> so it is stack-only and
/// cannot be captured inside closures (e.g., lazy field populators). This enforces
/// the invariant that index presence is recorded only during direct, synchronous
/// parsing — never inside deferred lazy populators.
/// </para>
/// <para>
/// The empty context (<see cref="Empty"/> / <see langword="default"/>) represents
/// a non-indexed parse with no dispatch context. All record calls and
/// <see cref="Dispatch"/>.<see cref="DispatchContext.HasDispatch"/> are no-ops / false
/// in that case (zero overhead).
/// </para>
/// <para>
/// <b>Thread-safety:</b> <c>readonly ref struct</c> — stack-only; no thread-safety concerns.
/// </para>
/// </summary>
public readonly ref struct ParseContext
{
    #region Configuration and state

    // The guard counts the physical synchronous call chain, including recursion through another packet or stack.
    // A real root resolves its thread's storage once and descendants borrow the same managed reference.
    [ThreadStatic]
    private static int _PhysicalProtocolDepth;

    /// <summary>The current thread's depth slot. Only a default context can arrive without one.</summary>
    private readonly ref int _Depth;

    /// <summary>Provides the physical depth slot also for a direct call made with a default context.</summary>
    internal ref int ProtocolDepth
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            if (Unsafe.IsNullRef(in _Depth))
            {
                return ref _PhysicalProtocolDepth;
            }

            return ref _Depth;
        }
    }

    /// <summary>The packet index that records group and protocol presence; null for a parse without an index.</summary>
    private readonly PacketIndex? _Index;

    // The table match lives in the dispatching call's stack frame. This ref struct cannot escape that lifetime.
    // Passing a reference here avoids copying the whole key, table and caller record through each protocol hop.
    private readonly ref readonly DispatchContext _Dispatch;

    /// <summary>Whether the parse skips the field tree (<see cref="HasFieldTree"/> is the inverse).</summary>
    private readonly bool _SkipFieldTree;

    /// <summary>The stack's verdict for this parse; see <see cref="IsReplay"/>.</summary>
    private readonly bool _IsReplay;

    /// <summary>An empty parse context with no attached index. All record calls are no-ops.</summary>
    public static ParseContext Empty => default;

    /// <summary>Creates a non-indexed parse context carrying only the stack (used for unindexed parses).</summary>
    /// <param name="stack">The stack that runs the parse.</param>
    /// <param name="skipFieldTree">Whether the parse stores no field tree (see <see cref="HasFieldTree"/>).</param>
    /// <param name="isReplay">The stack's verdict that this packet id completed its first parse earlier (see
    /// <see cref="IsReplay"/>).</param>
    internal ParseContext(Stack stack, bool skipFieldTree = false, bool isReplay = false)
    {
        _Index = null;
        _Depth = ref _PhysicalProtocolDepth;
        _Dispatch = ref Unsafe.NullRef<DispatchContext>();
        Stack = stack;
        _SelfProtocolId = ProtocolId.Invalid;
        _SkipFieldTree = skipFieldTree;
        _IsReplay = isReplay;
    }

    /// <summary>Creates a parse context with the given packet index and stack.</summary>
    /// <param name="index">The index that records presence during this parse.</param>
    /// <param name="stack">The stack that runs the parse.</param>
    /// <param name="skipFieldTree">Whether the parse stores no field tree (see <see cref="HasFieldTree"/>).</param>
    /// <param name="isReplay">The stack's verdict that this packet id completed its first parse earlier (see
    /// <see cref="IsReplay"/>).</param>
    internal ParseContext(PacketIndex index, Stack stack, bool skipFieldTree = false, bool isReplay = false)
    {
        _Index = index;
        _Depth = ref _PhysicalProtocolDepth;
        _Dispatch = ref Unsafe.NullRef<DispatchContext>();
        Stack = stack;
        _SelfProtocolId = ProtocolId.Invalid;
        _SkipFieldTree = skipFieldTree;
        _IsReplay = isReplay;
    }

    /// <summary>Copies the parse-wide state and initializes the identity of one successful dispatch.</summary>
    /// <param name="index">The packet index, or null.</param>
    /// <param name="dispatch">The dispatch context to carry.</param>
    /// <param name="stack">The stack, or null for the empty context.</param>
    /// <param name="selfProtocolId">The protocol that is parsing.</param>
    /// <param name="skipFieldTree">Whether the parse stores no field tree.</param>
    /// <param name="isReplay">The stack's replay verdict.</param>
    /// <param name="depth">The thread's existing depth slot, shared also by reentrant roots.</param>
    private ParseContext(
        PacketIndex? index, in DispatchContext dispatch, Stack? stack, ProtocolId selfProtocolId, bool skipFieldTree,
            bool isReplay, ref int depth)
    {
        _Index = index;
        _Depth = ref depth;
        _Dispatch = ref dispatch;
        Stack = stack;
        _SelfProtocolId = selfProtocolId;
        _SkipFieldTree = skipFieldTree;
        _IsReplay = isReplay;
    }

    #endregion

    #region Parse state queries

    /// <summary>Whether a packet index is attached for presence recording.</summary>
    public bool HasIndex
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _Index is not null;
    }

    /// <summary>
    /// Whether this parse writes FieldBodies. Default and empty contexts report
    /// <see langword="true"/> so protocols that forget to check keep the Build-tree contract.
    /// </summary>
    public bool HasFieldTree
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => !_SkipFieldTree;
    }

    /// <summary>
    /// Whether the stack classified this parse as a replay: the packet id completed its first parse earlier, on this or
    /// another
    /// thread. A stateful protocol must not mutate cross-packet state in a replay, also when it never saw the packet
    /// before.
    /// Always <see langword="false"/> for the default/empty context.
    /// </summary>
    /// <remarks>Related: <see cref="IngestGate.IsReplay(in ParseContext, PacketId)"/> (the decision a protocol asks
    /// for).</remarks>
    public bool IsReplay
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _IsReplay;
    }

    /// <summary>Whether a stack is attached. <see langword="false"/> only for the default/empty context.</summary>
    public bool HasStack
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Stack is not null;
    }

    /// <summary>
    /// The protocol stack for this parse invocation.
    /// <see langword="null"/> only for the default/empty context — all real parse calls carry the stack.
    /// </summary>
    public Stack? Stack { get; }

    /// <summary>
    /// The <see cref="ProtocolId"/> of the protocol whose <see cref="IProtocol.Parse"/> is
    /// currently executing. Set automatically by <see cref="Stack.CallProtocol"/> before each
    /// parse invocation — protocols never need to pass their own ID explicitly.
    /// Equals <see cref="ProtocolId.Invalid"/> for the default/empty context and inside lazy
    /// populators (which cannot carry a ref-struct context).
    /// <para>
    /// Consumers that dispatch child protocols can forward this value as
    /// <see cref="DispatchContext.CallerProtocolId"/> — this happens automatically via
    /// <c>TryCallNextProtocol*</c>.
    /// </para>
    /// </summary>
    public ProtocolId SelfProtocolId => Stack is null
        ? ProtocolId.Invalid
        : _SelfProtocolId;

    /// <summary>Protocol executing on the attached stack; an empty context has no protocol.</summary>
    private readonly ProtocolId _SelfProtocolId;

    /// <summary>
    /// The dispatch context for the protocol currently being parsed.
    /// <see cref="DispatchContext.HasDispatch"/> is <see langword="false"/> when the protocol
    /// was not invoked via a dispatch table lookup (e.g., root frame protocol, direct call).
    /// <para>
    /// Protocol implementations use this to identify which table and key triggered them —
    /// for example, Signal Message uses it to select the correct PDU definition without
    /// inspecting individual parent-protocol fields.
    /// </para>
    /// </summary>
    public DispatchContext Dispatch => Unsafe.IsNullRef(ref Unsafe.AsRef(in _Dispatch))
        ? default
        : _Dispatch;

    #endregion

    #region Derived contexts and presence recording

    // Only stack dispatch sets callee identity. Delaying construction until the lookup succeeds keeps misses
    // allocation-free.

    /// <summary>Builds the callee context in one copy, including the actual table provenance (empty on a direct
    /// call).</summary>
    /// <param name="target">Protocol being invoked.</param>
    /// <param name="dispatch">Matched table key and caller, or the empty value for direct/heuristic invocation.</param>
    /// <param name="depth">Physical thread depth shared by the whole synchronous call chain.</param>
    /// <returns>A context scoped to the callee.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ParseContext EnterProtocol(ProtocolId target, in DispatchContext dispatch, ref int depth)
        => new(_Index, in dispatch, Stack, target, _SkipFieldTree, _IsReplay, ref depth);

    /// <summary>
    /// Records that the current packet contains the given index group.
    /// No-op when no index is attached (zero overhead).
    /// Called by protocols during <see cref="IProtocol.Parse"/>.
    /// </summary>
    /// <param name="groupId">The index group that is present in the packet.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void RecordGroupPresence(IndexGroupId groupId)
        => _Index?.RecordGroupPresence(groupId);

    /// <summary>
    /// Records that the current packet contains the given protocol.
    /// No-op when no index is attached (zero overhead).
    /// Called by protocols during <see cref="IProtocol.Parse"/>.
    /// </summary>
    /// <param name="protocolId">The protocol that is present in the packet.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void RecordProtocolPresence(ProtocolId protocolId)
        => _Index?.RecordProtocolPresence(protocolId);

    #endregion
}
