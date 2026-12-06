// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Allocation-free capability probes and the shared per-node steps for the cons-list walks in
/// <see cref="Stack{THead,TTail}"/> and <see cref="StatelessStack{THead,TTail}"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every probe has the same two-step shape and must keep it:
/// </para>
/// <list type="number">
///   <item><c>value is IFoo</c> without a pattern variable.  For a concrete struct
///   <c>TValue</c> the JIT folds the box-and-test into a constant, so the
///   non-matching branch is dead code and no box exists.  Because <c>TValue</c>
///   and <c>IFoo</c> are unrelated type parameters here, CA1508 cannot prove the
///   test constant.</item>
///   <item><c>((IFoo)value).Member</c> for every member access.  The box feeds the
///   interface call directly, so the JIT devirtualises the call to the struct
///   method and drops the box.</item>
/// </list>
/// <para>
/// Never store the interface reference in a local or an <c>out</c> parameter and
/// never route the value through <see cref="object"/> or a
/// <see cref="MethodImplOptions.NoInlining"/> method: the box then outlives the
/// call and becomes a heap allocation per frame.  The default interface members
/// <see cref="IFragmentable.FragmentationKind"/> and <see cref="IFragmentable.FragmentAlignment"/>
/// return constants, which the JIT inlines after devirtualisation; keep such
/// default bodies trivial or implement the member on the struct.
/// <c>AllocationTests</c> in the test project guards the zero-allocation claim
/// for the single-frame, the fragmenting and the session path.
/// </para>
/// </remarks>
internal static class StackHelpers
{
    #region Link and protocol-type capabilities

    /// <summary>Reads <see cref="IProvidesMtu.LinkMtu"/> when <paramref name="value"/> provides one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryGetLinkMtu<TValue>(in TValue value, out ushort linkMtu)
        where TValue : struct
    {
        if (value is IProvidesMtu)
        {
            linkMtu = ((IProvidesMtu)value).LinkMtu;
            return true;
        }

        linkMtu = 0;
        return false;
    }

    /// <summary>
    /// Calls <see cref="IConsumesNextProtocolValue.PatchNextProtocol"/> on
    /// <paramref name="parent"/> with the value of <paramref name="child"/> in the parent's
    /// <see cref="IConsumesNextProtocolValue.ConsumedNamespace"/>; otherwise does nothing.
    /// </summary>
    /// <remarks>
    /// The namespace decides which of the child's values is written: an IPv4 child gives
    /// EtherType 0x0800 to an Ethernet parent and IP protocol 4 to an outer IPv4 parent
    /// (RFC 2003).  A child without a value in that namespace (a payload layer) leaves the
    /// field as written (explicit or zero).  Perf: both type tests and the namespace are JIT
    /// constants per (parent, child) pair, so one branch remains and nothing boxes.
    /// </remarks>
    /// <typeparam name="TParent">Concrete outer layer type.</typeparam>
    /// <typeparam name="TChild">Concrete inner layer type.</typeparam>
    /// <param name="parent">Outer layer that may own a next-protocol field.</param>
    /// <param name="child">Layer written directly inside <paramref name="parent"/>.</param>
    /// <param name="frame">Frame buffer.</param>
    /// <param name="parentOffset">Offset of <paramref name="parent"/>'s header in <paramref name="frame"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void PatchNextProtocol<TParent, TChild>(
        in TParent parent, in TChild child, scoped Span<byte> frame, int parentOffset)
        where TParent : struct
        where TChild : struct
    {
        if (parent is not IConsumesNextProtocolValue)
        {
            return;
        }

        ProtocolNamespace consumed = ((IConsumesNextProtocolValue)parent).ConsumedNamespace;
        if (consumed == ProtocolNamespace.EtherType && child is ILinkChild)
        {
            ((IConsumesNextProtocolValue)parent).PatchNextProtocol(
                frame, parentOffset, ((ILinkChild)child).EtherType);
        }
        else if (consumed == ProtocolNamespace.IpProtocol && child is INetworkChild)
        {
            ((IConsumesNextProtocolValue)parent).PatchNextProtocol(
                frame, parentOffset, ((INetworkChild)child).IpProtocol);
        }
    }

    #endregion

    #region Fragmentation capabilities

    /// <summary>Returns <see langword="true"/> when <paramref name="value"/> implements
    /// <see cref="IFragmentable"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsFragmentable<TValue>(in TValue value)
        where TValue : struct
        => value is IFragmentable;

    /// <summary>
    /// Reads the fragmentation parameters of <paramref name="value"/> when it
    /// implements <see cref="IFragmentable"/>.
    /// </summary>
    /// <param name="value">Layer to probe.</param>
    /// <param name="canFragment"><see cref="IFragmentable.CanFragment"/>; <c>false</c> when not fragmentable.</param>
    /// <param name="kind"><see cref="IFragmentable.FragmentationKind"/>; network layer when not fragmentable.</param>
    /// <param name="alignment"><see cref="IFragmentable.FragmentAlignment"/>; 0 when not fragmentable.</param>
    /// <param name="laterHeaderSize">
    /// <see cref="IFragmentable.GetFragmentHeaderSize"/> for a non-first fragment; 0 when not fragmentable.
    /// </param>
    /// <returns><see langword="true"/> when <paramref name="value"/> is <see cref="IFragmentable"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryGetFragmentation<TValue>(
        in TValue value, out bool canFragment, out FragmentationKind kind, out int alignment, out int laterHeaderSize)
        where TValue : struct
    {
        if (value is IFragmentable)
        {
            canFragment = ((IFragmentable)value).CanFragment;
            kind = ((IFragmentable)value).FragmentationKind;
            alignment = ((IFragmentable)value).FragmentAlignment;
            laterHeaderSize = ((IFragmentable)value).GetFragmentHeaderSize(isFirstFragment: false);
            return true;
        }

        canFragment = false;
        kind = FragmentationKind.NetworkLayer;
        alignment = 0;
        laterHeaderSize = 0;
        return false;
    }

    /// <summary>
    /// Calls <see cref="IFragmentable.PatchFragmentHeader"/> when <paramref name="value"/>
    /// is fragmentable and sits at <paramref name="targetDepth"/>; otherwise does nothing.
    /// </summary>
    /// <remarks>
    /// Only the innermost fragmentable layer is the fragmenting one.  Patching every layer of
    /// the same kind would stamp the inner fragment fields onto an outer tunnel header
    /// (IP-in-IP, RFC 2003 §3.1): the outer IPv4 would lose its DF bit and carry the inner
    /// fragment offset.  Perf: <paramref name="currentDepth"/> is a JIT constant per node type.
    /// </remarks>
    /// <param name="value">Layer to patch.</param>
    /// <param name="frame">Current fragment buffer.</param>
    /// <param name="myOffset">Offset of the layer's header in <paramref name="frame"/>.</param>
    /// <param name="myLength">Bytes from <paramref name="myOffset"/> to the end of the fragment payload.</param>
    /// <param name="fragmentPayloadOffset">Position of this fragment's payload in the original payload.</param>
    /// <param name="moreFragments"><c>true</c> when at least one further fragment follows.</param>
    /// <param name="currentDepth">Outer→inner index of <paramref name="value"/>.</param>
    /// <param name="targetDepth">Outer→inner index of the fragmenting layer.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void PatchFragmentHeader<TValue>(
        in TValue value, scoped Span<byte> frame, int myOffset, int myLength,
        int fragmentPayloadOffset, bool moreFragments, int currentDepth, int targetDepth)
        where TValue : struct
    {
        if (currentDepth == targetDepth && value is IFragmentable)
        {
            ((IFragmentable)value).PatchFragmentHeader(frame, myOffset, myLength, fragmentPayloadOffset, moreFragments);
        }
    }

    #endregion

    #region Post-fix phase capabilities

    /// <summary>
    /// Returns the phases <paramref name="value"/> declares through <see cref="IFixPhaseParticipant"/>, or
    /// <see cref="FixPhaseMask.All"/> when it declares none.
    /// </summary>
    /// <remarks>
    /// A layer defined outside this library cannot implement the internal <see cref="IFixPhaseParticipant"/>;
    /// <see cref="FixPhaseMask.All"/> keeps calling it in every phase, so the engine never skips work it cannot
    /// see.  Perf: the type test and the declared constant fold per <typeparamref name="TValue"/>.
    /// </remarks>
    /// <typeparam name="TValue">Concrete layer or cons-list node type.</typeparam>
    /// <param name="value">Layer or node to probe.</param>
    /// <returns>The declared phases, or every phase.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FixPhaseMask FixPhasesOf<TValue>(in TValue value)
        where TValue : struct
    {
        if (value is IFixPhaseParticipant)
        {
            return ((IFixPhaseParticipant)value).FixPhases();
        }

        return FixPhaseMask.All;
    }

    #endregion

    #region Cons-list node steps

    // Each helper below is the one body of a step that Stack<THead,TTail> and StatelessStack<THead,TTail>
    // perform identically per node, so a fix lands in both.  Perf: AggressiveInlining lets the JIT emit the
    // same per-node code as a body written inside each node type; nodeIndex is Tail.Depth, a JIT constant.

    /// <summary>Adds the header size of <paramref name="head"/> to the header sum of the outer layers.</summary>
    /// <remarks>
    /// Security: the sum is <c>checked</c>.  A custom layer may report any <see cref="IProtocolLayer.HeaderSize"/>,
    /// and a wrapped (negative) total would pass every later length check of the build engine (CWE-190).  Such a
    /// sum is a broken layer contract (no frame that size can exist), not an expected runtime situation, so it
    /// throws even where the build is otherwise throw-free.  Perf: fixed-size layers report constant sizes, so the
    /// JIT folds the check away for them.
    /// </remarks>
    /// <typeparam name="THead">Concrete layer type of the node.</typeparam>
    /// <param name="head">Layer of the node.</param>
    /// <param name="tailTotal">Header sum of the outer layers in bytes.</param>
    /// <returns>The header sum including <paramref name="head"/>, in bytes.</returns>
    /// <exception cref="OverflowException">The sum exceeds <see cref="int.MaxValue"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int CombineTotalHeaderSize<THead>(in THead head, int tailTotal)
        where THead : struct, IProtocolLayer
        => checked(head.HeaderSize + tailTotal);

    /// <summary>
    /// Returns the smaller of the MTU of <paramref name="head"/> (when it provides one) and the smallest MTU of
    /// the outer layers.
    /// </summary>
    /// <typeparam name="THead">Concrete layer type of the node.</typeparam>
    /// <param name="head">Layer of the node.</param>
    /// <param name="tailMax">Smallest MTU of the outer layers in bytes; <see cref="int.MaxValue"/> without one.</param>
    /// <returns>The smallest MTU including <paramref name="head"/>, in bytes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int CombineMaxFrameLength<THead>(in THead head, int tailMax)
        where THead : struct
        => TryGetLinkMtu(in head, out ushort linkMtu)
            ? Math.Min(linkMtu, tailMax)
            : tailMax;

    /// <summary>Returns <see langword="true"/> when <paramref name="head"/> or an outer layer is
    /// <see cref="IFragmentable"/>.</summary>
    /// <typeparam name="THead">Concrete layer type of the node.</typeparam>
    /// <param name="head">Layer of the node.</param>
    /// <param name="tailHasFragmentable">Whether an outer layer is fragmentable.</param>
    /// <returns>Whether the node or an outer layer is fragmentable.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool CombineHasFragmentable<THead>(in THead head, bool tailHasFragmentable)
        where THead : struct
        => IsFragmentable(in head) || tailHasFragmentable;

    /// <summary>Adds the phases of <paramref name="head"/> to the phases of the outer layers.</summary>
    /// <typeparam name="THead">Concrete layer type of the node.</typeparam>
    /// <param name="head">Layer of the node.</param>
    /// <param name="tailPhases">Phases in which an outer layer acts.</param>
    /// <returns>Phases in which the node or an outer layer acts.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FixPhaseMask CombineFixPhases<THead>(in THead head, FixPhaseMask tailPhases)
        where THead : struct
        => FixPhasesOf(in head) | tailPhases;

    /// <summary>Applies <paramref name="phase"/> to <paramref name="head"/> at its recorded offset.</summary>
    /// <typeparam name="THead">Concrete layer type of the node.</typeparam>
    /// <param name="head">Layer of the node.</param>
    /// <param name="phase">Phase being processed.</param>
    /// <param name="frame">Frame buffer.</param>
    /// <param name="offsets">Outer→inner header offsets of the write walk.</param>
    /// <param name="nodeIndex">Outer→inner index of <paramref name="head"/> (the tail depth).</param>
    /// <param name="frameLength">Bytes of the frame (headers and payload).</param>
    /// <param name="ctx">Cross-layer post-fix context.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ApplyNodePostFix<THead>(
        in THead head, FixPhase phase, scoped Span<byte> frame, scoped ReadOnlySpan<int> offsets, int nodeIndex,
        int frameLength, scoped ref PostFixContext ctx)
        where THead : struct, IProtocolLayer
    {
        int myOffset = offsets[nodeIndex];
        head.ApplyPostFix(phase, frame, myOffset, frameLength - myOffset, ref ctx);
    }

    /// <summary>
    /// Applies <paramref name="phase"/> to <paramref name="head"/> only when its header ends at or before
    /// <paramref name="maxHeaderEndOffset"/> (see <see cref="IStackNode.ApplyPostFixUpTo"/>).
    /// </summary>
    /// <typeparam name="THead">Concrete layer type of the node.</typeparam>
    /// <param name="head">Layer of the node.</param>
    /// <param name="phase">Phase being processed.</param>
    /// <param name="frame">Fragment buffer.</param>
    /// <param name="offsets">Outer→inner header offsets of the write walk.</param>
    /// <param name="nodeIndex">Outer→inner index of <paramref name="head"/> (the tail depth).</param>
    /// <param name="frameLength">Bytes of the fragment (headers and payload).</param>
    /// <param name="ctx">Cross-layer post-fix context.</param>
    /// <param name="maxHeaderEndOffset">Inclusive cutoff for the end of the header of <paramref name="head"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ApplyNodePostFixUpTo<THead>(
        in THead head, FixPhase phase, scoped Span<byte> frame, scoped ReadOnlySpan<int> offsets, int nodeIndex,
        int frameLength, scoped ref PostFixContext ctx, int maxHeaderEndOffset)
        where THead : struct, IProtocolLayer
    {
        int myOffset = offsets[nodeIndex];
        if (myOffset + head.HeaderSize <= maxHeaderEndOffset)
        {
            head.ApplyPostFix(phase, frame, myOffset, frameLength - myOffset, ref ctx);
        }
    }

    /// <summary>
    /// Patches the next-protocol field of the layer directly outside <paramref name="head"/> with the value of
    /// <paramref name="head"/>; does nothing for the outermost node.
    /// </summary>
    /// <typeparam name="TTail">Concrete cons-list type of the outer layers.</typeparam>
    /// <typeparam name="THead">Concrete layer type of the node.</typeparam>
    /// <param name="tail">Outer layers; its head is the layer directly outside <paramref name="head"/>.</param>
    /// <param name="head">Layer of the node, just written.</param>
    /// <param name="frame">Frame buffer.</param>
    /// <param name="offsets">Outer→inner header offsets of the write walk.</param>
    /// <param name="nodeIndex">Outer→inner index of <paramref name="head"/> (the tail depth).</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void PatchNodeNextProtocol<TTail, THead>(
        in TTail tail, in THead head, scoped Span<byte> frame, scoped ReadOnlySpan<int> offsets, int nodeIndex)
        where TTail : struct, IStackNode
        where THead : struct
    {
        if (nodeIndex > 0)
        {
            tail.PatchHeadAsOuterFromInner(frame, offsets[nodeIndex - 1], in head);
        }
    }

    /// <summary>
    /// Replaces the located fragmentable layer with <paramref name="head"/> when <paramref name="head"/> is
    /// <see cref="IFragmentable"/>; the walk runs outer→inner, so the innermost fragmentable layer wins.
    /// </summary>
    /// <typeparam name="THead">Concrete layer type of the node.</typeparam>
    /// <param name="head">Layer of the node.</param>
    /// <param name="offsets">Outer→inner header offsets of the write walk.</param>
    /// <param name="nodeIndex">Outer→inner index of <paramref name="head"/> (the tail depth).</param>
    /// <param name="tailFound">Whether an outer layer was located.</param>
    /// <param name="headerOffset">Header offset of the located layer; replaced when <paramref name="head"/> is
    /// fragmentable.</param>
    /// <param name="headerEndOffset">Header end of the located layer; replaced likewise.</param>
    /// <param name="canFragment"><see cref="IFragmentable.CanFragment"/> of the located layer; replaced
    /// likewise.</param>
    /// <param name="kind"><see cref="IFragmentable.FragmentationKind"/> of the located layer; replaced
    /// likewise.</param>
    /// <param name="alignment"><see cref="IFragmentable.FragmentAlignment"/> of the located layer; replaced
    /// likewise.</param>
    /// <param name="depth">Outer→inner index of the located layer; replaced likewise.</param>
    /// <param name="laterHeaderEndOffset">Header end of the located layer in later fragments; replaced
    /// likewise.</param>
    /// <returns><see langword="true"/> when <paramref name="head"/> or an outer layer is fragmentable.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool FindNodeFragmentable<THead>(
        in THead head, scoped ReadOnlySpan<int> offsets, int nodeIndex, bool tailFound,
        ref int headerOffset, ref int headerEndOffset, ref bool canFragment, ref FragmentationKind kind,
        ref int alignment, ref int depth, ref int laterHeaderEndOffset)
        where THead : struct, IProtocolLayer
    {
        if (!TryGetFragmentation(
            in head, out bool headCanFragment, out FragmentationKind headKind, out int headAlignment,
                out int laterSize))
        {
            return tailFound;
        }

        int myOffset = offsets[nodeIndex];
        headerOffset = myOffset;
        headerEndOffset = myOffset + head.HeaderSize;
        canFragment = headCanFragment;
        kind = headKind;
        alignment = headAlignment;
        depth = nodeIndex;
        laterHeaderEndOffset = myOffset + laterSize;
        return true;
    }

    /// <summary>
    /// Patches the fragment fields of <paramref name="head"/> when it is the fragmenting layer
    /// (<see cref="PatchFragmentHeader"/>).
    /// </summary>
    /// <typeparam name="THead">Concrete layer type of the node.</typeparam>
    /// <param name="head">Layer of the node.</param>
    /// <param name="frame">Current fragment buffer.</param>
    /// <param name="offsets">Outer→inner header offsets of the write walk.</param>
    /// <param name="nodeIndex">Outer→inner index of <paramref name="head"/> (the tail depth).</param>
    /// <param name="frameDataLength">Bytes from offset 0 to the end of the fragment payload.</param>
    /// <param name="fragmentPayloadOffset">Position of this fragment's payload in the original payload.</param>
    /// <param name="moreFragments"><see langword="true"/> when a further fragment follows.</param>
    /// <param name="targetDepth">Outer→inner index of the fragmenting layer.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void PatchNodeFragmentHeader<THead>(
        in THead head, scoped Span<byte> frame, scoped ReadOnlySpan<int> offsets, int nodeIndex,
        int frameDataLength, int fragmentPayloadOffset, bool moreFragments, int targetDepth)
        where THead : struct
    {
        int myOffset = offsets[nodeIndex];
        PatchFragmentHeader(
            in head, frame, myOffset, frameDataLength - myOffset, fragmentPayloadOffset, moreFragments, nodeIndex,
                targetDepth);
    }

    #endregion

    #region Stateful / stateless dispatch

    /// <summary>
    /// Writes the header of <paramref name="value"/>: the stateful overload for an
    /// <see cref="IStatefulLayer"/>, the stateless overload for an
    /// <see cref="IStatelessLayer"/>.  A layer that is neither writes nothing.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteHeader<TValue>(in TValue value, scoped Span<byte> dst, ref SessionState state)
        where TValue : struct
    {
        if (value is IStatefulLayer)
        {
            ((IStatefulLayer)value).WriteHeader(dst, ref state);
        }
        else if (value is IStatelessLayer)
        {
            ((IStatelessLayer)value).WriteHeader(dst);
        }
    }

    /// <summary>Calls <see cref="IStatefulLayer.InitializeState"/> when <paramref name="value"/> is stateful.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void InitializeState<TValue>(in TValue value, ref SessionState state)
        where TValue : struct
    {
        if (value is IStatefulLayer)
        {
            ((IStatefulLayer)value).InitializeState(ref state);
        }
    }

    #endregion
}
