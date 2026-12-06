// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Generic cons-list node holding one layer (<typeparamref name="THead"/>) plus
/// the rest of the stack (<typeparamref name="TTail"/>).
/// </summary>
/// <remarks>
/// <para>
/// <typeparamref name="THead"/> is the most-recently-added layer (the innermost
/// of those added so far during the fluent build).  <typeparamref name="TTail"/>
/// holds the layers added before it (outer layers).
/// </para>
/// <para>
/// Used when the stack contains at least one <see cref="IStatefulLayer"/>
/// or has been mixed up so it cannot prove statelessness statically.  For
/// fully-stateless stacks the parallel <see cref="StatelessStack{THead,TTail}"/>
/// type is used instead so the type system can enforce statelessness at the
/// call site of <c>FrameStack.Build</c>.
/// </para>
/// </remarks>
/// <typeparam name="THead">Most-recently-added layer.</typeparam>
/// <typeparam name="TTail">Outer layers added before <typeparamref name="THead"/>.</typeparam>
public readonly struct Stack<THead, TTail> : IStackNode, IFixPhaseParticipant
    where THead : struct, IProtocolLayer
    where TTail : struct, IStackNode
{
    #region Cons-list node

    /// <summary>The layer at this cons-list node (innermost of the layers added so far).</summary>
    internal readonly THead Head;

    /// <summary>The remainder of the cons-list (outer layers).</summary>
    internal readonly TTail Tail;

    /// <summary>Creates a new cons-list node.</summary>
    /// <param name="head">The layer added innermost.</param>
    /// <param name="tail">The cons-list of the outer layers.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Stack(in THead head, in TTail tail)
    {
        Head = head;
        Tail = tail;
    }

    #endregion

    #region Stack shape

    /// <inheritdoc />
    public int Depth
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Tail.Depth + 1;
    }

    /// <inheritdoc />
    /// <exception cref="OverflowException">
    /// The header sizes of the layers sum beyond <see cref="int.MaxValue"/>.
    /// </exception>
    /// <remarks>
    /// The sum is <c>checked</c> for the reason in <see cref="StackHelpers.CombineTotalHeaderSize"/>.
    /// </remarks>
    public int TotalHeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => StackHelpers.CombineTotalHeaderSize(in Head, Tail.TotalHeaderSize);
    }

    /// <inheritdoc />
    public int MaxFrameLength
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => StackHelpers.CombineMaxFrameLength(in Head, Tail.MaxFrameLength);
    }

    /// <inheritdoc />
    public bool HasFragmentable
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => StackHelpers.CombineHasFragmentable(in Head, Tail.HasFragmentable);
    }

    #endregion

    #region Write walk and post-fix

    /// <summary>Returns the phases in which <c>Head</c> or an outer layer acts
    /// (<see cref="IFixPhaseParticipant"/>).</summary>
    /// <returns>The union of the declared phases; every phase when a layer declares none.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    FixPhaseMask IFixPhaseParticipant.FixPhases() => StackHelpers.CombineFixPhases(in Head, StackHelpers.FixPhasesOf(
        in Tail));

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyPostFix(FixPhase phase, scoped Span<byte> frame, scoped Span<int> offsets, int frameLength,
        scoped ref PostFixContext ctx)
    {
        // Walk outer→inner: tail first (outer), then this Head.
        Tail.ApplyPostFix(phase, frame, offsets, frameLength, ref ctx);
        StackHelpers.ApplyNodePostFix(in Head, phase, frame, offsets, Tail.Depth, frameLength, ref ctx);
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int WriteHeaders<TInterceptor>(
        scoped Span<byte> dst,
        int offset,
        scoped Span<int> offsets,
        scoped ref TInterceptor interceptor,
        scoped ref SessionState state)
        where TInterceptor : struct, IFrameInterceptor
    {
        // Walk outer→inner: tail first, then this Head.
        int afterTail = Tail.WriteHeaders(dst, offset, offsets, ref interceptor, ref state);

        int headOffset = afterTail;
        offsets[Tail.Depth] = headOffset;
        Span<byte> headerSlice = dst.Slice(headOffset, Head.HeaderSize);

        // Tell a stateful Head how many bytes follow its header on the wire: every inner header
        // plus the payload.  Tail holds the OUTER layers, so the inner size is what remains of the
        // frame's data length after this header ends.  Invariant: the session walk set
        // CurrentDataLength to the header sum plus payload, so the difference is never negative.
        state.CurrentInnerBytes = state.CurrentDataLength - headOffset - Head.HeaderSize;

        // JIT-folded dispatch: per concrete THead the JIT picks one branch.
        StackHelpers.WriteHeader(in Head, headerSlice, ref state);

        interceptor.OnHeaderWritten(in Head, headerSlice);

        // Patch the immediately-outer layer's next-protocol field with Head's value.
        StackHelpers.PatchNodeNextProtocol(in Tail, in Head, dst, offsets, Tail.Depth);

        return headOffset + Head.HeaderSize;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void InitializeStatefulState(ref SessionState state)
    {
        // Walk outer→inner: tail first, then Head.
        Tail.InitializeStatefulState(ref state);
        StackHelpers.InitializeState(in Head, ref state);
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void PatchHeadAsOuterFromInner<TChild>(scoped Span<byte> frame, int myHeadOffset, in TChild child)
        where TChild : struct
        => StackHelpers.PatchNextProtocol(in Head, in child, frame, myHeadOffset);

    #endregion

    #region Fragmentation

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetFragmentableInfo(
        scoped ReadOnlySpan<int> offsets,
        out int headerOffset, out int headerEndOffset,
        out bool canFragment, out FragmentationKind kind, out int alignment,
        out int depth, out int laterHeaderEndOffset)
    {
        // Walk outer→inner so the innermost fragmentable wins.
        bool found = Tail.TryGetFragmentableInfo(
            offsets, out headerOffset, out headerEndOffset, out canFragment, out kind, out alignment,
            out depth, out laterHeaderEndOffset);
        return StackHelpers.FindNodeFragmentable(
            in Head, offsets, Tail.Depth, found, ref headerOffset, ref headerEndOffset, ref canFragment, ref kind,
            ref alignment, ref depth, ref laterHeaderEndOffset);
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void PatchFragmentable(
        scoped Span<byte> frame, scoped ReadOnlySpan<int> offsets,
        int frameDataLength, int fragmentPayloadOffset,
        bool moreFragments, int targetDepth)
    {
        Tail.PatchFragmentable(frame, offsets, frameDataLength, fragmentPayloadOffset, moreFragments, targetDepth);
        StackHelpers.PatchNodeFragmentHeader(
            in Head, frame, offsets, Tail.Depth, frameDataLength, fragmentPayloadOffset, moreFragments, targetDepth);
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteOuterHeaders(
        scoped Span<byte> frame, scoped ReadOnlySpan<int> offsets,
        scoped ref SessionState state, int targetDepth)
    {
        // Outer→inner like the write walk, so an inner layer patches the next-protocol field of a
        // freshly written outer header.  Layers from targetDepth inward keep their cached bytes.
        Tail.WriteOuterHeaders(frame, offsets, ref state, targetDepth);
        int myIndex = Tail.Depth;
        if (myIndex >= targetDepth)
        {
            return;
        }

        int headOffset = offsets[myIndex];
        state.CurrentInnerBytes = state.CurrentDataLength - headOffset - Head.HeaderSize;
        StackHelpers.WriteHeader(in Head, frame.Slice(headOffset, Head.HeaderSize), ref state);
        StackHelpers.PatchNodeNextProtocol(in Tail, in Head, frame, offsets, myIndex);
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyPostFixUpTo(
        FixPhase phase, scoped Span<byte> frame, scoped Span<int> offsets,
        int frameLength, scoped ref PostFixContext ctx, int maxHeaderEndOffset)
    {
        Tail.ApplyPostFixUpTo(phase, frame, offsets, frameLength, ref ctx, maxHeaderEndOffset);
        StackHelpers.ApplyNodePostFixUpTo(in Head, phase, frame, offsets, Tail.Depth, frameLength, ref ctx,
            maxHeaderEndOffset);
    }

    #endregion
}

